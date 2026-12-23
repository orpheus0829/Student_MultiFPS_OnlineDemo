using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class PlayerMoveSimulationState
{
    public Vector2 MoveInput;
    public Vector3 LocalVelocity;
    public Vector3 HorizontalVelocity;
    public Vector3 AirSprintCarryVelocity;
    public Vector3 QueuedDisplacement;
    public Vector3 VaultStartPosition;
    public Vector3 VaultTargetPosition;
    public Vector3 SlideDirection;
    public bool SprintRequested;
    public bool IsSprinting;
    public bool IsVaulting;
    public bool IsSliding;
    public bool IsCrouching;
    public bool CrouchRequested;
    public bool IsGrounded;
    public bool AirSlideEligible;
    public float VerticalSpeed;
    public float VaultElapsed;
    public float SlideElapsed;
    public float StandingHeight;
    public Vector3 StandingCenter;
    public float ExternalSpeedMultiplier;
    public float GameplaySpeedMultiplier;
    public float AirSprintCarryRemaining;
    public float QueuedSlideRemaining;
    public float ControllerHeight;
    public Vector3 ControllerCenter;

    public PlayerMoveSimulationState CreateSnapshot()
    {
        return (PlayerMoveSimulationState)MemberwiseClone();
    }
}

[DisallowMultipleComponent]
public sealed class PlayerMoveCtrl : MonoBehaviour
{
    private const float InputThreshold = 0.1f;
    private const int ClearanceBufferSize = 16;
    private const float VaultCompletionGrace = 0.2f;
    private const float AirSlideInputBuffer = 1.2f;

    [Header("角色移动")]
    [SerializeField, InspectorName("角色控制器")] private CharacterController _characterController;

    [Header("玩家数据")]
    [SerializeField, InspectorName("玩家基础数据")] private PlayerDataSO _playerData;
    [SerializeField, InspectorName("角色动作集")] private CharacterActionSetSO _actionSet;

    [Header("空中疾跑惯性")]
    [SerializeField, Min(0f), InspectorName("地面加速")] private float _groundAcceleration = 32f;
    [SerializeField, Min(0f), InspectorName("地面减速")] private float _groundDeceleration = 42f;
    [SerializeField, Min(0f), InspectorName("空中转向加速")] private float _airAcceleration = 9f;
    [SerializeField, Min(0f), InspectorName("空中松键减速")] private float _airDeceleration = 3f;
    [SerializeField, Min(0f), InspectorName("疾跑取消后空中保速时间")]
    private float _airSprintCarryDuration = 0.42f;
    [SerializeField, Range(0f, 1f), InspectorName("空中保速占比")]
    private float _airSprintCarryHoldFraction = 0.55f;
    [SerializeField, Min(0f), InspectorName("第三人称移动转身速度")]
    private float _thirdPersonTurnSpeed = 720f;

    private readonly Collider[] _clearanceBuffer = new Collider[ClearanceBufferSize];
    private readonly HashSet<object> _externalLockOwners = new HashSet<object>();

    private Vector2 _moveInput;
    private Vector3 _localVelocity;
    private Vector3 _horizontalVelocity;
    private Vector3 _airSprintCarryVelocity;
    private FirstPersonCameraCtrl _cameraCtrl;
    private PlayerAimCtrl _aimCtrl;
    private Vector3 _queuedDisplacement;
    private Vector3 _vaultStartPosition;
    private Vector3 _vaultTargetPosition;
    private Vector3 _slideDirection;
    private bool _sprintRequested;
    private bool _throwSprintBlocked;
    private bool _isSprinting;
    private bool _isVaulting;
    private bool _isSliding;
    private bool _isCrouching;
    private bool _crouchRequested;
    private bool _isGrounded;
    private bool _hasRestoredGroundedState;
    private bool _airSlideEligible;
    private bool _externalLock;
    private float _verticalSpeed;
    private float _vaultElapsed;
    private float _slideElapsed;
    private float _standingHeight;
    private Vector3 _standingCenter;
    private float _externalSpeedMultiplier = 1f;
    private float _gameplaySpeedMultiplier = 1f;
    private float _airSprintCarryRemaining;
    private float _queuedSlideRemaining;

