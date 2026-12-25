using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class NetworkRoomHud : MonoBehaviour
{
    private const float RefreshInterval = 0.25f;
    private const float RowHeight = 42f;
    private const float RowStartY = -4f;
    private const int MaxRows = 10;
    private const string LobbySceneName = "Lobby";

    private readonly List<NetworkRoomRow> _rows = new List<NetworkRoomRow>();
    private readonly Dictionary<string, Sprite> _sprites =
        new Dictionary<string, Sprite>(StringComparer.Ordinal);
    private readonly HashSet<string> _loads = new HashSet<string>(StringComparer.Ordinal);

    private NetworkMgr _manager;
    private Canvas _canvas;
    private TMP_Text _roomNameText;
    private TMP_Text _roomCodeText;
    private TMP_Text _countText;
    private RectTransform _listRoot;
    private ResourceScope _resources;
    private PlayerAvatarCatalogSO _catalog;
    private float _nextRefresh;
    private bool _built;
    private bool _panelOpen;

    public void SetPanelOpen(bool open)
    {
        _panelOpen = open;
        RefreshNow();
    }

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        _manager.RosterChanged += RefreshNow;
        _manager.StateChanged += HandleStateChanged;
        _manager.JoinedRoom += RefreshNow;
        _manager.Disconnected += HandleDisconnected;
        Build();
        _resources = new ResourceScope(ResourceMgr.instance);
        _ = LoadCatalogAsync();
        RefreshNow();
    }

    private void OnDisable()
    {
        if (_manager != null)
        {
            _manager.RosterChanged -= RefreshNow;
            _manager.StateChanged -= HandleStateChanged;
            _manager.JoinedRoom -= RefreshNow;
            _manager.Disconnected -= HandleDisconnected;
            _manager = null;
        }
        if (_canvas)
        {
            _canvas.gameObject.SetActive(false);
        }
        if (_resources != null)
        {
            _resources.Dispose();
            _resources = null;
        }
        _catalog = null;
        _sprites.Clear();
        _loads.Clear();
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextRefresh)
        {
            return;
        }
        _nextRefresh = Time.unscaledTime + RefreshInterval;
        RefreshNow();
    }

    private void Build()
    {
        if (_built)
        {
            return;
        }
        _built = true;
        _canvas = NetworkUiFactory.CreateOverlayCanvas("房间信息界面", 70);
        _canvas.transform.SetParent(transform, false);
        Image panel = NetworkUiFactory.CreateImage(_canvas.transform, "房间信息面板",
            NetworkUiFactory.PanelColor);
        NetworkUiFactory.Place(panel.rectTransform, new Vector2(1f, 1f),
            new Vector2(1f, 1f), new Vector2(-28f, -28f), new Vector2(360f, 620f));
        _roomNameText = NetworkUiFactory.CreateText(panel.transform, "房间名", string.Empty,
            27f, NetworkUiFactory.TitleColor, TextAlignmentOptions.Left);
        NetworkUiFactory.Place(_roomNameText.rectTransform, new Vector2(0f, 1f),
            new Vector2(0f, 1f), new Vector2(20f, -16f), new Vector2(320f, 38f));
        _roomCodeText = NetworkUiFactory.CreateText(panel.transform, "房间码", string.Empty,
            21f, NetworkUiFactory.AccentColor, TextAlignmentOptions.Left);
        NetworkUiFactory.Place(_roomCodeText.rectTransform, new Vector2(0f, 1f),
            new Vector2(0f, 1f), new Vector2(20f, -58f), new Vector2(320f, 32f));
        _countText = NetworkUiFactory.CreateText(panel.transform, "人数", string.Empty,
            20f, NetworkUiFactory.MutedColor, TextAlignmentOptions.Left);
        NetworkUiFactory.Place(_countText.rectTransform, new Vector2(0f, 1f),
            new Vector2(0f, 1f), new Vector2(20f, -94f), new Vector2(320f, 30f));
        Button copy = NetworkUiFactory.CreateButton(panel.transform, "复制房间码",
            "复制房间码", NetworkUiFactory.ButtonColor, HandleCopyClicked);
        NetworkUiFactory.Place(copy.transform as RectTransform, new Vector2(0f, 1f),
            new Vector2(0f, 1f), new Vector2(20f, -132f), new Vector2(154f, 40f));
        Button leave = NetworkUiFactory.CreateButton(panel.transform, "离开房间",
            "离开房间", NetworkUiFactory.SubButtonColor, HandleLeaveClicked);
        NetworkUiFactory.Place(leave.transform as RectTransform, new Vector2(0f, 1f),
            new Vector2(0f, 1f), new Vector2(186f, -132f), new Vector2(154f, 40f));
        TMP_Text leaveLabel = leave.GetComponentInChildren<TMP_Text>(true);
        if (leaveLabel)
        {
            leaveLabel.color = NetworkUiFactory.TitleColor;
        }
        _listRoot = NetworkUiFactory.CreateRect(panel.transform, "名册");
        NetworkUiFactory.Place(_listRoot, new Vector2(0f, 1f),
            new Vector2(0f, 1f), new Vector2(20f, -186f), new Vector2(320f, 420f));
        EnsureRows(MaxRows);
        _canvas.gameObject.SetActive(false);
    }

    private void EnsureRows(int count)
    {
        while (_rows.Count < count)
        {
            GameObject rowObject = new GameObject("名册行", typeof(RectTransform),
                typeof(Image), typeof(NetworkRoomRow));
            rowObject.transform.SetParent(_listRoot, false);
            NetworkUiFactory.Place(rowObject.transform as RectTransform,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, RowStartY - _rows.Count * RowHeight),
                new Vector2(320f, 38f));
            NetworkRoomRow row = rowObject.GetComponent<NetworkRoomRow>();
            row.Configure();
            _rows.Add(row);
            rowObject.SetActive(false);
        }
    }

    private void RefreshNow()
    {
        if (!_built || _manager == null || !_canvas)
        {
            return;
        }
        bool show = _panelOpen &&
            _manager.IsInRoomLobby &&
            SceneManager.GetActiveScene().name == LobbySceneName &&
            !SceneTransitionService.IsLoading;
        if (_canvas.gameObject.activeSelf != show)
        {
            _canvas.gameObject.SetActive(show);
        }
        if (!show)
        {
            return;
        }
        string roomName = string.IsNullOrWhiteSpace(_manager.RoomName) ? "房间" : _manager.RoomName;
        _roomNameText.text = roomName;
        _roomCodeText.text = "房间码  " + _manager.RoomCodeDisplay;
        IReadOnlyList<NetParticipantEntry> roster = _manager.Roster;
        _countText.text = "人数  " + roster.Count + " / " + NetConstants.MaxPlayers;
        int count = Math.Min(roster.Count, _rows.Count);
        for (int i = 0; i < _rows.Count; i++)
        {
            NetworkRoomRow row = _rows[i];
            bool active = i < count;
            if (row.gameObject.activeSelf != active)
            {
                row.gameObject.SetActive(active);
            }
            if (!active)
            {
                continue;
            }
            NetParticipantEntry entry = roster[i];
            bool isLocal = string.Equals(entry.ParticipantId,
                _manager.LocalParticipantId, StringComparison.Ordinal);
            row.Bind(entry.ParticipantId, entry.DisplayName, entry.IsHost, isLocal,
                entry.LatencyMs, ResolvePortrait(entry.ParticipantId, entry.AvatarId,
                    entry.ModelId, isLocal));
        }
    }

    private Sprite ResolvePortrait(string participantId, string avatarId, string modelId, bool isLocal)
    {
        Sprite imported = PlayerAvatarLocalImage.ResolveImportedSprite(avatarId, participantId, isLocal);
        if (imported)
        {
            return imported;
        }
        if (_catalog == null)
        {
            return null;
        }
        string resourceId = _catalog.FindResourceId(avatarId, modelId);
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            return null;
        }
        if (_sprites.TryGetValue(resourceId, out Sprite sprite))
        {
            return sprite;
        }
        if (_loads.Add(resourceId))
        {
            _ = LoadSpriteAsync(resourceId);
        }
        return null;
    }

    private async Task LoadCatalogAsync()
    {
        try
        {
            PlayerAvatarCatalogSO catalog = await _resources.LoadAsync<PlayerAvatarCatalogSO>(
                PlayerAvatarCatalogSO.ResourceId);
            if (!this || _resources == null || _resources.IsDisposed)
            {
                return;
            }
            _catalog = catalog;
            RefreshNow();
        }
        catch (Exception exception)
        {
            Debug.LogWarning("房间头像目录读取失败：" + exception.Message);
        }
    }

    private async Task LoadSpriteAsync(string resourceId)
    {
        try
        {
            Sprite sprite = await _resources.LoadAsync<Sprite>(resourceId);
            if (!this || _resources == null || _resources.IsDisposed)
            {
                return;
            }
            _sprites[resourceId] = sprite;
            RefreshNow();
        }
        catch (Exception exception)
        {
            Debug.LogWarning("房间头像读取失败：" + exception.Message);
        }
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        RefreshNow();
    }

    private void HandleDisconnected(NetDisconnectReason reason)
    {
        RefreshNow();
    }

    private void HandleCopyClicked()
    {
        if (_manager == null)
        {
            return;
        }
        GUIUtility.systemCopyBuffer = _manager.RoomCodeDisplay;
        WordNote.ShowTransient("房间码已复制", 2f);
    }

    private void HandleLeaveClicked()
    {
        if (_manager == null)
        {
            return;
        }
        _manager.LeaveRoom();
        NetworkRoomLifecycle lifecycle = GetComponent<NetworkRoomLifecycle>();
        if (lifecycle)
        {
            lifecycle.ReturnToOwnLobby();
        }
        WordNote.ShowTransient("已离开房间，返回自己的大厅", 3f);
    }
}
