using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[DefaultExecutionOrder(1500)]
[DisallowMultipleComponent]
public sealed class WeaponAccessoryCtrl : MonoBehaviour
{
    private sealed class EquipmentVisual
    {
        public AccessoryEquipmentData Equipment;
        public AccessoryDisplayCtrl Primary;
        public AccessoryDisplayCtrl Secondary;
    }

    private PlayerWeaponViewCtrl _weapons;
    private PlayerControlAuthorityCtrl _authority;
    private PlayerInputCtrl _playerInput;
    private AccountDataService _account;
    private AccountAccessoryData _equipment = new AccountAccessoryData();
    private readonly List<EquipmentVisual> _visuals = new List<EquipmentVisual>();
    private GameObject _firstWeapon;
    private GameObject _thirdWeapon;
    private string _weaponId;
    private string _equipmentJson;
    private int _accountRevision = -1;
    private int _version;
    private bool _manualEquipment;
    private bool _followActiveAccount;
    private bool _started;
    private ResourceScope _preloadResources;
    private readonly Dictionary<string, Task> _preloads = new Dictionary<string, Task>();
    private Task _preparationTask = Task.CompletedTask;
    private Task _weaponPreparationTask = Task.CompletedTask;

    public string DefinitionResourceId
    {
        get { return _visuals.Count > 0 ? _visuals[0].Equipment.DefinitionResourceId : string.Empty; }
    }
    public string AccountId
    {
        get { return _account == null ? string.Empty : _account.AccountId; }
    }
    public Task PreparationTask
    {
        get { return Task.WhenAll(_preparationTask, _weaponPreparationTask); }
    }

    private void Awake()
    {
        TryGetComponent(out _weapons);
        TryGetComponent(out _authority);
        TryGetComponent(out _playerInput);
    }

    private void OnEnable()
    {
        if (_authority)
        {
            _authority.AuthorityChanged += HandleAuthorityChanged;
        }
        if (_started)
        {
            if (_manualEquipment)
            {
                _preparationTask = ApplyEquipmentAsync(_equipment);
            }
            else
            {
                RefreshControllerAccount(true);
            }
        }
    }

    private void Start()
    {
        _started = true;
        if (!_manualEquipment)
        {
            RefreshControllerAccount();
        }
    }

    private void LateUpdate()
    {
        RefreshAccount();
        RefreshPresentation();
    }

    private void OnDisable()
    {
        if (_authority)
        {
            _authority.AuthorityChanged -= HandleAuthorityChanged;
        }
        ClearVisuals();
        ReleasePreloads();
    }

    public void Clear()
    {
        ApplyEquipmentSnapshot(new AccountAccessoryData());
    }

    public void UseLocalAccount()
    {
        _manualEquipment = false;
        _followActiveAccount = true;
        _account = AccountDataService.Current;
        _accountRevision = _account.AccessoryRevision;
        _preparationTask = ApplyEquipmentAsync(_account.Accessories);
    }

    public void BindAccount(string accountId)
    {
        _manualEquipment = false;
        _followActiveAccount = false;
        _account = string.IsNullOrWhiteSpace(accountId) ? null : AccountDataService.ForAccount(accountId);
        _accountRevision = _account == null ? -1 : _account.AccessoryRevision;
        _preparationTask = ApplyEquipmentAsync(_account == null ? new AccountAccessoryData() : _account.Accessories);
    }

    public void ApplyEquipmentSnapshot(AccountAccessoryData data)
    {
        if (data != null && !AccountAccessoryData.TryCreateEquipment(data, out _))
        {
            Debug.LogError("挂件装备配置无效，保留当前表现。", this);
            return;
        }
        _manualEquipment = true;
        _followActiveAccount = false;
        _account = null;
        _preparationTask = ApplyEquipmentAsync(data ?? new AccountAccessoryData());
    }

    public AccountAccessoryData CaptureEquipment()
    {
        RefreshAccount();
        return _equipment.Clone();
    }

    public Task PrepareCurrentPresentationAsync()
    {
        RefreshAccount();
        RefreshPresentation();
        return PreparationTask;
    }

