using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
[DefaultExecutionOrder(1700)]
public sealed class WeaponCharmPreview : MonoBehaviour, IBeginDragHandler, IDragHandler
{
    private const int PreviewLayer = 31;
    private const int TextureSize = 1536;
    private const float FramePadding = 1.035f;
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    [Header("武器预览")]
    [SerializeField] private RawImage _image;
    [SerializeField] private RectTransform _framingArea;
    [SerializeField] private GameObject _stageRoot;
    [SerializeField] private Camera _previewCamera;
    [SerializeField] private Transform _turntable;
    [SerializeField, Min(0.01f)] private float _dragSpeed = 0.3f;
    [SerializeField] private WeaponPose[] _weaponPoses = Array.Empty<WeaponPose>();

    [Header("挂点显示")]
    [SerializeField] private GameObject _mountSphereTemplate;
    [SerializeField, Min(0.0001f)] private float _mountSocketDiameter = 0.006f;
    [SerializeField, Min(0.1f)] private float _mountSphereSizeMultiplier = 10f;

    private ResourceScope _resources;
    private GameObject _weapon;
    private WeaponDefinitionSO _definition;
    private Transform _muzzle;
    private AccessoryMountSettingsSO _mountSettings;
    private AccessoryMountBinding _mountBinding;
    private readonly List<string> _mutableMountIds = new List<string>();
    private IReadOnlyList<string> _mountIds = Array.Empty<string>();
    private readonly List<AccessoryDisplayCtrl> _accessoryDisplays = new List<AccessoryDisplayCtrl>();
    private readonly List<Vector3> _accessoryPoints = new List<Vector3>();
    private readonly Dictionary<string, MountSphere> _mountSpheres = new Dictionary<string, MountSphere>(StringComparer.Ordinal);
    private MaterialPropertyBlock _sphereProperties;
    private string _selectedMountId;
    private RenderTexture _texture;
    private Quaternion _initialRotation;
    private Quaternion _stageRotation;
    private readonly List<Vector3> _weaponPoints = new List<Vector3>();
    private Bounds _weaponBounds;
    private bool _hasBounds;
    private int _version;
    private int _equipmentVersion;
    private float _textureResizeAt = -1f;
    private Rect _lastFramingRect;
    private AccessoryPreviewStage _stage;

    public Transform WeaponRoot
    {
        get { return _weapon ? _weapon.transform : null; }
    }

    public IReadOnlyList<string> MountIds
    {
        get { return _mountIds; }
    }

    public string SelectedMountId
    {
        get { return _selectedMountId; }
    }

    private void Awake()
    {
        _sphereProperties = new MaterialPropertyBlock();
        if (!_image)
        {
            TryGetComponent(out _image);
        }
        if (!_image || !_framingArea || !_stageRoot || !_previewCamera || !_turntable ||
            _stageRoot == gameObject || !_turntable.IsChildOf(_stageRoot.transform) ||
            !_previewCamera.transform.IsChildOf(_stageRoot.transform))
        {
            Debug.LogError(name + " 武器预览缺少平板画面、独立展示台、相机或旋转点。", this);
            enabled = false;
            return;
        }
        _stageRotation = _turntable.localRotation;
        _stage = _stageRoot.GetComponent<AccessoryPreviewStage>();
        _initialRotation = Quaternion.Euler(4f, 76f, 0f) * _stageRotation;
        if (_mountSphereTemplate)
        {
            _mountSphereTemplate.SetActive(false);
        }
        _previewCamera.enabled = false;
        _stageRoot.SetActive(false);
    }

    private void LateUpdate()
    {
        UpdateMountSpheres();
        Rect area = GetFramingRect();
        if (_hasBounds && ((area.position - _lastFramingRect.position).sqrMagnitude > 0.01f ||
            (area.size - _lastFramingRect.size).sqrMagnitude > 0.01f))
        {
            FrameWeapon();
        }
        if (_textureResizeAt >= 0f && Time.unscaledTime >= _textureResizeAt)
        {
            _textureResizeAt = -1f;
            RefreshTexture();
        }
    }

    private void OnDisable()
    {
        ClearPreview();
    }

    private void OnRectTransformDimensionsChange()
    {
        if (_texture && _image && _previewCamera)
        {
            Rect rect = _image.rectTransform.rect;
            if (rect.width > 1f && rect.height > 1f)
            {
                _previewCamera.aspect = rect.width / rect.height;
                _textureResizeAt = Time.unscaledTime + 0.1f;
            }
            FrameWeapon();
        }
    }

