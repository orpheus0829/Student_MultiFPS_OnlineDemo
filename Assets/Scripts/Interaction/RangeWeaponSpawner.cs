using System;
using System.Threading.Tasks;
using UnityEngine;

public enum RangeWeaponType
{
    AK,
    ASVal,
    DGL50,
    Drake12,
    G3,
    Kar98k,
    Kolibri,
    KXG12,
    L96X,
    M1911,
    MGX5,
    Mk14EBR,
    MPS5,
    MX16A4,
    PDW90,
    StrikerV,
    SVD,
    Viper357,
    X18
}

[Serializable]
public sealed class RangeWeaponSpawnOption
{
    public RangeWeaponType Type;
    public GameObject Prefab;
    [ResourceId(typeof(WeaponDefinitionSO))] public string ResourceId;
    public int MagazineAmmo = 30;
    public int ReserveAmmo = 90;

    public string GetResourceId()
    {
        return string.IsNullOrWhiteSpace(ResourceId) ? GetDefaultResourceId(Type) : ResourceId.Trim();
    }

    public static string GetDefaultResourceId(RangeWeaponType type)
    {
        string id;
        switch (type)
        {
            case RangeWeaponType.ASVal: id = "as-val"; break;
            case RangeWeaponType.DGL50: id = "dgl-50"; break;
            case RangeWeaponType.Drake12: id = "drake-12"; break;
            case RangeWeaponType.KXG12: id = "kxg-12"; break;
            case RangeWeaponType.Mk14EBR: id = "mk14-ebr"; break;
            case RangeWeaponType.StrikerV: id = "striker-v"; break;
            case RangeWeaponType.Viper357: id = "viper-357"; break;
            default: id = type.ToString().ToLowerInvariant(); break;
        }
        return "weapon." + id + ".data";
    }
}

public sealed class RangeWeaponSpawner : MonoBehaviour
{
    [SerializeField] private RangeWeaponType _weaponType = RangeWeaponType.AK;
    [SerializeField] private RangeWeaponSpawnOption[] _options;
    [SerializeField] private bool _spawnOnEnable = true;
    [SerializeField, Min(0f)] private float _spawnHeight = 0.8f;
    [SerializeField, Min(1f), InspectorName("拾取物清理秒数")]
    private float _pickupLifetimeSeconds = 999f;
    private DroppedEquipmentEntity _spawned;
    private bool _spawning;
    private int _spawnVersion;

    private void OnValidate()
    {
        _pickupLifetimeSeconds = Mathf.Max(1f, _pickupLifetimeSeconds);
        if (_options == null) return;
        for (int i = 0; i < _options.Length; i++)
        {
            if (_options[i] == null) continue;
            _options[i].MagazineAmmo = Mathf.Max(0, _options[i].MagazineAmmo);
            _options[i].ReserveAmmo = Mathf.Max(0, _options[i].ReserveAmmo);
        }
    }

    private void OnEnable()
    {
        if (_spawnOnEnable) SpawnIfNeeded();
    }

    private void OnDisable()
    {
        _spawnVersion++;
        _spawning = false;
    }

    private void Update()
    {
        if (!_spawned) SpawnIfNeeded();
    }

    public async void SpawnIfNeeded()
    {
        if (_spawned || _spawning || !isActiveAndEnabled) return;
        if (DroppedEquipmentEntity.IsClientLobbySessionActive()) return;
        if (_weaponType == RangeWeaponType.Kolibri)
        {
            return;
        }
        _spawning = true;
        int version = _spawnVersion;
        RangeWeaponSpawnOption option = FindOption();
        string resourceId = option != null
            ? option.GetResourceId()
            : RangeWeaponSpawnOption.GetDefaultResourceId(_weaponType);
        if (string.Equals(resourceId, "weapon.kolibri.data",
            StringComparison.OrdinalIgnoreCase))
        {
            _spawning = false;
            return;
        }
        ResourceMgr resources = ResourceMgr.instance;
        WeaponDefinitionSO data = null;
        try
        {
            data = await resources.LoadAsync<WeaponDefinitionSO>(resourceId);
            if (!this || version != _spawnVersion || !isActiveAndEnabled || !data) return;

            int magazineAmmo = option != null ? option.MagazineAmmo : data.Ammo.MagazineCapacity;
            int reserveAmmo = option != null ? option.ReserveAmmo : data.Ammo.StartingReserveAmmo;
            Vector3 position = transform.position + transform.up * _spawnHeight;
            Quaternion rotation = transform.rotation;

            if (option != null && option.Prefab)
            {
                _spawned = DroppedEquipmentEntity.CreateFromModel(
                    option.Prefab, resourceId, magazineAmmo, reserveAmmo,
                    position, rotation * data.Ik.WeaponRotationOffset, Vector3.zero,
                    data.Basic.Category, _pickupLifetimeSeconds);
            }
            else
            {
                _spawned = await DroppedEquipmentEntity.CreateFromResourceAsync(
                    resourceId, magazineAmmo, reserveAmmo, position, rotation,
                    Vector3.zero, _pickupLifetimeSeconds);
            }

            if (this && version == _spawnVersion && !_spawned)
                Debug.LogWarning($"{name} 未能生成靶场武器：{resourceId}", this);
        }
        catch (Exception exception)
        {
            if (this && version == _spawnVersion)
                Debug.LogWarning($"{name} 生成靶场武器 {resourceId} 失败：{exception.Message}", this);
        }
        finally
        {
            if (data) resources.Release<WeaponDefinitionSO>(resourceId);
            if (this && version == _spawnVersion) _spawning = false;
        }
    }

    private RangeWeaponSpawnOption FindOption()
    {
        if (_options == null) return null;
        for (int i = 0; i < _options.Length; i++)
            if (_options[i] != null && _options[i].Type == _weaponType) return _options[i];
        return null;
    }

}
