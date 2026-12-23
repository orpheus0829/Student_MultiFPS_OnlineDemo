using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[Serializable]
public sealed class WeaponRespawnLoadout
{
    public string PrimaryResourceId;
    public string SidearmResourceId;
    public bool RestoreOnRespawn;
}

[DefaultExecutionOrder(-50)]
[DisallowMultipleComponent]
public sealed class PlayerWeaponInventoryCtrl : MonoBehaviour
{
    public const string BombSlotResourceId = "objective.c4.slot";
    public const int PrimarySlot = 0;
    public const int SidearmSlot = 1;
    private const int FirearmSlotCount = 2;

    [Header("枪械栏")]
    [SerializeField, Min(2), InspectorName("枪械栏容量")] private int _slotCount = FirearmSlotCount;
    [SerializeField, ResourceId(typeof(WeaponDefinitionSO)), InspectorName("持有枪械数据 ID")]
    private List<string> _weaponResourceIds = new List<string>
    {
        "weapon.ak.data",
        "weapon.m1911.data"
    };

    [Header("动作执行")]
    [SerializeField, InspectorName("枪械动作")] private WeaponActionCtrl _weaponActionCtrl;
    [SerializeField, InspectorName("枪械表现")] private PlayerWeaponViewCtrl _weaponViewCtrl;

    private ResourceMgr _resourceMgr;
    private Task<bool> _prepareTask;
    private string _preparedWeaponResourceId;
    private string _preparedActionSetResourceId;
    private int _currentIndex;
    private int _pendingIndex = -1;
    private int _switchVersion;
    private bool _isSwitching;
    private int _pendingLoadoutConfigurations;
    private int _loadoutConfigurationVersion;
    private string _configuredPrimaryResourceId;
    private string _configuredSidearmResourceId;
    private bool _restoreConfiguredLoadoutOnRespawn;

    public event Action<int, string> ActiveSlotChanged;
    public event Action InventoryChanged;
    public event Action<bool> BombSelectionChanged;

    private void NotifyActiveSlotChanged()
    {
        InventoryChanged?.Invoke();
        ActiveSlotChanged?.Invoke(_currentIndex, CurrentWeaponResourceId);
    }

    public int SlotCount
    {
        get
        {
            return _slotCount;
        }
    }

    public IReadOnlyList<string> WeaponResourceIds
    {
        get
        {
            return _weaponResourceIds;
        }
    }

    public int CurrentIndex
    {
        get
        {
            return _currentIndex;
        }
    }

    public int CurrentWeaponIndex
    {
        get
        {
            return _currentIndex;
        }
    }

    public int ConfiguredWeaponCount
    {
        get
        {
            return GetUsableWeaponCount();
        }
    }

    public bool IsSwitching
    {
        get
        {
            return _isSwitching;
        }
    }

    public bool IsConfiguringLoadout
    {
        get
        {
            return _pendingLoadoutConfigurations > 0;
        }
    }

    public string CurrentWeaponResourceId
    {
        get
        {
            return IsIndexUsable(_currentIndex)
                ? _weaponResourceIds[_currentIndex]
                : string.Empty;
        }
    }

    public bool HasBombSlot
    {
        get
        {
            return FindBombSlotIndex() >= 0;
        }
    }

    public bool IsBombSelected
    {
        get
        {
            return IsBombSlotIndex(_currentIndex);
        }
    }

    public string PrimaryWeaponResourceId
    {
        get
        {
            return _weaponResourceIds != null && _weaponResourceIds.Count > 0
                ? _weaponResourceIds[0]
                : string.Empty;
        }
    }

    public string GetWeaponResourceId(int slot)
    {
        return IsIndexUsable(slot) ? _weaponResourceIds[slot] : string.Empty;
    }

    public int GetSlotForCategory(WeaponCategory category)
    {
        return IsSidearmCategory(category) ? SidearmSlot : PrimarySlot;
    }

    public int FindFirstEmptySlot()
    {
        int count = Mathf.Min(FirearmSlotCount, _weaponResourceIds.Count);
        for (int i = 0; i < count; i++)
        {
            if (!IsIndexUsable(i))
            {
                return i;
            }
        }
        return -1;
    }