    private void OnDestroy()
    {
        ClearPreview();
        if (_stageRoot && _stageRoot != gameObject)
        {
            Destroy(_stageRoot);
        }
    }

    public async Task<bool> ShowWeaponAsync(WeaponDefinitionSO definition)
    {
        ClearPreview();
        if (!this || !isActiveAndEnabled || !definition || !_image || !_stageRoot ||
            !_previewCamera || !_turntable || !ResourceMgr.instance ||
            string.IsNullOrWhiteSpace(definition.Resources.WorldModelPrefabResourceId))
        {
            return false;
        }

        int version = _version;
        ResourceScope resources = new ResourceScope(ResourceMgr.instance);
        _resources = resources;
        try
        {
            Vector3 displayRotation = GetDisplayRotation(definition.Basic.WeaponId);
            _initialRotation = Quaternion.AngleAxis(displayRotation.z, Vector3.forward) *
                Quaternion.Euler(displayRotation.x, displayRotation.y, 0f) * _stageRotation;
            PrepareStage();
            Task<GameObject> weaponTask = resources.InstantiateAsync(
                definition.Resources.WorldModelPrefabResourceId, _turntable);
            Task<AccessoryMountSettingsSO> mountsTask = resources.LoadAsync<AccessoryMountSettingsSO>(
                AccessoryMountSettingsSO.DefaultResourceId);
            await Task.WhenAll(weaponTask, mountsTask);
            if (!CanComplete(version, resources))
            {
                resources.Dispose();
                return false;
            }
            GameObject weapon = weaponTask.Result;
            if (!weapon)
            {
                ClearPreview();
                return false;
            }

            _weapon = weapon;
            _definition = definition;
            _mountSettings = mountsTask.Result;
            PrepareWeapon(weapon);
            _muzzle = FindMuzzle(weapon.transform, definition.Ik.MuzzlePointPath);
            AlignWeapon(weapon.transform, _muzzle);
            CaptureWeaponPoints();
            Bounds bounds = default;
            bool hasBounds = false;
            for (int i = 0; i < _weaponPoints.Count; i++)
            {
                EncapsulatePoint(ref bounds, ref hasBounds, _weaponPoints[i]);
            }
            if (!hasBounds)
            {
                Debug.LogWarning(definition.name + " 没有可展示的枪械网格。", this);
                ClearPreview();
                return false;
            }
            weapon.transform.localPosition -= bounds.center;
            for (int i = 0; i < _weaponPoints.Count; i++)
            {
                _weaponPoints[i] -= bounds.center;
            }
            bounds.center = Vector3.zero;
            _weaponBounds = bounds;
            _hasBounds = true;
            _mountBinding = AccessoryMountBinding.CreateWeapon(weapon.transform, _muzzle);
            RefreshMountIds();
            _turntable.localRotation = _initialRotation;
            FrameWeapon();
            _previewCamera.enabled = true;
            return true;
        }
        catch (Exception exception)
        {
            resources.Dispose();
            if (this && version == _version)
            {
                ClearPreview();
                Debug.LogWarning("挂饰平板武器预览加载失败：" + exception.Message, this);
            }
            return false;
        }
    }

    public void ClearPreview()
    {
        _version++;
        ClearEquipmentVisuals();
        ClearMountSpheres();
        if (_weapon)
        {
            _weapon.SetActive(false);
        }
        _resources?.Dispose();
        _resources = null;
        _weapon = null;
        _definition = null;
        _muzzle = null;
        _mountSettings = null;
        _mountBinding = null;
        _mutableMountIds.Clear();
        _mountIds = Array.Empty<string>();
        _selectedMountId = null;
        _hasBounds = false;
        _weaponPoints.Clear();
        _textureResizeAt = -1f;
        if (_previewCamera)
        {
            _previewCamera.enabled = false;
            _previewCamera.targetTexture = null;
        }
        if (_image)
        {
            _image.texture = null;
        }
        if (_texture)
        {
            _texture.Release();
            Destroy(_texture);
            _texture = null;
        }
        if (_stageRoot && _stageRoot != gameObject)
        {
            _stageRoot.SetActive(false);
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && _weapon)
        {
            eventData.Use();
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left || !_weapon || !_turntable)
        {
            return;
        }
        Quaternion yaw = Quaternion.AngleAxis(-eventData.delta.x * _dragSpeed, _previewCamera.transform.up);
        Quaternion pitch = Quaternion.AngleAxis(eventData.delta.y * _dragSpeed, _previewCamera.transform.right);
        _turntable.rotation = pitch * yaw * _turntable.rotation;
        eventData.Use();
    }

