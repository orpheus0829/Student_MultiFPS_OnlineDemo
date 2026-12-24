using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkBombShopCtrl : MonoBehaviour
{
    private const string TabletResourceId = "ui.bomb_shop.tablet";

    private NetworkMgr _manager;
    private GameObject _player;
    private PlayerInputCtrl _input;
    private PlayerWeaponInventoryCtrl _inventory;
    private PlayerArmorCtrl _armor;
    private BombShopPreviewStage _previewStage;
    private GameObject _tabletInstance;
    private BombShopTabletView _tabletView;
    private GameplayModalSession _shopModal;
    private readonly List<BombEconomyService.ShopItem> _visibleShopItems =
        new List<BombEconomyService.ShopItem>();
    private readonly Dictionary<string, Sprite> _shopSprites =
        new Dictionary<string, Sprite>(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _shopSpriteResourceIds =
        new Dictionary<string, string>(StringComparer.Ordinal);
    private PlayerLoadoutSnapshot _loadoutSnapshot;
    private Task _shopArtLoadingTask;
    private string _hoveredItemId = string.Empty;
    private bool _attached;
    private bool _shopOpen;
    private int _localSlot = -1;
    private int _lastBalance = -1;
    private int _lastAutoOpenedRound = int.MinValue;
    private int _loadingPlayedRound = int.MinValue;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager != null)
        {
            _manager.StateChanged += HandleStateChanged;
        }
        NetworkBombView.Updated += HandleBombViewUpdated;
        NetworkBombShopView.CatalogReady += HandleCatalogReady;
    }

    private void OnDisable()
    {
        if (_manager != null)
        {
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
        NetworkBombView.Updated -= HandleBombViewUpdated;
        NetworkBombShopView.CatalogReady -= HandleCatalogReady;
        Detach();
    }

    private void Update()
    {
        if (!IsActiveClient())
        {
            if (_attached)
            {
                Detach();
            }
            return;
        }
        if (!_attached)
        {
            TryAttach();
            return;
        }
        if (_shopOpen && !IsBuyWindowOpen())
        {
            CloseShop();
        }
        if (!_shopOpen && IsBuyWindowOpen() &&
            _lastAutoOpenedRound != CurrentRoundIndex())
        {
            if (TryOpenShop())
            {
                _lastAutoOpenedRound = CurrentRoundIndex();
            }
        }
    }

    private bool IsActiveClient()
    {
        if (_manager == null || !_manager.IsClient ||
            _manager.State != NetworkState.InMatch)
        {
            return false;
        }
        MatchManager match = MatchManager.Instance;
        if (!match || !match.IsNetworkMirror || match.Config == null ||
            !match.Config.Mode || match.Config.Mode.Kind != ModeKind.Bomb)
        {
            return false;
        }
        return match.LocalParticipant != null;
    }

    private static bool IsBuyWindowOpen()
    {
        NetBombStateMessage state = NetworkBombView.Current;
        return state != null && state.BuyWindowOpen;
    }

    private static int CurrentRoundIndex()
    {
        NetBombStateMessage state = NetworkBombView.Current;
        return state != null ? state.RoundIndex : -1;
    }

    private void TryAttach()
    {
        if (!LocalPlayerLocator.TryGet(out GameObject player) || !player)
        {
            return;
        }
        MatchManager match = MatchManager.Instance;
        MatchParticipant local = match ? match.LocalParticipant : null;
        if (local == null)
        {
            return;
        }
        _player = player;
        _localSlot = local.Slot;
        player.TryGetComponent(out _input);
        player.TryGetComponent(out _inventory);
        player.TryGetComponent(out _armor);
        _loadoutSnapshot = PlayerLoadoutProfileService.Instance.CreateSnapshot();
        if (_input)
        {
            _input.CommandIssued += HandleCommand;
        }
        _attached = true;
        _lastBalance = -1;
        _lastAutoOpenedRound = int.MinValue;
        _loadingPlayedRound = int.MinValue;
        RefreshVisibleShopItems();
        _ = NetworkBombShopView.EnsureAsync();
        HandleBombViewUpdated();
    }

    private void Detach()
    {
        CloseShop();
        ReleasePresentation();
        ReleaseShopArt();
        if (_input)
        {
            _input.CommandIssued -= HandleCommand;
        }
        _input = null;
        _inventory = null;
        _armor = null;
        _player = null;
        _loadoutSnapshot = null;
        _visibleShopItems.Clear();
        _localSlot = -1;
        _lastBalance = -1;
        _lastAutoOpenedRound = int.MinValue;
        _loadingPlayedRound = int.MinValue;
        _hoveredItemId = string.Empty;
        _attached = false;
        NetworkBombShopView.Clear();
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.InMatch)
        {
            Detach();
        }
    }

    private void HandleBombViewUpdated()
    {
        if (!_attached)
        {
            return;
        }
        int money = ResolveMoney();
        if (money == _lastBalance)
        {
            return;
        }
        _lastBalance = money;
        if (_tabletView)
        {
            _tabletView.SetBalance(money);
        }
    }

    private void HandleCatalogReady()
    {
        if (!_attached)
        {
            return;
        }
        RefreshVisibleShopItems();
        if (_shopOpen && _tabletView)
        {
            _tabletView.BindItems(_visibleShopItems, _shopSprites);
            _ = LoadShopArtAsync();
        }
    }

    private int ResolveMoney()
    {
        int money = 0;
        if (_localSlot >= 0 &&
            NetworkBombView.TryGetMoney(_localSlot, out int value))
        {
            money = value;
        }
        return money;
    }

    private void HandleCommand(PlayerInputCommand command)
    {
        if (!_attached || command.Phase != PlayerInputPhase.Started)
        {
            return;
        }
        switch (command.Action)
        {
            case GJInputAction.OpenShop:
                ToggleShop();
                break;
            case GJInputAction.Settings:
                if (_shopOpen)
                {
                    CloseShop();
                }
                break;
        }
    }

    private void ToggleShop()
    {
        if (_shopOpen)
        {
            CloseShop();
            return;
        }
        TryOpenShop();
    }

    private bool TryOpenShop()
    {
        if (_shopOpen)
        {
            return true;
        }
        if (!_attached || !_player || !IsBuyWindowOpen())
        {
            return false;
        }
        _shopOpen = true;
        _shopModal = new GameplayModalSession(this, _player);
        _shopModal.Acquire();
        _ = OpenPresentationAsync();
        return true;
    }

    private void CloseShop()
    {
        if (!_shopOpen)
        {
            return;
        }
        _shopOpen = false;
        _shopModal?.Release();
        _shopModal = null;
        if (_tabletView)
        {
            _tabletView.Close(false);
        }
        _hoveredItemId = string.Empty;
    }

    private async Task OpenPresentationAsync()
    {
        int roundIndex = CurrentRoundIndex();
        bool showLoading = roundIndex != _loadingPlayedRound;
        if (showLoading)
        {
            _loadingPlayedRound = roundIndex;
        }
        if (!_tabletView)
        {
            try
            {
                _tabletInstance = await ResourceMgr.instance.InstantiateAsync(
                    TabletResourceId);
            }
            catch (Exception exception)
            {
                Debug.LogError("联机爆破商店平板加载失败：" + exception.Message, this);
                CloseShop();
                return;
            }
            if (!this || !_tabletInstance || !_shopOpen)
            {
                if (_tabletInstance)
                {
                    ResourceMgr.instance.ReleaseInstance(_tabletInstance);
                    _tabletInstance = null;
                }
                return;
            }
            _tabletView = _tabletInstance.GetComponent<BombShopTabletView>();
            if (!_tabletView)
            {
                Debug.LogError("爆破商店平板 Prefab 缺少 BombShopTabletView。", this);
                CloseShop();
                return;
            }
            _tabletView.ItemHovered += HandleItemHovered;
            _tabletView.ItemHoverExited += HandleItemExited;
            _tabletView.ItemClicked += HandleItemClicked;
            _tabletView.CloseRequested += HandleTabletCloseRequested;
        }

        _tabletView.SetBalance(ResolveMoney());
        _tabletView.BindItems(_visibleShopItems, _shopSprites);
        _tabletView.Open(showLoading);
        Task artLoading = LoadShopArtAsync();
        if (_previewStage != null && _previewStage.Texture)
        {
            _previewStage.RefreshDefault();
            _tabletView.SetMonitorTexture(_previewStage.Texture);
            await artLoading;
            if (this && _tabletView)
            {
                _tabletView.BindItems(_visibleShopItems, _shopSprites);
            }
            return;
        }

        _previewStage = new BombShopPreviewStage(_inventory, _armor, null);
        bool opened = await _previewStage.OpenAsync();
        if (!this || !_shopOpen || !opened)
        {
            _previewStage?.Close();
            _previewStage = null;
            return;
        }
        _tabletView.SetMonitorTexture(_previewStage.Texture);
        await artLoading;
        if (this && _tabletView)
        {
            _tabletView.BindItems(_visibleShopItems, _shopSprites);
        }
    }

    private void HandleItemHovered(string itemId)
    {
        for (int i = 0; i < _visibleShopItems.Count; i++)
        {
            BombEconomyService.ShopItem item = _visibleShopItems[i];
            if (string.Equals(item.ItemId, itemId, StringComparison.Ordinal))
            {
                _previewStage?.SetHoveredItem(item);
                return;
            }
        }
    }

    private void HandleItemExited()
    {
        _previewStage?.RefreshDefault();
    }

    private void HandleItemClicked(string itemId)
    {
        if (!_attached || !_shopOpen || !IsBuyWindowOpen() ||
            string.IsNullOrWhiteSpace(itemId))
        {
            return;
        }
        for (int i = 0; i < _visibleShopItems.Count; i++)
        {
            if (!string.Equals(_visibleShopItems[i].ItemId, itemId,
                StringComparison.Ordinal))
            {
                continue;
            }
            NetworkMgr manager = _manager != null ? _manager : NetworkMgr.instance;
            if (manager != null)
            {
                manager.SendToHost(NetMessageId.ShopPurchase,
                    NetProtocol.EncodeShopPurchase(itemId));
            }
            return;
        }
    }

    private void HandleTabletCloseRequested()
    {
        if (_shopOpen)
        {
            CloseShop();
        }
    }

    private void RefreshVisibleShopItems()
    {
        _visibleShopItems.Clear();
        IReadOnlyList<BombEconomyService.ShopItem> items =
            NetworkBombShopView.ShopItems;
        for (int i = 0; i < items.Count; i++)
        {
            BombEconomyService.ShopItem item = items[i];
            if (CanAccessShopItem(item))
            {
                _visibleShopItems.Add(item);
            }
        }
    }

    private bool CanAccessShopItem(BombEconomyService.ShopItem item)
    {
        if (item.Kind == BombShopItemKind.Armor ||
            item.Kind == BombShopItemKind.Helmet ||
            _loadoutSnapshot == null)
        {
            return true;
        }
        if (item.Kind == BombShopItemKind.TacticalThrowable ||
            item.Kind == BombShopItemKind.DamageThrowable)
        {
            return _loadoutSnapshot.IsBombThrowableAllowed(item.Kind, item.ResourceId);
        }
        return _loadoutSnapshot.IsBombWeaponAllowed(item.Column, item.ResourceId);
    }

    private Task LoadShopArtAsync()
    {
        if (!NetworkBombShopView.IsReady)
        {
            return Task.CompletedTask;
        }
        if (_shopArtLoadingTask == null || _shopArtLoadingTask.IsCompleted)
        {
            _shopArtLoadingTask = LoadShopArtInternalAsync();
        }
        return _shopArtLoadingTask;
    }

    private async Task LoadShopArtInternalAsync()
    {
        ResourceMgr resources = ResourceMgr.instance;
        for (int i = 0; i < _visibleShopItems.Count; i++)
        {
            BombEconomyService.ShopItem item = _visibleShopItems[i];
            if (_shopSprites.ContainsKey(item.ItemId))
            {
                continue;
            }
            try
            {
                string silhouetteId = await ResolveSilhouetteIdAsync(resources, item);
                if (!this || string.IsNullOrWhiteSpace(silhouetteId))
                {
                    continue;
                }
                Sprite sprite = await resources.LoadAsync<Sprite>(silhouetteId);
                if (!this || !sprite)
                {
                    if (sprite)
                    {
                        resources.Release<Sprite>(silhouetteId);
                    }
                    continue;
                }
                _shopSprites[item.ItemId] = sprite;
                _shopSpriteResourceIds[item.ItemId] = silhouetteId;
            }
            catch (Exception exception)
            {
                if (this)
                {
                    Debug.LogWarning(
                        "联机爆破商店剪影加载失败（" + item.ItemId + "）：" +
                        exception.Message,
                        this);
                }
            }
        }
        if (this && _shopOpen && _tabletView)
        {
            _tabletView.BindItems(_visibleShopItems, _shopSprites);
        }
    }

    private static async Task<string> ResolveSilhouetteIdAsync(
        ResourceMgr resources,
        BombEconomyService.ShopItem item)
    {
        if (item.Kind == BombShopItemKind.Armor)
        {
            return "ui.equipment.armor.silhouette";
        }
        if (item.Kind == BombShopItemKind.Helmet)
        {
            return "ui.equipment.helmet.silhouette";
        }
        if (item.Kind == BombShopItemKind.TacticalThrowable ||
            item.Kind == BombShopItemKind.DamageThrowable)
        {
            ThrowableWeaponDefinitionSO throwable =
                await resources.LoadAsync<ThrowableWeaponDefinitionSO>(item.ResourceId);
            if (!throwable)
            {
                return string.Empty;
            }
            string silhouetteId = throwable.Basic.SilhouetteResourceId;
            resources.Release<ThrowableWeaponDefinitionSO>(item.ResourceId);
            return silhouetteId;
        }
        if (item.ResourceId.StartsWith("weapon.", StringComparison.Ordinal) &&
            item.ResourceId.EndsWith(".data", StringComparison.Ordinal))
        {
            return item.ResourceId.Substring(
                0,
                item.ResourceId.Length - ".data".Length) + ".silhouette";
        }
        WeaponDefinitionSO weapon =
            await resources.LoadAsync<WeaponDefinitionSO>(item.ResourceId);
        if (!weapon)
        {
            return string.Empty;
        }
        string weaponSilhouetteId = weapon.Basic.SilhouetteResourceId;
        resources.Release<WeaponDefinitionSO>(item.ResourceId);
        return weaponSilhouetteId;
    }

    private void ReleaseShopArt()
    {
        ResourceMgr resources = ResourceMgr.instance;
        if (resources)
        {
            foreach (KeyValuePair<string, string> entry in _shopSpriteResourceIds)
            {
                resources.Release<Sprite>(entry.Value);
            }
        }
        _shopSprites.Clear();
        _shopSpriteResourceIds.Clear();
        _shopArtLoadingTask = null;
    }

    private void ReleasePresentation()
    {
        _previewStage?.Close();
        _previewStage = null;
        if (_tabletView)
        {
            _tabletView.ItemHovered -= HandleItemHovered;
            _tabletView.ItemHoverExited -= HandleItemExited;
            _tabletView.ItemClicked -= HandleItemClicked;
            _tabletView.CloseRequested -= HandleTabletCloseRequested;
        }
        _tabletView = null;
        if (_tabletInstance)
        {
            ResourceMgr.instance.ReleaseInstance(_tabletInstance);
            _tabletInstance = null;
        }
    }
}
