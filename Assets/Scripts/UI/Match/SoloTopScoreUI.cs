using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[Serializable]
public sealed class SoloTopScoreEntryUI
{
    [SerializeField] private GameObject _root;
    [SerializeField] private Image _portrait;
    [SerializeField] private Sprite _unresolvedPortrait;
    [SerializeField] private TMP_Text _portraitFallback;
    [SerializeField] private TMP_Text _name;
    [SerializeField] private TMP_Text _score;

    public void Bind(MatchParticipant participant, Sprite portrait, bool unresolved)
    {
        if (_root) _root.SetActive(unresolved || participant != null);
        if (participant == null && !unresolved) return;

        if (_portrait)
        {
            _portrait.sprite = unresolved ? _unresolvedPortrait : portrait;
            _portrait.preserveAspect = true;
            _portrait.color = unresolved ? new Color(0.95f, 0.43f, 0.28f, 1f) : portrait ? Color.white :
                new Color(0.27f, 0.29f, 0.34f, 1f);
        }
        if (_portraitFallback)
        {
            _portraitFallback.gameObject.SetActive(!unresolved && !portrait);
            if (!unresolved)
            {
                _portraitFallback.text = participant.ConfiguredModelId == "character.miyabi"
                    ? "雅" : !string.IsNullOrEmpty(participant.ConfiguredName)
                        ? participant.ConfiguredName.Substring(0, 1) : "?";
            }
        }
        if (_name)
        {
            _name.text = unresolved ? "───" : participant.Info ? participant.Info.PlayerName :
                participant.ConfiguredName;
            _name.color = unresolved ? new Color(0.7f, 0.72f, 0.75f) : participant.IsLocalPlayer
                ? new Color(0.25f, 0.69f, 1f)
                : new Color(1f, 0.29f, 0.27f);
        }
        if (_score) _score.text = unresolved ? "?" : participant.Kills.ToString();
    }
}

[DisallowMultipleComponent]
public sealed class SoloTopScoreUI : MonoBehaviour
{
    private const string PortraitCatalogId = PlayerAvatarCatalogSO.ResourceId;

    [Header("个人战顶部计分")]
    [SerializeField] private TMP_Text _modeName;
    [SerializeField] private TMP_Text _targetScore;
    [SerializeField] private TMP_Text _unrankedLocalScore;
    [SerializeField] private TMP_Text _countdownText;
    [SerializeField] private SoloTopScoreEntryUI[] _entries;

    private readonly List<MatchParticipant> _ranking = new List<MatchParticipant>();
    private readonly Dictionary<string, Sprite> _portraits = new Dictionary<string, Sprite>();
    private readonly HashSet<string> _loadingPortraits = new HashSet<string>();
    private PlayerAvatarCatalogSO _catalog;
    private ResourceScope _resourceScope;
    private int _loadVersion;

    private void Awake()
    {
        EnsureCountdownText();
    }

    private void EnsureCountdownText()
    {
        if (_countdownText) return;
        GameObject root = new GameObject("个人战倒计时",
            typeof(RectTransform), typeof(TextMeshProUGUI));
        root.transform.SetParent(transform, false);
        RectTransform rect = root.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(1f, 0.5f);
        rect.anchorMax = new Vector2(1f, 0.5f);
        rect.pivot = new Vector2(1f, 0.5f);
        rect.anchoredPosition = new Vector2(-18f, 33f);
        rect.sizeDelta = new Vector2(130f, 32f);
        _countdownText = root.GetComponent<TextMeshProUGUI>();
        _countdownText.font = _modeName && _modeName.font
            ? _modeName.font : TMP_Settings.defaultFontAsset;
        _countdownText.fontSize = 26f;
        _countdownText.fontStyle = FontStyles.Bold;
        _countdownText.alignment = TextAlignmentOptions.Right;
        _countdownText.color = Color.white;
        _countdownText.raycastTarget = false;
    }

    private void OnEnable()
    {
        EnsureCountdownText();
        _loadVersion++;
        _resourceScope = new ResourceScope(ResourceMgr.instance);
        _ = LoadCatalogAsync(_loadVersion);
    }

    private void OnDisable()
    {
        _loadVersion++;
        _resourceScope?.Dispose();
        _resourceScope = null;
        _loadingPortraits.Clear();
        _portraits.Clear();
        _catalog = null;
    }

