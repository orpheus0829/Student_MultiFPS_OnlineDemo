using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[CreateAssetMenu(fileName = "WeaponCatalog", menuName = "Gun Demo/枪械/枪械目录")]
public sealed class WeaponCatalogSO : ScriptableObject
{
    private const string CatalogResourceId = "weapon.catalog";

    private static readonly Dictionary<string, ThrowableWeaponDefinitionSO> ThrowableDefinitions =
        new Dictionary<string, ThrowableWeaponDefinitionSO>(StringComparer.Ordinal);
    private static Task _throwableLoadTask;

    [Header("枪械目录")]
    [SerializeField, ResourceId(typeof(WeaponDefinitionSO))] private List<string> _weaponResourceIds = new List<string>();
    [SerializeField, ResourceId(typeof(ThrowableWeaponDefinitionSO))]
    private List<string> _throwableResourceIds = new List<string>();
    [SerializeField, ResourceId(typeof(WeaponDefinitionSO))]
    private List<string> _unavailableForSelectionResourceIds = new List<string>();
    [SerializeField, ResourceId(typeof(WeaponDefinitionSO))] private string _defaultWeaponResourceId;

    public IReadOnlyList<string> WeaponResourceIds { get { return _weaponResourceIds; } }
    public IReadOnlyList<string> ThrowableResourceIds { get { return _throwableResourceIds; } }
    public string DefaultWeaponResourceId { get { return _defaultWeaponResourceId; } }

    public bool IsSelectableResourceId(string resourceId)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            return false;
        }
        if (_unavailableForSelectionResourceIds == null)
        {
            return true;
        }
        for (int i = 0; i < _unavailableForSelectionResourceIds.Count; i++)
        {
            if (string.Equals(resourceId,
                _unavailableForSelectionResourceIds[i],
                System.StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        return true;
    }

    public bool TryGetWeaponResourceId(string weaponId, out string resourceId)
    {
        resourceId = string.Empty;
        if (string.IsNullOrWhiteSpace(weaponId))
        {
            return false;
        }

        string expected = "weapon." + weaponId.Trim().ToLowerInvariant() + ".data";
        for (int i = 0; i < _weaponResourceIds.Count; i++)
        {
            if (!string.Equals(_weaponResourceIds[i], expected, System.StringComparison.Ordinal))
            {
                continue;
            }

            resourceId = expected;
            return true;
        }

        return false;
    }

    public static async Task<ThrowableWeaponDefinitionSO> FindThrowableDefinitionAsync(string weaponId)
    {
        if (string.IsNullOrWhiteSpace(weaponId))
        {
            return null;
        }
        ThrowableWeaponDefinitionSO cached;
        if (ThrowableDefinitions.TryGetValue(weaponId, out cached))
        {
            return cached;
        }
        ResourceMgr resources = ResourceMgr.instance;
        if (!resources)
        {
            return null;
        }
        if (_throwableLoadTask == null || _throwableLoadTask.IsCompleted)
        {
            _throwableLoadTask = LoadThrowableDefinitionsAsync(resources);
        }
        try
        {
            await _throwableLoadTask;
        }
        catch (Exception)
        {
            return null;
        }
        return ThrowableDefinitions.TryGetValue(weaponId, out cached) ? cached : null;
    }

    private static async Task LoadThrowableDefinitionsAsync(ResourceMgr resources)
    {
        WeaponCatalogSO catalog = await resources.LoadAsync<WeaponCatalogSO>(CatalogResourceId);
        if (!catalog)
        {
            return;
        }
        IReadOnlyList<string> ids = catalog.ThrowableResourceIds;
        for (int i = 0; i < ids.Count; i++)
        {
            ThrowableWeaponDefinitionSO definition;
            try
            {
                definition = await resources.LoadAsync<ThrowableWeaponDefinitionSO>(ids[i]);
            }
            catch (Exception)
            {
                continue;
            }
            if (definition && !string.IsNullOrWhiteSpace(definition.Basic.WeaponId) &&
                !ThrowableDefinitions.ContainsKey(definition.Basic.WeaponId))
            {
                ThrowableDefinitions[definition.Basic.WeaponId] = definition;
            }
        }
        resources.Release<WeaponCatalogSO>(CatalogResourceId);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        ThrowableDefinitions.Clear();
        _throwableLoadTask = null;
    }

    private void OnValidate()
    {
        if (_weaponResourceIds == null)
        {
            _weaponResourceIds = new List<string>();
        }
        if (_unavailableForSelectionResourceIds == null)
        {
            _unavailableForSelectionResourceIds = new List<string>();
        }
        if (_throwableResourceIds == null)
        {
            _throwableResourceIds = new List<string>();
        }
        HashSet<string> seen = new HashSet<string>(System.StringComparer.Ordinal);
        for (int i = _weaponResourceIds.Count - 1; i >= 0; i--)
        {
            string resourceId = _weaponResourceIds[i];
            if (string.IsNullOrWhiteSpace(resourceId) || !seen.Add(resourceId))
            {
                _weaponResourceIds.RemoveAt(i);
            }
        }

        seen.Clear();
        for (int i = _unavailableForSelectionResourceIds.Count - 1; i >= 0; i--)
        {
            string resourceId = _unavailableForSelectionResourceIds[i];
            if (string.IsNullOrWhiteSpace(resourceId) || !seen.Add(resourceId))
            {
                _unavailableForSelectionResourceIds.RemoveAt(i);
            }
        }

        seen.Clear();
        for (int i = _throwableResourceIds.Count - 1; i >= 0; i--)
        {
            string resourceId = _throwableResourceIds[i];
            if (string.IsNullOrWhiteSpace(resourceId) || !seen.Add(resourceId))
            {
                _throwableResourceIds.RemoveAt(i);
            }
        }

        if (string.IsNullOrWhiteSpace(_defaultWeaponResourceId) && _weaponResourceIds.Count > 0)
        {
            _defaultWeaponResourceId = _weaponResourceIds[0];
        }
    }
}
