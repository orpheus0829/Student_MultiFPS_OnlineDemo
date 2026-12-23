using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class RoomListItemView : MonoBehaviour
{
    [Header("房间卡片")]
    [SerializeField] private TMP_Text _roomNameText;
    [SerializeField] private TMP_Text _roomCodeText;
    [SerializeField] private TMP_Text _playerCountText;
    [SerializeField] private TMP_Text _statusText;
    [SerializeField] private TMP_Text _latencyText;
    [SerializeField] private Button _joinButton;
    [SerializeField] private Image _background;
    [SerializeField] private Color _joinableColor = new Color(0.075f, 0.08f, 0.095f, 0.98f);
    [SerializeField] private Color _blockedColor = new Color(0.16f, 0.17f, 0.19f, 0.98f);

    private RoomListEntry _entry;
    private Action<RoomListEntry> _joinRequested;

    public RoomListEntry Entry { get { return _entry; } }

    private void Awake()
    {
        if (_joinButton)
        {
            _joinButton.onClick.AddListener(HandleJoinClicked);
        }
    }

    private void OnDestroy()
    {
        if (_joinButton)
        {
            _joinButton.onClick.RemoveListener(HandleJoinClicked);
        }
    }

    public void Bind(RoomListEntry entry, Action<RoomListEntry> joinRequested)
    {
        _entry = entry;
        _joinRequested = joinRequested;
        if (entry == null)
        {
            return;
        }
        if (_roomNameText) _roomNameText.text = entry.RoomName;
        if (_roomCodeText) _roomCodeText.text = entry.RoomCodeDisplay;
        if (_playerCountText) _playerCountText.text = entry.PlayerCount + "/" + entry.MaxPlayers;
        if (_statusText) _statusText.text = entry.StatusText;
        if (_latencyText)
        {
            _latencyText.text = entry.LatencyMs >= 0 ? entry.LatencyMs + " ms" : "-- ms";
        }
        bool joinable = entry.IsJoinable;
        if (_joinButton)
        {
            _joinButton.interactable = joinable;
        }
        if (_background)
        {
            _background.color = joinable ? _joinableColor : _blockedColor;
        }
    }

    private void HandleJoinClicked()
    {
        if (_entry == null)
        {
            return;
        }
        _joinRequested?.Invoke(_entry);
    }
}
