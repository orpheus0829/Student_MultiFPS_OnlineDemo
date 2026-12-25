using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[Serializable]
public sealed class PlayerCharacterModelOption
{
    [SerializeField, InspectorName("模型 ID")] private string _modelId;
    [SerializeField, InspectorName("显示名字")] private string _displayName;
    [SerializeField, ResourceId(typeof(GameObject)), InspectorName("第三人称模型资源 ID")]
    private string _bodyResourceId;
    [SerializeField, ResourceId(typeof(GameObject)), InspectorName("第一人称手臂资源 ID")]
    private string _armsResourceId;
    [SerializeField, ResourceId(typeof(CombatVoiceSO)), InspectorName("战斗语音盒资源 ID")]
    private string _voiceResourceId;

    public string ModelId { get { return _modelId; } }
    public string DisplayName { get { return _displayName; } }
    public string BodyResourceId { get { return _bodyResourceId; } }
    public string ArmsResourceId { get { return _armsResourceId; } }
    public string VoiceResourceId { get { return _voiceResourceId; } }
}

[DisallowMultipleComponent]
public sealed class PlayerCharacterModelCtrl : MonoBehaviour
{
    private const string DefaultModelId = "character.anbi";

    [Header("角色模型")]
    [SerializeField, InspectorName("初始模型 ID")] private string _initialModelId = DefaultModelId;
    [SerializeField, InspectorName("可选模型")] private PlayerCharacterModelOption[] _models =
        Array.Empty<PlayerCharacterModelOption>();

    [Header("玩家表现")]
    [SerializeField, InspectorName("第一人称表现")] private PlayerAnimationView _firstPersonView;
    [SerializeField, InspectorName("第三人称表现")] private PlayerAnimationView _thirdPersonView;
    [SerializeField, InspectorName("第一人称手臂网格")] private SkinnedMeshRenderer _armsRenderer;
    [SerializeField, InspectorName("第一人称角色原手臂")] private SkinnedMeshRenderer _sleeveRenderer;
    [SerializeField, InspectorName("枪械表现")] private PlayerWeaponViewCtrl _weaponViewCtrl;
    [SerializeField, InspectorName("第三人称镜头")] private FirstPersonCameraCtrl _cameraCtrl;
    [SerializeField, InspectorName("布娃娃")] private PlayerRagdollCtrl _ragdoll;
    [SerializeField, InspectorName("战斗语音")] private CombatVoiceCtrl _voiceCtrl;

    private readonly Dictionary<string, Transform> _armBones =
        new Dictionary<string, Transform>(StringComparer.Ordinal);
    private Animator _defaultBodyAnimator;
    private Renderer[] _defaultBodyRenderers;
    private bool[] _defaultRendererStates;
    private BodyHitbox[] _hitboxes;
    private Transform[] _defaultHitboxParents;
    private Vector3[] _defaultHitboxPositions;
    private Quaternion[] _defaultHitboxRotations;
    private Vector3[] _defaultHitboxScales;
    private Vector3[] _defaultHitboxParentScales;
    private Mesh _defaultArmsMesh;
    private Material[] _defaultArmsMaterials;
    private Transform[] _defaultArmsBones;
    private Transform _defaultArmsRootBone;
    private Mesh _defaultSleeveMesh;
    private Material[] _defaultSleeveMaterials;
    private Transform[] _defaultSleeveBones;
    private Transform _defaultSleeveRootBone;
    private Vector3 _defaultSleeveScale;
    private Transform _stagingRoot;
    private GameObject _currentBodyInstance;
    private string _currentArmsResourceId;
    private ResourceMgr _resources;
    private string _currentModelId;
    private bool _isSwitching;
    private TaskCompletionSource<bool> _switchGate;
    private string _requestedModelId = string.Empty;

    public string CurrentModelId { get { return _currentModelId; } }
    public Animator CurrentBodyAnimator
    {
        get { return _thirdPersonView ? _thirdPersonView.CharacterAnimator : null; }
    }
    public Animator FirstPersonAnimator
    {
        get { return _firstPersonView ? _firstPersonView.CharacterAnimator : null; }
    }
    public bool IsSwitching { get { return _isSwitching; } }
    public event Action ArmsChanged;
    public int ModelCount { get { return _models.Length; } }
    public bool IsBodyReady
    {
        get
        {
            return isActiveAndEnabled && !_isSwitching &&
                !string.IsNullOrWhiteSpace(_currentModelId) &&
                _thirdPersonView && _thirdPersonView.CharacterAnimator;
        }
    }