    public event Action VaultStarted;
    public event Action VaultFinished;
    public event Action SlideStarted;
    public event Action SlideFinished;

    public PlayerDataSO PlayerData
    {
        get
        {
            return _playerData;
        }
    }

    public CharacterActionSetSO ActionSet
    {
        get
        {
            return _actionSet;
        }
    }

    public Vector2 MoveInput
    {
        get
        {
            return _moveInput;
        }
    }

    public Vector3 LocalMoveDirection
    {
        get
        {
            return new Vector3(_moveInput.x, 0f, _moveInput.y);
        }
    }

    public Vector3 LocalVelocity
    {
        get
        {
            return _localVelocity;
        }
    }

    public Vector3 WorldVelocity
    {
        get
        {
            return _horizontalVelocity + Vector3.up * _verticalSpeed;
        }
    }

    public bool IsMoving
    {
        get
        {
            Vector2 horizontalVelocity = new Vector2(_localVelocity.x, _localVelocity.z);
            return horizontalVelocity.sqrMagnitude > InputThreshold * InputThreshold;
        }
    }

    public bool IsSprinting
    {
        get
        {
            return _isSprinting;
        }
    }

    public bool IsVaulting
    {
        get
        {
            return _isVaulting;
        }
    }

    public bool IsCrouching { get { return _isCrouching; } }
    public bool IsCrouchRequested { get { return _crouchRequested; } }

    public bool IsSliding
    {
        get
        {
            return _isSliding;
        }
    }

    public bool IsOperationLocked
    {
        get
        {
            return _isVaulting || _externalLock;
        }
    }

    public bool IsExternallyLocked { get { return _externalLock; } }
    public bool IsSprintRequested { get { return _sprintRequested; } }

    public PlayerMoveSimulationState CaptureSimulationState()
    {
        return new PlayerMoveSimulationState
        {
            MoveInput = _moveInput,
            LocalVelocity = _localVelocity,
            HorizontalVelocity = _horizontalVelocity,
            AirSprintCarryVelocity = _airSprintCarryVelocity,
            QueuedDisplacement = _queuedDisplacement,
            VaultStartPosition = _vaultStartPosition,
            VaultTargetPosition = _vaultTargetPosition,
            SlideDirection = _slideDirection,
            SprintRequested = _sprintRequested,
            IsSprinting = _isSprinting,
            IsVaulting = _isVaulting,
            IsSliding = _isSliding,
            IsCrouching = _isCrouching,
            CrouchRequested = _crouchRequested,
            IsGrounded = _isGrounded,
            AirSlideEligible = _airSlideEligible,
            VerticalSpeed = _verticalSpeed,
            VaultElapsed = _vaultElapsed,
            SlideElapsed = _slideElapsed,
            StandingHeight = _standingHeight,
            StandingCenter = _standingCenter,
            ExternalSpeedMultiplier = _externalSpeedMultiplier,
            GameplaySpeedMultiplier = _gameplaySpeedMultiplier,
            AirSprintCarryRemaining = _airSprintCarryRemaining,
            QueuedSlideRemaining = _queuedSlideRemaining,
            ControllerHeight = _characterController ? _characterController.height : 0f,
            ControllerCenter = _characterController ? _characterController.center : Vector3.zero
        };
    }