    public void Refresh(MatchManager match)
    {
        if (!match || match.Config == null || !match.Config.Mode) return;

        ModeDefinitionSO mode = match.Config.Mode;
        if (_modeName) _modeName.text = mode.DisplayName;
        if (_targetScore)
        {
            _targetScore.text = match.Config.Registry.GetInt(
                "solo.scoreToWin", mode.ScoreToWin > 0 ? mode.ScoreToWin : 30).ToString();
        }
        RefreshCountdown(match);

        _ranking.Clear();
        MatchParticipant local = null;
        for (int i = 0; i < match.Roster.Count; i++)
        {
            MatchParticipant participant = match.Roster[i];
            _ranking.Add(participant);
            if (participant.IsLocalPlayer) local = participant;
        }
        _ranking.Sort(CompareParticipants);

        bool localRanked = false;
        int scoredCount = 0;
        while (scoredCount < _ranking.Count && _ranking[scoredCount].Kills > 0)
        {
            scoredCount++;
        }
        for (int i = 0; i < _entries.Length; i++)
        {
            MatchParticipant participant = i < scoredCount ? _ranking[i] : null;
            bool unresolved = participant == null;
            if (participant == local) localRanked = true;
            Sprite portrait = null;
            if (participant != null && !unresolved)
            {
                portrait = PlayerAvatarLocalImage.ResolveImportedSprite(participant.AvatarId,
                    participant.ParticipantId, participant.IsLocalPlayer);
                if (!portrait && _catalog)
                {
                    string resourceId = _catalog.FindResourceId(participant.AvatarId,
                        GetModelId(participant), participant.IsAI);
                    if (!string.IsNullOrWhiteSpace(resourceId))
                    {
                        _portraits.TryGetValue(resourceId, out portrait);
                        if (!portrait && _loadingPortraits.Add(resourceId))
                        {
                            _ = LoadPortraitAsync(resourceId, _loadVersion);
                        }
                    }
                }
            }
            _entries[i]?.Bind(participant, portrait, unresolved);
        }
        if (_unrankedLocalScore)
        {
            _unrankedLocalScore.gameObject.SetActive(
                local != null && scoredCount > 0 && !localRanked);
            if (local != null && scoredCount > 0 && !localRanked)
            {
                string playerName = local.Info ? local.Info.PlayerName : local.ConfiguredName;
                _unrankedLocalScore.text = playerName + ":" + local.Kills;
            }
        }
    }

    private void RefreshCountdown(MatchManager match)
    {
        if (!_countdownText) return;
        bool active = match.State == MatchState.InRound || match.State == MatchState.Countdown ||
            match.State == MatchState.Preparing;
        _countdownText.gameObject.SetActive(active);
        if (!active) return;
        int seconds = Mathf.Max(0, Mathf.CeilToInt(match.State == MatchState.Preparing
            ? match.Config.Registry.GetFloat("solo.roundTimeLimit", match.Config.Mode.RoundTimeLimit)
            : match.State == MatchState.Countdown
                ? match.CountdownRemaining : match.RoundTimeRemaining));
        _countdownText.text = string.Format("{0:00}:{1:00}", seconds / 60, seconds % 60);
        _countdownText.color = seconds <= 30
            ? new Color(1f, 0.18f, 0.12f, 1f) : Color.white;
    }

    private async Task LoadCatalogAsync(int version)
    {
        try
        {
            PlayerAvatarCatalogSO catalog = await _resourceScope
                .LoadAsync<PlayerAvatarCatalogSO>(PortraitCatalogId);
            if (!this || !isActiveAndEnabled || version != _loadVersion)
            {
                return;
            }
            _catalog = catalog;
        }
        catch (Exception exception)
        {
            if (this && isActiveAndEnabled && version == _loadVersion)
            {
                Debug.LogWarning("个人战头像目录加载失败：" + exception.Message, this);
            }
        }
    }

    private async Task LoadPortraitAsync(string resourceId, int version)
    {
        if (string.IsNullOrWhiteSpace(resourceId)) return;
        try
        {
            Sprite portrait = await _resourceScope.LoadAsync<Sprite>(resourceId);
            if (!this || !isActiveAndEnabled || version != _loadVersion)
            {
                return;
            }
            if (portrait)
            {
                _portraits[resourceId] = portrait;
            }
        }
        catch (Exception exception)
        {
            if (this && isActiveAndEnabled && version == _loadVersion)
            {
                Debug.LogWarning("个人战头像加载失败：" + exception.Message, this);
            }
        }
    }

    private static string GetModelId(MatchParticipant participant)
    {
        if (participant.Info && participant.Info.TryGetComponent(
                out PlayerCharacterModelCtrl models))
        {
            return models.CurrentModelId;
        }
        return participant.ConfiguredModelId;
    }

    private static int CompareParticipants(MatchParticipant a, MatchParticipant b)
    {
        int kills = b.Kills.CompareTo(a.Kills);
        if (kills != 0) return kills;
        int order = a.ScoreReachedSequence.CompareTo(b.ScoreReachedSequence);
        if (order != 0) return order;
        return a.Slot.CompareTo(b.Slot);
    }
}
