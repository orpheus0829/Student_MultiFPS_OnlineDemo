using UnityEngine;
using System.Collections.Generic;

[RequireComponent(typeof(CharacterController))]
public sealed class LobbyPlayerMoveCtrl : MonoBehaviour
{
    [SerializeField] private LobbyPlayerInputCtrl _inputCtrl;
    [SerializeField] private CharacterController _characterController;
    [SerializeField] private LeisureMovementDataSO _movementData;
    private Vector2 _moveInput;
    private Vector3 _velocity;
    private Vector3 _cameraForward = Vector3.forward;
    private bool _sprintHeld;
    private float _turnVelocity;
    private readonly HashSet<object> _lockOwners = new HashSet<object>();

    public Vector2 MoveInput => _moveInput;
    public Vector3 LocalVelocity => transform.InverseTransformDirection(_velocity);
    public float Speed => new Vector2(_velocity.x, _velocity.z).magnitude;
    public bool IsSprinting => _sprintHeld && _moveInput.sqrMagnitude > 0.01f;
    public bool IsGrounded => _characterController && _characterController.isGrounded;
    public Vector3 CameraForward => _cameraForward;

    private void Awake()
    {
        if (!_characterController) TryGetComponent(out _characterController);
        if (!_inputCtrl) TryGetComponent(out _inputCtrl);
    }

    private void OnEnable()
    {
        if (_inputCtrl) _inputCtrl.CommandIssued += Receive;
    }

    private void OnDisable()
    {
        if (_inputCtrl) _inputCtrl.CommandIssued -= Receive;
        _moveInput = Vector2.zero;
        _sprintHeld = false;
        _turnVelocity = 0f;
    }

    private void Update()
    {
        if (!_movementData || !_characterController) return;
        if (_lockOwners.Count > 0)
        {
            _moveInput = Vector2.zero;
            _sprintHeld = false;
            _velocity = Vector3.zero;
            _turnVelocity = 0f;
            return;
        }
        Vector3 forward = Vector3.ProjectOnPlane(_cameraForward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 desired = (right * _moveInput.x + forward * _moveInput.y);
        if (desired.sqrMagnitude > 1f) desired.Normalize();
        float maxSpeed = IsSprinting ? _movementData.RunSpeed : _movementData.WalkSpeed;
        Vector3 target = desired * maxSpeed;
        float rate = desired.sqrMagnitude > 0.001f ? _movementData.Acceleration : _movementData.Deceleration;
        _velocity.x = Mathf.MoveTowards(_velocity.x, target.x, rate * Time.deltaTime);
        _velocity.z = Mathf.MoveTowards(_velocity.z, target.z, rate * Time.deltaTime);
        if (_characterController.isGrounded && _velocity.y < 0f) _velocity.y = _movementData.GroundedForce;
        _velocity.y += _movementData.Gravity * Time.deltaTime;
        _characterController.Move(_velocity * Time.deltaTime);
        if (desired.sqrMagnitude > 0.001f)
        {
            float targetYaw = Mathf.Atan2(desired.x, desired.z) * Mathf.Rad2Deg;
            float currentYaw = transform.eulerAngles.y;
            float smoothedYaw = Mathf.SmoothDampAngle(
                currentYaw,
                targetYaw,
                ref _turnVelocity,
                _movementData.TurnSmoothTime,
                _movementData.TurnSpeed,
                Time.deltaTime);
            transform.rotation = Quaternion.Euler(0f, smoothedYaw, 0f);
        }
    }

    public void SetExternalLock(object owner, bool locked)
    {
        if (owner == null)
        {
            return;
        }
        if (locked)
        {
            _lockOwners.Add(owner);
            _moveInput = Vector2.zero;
            _sprintHeld = false;
            _velocity = Vector3.zero;
            _turnVelocity = 0f;
        }
        else
        {
            _lockOwners.Remove(owner);
        }
    }

    public void SetCameraForward(Vector3 forward)
    {
        _cameraForward = forward;
    }

    private void Receive(PlayerInputCommand command)
    {
        if (command.Action == GJInputAction.Move) _moveInput = Vector2.ClampMagnitude(command.Value, 1f);
        else if (command.Action == GJInputAction.Sprint) _sprintHeld = command.Phase != PlayerInputPhase.Canceled;
    }
}
