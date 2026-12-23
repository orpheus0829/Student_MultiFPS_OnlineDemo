using System;
using UnityEngine;
using KINEMATION.KAnimationCore.Runtime.Core;

namespace KINEMATION.FPSAnimationPack.Scripts.Player
{
    [Serializable]
    public sealed class FPSProceduralSimulationState
    {
        public float IkWeight;
        public float RightArmIkWeight;
        public float AdsWeight;
        public KTransform AdditiveAdsPose;
        public KTransform DefaultRightHandPose;
        public KTransform LockedWeaponRelativeRightHandPose;
        public float RightHandLockWeight;
        public float RightHandWeight;
        public float TacSprintWeight;
        public float GrenadeWeight;
        public KTransform AimPoint;
        public KTransform Recoil;
        public float IkMotionPlayback;
        public KTransform IkMotion;
        public KTransform CachedIkMotion;
    }
}