    public async Task<bool> ConfigureBombLoadoutAsync(string pistolResourceId)
    {
        if (string.IsNullOrWhiteSpace(pistolResourceId) || !_weaponActionCtrl)
        {
            return false;
        }

        ResourceMgr resources = ResourceMgr.instance;
        WeaponDefinitionSO pistol = null;
        int configurationVersion = ++_loadoutConfigurationVersion;
        _pendingLoadoutConfigurations++;
        try
        {
            pistol = await GameplaySimulation.AwaitAsync(this, resources.LoadAsync<WeaponDefinitionSO>(pistolResourceId), "PlayerWeaponInventoryCtrl.await.1", abandonedAsset => { if (abandonedAsset && resources) resources.Release<WeaponDefinitionSO>(pistolResourceId); });
            if (!this || configurationVersion != _loadoutConfigurationVersion ||
                !pistol || !IsSidearmCategory(pistol.Basic.Category))
            {
                return false;
            }

            _switchVersion++;
            ReleasePreparedData();
            FinishSwitch(false);
            _slotCount = FirearmSlotCount;
            _weaponResourceIds = new List<string> { string.Empty, pistolResourceId };
            bool loaded = await GameplaySimulation.AwaitAsync(this, _weaponActionCtrl.LoadWeaponAsync(pistolResourceId), "PlayerWeaponInventoryCtrl.await.2");
            if (!this || configurationVersion != _loadoutConfigurationVersion || !loaded)
            {
                return false;
            }

            _currentIndex = SidearmSlot;
            _configuredPrimaryResourceId = string.Empty;
            _configuredSidearmResourceId = pistolResourceId;
            _restoreConfiguredLoadoutOnRespawn = false;
            NotifyActiveSlotChanged();
            return true;
        }
        finally
        {
            _pendingLoadoutConfigurations--;
            if (pistol)
            {
                resources.Release<WeaponDefinitionSO>(pistolResourceId);
            }
        }
    }

    public async Task<bool> ConfigureLoadoutAsync(
        string primaryResourceId,
        string pistolResourceId)
    {
        if (string.IsNullOrWhiteSpace(primaryResourceId) ||
            string.IsNullOrWhiteSpace(pistolResourceId) ||
            !_weaponActionCtrl)
        {
            return false;
        }

        ResourceMgr resources = ResourceMgr.instance;
        WeaponDefinitionSO primary = null;
        WeaponDefinitionSO pistol = null;
        _pendingLoadoutConfigurations++;
        try
        {
            primary = await GameplaySimulation.AwaitAsync(this, resources.LoadAsync<WeaponDefinitionSO>(primaryResourceId), "PlayerWeaponInventoryCtrl.await.3", abandonedAsset => { if (abandonedAsset && resources) resources.Release<WeaponDefinitionSO>(primaryResourceId); });
            pistol = await GameplaySimulation.AwaitAsync(this, resources.LoadAsync<WeaponDefinitionSO>(pistolResourceId), "PlayerWeaponInventoryCtrl.await.4", abandonedAsset => { if (abandonedAsset && resources) resources.Release<WeaponDefinitionSO>(pistolResourceId); });
            if (!this || !primary || !pistol ||
                IsSidearmCategory(primary.Basic.Category) ||
                !IsSidearmCategory(pistol.Basic.Category))
            {
                return false;
            }

            bool hadBomb = HasBombSlot;
            _switchVersion++;
            ReleasePreparedData();
            FinishSwitch(false);
            _slotCount = FirearmSlotCount + (hadBomb ? 1 : 0);
            _weaponResourceIds = new List<string>
            {
                primaryResourceId,
                pistolResourceId
            };
            if (hadBomb)
            {
                _weaponResourceIds.Add(BombSlotResourceId);
            }

            bool loaded = await GameplaySimulation.AwaitAsync(this, _weaponActionCtrl.LoadWeaponAsync(primaryResourceId), "PlayerWeaponInventoryCtrl.await.5");
            if (!this || !loaded)
            {
                return false;
            }

            _currentIndex = PrimarySlot;
            _configuredPrimaryResourceId = primaryResourceId;
            _configuredSidearmResourceId = pistolResourceId;
            _restoreConfiguredLoadoutOnRespawn = true;
            _weaponViewCtrl?.SetWeaponModelsVisible(true);
            BombSelectionChanged?.Invoke(false);
            NotifyActiveSlotChanged();
            return true;
        }
        finally
        {
            _pendingLoadoutConfigurations--;
            if (primary)
            {
                resources.Release<WeaponDefinitionSO>(primaryResourceId);
            }
            if (pistol)
            {
                resources.Release<WeaponDefinitionSO>(pistolResourceId);
            }
        }
    }

