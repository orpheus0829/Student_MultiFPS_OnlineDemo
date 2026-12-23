using System.Text;
using System.Globalization;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class KillFeedUI : MonoBehaviour
{
    private enum NameRelation
    {
        Neutral,
        Self,
        Friendly,
        Hostile
    }

    private static KillFeedUI _instance;

    [Header("播报样式")]
    [SerializeField, InspectorName("使用自定义样式")] private bool _useCustomStyle;
    [SerializeField, InspectorName("自定义样式")] private WordNoteStyle _customStyle;
    [SerializeField, InspectorName("停留时间"), Min(0f)] private float _duration = 4f;

    [Header("图标名称")]
    [SerializeField, InspectorName("无武器击杀骷髅图标名称")] private string _normalKillSpriteToken = "skull_white";

    [Header("元素排版")]
    [SerializeField, InspectorName("元素间距（字宽）"), Range(0f, 1f)] private float _elementGapEm = 0.25f;
    [SerializeField, InspectorName("友军与自己名字颜色")] private Color _friendlyNameColor = new Color(0.25f, 0.62f, 1f, 1f);
    [SerializeField, InspectorName("敌军名字颜色")] private Color _hostileNameColor = new Color(1f, 0.25f, 0.25f, 1f);
    [SerializeField, InspectorName("自己名字方括号颜色")] private Color _selfBracketColor = new Color(1f, 0.18f, 0.18f, 1f);

    public static KillFeedUI Instance
    {
        get
        {
            return _instance;
        }
    }

    private void Awake()
    {
        if (_instance && _instance != this)
        {
            Debug.LogWarning($"场景中存在重复的 {nameof(KillFeedUI)}。", this);
            enabled = false;
            return;
        }

        _instance = this;
    }

    private void OnEnable()
    {
        if (_instance && _instance != this)
        {
            enabled = false;
            return;
        }
        _instance = this;
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    private void OnDisable()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    public static WordNoteHandle Request(KillFeedMessage message)
    {
        if (!_instance)
        {
            Debug.LogWarning("[KillFeedUI] 场景中缺少击杀播报组件。");
            return null;
        }

        return _instance.ShowKill(message);
    }

    public WordNoteHandle ShowKill(KillFeedMessage message)
    {
        if (string.IsNullOrWhiteSpace(message.VictimName))
        {
            Debug.LogWarning("[KillFeedUI] 被击杀者名字为空，已跳过播报。", this);
            return null;
        }

        string content = BuildContent(message);
        if (_useCustomStyle)
        {
            return WordNote.Show(
                WordNoteRegion.TopRight,
                content,
                _customStyle,
                _duration);
        }

        return WordNote.Show(
            WordNoteRegion.TopRight,
            content,
            _duration);
    }

    public void SetSpriteAsset(TMP_SpriteAsset spriteAsset)
    {
        WordNoteStyle baseStyle = _customStyle;
        if (!_useCustomStyle && WordNoteUI.Instance)
        {
            baseStyle = WordNoteUI.Instance.DefaultStyle;
        }

        _customStyle = new WordNoteStyle(
            baseStyle.Font,
            baseStyle.FontSize,
            baseStyle.FontColor,
            baseStyle.Centered,
            baseStyle.OutlineColor,
            spriteAsset,
            baseStyle.AlignRight);
        _useCustomStyle = true;
    }

    private string BuildContent(KillFeedMessage message)
    {
        StringBuilder builder = new StringBuilder(96);
        AppendName(builder, EscapeName(message.KillerName),
            ResolveRelation(message.Killer, message.KillerRelation));
        bool hasWeaponIcon = IsSafeSpriteToken(message.WeaponSpriteToken);
        IReadOnlyList<IKillReasonRule> reasonRules = KillReasonRegistry.FeedRules;
        AppendSprite(builder, hasWeaponIcon ? message.WeaponSpriteToken : _normalKillSpriteToken, 1f);
        for (int i = 0; i < reasonRules.Count; i++)
        {
            IKillReasonRule rule = reasonRules[i];
            if ((message.KillReasons & rule.Reason) == 0 || !IsSafeSpriteToken(rule.SpriteToken))
                continue;
            AppendSprite(builder, rule.SpriteToken, rule.SpriteScale);
        }
        AppendName(builder, EscapeName(message.VictimName),
            ResolveRelation(message.Victim, message.VictimRelation));
        return builder.ToString();
    }

    private void AppendName(
        StringBuilder builder,
        string playerName,
        NameRelation relation)
    {
        if (string.IsNullOrWhiteSpace(playerName)) return;
        AppendGap(builder);
        if (relation == NameRelation.Neutral)
        {
            builder.Append(playerName.Trim());
            return;
        }

        if (relation == NameRelation.Self)
        {
            AppendColoredText(builder, "[", _selfBracketColor);
            AppendColoredText(builder, playerName.Trim(), _friendlyNameColor);
            AppendColoredText(builder, "]", _selfBracketColor);
            return;
        }

        Color color = relation == NameRelation.Friendly
            ? _friendlyNameColor
            : _hostileNameColor;
        AppendColoredText(builder, playerName.Trim(), color);
    }

    private static void AppendColoredText(StringBuilder builder, string text, Color color)
    {
        builder.Append("<color=#");
        builder.Append(ColorUtility.ToHtmlStringRGB(color));
        builder.Append('>');
        builder.Append(text);
        builder.Append("</color>");
    }

    private static NameRelation ResolveRelation(
        PlayerInfo player,
        KillFeedNameRelation recordedRelation)
    {
        if (recordedRelation != KillFeedNameRelation.Neutral)
        {
            switch (recordedRelation)
            {
                case KillFeedNameRelation.Self:
                    return NameRelation.Self;
                case KillFeedNameRelation.Friendly:
                    return NameRelation.Friendly;
                case KillFeedNameRelation.Hostile:
                    return NameRelation.Hostile;
            }
        }
        if (!player) return NameRelation.Neutral;
        MatchManager match = MatchManager.Current;
        if (match && match.State != MatchState.Idle)
        {
            MatchParticipant playerParticipant = match.GetParticipant(player);
            MatchParticipant localParticipant = match.LocallyControlledParticipant;
            if (playerParticipant != null && localParticipant != null)
            {
                if (playerParticipant == localParticipant)
                {
                    return NameRelation.Self;
                }
                return match.AreFriendlyParticipants(localParticipant, playerParticipant)
                    ? NameRelation.Friendly
                    : NameRelation.Hostile;
            }
        }

        PlayerInfo localPlayer = LocalPlayerLocator.TryGet(out GameObject localObject)
            ? localObject.GetComponent<PlayerInfo>()
            : null;
        if (localPlayer && player == localPlayer) return NameRelation.Self;

        bool localIsRoomPlayer = localPlayer &&
            localPlayer.TryGetComponent(out RoomPlayerIdentity _);
        bool playerIsRoomPlayer = player.TryGetComponent(out RoomPlayerIdentity _);
        return localIsRoomPlayer && playerIsRoomPlayer
            ? NameRelation.Friendly
            : NameRelation.Hostile;
    }

    private void AppendText(StringBuilder builder, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        AppendGap(builder);
        builder.Append(text.Trim());
    }

    private void AppendSprite(
        StringBuilder builder,
        string spriteToken,
        float scale)
    {
        if (!IsSafeSpriteToken(spriteToken))
        {
            return;
        }

        AppendGap(builder);
        int scalePercent = Mathf.RoundToInt(Mathf.Max(0.1f, scale) * 100f);
        bool hasCustomScale = scalePercent != 100;
        if (hasCustomScale)
        {
            builder.Append("<size=");
            builder.Append(scalePercent);
            builder.Append("%>");
        }

        builder.Append("<sprite name=\"");
        builder.Append(spriteToken);
        builder.Append("\">");
        if (hasCustomScale)
        {
            builder.Append("</size>");
        }
    }

    private void AppendGap(StringBuilder builder)
    {
        if (builder.Length <= 0 || _elementGapEm <= 0f)
        {
            return;
        }

        builder.Append("<space=");
        builder.Append(_elementGapEm.ToString("0.##", CultureInfo.InvariantCulture));
        builder.Append("em>");
    }

    private static string EscapeName(string playerName)
    {
        if (string.IsNullOrWhiteSpace(playerName))
        {
            return string.Empty;
        }

        return playerName
            .Replace('<', '＜')
            .Replace('>', '＞');
    }

    private static bool IsSafeSpriteToken(string spriteToken)
    {
        if (string.IsNullOrWhiteSpace(spriteToken))
        {
            return false;
        }

        for (int i = 0; i < spriteToken.Length; i++)
        {
            char character = spriteToken[i];
            if (!char.IsLetterOrDigit(character) &&
                character != '_' &&
                character != '-' &&
                character != '.')
            {
                return false;
            }
        }

        return true;
    }
}
