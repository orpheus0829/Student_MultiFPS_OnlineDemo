using System;
using UnityEngine;

[Serializable]
public sealed class PlayerAnimationSimulationState
{
    [Serializable]
    public sealed class View
    {
        public AnimatorSimulationState Character;
        public AnimatorSimulationState Weapon;
        public Vector3 LocalPosition;
        public Quaternion LocalRotation;
        public Vector3 LocalScale;
        public Vector3 RestLocalPosition;
        public bool HasWeaponRoot;
        public Vector3 WeaponRootPosition;
        public Quaternion WeaponRootRotation;
        public Vector3 WeaponRootScale;
        public float UpperBodyWeaponWeight;
        public bool IsUpperBodyWeaponActionActive;
        public bool IsFullBodyMotion;
        public bool UsesProceduralAutomaticFirePose;
        public bool IsInspectActionActive;
        public WeaponActionType UpperBodyActionType;
        public AnimatorCullingMode CullingModeBeforePunch;
        public float AnimatorSpeedBeforePunch;
        public bool HasPunchCullingOverride;
        public bool HasPunchSpeedOverride;
        public bool WasCrouching;
        public bool IsBombCarryActive;
        public bool IsBombPlanting;
        public bool RestoreStandingPoseAfterPlant;
    }

    [Serializable]
    public sealed class GripState
    {
        public bool HasBodyBinding;
        public bool HasGripTarget;
        public bool ResumeFromAnimationTakeover;
        public bool NeedsNeutralGripCalibration;
        public bool HasRightHandNeutralRotation;
        public bool HasCachedFingerRotations;
        public int FirePoseThroughFrame;
        public Quaternion HandFrame;
        public Vector3 GripLocalPosition;
        public Quaternion GripLocalRotation;
        public ThirdPersonGripTargetSource GripSource;
        public Quaternion[] RightGripNeutralRotations = Array.Empty<Quaternion>();
        public Quaternion[] FingerNeutralRotations = Array.Empty<Quaternion>();
        public Quaternion[] FingerRotations = Array.Empty<Quaternion>();
        public Quaternion[] FingerFireRotations = Array.Empty<Quaternion>();
    }

    public View FirstPerson;
    public View ThirdPerson;
    public GripState Grip;
    public float UpperBodyPitch;
    public float UpperBodyPitchWeight;
    public float PresentationUpperBodyPitch;
}