    public bool AddBombSlot()
    {
        if (HasBombSlot)
        {
            return true;
        }

        while (_weaponResourceIds.Count < FirearmSlotCount)
        {
            _weaponResourceIds.Add(string.Empty);
        }
        while (_weaponResourceIds.Count > FirearmSlotCount)
        {
            _weaponResourceIds.RemoveAt(_weaponResourceIds.Count - 1);
        }

        _weaponResourceIds.Add(BombSlotResourceId);
        _slotCount = FirearmSlotCount + 1;
        InventoryChanged?.Invoke();
        return true;
    }

    public bool TrySelectBomb()
    {
        int bombSlot = FindBombSlotIndex();
        return bombSlot >= 0 && TryEquipIndex(bombSlot);
    }

    public async Task<bool> RemoveBombSlotAsync()
    {
        int bombSlot = FindBombSlotIndex();
        if (bombSlot < 0)
        {
            return true;
        }

        bool wasSelected = bombSlot == _currentIndex;
        _weaponResourceIds.RemoveAt(bombSlot);
        _slotCount = FirearmSlotCount;
        InventoryChanged?.Invoke();
        if (!wasSelected)
        {
            return true;
        }

        _switchVersion++;
        ReleasePreparedData();
        FinishSwitch(false);
        int nextIndex = FindNextIndexFrom(bombSlot, 1);
        if (!IsIndexUsable(nextIndex) || !_weaponActionCtrl)
        {
            return false;
        }

        bool loaded = await GameplaySimulation.AwaitAsync(this, _weaponActionCtrl.LoadWeaponAsync(
            _weaponResourceIds[nextIndex]), "PlayerWeaponInventoryCtrl.await.6");
        if (!this || !loaded)
        {
            return false;
        }

        _currentIndex = nextIndex;
        _weaponViewCtrl?.SetWeaponModelsVisible(true);
        BombSelectionChanged?.Invoke(false);
        NotifyActiveSlotChanged();
        return true;
    }

    public async Task<bool> AddOrReplaceWeaponAsync(
        string weaponResourceId,
        bool isSidearm)
    {
        return await GameplaySimulation.AwaitAsync(this, AddOrReplaceWeaponByCategoryAsync(weaponResourceId), "PlayerWeaponInventoryCtrl.await.7");
    }

    public async Task<bool> AddOrReplaceWeaponAtAsync(
        string weaponResourceId,
        int slot)
    {
        if (string.IsNullOrWhiteSpace(weaponResourceId) || !_weaponActionCtrl)
        {
            return false;
        }

        ResourceMgr resources = ResourceMgr.instance;
        WeaponDefinitionSO weaponData = null;
        try
        {
            weaponData = await GameplaySimulation.AwaitAsync(this, resources.LoadAsync<WeaponDefinitionSO>(weaponResourceId), "PlayerWeaponInventoryCtrl.await.8", abandonedAsset => { if (abandonedAsset && resources) resources.Release<WeaponDefinitionSO>(weaponResourceId); });
            if (!this || !weaponData)
            {
                return false;
            }

            int categorySlot = GetSlotForCategory(weaponData.Basic.Category);
            if (slot != categorySlot)
            {
                Debug.LogWarning(
                    $"拒绝把 {weaponResourceId} 放入错误枪械槽 {slot}，" +
                    $"该武器只能使用槽 {categorySlot}。",
                    this);
                return false;
            }

            return await GameplaySimulation.AwaitAsync(this, ReplaceWeaponAtAsync(weaponResourceId, categorySlot), "PlayerWeaponInventoryCtrl.await.9");
        }
        finally
        {
            if (weaponData)
            {
                resources.Release<WeaponDefinitionSO>(weaponResourceId);
            }
        }
    }

