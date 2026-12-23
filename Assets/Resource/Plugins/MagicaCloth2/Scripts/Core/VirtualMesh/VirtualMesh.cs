// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Text;
using Unity.Collections;
using Unity.Mathematics;

namespace MagicaCloth2
{
    public partial class VirtualMesh : IDisposable, IValid
    {

        public string name = string.Empty;

        public ResultCode result = new ResultCode();

        public bool isManaged;

        public enum MeshType
        {
            NormalMesh = 0,

            NormalBoneMesh = 1,

            ProxyMesh = 2,

            ProxyBoneMesh = 3,

            Mapping = 4,
        }
        public MeshType meshType = MeshType.NormalMesh;

        public bool isBoneCloth = false;

        public ExSimpleNativeArray<int> referenceIndices = new ExSimpleNativeArray<int>();

        public ExSimpleNativeArray<VertexAttribute> attributes = new ExSimpleNativeArray<VertexAttribute>();

        public ExSimpleNativeArray<float3> localPositions = new ExSimpleNativeArray<float3>();
        public ExSimpleNativeArray<float3> localNormals = new ExSimpleNativeArray<float3>();
        public ExSimpleNativeArray<float3> localTangents = new ExSimpleNativeArray<float3>();

        public ExSimpleNativeArray<float2> uv = new ExSimpleNativeArray<float2>();
        public ExSimpleNativeArray<VirtualMeshBoneWeight> boneWeights = new ExSimpleNativeArray<VirtualMeshBoneWeight>();

        public ExSimpleNativeArray<int3> triangles = new ExSimpleNativeArray<int3>();
        public ExSimpleNativeArray<int2> lines = new ExSimpleNativeArray<int2>();

        public int centerTransformIndex = -1;

        public float4x4 initLocalToWorld;
        public float4x4 initWorldToLocal;
        public quaternion initRotation;
        public quaternion initInverseRotation;
        public float3 initScale;

        public float InitCalcScale => initScale.x;

        public int skinRootIndex = -1;

        public ExSimpleNativeArray<int> skinBoneTransformIndices = new ExSimpleNativeArray<int>();
        public ExSimpleNativeArray<float4x4> skinBoneBindPoses = new ExSimpleNativeArray<float4x4>();

        public TransformData transformData;

        public NativeReference<AABB> boundingBox;

        public NativeReference<float> averageVertexDistance;

        public NativeReference<float> maxVertexDistance;

        public bool IsSuccess => result.IsSuccess();
        public bool IsError => result.IsError();
        public bool IsProcess => result.IsProcess();
        public int VertexCount => localPositions.Count;
        public int TriangleCount => triangles.Count;
        public int LineCount => lines.Count;
        public int SkinBoneCount => skinBoneTransformIndices.Count;
        public int TransformCount => transformData?.Count ?? 0;
        public bool IsProxy => meshType == MeshType.ProxyMesh || meshType == MeshType.ProxyBoneMesh;
        public bool IsMapping => meshType == MeshType.Mapping;

        public DataChunk mergeChunk;

        public NativeArray<int> joinIndices;

        public NativeArray<FixedList32Bytes<uint>> vertexToTriangles;

        public NativeArray<uint> vertexToVertexIndexArray;
        public NativeArray<ushort> vertexToVertexDataArray;

        public NativeArray<int2> edges;

        public const byte EdgeFlag_Cut = 0x1;
        public NativeArray<ExBitFlag8> edgeFlags;

        public NativeParallelMultiHashMap<int2, ushort> edgeToTriangles;

        public NativeArray<float3> vertexBindPosePositions;
        public NativeArray<quaternion> vertexBindPoseRotations;

        public NativeArray<quaternion> vertexToTransformRotations;


        public NativeArray<float> vertexDepths;

        public NativeArray<int> vertexRootIndices;

        public NativeArray<int> vertexParentIndices;

        public NativeArray<uint> vertexChildIndexArray;
        public NativeArray<ushort> vertexChildDataArray;

        public NativeArray<float3> vertexLocalPositions;

        public NativeArray<quaternion> vertexLocalRotations;

        public NativeArray<quaternion> normalAdjustmentRotations;

#if false
        public enum NormalCalcMode
        {
            Auto = 0,
            X_Axis = 1,
            Y_Axis = 2,
            Z_Axis = 3,
            Point_Outside = 4,
            Point_Inside = 5,
        }

#endif


        public const byte BaseLineFlag_IncludeLine = 0x01;
        public NativeArray<ExBitFlag8> baseLineFlags;

        public NativeArray<ushort> baseLineStartDataIndices;

        public NativeArray<ushort> baseLineDataCounts;

        public NativeArray<ushort> baseLineData;

        public int[] customSkinningBoneIndices;

        public ushort[] centerFixedList;

        public NativeReference<float3> localCenterPosition;

        public int BaseLineCount => baseLineStartDataIndices.IsCreated ? baseLineStartDataIndices.Length : 0;
        public int EdgeCount => edges.IsCreated ? edges.Length : 0;
        public int CustomSkinningBoneCount => customSkinningBoneIndices?.Length ?? 0;
        public int CenterFixedPointCount => centerFixedList?.Length ?? 0;
        public int NormalAdjustmentRotationCount => normalAdjustmentRotations.IsCreated ? normalAdjustmentRotations.Length : 0;

        public VirtualMesh mappingProxyMesh;

        public float3 centerWorldPosition;
        public quaternion centerWorldRotation;
        public float3 centerWorldScale;

        public float4x4 toProxyMatrix;
        public quaternion toProxyRotation;

        public int mappingId;

