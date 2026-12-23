// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using Unity.Mathematics;

namespace MagicaCloth2
{
    public static partial class Define
    {
        public static class System
        {
            public const string DefineSymbol = "MAGICACLOTH2";

            public const int LatestPreBuildVersion = 2;

            public const float Epsilon = 1e-8f;

            public const int MaxRendererCount = 31;

            public const float MinimumGridSize = 0.00001f;

            public const int MaximumTeamCount = 4096;

            public const int DefaultSimulationFrequency = 90;

            public const int SimulationFrequency_Low = 30;

            public const int SimulationFrequency_Hi = 150;

            public const int DefaultMaxSimulationCountPerFrame = 3;

            public const int MaxSimulationCountPerFrame_Low = 1;

            public const int MaxSimulationCountPerFrame_Hi = 5;

            public const float SameSurfaceAngle = 80.0f;

            public const float MaxDistanceRatioFutuerPrediction = 1.3f;

            public const int SplitProxyMeshVertexCount = 300;

            public const bool ReductionEnable = true;

            public const float ReductionSameDistance = 0.001f;

            public const bool ReductionDontMakeLine = true;

            public const float ReductionJoinPositionAdjustment = 1.0f;

            public const int ReductionMaxStep = 100;

            public const int MaxProxyMeshVertexCount = 32767;

            public const int MaxProxyMeshEdgeCount = 32767;

            public const int MaxProxyMeshTriangleCount = 32767;

            public const float ProxyMeshTrianglePairAngle = 20.0f;

            public const float ProxyMeshBoneClothTriangleAngle = 120.0f;

            public const float FrictionMass = 3.0f;

            public const float DepthMass = 5.0f;

            public const float FrictionDampingRate = 0.6f;

            public const float PositionAverageExponent = 0.5f;

            public const float MaxRealVelocity = 0.5f;


            public const float TetherCompressionStiffness = 1.0f;

            public const float TetherStretchStiffness = 1.0f;

            public const float TetherStretchLimit = 0.03f;

            public const float TetherStiffnessWidth = 0.3f;

            public const float TetherCompressionVelocityAttenuation = 0.7f;

            public const float TetherStretchVelocityAttenuation = 0.7f;

            public const float DistanceVelocityAttenuation = 0.3f;

            public const float DistanceVerticalStiffness = 1.0f;

            public const float DistanceHorizontalStiffness = 0.5f;

            public const float TriangleBendingMaxAngle = 120.0f;

            public const float VolumeMinAngle = 90.0f;

            public const float MaxAngleLimit = 179.0f;

            public const int AngleLimitIteration = 3;

            public const float AngleLimitAttenuation = 0.9f;

            public const float MaxMovementSpeedLimit = 10.0f;

            public const float MaxRotationSpeedLimit = 1440.0f;

            public const float MaxParticleSpeedLimit = 10.0f;

            public const int ExpandedColliderCount = 8;

            public const float ColliderCollisionDynamicFrictionRatio = 1.0f;

            public const float ColliderCollisionStaticFrictionRatio = 1.0f;


            public const float CustomSkinningAngularAttenuation = 1.0f;

            public const float CustomSkinningDistanceReduction = 0.6f;

            public const float CustomSkinningDistancePow = 2.0f;

            public const int SelfCollisionSolverIteration = 4;

            public const int SelfCollisionIgnoreGrid = 1000000;

            public const int SelfCollisionIntersectDiv = 2;

            public const float SelfCollisionFixedMass = 100.0f;

            public const float SelfCollisionFrictionMass = 10.0f;

            public const float SelfCollisionClothMass = 50.0f;

            public const float SelfCollisionSCR = 2.0f;

            public static readonly float SelfCollisionPointTriangleAngleCos = math.cos(math.radians(60.0f));

            public const float SelfCollisionThicknessMin = 0.001f;

            public const float SelfCollisionThicknessMax = 0.05f;

            public const float WindMaxTime = 10000.0f;

            public const float WindBaseSpeed = 7.5f;

            public const float BoneSpringDistanceStiffness = 0.5f;

            public const float BoneSpringTetherCompressionLimit = 0.8f;

            public const float BoneSpringCollisionFriction = 0.5f;

            public const float DistanceCullingMaxLength = 100.0f;
        }
    }
}