    private async Task<bool> AddOrReplaceWeaponByCategoryAsync(string weaponResourceId)
    {
        ResourceMgr resources = ResourceMgr.instance;
        WeaponDefinitionSO weaponData = null;
        try
        {
            weaponData = await GameplaySimulation.AwaitAsync(this, resources.LoadAsync<WeaponDefinitionSO>(weaponResourceId), "PlayerWeaponInventoryCtrl.await.10", abandonedAsset => { if (abandonedAsset && resources) resources.Release<WeaponDefinitionSO>(weaponResourceId); });
            if (!this || !weaponData)
            {
                return false;
            }

            int slot = GetSlotForCategory(weaponData.Basic.Category);
            return await GameplaySimulation.AwaitAsync(this, ReplaceWeaponAtAsync(weaponResourceId, slot), "PlayerWeaponInventoryCtrl.await.11");
        }
        finally
        {
            if (weaponData)
            {
                resources.Release<WeaponDefinitionSO>(weaponResourceId);
            }
        }
    }

    private async Task<bool> ReplaceWeaponAtAsync(string weaponResourceId, int slot)
    {
        if (slot < PrimarySlot || slot > SidearmSlot)
        {
            return false;
        }

        bool hadBomb = HasBombSlot;
        _slotCount = FirearmSlotCount + (hadBomb ? 1 : 0);
        while (_weaponResourceIds.Count < _slotCount)
        {
            _weaponResourceIds.Add(string.Empty);
        }

        if (slot >= _weaponResourceIds.Count || slot >= _slotCount)
        {
            return false;
        }

        string previousResourceId = _weaponResourceIds[slot];
        _weaponResourceIds[slot] = weaponResourceId;
        _switchVersion++;
        ReleasePreparedData();
        FinishSwitch(false);
        bool loaded = await GameplaySimulation.AwaitAsync(this, _weaponActionCtrl.LoadWeaponAsync(weaponResourceId), "PlayerWeaponInventoryCtrl.await.12");
        if (!this || !loaded)
        {
            if (this) _weaponResourceIds[slot] = previousResourceId;
            return false;
        }

        _currentIndex = slot;
        NotifyActiveSlotChanged();
        return true;
    }

    public async Task<bool> RemoveCurrentPrimaryAsync(string pistolResourceId)
    {
        if (_currentIndex != 0 || !IsIndexUsable(0) ||
            string.IsNullOrWhiteSpace(pistolResourceId))
        {
            return false;
        }

        string removed = _weaponResourceIds[0];
        _weaponResourceIds[0] = string.Empty;
        bool loaded = await GameplaySimulation.AwaitAsync(this, _weaponActionCtrl.LoadWeaponAsync(pistolResourceId), "PlayerWeaponInventoryCtrl.await.13");
        if (!this || !loaded)
        {
            _weaponResourceIds[0] = removed;
            return false;
        }

        _currentIndex = 1;
        NotifyActiveSlotChanged();
        return true;
    }

