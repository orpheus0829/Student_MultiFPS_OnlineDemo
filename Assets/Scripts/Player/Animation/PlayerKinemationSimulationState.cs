using System;
using UnityEngine;
using KINEMATION.KAnimationCore.Runtime.Core;
using KINEMATION.FPSAnimationPack.Scripts.Player;
using KINEMATION.ProceduralRecoilAnimationSystem.Runtime;

[Serializable]
public sealed class PlayerKinemationSimulationState
{
    public Vector3 RestLocalPosition;
    public Quaternion RestLocalRotation;
    public KTransform LocalCameraPoint;
    public float SmoothGait;
    public float SprintLayerWeight;
    public bool SprintActionOverrides;
    public Vector3 LaggedCameraPosition;
    public Vector3 LaggedCameraRotation;
    public float HolsterWeight;
    public bool EquipImpactPlayed;
    public bool ShowWeaponNextFrame;
    public int ShowWeaponFrame;
    public bool IsRecoilActive;
    public bool RightHandLockRequested;
    public float RightHandLockWeight;
    public KTransform NeutralWeaponRelativeRightHandPose;
    public float CurrentIkWeight;
    public bool AkReloadRightArmSmoothingActive;
    public Vector3[] AkReloadSmoothedRightArmPositions;
    public Quaternion[] AkReloadSmoothedRightArmRotations;
    public Vector3 AnimatorLocalPosition;
    public Quaternion AnimatorLocalRotation;
    public FPSProceduralSimulationState Procedural;
    public RecoilAnimationSimulationState Recoil;
}

