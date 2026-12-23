using System;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerWeaponWorldInteractionCtrl : MonoBehaviour
{
    [Header("交互")]
    [SerializeField, Min(0f), InspectorName("丢出前向速度")] private float _dropForwardSpeed = 2f;
    [SerializeField, Min(0f), InspectorName("丢出向上速度")] private float _dropUpSpeed = 0.6f;
    [SerializeField, InspectorName("抛出角度 XYZ")] private Vector3 _throwEuler =
        new Vector3(45f, 45f, 45f);
    [SerializeField, InspectorName("原地放下角度 XYZ")] private Vector3 _placeEuler =
        new Vector3(45f, 45f, 45f);

    private PlayerActionCtrl _actionCtrl;
    private PlayerWeaponInventoryCtrl _inventory;
    private WeaponActionCtrl _weaponAction;
    private WeaponCombatCtrl _combat;
    private PlayerWeaponViewCtrl _view;
    private PlayerLifeCtrl _life;
    private bool _transactionBusy;
    private bool _deathDropPending;
    private float _weaponPickupLockedUntil;

    public bool IsBusy { get { return _transactionBusy || _deathDropPending; } }

    private void Awake()
    {
        TryGetComponent(out _actionCtrl);
        TryGetComponent(out _inventory);
        TryGetComponent(out _weaponAction);
        TryGetComponent(out _combat);
        TryGetComponent(out _view);
        TryGetComponent(out _life);
        if (!_actionCtrl || !_inventory || !_weaponAction || !_combat || !_view)
        {
            Debug.LogError($"{name} 的武器丢拾组件缺少玩家武器依赖。", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (_actionCtrl)
        {
            _actionCtrl.CommandReceived += HandleCommand;
        }
    }

    private void OnDisable()
    {
        if (_actionCtrl)
        {
            _actionCtrl.CommandReceived -= HandleCommand;
        }
    }

    public void Configure(
        bool preventSidearmDrop,
        float pickupDistance,
        float dropForwardSpeed,
        float dropUpSpeed)
    {
        _dropForwardSpeed = Mathf.Max(0f, dropForwardSpeed);
        _dropUpSpeed = Mathf.Max(0f, dropUpSpeed);
    }

    public bool IsWeaponPickupLocked
    {
        get { return GameplaySimulation.Time(this) < _weaponPickupLockedUntil; }
    }

    public bool CanPickUpWeapon(WeaponCategory category)
    {
        return !IsBusy && !IsWeaponPickupLocked && _inventory &&
            !(_life && _life.IsDead);
    }

    public Task<bool> TryAcquireDroppedWeaponAsync(
        string weaponResourceId,
        int magazineAmmo = -1,
        int reserveAmmo = -1)
    {
        if (IsWeaponPickupLocked)
        {
            return Task.FromResult(false);
        }
        return AcquireWeaponAsync(weaponResourceId, magazineAmmo, reserveAmmo, true);
    }

    public async Task<bool> TryAcquireWeaponAsync(
        string weaponResourceId,
        int magazineAmmo = -1,
        int reserveAmmo = -1,
        float replacedDropLifetimeSeconds = DroppedEquipmentEntity.DefaultLifetimeSeconds)
    {
        return await AcquireWeaponAsync(weaponResourceId, magazineAmmo, reserveAmmo, false,
            replacedDropLifetimeSeconds);
    }

    private async Task<bool> AcquireWeaponAsync(
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        bool isPickup,
        float replacedDropLifetimeSeconds = DroppedEquipmentEntity.DefaultLifetimeSeconds)
    {
        if (IsBusy || string.IsNullOrWhiteSpace(weaponResourceId))
        {
            return false;
        }

        _transactionBusy = true;
        ResourceMgr resources = ResourceMgr.instance;
        WeaponDefinitionSO newWeapon = null;
        DroppedEquipmentEntity replacedDrop = null;
        try
        {
            newWeapon = await GameplaySimulation.AwaitAsync(this, resources.LoadAsync<WeaponDefinitionSO>(weaponResourceId), "PlayerWeaponWorldInteractionCtrl.await.1", abandonedAsset => { if (abandonedAsset && resources) resources.Release<WeaponDefinitionSO>(weaponResourceId); });
            if (!this || !newWeapon)
            {
                return false;
            }

            int slot = _inventory.GetSlotForCategory(newWeapon.Basic.Category);
            if (_life && _life.IsDead) return false;
            string replacedResourceId = _inventory.GetWeaponResourceId(slot);
            if (!string.IsNullOrWhiteSpace(replacedResourceId))
            {
                replacedDrop = await GameplaySimulation.AwaitAsync(
                    this,
                    PrepareWeaponDropAsync(
                        replacedResourceId,
                        GetWeaponDropPlacement(WorldDropMode.Place,
                            transform.position + Vector3.up * 0.35f),
                        replacedDropLifetimeSeconds),
                    "PlayerWeaponWorldInteractionCtrl.await.replace-equipped",
                    DiscardPreparedDrop);
                if (!replacedDrop)
                {
                    return false;
                }
            }
            if (isPickup && IsWeaponPickupLocked)
            {
                DiscardPreparedDrop(replacedDrop);
                return false;
            }

            bool loaded = await GameplaySimulation.AwaitAsync(this, _inventory.AddOrReplaceWeaponAtAsync(
                weaponResourceId,
                slot), "PlayerWeaponWorldInteractionCtrl.await.3");
            if (!this || !loaded)
            {
                DiscardPreparedDrop(replacedDrop);
                return false;
            }

            if (magazineAmmo >= 0 || reserveAmmo >= 0)
            {
                _combat.SetCurrentAmmo(
                    magazineAmmo >= 0 ? magazineAmmo : newWeapon.Ammo.MagazineCapacity,
                    reserveAmmo >= 0 ? reserveAmmo : newWeapon.Ammo.StartingReserveAmmo);
            }
            if (replacedDrop) replacedDrop.Publish();
            return true;
        }
        catch (Exception exception)
        {
            if (!(exception is OperationCanceledException))
            {
                Debug.LogWarning($"取得武器 {weaponResourceId} 失败：{exception.Message}", this);
            }
            DiscardPreparedDrop(replacedDrop);
            return false;
        }
        finally
        {
            if (newWeapon)
            {
                resources.Release<WeaponDefinitionSO>(weaponResourceId);
            }
            _transactionBusy = false;
        }
    }

    private void HandleCommand(PlayerInputCommand command)
    {
        if (command.Phase != PlayerInputPhase.Started || IsBusy)
        {
            return;
        }

        if (command.Action == GJInputAction.DropWeapon)
        {
            _ = TryDropCurrentAsync();
        }
    }

    public void DropPrimaryOnDeath(bool transferOwnership)
    {
        if (_deathDropPending || !_inventory || !_combat || !_view || !_life || !_life.IsDead ||
            string.IsNullOrWhiteSpace(_inventory.PrimaryWeaponResourceId))
        {
            return;
        }

        _deathDropPending = true;
        _ = DropPrimaryOnDeathAsync(transferOwnership);
    }

    private async Task DropPrimaryOnDeathAsync(bool transferOwnership)
    {
        string primaryId = _inventory.PrimaryWeaponResourceId;
        GameplaySimulationContext sourceSimulation = GameplaySimulation.GetContext(this);
        DroppedEquipmentEntity dropped = null;
        try
        {
            dropped = await GameplaySimulation.AwaitAsync(this, PrepareWeaponDropAsync(primaryId,
                GetWeaponDropPlacement(WorldDropMode.Place,
                    transform.position + Vector3.up * 0.35f)), "PlayerWeaponWorldInteractionCtrl.await.4", DiscardPreparedDrop);
            if (!this || !_life || !_life.IsDead ||
                GameplaySimulation.GetContext(this) != sourceSimulation ||
                !string.Equals(_inventory.PrimaryWeaponResourceId, primaryId, StringComparison.Ordinal))
            {
                DiscardPreparedDrop(dropped);
                return;
            }
            if (dropped)
            {
                dropped.Publish();
                if (transferOwnership) _inventory.ClearPrimaryOwnership();
            }
        }
        catch (Exception exception)
        {
            DiscardPreparedDrop(dropped);
            if (!(exception is OperationCanceledException))
            {
                Debug.LogWarning($"{name} 死亡掉落主武器失败：{exception.Message}", this);
            }
        }
        finally
        {
            _deathDropPending = false;
        }
    }

    public async Task<bool> TryDropPrimaryForElectrocutionAsync(float pickupLockDuration)
    {
        _weaponPickupLockedUntil = Mathf.Max(_weaponPickupLockedUntil,
            GameplaySimulation.Time(this) + Mathf.Max(0f, pickupLockDuration));
        if (IsBusy || !_inventory || !_combat || !_view)
        {
            return false;
        }
        string resourceId = _inventory.PrimaryWeaponResourceId;
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            return false;
        }
        _transactionBusy = true;
        DroppedEquipmentEntity dropped = null;
        try
        {
            dropped = await GameplaySimulation.AwaitAsync(this, PrepareWeaponDropAsync(resourceId,
                GetWeaponDropPlacement(WorldDropMode.Throw, GetDropPosition())),
                "PlayerWeaponWorldInteractionCtrl.await.electrocution", DiscardPreparedDrop);
            if (!this || !dropped || _inventory.PrimaryWeaponResourceId != resourceId)
            {
                DiscardPreparedDrop(dropped);
                return false;
            }
            bool removed = await GameplaySimulation.AwaitAsync(this,
                _inventory.RemovePrimaryForElectrocutionAsync(),
                "PlayerWeaponWorldInteractionCtrl.await.electrocution.remove");
            if (!this || !removed)
            {
                DiscardPreparedDrop(dropped);
                return false;
            }
            dropped.Publish();
            return true;
        }
        catch (Exception exception)
        {
            DiscardPreparedDrop(dropped);
            if (!(exception is OperationCanceledException))
            {
                Debug.LogWarning($"电击缴械主武器失败：{exception.Message}", this);
            }
            return false;
        }
        finally
        {
            _transactionBusy = false;
        }
    }
    private async Task TryDropCurrentAsync()
    {
        if (_inventory.IsBombSelected || _weaponAction.IsBusy ||
            !_weaponAction.CurrentWeaponData ||
            !_view.ThirdPersonWeapon)
        {
            return;
        }

        WeaponCategory category = _weaponAction.CurrentWeaponData.Basic.Category;
        if (category == WeaponCategory.Melee ||
            IsSidearm(category))
        {
            return;
        }

        string resourceId = _inventory.CurrentWeaponResourceId;
        _transactionBusy = true;
        DroppedEquipmentEntity dropped = null;
        try
        {
            dropped = await GameplaySimulation.AwaitAsync(this, PrepareWeaponDropAsync(
                resourceId,
                GetWeaponDropPlacement(WorldDropMode.Throw, GetDropPosition())), "PlayerWeaponWorldInteractionCtrl.await.5", DiscardPreparedDrop);
            if (!dropped)
            {
                return;
            }

            if (!this || _inventory.CurrentWeaponResourceId != resourceId)
            {
                DiscardPreparedDrop(dropped);
                return;
            }

            bool removed = await GameplaySimulation.AwaitAsync(this, _inventory.RemoveCurrentWeaponAsync(), "PlayerWeaponWorldInteractionCtrl.await.6");
            if (!this || !removed)
            {
                DiscardPreparedDrop(dropped);
                return;
            }

            if (dropped) dropped.Publish();
        }
        catch (Exception exception)
        {
            if (!(exception is OperationCanceledException))
            {
                Debug.LogWarning($"丢弃武器 {resourceId} 失败：{exception.Message}", this);
            }
            if (dropped && !dropped.gameObject.activeSelf)
                DiscardPreparedDrop(dropped);
        }
        finally
        {
            _transactionBusy = false;
        }
    }

    private async Task<DroppedEquipmentEntity> PrepareWeaponDropAsync(
        string weaponResourceId,
        WorldDropPlacement placement,
        float lifetimeSeconds = DroppedEquipmentEntity.DefaultLifetimeSeconds)
    {
        ResourceMgr resources = ResourceMgr.instance;
        WeaponDefinitionSO weaponData = null;
        try
        {
            weaponData = await GameplaySimulation.AwaitAsync(this, resources.LoadAsync<WeaponDefinitionSO>(weaponResourceId), "PlayerWeaponWorldInteractionCtrl.await.7", abandonedAsset => { if (abandonedAsset && resources) resources.Release<WeaponDefinitionSO>(weaponResourceId); });
            if (!weaponData)
            {
                return null;
            }

            _combat.TryGetAmmo(weaponData, out int magazineAmmo, out int reserveAmmo);
            return await GameplaySimulation.AwaitAsync(this, DroppedEquipmentEntity.CreateFromResourceAsync(
                weaponResourceId, magazineAmmo, reserveAmmo,
                placement, false, this, lifetimeSeconds), "PlayerWeaponWorldInteractionCtrl.await.8", DiscardPreparedDrop);
        }
        finally
        {
            if (weaponData)
            {
                resources.Release<WeaponDefinitionSO>(weaponResourceId);
            }
        }
    }

    private static void DiscardPreparedDrop(DroppedEquipmentEntity dropped)
    {
        if (!dropped) return;
        dropped.gameObject.SetActive(false);
        Destroy(dropped.gameObject);
    }

    private WorldDropPlacement GetWeaponDropPlacement(
        WorldDropMode mode,
        Vector3 position)
    {
        if (mode == WorldDropMode.Place)
        {
            return WorldDropPlacement.Place(
                position, transform.rotation, _placeEuler);
        }

        return WorldDropPlacement.Throw(
            position, transform.rotation, _throwEuler, GetDropImpulse());
    }

    private Vector3 GetDropPosition()
    {
        return transform.position + Vector3.up * 1.1f + transform.forward * 0.7f;
    }

    private Vector3 GetDropImpulse()
    {
        return transform.forward * _dropForwardSpeed + Vector3.up * _dropUpSpeed;
    }

    private static bool IsSidearm(WeaponCategory category)
    {
        return category == WeaponCategory.Pistol || category == WeaponCategory.Revolver;
    }
}