    public async Task<bool> RemovePrimaryForElectrocutionAsync()
    {
        if (!IsIndexUsable(PrimarySlot) || !IsIndexUsable(SidearmSlot) ||
            _isSwitching || !_weaponActionCtrl)
        {
            return false;
        }
        string primary = _weaponResourceIds[PrimarySlot];
        string sidearm = _weaponResourceIds[SidearmSlot];
        _weaponResourceIds[PrimarySlot] = string.Empty;
        _switchVersion++;
        ReleasePreparedData();
        FinishSwitch(false);
        bool loaded = await GameplaySimulation.AwaitAsync(this,
            _weaponActionCtrl.LoadWeaponAsync(sidearm), "PlayerWeaponInventoryCtrl.await.electrocution");
        if (!this || !loaded)
        {
            if (this)
            {
                _weaponResourceIds[PrimarySlot] = primary;
            }
            return false;
        }
        _currentIndex = SidearmSlot;
        _weaponViewCtrl?.SetWeaponModelsVisible(true);
        BombSelectionChanged?.Invoke(false);
        NotifyActiveSlotChanged();
        return true;
    }
    public async Task<bool> RemoveCurrentWeaponAsync()
    {
        if (IsBombSelected || !IsIndexUsable(_currentIndex) ||
            GetUsableWeaponCount() <= 1 ||
            !_weaponActionCtrl)
        {
            return false;
        }

        int removedIndex = _currentIndex;
        string removedResourceId = _weaponResourceIds[removedIndex];
        _weaponResourceIds[removedIndex] = string.Empty;
        int nextIndex = FindNextIndexFrom(removedIndex, 1);
        if (!IsIndexUsable(nextIndex))
        {
            _weaponResourceIds[removedIndex] = removedResourceId;
            return false;
        }

        bool loaded = await GameplaySimulation.AwaitAsync(this, _weaponActionCtrl.LoadWeaponAsync(
            _weaponResourceIds[nextIndex]), "PlayerWeaponInventoryCtrl.await.14");
        if (!this || !loaded)
        {
            if (this)
            {
                _weaponResourceIds[removedIndex] = removedResourceId;
            }
            return false;
        }

        _currentIndex = nextIndex;
        NotifyActiveSlotChanged();
        return true;
    }

    public void ClearPrimaryOwnership()
    {
        if (!string.IsNullOrEmpty(PrimaryWeaponResourceId))
        {
            _weaponResourceIds[0] = string.Empty;
            InventoryChanged?.Invoke();
        }
    }

    public WeaponRespawnLoadout CaptureRespawnLoadout()
    {
        return new WeaponRespawnLoadout
        {
            PrimaryResourceId = _configuredPrimaryResourceId,
            SidearmResourceId = _configuredSidearmResourceId,
            RestoreOnRespawn = _restoreConfiguredLoadoutOnRespawn
        };
    }

    public void RestoreRespawnLoadout(WeaponRespawnLoadout state)
    {
        if (state == null ||
            (_configuredPrimaryResourceId == state.PrimaryResourceId &&
             _configuredSidearmResourceId == state.SidearmResourceId &&
             _restoreConfiguredLoadoutOnRespawn == state.RestoreOnRespawn)) return;
        _configuredPrimaryResourceId = state.PrimaryResourceId;
        _configuredSidearmResourceId = state.SidearmResourceId;
        _restoreConfiguredLoadoutOnRespawn = state.RestoreOnRespawn;
        InventoryChanged?.Invoke();
    }

    public async Task<bool> RestoreConfiguredLoadoutAsync()
    {
        if (!_restoreConfiguredLoadoutOnRespawn ||
            string.IsNullOrWhiteSpace(_configuredSidearmResourceId))
        {
            return false;
        }

        if (string.Equals(PrimaryWeaponResourceId,
                _configuredPrimaryResourceId, StringComparison.Ordinal) &&
            string.Equals(GetWeaponResourceId(SidearmSlot),
                _configuredSidearmResourceId, StringComparison.Ordinal))
        {
            return true;
        }

        return await GameplaySimulation.AwaitAsync(this, ConfigureLoadoutAsync(
            _configuredPrimaryResourceId, _configuredSidearmResourceId), "PlayerWeaponInventoryCtrl.await.15");
    }

    private void Awake()
    {
        if (!_weaponActionCtrl)
        {
            TryGetComponent(out _weaponActionCtrl);
        }
        if (!_weaponViewCtrl)
        {
            TryGetComponent(out _weaponViewCtrl);
        }

        TrimSlots();
        _currentIndex = FindInitialIndex();
        if (_weaponActionCtrl && GetUsableWeaponCount() > 0)
        {
            return;
        }

        Debug.LogError($"{name} 的枪械栏没有可用枪械或缺少枪械动作组件。", this);
        enabled = false;
    }

