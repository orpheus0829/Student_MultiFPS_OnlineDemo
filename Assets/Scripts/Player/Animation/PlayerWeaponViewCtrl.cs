using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
public sealed class PlayerWeaponViewCtrl : MonoBehaviour
{
    private const string StagingRootName = "武器加载暂存";

    [Header("唯一枪械来源")]
    [SerializeField, InspectorName("枪械动作")] private WeaponActionCtrl _weaponActionCtrl;
    [SerializeField, InspectorName("玩家瞄准")] private PlayerAimCtrl _aimCtrl;

    [Header("双视角表现")]
    [SerializeField, InspectorName("第一人称表现")] private PlayerAnimationView _firstPersonView;
    [SerializeField, InspectorName("第三人称表现")] private PlayerAnimationView _thirdPersonView;
    [SerializeField, InspectorName("第三人称右手握枪位置")]
    private Vector3 _thirdPersonGripPosition = new Vector3(0f, 0f, 0f);
    [SerializeField, InspectorName("第三人称右手握枪旋转")]
    private Vector3 _thirdPersonGripRotation = Vector3.zero;

    private ResourceMgr _resourceMgr;
    private Transform _firstPersonPoseRoot;
    private Transform _firstPersonStagingRoot;
    private Transform _thirdPersonStagingRoot;
    private GameObject _firstPersonWeapon;
    private Pdw90ScopeView _firstPersonScope;
    private GameObject _thirdPersonWeapon;
    private RuntimeAnimatorController _firstPersonCharacterController;
    private RuntimeAnimatorController _defaultFirstPersonCharacterController;
    private string _firstPersonCharacterControllerResourceId;
    private Transform _muzzlePoint;
    private Transform _thirdPersonMuzzlePoint;
    private int _loadVersion;
    private int _prepareVersion;
    private string _preparedFirstPersonId;
    private string _preparedThirdPersonId;
    private string _preparedControllerId;
    private WeaponDefinitionSO _preparedWeaponData;
    private GameObject _preparedFirstPersonWeapon;
    private GameObject _preparedThirdPersonWeapon;
    private Quaternion _defaultHandFrame;
    private bool _hasDefaultHandFrame;
    private PlayerControlAuthorityCtrl _controlAuthority;
    private FirstPersonCameraCtrl _cameraCtrl;
    private CharacterHealth _health;
    private readonly List<Renderer> _firstPersonRenderers = new List<Renderer>();
    private bool _isObserved;
    private bool _gameplayFirstPersonVisible = true;
    private bool _weaponModelsVisible = true;
    private Task _viewPreparationTask = Task.CompletedTask;
    private WeaponAccessoryCtrl _accessories;
    private WeaponDefinitionSO _currentWeaponData;

    public WeaponDefinitionSO CurrentWeaponData
    {
        get { return _currentWeaponData; }
    }

    public Task ViewPreparationTask
    {
        get { return _viewPreparationTask; }
    }

    public event Action<WeaponDefinitionSO, Transform> FirstPersonWeaponReady;
    public event Action<WeaponDefinitionSO, Transform> ThirdPersonWeaponReady;

    public Transform MuzzlePoint
    {
        get
        {
            return _muzzlePoint;
        }
    }

    public Transform ThirdPersonMuzzlePoint
    {
        get
        {
            return _thirdPersonMuzzlePoint;
        }
    }

    public GameObject FirstPersonWeapon
    {
        get
        {
            return _firstPersonWeapon;
        }
    }

    public GameObject ThirdPersonWeapon
    {
        get
        {
            return _thirdPersonWeapon;
        }
    }

    public Transform ThirdPersonWeaponRoot
    {
        get
        {
            return _thirdPersonView ? _thirdPersonView.WeaponRoot : null;
        }
    }

    public bool WeaponModelsVisible
    {
        get
        {
            return _weaponModelsVisible;
        }
    }

    public bool FirstPersonArmsVisible
    {
        get
        {
            return _gameplayFirstPersonVisible;
        }
    }

    public void SetWeaponModelsVisible(bool visible)
    {
        _weaponModelsVisible = visible;
        ApplyPresentationVisibility();
    }