    public void SetSelectedMount(string mountId)
    {
        _selectedMountId = ContainsMount(mountId) ? mountId : null;
    }

    public void SetAvailableAreaBottomOffset(float bottomOffset)
    {
        if (!_framingArea || !float.IsFinite(bottomOffset))
        {
            return;
        }
        Vector2 offset = _framingArea.offsetMin;
        if (Mathf.Abs(offset.y - bottomOffset) < 0.1f)
        {
            return;
        }
        offset.y = Mathf.Max(0f, bottomOffset);
        _framingArea.offsetMin = offset;
        FrameWeapon();
    }

    public bool TryGetMountViewportPosition(string mountId, out Vector2 position)
    {
        position = default;
        if (!_mountSettings || _mountBinding == null || !_mountBinding.IsValid ||
            !_previewCamera || string.IsNullOrWhiteSpace(mountId))
        {
            return false;
        }
        AccessoryMountSlot slot = _mountSettings.FindHostSlot(GetHostId(), mountId);
        if (slot == null || slot.Point == null || !slot.Point.IsValid)
        {
            return false;
        }
        Vector3 viewport = _previewCamera.WorldToViewportPoint(_mountBinding.GetPose(slot.Point).position);
        if (viewport.z <= 0f)
        {
            return false;
        }
        position = new Vector2(viewport.x, viewport.y);
        return true;
    }

    public bool TryGetMountViewportDiameter(string mountId, out float diameter)
    {
        diameter = 0f;
        if (!_previewCamera || _mountBinding == null || !_mountBinding.IsValid)
        {
            return false;
        }
        AccessoryMountSlot slot = ResolveSlot(mountId);
        if (slot == null || slot.Point == null || !slot.Point.IsValid)
        {
            return false;
        }
        Vector3 position = _mountBinding.GetPose(slot.Point).position;
        Vector3 size = GetSphereScale(slot.Point);
        float radius = Mathf.Max(size.x, size.y, size.z) * 0.525f;
        Vector3 center = _previewCamera.WorldToViewportPoint(position);
        if (center.z <= 0f)
        {
            return false;
        }
        Vector3 edge = _previewCamera.WorldToViewportPoint(position + _previewCamera.transform.up * radius);
        diameter = Mathf.Abs(edge.y - center.y) * 2f;
        return true;
    }