    private void OnEnable()
    {
        if (!_weaponActionCtrl)
        {
            return;
        }

        _weaponActionCtrl.ActionCompleted += HandleActionCompleted;
        _weaponActionCtrl.ActionCanceled += HandleActionCanceled;
    }

    private void OnDisable()
    {
        if (_weaponActionCtrl)
        {
            _weaponActionCtrl.ActionCompleted -= HandleActionCompleted;
            _weaponActionCtrl.ActionCanceled -= HandleActionCanceled;
        }

        _switchVersion++;
        ReleasePreparedData();
        FinishSwitch(false);
    }

    public bool TryEquipPrimaryOrSidearm()
    {
        int targetIndex = IsIndexUsable(PrimarySlot) ? PrimarySlot : SidearmSlot;
        return TryEquipIndex(targetIndex);
    }
    public bool TryCycle(int direction)
    {
        if (direction == 0 || GetUsableWeaponCount() <= 1)
        {
            return false;
        }

        return TryEquipIndex(FindNextIndex(direction > 0 ? 1 : -1));
    }

    public bool TryEquipIndex(int index)
    {
        if (!IsIndexUsable(index) || index == _currentIndex || _isSwitching ||
            !_weaponActionCtrl)
        {
            return false;
        }

        _weaponActionCtrl.CancelCurrentAction(
            WeaponActionCancelReason.WeaponChanged,
            true);
        _pendingIndex = index;
        _isSwitching = true;
        int switchVersion = ++_switchVersion;
        _prepareTask = PrepareSwitchAsync(_weaponResourceIds[index], switchVersion);

        if (IsBombSelected)
        {
            _ = ChangeWeaponAsync();
            return true;
        }

        if (!_weaponActionCtrl.TryStartAction(WeaponActionType.Holster))
        {
            _ = ChangeWeaponAsync();
        }

        return true;
    }

    public async Task<bool> InitializeSimulationSelectionAsync(int index)
    {
        if (!IsIndexUsable(index) || !_weaponActionCtrl)
        {
            return false;
        }
        _switchVersion++;
        ReleasePreparedData();
        FinishSwitch(false);
        string resourceId = _weaponResourceIds[index];
        if (!IsBombSlotResource(resourceId) && !await GameplaySimulation.AwaitAsync(this, _weaponActionCtrl.LoadWeaponAsync(resourceId), "PlayerWeaponInventoryCtrl.await.16"))
        {
            return false;
        }
        _currentIndex = index;
        _weaponActionCtrl.CancelCurrentAction(WeaponActionCancelReason.WeaponChanged, true);
        _weaponViewCtrl?.SetWeaponModelsVisible(!IsBombSlotResource(resourceId));
        BombSelectionChanged?.Invoke(IsBombSlotResource(resourceId));
        NotifyActiveSlotChanged();
        return true;
    }

    public Task PreparationTask
    {
        get { return _prepareTask ?? Task.CompletedTask; }
    }