    public void SetFirstPersonArmsVisible(bool visible)
    {
        _gameplayFirstPersonVisible = visible;
        ApplyPresentationVisibility();
    }

    public void SetObservedPresentation(bool observed)
    {
        _isObserved = observed;
        ApplyPresentationVisibility();
    }

    private void Awake()
    {
        TryGetComponent(out _accessories);
        if (!_weaponActionCtrl)
        {
            TryGetComponent(out _weaponActionCtrl);
        }
        if (!_aimCtrl)
        {
            TryGetComponent(out _aimCtrl);
        }
        if (!_health)
        {
            TryGetComponent(out _health);
        }
        RefreshOwnerVisibilityPolicy();
        if (!_cameraCtrl) _cameraCtrl = GetComponentInChildren<FirstPersonCameraCtrl>(true);

        EnsureFirstPersonRigActive();

        if (_firstPersonView && _firstPersonView.CharacterAnimator)
        {
            _firstPersonPoseRoot = _firstPersonView.CharacterAnimator.transform;
            _defaultFirstPersonCharacterController =
                _firstPersonView.CharacterAnimator.runtimeAnimatorController;
            PrepareFirstPersonSkinnedRenderers();
        }
        if (_firstPersonView && _firstPersonView.WeaponRoot)
        {
            _firstPersonStagingRoot = GetOrCreateStagingRoot(_firstPersonView.WeaponRoot);
        }
        if (_thirdPersonView && _thirdPersonView.WeaponRoot)
        {
            AttachThirdPersonWeaponRootToHand();
            _thirdPersonStagingRoot = GetOrCreateStagingRoot(_thirdPersonView.WeaponRoot);
        }

        if (!_weaponActionCtrl || !_aimCtrl || !_firstPersonView || !_thirdPersonView ||
            !_firstPersonPoseRoot)
        {
            Debug.LogError($"{name} 的双视角枪械表现引用未配置完整。", this);
            enabled = false;
        }

        RefreshFirstPersonRendererCache();
    }

    private void OnEnable()
    {
        RefreshOwnerVisibilityPolicy();
        if (_controlAuthority)
        {
            _controlAuthority.AuthorityChanged += HandleAuthorityChanged;
        }
        if (_cameraCtrl)
        {
            _cameraCtrl.ViewChanged += HandleViewChanged;
        }
        if (!_firstPersonStagingRoot && _firstPersonView && _firstPersonView.WeaponRoot)
        {
            _firstPersonStagingRoot = GetOrCreateStagingRoot(_firstPersonView.WeaponRoot);
        }
        if (!_thirdPersonStagingRoot && _thirdPersonView && _thirdPersonView.WeaponRoot)
        {
            _thirdPersonStagingRoot = GetOrCreateStagingRoot(_thirdPersonView.WeaponRoot);
        }
        RefreshFirstPersonRendererCache();

        if (!_weaponActionCtrl)
        {
            return;
        }

        _weaponActionCtrl.WeaponChanged += ReceiveWeaponChanged;
        ReceiveWeaponChanged(_weaponActionCtrl.CurrentWeaponData);
    }

    private void OnDisable()
    {
        if (_controlAuthority)
        {
            _controlAuthority.AuthorityChanged -= HandleAuthorityChanged;
        }
        if (_cameraCtrl)
        {
            _cameraCtrl.ViewChanged -= HandleViewChanged;
        }
        if (_weaponActionCtrl)
        {
            _weaponActionCtrl.WeaponChanged -= ReceiveWeaponChanged;
        }

        _loadVersion++;
        _prepareVersion++;
        ReleasePreparedViews();
        ReleaseWeaponViews();
    }

