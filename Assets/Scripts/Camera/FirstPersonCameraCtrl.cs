using System;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-20)]
public class FirstPersonCameraCtrl : MonoBehaviour
{
    private const int ThirdPersonLayer = 8;
    private const int FirstPersonLayer = 9;
    private readonly RaycastHit[] _cameraHits = new RaycastHit[16];

    [Header("输入来源")]
    [SerializeField] private PlayerInputCtrl _inputCtrl;
    [SerializeField] private PlayerControlAuthorityCtrl _controlAuthority;

    [Header("相机层级")]
    [SerializeField] private Transform _yawRoot;
    [SerializeField] private Transform _pitchPivot;
    [SerializeField] private Camera _viewCamera;

    [Header("瞄准")]
    [SerializeField] private PlayerAimCtrl _aimCtrl;
    [SerializeField, Min(1f)] private float _hipFov = 80f;

    [Header("玩家数据")]
    [SerializeField] private PlayerDataSO _playerData;

    [Header("视角切换")]
    [SerializeField, InspectorName("第三人称镜头偏移")]
    private Vector3 _thirdPersonOffset = new Vector3(0.45f, 0.18f, -1.6f);
    [SerializeField, Min(0f), InspectorName("镜头避障半径")]
    private float _cameraCollisionRadius = 0.16f;
    [SerializeField, Min(0f), InspectorName("滑铲镜头降低")]
    private float _slideCameraDrop = 0.48f;
    [SerializeField, Min(0f), InspectorName("滑铲镜头过渡速度")]
    private float _slideCameraSpeed = 14f;

    private FirstPersonCameraMotionCtrl _motionCtrl;
    private PlayerMoveCtrl _moveCtrl;
    private PlayerActionCtrl _actionCtrl;
    private PlayerThrowableCtrl _throwableCtrl;
    private PlayerAnimationCtrl _animationCtrl;
    private PlayerCharacterModelCtrl _characterModelCtrl;
    private PlayerWeaponViewCtrl _weaponViewCtrl;
    private PlayerViewEndpoint _viewEndpoint;
    private Vector3 _pitchPivotBasePosition;
    private int _firstPersonCullingMask;
    private bool _isThirdPerson;
    private Vector2 _lookInput;
    private float _yaw;
    private float _pitch;
    private bool _wasControlled;
    private bool _hasCursorControl;
    private bool _forcedPitchActive;
    private bool _forcedPitchReturning;
    private float _forcedPitchTarget;
    private float _pitchBeforeForced;
    private float _forcedPitchSpeed;
    private float _forcedHeightDrop;
    private float _forcedHeightSpeed;
    private bool _forcedHeightActive;
    private bool _localInputActive;
    private bool _externallyControlled;
    private bool _thirdPersonAllowed = true;

    public bool IsThirdPerson => _isThirdPerson;
    public Vector3 ThirdPersonOffset
    {
        get { return _thirdPersonOffset; }
    }
    public Camera ViewCamera
    {
        get { return _viewCamera; }
    }
    public event Action<bool> ViewChanged;

    private PlayerThrowableStatusCtrl _throwableStatus;