    private async Task ChangeWeaponAsync()
    {
        int switchVersion = _switchVersion;
        int targetIndex = _pendingIndex;
        if (!IsIndexUsable(targetIndex))
        {
            FinishSwitch(false);
            return;
        }

        string resourceId = _weaponResourceIds[targetIndex];
        bool prepared = _prepareTask != null && await GameplaySimulation.AwaitAsync(this, _prepareTask, "PlayerWeaponInventoryCtrl.await.17");
        if (!this || !isActiveAndEnabled || switchVersion != _switchVersion)
        {
            return;
        }
        if (!prepared)
        {
            _weaponActionCtrl.TryStartAction(WeaponActionType.Equip);
            ReleasePreparedData();
            FinishSwitch(false);
            return;
        }

        if (IsBombSlotResource(resourceId))
        {
            _currentIndex = targetIndex;
            _pendingIndex = -1;
            _weaponViewCtrl?.SetWeaponModelsVisible(false);
            BombSelectionChanged?.Invoke(true);
            NotifyActiveSlotChanged();
            FinishSwitch(true);
            return;
        }

        bool loaded = await GameplaySimulation.AwaitAsync(this, _weaponActionCtrl.LoadWeaponAsync(resourceId), "PlayerWeaponInventoryCtrl.await.18");
        ReleasePreparedData();
        if (!this || !isActiveAndEnabled || switchVersion != _switchVersion)
        {
            return;
        }
        if (!loaded)
        {
            _weaponActionCtrl.TryStartAction(WeaponActionType.Equip);
            FinishSwitch(false);
            return;
        }

        _currentIndex = targetIndex;
        _pendingIndex = -1;
        _weaponViewCtrl?.SetWeaponModelsVisible(true);
        BombSelectionChanged?.Invoke(false);
        NotifyActiveSlotChanged();
        _weaponActionCtrl.CancelCurrentAction(WeaponActionCancelReason.WeaponChanged, true);
        _weaponActionCtrl.TryStartAction(WeaponActionType.Equip);
    }

    private void HandleActionCompleted(WeaponActionType actionType)
    {
        if (!_isSwitching)
        {
            return;
        }
        if (actionType == WeaponActionType.Holster)
        {
            _ = ChangeWeaponAsync();
        }
        else if (actionType == WeaponActionType.Equip)
        {
            FinishSwitch(true);
        }
    }

    private void HandleActionCanceled(
        WeaponActionType actionType,
        WeaponActionCancelReason reason)
    {
        if (_isSwitching && actionType == WeaponActionType.Equip)
        {
            FinishSwitch(true);
        }
    }

    private async Task<bool> PrepareSwitchAsync(string weaponResourceId, int switchVersion)
    {
        if (IsBombSlotResource(weaponResourceId))
        {
            return IsPreparationCurrent(switchVersion);
        }

        _resourceMgr = ResourceMgr.instance;
        try
        {
            WeaponDefinitionSO weaponData =
                await GameplaySimulation.AwaitAsync(this, _resourceMgr.LoadAsync<WeaponDefinitionSO>(weaponResourceId), "PlayerWeaponInventoryCtrl.await.19", abandonedAsset => { if (abandonedAsset && _resourceMgr) _resourceMgr.Release<WeaponDefinitionSO>(weaponResourceId); });
            if (!weaponData || !IsPreparationCurrent(switchVersion))
            {
                if (weaponData)
                {
                    _resourceMgr.Release<WeaponDefinitionSO>(weaponResourceId);
                }
                return false;
            }

            _preparedWeaponResourceId = weaponResourceId;
            string actionSetResourceId = weaponData.ActionSetResourceId;
            WeaponActionSetSO actionSet =
                await GameplaySimulation.AwaitAsync(this, _resourceMgr.LoadAsync<WeaponActionSetSO>(actionSetResourceId), "PlayerWeaponInventoryCtrl.await.20", abandonedAsset => { if (abandonedAsset && _resourceMgr) _resourceMgr.Release<WeaponActionSetSO>(actionSetResourceId); });
            if (!actionSet || !IsPreparationCurrent(switchVersion))
            {
                if (actionSet)
                {
                    _resourceMgr.Release<WeaponActionSetSO>(actionSetResourceId);
                }
                return false;
            }

            _preparedActionSetResourceId = actionSetResourceId;
            return !_weaponViewCtrl ||
                await GameplaySimulation.AwaitAsync(this, _weaponViewCtrl.PrepareWeaponViewsAsync(weaponData), "PlayerWeaponInventoryCtrl.await.21");
        }
        catch (Exception exception)
        {
            if (!(exception is OperationCanceledException) && IsPreparationCurrent(switchVersion))
            {
                Debug.LogWarning($"预载枪械 {weaponResourceId} 失败：{exception.Message}", this);
            }
            return false;
        }
    }

    private bool IsPreparationCurrent(int switchVersion)
    {
        return this && isActiveAndEnabled && _isSwitching &&
            switchVersion == _switchVersion;
    }

