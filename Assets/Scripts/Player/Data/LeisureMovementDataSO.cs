using UnityEngine;

[CreateAssetMenu(fileName = "LeisureMovementData", menuName = "GunDemo/Player/Leisure Movement Data")]
public sealed class LeisureMovementDataSO : ScriptableObject
{
    [Header("移动")]
    [SerializeField, Min(0f)] private float _walkSpeed = 2.4f;
    [SerializeField, Min(0f)] private float _runSpeed = 4.8f;
    [SerializeField, Min(0f)] private float _acceleration = 22f;
    [SerializeField, Min(0f)] private float _deceleration = 28f;
    [SerializeField] private float _gravity = -25f;
    [SerializeField] private float _groundedForce = -2f;
    [SerializeField, Min(0f)] private float _turnSpeed = 540f;
    [SerializeField, Min(0.01f)] private float _turnSmoothTime = 0.16f;
    [SerializeField, Min(0f)] private float _animatorDampTime = 0.12f;

    public float WalkSpeed => _walkSpeed;
    public float RunSpeed => _runSpeed;
    public float Acceleration => _acceleration;
    public float Deceleration => _deceleration;
    public float Gravity => _gravity;
    public float GroundedForce => _groundedForce;
    public float TurnSpeed => _turnSpeed;
    public float TurnSmoothTime => _turnSmoothTime;
    public float AnimatorDampTime => _animatorDampTime;
}
