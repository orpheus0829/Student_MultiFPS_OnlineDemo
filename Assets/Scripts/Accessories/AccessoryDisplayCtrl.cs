using System;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class AccessoryDisplayCtrl : MonoBehaviour
{
    [Header("显示配置")]
    [SerializeField, ResourceId(typeof(AccessoryDefinitionSO)), InspectorName("挂件数据 ID")] private string _definitionResourceId;
    [SerializeField, InspectorName("可见性来源")] private Renderer _visibilitySource;
    [SerializeField, InspectorName("武器模型根")] private Transform _weapon;
    [SerializeField, InspectorName("武器枪口")] private Transform _muzzle;

    private ResourceScope _resources;
    private GameObject _visualRoot;
    private AccessoryMountBinding _binding;
    private string _mountId;
    private string _hostId;
    private int _version;
    private bool _visible = true;
    private PlayerCharacterModelCtrl _collisionPlayer;
    private PlayerWeaponViewCtrl _collisionWeapons;
    private Animator _collisionAnimator;
    private SkinnedMeshRenderer _collisionSkin;
    private AccessoryVisualCtrl _collisionVisual;
    private BoxCollider _supportSurface;

    private void Awake()
    {
        _collisionPlayer = GetComponentInParent<PlayerCharacterModelCtrl>();
        _collisionWeapons = GetComponentInParent<PlayerWeaponViewCtrl>();
    }

    private void OnEnable()
    {
        if (!string.IsNullOrWhiteSpace(_definitionResourceId))
        {
            _ = ShowConfiguredAsync();
        }
    }

    private void OnDisable()
    {
        Clear();
    }

    private void LateUpdate()
    {
        if (_binding != null && !_binding.IsValid)
        {
            Clear();
        }
        if (_collisionVisual)
        {
            RefreshBodyCollision();
        }
    }

    public Task<bool> ShowOnWeaponAsync(string definitionResourceId, Transform weapon, Transform muzzle = null)
    {
        return ShowEquipmentOnWeaponAsync(new AccessoryEquipmentData { DefinitionResourceId = definitionResourceId },
            weapon, muzzle, null);
    }

    public Task<bool> ShowEquipmentOnWeaponAsync(AccessoryEquipmentData equipment, Transform weapon, Transform muzzle, Renderer visibilitySource)
    {
        if (equipment == null || !weapon)
        {
            return Task.FromResult(false);
        }
        _definitionResourceId = equipment.DefinitionResourceId;
        _mountId = equipment.MountId;
        _weapon = weapon;
        _muzzle = muzzle;
        _visibilitySource = visibilitySource;
        return ShowConfiguredAsync();
    }

    public void SetHostIdentity(string hostId)
    {
        _hostId = hostId;
    }

    public void SetSupportSurface(BoxCollider surface)
    {
        _supportSurface = surface;
        if (_collisionVisual) _collisionVisual.ConfigureSupportSurface(surface);
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (_visualRoot)
        {
            _visualRoot.SetActive(visible);
        }
    }

    public void Clear()
    {
        _version++;
        _resources?.Dispose();
        _resources = null;
        _binding = null;
        _collisionVisual = null;
        if (_visualRoot)
        {
            _visualRoot.SetActive(false);
            DestroyVisual(_visualRoot);
        }
        _visualRoot = null;
    }

    private async Task<bool> ShowConfiguredAsync()
    {
        Clear();
        if (!isActiveAndEnabled || !_weapon || string.IsNullOrWhiteSpace(_definitionResourceId))
        {
            return false;
        }
        int version = _version;
        string mountId = _mountId;
        ResourceScope resources = null;
        GameObject root = null;
        try
        {
            AccessoryMountBinding binding = AccessoryMountBinding.CreateWeapon(_weapon, _muzzle);
            binding.SetVisibilitySource(_visibilitySource);
            _binding = binding;
            resources = new ResourceScope(ResourceMgr.instance);
            _resources = resources;
            AccessoryDefinitionSO definition = await resources.LoadAsync<AccessoryDefinitionSO>(_definitionResourceId);
            if (!CanCompleteRequest(version, resources, binding))
            {
                return false;
            }
            if (!definition)
            {
                throw new InvalidOperationException("挂件数据缺失。");
            }
            Task<AccessoryMountSettingsSO> mountsTask = resources.LoadAsync<AccessoryMountSettingsSO>(AccessoryMountSettingsSO.DefaultResourceId);
            Task<Material> materialTask = resources.LoadAsync<Material>(definition.CordMaterialResourceId);
            await Task.WhenAll(mountsTask, materialTask);
            if (!CanCompleteRequest(version, resources, binding))
            {
                return false;
            }
            AccessoryMountPoint mount = ResolveMount(mountsTask.Result, mountId, _hostId);
            Material material = materialTask.Result;
            if (mount == null || !material)
            {
                throw new InvalidOperationException("武器挂点不存在或绳子材质缺失。");
            }
            root = new GameObject("装扮_" + definition.DisplayName);
            root.transform.SetParent(transform, false);
            root.SetActive(false);
            GameObject wrapper = new GameObject("模型位姿");
            wrapper.transform.SetParent(root.transform, false);
            GameObject socketWrapper = new GameObject("绳座位姿");
            socketWrapper.transform.SetParent(root.transform, false);
            Transform socket = socketWrapper.transform;
            Task<GameObject> modelTask = resources.InstantiateAsync(definition.PrefabResourceId, wrapper.transform);
            Task<GameObject> socketTask = resources.InstantiateAsync(definition.SocketPrefabResourceId, socket);
            await Task.WhenAll(modelTask, socketTask);
            if (!CanCompleteRequest(version, resources, binding))
            {
                if (root)
                {
                    DestroyVisual(root);
                }
                return false;
            }
            if (!modelTask.Result || !socketTask.Result)
            {
                throw new InvalidOperationException("挂件模型或金属半球底座加载失败。");
            }
            SetLayer(root.transform, binding.Layer);
            TubePathRenderer cord = root.AddComponent<TubePathRenderer>();
            cord.SharedMaterial = material;
            AccessoryVisualCtrl visual = root.AddComponent<AccessoryVisualCtrl>();
            visual.Initialize(definition, wrapper.transform, root.transform, cord);
            visual.BindSocket(socket);
            visual.BindMount(binding, mount);
            visual.ConfigureSupportSurface(_supportSurface);
            _collisionVisual = visual;
            RefreshBodyCollision(true);
            _visualRoot = root;
            root.SetActive(_visible);
            return true;
        }
        catch (Exception exception)
        {
            resources?.Dispose();
            if (root)
            {
                DestroyVisual(root);
            }
            if (this && version == _version)
            {
                _resources = null;
                _binding = null;
                Debug.LogError("挂件显示失败：" + exception.Message, this);
            }
            return false;
        }
    }

    private static AccessoryMountPoint ResolveMount(AccessoryMountSettingsSO settings, string mountId, string hostId)
    {
        if (!settings)
        {
            return null;
        }
        AccessoryMountSlot slot = null;
        if (!string.IsNullOrEmpty(mountId))
        {
            slot = settings.FindHostSlot(hostId, mountId);
        }
        else
        {
            foreach (AccessoryMountSlot candidate in settings.GetHostSlots(hostId))
            {
                if (candidate != null)
                {
                    slot = candidate;
                    break;
                }
            }
        }
        AccessoryMountPoint point = slot == null ? null : slot.Point;
        return point != null && point.IsValid ? point.Clone() : null;
    }

    private void RefreshBodyCollision(bool force = false)
    {
        bool firstPerson = _collisionWeapons && _weapon && _collisionWeapons.FirstPersonWeapon &&
            _weapon == _collisionWeapons.FirstPersonWeapon.transform;
        Animator animator = _collisionPlayer
            ? firstPerson ? _collisionPlayer.FirstPersonAnimator : _collisionPlayer.CurrentBodyAnimator : null;
        SkinnedMeshRenderer skin = firstPerson && _collisionPlayer ? _collisionPlayer.GetCurrentArmsRenderer() : null;
        if (!force && animator == _collisionAnimator && skin == _collisionSkin)
        {
            return;
        }
        _collisionAnimator = animator;
        _collisionSkin = skin;
        _collisionVisual.ConfigureBodyCollision(animator, skin);
    }

    private bool CanCompleteRequest(int version, ResourceScope resources, AccessoryMountBinding binding)
    {
        if (!this || version != _version || resources.IsDisposed)
        {
            return false;
        }
        if (!binding.IsValid)
        {
            Clear();
            return false;
        }
        return true;
    }

    private static void DestroyVisual(GameObject visual)
    {
        if (Application.isPlaying)
        {
            Destroy(visual);
        }
        else
        {
            DestroyImmediate(visual);
        }
    }

    private static void SetLayer(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++)
        {
            SetLayer(root.GetChild(i), layer);
        }
    }
}