    public string GetCurrentBodyResourceId()
    {
        for (int i = 0; i < _models.Length; i++)
        {
            PlayerCharacterModelOption option = _models[i];
            if (option != null && option.ModelId == _currentModelId)
            {
                return option.BodyResourceId;
            }
        }

        return string.Empty;
    }

    public string GetCurrentArmsResourceId()
    {
        PlayerCharacterModelOption option = FindOption(_currentModelId);
        return option != null ? option.ArmsResourceId : string.Empty;
    }

    public Transform FirstPersonVisualRoot
    {
        get { return _firstPersonView ? _firstPersonView.transform : null; }
    }

    public Renderer[] GetCurrentBodyRenderers()
    {
        if (_currentBodyInstance)
        {
            return _currentBodyInstance.GetComponentsInChildren<Renderer>(true);
        }

        return _defaultBodyRenderers ?? Array.Empty<Renderer>();
    }

    public SkinnedMeshRenderer GetCurrentArmsRenderer()
    {
        return _armsRenderer;
    }

    public SkinnedMeshRenderer GetCurrentSleeveRenderer()
    {
        return _sleeveRenderer;
    }

    private void Awake()
    {
        _defaultBodyAnimator = _thirdPersonView ? _thirdPersonView.CharacterAnimator : null;
        if (!_defaultBodyAnimator || !_armsRenderer || !_sleeveRenderer || !_firstPersonView ||
            !_thirdPersonView || !_weaponViewCtrl || !_ragdoll || !_voiceCtrl)
        {
            Debug.LogError($"{name} 的角色模型切换引用不完整。", this);
            enabled = false;
            return;
        }

        _defaultBodyAnimator.applyRootMotion = false;
        _defaultBodyAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        _currentModelId = DefaultModelId;
        GameObject stagingObject = new GameObject("角色模型加载暂存");
        _stagingRoot = stagingObject.transform;
        _stagingRoot.SetParent(transform, false);
        stagingObject.SetActive(false);
        _defaultArmsMesh = _armsRenderer.sharedMesh;
        _defaultArmsMaterials = _armsRenderer.sharedMaterials;
        _defaultArmsBones = _armsRenderer.bones;
        _defaultArmsRootBone = _armsRenderer.rootBone;
        _defaultSleeveMesh = _sleeveRenderer.sharedMesh;
        _defaultSleeveMaterials = _sleeveRenderer.sharedMaterials;
        _defaultSleeveBones = _sleeveRenderer.bones;
        _defaultSleeveRootBone = _sleeveRenderer.rootBone;
        _defaultSleeveScale = _sleeveRenderer.transform.localScale;
        Transform[] armTransforms = _firstPersonView.CharacterAnimator
            .GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < armTransforms.Length; i++)
        {
            if (!_armBones.ContainsKey(armTransforms[i].name))
            {
                _armBones.Add(armTransforms[i].name, armTransforms[i]);
            }
        }

        Renderer[] allRenderers = _defaultBodyAnimator.GetComponentsInChildren<Renderer>(true);
        List<Renderer> bodyRenderers = new List<Renderer>();
        for (int i = 0; i < allRenderers.Length; i++)
        {
            Transform current = allRenderers[i].transform;
            if (current.IsChildOf(_firstPersonView.transform) ||
                current.IsChildOf(_thirdPersonView.WeaponRoot))
            {
                continue;
            }
            bodyRenderers.Add(allRenderers[i]);
        }
        _defaultBodyRenderers = bodyRenderers.ToArray();
        _defaultRendererStates = new bool[_defaultBodyRenderers.Length];
        for (int i = 0; i < _defaultBodyRenderers.Length; i++)
        {
            _defaultRendererStates[i] = _defaultBodyRenderers[i].enabled;
        }

