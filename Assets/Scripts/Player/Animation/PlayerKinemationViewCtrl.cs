using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using KINEMATION.FPSAnimationPack.Scripts.Player;
using KINEMATION.FPSAnimationPack.Scripts.Weapon;
using KINEMATION.KAnimationCore.Runtime.Core;
using KINEMATION.ProceduralRecoilAnimationSystem.Runtime;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Experimental.Animations;
using UnityEngine.Playables;

[System.Serializable]
public struct PlayerFirstPersonPresentationPose
{
    public bool IsValid;
    public Vector3 AnimatorLocalPosition;
    public Quaternion AnimatorLocalRotation;
    public Vector3 AnimatorLocalScale;
    public Vector3 WeaponRootLocalPosition;
    public Quaternion WeaponRootLocalRotation;
    public Vector3 WeaponRootLocalScale;
    public Vector3 WeaponBoneLocalPosition;
    public Quaternion WeaponBoneLocalRotation;
    public Vector3 WeaponBoneLocalScale;
    public Vector3 WeaponParentLocalPosition;
    public Quaternion WeaponParentLocalRotation;
    public Vector3 WeaponParentLocalScale;
    public Vector3 WeaponModelLocalPosition;
    public Quaternion WeaponModelLocalRotation;
    public Vector3 WeaponModelLocalScale;
    public string[] ProceduralBonePaths;
    public Vector3[] ProceduralBoneLocalPositions;
    public Quaternion[] ProceduralBoneLocalRotations;
    public Vector3[] ProceduralBoneLocalScales;
}

[DefaultExecutionOrder(200)]
[DisallowMultipleComponent]
public sealed class PlayerKinemationViewCtrl : MonoBehaviour
{
    private const float GaitSmoothing = 8f;
    private const float RightHandUnlockBlendDuration = 0.12f;
    private const float ReloadIkDisableBlendDuration = 0.05f;
    private const float ReloadIkRestoreDuration = 0.14f;
    private const float AkReloadRightArmSmoothingTime = 0.28f;
    private const string DefaultCharacterModelId = "character.anbi";
    private static readonly string[] RightFingerBoneNames =
    {
        "thumb_01_r", "thumb_02_r", "thumb_03_r",
        "index_01_r", "index_02_r", "index_03_r",
        "middle_01_r", "middle_02_r", "middle_03_r",
        "ring_01_r", "ring_02_r", "ring_03_r",
        "pinky_01_r", "pinky_02_r", "pinky_03_r"
    };
    private static readonly float[] FingerSwingLimits = { 40f, 50f, 35f };
    private static readonly float[] FingerTwistLimits = { 8f, 5f, 5f };
    private static readonly float[] FingerMinimumCurl = { 12f, 22f, 18f };

    [Header("项目动作状态")]
    [SerializeField, InspectorName("玩家移动")] private PlayerMoveCtrl _moveCtrl;
    [SerializeField, InspectorName("玩家瞄准")] private PlayerAimCtrl _aimCtrl;
    [SerializeField, InspectorName("枪械动作")] private WeaponActionCtrl _weaponActionCtrl;
    [SerializeField, InspectorName("枪械战斗")] private WeaponCombatCtrl _weaponCombatCtrl;
    [SerializeField, InspectorName("枪械表现")] private PlayerWeaponViewCtrl _weaponViewCtrl;

    [Header("KINEMATION 表现")]
    [SerializeField, InspectorName("第一人称表现")] private PlayerAnimationView _firstPersonView;
    [SerializeField, InspectorName("第一人称相机点")] private Transform _cameraPoint;
    [SerializeField, InspectorName("第一人称镜头反馈")]
    private FirstPersonCameraMotionCtrl _cameraMotionCtrl;
    [SerializeField, Range(0f, 1f), InspectorName("手臂 IK 权重")] private float _ikWeight = 1f;

    [Header("切枪表现")]
    [SerializeField, InspectorName("右下方收枪位移")]
    private Vector3 _holsterOffset = new Vector3(0.35f, -0.55f, -0.25f);
    [SerializeField, Range(0.01f, 0.15f), InspectorName("手臂跟镜头的滞后时间")]
    private float _cameraMotionLag = 0.06f;
    [SerializeField, Range(0f, 1f), InspectorName("手臂滞后幅度")]
    private float _cameraMotionLagWeight = 0.7f;

    [Header("检视表现")]
    [SerializeField, InspectorName("检视时手枪整体位移")]
    private Vector3 _inspectPositionOffset = new Vector3(0.025f, -0.02f, 0.02f);
    [SerializeField, InspectorName("检视时手枪整体旋转")]
    private Vector3 _inspectRotationOffset = new Vector3(6f, -10f, -7f);

    private ResourceMgr _resourceMgr;
    private FirstPersonCameraCtrl _cameraCtrl;
    private PlayerCharacterModelCtrl _characterModelCtrl;
    private PlayerThirdPersonGripCtrl _thirdPersonGripCtrl;
    private Animator _animator;
    private RecoilAnimation _recoilAnimation;
    private RuntimeAnimatorController _layerController;
    private FPSWeaponSettings _runtimeWeaponSettings;
    private WeaponDefinitionSO _configuredWeaponData;
    private FPSProceduralJob _job;
    private AnimationScriptPlayable _playable;
    private AnimationPlayableOutput _proceduralOutput;
    private PlayableGraph _proceduralGraph;
    private Transform _weaponBone;
    private IKTransforms _rightArm;
    private KTransform _localCameraPoint;
    private string _recoilResourceId;
    private int _weaponLoadVersion;
    private int _tacSprintLayerIndex = -1;
    private int _triggerDisciplineLayerIndex = -1;
    private int _rightHandLayerIndex = -1;
    private bool _hasGaitParameter;
    private bool _hasTacSprintWeightParameter;
    private bool _hasRightHandWeightParameter;
    private float _smoothGait;
    private float _sprintLayerWeight;
    private bool _isReady;
    private bool _hasStarted;
    private bool _hasWeaponConfigured;
    private bool _sprintActionOverrides;
    private Vector3 _restLocalPosition;
    private Quaternion _restLocalRotation;
    private Vector3 _laggedCameraPosition;
    private Vector3 _laggedCameraRotation;
    private float _holsterWeight;
    private bool _equipImpactPlayed;
    private bool _showWeaponNextFrame;
    private int _showWeaponFrame;
    private bool _isRecoilActive;
    private bool _rightHandLockRequested;
    private float _rightHandLockWeight;
    private KTransform _neutralWeaponRelativeRightHandPose;
    private float _currentIkWeight;
    private Vector3[] _rightArmBindPositions;
    private Vector3[] _rightArmBindScales;
    private Transform[] _rightArmLengthBones;
    private Transform[] _akReloadRightArmBones;
    private bool _akReloadRightArmSmoothingActive;
    private Vector3[] _akReloadSmoothedRightArmPositions;
    private Quaternion[] _akReloadSmoothedRightArmRotations;
    private Transform[] _rightFingerBones;
    private Vector3[] _rightFingerBindPositions;
    private Quaternion[] _rightFingerBindRotations;
    private Vector3[] _rightFingerBindScales;
    private PlayerFirstPersonPresentationPose _presentationPose;
    private Transform[] _presentationBones = Array.Empty<Transform>();
    private string[] _presentationBonePaths = Array.Empty<string>();
    private Vector3[] _presentationBonePositions = Array.Empty<Vector3>();
    private Quaternion[] _presentationBoneRotations = Array.Empty<Quaternion>();
    private Vector3[] _presentationBoneScales = Array.Empty<Vector3>();

