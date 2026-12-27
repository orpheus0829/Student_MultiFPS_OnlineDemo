using System.Collections.Generic;
using UnityEngine;

public enum PlayerViewType
{
    [InspectorName("第一人称")] FirstPerson = 0,
    [InspectorName("第三人称")] ThirdPerson = 1
}

[DisallowMultipleComponent]
public sealed class PlayerAnimationView : MonoBehaviour
{
    private static readonly int PunchTrigger = Animator.StringToHash("Punch");
    private const float MeleeStartNormalizedTime = 0f;
    private const float FirstPersonForwardThreshold = 0.1f;
    private const string UpperBodyWeaponLayerName = "UpperBodyWeapon";
    private const string SlideHoldStateName = "SlideHold";

    [Header("视角")]
    [SerializeField, InspectorName("表现视角")] private PlayerViewType _viewType;

    [Header("Animator")]
    [SerializeField, InspectorName("角色 Animator")] private Animator _characterAnimator;
    [SerializeField, InspectorName("当前武器 Animator")] private Animator _weaponAnimator;

    [Header("武器")]
    [SerializeField, InspectorName("武器挂点")] private Transform _weaponRoot;

    [Header("状态过渡")]
    [SerializeField, Min(0f), InspectorName("动作过渡时间")] private float _actionTransitionDuration = 0.05f;
    [SerializeField, Min(0f), InspectorName("换弹结束融合时间")]
    private float _reloadFinishTransitionDuration = 0.14f;
    [SerializeField, Min(0f), InspectorName("参数平滑时间")] private float _parameterDampTime = 0.08f;
    [SerializeField, InspectorName("角色待机状态名")] private string _characterIdleStateName = "Idle";
    [SerializeField, InspectorName("武器待机状态名")] private string _weaponIdleStateName = "Idle";
    [SerializeField, InspectorName("翻越状态名")] private string _vaultStateName = "Vault";
    [SerializeField, InspectorName("滑铲状态名")] private string _slideStateName = "Slide";
    [SerializeField, InspectorName("滑铲收尾状态名")] private string _slideEndStateName = "SlideEnd";

    private readonly AnimatorParameterCache _characterParameters = new AnimatorParameterCache();
    private readonly AnimatorParameterCache _weaponParameters = new AnimatorParameterCache();

    private RuntimeAnimatorController _cachedCharacterController;
    private RuntimeAnimatorController _cachedWeaponController;
    private int _tacSprintLayerIndex = -1;
    private int _triggerDisciplineLayerIndex = -1;
    private int _rightHandLayerIndex = -1;
    private int _upperBodyWeaponLayerIndex = -1;
    private float _upperBodyWeaponWeight;
    private bool _isUpperBodyWeaponActionActive;
    private bool _isFullBodyMotion;
    private bool _usesProceduralAutomaticFirePose;
    private bool _isInspectActionActive;
    private WeaponActionType _upperBodyActionType;
    private Vector3 _restLocalPosition;
    private AnimatorCullingMode _cullingModeBeforePunch;
    private float _animatorSpeedBeforePunch;
    private bool _hasPunchCullingOverride;
    private bool _hasPunchSpeedOverride;
    private bool _wasCrouching;
    private bool _isBombCarryActive;
    private bool _isBombPlanting;
    private bool _restoreStandingPoseAfterPlant;

    private void Awake()
    {
        _restLocalPosition = transform.localPosition;
    }

    public PlayerViewType ViewType
    {
        get
        {
            return _viewType;
        }
    }

    public Animator CharacterAnimator
    {
        get
        {
            return _characterAnimator;
        }
    }

    public Animator WeaponAnimator
    {
        get
        {
            return _weaponAnimator;
        }
    }

    public Transform WeaponRoot
    {
        get
        {
            return _weaponRoot;
        }
    }

    public void ConfigurePresentation(
        PlayerViewType viewType,
        Animator characterAnimator,
        Transform weaponRoot = null)
    {
        _viewType = viewType;
        _characterAnimator = characterAnimator;
        if (weaponRoot)
        {
            _weaponRoot = weaponRoot;
        }
        RefreshAnimatorBindings();
    }

    public void ConfigurePresentationRootLocalPose(
        Vector3 localPosition,
        Quaternion localRotation,
        Vector3 localScale)
    {
        transform.localPosition = localPosition;
        transform.localRotation = localRotation;
        transform.localScale = localScale;
        _restLocalPosition = localPosition;
    }

    public PlayerAnimationSimulationState.View CaptureSimulationState()
    {
        return new PlayerAnimationSimulationState.View
        {
            Character = AnimatorSimulationState.Capture(_characterAnimator),
            Weapon = AnimatorSimulationState.Capture(_weaponAnimator),
            LocalPosition = transform.localPosition,
            LocalRotation = transform.localRotation,
            LocalScale = transform.localScale,
            RestLocalPosition = _restLocalPosition,
            HasWeaponRoot = _weaponRoot,
            WeaponRootPosition = _weaponRoot ? _weaponRoot.localPosition : Vector3.zero,
            WeaponRootRotation = _weaponRoot ? _weaponRoot.localRotation : Quaternion.identity,
            WeaponRootScale = _weaponRoot ? _weaponRoot.localScale : Vector3.one,
            UpperBodyWeaponWeight = _upperBodyWeaponWeight,
            IsUpperBodyWeaponActionActive = _isUpperBodyWeaponActionActive,
            IsFullBodyMotion = _isFullBodyMotion,
            UsesProceduralAutomaticFirePose = _usesProceduralAutomaticFirePose,
            IsInspectActionActive = _isInspectActionActive,
            UpperBodyActionType = _upperBodyActionType,
            CullingModeBeforePunch = _cullingModeBeforePunch,
            AnimatorSpeedBeforePunch = _animatorSpeedBeforePunch,
            HasPunchCullingOverride = _hasPunchCullingOverride,
            HasPunchSpeedOverride = _hasPunchSpeedOverride,
            WasCrouching = _wasCrouching,
            IsBombCarryActive = _isBombCarryActive,
            IsBombPlanting = _isBombPlanting,
            RestoreStandingPoseAfterPlant = _restoreStandingPoseAfterPlant
        };
    }