    private void LateUpdate()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(LateUpdate)))
        {
            return;
        }
        if (!ShouldShowFirstPersonPresentation())
        {
            RefreshFirstPersonRendererCache();
        }
    }

    public void RefreshThirdPersonWeaponGrip()
    {
        if (_thirdPersonView && _thirdPersonView.WeaponRoot)
        {
            AttachThirdPersonWeaponRootToHand();
        }
    }

    public async Task<bool> PrepareWeaponViewsAsync(WeaponDefinitionSO weaponData)
    {
        if (!weaponData)
        {
            return false;
        }

        int prepareVersion = ++_prepareVersion;
        ReleasePreparedViews();
        _resourceMgr = ResourceMgr.instance;
        string firstPersonId = weaponData.Resources.FirstPersonPrefabResourceId;
        string thirdPersonId = weaponData.Resources.WorldModelPrefabResourceId;
        string controllerId = weaponData.Animation.CharacterAnimatorControllerResourceId;
        Task<GameObject> firstPersonTask = null;
        Task<GameObject> thirdPersonTask = null;
        Task<RuntimeAnimatorController> controllerTask = null;
        Task<GameObject> stagedFirstPersonTask = null;
        Task<GameObject> stagedThirdPersonTask = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(firstPersonId))
            {
                firstPersonTask = _resourceMgr.LoadAsync<GameObject>(firstPersonId);
            }
            if (!string.IsNullOrWhiteSpace(thirdPersonId))
            {
                thirdPersonTask = _resourceMgr.LoadAsync<GameObject>(thirdPersonId);
            }
            if (!string.IsNullOrWhiteSpace(controllerId))
            {
                controllerTask = _resourceMgr.LoadAsync<RuntimeAnimatorController>(controllerId);
            }

            Task accessoriesTask = _accessories && _accessories.isActiveAndEnabled
                ? _accessories.PreloadWeaponAsync(weaponData) : Task.CompletedTask;

            await GameplaySimulation.AwaitAsync(this, Task.WhenAll(
                firstPersonTask ?? Task.FromResult<GameObject>(null),
                thirdPersonTask ?? Task.FromResult<GameObject>(null),
                controllerTask ?? Task.FromResult<RuntimeAnimatorController>(null), accessoriesTask), "PlayerWeaponViewCtrl.await.1");
            if (!this || !isActiveAndEnabled || prepareVersion != _prepareVersion ||
                (firstPersonTask != null && !firstPersonTask.Result) ||
                (thirdPersonTask != null && !thirdPersonTask.Result) ||
                (controllerTask != null && !controllerTask.Result))
            {
                ReleaseCompletedPreparation(firstPersonId, firstPersonTask);
                ReleaseCompletedPreparation(thirdPersonId, thirdPersonTask);
                ReleaseCompletedPreparation(controllerId, controllerTask);
                return false;
            }

            _preparedFirstPersonId = firstPersonId;
            _preparedThirdPersonId = thirdPersonId;
            _preparedControllerId = controllerId;
            stagedFirstPersonTask = InstantiateWeaponAsync(
                firstPersonId, _firstPersonStagingRoot, weaponData.Ik, true);
            stagedThirdPersonTask = InstantiateWeaponAsync(
                thirdPersonId, _thirdPersonStagingRoot, weaponData.Ik, false);
            await GameplaySimulation.AwaitAsync(this, Task.WhenAll(stagedFirstPersonTask, stagedThirdPersonTask), "PlayerWeaponViewCtrl.await.2");
            if (!this || !isActiveAndEnabled || prepareVersion != _prepareVersion ||
                !stagedFirstPersonTask.Result || !stagedThirdPersonTask.Result)
            {
                GameObject discardedFirst = stagedFirstPersonTask.Result;
                GameObject discardedThird = stagedThirdPersonTask.Result;
                ReleaseInstance(ref discardedFirst);
                ReleaseInstance(ref discardedThird);
                ReleasePreparedViews();
                return false;
            }

            _preparedWeaponData = weaponData;
            _preparedFirstPersonWeapon = stagedFirstPersonTask.Result;
            _preparedThirdPersonWeapon = stagedThirdPersonTask.Result;
            return true;
        }
        catch (Exception exception)
        {
            if (!string.IsNullOrWhiteSpace(_preparedFirstPersonId) ||
                !string.IsNullOrWhiteSpace(_preparedThirdPersonId) ||
                !string.IsNullOrWhiteSpace(_preparedControllerId))
            {
                ReleasePreparedViews();
            }
            else
            {
                ReleaseCompletedPreparation(firstPersonId, firstPersonTask);
                ReleaseCompletedPreparation(thirdPersonId, thirdPersonTask);
                ReleaseCompletedPreparation(controllerId, controllerTask);
            }
            if (stagedFirstPersonTask != null &&
                stagedFirstPersonTask.Status == TaskStatus.RanToCompletion)
            {
                GameObject discardedFirst = stagedFirstPersonTask.Result;
                ReleaseInstance(ref discardedFirst);
            }
            if (stagedThirdPersonTask != null &&
                stagedThirdPersonTask.Status == TaskStatus.RanToCompletion)
            {
                GameObject discardedThird = stagedThirdPersonTask.Result;
                ReleaseInstance(ref discardedThird);
            }
            if (!(exception is OperationCanceledException) &&
                this && isActiveAndEnabled && prepareVersion == _prepareVersion)
            {
                Debug.LogWarning($"{name} 预载双视角枪械表现失败：{exception.Message}", this);
            }
            return false;
        }
    }

    private void ReceiveWeaponChanged(WeaponDefinitionSO weaponData)
    {
        _viewPreparationTask = RefreshWeaponViewsAsync(weaponData);
    }

    private async Task RefreshWeaponViewsAsync(WeaponDefinitionSO weaponData)
    {
        int loadVersion = ++_loadVersion;
        ReleaseWeaponViews(false);
        RemoveUnownedWeaponChildren(_firstPersonView.WeaponRoot, _firstPersonStagingRoot);
        RemoveUnownedWeaponChildren(_thirdPersonView.WeaponRoot, _thirdPersonStagingRoot);
        if (!weaponData)
        {
            return;
        }

        _resourceMgr = ResourceMgr.instance;
        GameObject firstPersonWeapon = null;
        GameObject thirdPersonWeapon = null;
        Task<GameObject> firstPersonTask = null;
        Task<GameObject> thirdPersonTask = null;
        bool adoptedInstances = false;
        int prepareVersion = _prepareVersion;
        try
        {
            string firstPersonId = weaponData.Resources.FirstPersonPrefabResourceId;
            string thirdPersonId = weaponData.Resources.WorldModelPrefabResourceId;
            Task controllerTask = LoadFirstPersonCharacterControllerAsync(weaponData, loadVersion);
            Task accessoriesTask = _accessories && _accessories.isActiveAndEnabled
                ? _accessories.PreloadWeaponAsync(weaponData) : Task.CompletedTask;
            bool usePrepared = _preparedWeaponData == weaponData &&
                _preparedFirstPersonWeapon && _preparedThirdPersonWeapon;
            firstPersonTask = usePrepared
                ? Task.FromResult(_preparedFirstPersonWeapon)
                : InstantiateWeaponAsync(
                    firstPersonId, _firstPersonView.WeaponRoot, weaponData.Ik, true);
            thirdPersonTask = usePrepared
                ? Task.FromResult(_preparedThirdPersonWeapon)
                : InstantiateWeaponAsync(
                    thirdPersonId, _thirdPersonView.WeaponRoot, weaponData.Ik, false);
            await GameplaySimulation.AwaitAsync(this, Task.WhenAll(controllerTask, firstPersonTask, thirdPersonTask, accessoriesTask), "PlayerWeaponViewCtrl.await.3");
            firstPersonWeapon = firstPersonTask.Result;
            thirdPersonWeapon = thirdPersonTask.Result;
            if (usePrepared)
            {
                _preparedFirstPersonWeapon = null;
                _preparedThirdPersonWeapon = null;
            }
            if (!IsLoadCurrent(loadVersion))
            {
                return;
            }

            _firstPersonWeapon = firstPersonWeapon;
            _thirdPersonWeapon = thirdPersonWeapon;
            _currentWeaponData = weaponData;
            firstPersonWeapon = null;
            thirdPersonWeapon = null;
            adoptedInstances = true;
            InitializeFirstPersonOptic(weaponData);
            Animator firstPersonAnimator = GetWeaponAnimator(_firstPersonWeapon);
            Animator thirdPersonAnimator = GetWeaponAnimator(_thirdPersonWeapon);
            _muzzlePoint = ResolveWeaponPoint(_firstPersonWeapon, weaponData.Ik.MuzzlePointPath);
            _thirdPersonMuzzlePoint = ResolveWeaponPoint(
                _thirdPersonWeapon, weaponData.Ik.MuzzlePointPath);
            if (_accessories && _accessories.isActiveAndEnabled)
            {
                await GameplaySimulation.AwaitAsync(this, _accessories.PrepareWeaponPresentationAsync(),
                    "PlayerWeaponViewCtrl.accessories");
            }
            if (!IsLoadCurrent(loadVersion))
            {
                return;
            }
            _firstPersonWeapon.transform.SetParent(_firstPersonView.WeaponRoot, false);
            _thirdPersonWeapon.transform.SetParent(_thirdPersonView.WeaponRoot, false);
            InitializeWeaponIdle(firstPersonAnimator);
            InitializeWeaponIdle(thirdPersonAnimator);
            _firstPersonView.SetWeaponAnimator(firstPersonAnimator);
            _thirdPersonView.SetWeaponAnimator(thirdPersonAnimator);
            RefreshFirstPersonRendererCache();
            FirstPersonWeaponReady?.Invoke(weaponData, _muzzlePoint);
            ThirdPersonWeaponReady?.Invoke(weaponData, _thirdPersonMuzzlePoint);
            ApplyPresentationVisibility();
            _weaponActionCtrl.TryStartAction(WeaponActionType.Equip);
        }
        catch (Exception exception)
        {
            if (IsLoadCurrent(loadVersion))
            {
                if (!(exception is OperationCanceledException))
                {
                    Debug.LogWarning($"{name} 加载双视角枪械表现失败：{exception}", this);
                }
                ReleaseWeaponViews();
            }
        }
        finally
        {
            if (!adoptedInstances)
            {
                if (!firstPersonWeapon && firstPersonTask != null &&
                    firstPersonTask.Status == TaskStatus.RanToCompletion)
                {
                    firstPersonWeapon = firstPersonTask.Result;
                }
                if (!thirdPersonWeapon && thirdPersonTask != null &&
                    thirdPersonTask.Status == TaskStatus.RanToCompletion)
                {
                    thirdPersonWeapon = thirdPersonTask.Result;
                }
            }
            ReleaseInstance(ref firstPersonWeapon);
            ReleaseInstance(ref thirdPersonWeapon);
            if (prepareVersion == _prepareVersion)
            {
                ReleasePreparedViews();
            }
        }
    }

    private void InitializeFirstPersonOptic(WeaponDefinitionSO weaponData)
    {
        if (!weaponData || !_firstPersonWeapon)
        {
            return;
        }

        _firstPersonScope = _firstPersonWeapon.GetComponent<Pdw90ScopeView>();
        Camera worldCamera = _cameraCtrl ? _cameraCtrl.ViewCamera : Camera.main;
        if (!_firstPersonScope || !worldCamera)
        {
            return;
        }

        _firstPersonScope.Initialize(
            _aimCtrl,
            worldCamera,
            worldCamera.GetComponent<FirstPersonCameraCtrl>(),
            weaponData.Ik.AimPointLocalPosition);
    }

    private void ReleasePreparedViews()
    {
        ReleaseInstance(ref _preparedFirstPersonWeapon);
        ReleaseInstance(ref _preparedThirdPersonWeapon);
        if (_resourceMgr)
        {
            if (!string.IsNullOrWhiteSpace(_preparedFirstPersonId))
            {
                _resourceMgr.Release<GameObject>(_preparedFirstPersonId);
            }
            if (!string.IsNullOrWhiteSpace(_preparedThirdPersonId))
            {
                _resourceMgr.Release<GameObject>(_preparedThirdPersonId);
            }
            if (!string.IsNullOrWhiteSpace(_preparedControllerId))
            {
                _resourceMgr.Release<RuntimeAnimatorController>(_preparedControllerId);
            }
        }

        _preparedFirstPersonId = string.Empty;
        _preparedThirdPersonId = string.Empty;
        _preparedControllerId = string.Empty;
        _preparedWeaponData = null;
    }

    private void ReleaseCompletedPreparation<T>(string resourceId, Task<T> task)
        where T : UnityEngine.Object
    {
        if (_resourceMgr && task != null && task.Status == TaskStatus.RanToCompletion &&
            task.Result && !string.IsNullOrWhiteSpace(resourceId))
        {
            _resourceMgr.Release<T>(resourceId);
        }
    }

    private async Task LoadFirstPersonCharacterControllerAsync(
        WeaponDefinitionSO weaponData,
        int loadVersion)
    {
        string resourceId = weaponData.Animation.CharacterAnimatorControllerResourceId;
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            ReleaseFirstPersonCharacterController();
            return;
        }

        RuntimeAnimatorController controller =
            await GameplaySimulation.AwaitAsync(this, _resourceMgr.LoadAsync<RuntimeAnimatorController>(resourceId), "PlayerWeaponViewCtrl.await.4", abandonedAsset => { if (abandonedAsset && _resourceMgr) _resourceMgr.Release<RuntimeAnimatorController>(resourceId); });
        if (!IsLoadCurrent(loadVersion))
        {
            if (controller)
            {
                _resourceMgr.Release<RuntimeAnimatorController>(resourceId);
            }
            return;
        }
        if (!controller)
        {
            throw new InvalidOperationException(
                $"{weaponData.Basic.WeaponName} 的第一人称角色控制器不存在：{resourceId}");
        }

        RuntimeAnimatorController previousController = _firstPersonCharacterController;
        string previousResourceId = _firstPersonCharacterControllerResourceId;
        _firstPersonCharacterController = controller;
        _firstPersonCharacterControllerResourceId = resourceId;
        _firstPersonView.SetCharacterAnimatorController(controller);
        if (previousController && !string.IsNullOrWhiteSpace(previousResourceId))
        {
            _resourceMgr.Release<RuntimeAnimatorController>(previousResourceId);
        }
    }

    private async Task<GameObject> InstantiateWeaponAsync(
        string resourceId,
        Transform parent,
        WeaponIkData pose,
        bool usesProceduralPose)
    {
        if (string.IsNullOrWhiteSpace(resourceId) || !parent)
        {
            return null;
        }

        Transform stagingRoot = usesProceduralPose
            ? _firstPersonStagingRoot
            : _thirdPersonStagingRoot;
        GameObject instance = await GameplaySimulation.AwaitAsync(this, _resourceMgr.InstantiateAsync(
            resourceId,
            stagingRoot ? stagingRoot : parent), "PlayerWeaponViewCtrl.await.5", abandoned => { if (abandoned && _resourceMgr) _resourceMgr.ReleaseInstance(abandoned); });
        if (instance)
        {
            Transform instanceTransform = instance.transform;
            if (usesProceduralPose)
            {
                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    renderers[i].forceRenderingOff = true;
                    renderers[i].allowOcclusionWhenDynamic = false;
                    if (renderers[i] is SkinnedMeshRenderer skinned)
                    {
                        skinned.updateWhenOffscreen = true;
                    }
                }
            }
            instanceTransform.localPosition = usesProceduralPose
                ? Vector3.zero
                : pose.UseThirdPersonGrip ? pose.ThirdPersonGripPosition : pose.WeaponPositionOffset;
            instanceTransform.localRotation = usesProceduralPose
                ? Quaternion.identity
                : pose.UseThirdPersonGrip ? pose.ThirdPersonGripRotation : pose.WeaponRotationOffset;
            instanceTransform.localScale = !usesProceduralPose && pose.UseThirdPersonGrip
                ? pose.ThirdPersonGripScale
                : Vector3.one;
            SetLayerRecursively(instanceTransform, usesProceduralPose ? 9 : 8);
            InitializeWeaponIdle(GetWeaponAnimator(instance));
        }

        return instance;
    }

    private Animator GetWeaponAnimator(GameObject weaponInstance)
    {
        if (!weaponInstance)
        {
            return null;
        }
        if (weaponInstance.TryGetComponent(out WeaponView weaponView))
        {
            return weaponView.WeaponAnimator;
        }

        return weaponInstance.GetComponentInChildren<Animator>(true);
    }

    private static void InitializeWeaponIdle(Animator animator)
    {
        WeaponView.InitializeIdlePose(animator);
    }

    private bool IsLoadCurrent(int loadVersion)
    {
        return this && isActiveAndEnabled && loadVersion == _loadVersion;
    }

    private void PrepareFirstPersonSkinnedRenderers()
    {
        SkinnedMeshRenderer[] renderers =
            _firstPersonPoseRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].updateWhenOffscreen = true;
        }
    }

    private void AttachThirdPersonWeaponRootToHand()
    {
        Animator characterAnimator = _thirdPersonView.CharacterAnimator;
        if (!characterAnimator || !characterAnimator.isHuman)
        {
            Debug.LogError($"{name} 的第三人称角色没有可用的 Humanoid 骨架。", this);
            return;
        }

        Transform rightHand = characterAnimator.GetBoneTransform(HumanBodyBones.RightHand);
        if (!rightHand)
        {
            Debug.LogError($"{name} 的第三人称角色缺少右手骨。", this);
            return;
        }

        Transform weaponRoot = _thirdPersonView.WeaponRoot;
        Quaternion handFrame = GetHandFrame(characterAnimator, rightHand);
        if (!_hasDefaultHandFrame)
        {
            _defaultHandFrame = handFrame;
            _hasDefaultHandFrame = true;
        }
        Quaternion gripCorrection = handFrame * Quaternion.Inverse(_defaultHandFrame);
        weaponRoot.SetParent(rightHand, false);
        Vector3 handScale = rightHand.lossyScale;
        Vector3 playerScale = transform.lossyScale;
        Vector3 scale = new Vector3(
            playerScale.x / Mathf.Max(0.0001f, Mathf.Abs(handScale.x)),
            playerScale.y / Mathf.Max(0.0001f, Mathf.Abs(handScale.y)),
            playerScale.z / Mathf.Max(0.0001f, Mathf.Abs(handScale.z)));
        weaponRoot.localPosition = Vector3.Scale(gripCorrection * _thirdPersonGripPosition, scale);
        weaponRoot.localRotation = gripCorrection * Quaternion.Euler(_thirdPersonGripRotation);
        weaponRoot.localScale = scale;
    }

    private static Quaternion GetHandFrame(Animator animator, Transform hand)
    {
        Transform middle = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        Transform index = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
        Transform little = animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
        if (!middle || !index || !little)
        {
            return Quaternion.identity;
        }

        Vector3 forward = middle.position - hand.position;
        Vector3 up = Vector3.Cross(forward, index.position - little.position);
        if (forward.sqrMagnitude < 0.000001f || up.sqrMagnitude < 0.000000001f)
        {
            return Quaternion.identity;
        }
        return Quaternion.Inverse(hand.rotation) * Quaternion.LookRotation(forward, up);
    }

    private void RefreshOwnerVisibilityPolicy()
    {
        if (!_controlAuthority)
        {
            TryGetComponent(out _controlAuthority);
        }
        if (!_cameraCtrl)
        {
            _cameraCtrl = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        }
    }

    private void HandleAuthorityChanged(PlayerControlAuthority authority)
    {
        RefreshOwnerVisibilityPolicy();
        ApplyPresentationVisibility();
    }

    private void HandleViewChanged(bool isThirdPerson)
    {
        ApplyPresentationVisibility();
    }

    private bool ShouldShowFirstPersonPresentation()
    {
        bool hasViewConsumer = (_controlAuthority &&
            _controlAuthority.IsLocallyControlled) || _isObserved;
        return hasViewConsumer && (!_cameraCtrl || !_cameraCtrl.IsThirdPerson) &&
            (!_health || !_health.IsDead) &&
            _gameplayFirstPersonVisible && _weaponModelsVisible;
    }

    private void ApplyPresentationVisibility()
    {
        if (!_health)
        {
            TryGetComponent(out _health);
        }
        if (!_health || !_health.IsDead)
        {
            EnsureFirstPersonRigActive();
        }
        bool showFirstPerson = ShouldShowFirstPersonPresentation();
        SetFirstPersonRenderersHidden(!showFirstPerson);
        if (_firstPersonWeapon)
        {
            _firstPersonWeapon.SetActive(!_health || !_health.IsDead);
            if (_firstPersonScope) _firstPersonScope.enabled = showFirstPerson;
        }
        if (_thirdPersonWeapon)
        {
            _thirdPersonWeapon.SetActive(_weaponModelsVisible);
        }
    }

    private void EnsureFirstPersonRigActive()
    {
        if (_firstPersonView && !_firstPersonView.gameObject.activeSelf)
        {
            _firstPersonView.gameObject.SetActive(true);
        }
    }

    private static Transform GetOrCreateStagingRoot(Transform parent)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == StagingRootName)
            {
                child.gameObject.SetActive(false);
                return child;
            }
        }

        GameObject stagingObject = new GameObject(StagingRootName);
        Transform stagingRoot = stagingObject.transform;
        stagingRoot.SetParent(parent, false);
        stagingObject.SetActive(false);
        return stagingRoot;
    }

    private static void SetLayerRecursively(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++)
        {
            SetLayerRecursively(root.GetChild(i), layer);
        }
    }

    private void RefreshFirstPersonRendererCache()
    {
        _firstPersonRenderers.Clear();
        if (_firstPersonView)
        {
            _firstPersonView.GetComponentsInChildren(true, _firstPersonRenderers);
        }
        ApplyPresentationVisibility();
    }

    private void SetFirstPersonRenderersHidden(bool hidden)
    {
        for (int i = 0; i < _firstPersonRenderers.Count; i++)
        {
            if (_firstPersonRenderers[i])
            {
                _firstPersonRenderers[i].forceRenderingOff = hidden;
            }
        }
    }

    private void RemoveUnownedWeaponChildren(Transform weaponRoot, Transform stagingRoot)
    {
        if (!weaponRoot)
        {
            return;
        }

        for (int i = weaponRoot.childCount - 1; i >= 0; i--)
        {
            Transform child = weaponRoot.GetChild(i);
            if (child == stagingRoot)
            {
                continue;
            }

            GameObject orphan = child.gameObject;
            orphan.SetActive(false);
            if (!_resourceMgr || !_resourceMgr.ReleaseInstance(orphan))
            {
                Destroy(orphan);
            }
        }
    }

    private static Transform ResolveWeaponPoint(GameObject weapon, string pointPath)
    {
        if (!weapon || string.IsNullOrWhiteSpace(pointPath))
        {
            return null;
        }

        return weapon.transform.Find(pointPath);
    }

    private void ReleaseWeaponViews(bool releaseCharacterController = true)
    {
        if (_firstPersonView)
        {
            _firstPersonView.SetWeaponAnimator(null);
        }
        if (_thirdPersonView)
        {
            _thirdPersonView.SetWeaponAnimator(null);
        }

        ReleaseInstance(ref _firstPersonWeapon);
        ReleaseInstance(ref _thirdPersonWeapon);
        _firstPersonScope = null;
        _muzzlePoint = null;
        _thirdPersonMuzzlePoint = null;
        _currentWeaponData = null;
        if (releaseCharacterController)
        {
            ReleaseFirstPersonCharacterController();
        }
    }

    private void ReleaseFirstPersonCharacterController()
    {
        if (_firstPersonView)
        {
            _firstPersonView.SetCharacterAnimatorController(
                _defaultFirstPersonCharacterController);
        }
        if (_resourceMgr &&
            _firstPersonCharacterController &&
            !string.IsNullOrWhiteSpace(_firstPersonCharacterControllerResourceId))
        {
            _resourceMgr.Release<RuntimeAnimatorController>(
                _firstPersonCharacterControllerResourceId);
        }

        _firstPersonCharacterController = null;
        _firstPersonCharacterControllerResourceId = string.Empty;
    }

    private void ReleaseInstance(ref GameObject instance)
    {
        if (!instance)
        {
            instance = null;
            return;
        }

        instance.SetActive(false);
        bool released = _resourceMgr && _resourceMgr.ReleaseInstance(instance);
        if (!released)
        {
            if (Application.isPlaying)
            {
                Destroy(instance);
            }
            else
            {
                DestroyImmediate(instance);
            }
        }
        instance = null;
    }
}