        public VirtualMesh() { }

        public VirtualMesh(bool initialize)
        {
            if (initialize)
            {
                transformData = new TransformData(100);

                averageVertexDistance = new NativeReference<float>(0.0f, Allocator.Persistent);
                maxVertexDistance = new NativeReference<float>(0.0f, Allocator.Persistent);

                result.SetProcess();
            }
        }

        public VirtualMesh(string name) : this(true)
        {
            this.name = name;
        }

        public void Dispose()
        {
            if (isManaged)
                return;

            result.Clear();
            referenceIndices.Dispose();
            attributes.Dispose();
            localPositions.Dispose();
            localNormals.Dispose();
            localTangents.Dispose();
            uv.Dispose();
            boneWeights.Dispose();
            triangles.Dispose();
            lines.Dispose();
            skinBoneTransformIndices.Dispose();
            skinBoneBindPoses.Dispose();

            if (joinIndices.IsCreated)
                joinIndices.Dispose();

            if (vertexToTriangles.IsCreated)
                vertexToTriangles.Dispose();
            if (vertexToVertexIndexArray.IsCreated)
                vertexToVertexIndexArray.Dispose();
            if (vertexToVertexDataArray.IsCreated)
                vertexToVertexDataArray.Dispose();
            if (edges.IsCreated)
                edges.Dispose();
            if (edgeFlags.IsCreated)
                edgeFlags.Dispose();
            if (edgeToTriangles.IsCreated)
                edgeToTriangles.Dispose();
            if (vertexBindPosePositions.IsCreated)
                vertexBindPosePositions.Dispose();
            if (vertexBindPoseRotations.IsCreated)
                vertexBindPoseRotations.Dispose();
            if (vertexToTransformRotations.IsCreated)
                vertexToTransformRotations.Dispose();
            if (vertexRootIndices.IsCreated)
                vertexRootIndices.Dispose();
            if (vertexParentIndices.IsCreated)
                vertexParentIndices.Dispose();
            if (vertexChildIndexArray.IsCreated)
                vertexChildIndexArray.Dispose();
            if (vertexChildDataArray.IsCreated)
                vertexChildDataArray.Dispose();
            if (baseLineFlags.IsCreated)
                baseLineFlags.Dispose();
            if (baseLineStartDataIndices.IsCreated)
                baseLineStartDataIndices.Dispose();
            if (baseLineDataCounts.IsCreated)
                baseLineDataCounts.Dispose();
            if (baseLineData.IsCreated)
                baseLineData.Dispose();
            if (localCenterPosition.IsCreated)
                localCenterPosition.Dispose();
            if (vertexLocalPositions.IsCreated)
                vertexLocalPositions.Dispose();
            if (vertexLocalRotations.IsCreated)
                vertexLocalRotations.Dispose();
            if (normalAdjustmentRotations.IsCreated)
                normalAdjustmentRotations.Dispose();
            if (vertexDepths.IsCreated)
                vertexDepths.Dispose();
            if (boundingBox.IsCreated)
                boundingBox.Dispose();
            if (averageVertexDistance.IsCreated)
                averageVertexDistance.Dispose();
            if (maxVertexDistance.IsCreated)
                maxVertexDistance.Dispose();

            transformData?.Dispose();
        }

        public void SetName(string newName)
        {
            name = newName;
        }

        public bool IsValid()
        {
            if (transformData == null)
                return false;

            if (centerTransformIndex >= 0 && transformData.IsEmpty == false && transformData.GetTransformFromIndex(centerTransformIndex) == null)
                return false;

            return true;
        }

        public override string ToString()
        {
            StringBuilder sb = new StringBuilder();

            sb.AppendLine($"===== {name} =====");
            sb.AppendLine($"Result:{result.GetResultString()}");
            sb.AppendLine($"Type:{meshType}");
            sb.AppendLine($"Vertex:{VertexCount}");
            sb.AppendLine($"Line:{LineCount}");
            sb.AppendLine($"Triangle:{TriangleCount}");
            sb.AppendLine($"Edge:{EdgeCount}");
            sb.AppendLine($"SkinBone:{SkinBoneCount}");
            sb.AppendLine($"Transform:{TransformCount}");
            if (averageVertexDistance.IsCreated)
                sb.AppendLine($"avgDist:{averageVertexDistance.Value}");
            if (maxVertexDistance.IsCreated)
                sb.AppendLine($"maxDist:{maxVertexDistance.Value}");
            if (boundingBox.IsCreated)
                sb.AppendLine($"AABB:{boundingBox.Value}");
            sb.AppendLine();

            sb.AppendLine($"<<< Proxy >>>");
            sb.AppendLine($"BaseLine:{BaseLineCount}");
            sb.AppendLine($"EdgeCount:{EdgeCount}");
            int edgeToTrianglesCnt = edgeToTriangles.IsCreated ? edgeToTriangles.Count() : 0;
            sb.AppendLine($"edgeToTriangles:{edgeToTrianglesCnt}");
            sb.AppendLine($"CustomSkinningBoneCount:{CustomSkinningBoneCount}");
            sb.AppendLine($"CenterFixedPointCount:{CenterFixedPointCount}");
            sb.AppendLine($"NormalAdjustmentRotationCount:{NormalAdjustmentRotationCount}");
            sb.AppendLine();

            sb.AppendLine($"<<< Mapping >>>");
            sb.AppendLine($"centerWorldPosition:{centerWorldPosition}");
            sb.AppendLine();

            sb.AppendLine(transformData?.ToString() ?? "(none)");
            sb.AppendLine();

            return sb.ToString();
        }
    }
}
