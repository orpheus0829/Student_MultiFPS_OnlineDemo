using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

public static class AIWeaponLoadoutSelector
{
    private const string CatalogResourceId = "weapon.catalog";

    public static async Task<bool> ConfigureDeterministicAsync(
        PlayerWeaponInventoryCtrl inventory,
        string seed)
    {
        if (!inventory)
        {
            return false;
        }
        uint seedHash = ComputeSeed(seed);

        ResourceMgr resources = ResourceMgr.instance;
        WeaponCatalogSO catalog = null;
        List<string> primaryResourceIds = new List<string>();
        List<string> sidearmResourceIds = new List<string>();
        try
        {
            catalog = await resources.LoadAsync<WeaponCatalogSO>(CatalogResourceId);
            if (!catalog)
            {
                return false;
            }

            await SortCatalogAsync(
                resources,
                catalog,
                primaryResourceIds,
                sidearmResourceIds);
            if (!inventory || primaryResourceIds.Count == 0 ||
                sidearmResourceIds.Count == 0)
            {
                return false;
            }

            string primaryResourceId = primaryResourceIds[
                (int)(seedHash % (uint)primaryResourceIds.Count)];
            string sidearmResourceId = sidearmResourceIds[
                (int)((seedHash / 31u) % (uint)sidearmResourceIds.Count)];
            return await inventory.ConfigureLoadoutAsync(
                primaryResourceId,
                sidearmResourceId);
        }
        catch (Exception exception)
        {
            if (inventory)
            {
                Debug.LogWarning(
                    $"{inventory.name} 随机生成 AI 战备失败：{exception.Message}",
                    inventory);
            }
            return false;
        }
        finally
        {
            if (catalog)
            {
                resources.Release<WeaponCatalogSO>(CatalogResourceId);
            }
        }
    }

    public static async Task<bool> ConfigureDeterministicThrowableLoadoutAsync(
        PlayerThrowableCtrl throwable,
        string seed)
    {
        if (!throwable) return false;
        string[] tactical = {
            "weapon.throwable.flash.data",
            "weapon.throwable.stun.data",
            "weapon.throwable.electric_pulse.data"
        };
        string[] damage = {
            "weapon.throwable.fragmentation.data",
            "weapon.throwable.impact.data",
            "weapon.throwable.incendiary.data"
        };
        uint seedHash = ComputeSeed(seed);
        string tacticalId = tactical[(int)(seedHash % (uint)tactical.Length)];
        string damageId = damage[(int)((seedHash / 7u) % (uint)damage.Length)];
        return await throwable.ConfigureLoadoutAsync(
            new[] { tacticalId }, new[] { damageId });
    }

    private static uint ComputeSeed(string seed)
    {
        const uint offsetBasis = 2166136261u;
        const uint prime = 16777619u;
        uint hash = offsetBasis;
        string value = seed ?? string.Empty;
        unchecked
        {
            for (int i = 0; i < value.Length; i++)
            {
                hash ^= value[i];
                hash *= prime;
            }
        }
        return hash;
    }

    private static async Task SortCatalogAsync(
        ResourceMgr resources,
        WeaponCatalogSO catalog,
        List<string> primaryResourceIds,
        List<string> sidearmResourceIds)
    {
        IReadOnlyList<string> resourceIds = catalog.WeaponResourceIds;
        for (int i = 0; i < resourceIds.Count; i++)
        {
            string resourceId = resourceIds[i];
            if (!catalog.IsSelectableResourceId(resourceId))
            {
                continue;
            }
            WeaponDefinitionSO weaponData = null;
            try
            {
                weaponData = await resources.LoadAsync<WeaponDefinitionSO>(resourceId);
                if (!weaponData || weaponData.Basic.Category == WeaponCategory.Melee)
                {
                    continue;
                }

                if (PlayerWeaponInventoryCtrl.IsSidearmCategory(
                        weaponData.Basic.Category))
                {
                    sidearmResourceIds.Add(resourceId);
                }
                else
                {
                    primaryResourceIds.Add(resourceId);
                }
            }
            finally
            {
                if (weaponData)
                {
                    resources.Release<WeaponDefinitionSO>(resourceId);
                }
            }
        }
    }
}