    public void RestoreSimulationState(PlayerMoveSimulationState state)
    {
        if (state == null) return;
        _moveInput = state.MoveInput;
        _localVelocity = state.LocalVelocity;
        _horizontalVelocity = state.HorizontalVelocity;
        _airSprintCarryVelocity = state.AirSprintCarryVelocity;
        _queuedDisplacement = state.QueuedDisplacement;
        _vaultStartPosition = state.VaultStartPosition;
        _vaultTargetPosition = state.VaultTargetPosition;
        _slideDirection = state.SlideDirection;
        _sprintRequested = state.SprintRequested;
        _isSprinting = state.IsSprinting;
        _isVaulting = state.IsVaulting;
        _isSliding = state.IsSliding;
        _isCrouching = state.IsCrouching;
        _crouchRequested = state.CrouchRequested;
        _isGrounded = state.IsGrounded;
        _hasRestoredGroundedState = true;
        _airSlideEligible = state.AirSlideEligible;
        _verticalSpeed = state.VerticalSpeed;
        _vaultElapsed = state.VaultElapsed;
        _slideElapsed = state.SlideElapsed;
        _standingHeight = state.StandingHeight;
        _standingCenter = state.StandingCenter;
        _externalSpeedMultiplier = state.ExternalSpeedMultiplier;
        _gameplaySpeedMultiplier = state.GameplaySpeedMultiplier;
        _airSprintCarryRemaining = state.AirSprintCarryRemaining;
        _queuedSlideRemaining = state.QueuedSlideRemaining;
        if (_characterController && state.ControllerHeight > 0f)
        {
            _characterController.height = state.ControllerHeight;
            _characterController.center = state.ControllerCenter;
        }
    }

    public bool IsGrounded
    {
        get
        {
            return _isGrounded;
        }
    }