    public async Task<bool> ConfigureEquipmentAsync(List<AccessoryEquipmentData> bindings)
    {
        ClearEquipmentVisuals();
        if (!this || !isActiveAndEnabled || !_weapon || !_mountSettings ||
            _mountBinding == null || !_mountBinding.IsValid || !_stageRoot)
        {
            return false;
        }
        if (bindings == null || bindings.Count == 0)
        {
            return true;
        }

        int version = _equipmentVersion;
        List<Task<bool>> tasks = new List<Task<bool>>();
        HashSet<string> occupiedMounts = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < bindings.Count; i++)
        {
            AccessoryEquipmentData equipment = bindings[i];
            if (equipment == null || string.IsNullOrWhiteSpace(equipment.DefinitionResourceId))
            {
                continue;
            }
            AccessoryMountSlot slot = ResolveSlot(equipment.MountId);
            if (slot == null || slot.Point == null || !slot.Point.IsValid || !occupiedMounts.Add(slot.Id))
            {
                continue;
            }
            GameObject displayRoot = new GameObject("挂饰预览_" + slot.Id);
            displayRoot.layer = PreviewLayer;
            displayRoot.transform.SetParent(_stageRoot.transform, false);
            AccessoryDisplayCtrl display = displayRoot.AddComponent<AccessoryDisplayCtrl>();
            display.SetHostIdentity(GetHostId());
            _accessoryDisplays.Add(display);
            tasks.Add(display.ShowEquipmentOnWeaponAsync(
                new AccessoryEquipmentData
                {
                    BindingId = equipment.BindingId,
                    DefinitionResourceId = equipment.DefinitionResourceId,
                    MountId = slot.Id
                },
                _weapon.transform,
                _muzzle,
                null));
        }
        bool[] results = await Task.WhenAll(tasks);
        if (!this || !isActiveAndEnabled || version != _equipmentVersion || !_weapon)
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
        for (int i = 0; i < _accessoryDisplays.Count; i++)
        {
            if (_accessoryDisplays[i])
            {
                CaptureVisiblePoints(_accessoryDisplays[i].gameObject, _turntable, _accessoryPoints);
            }
        }
        FrameWeapon();
        return true;
    }

    private bool CanComplete(int version, ResourceScope resources)
    {
        return this && isActiveAndEnabled && version == _version &&
            ReferenceEquals(resources, _resources) && !resources.IsDisposed &&
            _stageRoot && _turntable && _previewCamera;
    }

    private void PrepareStage()
    {
        _stage.Prepare();
        _turntable.localRotation = Quaternion.identity;
        SetLayer(_stageRoot);
        Light[] lights = _stageRoot.GetComponentsInChildren<Light>(true);
        for (int i = 0; i < lights.Length; i++)
        {
            lights[i].cullingMask = 1 << PreviewLayer;
        }

        _previewCamera.cullingMask = 1 << PreviewLayer;
        _previewCamera.clearFlags = CameraClearFlags.SolidColor;
        _previewCamera.backgroundColor = Color.black;
        _previewCamera.orthographic = false;
        _previewCamera.allowHDR = false;
        _previewCamera.allowMSAA = true;
        _previewCamera.transform.SetLocalPositionAndRotation(new Vector3(0f, 0f, -2f), Quaternion.identity);
        RefreshTexture();
        _stageRoot.SetActive(true);
    }

    private void RefreshTexture()
    {
        Rect rect = _image.rectTransform.rect;
        float aspect = rect.width > 1f && rect.height > 1f ? rect.width / rect.height : 1.5f;
        int width = aspect >= 1f ? TextureSize : Mathf.Max(1, Mathf.RoundToInt(TextureSize * aspect));
        int height = aspect <= 1f ? TextureSize : Mathf.Max(1, Mathf.RoundToInt(TextureSize / aspect));
        if (!_texture || _texture.width != width || _texture.height != height)
        {
            _previewCamera.targetTexture = null;
            _image.texture = null;
            if (_texture)
            {
                _texture.Release();
                Destroy(_texture);
            }
            _texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "挂饰武器预览",
                antiAliasing = 4,
                useMipMap = false,
                autoGenerateMips = false
            };
            _texture.Create();
            _previewCamera.targetTexture = _texture;
            _image.texture = _texture;
        }
        _previewCamera.aspect = aspect;
    }

    private static void PrepareWeapon(GameObject weapon)
    {
        SetLayer(weapon);
        MonoBehaviour[] behaviours = weapon.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            behaviours[i].enabled = false;
        }
        Collider[] colliders = weapon.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = false;
        }
        Rigidbody[] bodies = weapon.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < bodies.Length; i++)
        {
            bodies[i].isKinematic = true;
            bodies[i].detectCollisions = false;
            bodies[i].useGravity = false;
        }
        AudioSource[] audio = weapon.GetComponentsInChildren<AudioSource>(true);
        for (int i = 0; i < audio.Length; i++)
        {
            audio[i].Stop();
            audio[i].enabled = false;
        }
        ParticleSystem[] particles = weapon.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particles.Length; i++)
        {
            particles[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        Animator[] animators = weapon.GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < animators.Length; i++)
        {
            animators[i].applyRootMotion = false;
            animators[i].enabled = true;
            WeaponView.InitializeIdlePose(animators[i]);
            animators[i].enabled = false;
        }
        WeaponBoneVisibilityCtrl[] visibility = weapon.GetComponentsInChildren<WeaponBoneVisibilityCtrl>(true);
        for (int i = 0; i < visibility.Length; i++)
        {
            visibility[i].ApplyDefaultVisibilityNow();
        }
        Camera[] cameras = weapon.GetComponentsInChildren<Camera>(true);
        for (int i = 0; i < cameras.Length; i++)
        {
            cameras[i].enabled = false;
        }
        AudioListener[] listeners = weapon.GetComponentsInChildren<AudioListener>(true);
        for (int i = 0; i < listeners.Length; i++)
        {
            listeners[i].enabled = false;
        }
    }

    private void FrameWeapon()
    {
        if (!_hasBounds || !_previewCamera || !_turntable)
        {
            return;
        }
        _previewCamera.fieldOfView = Mathf.Clamp(_previewCamera.fieldOfView, 15f, 75f);
        float verticalTangent = Mathf.Tan(_previewCamera.fieldOfView * Mathf.Deg2Rad * 0.5f);
        float horizontalTangent = verticalTangent * _previewCamera.aspect;
        Rect area = GetFramingRect();
        _lastFramingRect = area;
        Rect imageRect = _image.rectTransform.rect;
        Vector2 size = new Vector2(area.width / imageRect.width, area.height / imageRect.height);
        Vector2 center = new Vector2((area.center.x - imageRect.xMin) / imageRect.width * 2f - 1f,
            (area.center.y - imageRect.yMin) / imageRect.height * 2f - 1f);
        Vector2 fullTangent = new Vector2(horizontalTangent, verticalTangent);
        Vector2 centerTangent = Vector2.Scale(center, fullTangent);
        Vector2 tangent = Vector2.Scale(fullTangent, size) / FramePadding;
        Quaternion toCamera = Quaternion.Inverse(_previewCamera.transform.rotation);
        Quaternion defaultRotation = _turntable.parent.rotation * _initialRotation;
        Matrix4x4 toView = Matrix4x4.Rotate(toCamera * defaultRotation) * Matrix4x4.Scale(_turntable.lossyScale);
        Vector2 minOrigin = Vector2.one * float.PositiveInfinity;
        Vector2 maxOrigin = Vector2.one * float.NegativeInfinity;
        float nearest = float.PositiveInfinity;
        float farthest = float.NegativeInfinity;
        int count = _weaponPoints.Count + _accessoryPoints.Count;
        for (int i = 0; i < count; i++)
        {
            Vector3 local = i < _weaponPoints.Count ? _weaponPoints[i] : _accessoryPoints[i - _weaponPoints.Count];
            Vector3 point = toView.MultiplyVector(local);
            Vector2 position = new Vector2(point.x, point.y) - centerTangent * point.z;
            minOrigin = Vector2.Min(minOrigin, position + tangent * point.z);
            maxOrigin = Vector2.Max(maxOrigin, position - tangent * point.z);
            nearest = Mathf.Min(nearest, point.z);
            farthest = Mathf.Max(farthest, point.z);
        }
        Vector2 offset = (minOrigin + maxOrigin) * 0.5f;
        float distance = Mathf.Max(0.01f, Mathf.Max((maxOrigin.x - minOrigin.x) / (2f * tangent.x),
            (maxOrigin.y - minOrigin.y) / (2f * tangent.y)));
        float clipPadding = Mathf.Max(0.01f, (farthest - nearest) * 0.1f);
        distance = Mathf.Max(distance, -nearest + clipPadding);
        offset -= centerTangent * distance;
        _previewCamera.transform.position = _turntable.position + _previewCamera.transform.right * offset.x +
            _previewCamera.transform.up * offset.y - _previewCamera.transform.forward * distance;
        _previewCamera.nearClipPlane = 0.001f;
        _previewCamera.farClipPlane = distance + Mathf.Max(farthest + clipPadding, _weaponBounds.extents.magnitude * 2f);
    }

    private Rect GetFramingRect()
    {
        Rect rect = _framingArea.rect;
        Transform image = _image.transform;
        Vector3 min = image.InverseTransformPoint(_framingArea.TransformPoint(rect.min));
        Vector3 max = image.InverseTransformPoint(_framingArea.TransformPoint(rect.max));
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    private Vector3 GetDisplayRotation(string weaponId)
    {
        for (int i = 0; i < _weaponPoses.Length; i++)
        {
            if (_weaponPoses[i] != null && _weaponPoses[i].WeaponId == weaponId)
            {
                return _weaponPoses[i].Rotation;
            }
        }
        return new Vector3(4f, 76f, 0f);
    }

    private void CaptureWeaponPoints()
    {
        _weaponPoints.Clear();
        CaptureVisiblePoints(_weapon, _turntable, _weaponPoints);
    }

    private static void CaptureVisiblePoints(GameObject root, Transform relativeTo, List<Vector3> points)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
            {
                continue;
            }
            Matrix4x4 toLocal = relativeTo.worldToLocalMatrix * renderer.localToWorldMatrix;
            if (renderer is SkinnedMeshRenderer skinned && skinned.sharedMesh)
            {
                Mesh baked = new Mesh();
                try
                {
                    skinned.BakeMesh(baked, false);
                    CaptureMeshPoints(baked, toLocal, points);
                }
                finally
                {
                    Destroy(baked);
                }
            }
            else if (renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter) && filter.sharedMesh)
            {
                CaptureMeshPoints(filter.sharedMesh, toLocal, points);
            }
        }
    }

    private static void CaptureMeshPoints(Mesh mesh, Matrix4x4 toLocal, List<Vector3> points)
    {
        if (!mesh.isReadable)
        {
            Bounds bounds = mesh.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = bounds.center + Vector3.Scale(bounds.extents,
                    new Vector3((corner & 1) == 0 ? -1f : 1f,
                        (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
                points.Add(toLocal.MultiplyPoint3x4(point));
            }
            return;
        }
        using (Mesh.MeshDataArray meshes = Mesh.AcquireReadOnlyMeshData(mesh))
        using (NativeArray<Vector3> vertices = new NativeArray<Vector3>(meshes[0].vertexCount, Allocator.Temp))
        {
            Mesh.MeshData data = meshes[0];
            data.GetVertices(vertices);
            bool[] visible = new bool[vertices.Length];
            for (int submesh = 0; submesh < data.subMeshCount; submesh++)
            {
                UnityEngine.Rendering.SubMeshDescriptor descriptor = data.GetSubMesh(submesh);
                if (descriptor.topology != MeshTopology.Triangles)
                {
                    continue;
                }
                using (NativeArray<int> indices = new NativeArray<int>(descriptor.indexCount, Allocator.Temp))
                {
                    data.GetIndices(indices, submesh);
                    for (int triangle = 0; triangle + 2 < indices.Length; triangle += 3)
                    {
                        int a = indices[triangle];
                        int b = indices[triangle + 1];
                        int c = indices[triangle + 2];
                        if (Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).sqrMagnitude <= 1e-16f)
                        {
                            continue;
                        }
                        visible[a] = true;
                        visible[b] = true;
                        visible[c] = true;
                    }
                }
            }
            for (int i = 0; i < vertices.Length; i++)
            {
                if (visible[i])
                {
                    points.Add(toLocal.MultiplyPoint3x4(vertices[i]));
                }
            }
        }
    }

    private bool ContainsMount(string mountId)
    {
        if (string.IsNullOrWhiteSpace(mountId))
        {
            return false;
        }
        for (int i = 0; i < _mutableMountIds.Count; i++)
        {
            if (string.Equals(_mutableMountIds[i], mountId, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private void RefreshMountIds()
    {
        _mutableMountIds.Clear();
        if (_mountSettings)
        {
            IReadOnlyList<AccessoryMountSlot> slots = _mountSettings.GetHostSlots(GetHostId());
            for (int i = 0; i < slots.Count; i++)
            {
                AccessoryMountSlot slot = slots[i];
                if (slot != null && !string.IsNullOrWhiteSpace(slot.Id) &&
                    slot.Point != null && slot.Point.IsValid)
                {
                    _mutableMountIds.Add(slot.Id);
                }
            }
        }
        _mountIds = _mutableMountIds.AsReadOnly();
        _selectedMountId = null;
        CreateMountSpheres();
    }

    private void CreateMountSpheres()
    {
        ClearMountSpheres();
        if (!_mountSphereTemplate || !_stageRoot || !_mountSettings)
        {
            return;
        }
        for (int i = 0; i < _mutableMountIds.Count; i++)
        {
            string mountId = _mutableMountIds[i];
            AccessoryMountSlot slot = _mountSettings.FindHostSlot(GetHostId(), mountId);
            GameObject root = Instantiate(_mountSphereTemplate, _stageRoot.transform, false);
            root.name = "挂点区域_" + mountId;
            SetLayer(root);
            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            for (int collider = 0; collider < colliders.Length; collider++)
            {
                colliders[collider].enabled = false;
                Destroy(colliders[collider]);
            }
            root.SetActive(true);
            _mountSpheres.Add(mountId, new MountSphere
            {
                Root = root,
                Point = slot.Point,
                Renderers = root.GetComponentsInChildren<Renderer>(true)
            });
        }
        UpdateMountSpheres();
    }

    private void UpdateMountSpheres()
    {
        if (_mountBinding == null || !_mountBinding.IsValid)
        {
            return;
        }
        float pulse = (Mathf.Sin(Time.unscaledTime * Mathf.PI) + 1f) * 0.5f;
        float scale = Mathf.Lerp(0.95f, 1.05f, pulse);
        Color color = new Color(1f, 1f, 1f, Mathf.Lerp(0.2f, 0.4f, pulse));
        _sphereProperties.Clear();
        _sphereProperties.SetColor(ColorId, color);
        _sphereProperties.SetColor(BaseColorId, color);
        foreach (MountSphere sphere in _mountSpheres.Values)
        {
            if (!sphere.Root || sphere.Point == null || !sphere.Point.IsValid)
            {
                continue;
            }
            Pose pose = _mountBinding.GetPose(sphere.Point);
            sphere.Root.transform.SetPositionAndRotation(pose.position, pose.rotation);
            sphere.Root.transform.localScale = GetSphereScale(sphere.Point) * scale;
            for (int i = 0; i < sphere.Renderers.Length; i++)
            {
                sphere.Renderers[i].SetPropertyBlock(_sphereProperties);
            }
        }
    }

    private Vector3 GetSphereScale(AccessoryMountPoint point)
    {
        Vector3 socketScale = point.SocketScale;
        float diameter = Mathf.Max(socketScale.x, socketScale.y, socketScale.z) *
            _mountSocketDiameter * _mountSphereSizeMultiplier;
        return Vector3.one * diameter;
    }

    private void ClearMountSpheres()
    {
        foreach (MountSphere sphere in _mountSpheres.Values)
        {
            if (sphere.Root)
            {
                sphere.Root.SetActive(false);
                Destroy(sphere.Root);
            }
        }
        _mountSpheres.Clear();
    }

    private AccessoryMountSlot ResolveSlot(string mountId)
    {
        if (!_mountSettings)
        {
            return null;
        }
        if (!string.IsNullOrWhiteSpace(mountId))
        {
            return _mountSettings.FindHostSlot(GetHostId(), mountId);
        }
        return _mutableMountIds.Count > 0
            ? _mountSettings.FindHostSlot(GetHostId(), _mutableMountIds[0]) : null;
    }

    private string GetHostId()
    {
        return _definition && _definition.Basic != null ? _definition.Basic.WeaponId : string.Empty;
    }

    private void ClearEquipmentVisuals()
    {
        _equipmentVersion++;
        _accessoryPoints.Clear();
        for (int i = 0; i < _accessoryDisplays.Count; i++)
        {
            AccessoryDisplayCtrl display = _accessoryDisplays[i];
            if (!display)
            {
                continue;
            }
            display.Clear();
            display.gameObject.SetActive(false);
            Destroy(display.gameObject);
        }
        _accessoryDisplays.Clear();
        FrameWeapon();
    }

    private static Transform FindMuzzle(Transform root, string muzzlePath)
    {
        Transform muzzle = string.IsNullOrWhiteSpace(muzzlePath) ? null : root.Find(muzzlePath);
        if (muzzle)
        {
            return muzzle;
        }
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (string.Equals(children[i].name, "Muzzle", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(children[i].name, "MuzzlePoint", StringComparison.OrdinalIgnoreCase))
            {
                return children[i];
            }
        }
        return null;
    }

    private void AlignWeapon(Transform weapon, Transform muzzle)
    {
        AccessoryMountBinding binding = AccessoryMountBinding.CreateWeapon(weapon, muzzle);
        Quaternion canonicalRotation = Quaternion.Inverse(_turntable.rotation) *
            binding.GetFrame(new AccessoryMountPoint()).Rotation;
        weapon.localRotation = Quaternion.Inverse(canonicalRotation) * weapon.localRotation;
    }

    private static void EncapsulatePoint(ref Bounds bounds, ref bool hasBounds, Vector3 point)
    {
        if (!hasBounds)
        {
            bounds = new Bounds(point, Vector3.zero);
            hasBounds = true;
            return;
        }
        bounds.Encapsulate(point);
    }

    private static void SetLayer(GameObject root)
    {
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            children[i].gameObject.layer = PreviewLayer;
        }
    }

    private sealed class MountSphere
    {
        public GameObject Root;
        public AccessoryMountPoint Point;
        public Renderer[] Renderers;
    }

    [Serializable]
    private sealed class WeaponPose
    {
        public string WeaponId;
        public Vector3 Rotation;
    }
}
