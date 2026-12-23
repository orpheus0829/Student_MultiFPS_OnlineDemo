using System;
using UnityEngine;

[Serializable]
public sealed class FirstPersonCameraSimulationState
{
    public Vector2 LookInput;
    public float Yaw;
    public float Pitch;
    public Vector3 PivotPosition;
    public Quaternion PivotRotation;
    public Vector3 ThirdPersonOffset;
    public bool IsThirdPerson;
    public bool IsExternallyControlled;
    public bool WasControlled;
    public bool ForcedPitchActive;
    public bool ForcedPitchReturning;
    public float ForcedPitchTarget;
    public float PitchBeforeForced;
    public float ForcedPitchSpeed;
    public float ForcedHeightDrop;
    public float ForcedHeightSpeed;
    public bool ForcedHeightActive;
}