    private bool HasGroundContact
    {
        get
        {
            if (_hasRestoredGroundedState)
            {
                return _isGrounded;
            }

            if (!_characterController)
            {
                return false;
            }

            if (_characterController.isGrounded)
            {
                return true;
            }

            if (!_isGrounded || _verticalSpeed > 0f)
            {
                return false;
            }

            Vector3 origin = _characterController.bounds.center;
            origin.y = _characterController.bounds.min.y + _characterController.skinWidth + 0.02f;
            float probeDistance = _characterController.stepOffset + _characterController.skinWidth + 0.02f;
            if (!GameplaySimulationPhysics.Raycast(
                this,
                origin,
                Vector3.down,
                out RaycastHit hit,
                probeDistance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            return hit.collider && !IsOwnCollider(hit.collider) &&
                hit.normal.y >= Mathf.Cos(_characterController.slopeLimit * Mathf.Deg2Rad);
        }
    }

    public bool IsJumping
    {
        get
        {
            return !_isGrounded && !_isVaulting && _verticalSpeed > 0f;
        }
    }

    public bool IsFalling
    {
        get
        {
            return !_isGrounded && !_isVaulting && _verticalSpeed <= 0f;
        }
    }

    public bool HasFirstPersonForwardMove
    {
        get
        {
            return !_isVaulting && _moveInput.y > InputThreshold;
        }
    }

    public float VerticalSpeed
    {
        get
        {
            return _verticalSpeed;
        }
    }

    public float ExternalSpeedMultiplier
    {
        get
        {
            return _externalSpeedMultiplier;
        }
    }

    private void Awake()
    {
        _cameraCtrl = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        TryGetComponent(out _aimCtrl);
        if (!_characterController)
        {
            TryGetComponent(out _characterController);
        }
        if (_characterController)
        {
            _standingHeight = _characterController.height;
            _standingCenter = _characterController.center;
        }
    }

    private void Start()
    {
        if (_characterController && _playerData && _actionSet)
        {
            return;
        }

        Debug.LogError($"{name} 的玩家移动引用未配置完整。", this);
        enabled = false;
    }

    private void Update()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(Update)))
        {
            return;
        }
        if (_isVaulting)
        {
            UpdateVault();
        }
        else if (_isSliding)
        {
            UpdateSlide();
        }
        else
        {
            UpdateMovement();
        }
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (simulation != null && !simulation.IsReplay && !simulation.IsBootstrapping &&
            simulation.AuthoritativeActorStates)
        {
            simulation.RecordOperation(gameObject, new GameplayOperation
            {
                Kind = GameplayOperationKind.MotionState,
                Motion = new PlayerMotionSimulationState
                {
                    Position = transform.position,
                    Rotation = transform.rotation,
                    Movement = CaptureSimulationState()
                }
            });
        }
    }

    private void OnDisable()
    {
        ResetMotion();
    }

    public void SetMoveInput(Vector2 moveInput)
    {
        _moveInput = _externalLock
            ? Vector2.zero
            : Vector2.ClampMagnitude(moveInput, 1f);
        RefreshSprintState();
    }

    public void SetSprintInput(bool isPressed)
    {
        if (isPressed && _isCrouching)
        {
            if (!TryStandUp())
            {
                _sprintRequested = false;
                RefreshSprintState();
                return;
            }
        }

        _sprintRequested = isPressed && !_externalLock;
        RefreshSprintState();
    }

    public bool TryJumpOrVault()
    {
        if (_externalLock || !_characterController || !_playerData || _isVaulting || _isSliding)
        {
            return false;
        }

        if (_isCrouching && !TryStandUp())
        {
            return false;
        }
        if (!HasGroundContact)
        {
            return false;
        }

        if (TryStartVault())
        {
            return true;
        }

        _verticalSpeed = Mathf.Sqrt(_playerData.JumpHeight * -2f * _playerData.Gravity);
        _airSlideEligible = _isSprinting || _airSprintCarryRemaining > 0f;
        _isGrounded = false;
        return true;
    }

    public bool TryStartSlide()
    {
        if (_externalLock || !_characterController || !_actionSet || _isVaulting || _isSliding || _isCrouching)
        {
            return false;
        }

        if (!HasGroundContact || _verticalSpeed > 0f)
        {
            if (!_airSlideEligible)
            {
                return false;
            }

            _queuedSlideRemaining = AirSlideInputBuffer;
            return true;
        }

        return StartSlide(_isSprinting);
    }

    private bool StartSlide(bool hasSprintMomentum)
    {
        if (!hasSprintMomentum)
        {
            return false;
        }

        _isSliding = true;
        _isCrouching = false;
        _isSprinting = false;
        _airSlideEligible = false;
        _queuedSlideRemaining = 0f;
        _slideElapsed = 0f;
        _slideDirection = _horizontalVelocity.sqrMagnitude > 0.25f
            ? _horizontalVelocity.normalized
            : (transform.right * _moveInput.x + transform.forward * _moveInput.y).normalized;
        if (_slideDirection.sqrMagnitude < 0.01f)
        {
            _slideDirection = transform.forward;
        }
        SetSlideHeight();
        SlideStarted?.Invoke();
        return true;
    }

    public void SetCrouchInput(bool crouch)
    {
        _crouchRequested = crouch;
        if (_externalLock || _isVaulting || _isSliding) return;
        if (crouch)
        {
            if (HasGroundContact) StartCrouch();
            RefreshSprintState();
            return;
        }
        TryStandUp();
        RefreshSprintState();
    }

    public bool TryStartCrouch()
    {
        _crouchRequested = true;
        if (_externalLock || _isVaulting || _isSliding || !HasGroundContact) return false;
        StartCrouch();
        return true;
    }

    public bool TryStandUp()
    {
        return TrySetCrouchedState(false, true);
    }

    private void StartCrouch()
    {
        TrySetCrouchedState(true, false);
    }

    private bool TrySetCrouchedState(bool crouched, bool clearRequestWhenStanding)
    {
        if (crouched)
        {
            if (_isCrouching) return true;
            if (!_characterController || !_playerData || !HasGroundContact || _isSliding || _isVaulting)
            {
                return false;
            }

            _isCrouching = true;
            _isSprinting = false;
            SetCrouchHeight();
            RefreshSprintState();
            return true;
        }

        if (!_isCrouching)
        {
            if (clearRequestWhenStanding) _crouchRequested = false;
            return true;
        }
        if (!_characterController || !HasStandingClearance(transform.position, _standingHeight))
        {
            return false;
        }

        _isCrouching = false;
        if (clearRequestWhenStanding) _crouchRequested = false;
        RestoreStandingHeight();
        RefreshSprintState();
        return true;
    }

    public void AddFrameDisplacement(Vector3 worldDisplacement)
    {
        if (_isVaulting)
        {
            return;
        }

        _queuedDisplacement += worldDisplacement;
    }

    public void SetThrowSprintBlocked(bool blocked)
    {
        _throwSprintBlocked = blocked;
        _airSprintCarryRemaining = 0f;
        RefreshSprintState();
    }

    public void SetExternalSpeedMultiplier(float multiplier)
    {
        _externalSpeedMultiplier = Mathf.Max(0f, multiplier);
    }

    public void SetGameplaySpeedMultiplier(float multiplier)
    {
        _gameplaySpeedMultiplier = Mathf.Max(0f, multiplier);
    }

    public void SetExternalLock(bool locked)
    {
        SetExternalLock(this, locked);
    }

    public void SetExternalLock(object owner, bool locked)
    {
        if (owner == null) return;
        bool changed = locked
            ? _externalLockOwners.Add(owner)
            : _externalLockOwners.Remove(owner);
        if (!changed)
        {
            return;
        }
        bool isLocked = _externalLockOwners.Count > 0;
        if (_externalLock == isLocked) return;
        _externalLock = isLocked;
        GameplaySimulation.RecordOperation(this, new GameplayOperation
        {
            Kind = GameplayOperationKind.MovementLock,
            BoolValue = isLocked
        });
        if (isLocked)
        {
            ResetInput();
            _queuedDisplacement = Vector3.zero;
        }
    }

    public void ResetInput()
    {
        _moveInput = Vector2.zero;
        _crouchRequested = false;
        _sprintRequested = false;
        _isSprinting = false;
        _airSprintCarryRemaining = 0f;
        _airSlideEligible = false;
        _queuedSlideRemaining = 0f;
    }

    private void UpdateMovement()
    {
        _isGrounded = HasGroundContact;
        if (_isGrounded && _verticalSpeed < 0f)
        {
            _verticalSpeed = _playerData.GroundedForce;
        }

        if (_isCrouching && !_crouchRequested) TryStandUp();
        RefreshSprintState();
        if (!_isGrounded && _isSprinting)
        {
            _airSlideEligible = true;
        }
        if (_queuedSlideRemaining > 0f)
        {
            _queuedSlideRemaining = Mathf.Max(0f, _queuedSlideRemaining - GameplaySimulation.DeltaTime(this));
        }

        Vector3 horizontalDirection = _externalLock
            ? Vector3.zero
            : GetWorldMoveDirection();
        if (horizontalDirection.sqrMagnitude > 1f)
        {
            horizontalDirection.Normalize();
        }
        UpdateThirdPersonFacing(horizontalDirection);

        float moveSpeed = _isSprinting
            ? _playerData.SprintSpeed
            : (_isCrouching ? _playerData.CrouchSpeed : _playerData.MoveSpeed);
        moveSpeed *= _externalSpeedMultiplier * _gameplaySpeedMultiplier;
        _verticalSpeed += _playerData.Gravity * GameplaySimulation.DeltaTime(this);

        Vector3 desiredVelocity = horizontalDirection * moveSpeed;
        bool airborne = !_isGrounded || _verticalSpeed > 0f;
        if (!airborne)
        {
            _airSprintCarryRemaining = 0f;
        }
        else if (_airSprintCarryRemaining > 0f)
        {
            _airSprintCarryRemaining = Mathf.Max(
                0f,
                _airSprintCarryRemaining - GameplaySimulation.DeltaTime(this));
            float elapsed = _airSprintCarryDuration - _airSprintCarryRemaining;
            float holdTime = _airSprintCarryDuration * _airSprintCarryHoldFraction;
            float releaseProgress = Mathf.Clamp01(
                (elapsed - holdTime) / Mathf.Max(0.001f, _airSprintCarryDuration - holdTime));
            desiredVelocity = Vector3.Lerp(
                _airSprintCarryVelocity,
                desiredVelocity,
                Mathf.SmoothStep(0f, 1f, releaseProgress));
        }

        float acceleration = _externalLock
            ? _groundDeceleration * 2f
            : airborne
            ? (horizontalDirection.sqrMagnitude > 0f ? _airAcceleration : _airDeceleration)
            : (horizontalDirection.sqrMagnitude > 0f ? _groundAcceleration : _groundDeceleration);
        _horizontalVelocity = Vector3.MoveTowards(
            _horizontalVelocity,
            desiredVelocity,
            acceleration * GameplaySimulation.DeltaTime(this));

        Vector3 displacement = _horizontalVelocity * GameplaySimulation.DeltaTime(this);
        displacement += Vector3.up * _verticalSpeed * GameplaySimulation.DeltaTime(this);
        displacement += ConsumeQueuedDisplacement();
        MoveCharacter(displacement);

        _isGrounded = HasGroundContact;
        if (_isGrounded)
        {
            bool startBufferedSlide = _queuedSlideRemaining > 0f && _airSlideEligible;
            _airSlideEligible = false;
            _queuedSlideRemaining = 0f;
            if (startBufferedSlide)
            {
                StartSlide(true);
            }
        }
    }

    private void UpdateVault()
    {
        _queuedDisplacement = Vector3.zero;
        _vaultElapsed += GameplaySimulation.DeltaTime(this);
        float progress = Mathf.Clamp01(_vaultElapsed / _actionSet.VaultDuration);
        Vector3 targetPosition = _actionSet.EvaluateVaultPosition(
            _vaultStartPosition,
            _vaultTargetPosition,
            progress);
        float pathLength = Vector3.Distance(_vaultStartPosition, _vaultTargetPosition) +
            _playerData.VaultHighHeight;
        float maxStep = Mathf.Max(1.5f, pathLength / _actionSet.VaultDuration * 1.8f) *
            GameplaySimulation.DeltaTime(this);
        MoveCharacter(Vector3.ClampMagnitude(targetPosition - transform.position, maxStep));

        if (progress < 1f ||
            (Vector3.Distance(transform.position, _vaultTargetPosition) > 0.08f &&
             _vaultElapsed < _actionSet.VaultDuration + VaultCompletionGrace))
        {
            return;
        }

        FinishVault();
    }

    private void UpdateSlide()
    {
        _slideElapsed += GameplaySimulation.DeltaTime(this);
        float progress = Mathf.Clamp01(_slideElapsed / _actionSet.SlideDuration);
        float speed = _actionSet.EvaluateSlideSpeed(progress) *
            _externalSpeedMultiplier * _gameplaySpeedMultiplier;
        _verticalSpeed += _playerData.Gravity * GameplaySimulation.DeltaTime(this);
        Vector3 displacement = _slideDirection * speed * GameplaySimulation.DeltaTime(this);
        displacement += Vector3.up * _verticalSpeed * GameplaySimulation.DeltaTime(this);
        MoveCharacter(displacement);
        _isGrounded = HasGroundContact;

        if (progress >= 1f || !_isGrounded)
        {
            FinishSlide();
        }
    }

    private void SetCrouchHeight()
    {
        float height = _standingHeight * Mathf.Clamp(_playerData.CrouchHeightScale, 0.2f, 1f);
        float bottom = _standingCenter.y - _standingHeight * 0.5f;
        _characterController.height = height;
        _characterController.center = new Vector3(_standingCenter.x, bottom + height * 0.5f, _standingCenter.z);
    }

    private void RestoreStandingHeight()
    {
        _characterController.height = _standingHeight;
        _characterController.center = _standingCenter;
    }

    private void SetSlideHeight()
    {
        float height = _standingHeight * _actionSet.SlideHeightScale;
        float bottom = _standingCenter.y - _standingHeight * 0.5f;
        _characterController.height = height;
        _characterController.center = new Vector3(
            _standingCenter.x,
            bottom + height * 0.5f,
            _standingCenter.z);
    }

    private void FinishSlide()
    {
        _isSliding = false;
        _slideElapsed = 0f;
        RestoreStandingHeight();
        if (_crouchRequested && HasGroundContact) StartCrouch();
        RefreshSprintState();
        SlideFinished?.Invoke();
    }

    private bool TryStartVault()
    {
        if (!TryFindVaultTarget(out Vector3 targetPosition))
        {
            return false;
        }

        _isVaulting = true;
        _isGrounded = false;
        _isSprinting = false;
        _sprintRequested = false;
        _verticalSpeed = 0f;
        _vaultElapsed = 0f;
        _vaultStartPosition = transform.position;
        _vaultTargetPosition = targetPosition;
        VaultStarted?.Invoke();
        return true;
    }

    private bool TryFindVaultTarget(out Vector3 targetPosition)
    {
        targetPosition = Vector3.zero;

        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude <= 0f)
        {
            return false;
        }

        Bounds controllerBounds = _characterController.bounds;
        float footHeight = controllerBounds.min.y;
        Vector3 obstacleOrigin = new Vector3(
            controllerBounds.center.x,
            footHeight + _playerData.VaultLowHeight,
            controllerBounds.center.z);

        if (!GameplaySimulationPhysics.Raycast(this,
                obstacleOrigin,
                forward,
                out RaycastHit obstacleHit,
                _playerData.VaultDistance,
                _playerData.VaultMask,
                QueryTriggerInteraction.Ignore) ||
            IsOwnCollider(obstacleHit.collider))
        {
            return false;
        }

        float landingOffset = _characterController.radius + _playerData.VaultLandingForwardOffset;
        Vector3 topProbeOrigin = obstacleHit.point + forward * landingOffset;
        topProbeOrigin.y = footHeight + _playerData.VaultHighHeight + _playerData.VaultClearancePadding;
        float topProbeDistance = _playerData.VaultHighHeight - _playerData.VaultLowHeight +
            _playerData.VaultClearancePadding * 2f;

        if (!GameplaySimulationPhysics.Raycast(this,
                topProbeOrigin,
                Vector3.down,
                out RaycastHit topHit,
                topProbeDistance,
                _playerData.VaultMask,
                QueryTriggerInteraction.Ignore) ||
            IsOwnCollider(topHit.collider))
        {
            return false;
        }

        float obstacleHeight = topHit.point.y - footHeight;
        if (obstacleHeight < _playerData.VaultLowHeight ||
            obstacleHeight > _playerData.VaultHighHeight)
        {
            return false;
        }

        float minimumGroundNormal = Mathf.Cos(_playerData.VaultMaxSurfaceAngle * Mathf.Deg2Rad);
        if (Vector3.Dot(topHit.normal, Vector3.up) < minimumGroundNormal)
        {
            return false;
        }

        float footOffset = controllerBounds.min.y - transform.position.y;
        targetPosition = new Vector3(
            topHit.point.x,
            topHit.point.y - footOffset + _playerData.VaultClearancePadding,
            topHit.point.z);
        return HasStandingClearance(targetPosition);
    }

    private bool HasStandingClearance(Vector3 targetPosition, float requestedHeight = -1f)
    {
        float heightScale = Mathf.Abs(transform.lossyScale.y);
        float radiusScale = Mathf.Max(
            Mathf.Abs(transform.lossyScale.x),
            Mathf.Abs(transform.lossyScale.z));
        float radius = _characterController.radius * radiusScale;
        radius = Mathf.Max(0.01f, radius - _playerData.VaultClearancePadding);
        float clearanceHeight = requestedHeight > 0f ? requestedHeight : _standingHeight;
        float halfHeight = Mathf.Max(radius, clearanceHeight * heightScale * 0.5f);

        Vector3 scaledStandingCenter = Vector3.Scale(_standingCenter, transform.lossyScale);
        Vector3 center = targetPosition + scaledStandingCenter;
        Vector3 capsuleOffset = Vector3.up * (halfHeight - radius);

        int count = GameplaySimulationPhysics.OverlapCapsuleNonAlloc(this,
            center - capsuleOffset,
            center + capsuleOffset,
            radius,
            _clearanceBuffer,
            _playerData.VaultMask,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider hitCollider = _clearanceBuffer[i];
            _clearanceBuffer[i] = null;
            if (!hitCollider || IsOwnCollider(hitCollider))
            {
                continue;
            }

            return false;
        }

        return true;
    }

    private bool IsOwnCollider(Collider targetCollider)
    {
        return targetCollider && targetCollider.transform.IsChildOf(transform);
    }

    private Vector3 GetWorldMoveDirection()
    {
        if (!_cameraCtrl || !_cameraCtrl.IsThirdPerson)
        {
            return transform.right * _moveInput.x + transform.forward * _moveInput.y;
        }

        Vector3 forward = _cameraCtrl.GetPlanarLookDirection();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        return right * _moveInput.x + forward * _moveInput.y;
    }

    private void UpdateThirdPersonFacing(Vector3 moveDirection)
    {
        if (!_cameraCtrl || !_cameraCtrl.IsThirdPerson ||
            _cameraCtrl.IsFacingAimDirection() || moveDirection.sqrMagnitude < 0.01f)
        {
            return;
        }

        Quaternion targetRotation = Quaternion.LookRotation(moveDirection, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(
            transform.rotation,
            targetRotation,
            _thirdPersonTurnSpeed * GameplaySimulation.DeltaTime(this));
        _cameraCtrl.KeepThirdPersonLookDirection();
    }

    private void RefreshSprintState()
    {
        bool wasSprinting = _isSprinting;
        _isSprinting = !_throwSprintBlocked && !_isVaulting && !_isSliding && !_isCrouching &&
            _sprintRequested &&
            (!_aimCtrl || !_aimCtrl.IsAimRequested) &&
            (_moveInput.y >= -InputThreshold ||
             (_cameraCtrl && _cameraCtrl.IsThirdPerson)) &&
            _moveInput.sqrMagnitude > InputThreshold * InputThreshold;
        if (wasSprinting && !_isSprinting &&
            (!HasGroundContact || _verticalSpeed > 0f))
        {
            _airSprintCarryVelocity = _horizontalVelocity;
            _airSprintCarryRemaining = _airSprintCarryDuration;
        }
    }

    private Vector3 ConsumeQueuedDisplacement()
    {
        Vector3 displacement = _queuedDisplacement;
        _queuedDisplacement = Vector3.zero;
        return displacement;
    }

    private void MoveCharacter(Vector3 worldDisplacement)
    {
        if (!_characterController || !_characterController.enabled ||
            !_characterController.gameObject.activeInHierarchy)
        {
            return;
        }
        Vector3 previousPosition = transform.position;
        CollisionFlags collisionFlags = GameplaySimulationPhysics.MoveCharacter(_characterController, worldDisplacement);
        GameplaySimulation.MotionTrace?.Invoke(this, _characterController, previousPosition,
            worldDisplacement, transform.position, collisionFlags);
        _hasRestoredGroundedState = false;
        float deltaTime = GameplaySimulation.DeltaTime(this);
        Vector3 velocity = deltaTime > 0f
            ? (transform.position - previousPosition) / deltaTime
            : Vector3.zero;
        _localVelocity = transform.InverseTransformDirection(velocity);
        _horizontalVelocity = Vector3.ProjectOnPlane(
            velocity,
            Vector3.up);
        if ((collisionFlags & CollisionFlags.Above) != 0 && _verticalSpeed > 0f)
        {
            _verticalSpeed = 0f;
        }

        if ((collisionFlags & CollisionFlags.Below) != 0 && _verticalSpeed < 0f)
        {
            _verticalSpeed = _playerData.GroundedForce;
        }
    }

    private void FinishVault()
    {
        _isVaulting = false;
        if (_isSliding && _characterController)
        {
            _characterController.height = _standingHeight;
            _characterController.center = _standingCenter;
        }
        _isSliding = false;
        _isGrounded = HasGroundContact;
        _verticalSpeed = _playerData.GroundedForce;
        VaultFinished?.Invoke();
    }

    private void ResetMotion()
    {
        if ((_isSliding || _isCrouching) && _characterController) RestoreStandingHeight();
        _isCrouching = false;
        _isSliding = false;
        ResetInput();
        _queuedDisplacement = Vector3.zero;
        _localVelocity = Vector3.zero;
        _horizontalVelocity = Vector3.zero;
        _airSprintCarryVelocity = Vector3.zero;
        _airSprintCarryRemaining = 0f;
        _isVaulting = false;
        _isGrounded = false;
        _hasRestoredGroundedState = false;
        _verticalSpeed = 0f;
        _vaultElapsed = 0f;
        _slideElapsed = 0f;
        _externalSpeedMultiplier = 1f;
        _gameplaySpeedMultiplier = 1f;
    }
}