    private void Awake()
    {
        if (!_yawRoot)
        {
            _yawRoot = transform.root;
        }

        if (!_pitchPivot)
        {
            _pitchPivot = transform;
        }

        if (!_viewCamera)
        {
            _viewCamera = GetComponentInChildren<Camera>(true);
        }

        if (!_aimCtrl)
        {
            _aimCtrl = GetComponentInParent<PlayerAimCtrl>();
        }
        if (!_controlAuthority)
        {
            _controlAuthority = GetComponentInParent<PlayerControlAuthorityCtrl>();
        }

        _motionCtrl = GetComponent<FirstPersonCameraMotionCtrl>();
        _moveCtrl = GetComponentInParent<PlayerMoveCtrl>();
        _actionCtrl = GetComponentInParent<PlayerActionCtrl>();
        _throwableCtrl = GetComponentInParent<PlayerThrowableCtrl>();
        _throwableStatus = GetComponentInParent<PlayerThrowableStatusCtrl>();
        _viewEndpoint = GetComponentInParent<PlayerViewEndpoint>();
        _pitchPivotBasePosition = _pitchPivot.localPosition;
        if (_viewCamera)
        {
            _viewCamera.depth = Mathf.Max(0f, _viewCamera.depth);
            _firstPersonCullingMask = _viewCamera.cullingMask;
            _firstPersonCullingMask |= 1 << ThirdPersonLayer;
            _firstPersonCullingMask |= 1 << FirstPersonLayer;
        }

        _animationCtrl = GetComponentInParent<PlayerAnimationCtrl>();
        _characterModelCtrl = GetComponentInParent<PlayerCharacterModelCtrl>();
        _weaponViewCtrl = GetComponentInParent<PlayerWeaponViewCtrl>();
        if (_animationCtrl)
        {
            foreach (PlayerAnimationView view in _animationCtrl.GetComponentsInChildren<PlayerAnimationView>(true))
            {
                SetLayerRecursively(view.transform, view.ViewType == PlayerViewType.FirstPerson
                    ? FirstPersonLayer : ThirdPersonLayer);
            }
        }

        SyncAngles();
        _externallyControlled = !GameplaySimulation.IsReplay(this) && CameraControlAuthority.IsControlled;
        if (!_inputCtrl)
        {
            Debug.LogError($"{name} 未配置玩家输入来源。", this);
            enabled = false;
            return;
        }

    }

    private void OnEnable()
    {
        CameraControlAuthority.Changed += HandleExternalControlChanged;
        HandleExternalControlChanged(CameraControlAuthority.IsControlled);
        if (_viewCamera)
        {
            _viewCamera.cullingMask = _firstPersonCullingMask;
        }
        if (_weaponViewCtrl)
        {
            _weaponViewCtrl.ThirdPersonWeaponReady += HandleThirdPersonWeaponReady;
        }
        SetLocalThirdPersonVisible(_isThirdPerson);
        if (_controlAuthority)
            _controlAuthority.AuthorityChanged += HandleAuthorityChanged;
        RefreshLocalInputBinding();
        if (_actionCtrl)
        {
            _actionCtrl.FireShot += FaceAimDirection;
        }
    }

    private void Start()
    {
        RefreshCharacterVisibility();
    }

    private void OnDisable()
    {
        CameraControlAuthority.Changed -= HandleExternalControlChanged;
        if (_controlAuthority)
            _controlAuthority.AuthorityChanged -= HandleAuthorityChanged;
        if (_weaponViewCtrl)
        {
            _weaponViewCtrl.ThirdPersonWeaponReady -= HandleThirdPersonWeaponReady;
        }
        SetLocalThirdPersonVisible(true);
        ReleaseLocalInputBinding();
        if (_actionCtrl)
        {
            _actionCtrl.FireShot -= FaceAimDirection;
        }

        _lookInput = Vector2.zero;
        _forcedPitchActive = false;
        _forcedPitchReturning = false;
        _motionCtrl?.SetViewOffset(Vector3.zero);
        if (_viewCamera)
        {
            _viewCamera.cullingMask = _isThirdPerson
                ? (_firstPersonCullingMask | 1 << ThirdPersonLayer) & ~(1 << FirstPersonLayer)
                : _firstPersonCullingMask;
        }
    }