    public Task PrepareWeaponPresentationAsync()
    {
        if (!_weapons || !isActiveAndEnabled)
        {
            return Task.CompletedTask;
        }
        if (!_manualEquipment)
        {
            RefreshControllerAccount();
        }
        RefreshAccount();
        RefreshPresentation();
        return _weaponPreparationTask;
    }

    public Task PreloadWeaponAsync(WeaponDefinitionSO definition)
    {
        if (!definition || !isActiveAndEnabled)
        {
            return Task.CompletedTask;
        }
        if (!_manualEquipment)
        {
            RefreshControllerAccount();
        }
        RefreshAccount();
        List<Task> tasks = new List<Task>();
        foreach (AccessoryEquipmentData equipment in _equipment.GetEffectiveBindings(definition.Basic.WeaponId))
        {
            if (!_preloads.TryGetValue(equipment.DefinitionResourceId, out Task task))
            {
                if (_preloadResources == null)
                {
                    _preloadResources = new ResourceScope(ResourceMgr.instance);
                }
                task = PreloadDefinitionAsync(_preloadResources, equipment.DefinitionResourceId);
                _preloads.Add(equipment.DefinitionResourceId, task);
            }
            tasks.Add(task);
        }
        return Task.WhenAll(tasks);
    }

    private void RefreshPresentation()
    {
        if (_weapons && (_weapons.FirstPersonWeapon != _firstWeapon || _weapons.ThirdPersonWeapon != _thirdWeapon ||
            GetWeaponId() != _weaponId))
        {
            _weaponPreparationTask = RefreshWeaponsAsync();
        }
    }

    private void RefreshControllerAccount(bool force = false)
    {
        if (GameplaySimulation.IsReplay(this))
        {
            return;
        }
        bool local = _authority ? _authority.IsLocallyControlled : _playerInput && _playerInput.enabled;
        if (local)
        {
            if (force || !_followActiveAccount || _account == null || _account.AccountId != AccountDataService.ActiveAccountId)
            {
                UseLocalAccount();
            }
            else
            {
                RefreshAccount();
            }
        }
        else if (_account != null || _equipment.Bindings.Count > 0 || _equipment.Hosts.Count > 0 || _manualEquipment)
        {
            BindAccount(null);
        }
    }

    private void RefreshAccount()
    {
        if (_followActiveAccount && (_account == null || _account.AccountId != AccountDataService.ActiveAccountId))
        {
            UseLocalAccount();
        }
        else if (_account != null && _accountRevision != _account.AccessoryRevision)
        {
            _accountRevision = _account.AccessoryRevision;
            _preparationTask = ApplyEquipmentAsync(_account.Accessories);
        }
    }

    private void HandleAuthorityChanged(PlayerControlAuthority authority)
    {
        RefreshControllerAccount();
    }

    private static async Task PreloadDefinitionAsync(ResourceScope resources, string resourceId)
    {
        AccessoryDefinitionSO definition = await resources.LoadAsync<AccessoryDefinitionSO>(resourceId);
        if (!definition || resources.IsDisposed)
        {
            return;
        }
        await Task.WhenAll(
            resources.LoadAsync<AccessoryMountSettingsSO>(AccessoryMountSettingsSO.DefaultResourceId),
            resources.LoadAsync<GameObject>(definition.PrefabResourceId),
            resources.LoadAsync<GameObject>(definition.SocketPrefabResourceId),
            resources.LoadAsync<Material>(definition.CordMaterialResourceId));
    }

    private void ReleasePreloads()
    {
        _preloadResources?.Dispose();
        _preloadResources = null;
        _preloads.Clear();
    }

