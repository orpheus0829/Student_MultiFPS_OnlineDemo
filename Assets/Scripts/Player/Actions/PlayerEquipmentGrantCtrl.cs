using System;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerEquipmentGrantCtrl : MonoBehaviour
{
    private PlayerWeaponWorldInteractionCtrl _worldInteraction;
    private PlayerArmorCtrl _armor;
    private PlayerThrowableCtrl _throwable;

    public static PlayerEquipmentGrantCtrl GetOrAdd(GameObject target)
    {
        if (!target)
        {
            return null;
        }
        PlayerEquipmentGrantCtrl grant = target.GetComponent<PlayerEquipmentGrantCtrl>();
        return grant ? grant : target.AddComponent<PlayerEquipmentGrantCtrl>();
    }

    private void Awake()
    {
        CacheDependencies();
    }

    private void CacheDependencies()
    {
        if (!_worldInteraction) TryGetComponent(out _worldInteraction);
        if (!_armor) TryGetComponent(out _armor);
        if (!_throwable) TryGetComponent(out _throwable);
    }

    public async Task<bool> GrantAsync(
        BombShopItemKind kind,
        string resourceId,
        int magazineAmmo = -1,
        int reserveAmmo = -1,
        float replacedDropLifetimeSeconds = DroppedEquipmentEntity.DefaultLifetimeSeconds)
    {
        CacheDependencies();
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            return false;
        }

        if (kind == BombShopItemKind.Armor || kind == BombShopItemKind.Helmet)
        {
            return await GrantProtectionAsync(resourceId);
        }
        if (kind == BombShopItemKind.TacticalThrowable ||
            kind == BombShopItemKind.DamageThrowable)
        {
            return await GrantThrowableAsync(kind, resourceId, replacedDropLifetimeSeconds);
        }
        if (kind == BombShopItemKind.Sidearm || kind == BombShopItemKind.Primary)
        {
            return await GrantWeaponAsync(
                resourceId,
                magazineAmmo,
                reserveAmmo,
                replacedDropLifetimeSeconds);
        }
        return false;
    }

    public Task<bool> GrantWeaponPickupAsync(
        string resourceId,
        int magazineAmmo = -1,
        int reserveAmmo = -1)
    {
        CacheDependencies();
        if (!_worldInteraction || string.IsNullOrWhiteSpace(resourceId))
        {
            return Task.FromResult(false);
        }
        return _worldInteraction.TryAcquireDroppedWeaponAsync(
            resourceId,
            magazineAmmo,
            reserveAmmo);
    }

    public async Task<bool> GrantProtectionAsync(string resourceId)
    {
        CacheDependencies();
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            return false;
        }
        if (!_armor)
        {
            _armor = gameObject.AddComponent<PlayerArmorCtrl>();
        }

        ResourceMgr resources = ResourceMgr.instance;
        if (!resources)
        {
            return false;
        }
        BombEquipmentDefinitionSO equipment = null;
        try
        {
            equipment = await GameplaySimulation.AwaitAsync(
                this,
                resources.LoadAsync<BombEquipmentDefinitionSO>(resourceId),
                "equipment.grant.protection",
                loaded =>
                {
                    if (loaded && resources)
                    {
                        resources.Release<BombEquipmentDefinitionSO>(resourceId);
                    }
                });
            if (!this || !equipment)
            {
                return false;
            }
            if (equipment.Kind == BombEquipmentKind.Armor)
            {
                _armor.EquipArmor(
                    equipment.ArmorCapacity,
                    equipment.BodyAbsorption);
            }
            else
            {
                _armor.EquipHelmet(equipment.HeadAbsorption, equipment.HelmetDurability);
            }
            return true;
        }
        finally
        {
            if (equipment)
            {
                resources.Release<BombEquipmentDefinitionSO>(resourceId);
            }
        }
    }

    public Task<bool> GrantThrowablePickupAsync(string resourceId)
    {
        return ReceiveThrowableAsync(resourceId, null, true);
    }

    public Task<bool> GrantThrowableAsync(
        BombShopItemKind kind,
        string resourceId,
        float replacedDropLifetimeSeconds = DroppedEquipmentEntity.DefaultLifetimeSeconds)
    {
        if (kind == BombShopItemKind.TacticalThrowable)
            return ReceiveThrowableAsync(resourceId, ThrowableCategory.Tactical, true, replacedDropLifetimeSeconds);
        if (kind == BombShopItemKind.DamageThrowable)
            return ReceiveThrowableAsync(resourceId, ThrowableCategory.Damage, true, replacedDropLifetimeSeconds);
        return Task.FromResult(false);
    }

    private async Task<bool> ReceiveThrowableAsync(
        string resourceId, ThrowableCategory? category, bool dropWhenFull,
        float replacedDropLifetimeSeconds = DroppedEquipmentEntity.DefaultLifetimeSeconds)
    {
        CacheDependencies();
        ResourceMgr resources = ResourceMgr.instance;
        if (!resources || !_throwable || string.IsNullOrWhiteSpace(resourceId))
        {
            return false;
        }
        ThrowableWeaponDefinitionSO definition = null;
        var preparedDrops = new System.Collections.Generic.List<DroppedEquipmentEntity>();
        try
        {
            definition = await resources.LoadAsync<ThrowableWeaponDefinitionSO>(resourceId);
            if (!this || !_throwable || !_throwable.IsPrepared || !definition ||
                (category.HasValue && definition.Category != category.Value))
            {
                return false;
            }
            bool hasCapacity = _throwable.CanReceiveThrowable(
                resourceId, definition.Category, definition.CarryCount);
            if (hasCapacity)
            {
                bool received = await _throwable.TryReceiveThrowableAsync(resourceId, definition);
                if (received || !_throwable || _throwable.CanReceiveThrowable(
                    resourceId, definition.Category, definition.CarryCount)) return received;
            }
            if (!this || !dropWhenFull || !isActiveAndEnabled ||
                !_throwable.CanPickUpThrowable(resourceId, definition.Category, definition.CarryCount) ||
                definition.CarryCount <= 0 ||
                !_throwable.TryGetThrowableToReplace(resourceId, definition.Category,
                    definition.CarryCount, out string replacedResourceId,
                    out ThrowableWeaponDefinitionSO replacedDefinition, out int replacedCount))
            {
                return false;
            }

            for (int index = 0; index < replacedCount; index++)
            {
                float horizontalOffset = (index - (replacedCount - 1) * 0.5f) * 0.3f;
                Vector3 position = transform.position + Vector3.right * horizontalOffset +
                    Vector3.up * 0.35f;
                DroppedEquipmentEntity dropped = await DroppedEquipmentEntity.CreateThrowableFromResourceAsync(
                    replacedResourceId, replacedDefinition, this, position, transform.rotation, false,
                    replacedDropLifetimeSeconds);
                if (!dropped)
                {
                    DiscardPreparedDrops(preparedDrops);
                    return false;
                }
                preparedDrops.Add(dropped);
            }

            bool replaced = await _throwable.ReplaceThrowableAsync(
                resourceId, definition, replacedResourceId);
            if (!this || !replaced)
            {
                DiscardPreparedDrops(preparedDrops);
                return false;
            }
            for (int index = 0; index < preparedDrops.Count; index++)
                preparedDrops[index].Publish();
            return true;
        }
        catch (Exception exception)
        {
            DiscardPreparedDrops(preparedDrops);
            if (!(exception is OperationCanceledException))
                Debug.LogWarning($"Throwable grant failed for {resourceId}: {exception.Message}", this);
            return false;
        }
        finally
        {
            if (definition)
            {
                resources.Release<ThrowableWeaponDefinitionSO>(resourceId);
            }
        }
    }

    private static void DiscardPreparedDrops(
        System.Collections.Generic.List<DroppedEquipmentEntity> drops)
    {
        for (int index = 0; index < drops.Count; index++)
            if (drops[index]) drops[index].DiscardPrepared();
        drops.Clear();
    }
    private async Task<bool> GrantWeaponAsync(
        string resourceId,
        int magazineAmmo,
        int reserveAmmo,
        float replacedDropLifetimeSeconds)
    {
        CacheDependencies();
        if (_worldInteraction)
        {
            return await _worldInteraction.TryAcquireWeaponAsync(
                resourceId,
                magazineAmmo,
                reserveAmmo,
                replacedDropLifetimeSeconds);
        }
        return false;
    }
}




