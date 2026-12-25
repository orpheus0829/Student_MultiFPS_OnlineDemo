using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class RoomListPanel : MonoBehaviour
{
    [Header("房间列表页")]
    [SerializeField] private TMP_Text _titleText;
    [SerializeField] private TMP_InputField _searchInput;
    [SerializeField] private TMP_Text _placeholderText;
    [SerializeField] private Button _refreshButton;
    [SerializeField] private Button _createButton;
    [SerializeField] private Button _backButton;
    [SerializeField] private RectTransform _content;
    [SerializeField] private RoomListItemView _itemTemplate;
    [SerializeField] private TMP_Text _emptyText;
    [SerializeField] private TMP_Text _hintText;

    private readonly List<RoomListItemView> _items = new List<RoomListItemView>();
    private RoomBrowserMode _mode;
    private bool _subscribed;
    private bool _joining;
    private float _nextRefresh;
    private GameObject _identityRoot;
    private Image _identityPortrait;
    private TMP_Text _identityFallback;
    private TMP_Text _identityName;
    private ResourceScope _identityScope;
    private PlayerAvatarCatalogSO _identityCatalog;
    private readonly Dictionary<string, Sprite> _identitySprites =
        new Dictionary<string, Sprite>(StringComparer.Ordinal);
    private readonly HashSet<string> _identityLoads = new HashSet<string>(StringComparer.Ordinal);
    private int _identityVersion;
    private float _nextIdentityRefresh;

    public event Action BackRequested;
    public event Action CreateRequested;
    public event Action Joined;

    private void Awake()
    {
        if (_refreshButton) _refreshButton.onClick.AddListener(HandleRefreshClicked);
        if (_createButton) _createButton.onClick.AddListener(HandleCreateClicked);
        if (_backButton) _backButton.onClick.AddListener(HandleBackClicked);
        if (_searchInput) _searchInput.onValueChanged.AddListener(HandleSearchChanged);
        if (_itemTemplate) _itemTemplate.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (_refreshButton) _refreshButton.onClick.RemoveListener(HandleRefreshClicked);
        if (_createButton) _createButton.onClick.RemoveListener(HandleCreateClicked);
        if (_backButton) _backButton.onClick.RemoveListener(HandleBackClicked);
        if (_searchInput) _searchInput.onValueChanged.RemoveListener(HandleSearchChanged);
    }

    private void OnEnable()
    {
        Subscribe();
        _identityVersion++;
        _identityScope = new ResourceScope(ResourceMgr.instance);
        _identityCatalog = null;
        _identitySprites.Clear();
        _identityLoads.Clear();
        EnsureIdentityWidget();
        RefreshSelfIdentity();
        _ = LoadIdentityCatalogAsync(_identityVersion);
    }

    private void OnDisable()
    {
        Unsubscribe();
        _identityVersion++;
        _identityScope?.Dispose();
        _identityScope = null;
        _identityCatalog = null;
        _identitySprites.Clear();
        _identityLoads.Clear();
    }

    private void EnsureIdentityWidget()
    {
        if (_identityRoot)
        {
            return;
        }
        RectTransform root = NetworkUiFactory.CreateRect(transform, "自己身份");
        NetworkUiFactory.Place(root, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-96f, -50f), new Vector2(320f, 64f));
        _identityRoot = root.gameObject;
        _identityPortrait = NetworkUiFactory.CreateImage(root, "头像",
            new Color(0.27f, 0.29f, 0.34f, 1f));
        NetworkUiFactory.Place(_identityPortrait.rectTransform, new Vector2(1f, 0.5f),
            new Vector2(1f, 0.5f), Vector2.zero, new Vector2(60f, 60f));
        _identityPortrait.raycastTarget = false;
        _identityPortrait.enabled = true;
        _identityFallback = NetworkUiFactory.CreateText(_identityPortrait.transform, "占位",
            "玩", 26f, Color.white, TextAlignmentOptions.Center);
        _identityFallback.fontStyle = FontStyles.Bold;
        NetworkUiFactory.Stretch(_identityFallback.rectTransform, 0f, 0f, 0f, 0f);
        _identityName = NetworkUiFactory.CreateText(root, "名字", string.Empty,
            24f, NetworkUiFactory.TitleColor, TextAlignmentOptions.Right);
        NetworkUiFactory.Place(_identityName.rectTransform, new Vector2(1f, 0.5f),
            new Vector2(1f, 0.5f), new Vector2(-72f, 0f), new Vector2(236f, 40f));
        if (_titleText && _titleText.font)
        {
            _identityName.font = _titleText.font;
            _identityFallback.font = _titleText.font;
        }
    }

    private void RefreshSelfIdentity()
    {
        if (!_identityRoot)
        {
            return;
        }
        AccountDataService account = AccountDataService.Current;
        string name = LocalPlayerNameService.CurrentName;
        if (string.IsNullOrWhiteSpace(name))
        {
            name = "玩家";
        }
        if (_identityName)
        {
            _identityName.text = name;
        }
        string avatarId = account != null ? account.AvatarId : string.Empty;
        string modelId = account != null ? account.LastModelId : string.Empty;
        Sprite portrait = PlayerAvatarLocalImage.ResolveImportedSprite(avatarId, string.Empty, true);
        if (!portrait && _identityCatalog)
        {
            string resourceId = _identityCatalog.FindResourceId(avatarId, modelId, false);
            if (!string.IsNullOrWhiteSpace(resourceId))
            {
                _identitySprites.TryGetValue(resourceId, out portrait);
                if (!portrait && _identityLoads.Add(resourceId))
                {
                    _ = LoadIdentitySpriteAsync(resourceId, _identityVersion);
                }
            }
        }
        if (_identityPortrait)
        {
            _identityPortrait.sprite = portrait;
            _identityPortrait.color = portrait
                ? Color.white : new Color(0.27f, 0.29f, 0.34f, 1f);
        }
        if (_identityFallback)
        {
            _identityFallback.gameObject.SetActive(!portrait);
            _identityFallback.text = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1);
        }
    }

    private async System.Threading.Tasks.Task LoadIdentityCatalogAsync(int version)
    {
        try
        {
            PlayerAvatarCatalogSO catalog = await _identityScope.LoadAsync<PlayerAvatarCatalogSO>(
                PlayerAvatarCatalogSO.ResourceId);
            if (!this || version != _identityVersion || !isActiveAndEnabled)
            {
                return;
            }
            _identityCatalog = catalog;
            RefreshSelfIdentity();
        }
        catch (Exception exception)
        {
            Debug.LogWarning("房间列表头像目录读取失败：" + exception.Message);
        }
    }

    private async System.Threading.Tasks.Task LoadIdentitySpriteAsync(string resourceId, int version)
    {
        try
        {
            Sprite sprite = await _identityScope.LoadAsync<Sprite>(resourceId);
            if (!this || version != _identityVersion || !isActiveAndEnabled)
            {
                return;
            }
            if (sprite)
            {
                _identitySprites[resourceId] = sprite;
                RefreshSelfIdentity();
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("房间列表头像读取失败：" + exception.Message);
        }
    }

    public void Begin(RoomBrowserMode mode)
    {
        _mode = mode;
        _joining = false;
        _nextRefresh = Time.unscaledTime + NetConstants.RoomListRefreshInterval;
        if (_searchInput)
        {
            _searchInput.SetTextWithoutNotify(string.Empty);
            _searchInput.characterLimit = mode == RoomBrowserMode.Public ? 14 : 0;
        }
        if (_placeholderText)
        {
            _placeholderText.text = mode == RoomBrowserMode.Public
                ? "输入 12 位房间码"
                : "输入房间名或房间码过滤";
        }
        if (_titleText)
        {
            _titleText.text = mode == RoomBrowserMode.Public ? "公网房间" : "局域网房间";
        }
        if (NetworkMgr.Existing != null)
        {
            NetworkMgr.instance.SetRoomBrowserFilter(string.Empty);
        }
        RefreshList();
    }

    private void Update()
    {
        if (Time.unscaledTime >= _nextIdentityRefresh)
        {
            _nextIdentityRefresh = Time.unscaledTime + 0.5f;
            RefreshSelfIdentity();
        }
        if (_mode != RoomBrowserMode.Public ||
            Time.unscaledTime < _nextRefresh ||
            NetworkMgr.Existing == null)
        {
            return;
        }
        _nextRefresh = Time.unscaledTime + NetConstants.RoomListRefreshInterval;
        NetworkMgr.instance.RetryRoomBrowserQuery();
        RefreshList();
    }

    private void Subscribe()
    {
        if (_subscribed || NetworkMgr.Existing == null)
        {
            return;
        }
        NetworkMgr mgr = NetworkMgr.instance;
        mgr.RoomListChanged += RefreshList;
        mgr.PublicQueryFailed += HandlePublicQueryFailed;
        mgr.JoinedRoom += HandleJoinedRoom;
        mgr.ConnectFailed += HandleConnectFailed;
        mgr.JoinRejected += HandleJoinRejected;
        _subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!_subscribed)
        {
            return;
        }
        _subscribed = false;
        NetworkMgr mgr = NetworkMgr.Existing;
        if (mgr == null)
        {
            return;
        }
        mgr.RoomListChanged -= RefreshList;
        mgr.PublicQueryFailed -= HandlePublicQueryFailed;
        mgr.JoinedRoom -= HandleJoinedRoom;
        mgr.ConnectFailed -= HandleConnectFailed;
        mgr.JoinRejected -= HandleJoinRejected;
    }

    private void HandleSearchChanged(string text)
    {
        if (NetworkMgr.Existing == null)
        {
            return;
        }
        string value = text ?? string.Empty;
        if (_mode == RoomBrowserMode.Public)
        {
            string formatted = RoomCodeCodec.FormatInput(value);
            if (!string.Equals(formatted, value, StringComparison.Ordinal))
            {
                if (_searchInput)
                {
                    _searchInput.SetTextWithoutNotify(formatted);
                    _searchInput.caretPosition = formatted.Length;
                }
            }
            value = formatted;
        }
        NetworkMgr.instance.SetRoomBrowserFilter(value);
        RefreshList();
    }

    private void HandleRefreshClicked()
    {
        if (NetworkMgr.Existing == null)
        {
            return;
        }
        if (_mode == RoomBrowserMode.Public)
        {
            NetworkMgr.instance.RetryRoomBrowserQuery();
        }
        RefreshList();
    }

    private void HandleCreateClicked()
    {
        CreateRequested?.Invoke();
    }

    private void HandleBackClicked()
    {
        BackRequested?.Invoke();
    }

    private void HandleJoinRequested(RoomListEntry entry)
    {
        if (entry == null || _joining || NetworkMgr.Existing == null)
        {
            return;
        }
        if (!entry.IsJoinable)
        {
            string reason = entry.Availability == RoomAvailability.Full
                ? "房间已满，无法加入。"
                : "对局进行中，暂时无法加入。";
            WordNote.ShowTransient(reason, 3f);
            return;
        }
        if (!NetworkMgr.instance.JoinRoom(entry.Address, entry.Port, out string error))
        {
            WordNote.ShowTransient(error, 3f);
            return;
        }
        _joining = true;
        SetHint("正在连接房间 " + entry.RoomCodeDisplay + " …");
    }

    private void HandleJoinedRoom()
    {
        _joining = false;
        string roomName = NetworkMgr.Existing != null ? NetworkMgr.instance.RoomName : string.Empty;
        WordNote.ShowTransient(string.IsNullOrEmpty(roomName) ? "已加入房间。" : "已加入房间：" + roomName, 3f);
        Joined?.Invoke();
    }

    private void HandleConnectFailed(string message)
    {
        _joining = false;
        string notice = string.IsNullOrEmpty(message) ? "连接房间失败。" : message;
        WordNote.ShowTransient(notice, 3f);
        SetHint(notice);
        RefreshList();
    }

    private void HandleJoinRejected(NetRejectReason reason)
    {
        _joining = false;
        string notice = NetworkMgr.Existing != null && !string.IsNullOrEmpty(NetworkMgr.instance.LastError)
            ? NetworkMgr.instance.LastError
            : "无法加入房间。";
        WordNote.ShowTransient(notice, 3f);
        SetHint(notice);
        RefreshList();
    }

    private void HandlePublicQueryFailed(string reason)
    {
        string notice = string.IsNullOrEmpty(reason) ? "查询房间失败。" : reason;
        WordNote.ShowTransient(notice, 3f);
        SetHint(notice);
        RefreshList();
    }

    private void RefreshList()
    {
        RoomBrowser browser = NetworkMgr.Existing != null ? NetworkMgr.instance.Browser : null;
        IReadOnlyList<RoomListEntry> entries = browser != null
            ? browser.VisibleEntries
            : Array.Empty<RoomListEntry>();
        EnsureItems(entries.Count);
        for (int i = 0; i < _items.Count; i++)
        {
            RoomListItemView item = _items[i];
            if (!item)
            {
                continue;
            }
            bool active = i < entries.Count;
            if (item.gameObject.activeSelf != active)
            {
                item.gameObject.SetActive(active);
            }
            if (active)
            {
                item.Bind(entries[i], HandleJoinRequested);
            }
        }
        RefreshEmptyText(browser, entries.Count);
        RefreshHint(browser);
    }

    private void EnsureItems(int count)
    {
        if (!_itemTemplate || !_content)
        {
            return;
        }
        while (_items.Count < count)
        {
            RoomListItemView item = Instantiate(_itemTemplate, _content);
            item.gameObject.SetActive(false);
            _items.Add(item);
        }
    }

    private void RefreshEmptyText(RoomBrowser browser, int entryCount)
    {
        if (!_emptyText)
        {
            return;
        }
        bool show = entryCount == 0;
        if (_emptyText.gameObject.activeSelf != show)
        {
            _emptyText.gameObject.SetActive(show);
        }
        if (!show || browser == null)
        {
            return;
        }
        if (_mode == RoomBrowserMode.Public)
        {
            PublicCodeState state = browser.GetPublicCodeState();
            if (state == PublicCodeState.Empty)
            {
                _emptyText.text = "请输入 12 位房间码查询房间";
            }
            else if (state == PublicCodeState.Incomplete)
            {
                _emptyText.text = "房间码不足 12 位";
            }
            else if (state == PublicCodeState.Invalid)
            {
                _emptyText.text = "房间码无效";
            }
            else
            {
                _emptyText.text = "正在查询房间…";
            }
            return;
        }
        string filter = browser.FilterText != null ? browser.FilterText.Trim() : string.Empty;
        _emptyText.text = filter.Length == 0 ? "正在搜索局域网房间…" : "没有匹配的房间";
    }

    private void RefreshHint(RoomBrowser browser)
    {
        if (browser == null)
        {
            return;
        }
        if (_mode == RoomBrowserMode.Public)
        {
            PublicCodeState state = browser.GetPublicCodeState();
            if (state == PublicCodeState.Empty)
            {
                SetHint("公网加入请输入 12 位房间码");
            }
            else if (state == PublicCodeState.Incomplete)
            {
                int missing = NetConstants.RoomCodeCompactLength -
                    RoomBrowser.NormalizeCodeFilter(browser.FilterText).Length;
                SetHint("还需输入 " + missing + " 位");
            }
            else if (state == PublicCodeState.Invalid)
            {
                SetHint("房间码无效，请检查后重新输入。");
            }
            else
            {
                SetHint("正在查询房间…");
            }
            return;
        }
        int count = browser.VisibleEntries.Count;
        _hintText.text = count > 0 ? "局域网自动刷新，共 " + count + " 个房间" : "局域网自动刷新";
    }

    private void SetHint(string text)
    {
        if (_hintText)
        {
            _hintText.text = text;
        }
    }
}