    private void ReleasePreparedData()
    {
        if (_resourceMgr)
        {
            if (!string.IsNullOrWhiteSpace(_preparedActionSetResourceId))
            {
                _resourceMgr.Release<WeaponActionSetSO>(_preparedActionSetResourceId);
            }
            if (!string.IsNullOrWhiteSpace(_preparedWeaponResourceId))
            {
                _resourceMgr.Release<WeaponDefinitionSO>(_preparedWeaponResourceId);
            }
        }

        _preparedActionSetResourceId = string.Empty;
        _preparedWeaponResourceId = string.Empty;
        _prepareTask = null;
    }

    private int FindInitialIndex()
    {
        string startingId = _weaponActionCtrl
            ? _weaponActionCtrl.StartingWeaponResourceId
            : string.Empty;
        for (int i = 0; i < _weaponResourceIds.Count; i++)
        {
            if (string.Equals(
                    _weaponResourceIds[i],
                    startingId,
                    StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return FindNextIndexFrom(-1, 1);
    }

    private int FindNextIndex(int direction)
    {
        return FindNextIndexFrom(_currentIndex, direction);
    }

    private int FindNextIndexFrom(int startIndex, int direction)
    {
        int count = Mathf.Min(_slotCount, _weaponResourceIds.Count);
        if (count <= 0)
        {
            return -1;
        }

        int index = startIndex;
        for (int i = 0; i < count; i++)
        {
            index = (index + direction + count) % count;
            if (IsIndexUsable(index))
            {
                return index;
            }
        }

        return -1;
    }

    private int FindBombSlotIndex()
    {
        int count = Mathf.Min(_slotCount, _weaponResourceIds.Count);
        for (int i = 0; i < count; i++)
        {
            if (IsBombSlotIndex(i))
            {
                return i;
            }
        }

        return -1;
    }

    private bool IsBombSlotIndex(int index)
    {
        return index >= 0 && index < _weaponResourceIds.Count &&
            IsBombSlotResource(_weaponResourceIds[index]);
    }

    private static bool IsBombSlotResource(string resourceId)
    {
        return string.Equals(
            resourceId,
            BombSlotResourceId,
            StringComparison.Ordinal);
    }

    private int GetUsableWeaponCount()
    {
        int usableCount = 0;
        int count = Mathf.Min(_slotCount, _weaponResourceIds.Count);
        for (int i = 0; i < count; i++)
        {
            if (IsIndexUsable(i))
            {
                usableCount++;
            }
        }

        return usableCount;
    }

    private bool IsIndexUsable(int index)
    {
        return index >= 0 &&
            index < _weaponResourceIds.Count &&
            index < _slotCount &&
            !string.IsNullOrWhiteSpace(_weaponResourceIds[index]);
    }

    private void FinishSwitch(bool keepCurrentIndex)
    {
        if (!keepCurrentIndex && _pendingIndex >= 0)
        {
            _pendingIndex = -1;
        }

        _isSwitching = false;
    }

    private void TrimSlots()
    {
        if (_weaponResourceIds == null)
        {
            _weaponResourceIds = new List<string>();
        }

        bool hadBomb = false;
        for (int i = 0; i < _weaponResourceIds.Count; i++)
        {
            if (IsBombSlotResource(_weaponResourceIds[i]))
            {
                hadBomb = true;
                break;
            }
        }

        _slotCount = FirearmSlotCount + (hadBomb ? 1 : 0);

        while (_weaponResourceIds.Count > _slotCount)
        {
            _weaponResourceIds.RemoveAt(_weaponResourceIds.Count - 1);
        }
        while (_weaponResourceIds.Count < _slotCount)
        {
            _weaponResourceIds.Add(string.Empty);
        }
        if (hadBomb)
        {
            _weaponResourceIds[_slotCount - 1] = BombSlotResourceId;
        }
    }

    public static bool IsSidearmCategory(WeaponCategory category)
    {
        return category == WeaponCategory.Pistol ||
            category == WeaponCategory.Revolver;
    }

    private void OnValidate()
    {
        TrimSlots();
    }
}