    public void RestoreSimulationState(PlayerAnimationSimulationState.View state)
    {
        if (state == null)
        {
            return;
        }
        RefreshAnimatorBindings();
        transform.localPosition = state.LocalPosition;
        transform.localRotation = state.LocalRotation;
        transform.localScale = state.LocalScale;
        _restLocalPosition = state.RestLocalPosition;
        _upperBodyWeaponWeight = state.UpperBodyWeaponWeight;
        _isUpperBodyWeaponActionActive = state.IsUpperBodyWeaponActionActive;
        _isFullBodyMotion = state.IsFullBodyMotion;
        _usesProceduralAutomaticFirePose = state.UsesProceduralAutomaticFirePose;
        _isInspectActionActive = state.IsInspectActionActive;
        _upperBodyActionType = state.UpperBodyActionType;
        _cullingModeBeforePunch = state.CullingModeBeforePunch;
        _animatorSpeedBeforePunch = state.AnimatorSpeedBeforePunch;
        _hasPunchCullingOverride = state.HasPunchCullingOverride;
        _hasPunchSpeedOverride = state.HasPunchSpeedOverride;
        _wasCrouching = state.WasCrouching;
        _isBombCarryActive = state.IsBombCarryActive;
        _isBombPlanting = state.IsBombPlanting;
        _restoreStandingPoseAfterPlant = state.RestoreStandingPoseAfterPlant;
        state.Character?.Restore(_characterAnimator);
        state.Weapon?.Restore(_weaponAnimator);
        if (state.HasWeaponRoot && _weaponRoot)
        {
            _weaponRoot.localPosition = state.WeaponRootPosition;
            _weaponRoot.localRotation = state.WeaponRootRotation;
            _weaponRoot.localScale = state.WeaponRootScale;
        }
    }

    public void StartPunch(float playbackSpeed = 1f)
    {
        EnsureAnimatorBindings();
        if (_characterAnimator && _characterAnimator.isActiveAndEnabled &&
            _characterAnimator.gameObject.activeInHierarchy &&
            _characterAnimator.runtimeAnimatorController &&
            HasTriggerParameter(_characterAnimator, PunchTrigger))
        {
            if (!_hasPunchCullingOverride)
            {
                _cullingModeBeforePunch = _characterAnimator.cullingMode;
                _hasPunchCullingOverride = true;
            }
            _characterAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (!_hasPunchSpeedOverride)
            {
                _animatorSpeedBeforePunch = _characterAnimator.speed;
                _hasPunchSpeedOverride = true;
            }
            _characterAnimator.speed = Mathf.Max(0.1f, playbackSpeed);
            _characterAnimator.ResetTrigger(PunchTrigger);
            _characterAnimator.SetTrigger(PunchTrigger);

            int meleeLayer = _characterAnimator.GetLayerIndex("MeleeUpperBody");
            if (meleeLayer >= 0)
            {
                _characterAnimator.SetLayerWeight(meleeLayer, 1f);
                int stateHash = Animator.StringToHash("MeleeUpperBody.MeleeSlash");
                if (_characterAnimator.HasState(meleeLayer, stateHash))
                {
                    _characterAnimator.Play(stateHash, meleeLayer, MeleeStartNormalizedTime);
                    _characterAnimator.Update(0f);
                }
            }
        }
    }

    public void FinishPunch()
    {
        if (!_characterAnimator || !_characterAnimator.isActiveAndEnabled ||
            !_characterAnimator.gameObject.activeInHierarchy ||
            !_characterAnimator.runtimeAnimatorController)
        {
            return;
        }

        int meleeLayer = _characterAnimator.GetLayerIndex("MeleeUpperBody");
        if (meleeLayer >= 0)
        {
            int emptyHash = Animator.StringToHash("MeleeUpperBody.Empty");
            if (_characterAnimator.HasState(meleeLayer, emptyHash))
            {
                _characterAnimator.Play(emptyHash, meleeLayer, 0f);
            }
            _characterAnimator.SetLayerWeight(meleeLayer, 0f);
        }

        if (_hasPunchSpeedOverride)
        {
            _characterAnimator.speed = _animatorSpeedBeforePunch;
            _hasPunchSpeedOverride = false;
        }
        if (_hasPunchCullingOverride)
        {
            _characterAnimator.cullingMode = _cullingModeBeforePunch;
            _hasPunchCullingOverride = false;
        }
    }

