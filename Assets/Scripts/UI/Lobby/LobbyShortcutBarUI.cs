using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class LobbyShortcutBarUI : MonoBehaviour
{
    private const string LobbySceneName = "Lobby";

    [Header("大厅快捷入口")]
    [SerializeField] private LobbyShortcutButtonUI[] _buttons;
    [SerializeField] private GameObject _wordNotePrefab;

    [Header("大厅人数布局")]
    [SerializeField] private RectTransform _aliveCountRoot;
    [SerializeField] private RectTransform _aliveCountContent;
    [SerializeField] private Vector2 _aliveCountLobbyPosition = new Vector2(0f, -22f);

    private InputBindingService _bindings;
    private GameObject _localPlayer;
    private Vector2 _aliveCountDefaultAnchorMin;
    private Vector2 _aliveCountDefaultAnchorMax;
    private Vector2 _aliveCountDefaultPosition;
    private Vector2 _aliveCountDefaultPivot;
    private Vector2 _aliveCountContentDefaultAnchorMin;
    private Vector2 _aliveCountContentDefaultAnchorMax;
    private Vector2 _aliveCountContentDefaultPosition;
    private Vector2 _aliveCountContentDefaultPivot;
    private bool _isLobbyCountLayoutApplied;
    private MyProfileMenuUI _profileMenu;
    private GameplayModalSession _openingProfileModal;
    private int _profileRequestVersion;
    private WeaponCharmTabletUI _accessoriesTablet;
    private GameplayModalSession _openingAccessoriesModal;
    private int _accessoriesRequestVersion;
    private WorldModeSelectPanel _worldEntry;
    private GameplayModalSession _openingWorldEntryModal;
    private int _worldRequestVersion;

    private void Awake()
    {
        if (!_aliveCountRoot || !_aliveCountContent)
        {
            Debug.LogError(name + " 缺少人数栏或人数内容引用。", this);
            enabled = false;
            return;
        }

        _aliveCountDefaultAnchorMin = _aliveCountRoot.anchorMin;
        _aliveCountDefaultAnchorMax = _aliveCountRoot.anchorMax;
        _aliveCountDefaultPosition = _aliveCountRoot.anchoredPosition;
        _aliveCountDefaultPivot = _aliveCountRoot.pivot;
        _aliveCountContentDefaultAnchorMin = _aliveCountContent.anchorMin;
        _aliveCountContentDefaultAnchorMax = _aliveCountContent.anchorMax;
        _aliveCountContentDefaultPosition = _aliveCountContent.anchoredPosition;
        _aliveCountContentDefaultPivot = _aliveCountContent.pivot;
    }

    private void OnEnable()
    {
        EnsureWordNote();
        ApplyLobbyCountLayout();
        for (int i = 0; i < _buttons.Length; i++)
        {
            if (_buttons[i]) _buttons[i].Activated += ExecuteAction;
        }
    }

    private void Start()
    {
        RefreshVisibility();
        ConnectBindings();
    }

    private void Update()
    {
        if (SceneManager.GetActiveScene().name != LobbySceneName)
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
            return;
        }

        RefreshVisibility();
        if (IsWorldEntryLocked() && (_worldEntry || _openingWorldEntryModal != null))
        {
            ForceCloseWorldEntry();
        }
        ConnectBindings();
        if (!TryGetLocalPlayer(out GameObject local) || IsInputBlocked(local)) return;

        InputMgr input = InputMgr.instance;
        for (int i = 0; i < _buttons.Length; i++)
        {
            LobbyShortcutButtonUI button = _buttons[i];
            if (button && button.gameObject.activeInHierarchy &&
                input.WasPressedThisFrame(button.Action)) button.Press();
        }
    }

    private void OnDisable()
    {
        _profileRequestVersion++;
        _openingProfileModal?.Release();
        _openingProfileModal = null;
        if (_profileMenu)
        {
            _profileMenu.CloseImmediately();
        }
        _accessoriesRequestVersion++;
        _openingAccessoriesModal?.Release();
        _openingAccessoriesModal = null;
        if (_accessoriesTablet)
        {
            _accessoriesTablet.CloseImmediately();
        }
        _worldRequestVersion++;
        _openingWorldEntryModal?.Release();
        _openingWorldEntryModal = null;
        if (_worldEntry)
        {
            _worldEntry.CloseImmediately();
            ReleaseWorldEntry();
        }
        RestoreCountLayout();
        for (int i = 0; i < _buttons.Length; i++)
        {
            if (_buttons[i]) _buttons[i].Activated -= ExecuteAction;
        }
        if (_bindings != null) _bindings.Changed -= RefreshBindings;
        _bindings = null;
        _localPlayer = null;
    }

    private void ConnectBindings()
    {
        InputBindingService current = InputMgr.instance.BindingService;
        if (_bindings == current) return;
        if (_bindings != null) _bindings.Changed -= RefreshBindings;
        _bindings = current;
        if (_bindings != null) _bindings.Changed += RefreshBindings;
        RefreshBindings();
    }

    private void RefreshBindings()
    {
        for (int i = 0; i < _buttons.Length; i++)
        {
            if (_buttons[i]) _buttons[i].RefreshBinding();
        }
    }

    private void ApplyLobbyCountLayout()
    {
        if (SceneManager.GetActiveScene().name != LobbySceneName || !_aliveCountRoot)
        {
            return;
        }

        Vector2 topCenter = new Vector2(0.5f, 1f);
        _aliveCountRoot.anchorMin = topCenter;
        _aliveCountRoot.anchorMax = topCenter;
        _aliveCountRoot.pivot = topCenter;
        _aliveCountRoot.anchoredPosition = _aliveCountLobbyPosition;
        _aliveCountContent.anchorMin = topCenter;
        _aliveCountContent.anchorMax = topCenter;
        _aliveCountContent.pivot = topCenter;
        _aliveCountContent.anchoredPosition = Vector2.zero;
        _isLobbyCountLayoutApplied = true;
    }

    private void EnsureWordNote()
    {
        if (SceneManager.GetActiveScene().name != LobbySceneName ||
            GetComponentInParent<PlayerRequiredEnvironmentCtrl>() || WordNoteUI.Instance)
        {
            return;
        }

        if (!_wordNotePrefab)
        {
            Debug.LogError(name + " 缺少 WordNote 预制体引用。", this);
            return;
        }

        Instantiate(_wordNotePrefab);
    }

    private void RestoreCountLayout()
    {
        if (!_isLobbyCountLayoutApplied || !_aliveCountRoot)
        {
            return;
        }

        _aliveCountRoot.anchorMin = _aliveCountDefaultAnchorMin;
        _aliveCountRoot.anchorMax = _aliveCountDefaultAnchorMax;
        _aliveCountRoot.pivot = _aliveCountDefaultPivot;
        _aliveCountRoot.anchoredPosition = _aliveCountDefaultPosition;
        _aliveCountContent.anchorMin = _aliveCountContentDefaultAnchorMin;
        _aliveCountContent.anchorMax = _aliveCountContentDefaultAnchorMax;
        _aliveCountContent.pivot = _aliveCountContentDefaultPivot;
        _aliveCountContent.anchoredPosition = _aliveCountContentDefaultPosition;
        _isLobbyCountLayoutApplied = false;
    }

    private void RefreshVisibility()
    {
        LobbyCombatMode mode = LobbyCombatModeInteraction.ActiveMode;
        bool remoteRoom = IsInRemoteRoom();
        for (int i = 0; i < _buttons.Length; i++)
        {
            LobbyShortcutButtonUI button = _buttons[i];
            if (!button) continue;
            bool visible = button.IsVisibleIn(mode);
            if (visible && button.Action == GJInputAction.LobbyWorld &&
                (remoteRoom || IsWorldEntryLocked())) visible = false;
            if (button.gameObject.activeSelf != visible) button.gameObject.SetActive(visible);
        }
    }

    private static bool IsInRemoteRoom()
    {
        NetworkMgr mgr = NetworkMgr.Existing;
        return mgr != null && mgr.Role != NetworkRole.Offline;
    }

    private static bool IsWorldEntryLocked()
    {
        NetworkMgr mgr = NetworkMgr.Existing;
        return mgr != null && mgr.IsWorldEntryLocked;
    }

    private void ForceCloseWorldEntry()
    {
        _worldRequestVersion++;
        if (_openingWorldEntryModal != null)
        {
            _openingWorldEntryModal.Release();
            _openingWorldEntryModal = null;
        }
        if (_worldEntry)
        {
            _worldEntry.CloseImmediately();
            ReleaseWorldEntry();
        }
    }

    private void ExecuteAction(GJInputAction action)
    {
        if (!TryGetLocalPlayer(out GameObject interactor) || IsInputBlocked(interactor)) return;
        switch (action)
        {
            case GJInputAction.LobbyStartGame:
                MatchSetupInteraction setup = FindFirstObjectByType<MatchSetupInteraction>();
                if (setup && setup.CanInteract(interactor)) setup.Interact(interactor);
                break;
            case GJInputAction.LobbyLoadout:
                LoadoutEditorInteraction loadout = FindFirstObjectByType<LoadoutEditorInteraction>();
                if (loadout && loadout.CanInteract(interactor)) loadout.Interact(interactor);
                break;
            case GJInputAction.LobbySwitchCharacter:
                CharacterSelectionManager characters = FindFirstObjectByType<CharacterSelectionManager>();
                if (characters && characters.CanOpen(interactor)) characters.Open(interactor, null);
                break;
            case GJInputAction.LobbyToggleArea:
                SwitchMode(LobbyCombatModeInteraction.ActiveMode == LobbyCombatMode.Lobby
                    ? LobbyCombatMode.ShootingRange : LobbyCombatMode.Lobby, interactor);
                break;
            case GJInputAction.LobbyFriends:
                OpenProfileMenu(interactor);
                break;
            case GJInputAction.LobbyAccessories:
                OpenAccessoriesTablet(interactor);
                break;
            case GJInputAction.LobbyWorld:
                if (!IsWorldEntryLocked()) OpenWorldEntry(interactor);
                break;
        }
    }

    private async void OpenWorldEntry(GameObject interactor)
    {
        if (IsWorldEntryLocked() || _worldEntry || _openingWorldEntryModal != null || !interactor)
        {
            return;
        }
        int version = ++_worldRequestVersion;
        GameplayModalSession pending = new GameplayModalSession(this, interactor);
        _openingWorldEntryModal = pending;
        pending.Acquire();
        GameObject instance = null;
        try
        {
            instance = await ResourceMgr.instance.InstantiateAsync(WorldModeSelectPanel.ResourceId);
            if (!this || !isActiveAndEnabled || version != _worldRequestVersion || !interactor ||
                IsWorldEntryLocked())
            {
                if (instance)
                {
                    ResourceMgr.instance.ReleaseInstance(instance);
                }
                return;
            }
            if (!instance || !instance.TryGetComponent(out _worldEntry))
            {
                throw new System.InvalidOperationException("世界入口预制体缺少 WorldModeSelectPanel。");
            }
            _worldEntry.Closed += ReleaseWorldEntry;
            _worldEntry.Open(interactor);
        }
        catch (System.Exception exception)
        {
            if (_worldEntry)
            {
                _worldEntry.Closed -= ReleaseWorldEntry;
                _worldEntry = null;
            }
            if (instance)
            {
                ResourceMgr.instance.ReleaseInstance(instance);
            }
            if (this)
            {
                Debug.LogError("打开世界入口失败：" + exception.Message, this);
            }
        }
        finally
        {
            pending.Release();
            if (ReferenceEquals(_openingWorldEntryModal, pending))
            {
                _openingWorldEntryModal = null;
            }
        }
    }

    private void ReleaseWorldEntry()
    {
        if (!_worldEntry)
        {
            return;
        }
        WorldModeSelectPanel panel = _worldEntry;
        _worldEntry = null;
        panel.Closed -= ReleaseWorldEntry;
        ResourceMgr.instance.ReleaseInstance(panel.gameObject);
    }

    private async void OpenAccessoriesTablet(GameObject interactor)
    {
        if (_accessoriesTablet || _openingAccessoriesModal != null || !interactor)
        {
            return;
        }
        int version = ++_accessoriesRequestVersion;
        AccountDataService account = AccountDataService.Current;
        GameplayModalSession pending = new GameplayModalSession(this, interactor);
        _openingAccessoriesModal = pending;
        pending.Acquire();
        GameObject instance = null;
        try
        {
            instance = await ResourceMgr.instance.InstantiateAsync(WeaponCharmTabletUI.ResourceId);
            if (!this || !isActiveAndEnabled || version != _accessoriesRequestVersion || !interactor ||
                account.AccountId != AccountDataService.ActiveAccountId)
            {
                if (instance)
                {
                    ResourceMgr.instance.ReleaseInstance(instance);
                }
                return;
            }
            if (!instance || !instance.TryGetComponent(out _accessoriesTablet))
            {
                throw new System.InvalidOperationException("饰品平板预制体缺少 WeaponCharmTabletUI。");
            }
            _accessoriesTablet.OpenForAccount(interactor, account);
        }
        catch (System.Exception exception)
        {
            if (instance)
            {
                ResourceMgr.instance.ReleaseInstance(instance);
            }
            if (this)
            {
                Debug.LogError("打开饰品平板失败：" + exception.Message, this);
            }
        }
        finally
        {
            pending.Release();
            if (ReferenceEquals(_openingAccessoriesModal, pending))
            {
                _openingAccessoriesModal = null;
            }
        }
    }

    private async void OpenProfileMenu(GameObject interactor)
    {
        if (_profileMenu || _openingProfileModal != null || !interactor)
        {
            return;
        }
        int version = ++_profileRequestVersion;
        AccountDataService account = AccountDataService.Current;
        GameplayModalSession pending = new GameplayModalSession(this, interactor);
        _openingProfileModal = pending;
        pending.Acquire();
        GameObject instance = null;
        try
        {
            instance = await ResourceMgr.instance.InstantiateAsync(MyProfileMenuUI.ResourceId);
            if (!this || !isActiveAndEnabled || version != _profileRequestVersion || !interactor ||
                account.AccountId != AccountDataService.ActiveAccountId)
            {
                if (instance)
                {
                    ResourceMgr.instance.ReleaseInstance(instance);
                }
                return;
            }
            if (!instance || !instance.TryGetComponent(out _profileMenu))
            {
                throw new System.InvalidOperationException("我的界面预制体缺少 MyProfileMenuUI。");
            }
            _profileMenu.Closed += ReleaseProfileMenu;
            if (!_profileMenu.OpenForAccount(interactor, account))
            {
                ReleaseProfileMenu();
            }
        }
        catch (System.Exception exception)
        {
            if (_profileMenu)
            {
                _profileMenu.Closed -= ReleaseProfileMenu;
                _profileMenu = null;
            }
            if (instance)
            {
                ResourceMgr.instance.ReleaseInstance(instance);
            }
            if (this)
            {
                Debug.LogError("打开我的界面失败：" + exception.Message, this);
            }
        }
        finally
        {
            pending.Release();
            if (ReferenceEquals(_openingProfileModal, pending))
            {
                _openingProfileModal = null;
            }
        }
    }

    private void ReleaseProfileMenu()
    {
        if (!_profileMenu)
        {
            return;
        }
        MyProfileMenuUI menu = _profileMenu;
        _profileMenu = null;
        menu.Closed -= ReleaseProfileMenu;
        ResourceMgr.instance.ReleaseInstance(menu.gameObject);
    }

    private static void SwitchMode(LobbyCombatMode target, GameObject interactor)
    {
        LobbyCombatModeInteraction[] entrances = FindObjectsByType<LobbyCombatModeInteraction>(
            FindObjectsSortMode.None);
        for (int i = 0; i < entrances.Length; i++)
        {
            if (entrances[i].TargetMode != target || !entrances[i].CanInteract(interactor)) continue;
            entrances[i].Interact(interactor);
            return;
        }
    }

    private static bool IsInputBlocked(GameObject interactor)
    {
        if (interactor.TryGetComponent(out LobbyPlayerInputCtrl lobby))
            return lobby.IsGameplayInputBlocked;
        if (interactor.TryGetComponent(out PlayerInputCtrl combat))
            return combat.IsGameplayInputBlocked;
        return false;
    }

    private bool TryGetLocalPlayer(out GameObject player)
    {
        if (!_localPlayer && RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity local))
            _localPlayer = local.gameObject;
        player = _localPlayer;
        return player;
    }
}
