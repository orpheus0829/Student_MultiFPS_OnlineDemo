using System;
using UnityEngine;
using KINEMATION.KAnimationCore.Runtime.Core;

namespace KINEMATION.ProceduralRecoilAnimationSystem.Runtime
{
    [Serializable]
    public sealed class RecoilAnimationSimulationState
    {
        public bool IsAiming;
        public FireMode FireMode;
        public Quaternion OutRot;
        public Vector3 OutLoc;
        public float FireRate;
        public int StateIndex;
        public Vector3 TargetRot;
        public Vector3 TargetLoc;
        public VectorCurve TempRotCurve;
        public VectorCurve TempLocCurve;
        public Vector3 StartValRot;
        public Vector3 StartValLoc;
        public StartRest CanRestRot;
        public StartRest CanRestLoc;
        public Vector3 RawRotOut;
        public Vector3 RawLocOut;
        public Vector3 SmoothRotOut;
        public Vector3 SmoothLocOut;
        public Vector2 NoiseTarget;
        public Vector2 NoiseOut;
        public float PushTarget;
        public float PushOut;
        public float LastFrameTime;
        public float PlayBack;
        public float LastTimeShot;
        public bool IsPlaying;
        public bool IsLooping;
        public bool EnableSmoothing;
        public Vector2 PitchSway;
        public Vector2 YawSway;
        public Vector2 PitchProgress;
        public Vector2 UpProgress;
        public Vector2 DeltaInput;
        public Vector2 Compensation;
        public Vector2 TargetRecoil;
        public Vector2 Recoil;
        public Vector2 CachedRecoil;
        public Vector2 RecoilDelta;
        public bool IsFiring;
    }
}

