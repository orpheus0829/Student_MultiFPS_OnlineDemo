// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    [System.Serializable]
    public partial class ClothSerializeData
    {
        public ClothProcess.ClothType clothType = ClothProcess.ClothType.MeshCloth;

        public List<Renderer> sourceRenderers = new List<Renderer>();

        public ClothMeshWriteMode meshWriteMode = ClothMeshWriteMode.PositionAndNormal;

        public enum PaintMode
        {
            Manual = 0,

            [InspectorName("Texture Fixed(RD) Move(GR) Ignore(BK)")]
            Texture_Fixed_Move = 1,

            [InspectorName("Texture Fixed(RD) Move(GR) Limit(BL) Ignore(BK)")]
            Texture_Fixed_Move_Limit = 2,
        }

        public PaintMode paintMode = PaintMode.Manual;

        public List<Texture2D> paintMaps = new List<Texture2D>();

        [Range(0, 7)]
        public int paintMapUvChannel = 0;

        public List<Transform> rootBones = new List<Transform>();

        public RenderSetupData.BoneConnectionMode connectionMode = RenderSetupData.BoneConnectionMode.Line;

        [Range(0.0f, 1.0f)]
        public float rotationalInterpolation = 0.5f;

        [Range(0.0f, 1.0f)]
        public float rootRotation = 0.5f;

        public ClothUpdateMode updateMode = ClothUpdateMode.AnimatorLinkage;

        [Range(0.0f, 1.0f)]
        public float animationPoseRatio = 0.0f;

        public ReductionSettings reductionSetting = new ReductionSettings();

        public CustomSkinningSettings customSkinningSetting = new CustomSkinningSettings();

        public NormalAlignmentSettings normalAlignmentSetting = new NormalAlignmentSettings();

        public CullingSettings cullingSettings = new CullingSettings();

        public ClothNormalAxis normalAxis = ClothNormalAxis.Up;

        [Range(0.0f, 10.0f)]
        public float gravity = 5.0f;

        public float3 gravityDirection = new float3(0, -1, 0);

        [Range(0.0f, 1.0f)]
        public float gravityFalloff = 0.0f;

        [Range(0.0f, 1.0f)]
        public float stablizationTimeAfterReset = 0.1f;

        [Range(0.0f, 1.0f)]
        public float blendWeight = 1.0f;

        public CurveSerializeData damping = new CurveSerializeData(0.05f);

        public CurveSerializeData radius = new CurveSerializeData(0.02f);

        public InertiaConstraint.SerializeData inertiaConstraint = new InertiaConstraint.SerializeData();

        public TetherConstraint.SerializeData tetherConstraint = new TetherConstraint.SerializeData();

        public DistanceConstraint.SerializeData distanceConstraint = new DistanceConstraint.SerializeData();

        public TriangleBendingConstraint.SerializeData triangleBendingConstraint = new TriangleBendingConstraint.SerializeData();

        public AngleConstraint.RestorationSerializeData angleRestorationConstraint = new AngleConstraint.RestorationSerializeData();

        public AngleConstraint.LimitSerializeData angleLimitConstraint = new AngleConstraint.LimitSerializeData();

        public MotionConstraint.SerializeData motionConstraint = new MotionConstraint.SerializeData();

        public ColliderCollisionConstraint.SerializeData colliderCollisionConstraint = new ColliderCollisionConstraint.SerializeData();

        public SelfCollisionConstraint.SerializeData selfCollisionConstraint = new SelfCollisionConstraint.SerializeData();

        public WindSettings wind = new WindSettings();

        public SpringConstraint.SerializeData springConstraint = new SpringConstraint.SerializeData();
    }
}
