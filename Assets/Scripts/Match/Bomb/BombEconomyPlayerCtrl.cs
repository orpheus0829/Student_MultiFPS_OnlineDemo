using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public sealed class BombEconomyPlayerCtrl : MonoBehaviour
{
    private const string TabletResourceId = "ui.bomb_shop.tablet";
    private const int EcoReserve = 1400;
    private const int RushReserve = 650;
    private const int RushProtectionReserve = 250;
    private const int DefaultReserve = 800;
    private const int DefaultProtectionReserve = 450;

    private BombEconomyService _service;
    private BombEconomyService.Account _account;
    private MatchParticipant _participant;
    private PlayerInfo _playerInfo;
    private PlayerActionCtrl _actionCtrl;
    private PlayerWeaponInventoryCtrl _inventory;
    private WeaponCombatCtrl _combat;
    private PlayerWeaponViewCtrl _view;
    private PlayerArmorCtrl _armor;
    private PlayerWeaponWorldInteractionCtrl _worldInteraction;
    private PlayerEquipmentGrantCtrl _equipmentGrant;
    private PlayerCharacterModelCtrl _models;
    private readonly Dictionary<string, Sprite> _shopSprites =
        new Dictionary<string, Sprite>(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _shopSpriteResourceIds =
        new Dictionary<string, string>(StringComparer.Ordinal);
    private readonly List<BombEconomyService.ShopItem> _visibleShopItems =
        new List<BombEconomyService.ShopItem>();
    private BombShopPreviewStage _previewStage;
    private GameObject _tabletInstance;
    private BombShopTabletView _tabletView;
    private Task _shopArtLoadingTask;
    private string _hoveredItemId;
    private string _pistolResourceId = "weapon.m1911.data";
    private PlayerLoadoutSnapshot _loadoutSnapshot;
    private bool _shopOpen;
    private GameplayModalSession _shopModal;
    private bool _transactionBusy;
    private bool _autoBuyBusy;
    private bool _autoBuyRequested;
    private bool _loadoutReady;
    private bool _initialized;
    private bool _isLocal;
    private int _lastAutoBuyRound = int.MinValue;
    private int _lastAutoOpenedRound = int.MinValue;
    private int _loadingPlayedRound = int.MinValue;

    public bool IsActive { get { return _initialized && _service; } }
    public bool IsLoadoutReady { get { return _loadoutReady; } }

    public void Initialize(
        BombEconomyService service,
        MatchParticipant participant,
        string pistolResourceId)
    {
        _service = service;
        _participant = participant;
        _playerInfo = participant.Info;
        _isLocal = participant.IsLocalPlayer;
        _loadoutSnapshot = _isLocal && !participant.IsAI
            ? PlayerLoadoutProfileService.Instance.CreateSnapshot()
            : null;
        _pistolResourceId = string.IsNullOrWhiteSpace(pistolResourceId)
            ? _pistolResourceId : pistolResourceId;
        TryGetComponent(out _actionCtrl);
        TryGetComponent(out _inventory);
        TryGetComponent(out _combat);
        TryGetComponent(out _view);
        TryGetComponent(out _armor);
        TryGetComponent(out _worldInteraction);
        _equipmentGrant = PlayerEquipmentGrantCtrl.GetOrAdd(gameObject);
        TryGetComponent(out _models);
        if (!_armor) _armor = gameObject.AddComponent<PlayerArmorCtrl>();
        _account = _service.Bind(participant);
        if (_account != null)
        {
            _account.Changed -= HandleMoneyChanged;
            _account.Changed += HandleMoneyChanged;
        }
        _service.CatalogChanged -= HandleCatalogChanged;
        _service.CatalogChanged += HandleCatalogChanged;
        _service.BuyWindowOpened -= HandleBuyWindowOpened;
        _service.BuyWindowOpened += HandleBuyWindowOpened;
        _loadoutReady = false;
        _autoBuyRequested = false;
        _lastAutoBuyRound = int.MinValue;
        _lastAutoOpenedRound = int.MinValue;
        _loadingPlayedRound = int.MinValue;
        _initialized = true;
        RefreshVisibleShopItems();
        if (_actionCtrl)
        {
            _actionCtrl.CommandReceived -= HandleCommand;
            _actionCtrl.CommandReceived += HandleCommand;
        }
        if (_isLocal && _service.IsBuyWindowOpen)
        {
            HandleBuyWindowOpened(_service.BuyWindowRoundIndex);
        }
        _ = InitializeLoadoutAsync();
    }

    private async Task InitializeLoadoutAsync()
    {
        if (!_inventory)
        {
            return;
        }

        _loadoutReady = await _inventory.ConfigureBombLoadoutAsync(
            _pistolResourceId);
        PlayerThrowableCtrl throwable = GetComponent<PlayerThrowableCtrl>();
        bool throwableReady = false;
        if (_participant != null && _participant.IsAI)
        {
            throwableReady = await AIWeaponLoadoutSelector.ConfigureDeterministicThrowableLoadoutAsync(
                throwable, _participant.ParticipantId);
        }
        else if ((_loadoutSnapshot != null || _participant.Loadout != null) && throwable)
        {
            PlayerLoadoutSnapshot snapshot = _loadoutSnapshot ?? _participant.Loadout;
            throwableReady = await throwable.ConfigureLoadoutAsync(
                snapshot.BombTacticalThrowableResourceIds,
                snapshot.BombDamageThrowableResourceIds);
        }
        else
        {
            throwableReady = !throwable;
        }
        _loadoutReady = _loadoutReady && throwableReady;
        if (this && _loadoutReady && _participant != null &&
            _participant.IsAI)
        {
            AutoBuyForRound();
        }
    }

    private void OnDisable()
    {
        if (_actionCtrl) _actionCtrl.CommandReceived -= HandleCommand;
        CloseShop();
    }

    public void Shutdown()
    {
        _initialized = false;
        _autoBuyRequested = false;
        _loadoutReady = false;
        if (_service)
        {
            _service.CatalogChanged -= HandleCatalogChanged;
            _service.BuyWindowOpened -= HandleBuyWindowOpened;
        }
        if (_account != null)
        {
            _account.Changed -= HandleMoneyChanged;
        }
        if (_actionCtrl) _actionCtrl.CommandReceived -= HandleCommand;
        CloseShop();
        ReleaseShopArt();
        ReleasePresentation();
    }

    public void AutoBuyForRound()
    {
        if (GameplaySimulation.IsReplay(this))
        {
            return;
        }
        if (!_initialized || _participant == null || !_participant.IsAI ||
            !_service || !_service.IsBuyWindowOpen || _account == null)
        {
            return;
        }

        if (!_loadoutReady || _autoBuyBusy)
        {
            _autoBuyRequested = true;
            return;
        }

        if (_lastAutoBuyRound == _service.BuyWindowRoundIndex)
        {
            return;
        }

        _ = AutoBuyForRoundAsync();
    }

    private async Task AutoBuyForRoundAsync()
    {
        _autoBuyBusy = true;
        _autoBuyRequested = false;
        int round = _service.BuyWindowRoundIndex;
        try
        {
            AITacticalRole role = AITacticalCoordinator.GetRole(
                _participant.Slot);
            AIBombRoundPlan plan = AITacticalCoordinator.EnsureBombPlan(
                _participant.Team,
                round,
                _service.GetTeamMoneyRatio(_participant.Team),
                _participant.Team == _service.AttackerTeam);

            if (plan == AIBombRoundPlan.Eco)
            {
                await BuyEcoLoadoutAsync(role, round);
            }
            else if (plan == AIBombRoundPlan.RushA ||
                plan == AIBombRoundPlan.RushB)
            {
                await BuyRushLoadoutAsync(role, round);
            }
            else
            {
                await BuyDefaultLoadoutAsync(role, round);
            }

            if (this)
            {
                _lastAutoBuyRound = round;
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning(
                $"AI 自动购买失败：{exception.Message}",
                this);
        }
        finally
        {
            _autoBuyBusy = false;
            if (this && _autoBuyRequested)
            {
                AutoBuyForRound();
            }
        }
    }

    private async Task BuyEcoLoadoutAsync(AITacticalRole role, int round)
    {
        int reserve = EcoReserve + Mathf.Abs(_participant.Slot % 3) * 150;
        bool hasPrimary = !string.IsNullOrWhiteSpace(
            _inventory.PrimaryWeaponResourceId);
        if (hasPrimary)
        {
            await TryBuyEquipmentWithinBudgetAsync(
                BombShopItemKind.Armor,
                reserve);
            return;
        }

        if (role == AITacticalRole.Entry || role == AITacticalRole.Scout ||
            role == AITacticalRole.Lurker)
        {
            await TryBuySidearmWithinBudgetAsync(reserve, role, round);
        }
        else if (role == AITacticalRole.Support)
        {
            await TryBuyEquipmentWithinBudgetAsync(
                BombShopItemKind.Armor,
                reserve);
        }
    }

    private async Task BuyRushLoadoutAsync(AITacticalRole role, int round)
    {
        await TryBuyPrimaryWithinBudgetAsync(
            BombShopColumn.Light,
            RushReserve,
            role,
            round);
        await TryBuyEquipmentWithinBudgetAsync(
            BombShopItemKind.Armor,
            RushProtectionReserve);
        await TryBuyEquipmentWithinBudgetAsync(
            BombShopItemKind.Helmet,
            RushProtectionReserve);
        await TryBuyThrowableWithinBudgetAsync(BombShopItemKind.TacticalThrowable, 160, role, round);
        await TryBuyThrowableWithinBudgetAsync(BombShopItemKind.DamageThrowable, 220, role, round);
    }

    private async Task BuyDefaultLoadoutAsync(AITacticalRole role, int round)
    {
        BombShopColumn preferredColumn = GetPreferredColumn(role);
        int reserve = DefaultReserve;
        int protectionReserve = DefaultProtectionReserve;
        if (role == AITacticalRole.Anchor || role == AITacticalRole.Lurker)
        {
            reserve += 200;
            protectionReserve += 200;
        }

        await TryBuyPrimaryWithinBudgetAsync(
            preferredColumn,
            reserve,
            role,
            round);
        await TryBuyEquipmentWithinBudgetAsync(
            BombShopItemKind.Armor,
            protectionReserve);
        await TryBuyEquipmentWithinBudgetAsync(
            BombShopItemKind.Helmet,
            protectionReserve);
        await TryBuyThrowableWithinBudgetAsync(BombShopItemKind.TacticalThrowable, protectionReserve, role, round);
        await TryBuyThrowableWithinBudgetAsync(BombShopItemKind.DamageThrowable, protectionReserve + 60, role, round);
    }

    private async Task<bool> TryBuyPrimaryWithinBudgetAsync(
        BombShopColumn preferredColumn,
        int reserve,
        AITacticalRole role,
        int round)
    {
        if (!string.IsNullOrWhiteSpace(_inventory.PrimaryWeaponResourceId))
        {
            return true;
        }

        int spendingBudget = _account.Money - reserve;
        int columnIndex = (int)preferredColumn;
        while (columnIndex >= (int)BombShopColumn.Light)
        {
            BombShopColumn column = (BombShopColumn)columnIndex;
            if (TrySelectShopItem(
                    BombShopItemKind.Primary,
                    column,
                    spendingBudget,
                    role,
                    round,
                    string.Empty,
                    out BombEconomyService.ShopItem item))
            {
                return await TryPurchaseItemAsync(item);
            }

            columnIndex--;
        }

        return false;
    }

    private async Task<bool> TryBuySidearmWithinBudgetAsync(
        int reserve,
        AITacticalRole role,
        int round)
    {
        string currentSidearm = _inventory.GetWeaponResourceId(1);
        if (!TrySelectShopItem(
                BombShopItemKind.Sidearm,
                BombShopColumn.Pistol,
                _account.Money - reserve,
                role,
                round,
                currentSidearm,
                out BombEconomyService.ShopItem item))
        {
            return false;
        }

        return await TryPurchaseItemAsync(item);
    }

    private async Task<bool> TryBuyThrowableWithinBudgetAsync(
        BombShopItemKind kind, int reserve, AITacticalRole role, int round)
    {
        if (!TrySelectShopItem(kind, BombShopColumn.Throwable, _account.Money - reserve,
            role, round, string.Empty, out BombEconomyService.ShopItem item)) return false;
        return await TryPurchaseItemAsync(item);
    }

    private async Task<bool> TryBuyEquipmentWithinBudgetAsync(
        BombShopItemKind kind,
        int reserve)
    {
        if (!_service.TryGetShopItem(
                kind,
                out BombEconomyService.ShopItem item) ||
            _account.Money - item.Price < reserve)
        {
            return false;
        }

        return await TryPurchaseEquipmentAsync(kind);
    }

    private bool TrySelectShopItem(
        BombShopItemKind kind,
        BombShopColumn column,
        int spendingBudget,
        AITacticalRole role,
        int round,
        string excludedResourceId,
        out BombEconomyService.ShopItem selected)
    {
        int candidateCount = 0;
        for (int i = 0; i < _service.ShopItems.Count; i++)
        {
            BombEconomyService.ShopItem item = _service.ShopItems[i];
            if (IsPurchaseCandidate(
                    item,
                    kind,
                    column,
                    spendingBudget,
                    excludedResourceId))
            {
                candidateCount++;
            }
        }

        if (candidateCount <= 0)
        {
            selected = default;
            return false;
        }

        int seed = _participant.Slot * 31 + round * 17 + (int)role * 13;
        int selectedIndex = Mathf.Abs(seed % candidateCount);
        for (int i = 0; i < _service.ShopItems.Count; i++)
        {
            BombEconomyService.ShopItem item = _service.ShopItems[i];
            if (!IsPurchaseCandidate(
                    item,
                    kind,
                    column,
                    spendingBudget,
                    excludedResourceId))
            {
                continue;
            }

            if (selectedIndex == 0)
            {
                selected = item;
                return true;
            }

            selectedIndex--;
        }

        selected = default;
        return false;
    }

    private static bool IsPurchaseCandidate(
        BombEconomyService.ShopItem item,
        BombShopItemKind kind,
        BombShopColumn column,
        int spendingBudget,
        string excludedResourceId)
    {
        return item.Kind == kind &&
            item.Column == column &&
            item.Price <= spendingBudget &&
            !string.Equals(
                item.ResourceId,
                excludedResourceId,
                StringComparison.OrdinalIgnoreCase);
    }

    private static BombShopColumn GetPreferredColumn(AITacticalRole role)
    {
        switch (role)
        {
            case AITacticalRole.Entry:
                return BombShopColumn.Light;
            case AITacticalRole.Anchor:
            case AITacticalRole.Scout:
                return BombShopColumn.Heavy;
            case AITacticalRole.Support:
            case AITacticalRole.Lurker:
            default:
                return BombShopColumn.Medium;
        }
    }

    public bool TryOpenShop()
    {
        if (_shopOpen)
        {
            return true;
        }

        if (!_initialized || !_isLocal || !_service ||
            !_service.CanOpenShop(_participant))
        {
            return false;
        }

        _shopOpen = true;
        _actionCtrl?.Receive(new PlayerInputCommand(
            GJInputAction.Fire,
            PlayerInputPhase.Canceled));
        _actionCtrl?.Receive(new PlayerInputCommand(
            GJInputAction.Aim,
            PlayerInputPhase.Canceled));
        _actionCtrl?.Receive(new PlayerInputCommand(
            GJInputAction.Sprint,
            PlayerInputPhase.Canceled));
        _shopModal = new GameplayModalSession(this, gameObject);
        _shopModal.Acquire();
        _ = OpenPresentationAsync();
        return true;
    }

    private void HandleCommand(PlayerInputCommand command)
    {
        if (!_initialized || command.Phase != PlayerInputPhase.Started) return;
        switch (command.Action)
        {
            case GJInputAction.OpenShop:
                if (_isLocal) ToggleShop();
                break;
            case GJInputAction.Settings:
                if (_isLocal && _shopOpen) CloseShop();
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

    private void CloseShop()
    {
        if (!_shopOpen) return;
        _shopOpen = false;
        _shopModal?.Release();
        _shopModal = null;
        if (_tabletView)
        {
            _tabletView.Close(false);
        }
        _hoveredItemId = string.Empty;
    }

    public async Task<bool> TryPurchaseAsync(string itemId)
    {
        if (!_initialized || string.IsNullOrWhiteSpace(itemId))
        {
            return false;
        }

        for (int i = 0; i < _service.ShopItems.Count; i++)
        {
            BombEconomyService.ShopItem item = _service.ShopItems[i];
            if (string.Equals(item.ItemId, itemId, StringComparison.OrdinalIgnoreCase))
            {
                if (!CanAccessShopItem(item))
                {
                    return false;
                }
                return await TryPurchaseItemAsync(item);
            }
        }

        return false;
    }

    private async Task<bool> TryPurchaseItemAsync(BombEconomyService.ShopItem item)
    {
        if (!CanAccessShopItem(item))
        {
            return false;
        }
        if (item.Kind == BombShopItemKind.Armor)
        {
            return await TryPurchaseEquipmentAsync(BombShopItemKind.Armor);
        }
        if (item.Kind == BombShopItemKind.Helmet)
        {
            return await TryPurchaseEquipmentAsync(BombShopItemKind.Helmet);
        }
        if (_transactionBusy || !_service.TrySpend(_playerInfo, item.Price))
        {
            return false;
        }

        if (item.Kind == BombShopItemKind.TacticalThrowable ||
            item.Kind == BombShopItemKind.DamageThrowable)
        {
            bool success = await AddThrowablePurchaseAsync(item);
            if (!success) _service.Refund(_playerInfo, item.Price);
            return success;
        }

        RecordPurchase(item);

        _transactionBusy = true;
        try
        {
            bool success = _equipmentGrant && await _equipmentGrant.GrantAsync(
                item.Kind,
                item.ResourceId);
            if (!success)
            {
                _service.Refund(_playerInfo, item.Price);
                return false;
            }

            _previewStage?.RefreshDefault();
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"购买武器 {item.Name} 失败：{exception.Message}", this);
            _service.Refund(_playerInfo, item.Price);
            return false;
        }
        finally
        {
            _transactionBusy = false;
        }
    }

    private async Task<bool> AddThrowablePurchaseAsync(BombEconomyService.ShopItem item)
    {
        if (_transactionBusy || !_equipmentGrant)
        {
            return false;
        }
        _transactionBusy = true;
        try
        {
            bool ready = await _equipmentGrant.GrantAsync(
                item.Kind,
                item.ResourceId);
            if (ready)
            {
                RecordPurchase(item);
            }
            return ready;
        }
        finally
        {
            _transactionBusy = false;
        }
    }
    private async Task<bool> TryPurchaseEquipmentAsync(BombShopItemKind kind)
    {
        if (_transactionBusy || !_service.TryGetShopItem(kind, out BombEconomyService.ShopItem item))
        {
            return false;
        }
        if (kind == BombShopItemKind.Armor &&
            _armor.Armor >= _armor.MaximumArmor)
        {
            return false;
        }
        if (kind == BombShopItemKind.Helmet &&
            _armor.HasHelmet &&
            _armor.HelmetDurability >= _armor.MaximumHelmetDurability)
        {
            return false;
        }
        if (!_service.TrySpend(_playerInfo, item.Price))
        {
            return false;
        }

        RecordPurchase(item);

        _transactionBusy = true;
        try
        {
            bool acquired = _equipmentGrant && await _equipmentGrant.GrantAsync(
                kind,
                item.ResourceId);
            if (!this || !acquired)
            {
                _service.Refund(_playerInfo, item.Price);
                return false;
            }

            _previewStage?.RefreshDefault();
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"购买装备 {item.Name} 失败：{exception.Message}", this);
            _service.Refund(_playerInfo, item.Price);
            return false;
        }
        finally
        {
            _transactionBusy = false;
        }
    }

    public void ClearEquipmentOnDeath()
    {
        if (_armor)
        {
            _armor.ClearEquipment();
        }
    }

    public void ResetForSideSwap()
    {
        if (!_initialized || !_inventory)
        {
            return;
        }
        CloseShop();
        _armor?.ClearEquipment();
        _loadoutReady = false;
        _autoBuyRequested = false;
        _ = ResetForSideSwapAsync();
    }

    private async Task ResetForSideSwapAsync()
    {
        while (this && _initialized && (_transactionBusy || _autoBuyBusy ||
            _worldInteraction && _worldInteraction.IsBusy ||
            _inventory.IsConfiguringLoadout || _inventory.IsSwitching))
        {
            await Task.Yield();
        }
        if (!this || !_initialized)
        {
            return;
        }
        bool ready = await _inventory.ConfigureBombLoadoutAsync(_pistolResourceId);
        if (!this || !_initialized)
        {
            return;
        }
        _loadoutReady = ready;
    }

    private void RecordPurchase(BombEconomyService.ShopItem item)
    {
        GameplaySimulation.RecordOperation(this, new GameplayOperation
        {
            Kind = GameplayOperationKind.Purchase,
            ResourceId = item.ResourceId,
            TargetId = item.ItemId,
            IntValue = (int)item.Kind
        });
    }

    public void PrepareForRound()
    {
        if (_inventory && string.IsNullOrWhiteSpace(_inventory.PrimaryWeaponResourceId))
        {
            _ = _inventory.AddOrReplaceWeaponAsync(_pistolResourceId, true);
        }
    }

    private void HandleCatalogChanged()
    {
        RefreshVisibleShopItems();
        if (_shopOpen)
        {
            _ = LoadShopArtAsync();
        }
    }

    private void HandleMoneyChanged(int money)
    {
        _tabletView?.SetBalance(money);
    }

    private void HandleBuyWindowOpened(int roundIndex)
    {
        if (!_isLocal || roundIndex == _lastAutoOpenedRound)
        {
            return;
        }
        if (TryOpenShop())
        {
            _lastAutoOpenedRound = roundIndex;
        }
    }

    private async Task OpenPresentationAsync()
    {
        int roundIndex = _service ? _service.BuyWindowRoundIndex : -1;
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
                Debug.LogError("爆破商店平板加载失败：" + exception.Message, this);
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

        _tabletView.SetBalance(_account.Money);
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

        _previewStage = new BombShopPreviewStage(_inventory, _armor, _service);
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
        _ = PurchaseFromTabletAsync(itemId);
    }

    private void HandleTabletCloseRequested()
    {
        if (_isLocal && _shopOpen)
        {
            CloseShop();
        }
    }

    private async Task PurchaseFromTabletAsync(string itemId)
    {
        await TryPurchaseAsync(itemId);
        if (!this || !_tabletView)
        {
            return;
        }
        _tabletView.SetBalance(_account.Money);
        _previewStage?.RefreshDefault();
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

    private Task LoadShopArtAsync()
    {
        if (!_service)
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
                        "爆破商店剪影加载失败（" + item.ItemId + "）：" +
                        exception.Message,
                        this);
                }
            }
        }
        if (this && _shopOpen && _tabletView && _service)
        {
            _tabletView.BindItems(_visibleShopItems, _shopSprites);
        }
    }

    public void ApplyLoadoutSnapshot(PlayerLoadoutSnapshot snapshot)
    {
        if (_participant != null && _participant.IsAI)
        {
            return;
        }
        _loadoutSnapshot = snapshot;
        RefreshVisibleShopItems();
        if (_shopOpen && _tabletView)
        {
            _tabletView.BindItems(_visibleShopItems, _shopSprites);
        }
    }

    private void RefreshVisibleShopItems()
    {
        _visibleShopItems.Clear();
        if (!_service)
        {
            return;
        }
        for (int i = 0; i < _service.ShopItems.Count; i++)
        {
            BombEconomyService.ShopItem item = _service.ShopItems[i];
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
        return _loadoutSnapshot.IsBombWeaponAllowed(
            item.Column,
            item.ResourceId);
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
            ThrowableWeaponDefinitionSO throwable = await resources.LoadAsync<ThrowableWeaponDefinitionSO>(item.ResourceId);
            if (!throwable) return string.Empty;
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
        if (item.Kind == BombShopItemKind.Armor ||
            item.Kind == BombShopItemKind.Helmet)
        {
            BombEquipmentDefinitionSO equipment =
                await resources.LoadAsync<BombEquipmentDefinitionSO>(item.ResourceId);
            if (!equipment)
            {
                return string.Empty;
            }
            string silhouetteId = equipment.SilhouetteResourceId;
            resources.Release<BombEquipmentDefinitionSO>(item.ResourceId);
            return silhouetteId;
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
        foreach (KeyValuePair<string, string> entry in _shopSpriteResourceIds)
        {
            resources.Release<Sprite>(entry.Value);
        }
        _shopSprites.Clear();
        _shopSpriteResourceIds.Clear();
    }

    private void OnGUI()
    {
        if (!_isLocal || !_initialized || !_shopOpen) return;
        if (!_service.IsBuyWindowOpen)
        {
            CloseShop();
        }
    }

    private void DrawShop()
    {
        Rect panel = new Rect(36f, 32f, Screen.width - 72f, Screen.height - 64f);
        Color previousColor = GUI.color;
        GUI.color = new Color(0.025f, 0.03f, 0.038f, 0.98f);
        GUI.Box(panel, GUIContent.none);
        GUI.color = previousColor;

        GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 28,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        GUIStyle balanceStyle = new GUIStyle(titleStyle)
        {
            alignment = TextAnchor.MiddleRight
        };
        GUI.Label(new Rect(panel.x + 24f, panel.y + 12f, 320f, 44f),
            "赏金爆破 · 装备商店", titleStyle);
        GUI.Label(new Rect(panel.xMax - 330f, panel.y + 12f, 300f, 44f),
            $"余额  ${_account.Money}", balanceStyle);

        float contentTop = panel.y + 68f;
        float contentHeight = panel.height - 116f;
        float previewWidth = Mathf.Clamp(panel.width * 0.31f, 360f, 560f);
        Rect previewRect = new Rect(
            panel.x + 18f,
            contentTop,
            previewWidth,
            contentHeight);
        GUI.Box(previewRect, GUIContent.none);
        if (_previewStage != null && _previewStage.Texture)
        {
            GUI.DrawTexture(previewRect, _previewStage.Texture, ScaleMode.ScaleToFit, true);
        }
        GUI.Label(new Rect(previewRect.x + 18f, previewRect.yMax - 42f,
            previewRect.width - 36f, 28f),
            "人物预览　　　　　　　　　装备箱预览");

        Rect gridRect = new Rect(
            previewRect.xMax + 18f,
            contentTop,
            panel.xMax - previewRect.xMax - 36f,
            contentHeight);
        string[] columnNames = { "手枪", "轻型", "中型", "重型", "防护装备" };
        BombShopColumn[] columns =
        {
            BombShopColumn.Pistol,
            BombShopColumn.Light,
            BombShopColumn.Medium,
            BombShopColumn.Heavy,
            BombShopColumn.Protection
        };
        float gap = 10f;
        float columnWidth = (gridRect.width - gap * (columns.Length - 1)) /
            columns.Length;
        BombEconomyService.ShopItem? hovered = null;
        Vector2 pointerPosition = Event.current.mousePosition;
        if (Mouse.current != null)
        {
            pointerPosition = Mouse.current.position.ReadValue();
            pointerPosition.y = Screen.height - pointerPosition.y;
        }
        for (int columnIndex = 0; columnIndex < columns.Length; columnIndex++)
        {
            float x = gridRect.x + columnIndex * (columnWidth + gap);
            GUIStyle headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 20,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            GUI.Label(new Rect(x, gridRect.y, columnWidth, 34f),
                columnNames[columnIndex], headerStyle);

            int row = 0;
            for (int itemIndex = 0; itemIndex < _service.ShopItems.Count; itemIndex++)
            {
                BombEconomyService.ShopItem item = _service.ShopItems[itemIndex];
                if (item.Column != columns[columnIndex])
                {
                    continue;
                }

                Rect itemRect = new Rect(
                    x,
                    gridRect.y + 40f + row * 150f,
                    columnWidth,
                    138f);
                bool isHovered = itemRect.Contains(pointerPosition);
                if (isHovered)
                {
                    hovered = item;
                }
                DrawShopItem(itemRect, item, isHovered);
                row++;
            }
        }

        string hoveredId = hovered.HasValue ? hovered.Value.ItemId : string.Empty;
        if (!string.Equals(_hoveredItemId, hoveredId, StringComparison.Ordinal))
        {
            _hoveredItemId = hoveredId;
            if (hovered.HasValue)
            {
                _previewStage?.SetHoveredItem(hovered.Value);
            }
            else
            {
                _previewStage?.RefreshDefault();
            }
        }

        GUI.Label(new Rect(panel.x + 24f, panel.yMax - 40f,
            panel.width - 48f, 28f),
            "B 关闭商店　　G 丢弃当前武器　　F 拾取地面武器　　爆破模式手枪不可丢弃");
    }

    private void DrawShopItem(
        Rect rect,
        BombEconomyService.ShopItem item,
        bool isHovered)
    {
        Color previousBackground = GUI.backgroundColor;
        GUI.backgroundColor = isHovered
            ? new Color(0.95f, 0.66f, 0.18f, 1f)
            : new Color(0.18f, 0.22f, 0.28f, 1f);
        if (GUI.Button(rect, GUIContent.none))
        {
            _ = TryPurchaseItemAsync(item);
        }
        GUI.backgroundColor = previousBackground;

        GUIStyle nameStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 16,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.UpperCenter
        };
        GUIStyle priceStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 17,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.LowerCenter
        };
        GUI.Label(new Rect(rect.x + 5f, rect.y + 7f, rect.width - 10f, 24f),
            item.Name, nameStyle);
        if (_shopSprites.TryGetValue(item.ItemId, out Sprite sprite) && sprite)
        {
            GUI.DrawTexture(
                new Rect(rect.x + 12f, rect.y + 34f, rect.width - 24f, 70f),
                sprite.texture,
                ScaleMode.ScaleToFit,
                true);
        }
        GUI.Label(new Rect(rect.x + 5f, rect.yMax - 31f, rect.width - 10f, 24f),
            "$" + item.Price,
            priceStyle);
    }
}