    private static bool HasTriggerParameter(Animator animator, int parameterHash)
    {
        AnimatorControllerParameter[] parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == parameterHash &&
                parameters[i].type == AnimatorControllerParameterType.Trigger)
            {
                return true;
            }
        }
        return false;
    }

    public void SetProceduralAutomaticFirePose(bool enabled)
    {
        _usesProceduralAutomaticFirePose = enabled;
    }

    public bool IsBombCarryActive
    {
        get
        {
            return _isBombCarryActive;
        }
    }

    public void SetBombCarryPresentation(bool carrying, bool planting)
    {
        bool wasPlanting = _isBombPlanting;
        _isBombCarryActive = carrying;
        _isBombPlanting = carrying && planting;
        ApplyBombPresentationParameters();
        if (wasPlanting && !_isBombPlanting)
        {
            RestoreStandingPoseAfterPlant();
        }
    }

    private void RestoreStandingPoseAfterPlant()
    {
        if (_viewType != PlayerViewType.ThirdPerson || !_characterAnimator)
        {
            return;
        }

        _characterAnimator.Play(PlayerAnimatorContract.Idle, 0, 0f);
        _characterAnimator.Update(0f);
        _restoreStandingPoseAfterPlant = true;
    }

    private void OnEnable()
    {
        RefreshAnimatorBindings();
    }

    public void ApplyFrame(PlayerAnimationFrame frame)
    {
        EnsureAnimatorBindings();

        Vector2 move = frame.Move;
        float speed = frame.Speed;
        bool isGrounded = frame.IsGrounded;
        float verticalSpeed = frame.VerticalSpeed;
        bool isSprinting = frame.IsSprinting;
        bool isVaulting = frame.IsVaulting;
        bool isSliding = frame.IsSliding;
        bool isCrouching = frame.IsCrouching;

        if (_isInspectActionActive)
        {
            isSprinting = false;
        }

        if (_viewType == PlayerViewType.FirstPerson)
        {
            bool hasForwardMove = !isVaulting && move.y > FirstPersonForwardThreshold;
            move = hasForwardMove
                ? new Vector2(0f, move.y)
                : Vector2.zero;
            speed = hasForwardMove ? speed : 0f;
            isSprinting = !isVaulting && isSprinting;
            isGrounded = isVaulting || frame.IsGrounded;
            verticalSpeed = isVaulting ? 0f : frame.VerticalSpeed;
            isVaulting = false;
            isSliding = false;
        }

        ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.MoveX,
            move.x);
        ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.MoveY,
            move.y);
        ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Speed,
            speed);
        ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.CrouchTransitionSpeed,
            frame.CrouchTransitionSpeed);
        ApplyKinemationGait(move, isSprinting);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Grounded,
            isGrounded);
        ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.VerticalSpeed,
            verticalSpeed);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Sprinting,
            isSprinting);
        ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.AimProgress,
            frame.AimProgress);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Vaulting,
            isVaulting);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Sliding,
            isSliding);
        bool crouchChanged = isCrouching != _wasCrouching;
        _wasCrouching = isCrouching;
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Crouching,
            isCrouching);
        if (_viewType == PlayerViewType.ThirdPerson && crouchChanged)
        {
            CrossFadeCrouchTransition(
                isCrouching ? "CrouchEnter" : "CrouchExit",
                frame.CrouchTransitionSpeed);
        }
        ApplyBombPresentationParameters();
        RestoreStandingPoseAfterPlantFrame();
        MaintainAuthoritativeCrouchPose(isCrouching, frame.CrouchTransitionSpeed);

        ApplyFloat(
            _weaponAnimator,
            _weaponParameters,
            PlayerAnimatorContract.AimProgress,
            frame.AimProgress);
        _isFullBodyMotion = _viewType == PlayerViewType.ThirdPerson &&
            (isVaulting || !isGrounded);
        UpdateUpperBodyWeaponLayer();
        RestoreThirdPersonVisualHeight();
    }

    private void CrossFadeCrouchTransition(string stateName, float transitionSpeed)
    {
        if (!_characterAnimator || !_characterAnimator.runtimeAnimatorController)
        {
            return;
        }

        int stateHash = Animator.StringToHash("Base Layer." + stateName);
        if (!_characterAnimator.HasState(0, stateHash))
        {
            return;
        }

        float blendDuration = 0.5f / Mathf.Max(0.01f, transitionSpeed);
        _characterAnimator.CrossFadeInFixedTime(stateHash, blendDuration, 0, 0f);
    }

    private void MaintainAuthoritativeCrouchPose(bool isCrouching, float transitionSpeed)
    {
        if (_viewType != PlayerViewType.ThirdPerson || !isCrouching ||
            !_characterAnimator || !_characterAnimator.runtimeAnimatorController)
        {
            return;
        }

        int crouchStateHash = Animator.StringToHash("Base Layer.Crouch");
        int crouchEnterStateHash = Animator.StringToHash("Base Layer.CrouchEnter");
        AnimatorStateInfo visibleState = _characterAnimator.IsInTransition(0)
            ? _characterAnimator.GetNextAnimatorStateInfo(0)
            : _characterAnimator.GetCurrentAnimatorStateInfo(0);
        if (visibleState.fullPathHash == crouchStateHash ||
            visibleState.fullPathHash == crouchEnterStateHash)
        {
            return;
        }

        CrossFadeCrouchTransition("Crouch", transitionSpeed);
    }
    private void RestoreStandingPoseAfterPlantFrame()
    {
        if (!_restoreStandingPoseAfterPlant || _viewType != PlayerViewType.ThirdPerson ||
            !_characterAnimator)
        {
            return;
        }

        _restoreStandingPoseAfterPlant = false;
        if (_isBombPlanting)
        {
            return;
        }

        _characterAnimator.Play(PlayerAnimatorContract.Idle, 0, 0f);
        _characterAnimator.Update(0f);
    }

    public void SetWeaponAnimator(Animator weaponAnimator)
    {
        _weaponAnimator = weaponAnimator;
        RefreshAnimatorBindings();
    }

    public void SetCharacterAnimator(Animator characterAnimator)
    {
        if (_characterAnimator == characterAnimator || !characterAnimator)
        {
            return;
        }

        RuntimeAnimatorController controller = _characterAnimator
            ? _characterAnimator.runtimeAnimatorController
            : null;
        _characterAnimator = characterAnimator;
        characterAnimator.runtimeAnimatorController = controller;
        _isUpperBodyWeaponActionActive = false;
        _upperBodyWeaponWeight = 0f;
        _upperBodyActionType = WeaponActionType.None;
        _isFullBodyMotion = false;
        _isBombCarryActive = false;
        _isBombPlanting = false;
        _restoreStandingPoseAfterPlant = false;
        RefreshAnimatorBindings();
        PlayStateImmediately(_characterAnimator, _characterIdleStateName);
        if (_characterAnimator.isActiveAndEnabled)
        {
            _characterAnimator.Update(0f);
        }
    }

    public void SetCharacterAnimatorController(RuntimeAnimatorController controller)
    {
        if (!_characterAnimator || _characterAnimator.runtimeAnimatorController == controller)
        {
            return;
        }

        _characterAnimator.runtimeAnimatorController = controller;
        RefreshAnimatorBindings();
        _isUpperBodyWeaponActionActive = false;
        _upperBodyWeaponWeight = 0f;
        _upperBodyActionType = WeaponActionType.None;
        _isFullBodyMotion = false;
        SetLayerWeight(_upperBodyWeaponLayerIndex, 0f);
        PlayStateImmediately(_characterAnimator, _characterIdleStateName);
        if (_characterAnimator.isActiveAndEnabled)
        {
            _characterAnimator.Update(0f);
        }
    }

    public void RestoreNeutralGripPose()
    {
        if (_viewType != PlayerViewType.ThirdPerson || !_characterAnimator)
        {
            return;
        }

        EnsureAnimatorBindings();
        _isUpperBodyWeaponActionActive = false;
        _upperBodyWeaponWeight = 0f;
        _upperBodyActionType = WeaponActionType.None;
        _characterAnimator.Rebind();
        SetLayerWeight(_upperBodyWeaponLayerIndex, 0f);
        PlayStateImmediately(_characterAnimator, _characterIdleStateName);
        _characterAnimator.Update(0f);
        SetLayerWeight(_upperBodyWeaponLayerIndex, 0f);
    }

    public void StartVault()
    {
        if (_viewType != PlayerViewType.ThirdPerson)
        {
            return;
        }

        EnsureAnimatorBindings();
        ApplyTrigger(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Vault);
        PlayState(_characterAnimator, _vaultStateName);
    }

    public void FinishVault()
    {
        if (_viewType != PlayerViewType.ThirdPerson)
        {
            return;
        }

        EnsureAnimatorBindings();
        ResetTrigger(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Vault);
        PlayState(_characterAnimator, _characterIdleStateName);
    }

    public void StartSlide()
    {
        if (_viewType != PlayerViewType.ThirdPerson)
        {
            return;
        }

        EnsureAnimatorBindings();
        ApplyTrigger(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Slide);
        PlayState(_characterAnimator, _slideStateName);
        if (_upperBodyWeaponLayerIndex >= 0)
        {
            _isUpperBodyWeaponActionActive = PlayStateOnLayer(
                _characterAnimator,
                _upperBodyWeaponLayerIndex,
                SlideHoldStateName);
            _upperBodyActionType = WeaponActionType.None;
        }
    }

    public void FinishSlide()
    {
        if (_viewType != PlayerViewType.ThirdPerson)
        {
            return;
        }

        EnsureAnimatorBindings();
        ResetTrigger(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Slide);
        PlayState(_characterAnimator, _slideEndStateName);
        _isUpperBodyWeaponActionActive = false;
        SuppressUpperBodyWeaponLayer();
    }

    public void StartWeaponAction(
        WeaponActionDefinition action,
        bool startedWhileAiming)
    {
        if (action == null)
        {
            return;
        }

        _isInspectActionActive = action.ActionType == WeaponActionType.Inspect;

        EnsureAnimatorBindings();
        if (_viewType == PlayerViewType.FirstPerson)
        {
            if (_characterAnimator)
            {
                _characterAnimator.speed = action.FirstPersonPlaybackSpeed;
            }
            if (_weaponAnimator)
            {
                _weaponAnimator.speed = action.WeaponPlaybackSpeed;
            }
        }
        int actionValue = (int)action.ActionType;
        if (_viewType == PlayerViewType.FirstPerson &&
            (action.ActionType == WeaponActionType.Equip ||
             action.ActionType == WeaponActionType.Holster))
        {
            return;
        }

        if (_viewType == PlayerViewType.FirstPerson &&
            _usesProceduralAutomaticFirePose &&
            action.ActionType == WeaponActionType.Fire)
        {
            string weaponStateName = action.GetFirstPersonStateName(startedWhileAiming);
            PlayState(_weaponAnimator, weaponStateName);
            return;
        }

        if (_viewType == PlayerViewType.ThirdPerson &&
            action.ActionType == WeaponActionType.Fire)
        {
            _isUpperBodyWeaponActionActive = false;
            _upperBodyActionType = WeaponActionType.Fire;
            SuppressUpperBodyWeaponLayer();
            return;
        }

        ApplyWeaponActionSignal(
            PlayerAnimatorContract.WeaponActionStarted,
            actionValue);

        string stateName = _viewType == PlayerViewType.FirstPerson
            ? action.GetFirstPersonStateName(startedWhileAiming)
            : action.GetThirdPersonStateName(startedWhileAiming);
        if (_viewType == PlayerViewType.ThirdPerson && _upperBodyWeaponLayerIndex >= 0)
        {
            string fallbackState = GetThirdPersonFallbackState(action.ActionType);
            bool hasActionState = PlayStateOnLayer(
                _characterAnimator,
                _upperBodyWeaponLayerIndex,
                stateName);
            if (!hasActionState)
            {
                hasActionState = PlayStateOnLayer(
                    _characterAnimator,
                    _upperBodyWeaponLayerIndex,
                    fallbackState);
            }
            _isUpperBodyWeaponActionActive = hasActionState;
            _upperBodyActionType = action.ActionType;
            PlayState(_weaponAnimator, stateName);
            return;
        }
        PlayState(_characterAnimator, stateName);
        PlayState(_weaponAnimator, stateName);
    }

    public void CompleteWeaponAction(WeaponActionType actionType)
    {
        if (actionType == WeaponActionType.Inspect)
        {
            _isInspectActionActive = false;
        }
        EnsureAnimatorBindings();
        RestoreWeaponActionPlaybackSpeed();
        if (_viewType == PlayerViewType.ThirdPerson &&
            actionType == WeaponActionType.Fire)
        {
            _isUpperBodyWeaponActionActive = false;
            SuppressUpperBodyWeaponLayer();
            return;
        }
        if (_viewType == PlayerViewType.FirstPerson &&
            _usesProceduralAutomaticFirePose &&
            actionType == WeaponActionType.Fire)
        {
            PlayState(_weaponAnimator, _weaponIdleStateName, _actionTransitionDuration);
            return;
        }
        ApplyWeaponActionSignal(
            PlayerAnimatorContract.WeaponActionCompleted,
            (int)actionType);
        float transitionDuration = IsReloadAction(actionType)
            ? _reloadFinishTransitionDuration
            : _actionTransitionDuration;
        if (_viewType == PlayerViewType.ThirdPerson && _upperBodyWeaponLayerIndex >= 0)
        {
            _isUpperBodyWeaponActionActive = false;
            PlayState(_weaponAnimator, _weaponIdleStateName, transitionDuration);
            return;
        }
        PlayState(_characterAnimator, _characterIdleStateName, transitionDuration);
        PlayState(_weaponAnimator, _weaponIdleStateName, transitionDuration);
    }

    public void SkipWeaponActionToProgress(
        WeaponActionDefinition action,
        bool startedWhileAiming,
        float normalizedProgress)
    {
        if (action == null)
        {
            return;
        }

        EnsureAnimatorBindings();
        normalizedProgress = Mathf.Clamp01(normalizedProgress);
        string stateName = _viewType == PlayerViewType.FirstPerson
            ? action.GetFirstPersonStateName(startedWhileAiming)
            : action.GetThirdPersonStateName(startedWhileAiming);

        if (_viewType == PlayerViewType.ThirdPerson && _upperBodyWeaponLayerIndex >= 0)
        {
            if (!PlayStateAtProgress(
                _characterAnimator,
                _upperBodyWeaponLayerIndex,
                stateName,
                normalizedProgress))
            {
                PlayStateAtProgress(
                    _characterAnimator,
                    _upperBodyWeaponLayerIndex,
                    GetThirdPersonFallbackState(action.ActionType),
                    normalizedProgress);
            }
        }
        else
        {
            PlayStateAtProgress(_characterAnimator, stateName, normalizedProgress);
        }

        PlayStateAtProgress(_weaponAnimator, stateName, normalizedProgress);
    }

    public void CancelWeaponAction(WeaponActionType actionType)
    {
        if (actionType == WeaponActionType.Inspect)
        {
            _isInspectActionActive = false;
        }
        EnsureAnimatorBindings();
        RestoreWeaponActionPlaybackSpeed();
        if (_viewType == PlayerViewType.ThirdPerson &&
            actionType == WeaponActionType.Fire)
        {
            _isUpperBodyWeaponActionActive = false;
            SuppressUpperBodyWeaponLayer();
            return;
        }
        if (_viewType == PlayerViewType.FirstPerson &&
            _usesProceduralAutomaticFirePose &&
            actionType == WeaponActionType.Fire)
        {
            PlayState(_weaponAnimator, _weaponIdleStateName);
            return;
        }
        if (actionType == WeaponActionType.Inspect || IsReloadAction(actionType))
        {
            ResetTrigger(
                _characterAnimator,
                _characterParameters,
                PlayerAnimatorContract.WeaponActionStarted);
            ResetTrigger(
                _weaponAnimator,
                _weaponParameters,
                PlayerAnimatorContract.WeaponActionStarted);
        }
        ApplyWeaponActionSignal(
            PlayerAnimatorContract.WeaponActionCancelled,
            (int)actionType);
        if (_viewType == PlayerViewType.ThirdPerson && _upperBodyWeaponLayerIndex >= 0)
        {
            _isUpperBodyWeaponActionActive = false;
            if (actionType == WeaponActionType.Inspect || IsPerRoundAction(actionType))
            {
                _upperBodyWeaponWeight = 0f;
                SetLayerWeight(_upperBodyWeaponLayerIndex, 0f);
                PlayStateImmediately(_weaponAnimator, _weaponIdleStateName);
                return;
            }

            PlayState(_weaponAnimator, _weaponIdleStateName);
            return;
        }
        if (actionType == WeaponActionType.Inspect)
        {
            PlayStateImmediatelyOnActionLayer(
                _characterAnimator,
                WeaponActionStateContract.Inspect,
                "Empty");
            PlayStateImmediately(_weaponAnimator, _weaponIdleStateName);
            return;
        }
        if (IsReloadAction(actionType))
        {
            PlayStateImmediatelyOnActionLayer(
                _characterAnimator,
                WeaponActionStateContract.GetStateName(actionType),
                "Empty");
            PlayStateImmediately(_weaponAnimator, _weaponIdleStateName);
            return;
        }
        PlayState(_characterAnimator, _characterIdleStateName);
        PlayState(_weaponAnimator, _weaponIdleStateName);
    }

    public void ResetPresentation()
    {
        _isInspectActionActive = false;
        _wasCrouching = false;
        _isUpperBodyWeaponActionActive = false;
        _upperBodyWeaponWeight = 0f;
        _upperBodyActionType = WeaponActionType.None;
        _isFullBodyMotion = false;
        SetLayerWeight(_upperBodyWeaponLayerIndex, 0f);
        if (_viewType == PlayerViewType.ThirdPerson)
        {
            transform.localPosition = _restLocalPosition;
        }
        EnsureAnimatorBindings();
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Sprinting,
            false);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Vaulting,
            false);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Sliding,
            false);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Crouching,
            false);
ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.AimProgress,
            0f);
        ApplyFloat(
            _weaponAnimator,
            _weaponParameters,
            PlayerAnimatorContract.AimProgress,
            0f);
        ResetTrigger(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Vault);
        ResetTrigger(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Slide);
        ApplyBombPresentationParameters();
    }

    private void ApplyBombPresentationParameters()
    {
        if (_viewType != PlayerViewType.ThirdPerson)
        {
            return;
        }

        EnsureAnimatorBindings();
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.BombCarry,
            _isBombCarryActive);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.BombPlanting,
            _isBombPlanting);
    }

    public void RefreshAnimatorBindings()
    {
        _cachedCharacterController = _characterAnimator
            ? _characterAnimator.runtimeAnimatorController
            : null;
        _cachedWeaponController = _weaponAnimator
            ? _weaponAnimator.runtimeAnimatorController
            : null;
        _characterParameters.Refresh(_characterAnimator);
        _weaponParameters.Refresh(_weaponAnimator);
        RefreshKinemationLayers();
        _upperBodyWeaponLayerIndex = GetLayerIndex(UpperBodyWeaponLayerName);
    }

    private void ApplyKinemationGait(Vector2 move, bool isSprinting)
    {
        if (_viewType != PlayerViewType.FirstPerson || !_characterAnimator)
        {
            return;
        }

        float gait = isSprinting ? 2f : Mathf.Clamp01(move.magnitude);
        ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Gait,
            gait);

        SetLayerWeight(_tacSprintLayerIndex, 0f);
        SetLayerWeight(
            _triggerDisciplineLayerIndex,
            ReadFloat(PlayerAnimatorContract.TacSprintWeight));
        SetLayerWeight(
            _rightHandLayerIndex,
            ReadFloat(PlayerAnimatorContract.RightHandWeight));
    }

    private void RefreshKinemationLayers()
    {
        _tacSprintLayerIndex = GetLayerIndex(PlayerAnimatorContract.TacSprintLayerName);
        _triggerDisciplineLayerIndex = GetLayerIndex(
            PlayerAnimatorContract.TriggerDisciplineLayerName);
        _rightHandLayerIndex = GetLayerIndex(PlayerAnimatorContract.RightHandLayerName);
    }

    private int GetLayerIndex(string layerName)
    {
        if (!_characterAnimator || !_characterAnimator.runtimeAnimatorController)
        {
            return -1;
        }

        return _characterAnimator.GetLayerIndex(layerName);
    }

    private float ReadFloat(int parameterHash)
    {
        if (!_characterParameters.HasFloat(parameterHash))
        {
            return 0f;
        }

        return _characterAnimator.GetFloat(parameterHash);
    }

    private void SetLayerWeight(int layerIndex, float weight)
    {
        if (!_characterAnimator || layerIndex < 0)
        {
            return;
        }

        _characterAnimator.SetLayerWeight(layerIndex, Mathf.Clamp01(weight));
    }

    private void ApplyWeaponActionSignal(int triggerHash, int actionValue)
    {
        ApplyInt(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.WeaponAction,
            actionValue);
        ApplyTrigger(_characterAnimator, _characterParameters, triggerHash);
        ApplyInt(
            _weaponAnimator,
            _weaponParameters,
            PlayerAnimatorContract.WeaponAction,
            actionValue);
        ApplyTrigger(_weaponAnimator, _weaponParameters, triggerHash);
    }

    private void RestoreWeaponActionPlaybackSpeed()
    {
        if (_viewType != PlayerViewType.FirstPerson)
        {
            return;
        }
        if (_characterAnimator)
        {
            _characterAnimator.speed = 1f;
        }
        if (_weaponAnimator)
        {
            _weaponAnimator.speed = 1f;
        }
    }

    private void EnsureAnimatorBindings()
    {
        RuntimeAnimatorController characterController = _characterAnimator
            ? _characterAnimator.runtimeAnimatorController
            : null;
        RuntimeAnimatorController weaponController = _weaponAnimator
            ? _weaponAnimator.runtimeAnimatorController
            : null;
        if (characterController == _cachedCharacterController &&
            weaponController == _cachedWeaponController &&
            _characterParameters.IsReady == (_characterAnimator && _characterAnimator.isInitialized) &&
            _weaponParameters.IsReady == (_weaponAnimator && _weaponAnimator.isInitialized))
        {
            return;
        }

        RefreshAnimatorBindings();
    }

    private void PlayState(Animator animator, string stateName)
    {
        PlayState(animator, stateName, _actionTransitionDuration);
    }

    private void PlayStateImmediately(Animator animator, string stateName)
    {
        if (!animator || !animator.runtimeAnimatorController ||
            string.IsNullOrWhiteSpace(stateName))
        {
            return;
        }

        for (int layer = 0; layer < animator.layerCount; layer++)
        {
            int stateHash = Animator.StringToHash(stateName);
            int fullPathHash = Animator.StringToHash(
                animator.GetLayerName(layer) + "." + stateName);
            if (!animator.HasState(layer, fullPathHash) &&
                !animator.HasState(layer, stateHash))
            {
                continue;
            }

            int targetHash = animator.HasState(layer, fullPathHash)
                ? fullPathHash
                : stateHash;
            animator.Play(targetHash, layer, 0f);
            return;
        }
    }

    private void PlayStateImmediatelyOnActionLayer(
        Animator animator,
        string actionStateName,
        string emptyStateName)
    {
        if (!animator || !animator.runtimeAnimatorController)
        {
            return;
        }

        int actionHash = Animator.StringToHash(actionStateName);
        int emptyHash = Animator.StringToHash(emptyStateName);
        for (int layer = 0; layer < animator.layerCount; layer++)
        {
            int actionFullPathHash = Animator.StringToHash(
                animator.GetLayerName(layer) + "." + actionStateName);
            int fullPathHash = Animator.StringToHash(
                animator.GetLayerName(layer) + "." + emptyStateName);
            if ((!animator.HasState(layer, actionHash) &&
                 !animator.HasState(layer, actionFullPathHash)) ||
                (!animator.HasState(layer, emptyHash) &&
                 !animator.HasState(layer, fullPathHash)))
            {
                continue;
            }

            animator.Play(
                animator.HasState(layer, fullPathHash) ? fullPathHash : emptyHash,
                layer,
                0f);
            return;
        }
    }

    private void PlayState(Animator animator, string stateName, float transitionDuration)
    {
        if (!animator ||
            !animator.runtimeAnimatorController ||
            animator.layerCount <= 0 ||
            string.IsNullOrWhiteSpace(stateName))
        {
            return;
        }

        int stateHash = Animator.StringToHash(stateName);
        for (int layer = 0; layer < animator.layerCount; layer++)
        {
            string layerName = animator.GetLayerName(layer);
            int fullPathHash = Animator.StringToHash(layerName + "." + stateName);
            if (!animator.HasState(layer, stateHash) &&
                !animator.HasState(layer, fullPathHash))
            {
                continue;
            }

            animator.CrossFadeInFixedTime(
                fullPathHash,
                transitionDuration,
                layer,
                0f);
            return;
        }
    }

    private bool PlayStateOnLayer(Animator animator, int layerIndex, string stateName)
    {
        if (!animator || !animator.runtimeAnimatorController || layerIndex < 0 ||
            layerIndex >= animator.layerCount || string.IsNullOrWhiteSpace(stateName))
        {
            return false;
        }

        int stateHash = Animator.StringToHash(stateName);
        int fullPathHash = Animator.StringToHash(
            animator.GetLayerName(layerIndex) + "." + stateName);
        if (!animator.HasState(layerIndex, stateHash) &&
            !animator.HasState(layerIndex, fullPathHash))
        {
            return false;
        }

        animator.CrossFadeInFixedTime(fullPathHash, _actionTransitionDuration, layerIndex, 0f);
        return true;
    }

    private static bool PlayStateAtProgress(
        Animator animator,
        string stateName,
        float normalizedProgress)
    {
        if (!animator || !animator.runtimeAnimatorController ||
            string.IsNullOrWhiteSpace(stateName))
        {
            return false;
        }

        for (int layer = 0; layer < animator.layerCount; layer++)
        {
            if (PlayStateAtProgress(animator, layer, stateName, normalizedProgress))
            {
                return true;
            }
        }

        return false;
    }

    private static bool PlayStateAtProgress(
        Animator animator,
        int layerIndex,
        string stateName,
        float normalizedProgress)
    {
        if (!animator || !animator.runtimeAnimatorController || layerIndex < 0 ||
            layerIndex >= animator.layerCount || string.IsNullOrWhiteSpace(stateName))
        {
            return false;
        }

        int stateHash = Animator.StringToHash(stateName);
        int fullPathHash = Animator.StringToHash(
            animator.GetLayerName(layerIndex) + "." + stateName);
        if (!animator.HasState(layerIndex, stateHash) &&
            !animator.HasState(layerIndex, fullPathHash))
        {
            return false;
        }

        animator.Play(
            animator.HasState(layerIndex, fullPathHash) ? fullPathHash : stateHash,
            layerIndex,
            normalizedProgress);
        return true;
    }

    private void UpdateUpperBodyWeaponLayer()
    {
        if (_viewType != PlayerViewType.ThirdPerson || _upperBodyWeaponLayerIndex < 0)
        {
            return;
        }

        if (_isFullBodyMotion)
        {
            SuppressUpperBodyWeaponLayer();
            return;
        }

        float targetWeight = _isUpperBodyWeaponActionActive ? 1f : 0f;
        float duration = _isUpperBodyWeaponActionActive
            ? _actionTransitionDuration
            : IsReloadAction(_upperBodyActionType)
                ? _reloadFinishTransitionDuration
                : _actionTransitionDuration;
        _upperBodyWeaponWeight = Mathf.MoveTowards(
            _upperBodyWeaponWeight,
            targetWeight,
            GameplaySimulation.DeltaTime(this) / Mathf.Max(0.01f, duration));
        SetLayerWeight(_upperBodyWeaponLayerIndex, _upperBodyWeaponWeight);
    }

    private void SuppressUpperBodyWeaponLayer()
    {
        _upperBodyWeaponWeight = 0f;
        SetLayerWeight(_upperBodyWeaponLayerIndex, 0f);
    }

    private static string GetThirdPersonFallbackState(WeaponActionType actionType)
    {
        return IsReloadAction(actionType)
            ? WeaponActionStateContract.Reload
            : WeaponActionStateContract.GetStateName(actionType);
    }

    private void RestoreThirdPersonVisualHeight()
    {
        if (_viewType != PlayerViewType.ThirdPerson)
        {
            return;
        }

        Vector3 position = transform.localPosition;
        position.y = _restLocalPosition.y;
        transform.localPosition = position;
    }

    private static bool IsReloadAction(WeaponActionType actionType)
    {
        return actionType == WeaponActionType.Reload ||
            actionType == WeaponActionType.EmptyReload ||
            actionType == WeaponActionType.PerRoundStart ||
            actionType == WeaponActionType.PerRoundInsert ||
            actionType == WeaponActionType.PerRoundEnd;
    }

    private static bool IsPerRoundAction(WeaponActionType actionType)
    {
        return actionType == WeaponActionType.PerRoundStart ||
            actionType == WeaponActionType.PerRoundInsert ||
            actionType == WeaponActionType.PerRoundEnd;
    }

    private void ApplyFloat(
        Animator animator,
        AnimatorParameterCache parameters,
        int parameterHash,
        float value)
    {
        if (!animator ||
            !animator.runtimeAnimatorController ||
            !parameters.HasFloat(parameterHash))
        {
            return;
        }

        animator.SetFloat(parameterHash, value, _parameterDampTime, GameplaySimulation.DeltaTime(this));
    }

    private static void ApplyBool(
        Animator animator,
        AnimatorParameterCache parameters,
        int parameterHash,
        bool value)
    {
        if (animator &&
            animator.runtimeAnimatorController &&
            parameters.HasBool(parameterHash))
        {
            animator.SetBool(parameterHash, value);
        }
    }

    private static void ApplyInt(
        Animator animator,
        AnimatorParameterCache parameters,
        int parameterHash,
        int value)
    {
        if (animator &&
            animator.runtimeAnimatorController &&
            parameters.HasInt(parameterHash))
        {
            animator.SetInteger(parameterHash, value);
        }
    }

    private static void ApplyTrigger(
        Animator animator,
        AnimatorParameterCache parameters,
        int parameterHash)
    {
        if (animator &&
            animator.runtimeAnimatorController &&
            parameters.HasTrigger(parameterHash))
        {
            animator.SetTrigger(parameterHash);
        }
    }

    private static void ResetTrigger(
        Animator animator,
        AnimatorParameterCache parameters,
        int parameterHash)
    {
        if (animator &&
            animator.runtimeAnimatorController &&
            parameters.HasTrigger(parameterHash))
        {
            animator.ResetTrigger(parameterHash);
        }
    }

    private sealed class AnimatorParameterCache
    {
        public bool IsReady { get; private set; }
        private readonly HashSet<int> _floats = new HashSet<int>();
        private readonly HashSet<int> _bools = new HashSet<int>();
        private readonly HashSet<int> _ints = new HashSet<int>();
        private readonly HashSet<int> _triggers = new HashSet<int>();

        public void Refresh(Animator animator)
        {
            IsReady = false;
            _floats.Clear();
            _bools.Clear();
            _ints.Clear();
            _triggers.Clear();

            if (!animator || !animator.runtimeAnimatorController || !animator.isInitialized)
            {
                return;
            }

            AnimatorControllerParameter[] parameters = animator.parameters;
            IsReady = true;
            for (int i = 0; i < parameters.Length; i++)
            {
                AnimatorControllerParameter parameter = parameters[i];
                switch (parameter.type)
                {
                    case AnimatorControllerParameterType.Float:
                        _floats.Add(parameter.nameHash);
                        break;
                    case AnimatorControllerParameterType.Bool:
                        _bools.Add(parameter.nameHash);
                        break;
                    case AnimatorControllerParameterType.Int:
                        _ints.Add(parameter.nameHash);
                        break;
                    case AnimatorControllerParameterType.Trigger:
                        _triggers.Add(parameter.nameHash);
                        break;
                }
            }
        }

        public bool HasFloat(int parameterHash)
        {
            return _floats.Contains(parameterHash);
        }

        public bool HasBool(int parameterHash)
        {
            return _bools.Contains(parameterHash);
        }

        public bool HasInt(int parameterHash)
        {
            return _ints.Contains(parameterHash);
        }

        public bool HasTrigger(int parameterHash)
        {
            return _triggers.Contains(parameterHash);
        }
    }
}




