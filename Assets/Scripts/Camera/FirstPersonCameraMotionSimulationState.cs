using System;
using UnityEngine;

[Serializable]
public sealed class FirstPersonCameraMotionSimulationState
{
    public Vector3 ViewOffset;
    public Vector3 CurrentPositionOffset;
    public Vector3 CurrentRotationOffset;
    public Vector3 BobPositionOffset;
    public Vector3 BobRotationOffset;
    public Vector3 ImpulseStartPosition;
    public Vector3 ImpulseStartRotation;
    public Vector3 ImpulsePosition;
    public Vector3 ImpulseRotation;
    public Vector3 ImpulseTargetPosition;
    public Vector3 ImpulseTargetRotation;
    public Vector2 MoveInput;
    public bool IsGrounded;
    public bool IsSprinting;
    public bool IsReturning;
    public bool HasImpulse;
    public float BobPhase;
    public float BobWeight;
    public float ImpulseElapsed;
    public float KickDuration;
    public float ReturnDuration;
    public float PendingFireDelay;
    public float PendingFireKickDuration;
    public float PendingFireReturnDuration;
    public Vector3 PendingFirePosition;
    public Vector3 PendingFireRotation;
    public bool HasPendingFire;
    public bool HasWeaponAction;
    public Vector3 WeaponActionPositionOffset;
    public Vector3 WeaponActionRotationOffset;
    public Vector3 MotionLocalPosition;
    public Quaternion MotionLocalRotation;
}
