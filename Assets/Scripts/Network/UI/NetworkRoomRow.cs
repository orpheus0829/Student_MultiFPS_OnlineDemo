using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class NetworkRoomRow : MonoBehaviour, IPointerClickHandler
{
    private string _participantId = string.Empty;
    private Image _background;
    private Image _portrait;
    private TMP_Text _nameText;
    private TMP_Text _latencyText;
    private TMP_Text _initialText;

    public void Configure()
    {
        _background = GetComponent<Image>();
        if (!_background)
        {
            _background = gameObject.AddComponent<Image>();
        }
        _portrait = NetworkUiFactory.CreateImage(transform, "头像", Color.white);
        NetworkUiFactory.Place(_portrait.rectTransform, new Vector2(0f, 0.5f),
            new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(30f, 30f));
        _portrait.color = new Color32(58, 64, 78, 255);
        _portrait.raycastTarget = false;
        _initialText = NetworkUiFactory.CreateText(_portrait.transform, "首字", string.Empty,
            18f, Color.white, TextAlignmentOptions.Center);
        NetworkUiFactory.Stretch(_initialText.rectTransform, 0f, 0f, 0f, 0f);
        _nameText = NetworkUiFactory.CreateText(transform, "昵称", string.Empty,
            20f, NetworkUiFactory.TitleColor, TextAlignmentOptions.Left);
        NetworkUiFactory.Place(_nameText.rectTransform, new Vector2(0f, 0.5f),
            new Vector2(0f, 0.5f), new Vector2(46f, 0f), new Vector2(200f, 34f));
        _latencyText = NetworkUiFactory.CreateText(transform, "延迟", string.Empty,
            17f, NetworkUiFactory.MutedColor, TextAlignmentOptions.Right);
        NetworkUiFactory.Place(_latencyText.rectTransform, new Vector2(1f, 0.5f),
            new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(96f, 32f));
    }

    public void Bind(string participantId, string displayName, bool isHost,
        bool isLocal, ushort latencyMs, Sprite portrait)
    {
        _participantId = participantId ?? string.Empty;
        if (_background)
        {
            _background.color = isLocal ? NetworkUiFactory.LocalRowColor : NetworkUiFactory.RowColor;
        }
        string suffix = isHost ? "  <color=#FFE174>房主</color>" : string.Empty;
        if (isLocal)
        {
            suffix = suffix + "  <color=#8AD2FF>你</color>";
        }
        if (_nameText)
        {
            _nameText.text = (displayName ?? string.Empty) + suffix;
        }
        if (_latencyText)
        {
            _latencyText.text = isHost && latencyMs == 0 ? "本地" : latencyMs + " ms";
        }
        if (_portrait)
        {
            _portrait.sprite = portrait;
            _portrait.color = portrait ? Color.white : new Color32(58, 64, 78, 255);
        }
        if (_initialText)
        {
            string name = displayName ?? string.Empty;
            _initialText.text = portrait || name.Length == 0
                ? string.Empty : name.Substring(0, 1);
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData == null || eventData.button != PointerEventData.InputButton.Left)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(_participantId))
        {
            return;
        }
        NetworkKickController.HandleRoomRowClick(_participantId);
    }
}