    private Task<bool> ApplyEquipmentAsync(AccountAccessoryData data)
    {
        if (!AccountAccessoryData.TryCreateEquipment(data, out AccountAccessoryData copy))
        {
            Debug.LogError("挂件装备配置无效，保留当前表现。", this);
            return Task.FromResult(false);
        }
        string json = JsonUtility.ToJson(copy);
        if (_equipmentJson != json && !GameplaySimulation.IsReplay(this))
        {
            GameplaySimulation.RecordOperation(this, new GameplayOperation
            {
                Kind = GameplayOperationKind.AccessoryEquipment,
                StringValue = json
            });
        }
        ReleasePreloads();
        _equipment = copy;
        _equipmentJson = json;
        Task<bool> task = RefreshWeaponsAsync();
        _weaponPreparationTask = task;
        return task;
    }

    private async Task<bool> RefreshWeaponsAsync()
    {
        ClearVisuals();
        int version = _version;
        _firstWeapon = _weapons ? _weapons.FirstPersonWeapon : null;
        _thirdWeapon = _weapons ? _weapons.ThirdPersonWeapon : null;
        _weaponId = GetWeaponId();
        List<AccessoryEquipmentData> bindings = _equipment.GetEffectiveBindings(_weaponId);
        List<Task<bool>> tasks = new List<Task<bool>>();
        Renderer firstVisibility = FindRenderer(_firstWeapon);
        Renderer thirdVisibility = FindRenderer(_thirdWeapon);
        for (int i = 0; i < bindings.Count; i++)
        {
            EquipmentVisual visual = new EquipmentVisual { Equipment = bindings[i] };
            _visuals.Add(visual);
            if (!isActiveAndEnabled)
            {
                continue;
            }
            if (_firstWeapon)
            {
                visual.Primary = CreateDisplay(visual.Equipment.BindingId + "_第一人称枪");
                visual.Primary.SetHostIdentity(_weaponId);
                tasks.Add(visual.Primary.ShowEquipmentOnWeaponAsync(visual.Equipment, _firstWeapon.transform,
                    _weapons.MuzzlePoint, firstVisibility));
            }
            if (_thirdWeapon)
            {
                visual.Secondary = CreateDisplay(visual.Equipment.BindingId + "_第三人称枪");
                visual.Secondary.SetHostIdentity(_weaponId);
                tasks.Add(visual.Secondary.ShowEquipmentOnWeaponAsync(visual.Equipment, _thirdWeapon.transform,
                    _weapons.ThirdPersonMuzzlePoint, thirdVisibility));
            }
        }
        bool[] results = await Task.WhenAll(tasks);
        if (!this || !isActiveAndEnabled || version != _version)
        {
            return false;
        }
        for (int i = 0; i < results.Length; i++)
        {
            if (!results[i])
            {
                return false;
            }
        }
        return true;
    }

    private string GetWeaponId()
    {
        WeaponDefinitionSO definition = _weapons ? _weapons.CurrentWeaponData : null;
        return definition && definition.Basic != null ? definition.Basic.WeaponId : null;
    }

    private static Renderer FindRenderer(GameObject root)
    {
        if (!root)
        {
            return null;
        }
        Renderer fallback = null;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer || renderer.GetComponentInParent<AccessoryVisualCtrl>())
            {
                continue;
            }
            if (!fallback)
            {
                fallback = renderer;
            }
            if (renderer.enabled && renderer.gameObject.activeInHierarchy)
            {
                return renderer;
            }
        }
        return fallback;
    }

    private AccessoryDisplayCtrl CreateDisplay(string displayName)
    {
        GameObject root = new GameObject("装扮_" + displayName);
        root.transform.SetParent(transform, false);
        return root.AddComponent<AccessoryDisplayCtrl>();
    }

    private void ClearVisuals()
    {
        _version++;
        for (int i = 0; i < _visuals.Count; i++)
        {
            DestroyDisplay(_visuals[i].Primary);
            DestroyDisplay(_visuals[i].Secondary);
        }
        _visuals.Clear();
        _firstWeapon = null;
        _thirdWeapon = null;
        _weaponId = null;
    }

    private static void DestroyDisplay(AccessoryDisplayCtrl display)
    {
        if (!display)
        {
            return;
        }
        display.Clear();
        display.gameObject.SetActive(false);
        if (Application.isPlaying)
        {
            Destroy(display.gameObject);
        }
        else
        {
            DestroyImmediate(display.gameObject);
        }
    }
}
