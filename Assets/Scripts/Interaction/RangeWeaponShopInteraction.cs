using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RangeWeaponShopInteraction : MonoBehaviour, IWorldInteraction
{
    private const string TabletResourceId = "ui.bomb_shop.tablet";
    private const string CatalogResourceId = "economy.bomb.shop_catalog";
    [SerializeField, Min(1f), InspectorName("替换装备清理秒数")]
    private float _replacedEquipmentLifetimeSeconds = 999f;

    private readonly Dictionary<GameObject, Session> _sessions =
        new Dictionary<GameObject, Session>();
    private readonly List<GameObject> _sessionKeys = new List<GameObject>();

    private void OnValidate()
    {
        _replacedEquipmentLifetimeSeconds = Mathf.Max(1f, _replacedEquipmentLifetimeSeconds);
    }

    public bool CanInteract(GameObject interactor)
    {
        return enabled && interactor && !_sessions.ContainsKey(interactor) &&
            interactor.GetComponent<PlayerWeaponWorldInteractionCtrl>();
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor))
        {
            return;
        }
        Session session = new Session(this, interactor);
        _sessions.Add(interactor, session);
        session.Open();
    }

    private void Update()
    {
        if (_sessions.Count == 0 || !InputMgr.instance ||
            !InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings) ||
            !RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity localPlayer))
        {
            return;
        }
        foreach (KeyValuePair<GameObject, Session> entry in _sessions)
        {
            if (IsInteractorOwnedBy(entry.Key, localPlayer))
            {
                entry.Value.RequestClose();
                return;
            }
        }
    }

    private void OnDisable()
    {
        CloseAllImmediately();
    }

    private void OnDestroy()
    {
        CloseAllImmediately();
    }

    public void CloseShop()
    {
        if (!RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity localPlayer))
        {
            return;
        }
        foreach (KeyValuePair<GameObject, Session> entry in _sessions)
        {
            if (IsInteractorOwnedBy(entry.Key, localPlayer))
            {
                entry.Value.RequestClose();
                return;
            }
        }
    }

    private bool IsSessionCurrent(Session session)
    {
        return session != null && session.Interactor &&
            _sessions.TryGetValue(session.Interactor, out Session current) &&
            ReferenceEquals(current, session);
    }

    private void BeginSessionClose(Session session)
    {
        if (IsSessionCurrent(session))
        {
            _sessions.Remove(session.Interactor);
        }
    }

    private void CloseAllImmediately()
    {
        _sessionKeys.Clear();
        foreach (KeyValuePair<GameObject, Session> entry in _sessions)
        {
            _sessionKeys.Add(entry.Key);
        }
        for (int i = 0; i < _sessionKeys.Count; i++)
        {
            if (_sessions.TryGetValue(_sessionKeys[i], out Session session))
            {
                session.Dispose();
            }
        }
        _sessions.Clear();
    }

    private static bool IsInteractorOwnedBy(
        GameObject interactor,
        RoomPlayerIdentity player)
    {
        if (!interactor || !player)
        {
            return false;
        }
        if (interactor == player.gameObject)
        {
            return true;
        }
        return interactor.GetComponentInParent<RoomPlayerIdentity>() == player;
    }

    private sealed class Session : IDisposable
    {
        private const int MinimumLoadingMilliseconds = 500;
        private const int CloseAnimationMilliseconds = 280;

        private readonly RangeWeaponShopInteraction _owner;
        private readonly GameplayModalSession _modal;
        private readonly PlayerWeaponInventoryCtrl _inventory;
        private readonly PlayerArmorCtrl _armor;
        private readonly PlayerEquipmentGrantCtrl _grant;
        private readonly List<BombEconomyService.ShopItem> _items =
            new List<BombEconomyService.ShopItem>();
        private readonly Dictionary<string, string> _resourceIds =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, Sprite> _sprites =
            new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _spriteResourceIds =
            new Dictionary<string, string>(StringComparer.Ordinal);

        private GameObject _tabletInstance;
        private BombShopTabletView _tablet;
        private BombShopPreviewStage _previewStage;
        private bool _opening;
        private bool _open;
        private bool _closing;
        private bool _purchasing;
        private bool _disposed;
        private int _generation;

        public GameObject Interactor { get; private set; }

        public Session(RangeWeaponShopInteraction owner, GameObject interactor)
        {
            _owner = owner;
            Interactor = interactor;
            _inventory = interactor.GetComponent<PlayerWeaponInventoryCtrl>();
            _armor = interactor.GetComponent<PlayerArmorCtrl>();
            _grant = PlayerEquipmentGrantCtrl.GetOrAdd(interactor);
            if (!_armor)
            {
                _armor = interactor.AddComponent<PlayerArmorCtrl>();
            }
            _modal = new GameplayModalSession(this, interactor);
        }

        public async void Open()
        {
            if (_opening || _open || _closing || _disposed)
            {
                return;
            }
            _opening = true;
            int generation = ++_generation;
            _modal.Acquire();
            Task minimumLoading = Task.Delay(MinimumLoadingMilliseconds);
            try
            {
                ResourceMgr resources = ResourceMgr.instance;
                GameObject tabletInstance = await resources.InstantiateAsync(
                    TabletResourceId);
                if (!IsCurrent(generation))
                {
                    if (tabletInstance)
                    {
                        resources.ReleaseInstance(tabletInstance);
                    }
                    return;
                }

                _tabletInstance = tabletInstance;
                _tablet = _tabletInstance
                    ? _tabletInstance.GetComponent<BombShopTabletView>()
                    : null;
                if (!_tablet)
                {
                    throw new InvalidOperationException(
                        "爆破商店平板缺少 BombShopTabletView。");
                }
                _tablet.ItemClicked += HandleItemClicked;
                _tablet.ItemHovered += HandleItemHovered;
                _tablet.ItemHoverExited += HandleItemHoverExited;
                _tablet.CloseRequested += RequestClose;
                _tablet.SetBalanceText(string.Empty);
                _tablet.Open(true, true);
                _open = true;

                await BuildCatalogAsync(generation);
                if (!IsCurrent(generation))
                {
                    return;
                }
                _tablet.BindItems(_items, _sprites, false);
                _ = LoadSilhouettesAsync(generation);

                BombShopPreviewStage previewStage = new BombShopPreviewStage(
                    _inventory,
                    _armor,
                    null);
                _previewStage = previewStage;
                bool previewReady = await previewStage.OpenAsync();
                await minimumLoading;
                if (!IsCurrent(generation))
                {
                    previewStage.Close();
                    if (ReferenceEquals(_previewStage, previewStage))
                    {
                        _previewStage = null;
                    }
                    return;
                }
                if (previewReady && previewStage.Texture)
                {
                    _tablet.SetMonitorTexture(previewStage.Texture);
                }
                _tablet.FinishLoading();
            }
            catch (Exception exception)
            {
                if (IsCurrent(generation))
                {
                    Debug.LogWarning(
                        "靶场武器商店打开失败：" + exception.Message,
                        _owner);
                    RequestClose();
                }
            }
            finally
            {
                if (!_disposed && generation == _generation)
                {
                    _opening = false;
                }
            }
        }

        public void RequestClose()
        {
            if (_closing || _disposed)
            {
                return;
            }
            _closing = true;
            _open = false;
            _opening = false;
            _generation++;
            _owner.BeginSessionClose(this);
            _previewStage?.Close();
            _previewStage = null;
            _modal.Release();
            if (_tablet)
            {
                _tablet.Close(false);
                _ = DisposeAfterCloseAnimationAsync();
            }
            else
            {
                Dispose();
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _open = false;
            _opening = false;
            _closing = true;
            _generation++;
            _owner.BeginSessionClose(this);
            _modal.Release();
            _previewStage?.Close();
            _previewStage = null;
            if (_tablet)
            {
                _tablet.ItemClicked -= HandleItemClicked;
                _tablet.ItemHovered -= HandleItemHovered;
                _tablet.ItemHoverExited -= HandleItemHoverExited;
                _tablet.CloseRequested -= RequestClose;
            }
            _tablet = null;

            ResourceMgr resources = ResourceMgr.instance;
            if (resources)
            {
                foreach (KeyValuePair<string, string> entry in _spriteResourceIds)
                {
                    resources.Release<Sprite>(entry.Value);
                }
                if (_tabletInstance)
                {
                    resources.ReleaseInstance(_tabletInstance);
                }
            }
            _tabletInstance = null;
            _spriteResourceIds.Clear();
            _sprites.Clear();
            _resourceIds.Clear();
            _items.Clear();
            Interactor = null;
        }

        private async Task DisposeAfterCloseAnimationAsync()
        {
            await Task.Delay(CloseAnimationMilliseconds);
            Dispose();
        }

        private async Task BuildCatalogAsync(int generation)
        {
            ResourceMgr resources = ResourceMgr.instance;
            BombShopCatalogSO catalog = await resources.LoadAsync<BombShopCatalogSO>(
                CatalogResourceId);
            if (!catalog)
            {
                throw new InvalidOperationException(
                    "找不到爆破商店目录 economy.bomb.shop_catalog");
            }
            try
            {
                if (!IsCurrent(generation))
                {
                    return;
                }
                IReadOnlyList<BombShopItemConfig> configuredItems = catalog.Items;
                for (int i = 0; i < configuredItems.Count; i++)
                {
                    BombShopItemConfig configured = configuredItems[i];
                    if (configured == null ||
                        string.IsNullOrWhiteSpace(configured.ItemId) ||
                        string.IsNullOrWhiteSpace(configured.ResourceId))
                    {
                        continue;
                    }
                    _items.Add(new BombEconomyService.ShopItem(
                        configured.ItemId,
                        configured.DisplayName,
                        configured.ResourceId,
                        0,
                        configured.Kind,
                        configured.Column));
                    _resourceIds[configured.ItemId] = configured.ResourceId;
                }
            }
            finally
            {
                resources.Release<BombShopCatalogSO>(CatalogResourceId);
            }
        }
        private async Task LoadSilhouettesAsync(int generation)
        {
            ResourceMgr resources = ResourceMgr.instance;
            for (int i = 0; i < _items.Count; i++)
            {
                if (!IsCurrent(generation))
                {
                    return;
                }
                BombEconomyService.ShopItem item = _items[i];
                string silhouetteId = await ResolveSilhouetteResourceIdAsync(
                    resources,
                    item);
                try
                {
                    Sprite sprite = await resources.LoadAsync<Sprite>(silhouetteId);
                    if (!IsCurrent(generation))
                    {
                        if (sprite)
                        {
                            resources.Release<Sprite>(silhouetteId);
                        }
                        return;
                    }
                    if (!sprite)
                    {
                        continue;
                    }
                    _sprites[item.ItemId] = sprite;
                    _spriteResourceIds[item.ItemId] = silhouetteId;
                    if (_tablet)
                    {
                        _tablet.BindItems(_items, _sprites, false);
                    }
                }
                catch (Exception exception)
                {
                    if (IsCurrent(generation))
                    {
                        Debug.LogWarning(
                            "靶场商店剪影加载失败（" + item.ItemId + "）：" +
                            exception.Message,
                            _owner);
                    }
                }
            }
        }

        private static async Task<string> ResolveSilhouetteResourceIdAsync(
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
            if (item.Kind != BombShopItemKind.TacticalThrowable &&
                item.Kind != BombShopItemKind.DamageThrowable)
            {
                return item.ResourceId.EndsWith(".data", StringComparison.Ordinal)
                    ? item.ResourceId.Substring(0, item.ResourceId.Length - 5) + ".silhouette"
                    : item.ResourceId + ".silhouette";
            }

            ThrowableWeaponDefinitionSO definition = null;
            try
            {
                definition = await resources.LoadAsync<ThrowableWeaponDefinitionSO>(
                    item.ResourceId);
                if (definition &&
                    !string.IsNullOrWhiteSpace(definition.Basic.SilhouetteResourceId))
                {
                    return definition.Basic.SilhouetteResourceId;
                }
            }
            finally
            {
                if (definition)
                {
                    resources.Release<ThrowableWeaponDefinitionSO>(item.ResourceId);
                }
            }
            return item.ResourceId.EndsWith(".data", StringComparison.Ordinal)
                ? item.ResourceId.Substring(0, item.ResourceId.Length - 5) + ".silhouette"
                : item.ResourceId + ".silhouette";
        }

        private async void HandleItemClicked(string itemId)
        {
            if (_purchasing || !_open || !_grant ||
                !_resourceIds.TryGetValue(itemId, out string resourceId))
            {
                return;
            }

            BombShopItemKind kind = GetItemKind(itemId);

            _purchasing = true;
            try
            {
                bool granted = await _grant.GrantAsync(
                    kind, resourceId,
                    replacedDropLifetimeSeconds: _owner._replacedEquipmentLifetimeSeconds);
                if (granted)
                {
                    _previewStage?.RefreshDefault();
                }
            }
            finally
            {
                _purchasing = false;
            }
        }

        private BombShopItemKind GetItemKind(string itemId)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].ItemId, itemId,
                    StringComparison.Ordinal))
                {
                    return _items[i].Kind;
                }
            }
            return BombShopItemKind.Primary;
        }

        private void HandleItemHovered(string itemId)
        {
            if (_previewStage == null || !_open)
            {
                return;
            }
            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(
                        _items[i].ItemId,
                        itemId,
                        StringComparison.Ordinal))
                {
                    _previewStage.SetHoveredItem(_items[i]);
                    return;
                }
            }
        }

        private void HandleItemHoverExited()
        {
            if (_open)
            {
                _previewStage?.RefreshDefault();
            }
        }

        private bool IsCurrent(int generation)
        {
            return !_disposed && !_closing && generation == _generation &&
                _owner && _owner.isActiveAndEnabled &&
                _owner.IsSessionCurrent(this);
        }
    }
}











