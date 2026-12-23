using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class LobbyLoadoutWeaponDisplay : MonoBehaviour
{
    [SerializeField, InspectorName("主武器生成位置")] private Transform _primaryWeaponPoint;
    [SerializeField, InspectorName("副武器生成位置")] private Transform _sidearmWeaponPoint;
    [SerializeField, InspectorName("战术道具生成位置")] private Transform _tacticalThrowablePoint;
    [SerializeField, InspectorName("伤害道具生成位置")] private Transform _damageThrowablePoint;

    private readonly DisplaySlot _primary = new DisplaySlot();
    private readonly DisplaySlot _sidearm = new DisplaySlot();
    private readonly DisplaySlot _tacticalThrowable = new DisplaySlot();
    private readonly DisplaySlot _damageThrowable = new DisplaySlot();
    private RoomSessionCtrl _room;
    private PlayerLoadoutProfileService _profile;
    private Transform _loadingRoot;
    private string _accountId;
    private float _nextRefresh;

    public GameObject PrimaryWeapon { get { return _primary.Instance; } }
    public GameObject SidearmWeapon { get { return _sidearm.Instance; } }
    public Task LoadingTask { get; private set; } = Task.CompletedTask;
    public bool IsLoadingComplete
    {
        get
        {
            return isActiveAndEnabled && IsSlotLoadingComplete(_primary, _primaryWeaponPoint) &&
                IsSlotLoadingComplete(_sidearm, _sidearmWeaponPoint) &&
                IsSlotLoadingComplete(_tacticalThrowable, _tacticalThrowablePoint) &&
                IsSlotLoadingComplete(_damageThrowable, _damageThrowablePoint);
        }
    }
    public bool IsReady
    {
        get
        {
            return isActiveAndEnabled && IsSlotReady(_primary, _primaryWeaponPoint) &&
                IsSlotReady(_sidearm, _sidearmWeaponPoint) &&
                IsSlotReady(_tacticalThrowable, _tacticalThrowablePoint) &&
                IsSlotReady(_damageThrowable, _damageThrowablePoint);
        }
    }

    private void OnEnable()
    {
        GameObject staging = new GameObject("大厅展示武器加载");
        staging.SetActive(false);
        staging.transform.SetParent(transform, false);
        _loadingRoot = staging.transform;
        Refresh();
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextRefresh && _accountId == AccountDataService.ActiveAccountId &&
            _primary.Target == _primaryWeaponPoint && _sidearm.Target == _sidearmWeaponPoint)
        {
            return;
        }
        _nextRefresh = Time.unscaledTime + 0.5f;
        Refresh();
    }

    private void OnDisable()
    {
        BindRoom(null);
        BindProfile(null);
        ClearSlot(_primary);
        ClearSlot(_sidearm);
        ClearSlot(_tacticalThrowable);
        ClearSlot(_damageThrowable);
        if (_loadingRoot)
        {
            Destroy(_loadingRoot.gameObject);
        }
        _loadingRoot = null;
    }

    public void Refresh()
    {
        if (!isActiveAndEnabled || !_loadingRoot)
        {
            return;
        }
        _accountId = AccountDataService.ActiveAccountId;
        RoomSessionCtrl room = _room;
        if (!room || !room.isActiveAndEnabled || room.gameObject.scene != gameObject.scene)
        {
            room = null;
            foreach (RoomSessionCtrl candidate in FindObjectsByType<RoomSessionCtrl>(FindObjectsSortMode.None))
            {
                if (candidate.isActiveAndEnabled && candidate.gameObject.scene == gameObject.scene)
                {
                    room = candidate;
                    break;
                }
            }
        }
        BindRoom(room);
        PlayerLoadoutSnapshot snapshot = GetHostLoadout(out PlayerLoadoutProfileService profile,
            out AccountAccessoryData accessories);
        BindProfile(profile);
        LoadingTask = Task.WhenAll(
            RefreshSlot(_primary, _primaryWeaponPoint, snapshot?.RegularPrimaryResourceId, accessories),
            RefreshSlot(_sidearm, _sidearmWeaponPoint, snapshot?.RegularSidearmResourceId, accessories),
            RefreshThrowableSlot(_tacticalThrowable, _tacticalThrowablePoint, snapshot?.RegularTacticalThrowableResourceId),
            RefreshThrowableSlot(_damageThrowable, _damageThrowablePoint, snapshot?.RegularDamageThrowableResourceId));
    }

    private PlayerLoadoutSnapshot GetHostLoadout(out PlayerLoadoutProfileService profile,
        out AccountAccessoryData accessories)
    {
        profile = null;
        accessories = new AccountAccessoryData();
        if (!_room || string.IsNullOrWhiteSpace(_room.HostParticipantId) || _room.IsLocalHost)
        {
            profile = PlayerLoadoutProfileService.Instance;
            accessories = AccountDataService.Current.Accessories;
            return profile.CreateSnapshot();
        }
        foreach (RoomParticipantState participant in _room.Participants)
        {
            if (participant == null || !string.Equals(participant.ParticipantId,
                    _room.HostParticipantId, StringComparison.Ordinal))
            {
                continue;
            }
            if (participant.IsLocalPlayer)
            {
                profile = PlayerLoadoutProfileService.Instance;
                accessories = AccountDataService.Current.Accessories;
                return profile.CreateSnapshot();
            }
            accessories = participant.Accessories;
            return participant.Loadout;
        }
        return null;
    }

    private void BindRoom(RoomSessionCtrl room)
    {
        if (ReferenceEquals(_room, room))
        {
            return;
        }
        if (_room)
        {
            _room.RosterChanged -= Refresh;
            _room.AuthorityChanged -= Refresh;
        }
        _room = room;
        if (_room)
        {
            _room.RosterChanged += Refresh;
            _room.AuthorityChanged += Refresh;
        }
    }

    private void BindProfile(PlayerLoadoutProfileService profile)
    {
        if (ReferenceEquals(_profile, profile))
        {
            return;
        }
        if (_profile != null)
        {
            _profile.ProfileChanged -= Refresh;
        }
        _profile = profile;
        if (_profile != null)
        {
            _profile.ProfileChanged += Refresh;
        }
    }

    private Task RefreshThrowableSlot(DisplaySlot slot, Transform target, string resourceId)
    {
        resourceId = resourceId ?? string.Empty;
        if (slot.Target == target && string.Equals(slot.ResourceId, resourceId, StringComparison.Ordinal) && slot.LoadStarted)
            return slot.Loading;
        ClearSlot(slot);
        slot.Target = target;
        slot.ResourceId = resourceId;
        if (!target || string.IsNullOrWhiteSpace(resourceId) || !ResourceMgr.instance) return Task.CompletedTask;
        ResourceScope resources = new ResourceScope(ResourceMgr.instance);
        slot.Resources = resources;
        slot.LoadStarted = true;
        slot.Loading = LoadThrowableSlotAsync(slot, resources, slot.Version, target, resourceId);
        return slot.Loading;
    }

    private async Task LoadThrowableSlotAsync(DisplaySlot slot, ResourceScope resources,
        int version, Transform target, string resourceId)
    {
        try
        {
            ThrowableWeaponDefinitionSO definition = await resources.LoadAsync<ThrowableWeaponDefinitionSO>(resourceId);
            if (!CanComplete(slot, version, target, resources) || !definition ||
                string.IsNullOrWhiteSpace(definition.ModelResourceId)) return;
            GameObject instance = await resources.InstantiateAsync(definition.ModelResourceId, _loadingRoot);
            if (!CanComplete(slot, version, target, resources) || !instance) return;
            PrepareDisplay(instance, definition.Basic.WeaponId, target.gameObject.layer);
            instance.transform.SetParent(target, false);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.name = "展示_" + definition.Basic.WeaponId;
            slot.Instance = instance;
        }
        finally
        {
            if (!CanComplete(slot, version, target, resources) || !slot.Instance)
            {
                resources.Dispose();
                if (ReferenceEquals(slot.Resources, resources)) slot.Resources = null;
            }
        }
    }

    private Task RefreshSlot(DisplaySlot slot, Transform target, string resourceId, AccountAccessoryData accessories)
    {
        resourceId = resourceId ?? string.Empty;
        string equipmentJson = GetEquipmentJson(accessories,
            string.Equals(slot.ResourceId, resourceId, StringComparison.Ordinal) ? slot.WeaponId : null);
        if (slot.Target == target && string.Equals(slot.ResourceId, resourceId, StringComparison.Ordinal) &&
            string.Equals(slot.EquipmentJson, equipmentJson, StringComparison.Ordinal) &&
            slot.LoadStarted)
        {
            return slot.Loading;
        }
        ClearSlot(slot);
        slot.Target = target;
        slot.ResourceId = resourceId;
        slot.EquipmentJson = equipmentJson;
        if (!target || string.IsNullOrWhiteSpace(resourceId) || !ResourceMgr.instance)
        {
            return Task.CompletedTask;
        }
        ResourceScope resources = new ResourceScope(ResourceMgr.instance);
        slot.Resources = resources;
        slot.LoadStarted = true;
        slot.Loading = LoadSlotAsync(slot, resources, slot.Version, target, resourceId, accessories);
        return slot.Loading;
    }

    private async Task LoadSlotAsync(DisplaySlot slot, ResourceScope resources,
        int version, Transform target, string resourceId, AccountAccessoryData accessories)
    {
        try
        {
            WeaponDefinitionSO definition = await resources.LoadAsync<WeaponDefinitionSO>(resourceId);
            if (!CanComplete(slot, version, target, resources)) return;
            if (!definition || string.IsNullOrWhiteSpace(definition.Resources.WorldModelPrefabResourceId))
            {
                throw new InvalidOperationException("枪械数据缺少世界模型。");
            }
            slot.WeaponId = definition.Basic.WeaponId;
            slot.EquipmentJson = GetEquipmentJson(accessories, slot.WeaponId);
            GameObject instance = await resources.InstantiateAsync(
                definition.Resources.WorldModelPrefabResourceId, _loadingRoot);
            if (!CanComplete(slot, version, target, resources)) return;
            if (!instance) throw new InvalidOperationException("枪械世界模型加载失败。");
            Vector3 authoredScale = instance.transform.localScale;
            PrepareDisplay(instance, definition.Basic.WeaponId, target.gameObject.layer);
            instance.transform.SetParent(target, false);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = GetModelRotation(definition.Basic.WeaponId);
            instance.transform.localScale = authoredScale;
            instance.name = "展示_" + definition.Basic.WeaponId;
            slot.Instance = instance;
            List<Task<bool>> tasks = new List<Task<bool>>();
            Transform muzzle = FindMuzzle(instance.transform, definition.Ik.MuzzlePointPath);
            foreach (AccessoryEquipmentData equipment in accessories.GetEffectiveBindings(definition.Basic.WeaponId))
            {
                GameObject root = new GameObject("展示挂件_" + equipment.BindingId);
                root.transform.SetParent(instance.transform, false);
                root.layer = target.gameObject.layer;
                AccessoryDisplayCtrl display = root.AddComponent<AccessoryDisplayCtrl>();
                slot.Accessories.Add(display);
                display.SetHostIdentity(definition.Basic.WeaponId);
                display.SetSupportSurface(target.GetComponentInParent<BoxCollider>());
                tasks.Add(display.ShowEquipmentOnWeaponAsync(equipment, instance.transform, muzzle, null));
            }
            await Task.WhenAll(tasks);
        }
        catch (Exception exception)
        {
            if (CanComplete(slot, version, target, resources))
            {
                Debug.LogWarning("大厅配装武器展示失败：" + resourceId + "\n" + exception.Message, this);
            }
        }
        finally
        {
            if (!CanComplete(slot, version, target, resources) || !slot.Instance)
            {
                resources.Dispose();
                if (ReferenceEquals(slot.Resources, resources)) slot.Resources = null;
            }
        }
    }

    private bool CanComplete(DisplaySlot slot, int version, Transform target, ResourceScope resources)
    {
        return this && isActiveAndEnabled && target && _loadingRoot &&
            version == slot.Version && ReferenceEquals(slot.Resources, resources) && !resources.IsDisposed;
    }

    private static Quaternion GetModelRotation(string weaponId)
    {
        if (string.Equals(weaponId, "ak", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(weaponId, "svd", StringComparison.OrdinalIgnoreCase))
        {
            return Quaternion.Euler(-90f, 90f, -90f);
        }
        return Quaternion.identity;
    }

    private static Transform FindMuzzle(Transform root, string path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            Transform configured = root.Find(path);
            if (configured) return configured;
        }
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (string.Equals(child.name, "Muzzle", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(child.name, "MuzzlePoint", StringComparison.OrdinalIgnoreCase)) return child;
        }
        return null;
    }

    private static string GetEquipmentJson(AccountAccessoryData accessories, string weaponId)
    {
        return JsonUtility.ToJson(string.IsNullOrEmpty(weaponId) ? accessories :
            new AccountAccessoryData { Bindings = accessories.GetEffectiveBindings(weaponId) });
    }

    private static void PrepareDisplay(GameObject instance, string weaponId, int layer)
    {
        foreach (MonoBehaviour behaviour in instance.GetComponentsInChildren<MonoBehaviour>(true))
        {
            behaviour.enabled = false;
        }
        foreach (Animator animator in instance.GetComponentsInChildren<Animator>(true))
        {
            animator.applyRootMotion = false;
            WeaponView.InitializeIdlePose(animator);
            animator.enabled = false;
        }
        bool hideAmmo = string.Equals(weaponId, "kar98k", StringComparison.OrdinalIgnoreCase);
        foreach (WeaponBoneVisibilityCtrl visibility in instance.GetComponentsInChildren<WeaponBoneVisibilityCtrl>(true))
        {
            if (hideAmmo) visibility.HideConfiguredBonesNow();
            else visibility.ApplyDefaultVisibilityNow();
        }
        foreach (Transform child in instance.GetComponentsInChildren<Transform>(true))
        {
            child.gameObject.layer = layer;
            if (hideAmmo && child != instance.transform &&
                (child.name.StartsWith("Cartridge", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(child.name, "Clip", StringComparison.OrdinalIgnoreCase)))
            {
                child.localScale = Vector3.zero;
                child.gameObject.SetActive(false);
            }
        }
        foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true))
        {
            collider.enabled = false;
            Destroy(collider);
        }
        foreach (Rigidbody body in instance.GetComponentsInChildren<Rigidbody>(true))
        {
            body.isKinematic = true;
            body.useGravity = false;
            body.detectCollisions = false;
            Destroy(body);
        }
        foreach (AudioSource audio in instance.GetComponentsInChildren<AudioSource>(true))
        {
            audio.Stop();
            audio.enabled = false;
        }
        foreach (ParticleSystem particles in instance.GetComponentsInChildren<ParticleSystem>(true))
        {
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        foreach (Camera camera in instance.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
        foreach (AudioListener listener in instance.GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
    }

    private static void ClearSlot(DisplaySlot slot)
    {
        slot.Version++;
        foreach (AccessoryDisplayCtrl accessory in slot.Accessories)
        {
            if (accessory) accessory.Clear();
        }
        slot.Accessories.Clear();
        if (slot.Instance) slot.Instance.SetActive(false);
        slot.Resources?.Dispose();
        slot.Resources = null;
        slot.Instance = null;
        slot.Target = null;
        slot.ResourceId = null;
        slot.WeaponId = null;
        slot.EquipmentJson = null;
        slot.Loading = Task.CompletedTask;
        slot.LoadStarted = false;
    }

    private static bool IsSlotLoadingComplete(DisplaySlot slot, Transform target)
    {
        return target && slot.Target == target && slot.LoadStarted && slot.Loading.IsCompleted;
    }

    private static bool IsSlotReady(DisplaySlot slot, Transform target)
    {
        return target && slot.Target == target && slot.Instance && slot.Instance.activeInHierarchy &&
            slot.Instance.transform.parent == target && slot.Loading.IsCompletedSuccessfully;
    }

    private sealed class DisplaySlot
    {
        public Transform Target;
        public string ResourceId;
        public string WeaponId;
        public string EquipmentJson;
        public readonly List<AccessoryDisplayCtrl> Accessories = new List<AccessoryDisplayCtrl>();
        public GameObject Instance;
        public ResourceScope Resources;
        public int Version;
        public bool LoadStarted;
        public Task Loading = Task.CompletedTask;
    }
}