    public bool TryGetPresentationPose(out PlayerFirstPersonPresentationPose pose)
    {
        pose = _presentationPose;
        return pose.IsValid;
    }

    private void Awake()
    {
        CacheProjectComponents();
        if (!TryPrepareSkeleton())
        {
            enabled = false;
        }
        else
        {
            _restLocalPosition = _animator.transform.localPosition;
            _restLocalRotation = _animator.transform.localRotation;
            _currentIkWeight = _ikWeight;
        }
    }

    private void OnEnable()
    {
        if (_weaponActionCtrl)
        {
            _weaponActionCtrl.WeaponChanged += HandleWeaponChanged;
            _weaponActionCtrl.ActionStarted += HandleActionStarted;
            _weaponActionCtrl.ActionProgressSkipped += HandleActionProgressSkipped;
            _weaponActionCtrl.ActionCompleted += HandleActionCompleted;
            _weaponActionCtrl.ActionCanceled += HandleActionCanceled;
        }
        if (_weaponCombatCtrl)
        {
            _weaponCombatCtrl.ShotFired += HandleShotFired;
        }
        if (_weaponViewCtrl)
        {
            _weaponViewCtrl.FirstPersonWeaponReady += HandleWeaponReady;
        }
        if (_cameraCtrl)
        {
            _cameraCtrl.ViewChanged += HandleViewChanged;
        }
        if (_hasStarted)
        {
            PrepareSimulationState();
        }
    }

    private void Start()
    {
        _hasStarted = true;
        PrepareSimulationState();
    }

    private void TryConfigureCurrentWeapon()
    {
        WeaponDefinitionSO weaponData = _weaponActionCtrl
            ? _weaponActionCtrl.CurrentWeaponData
            : null;
        if (weaponData && _weaponViewCtrl && _weaponViewCtrl.FirstPersonWeapon)
        {
            HandleWeaponReady(weaponData, _weaponViewCtrl.MuzzlePoint);
        }
    }