        _hitboxes = GetComponentsInChildren<BodyHitbox>(true);
        _defaultHitboxParents = new Transform[_hitboxes.Length];
        _defaultHitboxPositions = new Vector3[_hitboxes.Length];
        _defaultHitboxRotations = new Quaternion[_hitboxes.Length];
        _defaultHitboxScales = new Vector3[_hitboxes.Length];
        _defaultHitboxParentScales = new Vector3[_hitboxes.Length];
        for (int i = 0; i < _hitboxes.Length; i++)
        {
            Transform hitbox = _hitboxes[i].transform;
            _defaultHitboxParents[i] = hitbox.parent;
            _defaultHitboxPositions[i] = hitbox.localPosition;
            _defaultHitboxRotations[i] = hitbox.localRotation;
            _defaultHitboxScales[i] = hitbox.localScale;
            _defaultHitboxParentScales[i] = hitbox.parent.lossyScale;
        }
    }

    private void Start()
    {
        if (GameplaySimulation.IsReplay(this))
        {
            return;
        }
        if (!string.Equals(_initialModelId, DefaultModelId, StringComparison.Ordinal))
        {
            if (!_isSwitching)
            {
                _ = SwitchModelAsync(_initialModelId);
            }
        }
    }

    private void OnDestroy()
    {
        if (_currentBodyInstance && _resources)
        {
            _resources.ReleaseInstance(_currentBodyInstance);
        }
        if (!string.IsNullOrWhiteSpace(_currentArmsResourceId) && _resources)
        {
            _resources.Release<GameObject>(_currentArmsResourceId);
        }
    }

    public string GetModelId(int index)
    {
        return index >= 0 && index < _models.Length && _models[index] != null
            ? _models[index].ModelId : string.Empty;
    }

    public string GetModelName(int index)
    {
        return index >= 0 && index < _models.Length && _models[index] != null
            ? _models[index].DisplayName : string.Empty;
    }

    public async Task<bool> SwitchModelAsync(string modelId)
    {
        if (!isActiveAndEnabled)
        {
            return false;
        }
        if (_isSwitching)
        {
            _requestedModelId = modelId ?? string.Empty;
            Task gate = _switchGate != null ? _switchGate.Task : null;
            if (gate != null)
            {
                try
                {
                    await GameplaySimulation.AwaitAsync(this, gate,
                        "PlayerCharacterModelCtrl.await.gate");
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
            }
            return this && isActiveAndEnabled &&
                string.Equals(modelId, _currentModelId, StringComparison.Ordinal);
        }
        if (string.Equals(modelId, _currentModelId, StringComparison.Ordinal))
        {
            return true;
        }
        CharacterHealth health = GetComponent<CharacterHealth>();
        if (health && health.IsDead)
        {
            return false;
        }
        if (FindOption(modelId) == null)
        {
            return false;
        }

        _isSwitching = true;
        _switchGate = new TaskCompletionSource<bool>();
        bool switched = false;
        try
        {
            string targetModelId = modelId;
            while (true)
            {
                _requestedModelId = string.Empty;
                switched = await ApplyModelSwitchAsync(targetModelId);
                string requested = _requestedModelId;
                _requestedModelId = string.Empty;
                if (!this || !isActiveAndEnabled || string.IsNullOrWhiteSpace(requested) ||
                    string.Equals(requested, _currentModelId, StringComparison.Ordinal))
                {
                    break;
                }
                targetModelId = requested;
            }
        }
        finally
        {
            _isSwitching = false;
            TaskCompletionSource<bool> gate = _switchGate;
            _switchGate = null;
            if (gate != null)
            {
                gate.TrySetResult(switched);
            }
        }
        return this && isActiveAndEnabled &&
            string.Equals(modelId, _currentModelId, StringComparison.Ordinal);
    }

    private async Task<bool> ApplyModelSwitchAsync(string modelId)
    {
        if (!isActiveAndEnabled)
        {
            return false;
        }
        if (string.Equals(modelId, _currentModelId, StringComparison.Ordinal))
        {
            return true;
        }
        CharacterHealth health = GetComponent<CharacterHealth>();
        if (health && health.IsDead)
        {
            return false;
        }
        PlayerCharacterModelOption option = FindOption(modelId);
        if (option == null)
        {
            return false;
        }

        _resources = ResourceMgr.instance;
        string ownerName = name;
        bool isDefault = string.Equals(modelId, DefaultModelId, StringComparison.Ordinal);
        GameObject newArmsAsset = null;
        GameObject newBody = null;
        string armsId = isDefault ? string.Empty : option.ArmsResourceId;
        try
        {
            if (!isDefault)
            {
                if (string.IsNullOrWhiteSpace(option.BodyResourceId) ||
                    string.IsNullOrWhiteSpace(armsId))
                {
                    Debug.LogWarning($"{name} 的 {option.DisplayName} 缺少模型资源 ID。", this);
                    return false;
                }
                newArmsAsset = await GameplaySimulation.AwaitAsync(this, _resources.LoadAsync<GameObject>(armsId), "PlayerCharacterModelCtrl.await.1", abandonedAsset => { if (abandonedAsset && _resources) _resources.Release<GameObject>(armsId); });
                if (!this || !newArmsAsset)
                {
                    return false;
                }
                newBody = await GameplaySimulation.AwaitAsync(this, _resources.InstantiateAsync(option.BodyResourceId, _stagingRoot), "PlayerCharacterModelCtrl.await.2", abandoned => { if (abandoned && _resources) _resources.ReleaseInstance(abandoned); });
                if (!this || !newBody)
                {
                    return false;
                }
            }

            Animator newAnimator = isDefault
                ? _defaultBodyAnimator
                : newBody.GetComponentInChildren<Animator>(true);
            if (!newAnimator || !newAnimator.isHuman ||
                !newAnimator.GetBoneTransform(HumanBodyBones.Hips) ||
                !newAnimator.GetBoneTransform(HumanBodyBones.Head) ||
                !newAnimator.GetBoneTransform(HumanBodyBones.RightHand))
            {
                Debug.LogWarning($"{name} 的 {option.DisplayName} 没有可用的人形骨架。", this);
                return false;
            }
            if (!TryGetArmSkin(newArmsAsset, isDefault,
                out Mesh mesh, out Material[] materials,
                out Transform[] bones, out Transform rootBone))
            {
                Debug.LogWarning($"{name} 的 {option.DisplayName} 手臂网格无法绑定。", this);
                return false;
            }
            if (!TryGetSleeveSkin(newArmsAsset, isDefault,
                out Mesh sleeveMesh, out Material[] sleeveMaterials,
                out Transform[] sleeveBones, out Transform sleeveRootBone,
                out Vector3 sleeveScale))
            {
                Debug.LogWarning($"{name} 的 {option.DisplayName} 原手臂网格无法绑定。", this);
                return false;
            }

            if (newBody)
            {
                newBody.transform.SetParent(_thirdPersonView.transform, false);
                newBody.transform.localPosition = Vector3.zero;
                newBody.transform.localRotation = Quaternion.identity;
                CharacterAnimatedFootBinding.Bind(newAnimator);
            }

            Transform weaponRoot = _thirdPersonView.WeaponRoot;
            weaponRoot.SetParent(_thirdPersonView.transform, false);
            for (int i = 0; i < _hitboxes.Length; i++)
            {
                Transform parent = isDefault
                    ? _defaultHitboxParents[i]
                    : GetHitboxBone(newAnimator, _hitboxes[i].BodyPart);
                _hitboxes[i].transform.SetParent(parent ? parent : transform, false);
                Vector3 parentScale = _hitboxes[i].transform.parent.lossyScale;
                Vector3 originalScale = _defaultHitboxParentScales[i];
                Vector3 compensation = new Vector3(
                    originalScale.x / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
                    originalScale.y / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)),
                    originalScale.z / Mathf.Max(0.0001f, Mathf.Abs(parentScale.z)));
                _hitboxes[i].transform.localPosition = Vector3.Scale(_defaultHitboxPositions[i], compensation);
                _hitboxes[i].transform.localRotation = _defaultHitboxRotations[i];
                _hitboxes[i].transform.localScale = Vector3.Scale(_defaultHitboxScales[i], compensation);
            }

            Animator oldAnimator = _thirdPersonView.CharacterAnimator;
            if (oldAnimator && oldAnimator != newAnimator)
            {
                oldAnimator.enabled = false;
            }
            newAnimator.applyRootMotion = false;
            newAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            newAnimator.enabled = true;
            _thirdPersonView.SetCharacterAnimator(newAnimator);
            _ragdoll.SetBodyAnimator(newAnimator);
            _weaponViewCtrl.RefreshThirdPersonWeaponGrip();
            _armsRenderer.sharedMesh = mesh;
            _armsRenderer.sharedMaterials = materials;
            _armsRenderer.bones = bones;
            _armsRenderer.rootBone = rootBone;
            _sleeveRenderer.sharedMesh = sleeveMesh;
            _sleeveRenderer.sharedMaterials = sleeveMaterials;
            _sleeveRenderer.bones = sleeveBones;
            _sleeveRenderer.rootBone = sleeveRootBone;
            _sleeveRenderer.transform.localScale = sleeveScale;
            SetDefaultBodyVisible(isDefault);
            GameObject previousBody = _currentBodyInstance;
            string previousArmsId = _currentArmsResourceId;
            _currentBodyInstance = newBody;
            _currentArmsResourceId = armsId;
            _currentModelId = modelId;
            ArmsChanged?.Invoke();
            newBody = null;
            newArmsAsset = null;
            PlayerControlAuthorityCtrl authority =
                GetComponent<PlayerControlAuthorityCtrl>();
            if (authority && authority.IsLocallyControlled &&
                _cameraCtrl && _cameraCtrl.enabled)
            {
                _cameraCtrl.RefreshCharacterVisibility();
            }

            if (previousBody)
            {
                _resources.ReleaseInstance(previousBody);
            }
            if (!string.IsNullOrWhiteSpace(previousArmsId))
            {
                _resources.Release<GameObject>(previousArmsId);
            }
            if (!string.IsNullOrWhiteSpace(option.VoiceResourceId))
            {
                await GameplaySimulation.AwaitAsync(this, _voiceCtrl.SetVoiceProfileAsync(option.VoiceResourceId), "PlayerCharacterModelCtrl.await.3");
            }
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"{ownerName} 切换角色 {modelId} 失败：{exception}", this);
            return false;
        }
        finally
        {
            if (newBody && _resources)
            {
                _resources.ReleaseInstance(newBody);
            }
            if (newArmsAsset && _resources)
            {
                _resources.Release<GameObject>(armsId);
            }
        }
    }

    private PlayerCharacterModelOption FindOption(string modelId)
    {
        for (int i = 0; i < _models.Length; i++)
        {
            if (_models[i] != null &&
                string.Equals(_models[i].ModelId, modelId, StringComparison.Ordinal))
            {
                return _models[i];
            }
        }
        return null;
    }

    private bool TryGetArmSkin(GameObject source, bool isDefault,
        out Mesh mesh, out Material[] materials, out Transform[] bones,
        out Transform rootBone)
    {
        mesh = _defaultArmsMesh;
        materials = _defaultArmsMaterials;
        bones = _defaultArmsBones;
        rootBone = _defaultArmsRootBone;
        if (isDefault)
        {
            return mesh && bones != null && bones.Length > 0;
        }

        SkinnedMeshRenderer renderer = source
            ? source.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
        if (!renderer || !renderer.sharedMesh || renderer.bones.Length == 0)
        {
            return false;
        }
        Transform[] mappedBones = new Transform[renderer.bones.Length];
        for (int i = 0; i < renderer.bones.Length; i++)
        {
            Transform sourceBone = renderer.bones[i];
            if (!sourceBone || !_armBones.TryGetValue(sourceBone.name, out mappedBones[i]))
            {
                return false;
            }
        }
        if (!renderer.rootBone ||
            !_armBones.TryGetValue(renderer.rootBone.name, out Transform mappedRoot))
        {
            return false;
        }

        mesh = renderer.sharedMesh;
        materials = renderer.sharedMaterials;
        bones = mappedBones;
        rootBone = mappedRoot;
        return true;
    }

    private bool TryGetSleeveSkin(GameObject source, bool isDefault,
        out Mesh mesh, out Material[] materials, out Transform[] bones,
        out Transform rootBone, out Vector3 scale)
    {
        mesh = _defaultSleeveMesh;
        materials = _defaultSleeveMaterials;
        bones = _defaultSleeveBones;
        rootBone = _defaultSleeveRootBone;
        scale = _defaultSleeveScale;
        if (isDefault)
        {
            return mesh && bones != null && bones.Length > 0;
        }

        Transform sleeve = source ? source.transform.Find("FirstPersonSleeve") : null;
        SkinnedMeshRenderer renderer = sleeve
            ? sleeve.GetComponent<SkinnedMeshRenderer>() : null;
        if (!renderer || !renderer.sharedMesh || renderer.bones.Length == 0)
        {
            return false;
        }

        Transform[] mappedBones = new Transform[renderer.bones.Length];
        for (int i = 0; i < renderer.bones.Length; i++)
        {
            Transform sourceBone = renderer.bones[i];
            if (!sourceBone || !_armBones.TryGetValue(sourceBone.name, out mappedBones[i]))
            {
                return false;
            }
        }
        if (!renderer.rootBone ||
            !_armBones.TryGetValue(renderer.rootBone.name, out Transform mappedRoot))
        {
            return false;
        }

        mesh = renderer.sharedMesh;
        materials = renderer.sharedMaterials;
        bones = mappedBones;
        rootBone = mappedRoot;
        scale = renderer.transform.localScale;
        return true;
    }

    private void SetDefaultBodyVisible(bool visible)
    {
        for (int i = 0; i < _defaultBodyRenderers.Length; i++)
        {
            if (_defaultBodyRenderers[i])
            {
                _defaultBodyRenderers[i].enabled = visible && _defaultRendererStates[i];
            }
        }
    }

    private static Transform GetHitboxBone(Animator animator, BodyPart bodyPart)
    {
        switch (bodyPart)
        {
            case BodyPart.Head:
                return animator.GetBoneTransform(HumanBodyBones.Head);
            case BodyPart.LowerBody:
                return animator.GetBoneTransform(HumanBodyBones.Hips);
            default:
                Transform upperChest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
                return upperChest ? upperChest : animator.GetBoneTransform(HumanBodyBones.Chest);
        }
    }
}
