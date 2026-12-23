using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class LobbyPlayerCameraCtrl : MonoBehaviour
{
    [SerializeField] private LobbyPlayerInputCtrl _inputCtrl;
    [SerializeField] private LobbyPlayerMoveCtrl _moveCtrl;
    [SerializeField] private Transform _target;
    [SerializeField] private Camera _viewCamera;
    [SerializeField] private Vector3 _pivotOffset = new Vector3(0f, 1.3f, 0f);
    [SerializeField] private float _distance = 1f;
    [SerializeField] private float _sideOffset = 0.225f;
    [Header("大厅视距")]
    [SerializeField, Min(0.01f)] private float _zoomStep = 0.18f;
    [SerializeField, Min(0.01f)] private float _zoomSmoothTime = 0.1f;
    [SerializeField, Min(0.01f)] private float _firstPersonDistance = 0.18f;
    [SerializeField] private Vector3 _fallbackEyeOffset = new Vector3(0f, 0.06f, 0.07f);
    [Header("观察放大")]
    [SerializeField, Min(0.01f)] private float _observationZoomSmoothTime = 0.08f;
    [Header("场景挤压")]
    [SerializeField] private LayerMask _collisionMask = ~0;
    [SerializeField, Min(0.01f)] private float _collisionRadius = 0.12f;
    [SerializeField, Min(0f)] private float _collisionPadding = 0.04f;
    [SerializeField, Min(0.01f)] private float _minimumDistance = 0.12f;
    [SerializeField, Min(0.01f)] private float _compressionSpeed = 20f;
    [SerializeField, Min(0.01f)] private float _restoreSpeed = 7f;
    [SerializeField] private float _sensitivity = 0.1f;
    [SerializeField] private float _pitch = 12f;
    private float _yaw;
    private Vector2 _lookInput;
    private float _currentCameraDistance;
    private LobbyCharacterModelCtrl _modelCtrl;
    private Animator _bodyAnimator;
    private Transform _head;
    private Transform _leftEye;
    private Transform _rightEye;
    private Renderer[] _bodyRenderers;
    private readonly Dictionary<Renderer, bool> _hiddenRendererStates = new Dictionary<Renderer, bool>();
    private float _targetZoomDistance;
    private float _zoomDistance;
    private float _zoomVelocity;
    private float _firstPersonBoundaryDistance;
    private float _thirdPersonNearClip;
    private float _baseFieldOfView;
    private float _targetFieldOfView;
    private float _currentObservationFov;
    private float _fieldOfViewVelocity;
    private bool _observationZoomRequested;
    private bool _zoomingIn;
    private bool _isFirstPerson;
    private bool _bodyBindingsReady;
    private readonly RaycastHit[] _collisionHits = new RaycastHit[24];
    private readonly HashSet<Collider> _selfColliders = new HashSet<Collider>();

    public Camera ViewCamera
    {
        get { return _viewCamera; }
    }

    public bool IsFirstPerson
    {
        get { return _isFirstPerson; }
    }

    private void Awake()
    {
        if (!_inputCtrl) _inputCtrl = GetComponentInParent<LobbyPlayerInputCtrl>();
        if (!_moveCtrl) _moveCtrl = GetComponentInParent<LobbyPlayerMoveCtrl>();
        if (!_target) _target = transform.root;
        if (!_viewCamera) _viewCamera = GetComponentInChildren<Camera>(true);
        _modelCtrl = _target.GetComponent<LobbyCharacterModelCtrl>();
        _thirdPersonNearClip = _viewCamera ? _viewCamera.nearClipPlane : 0.1f;
        _baseFieldOfView = _viewCamera ? _viewCamera.fieldOfView : 60f;
        _currentObservationFov = _baseFieldOfView;
        RefreshBodyBindings();
        ResetZoom();
    }

    private void OnEnable()
    {
        ResetZoom();
        if (_inputCtrl) _inputCtrl.CommandIssued += Receive;
        RenderPipelineManager.beginCameraRendering += BeginCameraRendering;
        RenderPipelineManager.endCameraRendering += EndCameraRendering;
        if (Application.isPlaying)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void OnDisable()
    {
        if (_inputCtrl) _inputCtrl.CommandIssued -= Receive;
        RenderPipelineManager.beginCameraRendering -= BeginCameraRendering;
        RenderPipelineManager.endCameraRendering -= EndCameraRendering;
        RestoreBodyRenderers();
        SetFirstPerson(false);
        ResetZoom();
        if (Application.isPlaying)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void LateUpdate()
    {
        RefreshView(false);
    }

    public void RefreshView(bool immediate)
    {
        RefreshBodyBindings();
        RefreshObservationZoom();
        if (!CameraControlAuthority.IsControlled)
        {
            float lookSensitivity = _sensitivity * AccountDataService.Current.GetControlSensitivity(AccountControlSensitivityKind.LobbyLook);
            _yaw += _lookInput.x * lookSensitivity;
            _pitch = Mathf.Clamp(_pitch - _lookInput.y * lookSensitivity, -30f, 70f);
        }
        Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        if (_moveCtrl) _moveCtrl.SetCameraForward(Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward);
        Vector3 maximumOffset = GetDesiredOffset();
        float maximumDistance = maximumOffset.magnitude;
        _zoomDistance = Mathf.SmoothDamp(_zoomDistance, _targetZoomDistance,
            ref _zoomVelocity, _zoomSmoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
        Vector3 eyes = GetEyePosition();
        Vector3 pivot = Vector3.Lerp(eyes, _target.position + _pivotOffset, _zoomDistance / maximumDistance);
        Vector3 offsetDirection = rotation * (maximumOffset / maximumDistance);
        if (!_isFirstPerson && _zoomingIn &&
            IsTouchingSelf(pivot + offsetDirection * _zoomDistance, eyes))
        {
            _firstPersonBoundaryDistance = _zoomDistance;
            SetFirstPerson(true);
        }
        if (_isFirstPerson)
        {
            if (_viewCamera)
            {
                _viewCamera.transform.SetPositionAndRotation(eyes, rotation);
            }
            _lookInput = Vector2.zero;
            return;
        }
        float desiredDistance = Mathf.Max(0.01f, _zoomDistance);
        float allowedDistance = ResolveCameraDistance(pivot, offsetDirection, desiredDistance);
        float speed = allowedDistance < _currentCameraDistance ? _compressionSpeed : _restoreSpeed;
        _currentCameraDistance = immediate ? allowedDistance : Mathf.MoveTowards(
            _currentCameraDistance,
            allowedDistance,
            speed * Time.unscaledDeltaTime);

        if (_viewCamera)
        {
            _viewCamera.transform.SetPositionAndRotation(
                pivot + offsetDirection * _currentCameraDistance,
                rotation);
        }
        _lookInput = Vector2.zero;
    }

    public void AdjustDistance(float direction)
    {
        if (!isActiveAndEnabled || !_inputCtrl || !_inputCtrl.isActiveAndEnabled ||
            _inputCtrl.IsGameplayInputBlocked || CameraControlAuthority.IsControlled || Mathf.Approximately(direction, 0f))
        {
            return;
        }
        float maximumDistance = GetDesiredOffset().magnitude;
        _zoomingIn = direction > 0f;
        if (_isFirstPerson)
        {
            if (_zoomingIn)
            {
                return;
            }
            _zoomDistance = Mathf.Min(maximumDistance, _firstPersonBoundaryDistance + _collisionPadding);
            _targetZoomDistance = Mathf.Min(maximumDistance, _firstPersonBoundaryDistance + _zoomStep);
            _currentCameraDistance = _zoomDistance;
            _zoomVelocity = 0f;
            SetFirstPerson(false);
            return;
        }
        float zoomSensitivity = AccountDataService.Current.GetControlSensitivity(AccountControlSensitivityKind.LobbyZoom);
        _targetZoomDistance = Mathf.Clamp(_targetZoomDistance - Mathf.Sign(direction) * _zoomStep * zoomSensitivity, 0f, maximumDistance);
    }

    private void ResetZoom()
    {
        _targetZoomDistance = GetDesiredOffset().magnitude;
        _zoomDistance = _targetZoomDistance;
        _currentCameraDistance = _targetZoomDistance;
        _zoomVelocity = 0f;
        _zoomingIn = false;
        _lookInput = Vector2.zero;
        _observationZoomRequested = false;
        _targetFieldOfView = _baseFieldOfView;
        _currentObservationFov = _baseFieldOfView;
        _fieldOfViewVelocity = 0f;
        if (_viewCamera)
        {
            _viewCamera.ResetProjectionMatrix();
        }
    }

    private void RefreshObservationZoom()
    {
        if (!_viewCamera)
        {
            return;
        }
        if (_isFirstPerson || !_inputCtrl || !_inputCtrl.isActiveAndEnabled ||
            _inputCtrl.IsGameplayInputBlocked || CameraControlAuthority.IsControlled)
        {
            _observationZoomRequested = false;
        }
        float target = _baseFieldOfView;
        if (_observationZoomRequested)
        {
            Vector3 eye = GetEyePosition();
            float currentDistance = Vector3.Distance(_viewCamera.transform.position, eye);
            float firstPersonRatio = Mathf.Clamp01(_firstPersonDistance /
                Mathf.Max(currentDistance, _firstPersonDistance));
            float firstPersonFov = 2f * Mathf.Atan(
                Mathf.Tan(_baseFieldOfView * Mathf.Deg2Rad * 0.5f) * firstPersonRatio) * Mathf.Rad2Deg;
            target = (_baseFieldOfView + firstPersonFov) * 0.5f;
        }
        _targetFieldOfView = target;
        _currentObservationFov = Mathf.SmoothDamp(
            _currentObservationFov,
            _targetFieldOfView,
            ref _fieldOfViewVelocity,
            _observationZoomSmoothTime,
            Mathf.Infinity,
            Time.unscaledDeltaTime);
        _viewCamera.ResetProjectionMatrix();
        if (_currentObservationFov >= _baseFieldOfView - 0.01f)
        {
            return;
        }
        Matrix4x4 projection = _viewCamera.projectionMatrix;
        float scale = Mathf.Tan(_baseFieldOfView * Mathf.Deg2Rad * 0.5f) /
            Mathf.Tan(_currentObservationFov * Mathf.Deg2Rad * 0.5f);
        Vector3 actorViewport = _viewCamera.WorldToViewportPoint(_target.position + _pivotOffset);
        Vector2 focusViewport = new Vector2(0.5f, 0.5f);
        if (actorViewport.z > 0f)
        {
            focusViewport = (focusViewport + new Vector2(actorViewport.x, actorViewport.y)) * 0.5f;
        }
        Vector4 wRow = projection.GetRow(3);
        Vector4 xRow = projection.GetRow(0) * scale +
            (1f - scale) * (focusViewport.x * 2f - 1f) * wRow;
        Vector4 yRow = projection.GetRow(1) * scale +
            (1f - scale) * (focusViewport.y * 2f - 1f) * wRow;
        projection.SetRow(0, xRow);
        projection.SetRow(1, yRow);
        _viewCamera.projectionMatrix = projection;
    }

    private Vector3 GetEyePosition()
    {
        if (_leftEye && _rightEye)
        {
            return (_leftEye.position + _rightEye.position) * 0.5f;
        }
        if (_head)
        {
            return _head.position + _target.rotation * _fallbackEyeOffset;
        }
        return _target.position + _pivotOffset;
    }

    private bool IsTouchingSelf(Vector3 position, Vector3 eyes)
    {
        float visualClearance = (_viewCamera ? _viewCamera.nearClipPlane : _thirdPersonNearClip) + _collisionRadius;
        if (Vector3.Distance(position, eyes) <= _firstPersonDistance + visualClearance)
        {
            return true;
        }
        float visualClearanceSquared = visualClearance * visualClearance;
        if (_bodyRenderers != null)
        {
            foreach (Renderer body in _bodyRenderers)
            {
                if (body && body.enabled && body.gameObject.activeInHierarchy && !body.forceRenderingOff &&
                    body.bounds.size.sqrMagnitude <= 1f &&
                    body.bounds.SqrDistance(position) <= visualClearanceSquared)
                {
                    return true;
                }
            }
        }
        foreach (Collider own in _selfColliders)
        {
            if (own && own.enabled && own.gameObject.activeInHierarchy && !own.isTrigger &&
                Vector3.Distance(own.ClosestPoint(position), position) <= _collisionRadius)
            {
                return true;
            }
        }
        return false;
    }

    private void RefreshBodyBindings()
    {
        Animator animator = _modelCtrl ? _modelCtrl.CurrentBodyAnimator : null;
        if (_bodyBindingsReady && _bodyAnimator == animator)
        {
            return;
        }
        RestoreBodyRenderers();
        _bodyBindingsReady = true;
        _bodyAnimator = animator;
        _head = null;
        _leftEye = null;
        _rightEye = null;
        if (animator && animator.isHuman)
        {
            _head = animator.GetBoneTransform(HumanBodyBones.Head);
            _leftEye = animator.GetBoneTransform(HumanBodyBones.LeftEye);
            _rightEye = animator.GetBoneTransform(HumanBodyBones.RightEye);
        }
        _bodyRenderers = (animator ? animator.transform : _target).GetComponentsInChildren<Renderer>(true);
        CacheSelfColliders();
    }

    private void SetFirstPerson(bool firstPerson)
    {
        if (_isFirstPerson == firstPerson)
        {
            return;
        }
        _isFirstPerson = firstPerson;
        if (!firstPerson)
        {
            RestoreBodyRenderers();
        }
        if (_viewCamera)
        {
            _viewCamera.nearClipPlane = firstPerson ? Mathf.Min(_thirdPersonNearClip, 0.03f) : _thirdPersonNearClip;
        }
    }

    private void BeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        RestoreBodyRenderers();
        if (_isFirstPerson && camera == _viewCamera)
        {
            HideBodyRenderers();
        }
    }

    private void EndCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        RestoreBodyRenderers();
    }

    private void HideBodyRenderers()
    {
        if (_bodyRenderers == null)
        {
            return;
        }
        foreach (Renderer body in _bodyRenderers)
        {
            if (!body || _hiddenRendererStates.ContainsKey(body))
            {
                continue;
            }
            _hiddenRendererStates.Add(body, body.forceRenderingOff);
            body.forceRenderingOff = true;
        }
    }

    private void RestoreBodyRenderers()
    {
        foreach (KeyValuePair<Renderer, bool> saved in _hiddenRendererStates)
        {
            if (saved.Key)
            {
                saved.Key.forceRenderingOff = saved.Value;
            }
        }
        _hiddenRendererStates.Clear();
    }

    private Vector3 GetDesiredOffset()
    {
        return new Vector3(_sideOffset, 0f, -Mathf.Max(0.01f, _distance));
    }

    private float ResolveCameraDistance(Vector3 origin, Vector3 direction, float desiredDistance)
    {
        int count = Physics.SphereCastNonAlloc(
            origin,
            _collisionRadius,
            direction,
            _collisionHits,
            desiredDistance,
            _collisionMask,
            QueryTriggerInteraction.Ignore);

        float nearestDistance = desiredDistance;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _collisionHits[i];
            if (!hit.collider || _selfColliders.Contains(hit.collider)) continue;
            nearestDistance = Mathf.Min(nearestDistance, hit.distance - _collisionPadding);
        }

        return Mathf.Clamp(nearestDistance, Mathf.Min(_minimumDistance, desiredDistance), desiredDistance);
    }

    private void CacheSelfColliders()
    {
        _selfColliders.Clear();
        Transform owner = _target ? _target : transform.root;
        Collider[] colliders = owner.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++) _selfColliders.Add(colliders[i]);
    }

    private void OnValidate()
    {
        _distance = Mathf.Max(0.01f, _distance);
        _collisionRadius = Mathf.Max(0.01f, _collisionRadius);
        _collisionPadding = Mathf.Max(0f, _collisionPadding);
        _minimumDistance = Mathf.Max(0.01f, _minimumDistance);
        _compressionSpeed = Mathf.Max(0.01f, _compressionSpeed);
        _restoreSpeed = Mathf.Max(0.01f, _restoreSpeed);
        _zoomStep = Mathf.Max(0.01f, _zoomStep);
        _zoomSmoothTime = Mathf.Max(0.01f, _zoomSmoothTime);
        _firstPersonDistance = Mathf.Max(0.01f, _firstPersonDistance);
        _observationZoomSmoothTime = Mathf.Max(0.01f, _observationZoomSmoothTime);
    }

    private void Receive(PlayerInputCommand command)
    {
        if (command.Action == GJInputAction.Look)
        {
            _lookInput = CameraControlAuthority.IsControlled ? Vector2.zero : command.Value;
        }
        else if (command.Action == GJInputAction.CycleWeapon && command.Phase == PlayerInputPhase.Performed)
        {
            AdjustDistance(command.Value.y);
        }
        else if (command.Action == GJInputAction.Aim)
        {
            if (command.Phase == PlayerInputPhase.Started)
            {
                _observationZoomRequested = !_isFirstPerson && _inputCtrl &&
                    !_inputCtrl.IsGameplayInputBlocked && !CameraControlAuthority.IsControlled;
            }
            else if (command.Phase == PlayerInputPhase.Canceled)
            {
                _observationZoomRequested = false;
            }
        }
    }
}