    private void Update()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(Update)))
        {
            return;
        }
        if (!_isReady)
        {
            PrepareSimulationState();
        }
        if (!_hasWeaponConfigured || !EnsureProceduralPlayable())
        {
            return;
        }

        RefreshAnimatorState();
        _job.Update();
        _job.adsWeight = _aimCtrl ? _aimCtrl.AimProgress : 0f;
        RefreshActionIkWeight();
        UpdateRightHandGripLock();
        _playable.SetJobData(_job);
        RefreshRecoilPlayback();
    }

    public void PrepareSimulationState()
    {
        if (!_animator || !_animator.isActiveAndEnabled)
        {
            return;
        }
        if (!_animator.playableGraph.IsValid())
        {
            bool fireEvents = _animator.fireEvents;
            _animator.fireEvents = false;
            _animator.Update(0f);
            _animator.fireEvents = fireEvents;
        }
        if (!_isReady || !EnsureProceduralPlayable())
        {
            InitializeKinemation();
        }
        if (!_hasWeaponConfigured)
        {
            TryConfigureCurrentWeapon();
        }
    }

    public PlayerKinemationSimulationState CaptureSimulationState()
    {
        return new PlayerKinemationSimulationState
        {
            RestLocalPosition = _restLocalPosition,
            RestLocalRotation = _restLocalRotation,
            LocalCameraPoint = _localCameraPoint,
            SmoothGait = _smoothGait,
            SprintLayerWeight = _sprintLayerWeight,
            SprintActionOverrides = _sprintActionOverrides,
            LaggedCameraPosition = _laggedCameraPosition,
            LaggedCameraRotation = _laggedCameraRotation,
            HolsterWeight = _holsterWeight,
            EquipImpactPlayed = _equipImpactPlayed,
            ShowWeaponNextFrame = _showWeaponNextFrame,
            ShowWeaponFrame = _showWeaponFrame,
            IsRecoilActive = _isRecoilActive,
            RightHandLockRequested = _rightHandLockRequested,
            RightHandLockWeight = _rightHandLockWeight,
            NeutralWeaponRelativeRightHandPose = _neutralWeaponRelativeRightHandPose,
            CurrentIkWeight = _currentIkWeight,
            AkReloadRightArmSmoothingActive = _akReloadRightArmSmoothingActive,
            AkReloadSmoothedRightArmPositions = _akReloadSmoothedRightArmPositions == null ? null : (Vector3[])_akReloadSmoothedRightArmPositions.Clone(),
            AkReloadSmoothedRightArmRotations = _akReloadSmoothedRightArmRotations == null ? null : (Quaternion[])_akReloadSmoothedRightArmRotations.Clone(),
            AnimatorLocalPosition = _animator ? _animator.transform.localPosition : Vector3.zero,
            AnimatorLocalRotation = _animator ? _animator.transform.localRotation : Quaternion.identity,
            Procedural = _job.CaptureSimulationState(),
            Recoil = _recoilAnimation ? _recoilAnimation.CaptureSimulationState() : null
        };
    }

    public void RestoreSimulationState(PlayerKinemationSimulationState state)
    {
        if (state == null)
        {
            return;
        }
        _restLocalPosition = state.RestLocalPosition;
        _restLocalRotation = state.RestLocalRotation;
        _localCameraPoint = state.LocalCameraPoint;
        _smoothGait = state.SmoothGait;
        _sprintLayerWeight = state.SprintLayerWeight;
        _sprintActionOverrides = state.SprintActionOverrides;
        _laggedCameraPosition = state.LaggedCameraPosition;
        _laggedCameraRotation = state.LaggedCameraRotation;
        _holsterWeight = state.HolsterWeight;
        _equipImpactPlayed = state.EquipImpactPlayed;
        _showWeaponNextFrame = state.ShowWeaponNextFrame;
        _showWeaponFrame = state.ShowWeaponFrame;
        _isRecoilActive = state.IsRecoilActive;
        _rightHandLockRequested = state.RightHandLockRequested;
        _rightHandLockWeight = state.RightHandLockWeight;
        _neutralWeaponRelativeRightHandPose = state.NeutralWeaponRelativeRightHandPose;
        _currentIkWeight = state.CurrentIkWeight;
        _akReloadRightArmSmoothingActive = state.AkReloadRightArmSmoothingActive;
        _akReloadSmoothedRightArmPositions = state.AkReloadSmoothedRightArmPositions == null ? null : (Vector3[])state.AkReloadSmoothedRightArmPositions.Clone();
        _akReloadSmoothedRightArmRotations = state.AkReloadSmoothedRightArmRotations == null ? null : (Quaternion[])state.AkReloadSmoothedRightArmRotations.Clone();
        if (_animator)
        {
            _animator.transform.localPosition = state.AnimatorLocalPosition;
            _animator.transform.localRotation = state.AnimatorLocalRotation;
        }
        _recoilAnimation?.RestoreSimulationState(state.Recoil);
        _job.RestoreSimulationState(state.Procedural);
        if (_playable.IsValid())
        {
            _playable.SetJobData(_job);
        }
        EvaluateSimulationAnimation(0f);
    }

    public Animator SimulationAnimator
    {
        get { return _animator; }
    }

    public Task RecoilPreparationTask { get; private set; } = Task.CompletedTask;

    public bool EvaluateSimulationAnimation(float deltaTime)
    {
        if (!GameplaySimulation.IsReplay(this) || !_proceduralGraph.IsValid() ||
            !_animator || !_animator.gameObject.activeInHierarchy)
        {
            return false;
        }
        _proceduralGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        _proceduralGraph.Evaluate(deltaTime);
        return true;
    }

    private void LateUpdate()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(LateUpdate)))
        {
            return;
        }
        if (!_animator)
        {
            return;
        }

        WeaponActionDefinition action = _weaponActionCtrl
            ? _weaponActionCtrl.CurrentAction
            : null;
        if (action != null)
        {
            float progress = Mathf.Clamp01(_weaponActionCtrl.Progress);
            if (action.ActionType == WeaponActionType.Holster)
            {
                _holsterWeight = EvaluateHolsterWeight(progress);
            }
            else if (action.ActionType == WeaponActionType.Equip)
            {
                _holsterWeight = EvaluateEquipWeight(progress);
                if (!_equipImpactPlayed && progress >= 0.82f)
                {
                    PlayEquipImpact();
                }
            }
        }

        Vector3 motionPosition = _cameraMotionCtrl
            ? _cameraMotionCtrl.CurrentMovementPositionOffset
            : Vector3.zero;
        Vector3 motionRotation = _cameraMotionCtrl
            ? _cameraMotionCtrl.CurrentMovementRotationOffset
            : Vector3.zero;
        float follow = 1f - Mathf.Exp(-GameplaySimulation.DeltaTime(this) / Mathf.Max(0.001f, _cameraMotionLag));
        _laggedCameraPosition = Vector3.Lerp(_laggedCameraPosition, motionPosition, follow);
        _laggedCameraRotation = Vector3.Lerp(_laggedCameraRotation, motionRotation, follow);
        float inspectWeight = 0f;
        if (action != null && action.ActionType == WeaponActionType.Inspect)
        {
            float progress = Mathf.Clamp01(_weaponActionCtrl.Progress);
            inspectWeight = Mathf.Sin(progress * Mathf.PI);
        }

        _animator.transform.localPosition = _restLocalPosition +
            _holsterOffset * _holsterWeight +
            _inspectPositionOffset * inspectWeight +
            (_laggedCameraPosition - motionPosition) * _cameraMotionLagWeight;
        _animator.transform.localRotation = _restLocalRotation * Quaternion.Euler(
            (_laggedCameraRotation - motionRotation) * _cameraMotionLagWeight +
            _inspectRotationOffset * inspectWeight);

        bool equipIsSettling = action != null &&
            action.ActionType == WeaponActionType.Equip &&
            _weaponActionCtrl.Progress < 0.22f;
        if (_showWeaponNextFrame && GameplaySimulation.FrameCount(this) >= _showWeaponFrame &&
            !equipIsSettling)
        {
            SetFirstPersonRenderersHidden(false);
            _showWeaponNextFrame = false;
        }

        ApplyAkReloadRightArmBoneLengthSafety(action);
        bool smoothReloadExit = action != null && IsReloadAction(action.ActionType) &&
            _weaponActionCtrl && _weaponActionCtrl.CurrentWeaponData &&
            (string.Equals(_weaponActionCtrl.CurrentWeaponData.Basic.WeaponId,
                "ak", StringComparison.Ordinal) ||
             string.Equals(_weaponActionCtrl.CurrentWeaponData.Basic.WeaponId,
                "pdw90", StringComparison.Ordinal));
        if (smoothReloadExit)
        {
            BeginAkReloadRightArmRotationSmoothing();
        }
        else if (!ShouldPreserveAkRightHandGrip(action))
        {
            ApplyAkReloadRightArmRotationSmoothing(action);
        }
        ApplyFirstPersonFingerSafety();
        CapturePresentationPose();
    }

    private void CapturePresentationPose()
    {
        Transform weaponRoot = _firstPersonView ? _firstPersonView.WeaponRoot : null;
        Transform weaponBone = weaponRoot ? weaponRoot.parent : _weaponBone;
        Transform weaponParent = weaponBone ? weaponBone.parent : null;
        GameObject weaponModel = _weaponViewCtrl ? _weaponViewCtrl.FirstPersonWeapon : null;
        if (!_animator || !weaponRoot || !weaponBone || !weaponParent || !weaponModel)
        {
            _presentationPose.IsValid = false;
            return;
        }

        CaptureProceduralBonePoses();

        _presentationPose = new PlayerFirstPersonPresentationPose
        {
            IsValid = true,
            AnimatorLocalPosition = _animator.transform.localPosition,
            AnimatorLocalRotation = _animator.transform.localRotation,
            AnimatorLocalScale = _animator.transform.localScale,
            WeaponRootLocalPosition = weaponRoot.localPosition,
            WeaponRootLocalRotation = weaponRoot.localRotation,
            WeaponRootLocalScale = weaponRoot.localScale,
            WeaponBoneLocalPosition = weaponBone.localPosition,
            WeaponBoneLocalRotation = weaponBone.localRotation,
            WeaponBoneLocalScale = weaponBone.localScale,
            WeaponParentLocalPosition = weaponParent.localPosition,
            WeaponParentLocalRotation = weaponParent.localRotation,
            WeaponParentLocalScale = weaponParent.localScale,
            WeaponModelLocalPosition = weaponModel.transform.localPosition,
            WeaponModelLocalRotation = weaponModel.transform.localRotation,
            WeaponModelLocalScale = weaponModel.transform.localScale,
            ProceduralBonePaths = _presentationBonePaths,
            ProceduralBoneLocalPositions = _presentationBonePositions,
            ProceduralBoneLocalRotations = _presentationBoneRotations,
            ProceduralBoneLocalScales = _presentationBoneScales
        };
    }

    private void CaptureProceduralBonePoses()
    {
        int count = _presentationBones != null ? _presentationBones.Length : 0;
        for (int i = 0; i < count; i++)
        {
            Transform bone = _presentationBones[i];
            if (!bone) continue;
            _presentationBonePositions[i] = bone.localPosition;
            _presentationBoneRotations[i] = bone.localRotation;
            _presentationBoneScales[i] = bone.localScale;
        }
    }

    private void OnDisable()
    {
        if (_weaponActionCtrl)
        {
            _weaponActionCtrl.WeaponChanged -= HandleWeaponChanged;
            _weaponActionCtrl.ActionStarted -= HandleActionStarted;
            _weaponActionCtrl.ActionProgressSkipped -= HandleActionProgressSkipped;
            _weaponActionCtrl.ActionCompleted -= HandleActionCompleted;
            _weaponActionCtrl.ActionCanceled -= HandleActionCanceled;
        }
        if (_weaponCombatCtrl)
        {
            _weaponCombatCtrl.ShotFired -= HandleShotFired;
        }
        if (_weaponViewCtrl)
        {
            _weaponViewCtrl.FirstPersonWeaponReady -= HandleWeaponReady;
        }
        if (_cameraCtrl)
        {
            _cameraCtrl.ViewChanged -= HandleViewChanged;
        }

        _weaponLoadVersion++;
        _akReloadRightArmSmoothingActive = false;
        ResetRightHandGripLock();
        StopActiveRecoil();
        ReleaseRecoilProfile();
        if (_animator)
        {
            _animator.transform.localPosition = _restLocalPosition;
            _animator.transform.localRotation = _restLocalRotation;
        }
        SetFirstPersonRenderersHidden(true);
        _hasWeaponConfigured = false;
        _configuredWeaponData = null;
        _showWeaponNextFrame = false;
        _isReady = false;
        _currentIkWeight = _ikWeight;
        ReleaseProceduralPlayable();
        if (_runtimeWeaponSettings)
        {
            Destroy(_runtimeWeaponSettings);
            _runtimeWeaponSettings = null;
        }
    }

    private void CacheProjectComponents()
    {
        _cameraCtrl = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        TryGetComponent(out _thirdPersonGripCtrl);
        TryGetComponent(out _characterModelCtrl);
        if (!_moveCtrl)
        {
            TryGetComponent(out _moveCtrl);
        }
        if (!_aimCtrl)
        {
            TryGetComponent(out _aimCtrl);
        }
        if (!_weaponActionCtrl)
        {
            TryGetComponent(out _weaponActionCtrl);
        }
        if (!_weaponCombatCtrl)
        {
            TryGetComponent(out _weaponCombatCtrl);
        }
        if (!_weaponViewCtrl)
        {
            TryGetComponent(out _weaponViewCtrl);
        }
        if (!_cameraPoint)
        {
            Camera viewCamera = GetComponentInChildren<Camera>(true);
            if (viewCamera)
            {
                _cameraPoint = viewCamera.transform;
            }
        }
        if (!_cameraMotionCtrl)
        {
            _cameraMotionCtrl = GetComponentInChildren<FirstPersonCameraMotionCtrl>(true);
        }
    }

    private bool TryPrepareSkeleton()
    {
        _animator = _firstPersonView ? _firstPersonView.CharacterAnimator : null;
        if (!_animator)
        {
            Debug.LogError($"{name} 未配置 KINEMATION 第一人称 Animator。", this);
            return false;
        }

        Transform root = _animator.transform;
        Transform skeletonRoot = FindChild(root, "root");
        _weaponBone = FindChild(root, "ik_hand_gun");
        Transform additiveBone = FindOrCreateChild(skeletonRoot, "ik_hand_gun_additive");
        _rightArm = CreateArm(root, "hand_r", "lowerarm_r", "upperarm_r");
        IKTransforms leftArm = CreateArm(root, "hand_l", "lowerarm_l", "upperarm_l");
        CacheRightArmBindLengths();
        CacheRightFingerBindPose(root);

        if (!skeletonRoot || !_weaponBone || !_cameraPoint ||
            !_rightArm.tip || !_rightArm.mid || !_rightArm.root ||
            !leftArm.tip || !leftArm.mid || !leftArm.root)
        {
            Debug.LogError($"{name} 的 KINEMATION 手臂骨架不完整。", this);
            return false;
        }

        CachePresentationBones(root, leftArm);

        _job = new FPSProceduralJob
        {
            animator = _animator,
            skeletonRoot = skeletonRoot,
            rightArm = _rightArm,
            leftArm = leftArm,
            weaponBone = _weaponBone,
            weaponBoneAdditive = additiveBone,
            cameraSocket = _cameraPoint
        };
        return true;
    }

    private void CachePresentationBones(Transform animatorRoot, IKTransforms leftArm)
    {
        Transform[] candidates =
        {
            FindChild(animatorRoot, "clavicle_l"),
            leftArm.root,
            leftArm.mid,
            leftArm.tip,
            FindChild(animatorRoot, "clavicle_r"),
            _rightArm.root,
            _rightArm.mid,
            _rightArm.tip,
            _weaponBone
        };
        List<Transform> bones = new List<Transform>(candidates.Length);
        List<string> paths = new List<string>(candidates.Length);
        for (int i = 0; i < candidates.Length; i++)
        {
            Transform bone = candidates[i];
            if (!bone || bones.Contains(bone)) continue;
            bones.Add(bone);
            paths.Add(GetRelativePath(animatorRoot, bone));
        }

        _presentationBones = bones.ToArray();
        _presentationBonePaths = paths.ToArray();
        _presentationBonePositions = new Vector3[_presentationBones.Length];
        _presentationBoneRotations = new Quaternion[_presentationBones.Length];
        _presentationBoneScales = new Vector3[_presentationBones.Length];
    }

    private static string GetRelativePath(Transform root, Transform target)
    {
        if (!root || !target || target == root) return string.Empty;
        Stack<string> names = new Stack<string>();
        Transform current = target;
        while (current && current != root)
        {
            names.Push(current.name);
            current = current.parent;
        }
        return current == root ? string.Join("/", names) : string.Empty;
    }

    private void InitializeKinemation()
    {
        if (!_animator || !_animator.playableGraph.IsValid())
        {
            return;
        }

        if (!_job.animator || _job.animator != _animator)
        {
            if (!TryPrepareSkeleton())
            {
                _isReady = false;
                return;
            }
        }

        _recoilAnimation = _animator.GetComponent<RecoilAnimation>();
        if (!_recoilAnimation)
        {
            _recoilAnimation = _animator.gameObject.AddComponent<RecoilAnimation>();
        }

        _job.recoilAnimation = _recoilAnimation;
        KTransform root = new KTransform(_animator.transform);
        _localCameraPoint = root.GetRelativeTransform(new KTransform(_cameraPoint), false);
        _isReady = EnsureProceduralPlayable();
    }

    private bool EnsureProceduralPlayable()
    {
        if (!_animator || !_animator.isActiveAndEnabled ||
            !_animator.playableGraph.IsValid())
        {
            return false;
        }
        if (_playable.IsValid() && _proceduralOutput.IsOutputValid())
        {
            return true;
        }

        ReleaseProceduralPlayable();
        _job.Setup();
        _proceduralGraph = _animator.playableGraph;
        if (GameplaySimulation.IsReplay(this))
        {
            _proceduralGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        }
        _playable = AnimationScriptPlayable.Create(_proceduralGraph, _job);
        _proceduralOutput = AnimationPlayableOutput.Create(
            _proceduralGraph, "GunDemo KINEMATION Output", _animator);
        _proceduralOutput.SetAnimationStreamSource(AnimationStreamSource.PreviousInputs);
        _proceduralOutput.SetSourcePlayable(_playable);
        RefreshLayerIndices();
        return true;
    }

    private void ReleaseProceduralPlayable()
    {
        if (_proceduralGraph.IsValid())
        {
            if (_proceduralOutput.IsOutputValid())
            {
                _proceduralGraph.DestroyOutput(_proceduralOutput);
            }
            if (_playable.IsValid())
            {
                _proceduralGraph.DestroyPlayable(_playable);
            }
        }

        _proceduralOutput = default;
        _playable = default;
        _proceduralGraph = default;
    }

    private void RefreshAnimatorState()
    {
        if (_layerController != _animator.runtimeAnimatorController)
        {
            RefreshLayerIndices();
        }

        float desiredGait = 0f;
        if (_moveCtrl && !_moveCtrl.IsVaulting && !_moveCtrl.IsSliding)
        {
            desiredGait = _moveCtrl.IsSprinting
                ? 3f
                : Mathf.Clamp01(_moveCtrl.MoveInput.magnitude);
        }

        _smoothGait = Mathf.Lerp(
            _smoothGait,
            desiredGait,
            KMath.ExpDecayAlpha(GaitSmoothing, GameplaySimulation.DeltaTime(this)));
        if (_hasGaitParameter)
            _animator.SetFloat(PlayerAnimatorContract.Gait, _smoothGait);
        float targetSprintWeight = _sprintActionOverrides || !_moveCtrl || !_moveCtrl.IsSprinting
            ? 0f
            : 1f;
        _sprintLayerWeight = _sprintActionOverrides
            ? 0f
            : Mathf.MoveTowards(_sprintLayerWeight, targetSprintWeight, GameplaySimulation.DeltaTime(this) / 0.14f);
        SetLayerWeight(_tacSprintLayerIndex, _sprintLayerWeight);

        float triggerWeight = _runtimeWeaponSettings &&
            _runtimeWeaponSettings.useSprintTriggerDiscipline &&
            _hasTacSprintWeightParameter
            ? _animator.GetFloat(PlayerAnimatorContract.TacSprintWeight)
            : 0f;
        SetLayerWeight(_triggerDisciplineLayerIndex, triggerWeight);
        SetLayerWeight(
            _rightHandLayerIndex,
            _hasRightHandWeightParameter
                ? _animator.GetFloat(PlayerAnimatorContract.RightHandWeight) : 0f);
    }

    private void RefreshLayerIndices()
    {
        _layerController = _animator.runtimeAnimatorController;
        _tacSprintLayerIndex = _animator.GetLayerIndex(
            PlayerAnimatorContract.TacSprintLayerName);
        _triggerDisciplineLayerIndex = _animator.GetLayerIndex(
            PlayerAnimatorContract.TriggerDisciplineLayerName);
        _rightHandLayerIndex = _animator.GetLayerIndex(
            PlayerAnimatorContract.RightHandLayerName);
        _hasGaitParameter = false;
        _hasTacSprintWeightParameter = false;
        _hasRightHandWeightParameter = false;
        foreach (AnimatorControllerParameter parameter in _animator.parameters)
        {
            if (parameter.type != AnimatorControllerParameterType.Float) continue;
            if (parameter.nameHash == PlayerAnimatorContract.Gait)
                _hasGaitParameter = true;
            else if (parameter.nameHash == PlayerAnimatorContract.TacSprintWeight)
                _hasTacSprintWeightParameter = true;
            else if (parameter.nameHash == PlayerAnimatorContract.RightHandWeight)
                _hasRightHandWeightParameter = true;
        }
    }

    private void HandleWeaponReady(WeaponDefinitionSO weaponData, Transform muzzlePoint)
    {
        ClearWeaponPose();
        SetFirstPersonRenderersHidden(true);
        ConfigureWeapon(weaponData);
    }

    private void HandleWeaponChanged(WeaponDefinitionSO weaponData)
    {
        if (!_hasWeaponConfigured || _configuredWeaponData != weaponData)
        {
            ClearWeaponPose();
        }
        _holsterWeight = 1f;
        _sprintActionOverrides = false;
    }

    private void ClearWeaponPose()
    {
        _weaponLoadVersion++;
        _akReloadRightArmSmoothingActive = false;
        ResetRightHandGripLock();
        StopActiveRecoil();
        if (_firstPersonView)
        {
            _firstPersonView.SetProceduralAutomaticFirePose(false);
        }
        if (_recoilAnimation)
        {
            _recoilAnimation.Init(null, 1f, FireMode.Semi);
        }
        _hasWeaponConfigured = false;
        _configuredWeaponData = null;
        _showWeaponNextFrame = false;
        _laggedCameraPosition = _cameraMotionCtrl
            ? _cameraMotionCtrl.CurrentMovementPositionOffset
            : Vector3.zero;
        _laggedCameraRotation = _cameraMotionCtrl
            ? _cameraMotionCtrl.CurrentMovementRotationOffset
            : Vector3.zero;
        SetFirstPersonRenderersHidden(true);
        if (!_isReady)
        {
            return;
        }

        _job.gunSettings = null;
        _job.aimPointTransform = null;
        _job.recoilAnimation = null;
        Animator sampledAnimator = _job.animator;
        _job.animator = null;
        _job.Update();
        _job.animator = sampledAnimator;
        if (_playable.IsValid())
        {
            _playable.SetJobData(_job);
        }
    }

    private void ConfigureWeapon(WeaponDefinitionSO weaponData)
    {
        if (!_isReady || !weaponData || !_weaponViewCtrl.FirstPersonWeapon)
        {
            return;
        }

        int loadVersion = ++_weaponLoadVersion;
        _firstPersonView.SetProceduralAutomaticFirePose(
            weaponData.Fire.DefaultMode == WeaponFireMode.Automatic);
        ReleaseRecoilProfile();
        if (_runtimeWeaponSettings)
        {
            Destroy(_runtimeWeaponSettings);
        }
        _runtimeWeaponSettings = CreateRuntimeSettings(weaponData, null);
        ConfigureWeaponPose(weaponData, _weaponViewCtrl.FirstPersonWeapon.transform);
        if (!EnsureProceduralPlayable())
        {
            _isReady = false;
            return;
        }
        _job.recoilAnimation = _recoilAnimation;
        _job.Update();
        _job.adsWeight = _aimCtrl ? _aimCtrl.AimProgress : 0f;
        _currentIkWeight = _ikWeight;
        _job.ikWeight = _currentIkWeight;
        _playable.SetJobData(_job);
        _hasWeaponConfigured = true;
        _configuredWeaponData = weaponData;
        _showWeaponFrame = GameplaySimulation.FrameCount(this) + 2;
        _showWeaponNextFrame = true;
        RecoilPreparationTask = LoadWeaponRecoilAsync(weaponData, loadVersion);
    }

    private async Task LoadWeaponRecoilAsync(WeaponDefinitionSO weaponData, int loadVersion)
    {
        string resourceId = weaponData.Animation.KinemationRecoilResourceId;
        RecoilAnimData recoilData;
        try
        {
            recoilData = await LoadRecoilAsync(resourceId);
        }
        catch (Exception exception)
        {
            if (this && isActiveAndEnabled && loadVersion == _weaponLoadVersion)
            {
                Debug.LogWarning($"{name} 的枪械后坐力资源加载失败：{exception.Message}", this);
            }
            return;
        }
        if (!this || !isActiveAndEnabled || loadVersion != _weaponLoadVersion)
        {
            ReleaseLoadedRecoil(resourceId, recoilData);
            return;
        }

        _recoilResourceId = resourceId;
        _runtimeWeaponSettings.recoilAnimData = recoilData;
        InitializeRecoil(weaponData, recoilData);
    }

    private FPSWeaponSettings CreateRuntimeSettings(
        WeaponDefinitionSO weaponData,
        RecoilAnimData recoilData)
    {
        FPSWeaponSettings settings = ScriptableObject.CreateInstance<FPSWeaponSettings>();
        settings.hideFlags = HideFlags.DontSave;
        settings.rotationOffset = weaponData.Ik.WeaponRotationOffset;
        settings.ikOffset = weaponData.Ik.WeaponPositionOffset;
        settings.leftClavicleOffset = weaponData.Ik.LeftClavicleOffset;
        settings.rightClavicleOffset = weaponData.Ik.RightClavicleOffset;
        settings.aimPointOffset = weaponData.Ik.AimPointOffset;
        settings.rightHandSprintOffset = weaponData.Ik.SprintRightHandRotationOffset;
        settings.adsBlend = weaponData.Ik.AdsBlend;
        settings.recoilAnimData = recoilData;
        settings.useSprintTriggerDiscipline =
            weaponData.Animation.UsesSprintTriggerDiscipline;
        return settings;
    }

    private void ConfigureWeaponPose(WeaponDefinitionSO weaponData, Transform weapon)
    {
        SampleWeaponIdlePose();
        if (_thirdPersonGripCtrl)
        {
            _thirdPersonGripCtrl.CacheNeutralGrip();
        }

        Transform aimPoint = FindOrCreateChild(weapon, "AimPoint");
        aimPoint.localPosition = weaponData.Ik.AimPointLocalPosition;
        aimPoint.localRotation = Quaternion.identity;

        KTransform weaponTransform = new KTransform(_weaponBone);
        _job.defaultRightHandPose = new KTransform(_rightArm.tip).GetRelativeTransform(
            weaponTransform,
            false);
        KTransform offsetWeaponTransform = weaponTransform;
        offsetWeaponTransform.rotation = KAnimationMath.RotateInSpace(
            offsetWeaponTransform,
            offsetWeaponTransform,
            _runtimeWeaponSettings.rotationOffset,
            1f);
        _neutralWeaponRelativeRightHandPose =
            offsetWeaponTransform.GetRelativeTransform(
                new KTransform(_rightArm.tip),
                false);
        _job.lockedWeaponRelativeRightHandPose = _neutralWeaponRelativeRightHandPose;
        KTransform root = new KTransform(_animator.transform);
        KTransform localWeapon = root.GetRelativeTransform(weaponTransform, false);
        localWeapon.rotation *= _runtimeWeaponSettings.rotationOffset;
        _job.additiveAdsPose.position = _localCameraPoint.position - localWeapon.position;
        _job.additiveAdsPose.rotation = Quaternion.Inverse(localWeapon.rotation);
        _job.aimPointTransform = aimPoint;
        _job.gunSettings = _runtimeWeaponSettings;
    }

    private void SampleWeaponIdlePose()
    {
        if (!_animator || !_animator.runtimeAnimatorController)
        {
            return;
        }
        if (_proceduralOutput.IsOutputValid())
        {
            _proceduralOutput.SetSourcePlayable(Playable.Null);
        }
        try
        {
            _animator.Rebind();
            int idleState = Animator.StringToHash("Base Layer.Idle");
            if (_animator.HasState(0, idleState))
            {
                _animator.Play(idleState, 0, 0f);
            }
            _animator.Update(0f);
            AnimationClip idleClip = WeaponAnimationClipResolver.GetFirstPersonIdle(
                _animator.runtimeAnimatorController);
            if (idleClip)
            {
                idleClip.SampleAnimation(_animator.gameObject, 0f);
            }
        }
        finally
        {
            if (_proceduralOutput.IsOutputValid() && _playable.IsValid())
            {
                _proceduralOutput.SetSourcePlayable(_playable);
            }
        }
    }

    private async Task<RecoilAnimData> LoadRecoilAsync(string resourceId)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            return null;
        }

        _resourceMgr = ResourceMgr.instance;
        return await _resourceMgr.LoadAsync<RecoilAnimData>(resourceId);
    }

    private void InitializeRecoil(WeaponDefinitionSO weaponData, RecoilAnimData recoilData)
    {
        if (!_recoilAnimation || !recoilData)
        {
            return;
        }

        float roundsPerMinute = Mathf.Max(1f, weaponData.Fire.AutomaticRpm);
        _recoilAnimation.Init(recoilData, roundsPerMinute, FireMode.Semi);
        _isRecoilActive = false;
    }

    private void HandleShotFired(WeaponDefinitionSO weaponData)
    {
        if (_recoilAnimation)
        {
            _recoilAnimation.isAiming = _aimCtrl && _aimCtrl.IsAiming;
            _recoilAnimation.Play();
            _isRecoilActive = _recoilAnimation.RecoilData;
        }
    }

    private void RefreshRecoilPlayback()
    {
        if (!_isRecoilActive || !_recoilAnimation)
        {
            return;
        }

        bool keepAutomaticRecoilRunning =
            _recoilAnimation.fireMode == FireMode.Auto &&
            _weaponCombatCtrl &&
            _weaponCombatCtrl.IsFireHeld &&
            _weaponCombatCtrl.MagazineAmmo > 0;
        if (!keepAutomaticRecoilRunning)
        {
            StopActiveRecoil();
        }
    }

    private void StopActiveRecoil()
    {
        if (_isRecoilActive && _recoilAnimation && _recoilAnimation.RecoilData)
        {
            _recoilAnimation.Stop();
        }
        _isRecoilActive = false;
    }

    private void UpdateRightHandGripLock()
    {
        WeaponActionDefinition action = _weaponActionCtrl
            ? _weaponActionCtrl.CurrentAction
            : null;
        bool preserveGrip = ShouldPreserveAkRightHandGrip(action);
        bool restoringAkReloadGrip = !preserveGrip &&
            _weaponActionCtrl && _weaponActionCtrl.CurrentWeaponData &&
            string.Equals(_weaponActionCtrl.CurrentWeaponData.Basic.WeaponId,
                "ak", StringComparison.Ordinal) &&
            _currentIkWeight < _ikWeight - 0.0001f;
        bool fireLock = _weaponCombatCtrl &&
            _weaponCombatCtrl.IsFireHeld &&
            _weaponCombatCtrl.MagazineAmmo > 0 &&
            !ShouldUseAuthoredReloadHands(action) &&
            _currentIkWeight >= _ikWeight - 0.0001f;
        bool shouldLock = preserveGrip || fireLock || restoringAkReloadGrip;
        if (preserveGrip || restoringAkReloadGrip)
        {
            _job.lockedWeaponRelativeRightHandPose = _neutralWeaponRelativeRightHandPose;
        }
        else if (fireLock && !_rightHandLockRequested && _weaponBone && _rightArm.tip)
        {
            _job.lockedWeaponRelativeRightHandPose =
                new KTransform(_weaponBone).GetRelativeTransform(
                    new KTransform(_rightArm.tip),
                    false);
        }

        _rightHandLockRequested = shouldLock;
        if (shouldLock)
        {
            _rightHandLockWeight = 1f;
        }
        else
        {
            _rightHandLockWeight = Mathf.MoveTowards(
                _rightHandLockWeight,
                0f,
                GameplaySimulation.DeltaTime(this) / RightHandUnlockBlendDuration);
        }
        _job.rightHandLockWeight = _rightHandLockWeight;
    }

    private void ResetRightHandGripLock()
    {
        _rightHandLockRequested = false;
        _rightHandLockWeight = 0f;
        _job.rightHandLockWeight = 0f;
    }

    private void RefreshActionIkWeight()
    {
        WeaponActionDefinition action = _weaponActionCtrl
            ? _weaponActionCtrl.CurrentAction
            : null;
        if (ShouldUseAuthoredReloadHands(action))
        {
            _currentIkWeight = Mathf.MoveTowards(
                _currentIkWeight,
                0f,
                GameplaySimulation.DeltaTime(this) / ReloadIkDisableBlendDuration);
        }
        else
        {
            _currentIkWeight = Mathf.MoveTowards(
                _currentIkWeight,
                _ikWeight,
                GameplaySimulation.DeltaTime(this) / ReloadIkRestoreDuration);
        }
        _job.ikWeight = _currentIkWeight;
        _job.rightArmIkWeight = ShouldPreserveAkRightHandGrip(action)
            ? _ikWeight
            : _currentIkWeight;
    }

    private void CacheRightFingerBindPose(Transform root)
    {
        _rightFingerBones = new Transform[RightFingerBoneNames.Length];
        _rightFingerBindPositions = new Vector3[RightFingerBoneNames.Length];
        _rightFingerBindRotations = new Quaternion[RightFingerBoneNames.Length];
        _rightFingerBindScales = new Vector3[RightFingerBoneNames.Length];
        for (int i = 0; i < RightFingerBoneNames.Length; i++)
        {
            Transform bone = FindChild(root, RightFingerBoneNames[i]);
            _rightFingerBones[i] = bone;
            _rightFingerBindPositions[i] = bone ? bone.localPosition : Vector3.zero;
            _rightFingerBindRotations[i] = bone ? bone.localRotation : Quaternion.identity;
            _rightFingerBindScales[i] = bone ? bone.localScale : Vector3.one;
        }
    }

    private void CacheRightArmBindLengths()
    {
        List<Transform> chain = new List<Transform>();
        Transform current = _rightArm.tip;
        while (current && current != _animator.transform)
        {
            chain.Add(current);
            current = current.parent;
        }
        _akReloadRightArmBones = chain.ToArray();
        _rightArmLengthBones = new[]
        {
            _rightArm.root,
            _rightArm.mid,
            _rightArm.tip
        };
        _rightArmBindPositions = new Vector3[_rightArmLengthBones.Length];
        _rightArmBindScales = new Vector3[_rightArmLengthBones.Length];
        for (int i = 0; i < _rightArmLengthBones.Length; i++)
        {
            Transform bone = _rightArmLengthBones[i];
            _rightArmBindPositions[i] = bone ? bone.localPosition : Vector3.zero;
            _rightArmBindScales[i] = bone ? bone.localScale : Vector3.one;
        }
    }

    private void ApplyAkReloadRightArmBoneLengthSafety(WeaponActionDefinition action)
    {
        if ((!ShouldUseAuthoredReloadHands(action) &&
                !_akReloadRightArmSmoothingActive) ||
            _rightArmBindPositions == null ||
            _rightArmBindScales == null)
        {
            return;
        }

        Transform[] bones = _rightArmLengthBones ?? Array.Empty<Transform>();
        for (int i = 0; i < bones.Length; i++)
        {
            Transform bone = bones[i];
            if (!bone)
            {
                continue;
            }
            bone.localPosition = _rightArmBindPositions[i];
            bone.localScale = _rightArmBindScales[i];
        }
    }

    private void BeginAkReloadRightArmRotationSmoothing()
    {
        Transform[] bones = GetAkReloadRightArmBones();
        _akReloadSmoothedRightArmPositions = new Vector3[bones.Length];
        _akReloadSmoothedRightArmRotations = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            _akReloadSmoothedRightArmPositions[i] = bones[i]
                ? bones[i].localPosition
                : Vector3.zero;
            _akReloadSmoothedRightArmRotations[i] = bones[i]
                ? bones[i].localRotation
                : Quaternion.identity;
        }
        _akReloadRightArmSmoothingActive = true;
    }

    private void ApplyAkReloadRightArmRotationSmoothing(WeaponActionDefinition action)
    {
        bool authoredReload = ShouldUseAuthoredReloadHands(action);
        if (!_akReloadRightArmSmoothingActive)
        {
            if (authoredReload)
            {
                BeginAkReloadRightArmRotationSmoothing();
            }
            else
            {
                return;
            }
        }

        Transform[] bones = GetAkReloadRightArmBones();
        if (_akReloadSmoothedRightArmRotations == null ||
            _akReloadSmoothedRightArmRotations.Length != bones.Length)
        {
            BeginAkReloadRightArmRotationSmoothing();
        }

        float follow = 1f - Mathf.Exp(
            -GameplaySimulation.DeltaTime(this) / AkReloadRightArmSmoothingTime);
        float maximumRemainingDistance = 0f;
        float maximumRemainingAngle = 0f;
        for (int i = 0; i < bones.Length; i++)
        {
            Transform bone = bones[i];
            if (!bone)
            {
                continue;
            }

            Vector3 authoredPosition = bone.localPosition;
            Vector3 smoothedPosition = Vector3.Lerp(
                _akReloadSmoothedRightArmPositions[i],
                authoredPosition,
                follow);
            _akReloadSmoothedRightArmPositions[i] = smoothedPosition;
            bone.localPosition = smoothedPosition;
            maximumRemainingDistance = Mathf.Max(
                maximumRemainingDistance,
                Vector3.Distance(smoothedPosition, authoredPosition));

            Quaternion authoredRotation = bone.localRotation;
            Quaternion smoothedRotation = Quaternion.Slerp(
                _akReloadSmoothedRightArmRotations[i],
                authoredRotation,
                follow);
            _akReloadSmoothedRightArmRotations[i] = smoothedRotation;
            bone.localRotation = smoothedRotation;
            maximumRemainingAngle = Mathf.Max(
                maximumRemainingAngle,
                Quaternion.Angle(smoothedRotation, authoredRotation));
        }

        if (!authoredReload &&
            maximumRemainingDistance <= 0.00025f &&
            maximumRemainingAngle <= 0.25f)
        {
            _akReloadRightArmSmoothingActive = false;
        }
    }

    private Transform[] GetAkReloadRightArmBones()
    {
        return _akReloadRightArmBones ?? Array.Empty<Transform>();
    }

    private void ApplyFirstPersonFingerSafety()
    {
        if (!_hasWeaponConfigured || !_characterModelCtrl ||
            string.Equals(_characterModelCtrl.CurrentModelId, DefaultCharacterModelId,
                StringComparison.Ordinal) || _rightFingerBones == null)
        {
            return;
        }

        for (int i = 0; i < _rightFingerBones.Length; i++)
        {
            Transform bone = _rightFingerBones[i];
            if (!bone)
            {
                continue;
            }

            int jointIndex = i % 3;
            Quaternion delta = Quaternion.Inverse(_rightFingerBindRotations[i]) *
                bone.localRotation;
            Quaternion safeDelta = ClampSwingTwist(
                delta,
                Vector3.right,
                FingerSwingLimits[jointIndex],
                FingerTwistLimits[jointIndex]);
            if (i >= 3)
            {
                Vector3 euler = safeDelta.eulerAngles;
                float curl = Mathf.DeltaAngle(0f, euler.z);
                if (curl > -FingerMinimumCurl[jointIndex])
                {
                    euler.x = Mathf.DeltaAngle(0f, euler.x);
                    euler.y = Mathf.DeltaAngle(0f, euler.y);
                    euler.z = -FingerMinimumCurl[jointIndex];
                    safeDelta = ClampSwingTwist(
                        Quaternion.Euler(euler),
                        Vector3.right,
                        FingerSwingLimits[jointIndex],
                        FingerTwistLimits[jointIndex]);
                }
            }
            bone.localRotation = _rightFingerBindRotations[i] * safeDelta;
            bone.localPosition = _rightFingerBindPositions[i];
            bone.localScale = _rightFingerBindScales[i];
        }
    }

    private static Quaternion ClampSwingTwist(
        Quaternion rotation,
        Vector3 twistAxis,
        float swingLimit,
        float twistLimit)
    {
        Vector3 rotationVector = new Vector3(rotation.x, rotation.y, rotation.z);
        Vector3 projected = Vector3.Project(rotationVector, twistAxis);
        Quaternion twist = new Quaternion(projected.x, projected.y, projected.z, rotation.w);
        float twistMagnitude = Mathf.Sqrt(
            twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w);
        twist = twistMagnitude > 0.00001f
            ? new Quaternion(
                twist.x / twistMagnitude,
                twist.y / twistMagnitude,
                twist.z / twistMagnitude,
                twist.w / twistMagnitude)
            : Quaternion.identity;

        Quaternion swing = rotation * Quaternion.Inverse(twist);
        swing.ToAngleAxis(out float swingAngle, out Vector3 swingAxis);
        if (swingAngle > 180f)
        {
            swingAngle = 360f - swingAngle;
            swingAxis = -swingAxis;
        }
        Quaternion clampedSwing = swingAngle > swingLimit && swingAxis.sqrMagnitude > 0.00001f
            ? Quaternion.AngleAxis(swingLimit, swingAxis.normalized)
            : swing;

        float signedTwist = 2f * Mathf.Atan2(
            Vector3.Dot(new Vector3(twist.x, twist.y, twist.z), twistAxis),
            twist.w) * Mathf.Rad2Deg;
        signedTwist = Mathf.DeltaAngle(0f, signedTwist);
        Quaternion clampedTwist = Quaternion.AngleAxis(
            Mathf.Clamp(signedTwist, -twistLimit, twistLimit),
            twistAxis);
        return clampedSwing * clampedTwist;
    }

    private void HandleActionStarted(
        WeaponActionDefinition action,
        bool startedWhileAiming)
    {
        _sprintActionOverrides = action != null &&
            (IsReloadAction(action.ActionType) || action.ActionType == WeaponActionType.Inspect);
        if (ShouldUseAuthoredReloadHands(action))
        {
            _akReloadRightArmSmoothingActive = false;
        }
        if (_sprintActionOverrides)
        {
            _sprintLayerWeight = 0f;
            SetLayerWeight(_tacSprintLayerIndex, 0f);
        }
        if (action != null && action.ActionType == WeaponActionType.Equip)
        {
            _equipImpactPlayed = false;
            _holsterWeight = 1f;
        }
        if (_firstPersonView)
        {
            _firstPersonView.StartWeaponAction(action, startedWhileAiming);
        }
    }

    private void HandleActionCompleted(WeaponActionType actionType)
    {
        if (_weaponActionCtrl && _weaponActionCtrl.CurrentAction != null)
        {
            return;
        }

        if (actionType == WeaponActionType.Holster)
        {
            _holsterWeight = 1f;
            SetFirstPersonRenderersHidden(true);
        }
        else if (actionType == WeaponActionType.Equip)
        {
            PlayEquipImpact();
            _holsterWeight = 0f;
        }
        if (IsReloadAction(actionType) || actionType == WeaponActionType.Inspect)
        {
            _sprintActionOverrides = false;
        }
        if (_firstPersonView)
        {
            _firstPersonView.CompleteWeaponAction(actionType);
        }
    }

    private void HandleActionProgressSkipped(
        WeaponActionDefinition action,
        bool startedWhileAiming,
        float normalizedProgress)
    {
        if (_firstPersonView)
        {
            _firstPersonView.SkipWeaponActionToProgress(
                action,
                startedWhileAiming,
                normalizedProgress);
        }
    }

    private void HandleActionCanceled(
        WeaponActionType actionType,
        WeaponActionCancelReason cancelReason)
    {
        if (IsReloadAction(actionType) || actionType == WeaponActionType.Inspect)
        {
            _sprintActionOverrides = false;
        }
        if (actionType == WeaponActionType.Equip ||
            actionType == WeaponActionType.Holster)
        {
            _holsterWeight = 0f;
        }
        if (_firstPersonView)
        {
            _firstPersonView.CancelWeaponAction(actionType);
        }
    }

    private void SetLayerWeight(int layerIndex, float weight)
    {
        if (layerIndex >= 0)
        {
            _animator.SetLayerWeight(layerIndex, Mathf.Clamp01(weight));
        }
    }

    private static bool IsReloadAction(WeaponActionType actionType)
    {
        return actionType == WeaponActionType.Reload ||
            actionType == WeaponActionType.EmptyReload ||
            actionType == WeaponActionType.PerRoundStart ||
            actionType == WeaponActionType.PerRoundInsert ||
            actionType == WeaponActionType.PerRoundEnd;
    }

    private bool ShouldUseAuthoredReloadHands(WeaponActionDefinition action)
    {
        return action != null &&
            IsReloadAction(action.ActionType) &&
            _weaponActionCtrl &&
            _weaponActionCtrl.CurrentWeaponData &&
            string.Equals(
                _weaponActionCtrl.CurrentWeaponData.Basic.WeaponId,
                "ak",
                StringComparison.Ordinal);
    }

    private bool ShouldPreserveAkRightHandGrip(WeaponActionDefinition action)
    {
        if (!_weaponActionCtrl || !_weaponActionCtrl.CurrentWeaponData ||
            !string.Equals(
                _weaponActionCtrl.CurrentWeaponData.Basic.WeaponId,
                "ak",
                StringComparison.Ordinal))
        {
            return false;
        }

        return (action != null && IsReloadAction(action.ActionType)) ||
            (_moveCtrl && _moveCtrl.IsSprinting);
    }

    private void PlayEquipImpact()
    {
        if (_equipImpactPlayed)
        {
            return;
        }

        _equipImpactPlayed = true;
        if (_cameraMotionCtrl)
        {
            _cameraMotionCtrl.AddImpulse(
                new Vector3(0f, -0.016f, -0.018f),
                new Vector3(0.8f, 0f, 0.3f),
                0.035f,
                0.14f);
        }
    }

    private float EvaluateEquipWeight(float progress)
    {
        if (progress < 0.72f)
        {
            float body = progress / 0.72f;
            float remaining = 1f - body;
            return 1f - 1.08f * (1f - remaining * remaining * remaining);
        }

        float settle = (progress - 0.72f) / 0.28f;
        return -0.08f * (1f - Mathf.SmoothStep(0f, 1f, settle));
    }

    private float EvaluateHolsterWeight(float progress)
    {
        if (progress < 0.8f)
        {
            float body = progress / 0.8f;
            float remaining = 1f - body;
            return 1.08f * (1f - remaining * remaining);
        }

        float settle = (progress - 0.8f) / 0.2f;
        return 1f + 0.08f * (1f - Mathf.SmoothStep(0f, 1f, settle));
    }

    private void SetFirstPersonRenderersHidden(bool hidden)
    {
        if (!_animator)
        {
            return;
        }

        hidden = hidden || (_cameraCtrl && _cameraCtrl.IsThirdPerson);

        Renderer[] renderers = _animator.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].forceRenderingOff = hidden;
        }

        GameObject weapon = _weaponViewCtrl ? _weaponViewCtrl.FirstPersonWeapon : null;
        if (!weapon)
        {
            return;
        }

        Renderer[] weaponRenderers = weapon.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < weaponRenderers.Length; i++)
        {
            weaponRenderers[i].forceRenderingOff = hidden;
        }
    }

    private void HandleViewChanged(bool isThirdPerson)
    {
        SetFirstPersonRenderersHidden(
            isThirdPerson || !_hasWeaponConfigured || _showWeaponNextFrame ||
            (_weaponActionCtrl && _weaponActionCtrl.CurrentAction != null &&
             _weaponActionCtrl.CurrentAction.ActionType == WeaponActionType.Holster));
    }

    private void ReleaseRecoilProfile()
    {
        if (_resourceMgr && !string.IsNullOrWhiteSpace(_recoilResourceId))
        {
            _resourceMgr.Release<RecoilAnimData>(_recoilResourceId);
        }
        _recoilResourceId = string.Empty;
    }

    private void ReleaseLoadedRecoil(string resourceId, RecoilAnimData recoilData)
    {
        if (_resourceMgr && recoilData && !string.IsNullOrWhiteSpace(resourceId))
        {
            _resourceMgr.Release<RecoilAnimData>(resourceId);
        }
    }

    private static IKTransforms CreateArm(
        Transform root,
        string tipName,
        string midName,
        string rootName)
    {
        return new IKTransforms
        {
            tip = FindChild(root, tipName),
            mid = FindChild(root, midName),
            root = FindChild(root, rootName)
        };
    }

    private static Transform FindOrCreateChild(Transform root, string childName)
    {
        Transform child = FindChild(root, childName);
        if (child || !root)
        {
            return child;
        }

        GameObject childObject = new GameObject(childName);
        child = childObject.transform;
        child.SetParent(root, false);
        return child;
    }

    private static Transform FindChild(Transform root, string childName)
    {
        if (!root)
        {
            return null;
        }
        if (string.Equals(root.name, childName, StringComparison.OrdinalIgnoreCase))
        {
            return root;
        }

        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindChild(root.GetChild(i), childName);
            if (found)
            {
                return found;
            }
        }

        return null;
    }
}