    private void LateUpdate()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(LateUpdate)))
        {
            return;
        }
        if (_localInputActive && !_externallyControlled && !GameplaySimulation.IsReplay(this) &&
            Cursor.lockState != CursorLockMode.Locked &&
            Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        if (_externallyControlled)
        {
            _wasControlled = true;
            _lookInput = Vector2.zero;
            return;
        }

        if (_wasControlled)
        {
            _wasControlled = false;
            SyncAngles();
        }

        float sensitivity = _playerData ? _playerData.LookSensitivity : 0.1f;
        AccountControlSensitivityKind sensitivityKind;
        if (_isThirdPerson)
        {
            sensitivityKind = _aimCtrl && _aimCtrl.IsAimRequested
                ? AccountControlSensitivityKind.CombatThirdPersonAim
                : AccountControlSensitivityKind.CombatThirdPersonLook;
        }
        else
        {
            sensitivityKind = _aimCtrl && _aimCtrl.IsAimRequested
                ? AccountControlSensitivityKind.CombatFirstPersonAim
                : AccountControlSensitivityKind.CombatFirstPersonLook;
        }
        if (!_controlAuthority || _controlAuthority.IsLocallyControlled)
        {
            sensitivity *= AccountDataService.Current.GetControlSensitivity(sensitivityKind);
        }
        if (_aimCtrl)
        {
            sensitivity *= _aimCtrl.LookSensitivityMultiplier;
        }
        sensitivity *= _throwableStatus ? _throwableStatus.LookMultiplier : 1f;
        sensitivity *= GameplaySimulation.TimeScale(this);
        float minPitch = _playerData ? _playerData.MinPitch : -85f;
        float maxPitch = _playerData ? _playerData.MaxPitch : 85f;

        if (_forcedPitchActive || _forcedPitchReturning)
        {
            float targetPitch = _forcedPitchActive
                ? _forcedPitchTarget
                : _pitchBeforeForced;
            float weight = 1f - Mathf.Exp(-_forcedPitchSpeed * GameplaySimulation.DeltaTime(this));
            _pitch = Mathf.LerpAngle(_pitch, targetPitch, weight);
            if (_forcedPitchReturning &&
                Mathf.Abs(Mathf.DeltaAngle(_pitch, targetPitch)) <= 0.1f)
            {
                _pitch = targetPitch;
                _forcedPitchReturning = false;
            }
        }
        else
        {
            _yaw += _lookInput.x * sensitivity;
            _pitch = Mathf.Clamp(_pitch - _lookInput.y * sensitivity, minPitch, maxPitch);
        }
        if (!_isThirdPerson || (_aimCtrl && _aimCtrl.IsAimRequested) ||
            (_actionCtrl && _actionCtrl.IsFiring) || (_throwableCtrl && _throwableCtrl.IsThrowing))
        {
            FaceAimDirection();
        }
        else
        {
            float relativeYaw = Mathf.DeltaAngle(_yawRoot.localEulerAngles.y, _yaw);
            _pitchPivot.localRotation = Quaternion.Euler(_pitch, relativeYaw, 0f);
        }
        _lookInput = Vector2.zero;

        RefreshFieldOfView();
        RefreshCameraHeight();
        RefreshViewOffset();
    }

    public Ray GetCenterAimRay()
    {
        bool localView = !_controlAuthority || _controlAuthority.IsLocallyControlled;
        if (_viewCamera && localView)
        {
            return _viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        }

        return new Ray(_pitchPivot.position, GetLookDirection());
    }

    public Vector2 GetAimAngles()
    {
        return new Vector2(_yaw, _pitch);
    }

    public void SetAimAngles(Vector2 angles)
    {
        if (!_yawRoot || !_pitchPivot)
        {
            return;
        }
        float minPitch = _playerData ? _playerData.MinPitch : -85f;
        float maxPitch = _playerData ? _playerData.MaxPitch : 85f;
        _yaw = NormalizeAngle(angles.x);
        _pitch = Mathf.Clamp(angles.y, minPitch, maxPitch);
        FaceAimDirection();
    }

    public void SetAimDirection(Vector3 worldDirection)
    {
        if (!_yawRoot || !_pitchPivot || worldDirection.sqrMagnitude < 0.000001f)
        {
            return;
        }

        Vector3 direction = _yawRoot.parent
            ? _yawRoot.parent.InverseTransformDirection(worldDirection.normalized)
            : worldDirection.normalized;
        _yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        _pitch = -Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;
        FaceAimDirection();
    }

    public Vector3 GetLookDirection()
    {
        Vector3 direction = Quaternion.Euler(_pitch, _yaw, 0f) * Vector3.forward;
        return _yawRoot && _yawRoot.parent
            ? _yawRoot.parent.TransformDirection(direction)
            : direction;
    }

    public void ApplyRecoilAngles(Vector2 angles)
    {
        _yaw += angles.x;
        float minPitch = _playerData ? _playerData.MinPitch : -85f;
        float maxPitch = _playerData ? _playerData.MaxPitch : 85f;
        _pitch = Mathf.Clamp(_pitch - angles.y, minPitch, maxPitch);
    }

    public void BeginForcedPitch(float targetPitch, float lerpSpeed)
    {
        float minPitch = _playerData ? _playerData.MinPitch : -85f;
        float maxPitch = _playerData ? _playerData.MaxPitch : 85f;
        if (!_forcedPitchActive && !_forcedPitchReturning)
        {
            _pitchBeforeForced = _pitch;
        }

        _forcedPitchTarget = Mathf.Clamp(targetPitch, minPitch, maxPitch);
        _forcedPitchSpeed = Mathf.Max(0.01f, lerpSpeed);
        _forcedPitchActive = true;
        _forcedPitchReturning = false;
        _lookInput = Vector2.zero;
    }

    public void EndForcedPitch()
    {
        if (!_forcedPitchActive)
        {
            return;
        }

        _forcedPitchActive = false;
        _forcedPitchReturning = true;
        _lookInput = Vector2.zero;
    }

    public void EndForcedPitchImmediate()
    {
        if (!_forcedPitchActive && !_forcedPitchReturning)
        {
            return;
        }

        _forcedPitchActive = false;
        _forcedPitchReturning = false;
        _pitch = _pitchBeforeForced;
        _lookInput = Vector2.zero;
        if (_isThirdPerson)
        {
            KeepThirdPersonLookDirection();
            return;
        }

        FaceAimDirection();
    }

    public void BeginForcedHeightDrop(float heightDrop, float lerpSpeed)
    {
        _forcedHeightDrop = Mathf.Max(0f, heightDrop);
        _forcedHeightSpeed = Mathf.Max(0.01f, lerpSpeed);
        _forcedHeightActive = _forcedHeightDrop > 0f;
    }

    public void EndForcedHeightDropImmediate()
    {
        _forcedHeightActive = false;
        _forcedHeightDrop = 0f;
        if (!_pitchPivot)
        {
            return;
        }

        float slideDrop = _moveCtrl && _moveCtrl.IsSliding ? _slideCameraDrop :
            (_moveCtrl && _moveCtrl.IsCrouching && _moveCtrl.PlayerData ? _moveCtrl.PlayerData.CrouchCameraDrop : 0f);
        _pitchPivot.localPosition = _pitchPivotBasePosition + Vector3.down * slideDrop;
    }

    public Vector3 GetPlanarLookDirection()
    {
        Vector3 direction = Vector3.ProjectOnPlane(_pitchPivot.forward, Vector3.up);
        return direction.sqrMagnitude > 0.001f ? direction.normalized : _yawRoot.forward;
    }

    public bool IsFacingAimDirection()
    {
        return _isThirdPerson &&
            ((_aimCtrl && _aimCtrl.IsAimRequested) ||
             (_actionCtrl && _actionCtrl.IsFiring));
    }

    public void KeepThirdPersonLookDirection()
    {
        if (!_isThirdPerson || !_pitchPivot)
        {
            return;
        }

        float relativeYaw = Mathf.DeltaAngle(_yawRoot.localEulerAngles.y, _yaw);
        _pitchPivot.localRotation = Quaternion.Euler(_pitch, relativeYaw, 0f);
    }

    public void Receive(PlayerInputCommand command)
    {
        if (!isActiveAndEnabled)
        {
            return;
        }
        if (command.Action == GJInputAction.Look)
        {
            if (!_externallyControlled)
            {
                _lookInput += command.Value;
            }
        }
        else if (command.Action == GJInputAction.ToggleView &&
            command.Phase == PlayerInputPhase.Started &&
            (!_controlAuthority || _controlAuthority.IsLocallyControlled ||
                GameplaySimulation.IsReplay(this)) &&
            _thirdPersonAllowed && !_forcedPitchActive && !_forcedPitchReturning)
        {
            SetThirdPerson(!_isThirdPerson);
        }
    }

    public void SetThirdPersonAllowed(bool allowed)
    {
        _thirdPersonAllowed = allowed;
        if (!_thirdPersonAllowed && _isThirdPerson)
        {
            SetThirdPerson(false);
        }
    }

    public void SetThirdPerson(bool enabledView)
    {
        enabledView = enabledView && _thirdPersonAllowed;
        if (_isThirdPerson == enabledView)
        {
            return;
        }

        _isThirdPerson = enabledView;
        SetLocalThirdPersonVisible(enabledView);
        if (!enabledView)
        {
            FaceAimDirection();
        }
        if (_viewCamera)
        {
            _viewCamera.cullingMask = enabledView
                ? (_firstPersonCullingMask | 1 << ThirdPersonLayer) & ~(1 << FirstPersonLayer)
                : _firstPersonCullingMask;
        }
        RefreshViewOffset();
        ViewChanged?.Invoke(enabledView);
    }

    public void SetThirdPersonOffset(Vector3 offset)
    {
        _thirdPersonOffset = offset;
        RefreshViewOffset();
    }

    public FirstPersonCameraSimulationState CaptureSimulationState()
    {
        return new FirstPersonCameraSimulationState
        {
            LookInput = _lookInput,
            Yaw = _yaw,
            Pitch = _pitch,
            PivotPosition = _pitchPivot ? _pitchPivot.localPosition : Vector3.zero,
            PivotRotation = _pitchPivot ? _pitchPivot.localRotation : Quaternion.identity,
            ThirdPersonOffset = _thirdPersonOffset,
            IsThirdPerson = _isThirdPerson,
            IsExternallyControlled = _externallyControlled,
            WasControlled = _wasControlled,
            ForcedPitchActive = _forcedPitchActive,
            ForcedPitchReturning = _forcedPitchReturning,
            ForcedPitchTarget = _forcedPitchTarget,
            PitchBeforeForced = _pitchBeforeForced,
            ForcedPitchSpeed = _forcedPitchSpeed,
            ForcedHeightDrop = _forcedHeightDrop,
            ForcedHeightSpeed = _forcedHeightSpeed,
            ForcedHeightActive = _forcedHeightActive
        };
    }

    public void RestoreSimulationState(FirstPersonCameraSimulationState state)
    {
        if (state == null)
        {
            return;
        }
        Quaternion bodyRotation = _yawRoot ? _yawRoot.localRotation : Quaternion.identity;
        SetThirdPerson(state.IsThirdPerson);
        if (_yawRoot)
        {
            _yawRoot.localRotation = bodyRotation;
        }
        _lookInput = state.LookInput;
        _yaw = state.Yaw;
        _pitch = state.Pitch;
        _thirdPersonOffset = state.ThirdPersonOffset;
        _externallyControlled = state.IsExternallyControlled;
        _wasControlled = state.WasControlled;
        _forcedPitchActive = state.ForcedPitchActive;
        _forcedPitchReturning = state.ForcedPitchReturning;
        _forcedPitchTarget = state.ForcedPitchTarget;
        _pitchBeforeForced = state.PitchBeforeForced;
        _forcedPitchSpeed = state.ForcedPitchSpeed;
        _forcedHeightDrop = state.ForcedHeightDrop;
        _forcedHeightSpeed = state.ForcedHeightSpeed;
        _forcedHeightActive = state.ForcedHeightActive;
        if (_pitchPivot)
        {
            _pitchPivot.localPosition = state.PivotPosition;
            _pitchPivot.localRotation = state.PivotRotation;
        }
        RefreshFieldOfView();
        RefreshViewOffset();
    }

    public void SetExternalControl(bool controlled)
    {
        _externallyControlled = controlled;
    }

    private void HandleExternalControlChanged(bool controlled)
    {
        if (GameplaySimulation.IsReplay(this) || _externallyControlled == controlled)
        {
            return;
        }
        GameplaySimulation.RecordOperation(this, new GameplayOperation
        {
            Kind = GameplayOperationKind.CameraControl,
            BoolValue = controlled
        });
        SetExternalControl(controlled);
    }

    public void RefreshCharacterVisibility()
    {
        SetLocalThirdPersonVisible(_isThirdPerson);
    }

    public void RefreshExternalView()
    {
        RefreshFieldOfView();
        RefreshCameraHeight();
        RefreshViewOffset();
        SetLocalThirdPersonVisible(_isThirdPerson);
    }

    private void RefreshCameraHeight()
    {
        if (!_pitchPivot)
        {
            return;
        }

        float drop = _moveCtrl && _moveCtrl.IsSliding ? _slideCameraDrop :
            (_moveCtrl && _moveCtrl.IsCrouching && _moveCtrl.PlayerData ? _moveCtrl.PlayerData.CrouchCameraDrop : 0f);
        if (_forcedHeightActive)
        {
            drop += _forcedHeightDrop;
        }
        Vector3 target = _pitchPivotBasePosition + Vector3.down * drop;
        float crouchDuration = _moveCtrl && _moveCtrl.PlayerData
            ? _moveCtrl.PlayerData.CrouchTransitionDuration
            : 0.22f;
        float crouchCameraSpeed = Mathf.Log(20f) / crouchDuration;
        float speed = _forcedHeightActive
            ? Mathf.Max(_slideCameraSpeed, _forcedHeightSpeed)
            : (_moveCtrl && _moveCtrl.IsSliding ? _slideCameraSpeed : crouchCameraSpeed);
        float weight = 1f - Mathf.Exp(-speed * GameplaySimulation.DeltaTime(this));
        _pitchPivot.localPosition = Vector3.Lerp(_pitchPivot.localPosition, target, weight);
    }

    private void RefreshViewOffset()
    {
        if (!_motionCtrl)
        {
            return;
        }

        if (!_isThirdPerson)
        {
            _motionCtrl.SetViewOffset(Vector3.zero);
            return;
        }

        Vector3 offset = _thirdPersonOffset;
        Vector3 worldOffset = _pitchPivot.TransformDirection(offset);
        float distance = worldOffset.magnitude;
        if (distance > 0.01f && _cameraCollisionRadius > 0f)
        {
            int hitCount = GameplaySimulationPhysics.SphereCastNonAlloc(this,
                _pitchPivot.position,
                _cameraCollisionRadius,
                worldOffset / distance,
                _cameraHits,
                distance,
                ~(1 << ThirdPersonLayer | 1 << FirstPersonLayer),
                QueryTriggerInteraction.Ignore);
            for (int index = 0; index < hitCount; index++)
            {
                RaycastHit hit = _cameraHits[index];
                if (hit.transform.IsChildOf(_yawRoot))
                {
                    continue;
                }
                distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - 0.08f));
            }
            offset *= distance / worldOffset.magnitude;
        }
        _motionCtrl.SetViewOffset(offset);
    }

    private static void SetLayerRecursively(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        for (int index = 0; index < root.childCount; index++)
        {
            SetLayerRecursively(root.GetChild(index), layer);
        }
    }

    private void HandleThirdPersonWeaponReady(WeaponDefinitionSO weapon, Transform muzzle)
    {
        SetLocalThirdPersonVisible(_isThirdPerson);
    }

    private void SetLocalThirdPersonVisible(bool visible)
    {
        if (!_viewEndpoint) _viewEndpoint = GetComponentInParent<PlayerViewEndpoint>();
        bool effectiveVisible = visible ||
            (_controlAuthority && !_controlAuthority.IsLocallyControlled &&
             (!_viewEndpoint || !_viewEndpoint.IsObserved));

        if (_characterModelCtrl)
        {
            Renderer[] bodyRenderers = _characterModelCtrl.GetCurrentBodyRenderers();
            for (int i = 0; i < bodyRenderers.Length; i++)
            {
                if (bodyRenderers[i])
                {
                    bodyRenderers[i].forceRenderingOff = !effectiveVisible;
                }
            }
        }
        else if (_animationCtrl && _animationCtrl.ThirdPersonView &&
            _animationCtrl.ThirdPersonView.CharacterAnimator)
        {
            Transform characterRoot = _animationCtrl.ThirdPersonView.CharacterAnimator.transform;
            Transform firstPersonRoot = _animationCtrl.FirstPersonView
                ? _animationCtrl.FirstPersonView.transform : null;
            Renderer[] bodyRenderers = characterRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < bodyRenderers.Length; i++)
            {
                if (firstPersonRoot && bodyRenderers[i].transform.IsChildOf(firstPersonRoot))
                {
                    continue;
                }
                bodyRenderers[i].forceRenderingOff = !effectiveVisible;
            }
        }

        if (_weaponViewCtrl && _weaponViewCtrl.ThirdPersonWeapon)
        {
            Renderer[] weaponRenderers = _weaponViewCtrl.ThirdPersonWeapon.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < weaponRenderers.Length; i++)
            {
                weaponRenderers[i].forceRenderingOff = !effectiveVisible;
            }
        }
    }

    private void SyncAngles()
    {
        _yaw = NormalizeAngle(_yawRoot.localEulerAngles.y +
            (_isThirdPerson ? _pitchPivot.localEulerAngles.y : 0f));
        _pitch = NormalizeAngle(_pitchPivot.localEulerAngles.x);
    }

    public void FaceAimDirection()
    {
        if (!_yawRoot || !_pitchPivot)
        {
            return;
        }

        _yawRoot.localRotation = Quaternion.Euler(0f, _yaw, 0f);
        _pitchPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
    }

    private void RefreshFieldOfView()
    {
        if (!_viewCamera)
        {
            return;
        }

        float aimProgress = _aimCtrl ? _aimCtrl.AimProgress : 0f;
        float aimFov = _aimCtrl ? _aimCtrl.AimFov : _hipFov;
        _viewCamera.fieldOfView = Mathf.Lerp(_hipFov, aimFov, aimProgress);
    }

    private float NormalizeAngle(float angle)
    {
        return angle > 180f ? angle - 360f : angle;
    }

    private void HandleAuthorityChanged(PlayerControlAuthority authority)
    {
        RefreshLocalInputBinding();
        RefreshCharacterVisibility();
    }

    private void RefreshLocalInputBinding()
    {
        bool shouldUseLocalInput = isActiveAndEnabled && _inputCtrl &&
            (!_controlAuthority || _controlAuthority.IsLocallyControlled);
        if (shouldUseLocalInput == _localInputActive)
        {
            return;
        }

        if (!shouldUseLocalInput)
        {
            ReleaseLocalInputBinding();
            return;
        }

        _localInputActive = true;
        if (Application.isPlaying)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _hasCursorControl = true;
        }
    }

    private void ReleaseLocalInputBinding()
    {
        _localInputActive = false;
        _lookInput = Vector2.zero;
        if (_hasCursorControl)
        {
            _hasCursorControl = false;
        }
    }

    private void OnValidate()
    {
        _hipFov = Mathf.Max(1f, _hipFov);
        _cameraCollisionRadius = Mathf.Max(0f, _cameraCollisionRadius);
        _slideCameraDrop = Mathf.Max(0f, _slideCameraDrop);
        _slideCameraSpeed = Mathf.Max(0f, _slideCameraSpeed);
    }
}



