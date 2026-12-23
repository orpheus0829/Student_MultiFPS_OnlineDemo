// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp

namespace MagicaCloth2
{
    public static partial class Define
    {
        public enum Result
        {
            None = 0,

            Empty = 1,

            Success = 2,
            Cancel = 3,
            Process = 4,


            Warning = 10000,

            RenderMesh_UnknownWarning = 10100,
            RenderMesh_VertexWeightIs5BonesOrMore,

            Init_NonUniformScale = 10200,

            Error = 20000,

            SerializeData_InvalidData = 20050,
            SerializeData_Over31Renderers,
            SerializeData_DuplicateRootBone,
            SerializeData_DuplicateRenderer,

            Init_InvalidData = 20100,
            Init_InvalidPaintMap,
            Init_PaintMapNotReadable,
            Init_ScaleIsZero,
            Init_NegativeScale,

            RenderSetup_Exception = 20200,
            RenderSetup_UnknownError,
            RenderSetup_InvalidSource,
            RenderSetup_NoMeshOnRenderer,
            RenderSetup_InvalidType,
            RenderSetup_Unreadable,
            RenderSetup_Over65535vertices,

            VirtualMesh_UnknownError = 20300,
            VirtualMesh_InvalidSetup,
            VirtualMesh_InvalidRenderData,
            VirtualMesh_ImportError,
            VirtualMesh_SelectionException,
            VirtualMesh_SelectionUnknownError,
            VirtualMesh_InvalidSelection,

            CreateCloth_Exception = 20400,
            CreateCloth_UnknownError,
            CreateCloth_InvalidCloth,
            CreateCloth_InvalidSerializeData,
            CreateCloth_InvalidSetupList,
            CreateCloth_NoRenderer,
            CreateCloth_InvalidPaintMap,
            CreateCloth_PaintMapNotReadable,
            CreateCloth_PaintMapCountMismatch,
            CreateCloth_CanNotStart,
            CreateCloth_VertexAttributeListCountMismatch,
            CreateCloth_VertexAttributeListIsNull,
            CreateCloth_VertexAttributeListDataMismatch,
            CreateCloth_InvalidVertexAttributeData,

            Reduction_Exception = 20500,
            Reduction_UnknownError,
            Reduction_InitError,
            Reduction_SameDistanceException,
            Reduction_SimpleDistanceException,
            Reduction_ShapeDistanceException,
            Reduction_MaxSideLengthZero,
            Reduction_OrganizationError,
            Reduction_StoreVirtualMeshError,
            Reduction_CalcAverageException,

            Optimize_Exception = 20600,

            ProxyMesh_Exception = 20700,
            ProxyMesh_UnknownError,
            ProxyMesh_ApplySelectionError,
            ProxyMesh_ConvertError,
            ProxyMesh_Over32767Vertices,
            ProxyMesh_Over32767Edges,
            ProxyMesh_Over32767Triangles,

            MappingMesh_Exception = 20800,
            MappingMesh_UnknownError,
            MappingMesh_ProxyError,

            ClothInit_Exception = 22000,
            ClothInit_FailedAddRenderer,

            ClothProcess_Exception = 22100,
            ClothProcess_UnknownError,
            ClothProcess_Invalid,
            ClothProcess_InvalidRenderHandleList,
            ClothProcess_GenerateSelectionError,
            ClothProcess_OverflowTeamCount4096,

            Constraint_Exception = 22200,
            Constraint_UnknownError,
            Constraint_CreateDistanceException,
            Constraint_CreateTriangleBendingException,
            Constraint_CreateInertiaException,
            Constraint_CreateSelfCollisionException,

            MagicaMesh_UnknownError = 22500,
            MagicaMesh_Invalid,
            MagicaMesh_InvalidRenderer,
            MagicaMesh_InvalidMeshFilter,

            PreBuildData_UnknownError = 22600,
            PreBuildData_MagicaClothException,
            PreBuildData_VirtualMeshDeserializationException,
            PreBuildData_VerificationResult,
            PreBuildData_VersionMismatch,
            PreBuildData_InvalidClothData,
            PreBuildData_Empty,
            PreBuildData_InvalidScale,

            PreBuild_UnknownError = 22700,
            PreBuild_Exception,
            PreBuild_InvalidPreBuildData,
            PreBuild_InvalidRenderSetupData,
            PreBuild_SetupDeserializationError,

            Deserialization_UnknownError = 22800,
            Deserialization_Exception,

            InitSerializeData_UnknownError = 22900,
            InitSerializeData_InvalidHash,
            InitSerializeData_InvalidVersion,
            InitSerializeData_InvalidSetupData,
            InitSerializeData_ClothTypeMismatch,
            InitSerializeData_SetupCountMismatch,
            InitSerializeData_CustomSkinningBoneCountMismatch,
            InitSerializeData_MeshClothSetupValidationError,
            InitSerializeData_BoneClothSetupValidationError,
            InitSerializeData_BoneSpringSetupValidationError,
            InitSerializeData_DeserializationError,
            InitSerializeData_InvalidCloneMesh,
        }
    }
}
