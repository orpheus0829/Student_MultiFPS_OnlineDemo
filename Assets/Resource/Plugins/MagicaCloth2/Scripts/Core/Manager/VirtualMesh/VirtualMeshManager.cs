// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Text;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public class VirtualMeshManager : IManager, IValid
    {
        public ExNativeArray<short> teamIds;

        public ExNativeArray<VertexAttribute> attributes;

        public ExNativeArray<FixedList32Bytes<uint>> vertexToTriangles;


        public ExNativeArray<float3> vertexBindPosePositions;
        public ExNativeArray<quaternion> vertexBindPoseRotations;

        public ExNativeArray<float> vertexDepths;

        public ExNativeArray<int> vertexRootIndices;

        public ExNativeArray<float3> vertexLocalPositions;

        public ExNativeArray<quaternion> vertexLocalRotations;

        public ExNativeArray<int> vertexParentIndices;

        public ExNativeArray<uint> vertexChildIndexArray;
        public ExNativeArray<ushort> vertexChildDataArray;

        public ExNativeArray<quaternion> normalAdjustmentRotations;


        public ExNativeArray<float2> uv;


        public int ProxyVertexCount => teamIds?.Count ?? 0;

        public ExNativeArray<short> triangleTeamIdArray;

        public ExNativeArray<int3> triangles;

        public ExNativeArray<float3> triangleNormals;

        public ExNativeArray<float3> triangleTangents;

        public int ProxyTriangleCount => triangles?.Count ?? 0;

        public ExNativeArray<short> edgeTeamIdArray;

        public ExNativeArray<int2> edges;

        public ExNativeArray<ExBitFlag8> edgeFlags;

        public int ProxyEdgeCount => edges?.Count ?? 0;

        public ExNativeArray<ExBitFlag8> baseLineFlags;

        public ExNativeArray<short> baseLineTeamIds;

        public ExNativeArray<ushort> baseLineStartDataIndices;

        public ExNativeArray<ushort> baseLineDataCounts;

        public ExNativeArray<ushort> baseLineData;

        public int ProxyBaseLineCount => baseLineFlags?.Count ?? 0;

        public ExNativeArray<float3> localPositions;
        public ExNativeArray<float3> localNormals;
        public ExNativeArray<float3> localTangents;
        public ExNativeArray<VirtualMeshBoneWeight> boneWeights;
        public ExNativeArray<int> skinBoneTransformIndices;
        public ExNativeArray<float4x4> skinBoneBindPoses;

        public int ProxyLocalPositionCount => localPositions?.Count ?? 0;

        public ExNativeArray<quaternion> vertexToTransformRotations;

        public ExNativeArray<float3> positions;
        public ExNativeArray<quaternion> rotations;

        public ExNativeArray<short> mappingIdArray;
        public ExNativeArray<int> mappingReferenceIndices;
        public ExNativeArray<VertexAttribute> mappingAttributes;
        public ExNativeArray<float3> mappingLocalPositins;
        public ExNativeArray<float3> mappingLocalNormals;
        public ExNativeArray<float3> mappingLocalTangents;
        public ExNativeArray<VirtualMeshBoneWeight> mappingBoneWeights;
#if MC2_DEBUG
        public ExNativeArray<float3> mappingPositions;
#endif

        public int MappingVertexCount => mappingIdArray?.Count ?? 0;

        bool isValid = false;

        public void Dispose()
        {
            isValid = false;

            teamIds?.Dispose();
            attributes?.Dispose();
            vertexToTriangles?.Dispose();
            vertexBindPosePositions?.Dispose();
            vertexBindPoseRotations?.Dispose();
            vertexDepths?.Dispose();
            vertexRootIndices?.Dispose();
            vertexLocalPositions?.Dispose();
            vertexLocalRotations?.Dispose();
            vertexParentIndices?.Dispose();
            vertexChildIndexArray?.Dispose();
            vertexChildDataArray?.Dispose();
            normalAdjustmentRotations?.Dispose();
            uv?.Dispose();
            teamIds = null;
            attributes = null;
            vertexToTriangles = null;
            vertexBindPosePositions = null;
            vertexBindPoseRotations = null;
            vertexDepths = null;
            vertexRootIndices = null;
            vertexLocalPositions = null;
            vertexLocalRotations = null;
            vertexParentIndices = null;
            vertexChildIndexArray = null;
            vertexChildDataArray = null;
            normalAdjustmentRotations = null;
            uv = null;

            triangleTeamIdArray?.Dispose();
            triangles?.Dispose();
            triangleNormals?.Dispose();
            triangleTangents?.Dispose();
            triangleTeamIdArray = null;
            triangles = null;
            triangleNormals = null;
            triangleTangents = null;

            edgeTeamIdArray?.Dispose();
            edges?.Dispose();
            edgeFlags?.Dispose();
            edgeTeamIdArray = null;
            edges = null;
            edgeFlags = null;

            positions?.Dispose();
            rotations?.Dispose();
            positions = null;
            rotations = null;

            baseLineFlags?.Dispose();
            baseLineTeamIds?.Dispose();
            baseLineStartDataIndices?.Dispose();
            baseLineDataCounts?.Dispose();
            baseLineData?.Dispose();
            baseLineFlags = null;
            baseLineTeamIds = null;
            baseLineStartDataIndices = null;
            baseLineDataCounts = null;
            baseLineData = null;

            localPositions?.Dispose();
            localNormals?.Dispose();
            localTangents?.Dispose();
            boneWeights?.Dispose();
            skinBoneTransformIndices?.Dispose();
            skinBoneBindPoses?.Dispose();
            localPositions = null;
            localNormals = null;
            localTangents = null;
            boneWeights = null;
            skinBoneTransformIndices = null;
            skinBoneBindPoses = null;

            vertexToTransformRotations?.Dispose();
            vertexToTransformRotations = null;

            mappingIdArray?.Dispose();
            mappingReferenceIndices?.Dispose();
            mappingAttributes?.Dispose();
            mappingLocalPositins?.Dispose();
            mappingLocalNormals?.Dispose();
            mappingLocalTangents?.Dispose();
            mappingBoneWeights?.Dispose();
#if MC2_DEBUG
            mappingPositions?.Dispose();
#endif
            mappingIdArray = null;
            mappingReferenceIndices = null;
            mappingAttributes = null;
            mappingLocalPositins = null;
            mappingLocalNormals = null;
            mappingLocalTangents = null;
            mappingBoneWeights = null;
        }

        public void EnterdEditMode()
        {
            Dispose();
        }

        public void Initialize()
        {
            Dispose();

            const int capacity = 0;
            const bool create = true;
            teamIds = new ExNativeArray<short>(capacity, create);
            attributes = new ExNativeArray<VertexAttribute>(capacity, create);
            vertexToTriangles = new ExNativeArray<FixedList32Bytes<uint>>(capacity, create);
            vertexBindPosePositions = new ExNativeArray<float3>(capacity, create);
            vertexBindPoseRotations = new ExNativeArray<quaternion>(capacity, create);
            vertexDepths = new ExNativeArray<float>(capacity, create);
            vertexRootIndices = new ExNativeArray<int>(capacity, create);
            vertexLocalPositions = new ExNativeArray<float3>(capacity, create);
            vertexLocalRotations = new ExNativeArray<quaternion>(capacity, create);
            vertexParentIndices = new ExNativeArray<int>(capacity, create);
            vertexChildIndexArray = new ExNativeArray<uint>(capacity, create);
            vertexChildDataArray = new ExNativeArray<ushort>(capacity, create);
            normalAdjustmentRotations = new ExNativeArray<quaternion>(capacity, create);
            uv = new ExNativeArray<float2>(capacity, create);

            triangleTeamIdArray = new ExNativeArray<short>(capacity, create);
            triangles = new ExNativeArray<int3>(capacity, create);
            triangleNormals = new ExNativeArray<float3>(capacity, create);
            triangleTangents = new ExNativeArray<float3>(capacity, create);

            edgeTeamIdArray = new ExNativeArray<short>(capacity, create);
            edges = new ExNativeArray<int2>(capacity, create);
            edgeFlags = new ExNativeArray<ExBitFlag8>(capacity, create);

            positions = new ExNativeArray<float3>(capacity, create);
            rotations = new ExNativeArray<quaternion>(capacity, create);

            baseLineFlags = new ExNativeArray<ExBitFlag8>(capacity, create);
            baseLineTeamIds = new ExNativeArray<short>(capacity, create);
            baseLineStartDataIndices = new ExNativeArray<ushort>(capacity, create);
            baseLineDataCounts = new ExNativeArray<ushort>(capacity, create);
            baseLineData = new ExNativeArray<ushort>(capacity, create);

            localPositions = new ExNativeArray<float3>(capacity, create);
            localNormals = new ExNativeArray<float3>(capacity, create);
            localTangents = new ExNativeArray<float3>(capacity, create);
            boneWeights = new ExNativeArray<VirtualMeshBoneWeight>(capacity, create);
            skinBoneTransformIndices = new ExNativeArray<int>(capacity, create);
            skinBoneBindPoses = new ExNativeArray<float4x4>(capacity, create);

            vertexToTransformRotations = new ExNativeArray<quaternion>(capacity, create);

            mappingIdArray = new ExNativeArray<short>(capacity, create);
            mappingReferenceIndices = new ExNativeArray<int>(capacity, create);
            mappingAttributes = new ExNativeArray<VertexAttribute>(capacity, create);
            mappingLocalPositins = new ExNativeArray<float3>(capacity, create);
            mappingLocalNormals = new ExNativeArray<float3>(capacity, create);
            mappingLocalTangents = new ExNativeArray<float3>(capacity, create);
            mappingBoneWeights = new ExNativeArray<VirtualMeshBoneWeight>(capacity, create);
#if MC2_DEBUG
            mappingPositions = new ExNativeArray<float3>(capacity, create);
#endif

            isValid = true;
        }

        public bool IsValid()
        {
            return isValid;
        }

        public void RegisterProxyMesh(int teamId, VirtualMeshContainer proxyMeshContainer)
        {
            if (isValid == false)
                return;

            ref var tdata = ref MagicaManager.Team.GetTeamDataRef(teamId);
            var proxyMesh = proxyMeshContainer.shareVirtualMesh;

            tdata.proxyMeshType = proxyMesh.meshType;

            tdata.proxyTransformChunk = MagicaManager.Bone.AddTransform(proxyMeshContainer, teamId);

            tdata.centerTransformIndex = proxyMesh.centerTransformIndex + tdata.proxyTransformChunk.startIndex;

            int vcnt = proxyMesh.VertexCount;
            tdata.proxyCommonChunk = teamIds.AddRange(vcnt, (short)teamId);
            attributes.AddRange(proxyMesh.attributes);
            vertexToTriangles.AddRange(proxyMesh.vertexToTriangles);
            vertexBindPosePositions.AddRange(proxyMesh.vertexBindPosePositions);
            vertexBindPoseRotations.AddRange(proxyMesh.vertexBindPoseRotations);
            vertexDepths.AddRange(proxyMesh.vertexDepths);
            vertexRootIndices.AddRange(proxyMesh.vertexRootIndices);
            vertexLocalPositions.AddRange(proxyMesh.vertexLocalPositions);
            vertexLocalRotations.AddRange(proxyMesh.vertexLocalRotations);
            vertexParentIndices.AddRange(proxyMesh.vertexParentIndices);
            vertexChildIndexArray.AddRange(proxyMesh.vertexChildIndexArray);
            normalAdjustmentRotations.AddRange(proxyMesh.normalAdjustmentRotations);
            uv.AddRange(proxyMesh.uv);
            positions.AddRange(vcnt);
            rotations.AddRange(vcnt);


            tdata.proxyVertexChildDataChunk = vertexChildDataArray.AddRange(proxyMesh.vertexChildDataArray);

            if (proxyMesh.TriangleCount > 0)
            {
                tdata.proxyTriangleChunk = triangleTeamIdArray.AddRange(proxyMesh.TriangleCount, (short)teamId);
                triangles.AddRange(proxyMesh.triangles);
                triangleNormals.AddRange(proxyMesh.TriangleCount);
                triangleTangents.AddRange(proxyMesh.TriangleCount);
            }

            if (proxyMesh.EdgeCount > 0)
            {
                tdata.proxyEdgeChunk = edgeTeamIdArray.AddRange(proxyMesh.EdgeCount, (short)teamId);
                edges.AddRange(proxyMesh.edges);
                edgeFlags.AddRange(proxyMesh.edgeFlags);
            }

            if (proxyMesh.BaseLineCount > 0)
            {
                tdata.baseLineChunk = baseLineFlags.AddRange(proxyMesh.baseLineFlags);
                baseLineStartDataIndices.AddRange(proxyMesh.baseLineStartDataIndices);
                baseLineDataCounts.AddRange(proxyMesh.baseLineDataCounts);
                baseLineTeamIds.AddRange(proxyMesh.BaseLineCount, (short)teamId);

                tdata.baseLineDataChunk = baseLineData.AddRange(proxyMesh.baseLineData);
            }

            tdata.proxyMeshChunk = localPositions.AddRange(proxyMesh.localPositions);
            localNormals.AddRange(proxyMesh.localNormals);
            localTangents.AddRange(proxyMesh.localTangents);
            boneWeights.AddRange(proxyMesh.boneWeights);

            tdata.proxySkinBoneChunk = skinBoneTransformIndices.AddRange(proxyMesh.skinBoneTransformIndices);
            skinBoneBindPoses.AddRange(proxyMesh.skinBoneBindPoses);

            if (proxyMesh.meshType == VirtualMesh.MeshType.ProxyBoneMesh)
            {
                tdata.proxyBoneChunk = vertexToTransformRotations.AddRange(proxyMesh.vertexToTransformRotations);
            }

        }

        public void ExitProxyMesh(int teamId)
        {
            if (isValid == false)
                return;

            ref var tdata = ref MagicaManager.Team.GetTeamDataRef(teamId);

            MagicaManager.Bone.RemoveTransform(tdata.proxyTransformChunk);
            tdata.proxyTransformChunk.Clear();

            teamIds.RemoveAndFill(tdata.proxyCommonChunk);
            attributes.RemoveAndFill(tdata.proxyCommonChunk);
            vertexToTriangles.Remove(tdata.proxyCommonChunk);
            vertexBindPosePositions.Remove(tdata.proxyCommonChunk);
            vertexBindPoseRotations.Remove(tdata.proxyCommonChunk);
            vertexDepths.Remove(tdata.proxyCommonChunk);
            vertexRootIndices.Remove(tdata.proxyCommonChunk);
            vertexLocalPositions.Remove(tdata.proxyCommonChunk);
            vertexLocalRotations.Remove(tdata.proxyCommonChunk);
            vertexParentIndices.Remove(tdata.proxyCommonChunk);
            vertexChildIndexArray.Remove(tdata.proxyCommonChunk);
            normalAdjustmentRotations.Remove(tdata.proxyCommonChunk);
            uv.Remove(tdata.proxyCommonChunk);
            positions.Remove(tdata.proxyCommonChunk);
            rotations.Remove(tdata.proxyCommonChunk);
            tdata.proxyCommonChunk.Clear();


            vertexChildDataArray.Remove(tdata.proxyVertexChildDataChunk);
            tdata.proxyVertexChildDataChunk.Clear();

            triangleTeamIdArray.RemoveAndFill(tdata.proxyTriangleChunk, 0);
            triangles.Remove(tdata.proxyTriangleChunk);
            triangleNormals.Remove(tdata.proxyTriangleChunk);
            triangleTangents.Remove(tdata.proxyTriangleChunk);
            tdata.proxyTriangleChunk.Clear();

            edgeTeamIdArray.RemoveAndFill(tdata.proxyEdgeChunk, 0);
            edges.Remove(tdata.proxyEdgeChunk);
            edgeFlags.Remove(tdata.proxyEdgeChunk);

            baseLineFlags.RemoveAndFill(tdata.baseLineChunk);
            baseLineTeamIds.Remove(tdata.baseLineChunk);
            baseLineStartDataIndices.Remove(tdata.baseLineChunk);
            baseLineDataCounts.Remove(tdata.baseLineChunk);
            tdata.baseLineChunk.Clear();

            baseLineData.Remove(tdata.baseLineDataChunk);
            tdata.baseLineDataChunk.Clear();

            localPositions.Remove(tdata.proxyMeshChunk);
            localNormals.Remove(tdata.proxyMeshChunk);
            localTangents.Remove(tdata.proxyMeshChunk);
            boneWeights.Remove(tdata.proxyMeshChunk);
            tdata.proxyMeshChunk.Clear();

            skinBoneTransformIndices.Remove(tdata.proxySkinBoneChunk);
            skinBoneBindPoses.Remove(tdata.proxySkinBoneChunk);
            tdata.proxySkinBoneChunk.Clear();

            vertexToTransformRotations.Remove(tdata.proxyBoneChunk);
            tdata.proxyBoneChunk.Clear();

            var mappingList = MagicaManager.Team.teamMappingIndexArray[teamId];
            int mcnt = mappingList.Length;
            for (int i = 0; i < mcnt; i++)
            {
                int mappingIndex = mappingList[i];
                ExitMappingMesh(teamId, mappingIndex);
            }
        }

        public DataChunk RegisterMappingMesh(
            int teamId,
            VirtualMeshContainer mappingMeshContainer,
            int renderDataWorkIndex
            )
        {
            if (isValid == false)
                return DataChunk.Empty;

            ref var tdata = ref MagicaManager.Team.GetTeamDataRef(teamId);
            ref var mappingList = ref MagicaManager.Team.GetTeamMappingRef(teamId);

            var mdata = new TeamManager.MappingData();
            mdata.teamId = teamId;

            var mappingMesh = mappingMeshContainer.shareVirtualMesh;

            var ct = mappingMeshContainer.GetCenterTransform();
            var c = MagicaManager.Bone.AddTransform(ct, new ExBitFlag8(TransformManager.Flag_Read | TransformManager.Flag_Enable), teamId);
            mdata.centerTransformIndex = c.startIndex;

            mdata.toProxyMatrix = mappingMesh.toProxyMatrix;
            mdata.toProxyRotation = mappingMesh.toProxyRotation;

            c = MagicaManager.Team.mappingDataArray.Add(mdata);
            int mappingIndex = c.startIndex;

            int vcnt = mappingMesh.VertexCount;
            mdata.mappingCommonChunk = mappingIdArray.AddRange(vcnt, (short)(mappingIndex + 1));

            mappingReferenceIndices.AddRange(mappingMesh.referenceIndices);
            mappingAttributes.AddRange(mappingMesh.attributes);
            mappingLocalPositins.AddRange(mappingMesh.localPositions);
            mappingLocalNormals.AddRange(mappingMesh.localNormals);
            mappingLocalTangents.AddRange(mappingMesh.localTangents);
            mappingBoneWeights.AddRange(mappingMesh.boneWeights);
#if MC2_DEBUG
            mappingPositions.AddRange(vcnt);
#endif

            mdata.renderDataWorkIndex = renderDataWorkIndex;
            ref var wdata = ref MagicaManager.Render.GetRenderDataWorkRef(renderDataWorkIndex);
            wdata.AddMappingIndex(mappingIndex);

            MagicaManager.Team.mappingDataArray[mappingIndex] = mdata;
            mappingList.MC2Set((short)mappingIndex);

            mappingMesh.mappingId = mappingIndex;

            Develop.DebugLog($"RegisterMappingMesh. team:{teamId}, mappingIndex:{mappingIndex}");

            return mdata.mappingCommonChunk;
        }

        public void ExitMappingMesh(int teamId, int mappingIndex)
        {
            if (isValid == false)
                return;

            ref var tdata = ref MagicaManager.Team.GetTeamDataRef(teamId);
            ref var mdata = ref MagicaManager.Team.mappingDataArray.GetRef(mappingIndex);
            ref var mappingList = ref MagicaManager.Team.GetTeamMappingRef(teamId);

            MagicaManager.Bone.RemoveTransform(new DataChunk(mdata.centerTransformIndex, 1));

            mappingIdArray.RemoveAndFill(mdata.mappingCommonChunk, 0);
            mappingReferenceIndices.Remove(mdata.mappingCommonChunk);
            mappingAttributes.Remove(mdata.mappingCommonChunk);
            mappingLocalPositins.Remove(mdata.mappingCommonChunk);
            mappingLocalNormals.Remove(mdata.mappingCommonChunk);
            mappingLocalTangents.Remove(mdata.mappingCommonChunk);
            mappingBoneWeights.Remove(mdata.mappingCommonChunk);
#if MC2_DEBUG
            mappingPositions.Remove(mdata.mappingCommonChunk);
#endif

            ref var wdata = ref MagicaManager.Render.GetRenderDataWorkRef(mdata.renderDataWorkIndex);
            wdata.RemoveMappingIndex(mappingIndex);

            mappingList.MC2RemoveItemAtSwapBack((short)mappingIndex);

            MagicaManager.Team.mappingDataArray.RemoveAndFill(new DataChunk(mappingIndex, 1));

            Develop.DebugLog($"ExitMappingMesh. team:{teamId}, mappingIndex:{mappingIndex}");
        }

        internal static void SimulationPreProxyMeshUpdate(
            DataChunk chunk,
            int teamId,
            ref TeamManager.TeamData tdata,

            in NativeArray<VertexAttribute> attributes,
            in NativeArray<float3> localPositions,
            in NativeArray<float3> localNormals,
            in NativeArray<float3> localTangents,
            in NativeArray<VirtualMeshBoneWeight> boneWeights,
            in NativeArray<int> skinBoneTransformIndices,
            in NativeArray<float4x4> skinBoneBindPoses,
            ref NativeArray<float3> positions,
            ref NativeArray<quaternion> rotations,

            in NativeArray<float4x4> transformLocalToWorldMatrixArray
            )
        {
            var pc = tdata.proxyCommonChunk;
            if (pc.dataLength == 0)
                return;

            int vindex = pc.startIndex + chunk.startIndex;
            int mvindex = tdata.proxyMeshChunk.startIndex + chunk.startIndex;
            int sb_start = tdata.proxySkinBoneChunk.startIndex;
            int t_start = tdata.proxyTransformChunk.startIndex;
            float4x3 wpose = 0;
            float4x3 _pose = 0;
            float4x3 _lpose = 0;
            for (int k = 0; k < chunk.dataLength; k++, vindex++, mvindex++)
            {
                var bw = boneWeights[mvindex];
                int wcnt = bw.Count;

                wpose = 0;
                _pose = 0;

                _lpose.c0 = new float4(localPositions[mvindex], 1);
                _lpose.c1 = new float4(localNormals[mvindex], 0);
                _lpose.c2 = new float4(localTangents[mvindex], 0);

                for (int i = 0; i < wcnt; i++)
                {
                    float w = bw.weights[i];

                    _pose = _lpose;

                    int l_boneIndex = bw.boneIndices[i];
                    float4x4 bp = skinBoneBindPoses[sb_start + l_boneIndex];
                    _pose = math.mul(bp, _pose);

                    int tindex = skinBoneTransformIndices[sb_start + l_boneIndex] + t_start;
                    var lw = transformLocalToWorldMatrixArray[tindex];
                    _pose = math.mul(lw, _pose);

                    wpose += _pose * w;
                }

                float3 wpos = wpose.c0.xyz;
                float3 wnor = wpose.c1.xyz;
                float3 wtan = wpose.c2.xyz;

#if MC2_DEBUG
                Develop.Assert(math.length(wnor) > 0.0f);
                Develop.Assert(math.length(wtan) > 0.0f);
#endif
                wnor = math.normalize(wnor);
                wtan = math.normalize(wtan);
                var wrot = MathUtility.ToRotation(wnor, wtan);

                positions[vindex] = wpos;
                rotations[vindex] = wrot;

            }
        }

        internal static void SimulationPostProxyMeshUpdateLine(
            DataChunk chunk,
            ref TeamManager.TeamData tdata,
            ref ClothParameters param,
            ref NativeArray<VertexAttribute> attributes,
            ref NativeArray<float3> positions,
            ref NativeArray<quaternion> rotations,
            ref NativeArray<float3> vertexLocalPositions,
            ref NativeArray<quaternion> vertexLocalRotations,
            ref NativeArray<uint> childIndexArray,
            ref NativeArray<ushort> childDataArray,
            ref NativeArray<ExBitFlag8> baseLineFlags,
            ref NativeArray<ushort> baseLineStartIndices,
            ref NativeArray<ushort> baseLineDataCounts,
            ref NativeArray<ushort> baseLineData
            )
        {
            if (tdata.baseLineChunk.IsValid)
            {
                float averageRate = param.rotationalInterpolation;
                float rootInterpolation = param.rootRotation;

                int s_vindex = tdata.proxyCommonChunk.startIndex;
                int s_dataIndex = tdata.baseLineDataChunk.startIndex;
                int s_childDataIndex = tdata.proxyVertexChildDataChunk.startIndex;

                int bindex = tdata.baseLineChunk.startIndex + chunk.startIndex;
                for (int k = 0; k < chunk.dataLength; k++, bindex++)
                {
                    var bflag = baseLineFlags[bindex];
                    if (bflag.IsSet(VirtualMesh.BaseLineFlag_IncludeLine) == false)
                        continue;

                    int dataIndex = baseLineStartIndices[bindex] + s_dataIndex;
                    int dataCnt = baseLineDataCounts[bindex];
                    for (int i = 0; i < dataCnt; i++, dataIndex++)
                    {
                        int vindex = baseLineData[dataIndex] + s_vindex;
                        var pos = positions[vindex];
                        var rot = rotations[vindex];
                        var attr = attributes[vindex];


                        var pack = childIndexArray[vindex];
                        int cstart = DataUtility.Unpack12_20Low(pack);
                        int ccnt = DataUtility.Unpack12_20Hi(pack);
#if true
                        int movecnt = 0;
                        if (ccnt > 0)
                        {
                            float3 ctv = 0;
                            float3 cv = 0;

                            for (int j = 0; j < ccnt; j++)
                            {
                                int cvindex = childDataArray[s_childDataIndex + cstart + j] + s_vindex;

                                var cattr = attributes[cvindex];

                                var cpos = positions[cvindex];

                                float3 tv = math.mul(rot, vertexLocalPositions[cvindex] * tdata.negativeScaleDirection);

                                ctv += tv;

                                if (cattr.IsMove())
                                {
                                    float3 v = cpos - pos;
                                    cv += v;


                                    var q = MathUtility.FromToRotation(tv, v);

                                    var crot = math.mul(rot, vertexLocalRotations[cvindex].value * tdata.negativeScaleQuaternionValue);

                                    crot = math.mul(q, crot);
                                    rotations[cvindex] = crot;

                                    movecnt++;
                                }
                                else
                                {
                                    cv += tv;
                                }
                            }

                            if (movecnt == 0)
                                continue;

                            float t = attr.IsMove() ? averageRate : rootInterpolation;
                            var cq = MathUtility.FromToRotation(ctv, cv, t);

                            rot = math.mul(cq, rot);
                            rotations[vindex] = rot;
                        }
#endif
                    }
                }
            }
        }

        internal static void SimulationPostProxyMeshUpdateTriangle(
            DataChunk chunk,
            ref TeamManager.TeamData tdata,
            ref NativeArray<float3> positions,
            ref NativeArray<int3> triangles,
            ref NativeArray<float3> triangleNormals,
            ref NativeArray<float3> triangleTangents,
            ref NativeArray<float2> uvs
            )
        {

            if (tdata.TriangleCount > 0)
            {
                int tindex = tdata.proxyTriangleChunk.startIndex + chunk.startIndex;
                for (int k = 0; k < chunk.dataLength; k++, tindex++)
                {
                    int3 tri = triangles[tindex];

                    int start = tdata.proxyCommonChunk.startIndex;
                    var pos1 = positions[start + tri.x];
                    var pos2 = positions[start + tri.y];
                    var pos3 = positions[start + tri.z];
                    float3 cross = math.cross(pos2 - pos1, pos3 - pos1);
                    float len = math.length(cross);
                    if (len > Define.System.Epsilon)
                    {
                        float3 nor = cross / len;

                        nor *= tdata.negativeScaleTriangleSign.x;

                        triangleNormals[tindex] = nor;
                    }
#if MC2_DEBUG
                    else
                        Debug.LogWarning("CalcTriangleNormalTangentJob.normal = 0!");
#endif

                    var uv1 = uvs[start + tri.x];
                    var uv2 = uvs[start + tri.y];
                    var uv3 = uvs[start + tri.z];
                    var tan = MathUtility.TriangleTangent(pos1, pos2, pos3, uv1, uv2, uv3);
                    if (math.lengthsq(tan) > 0.0f)
                    {
                        tan *= tdata.negativeScaleTriangleSign.y;

                        triangleTangents[tindex] = tan;
                    }
#if MC2_DEBUG
                    else
                        Debug.LogWarning("CalcTriangleNormalTangentJob.tangent = 0!");
#endif
                }
            }
        }

        internal static void SimulationPostProxyMeshUpdateTriangleSum(
            DataChunk chunk,
            ref TeamManager.TeamData tdata,
            ref NativeArray<quaternion> rotations,
            ref NativeArray<float3> triangleNormals,
            ref NativeArray<float3> triangleTangents,
            ref NativeArray<FixedList32Bytes<uint>> vertexToTriangles,
            ref NativeArray<quaternion> normalAdjustmentRotations
            )
        {
            if (tdata.TriangleCount > 0)
            {
                int vindex = tdata.proxyCommonChunk.startIndex + chunk.startIndex;
                for (int k = 0; k < chunk.dataLength; k++, vindex++)
                {
                    var tlist = vertexToTriangles[vindex];
                    if (tlist.Length > 0)
                    {
                        float3 nor = 0;
                        float3 tan = 0;
                        for (int i = 0; i < tlist.Length; i++)
                        {
                            uint data = tlist[i];
                            int flipFlag = DataUtility.Unpack12_20Hi(data);
                            int tindex = DataUtility.Unpack12_20Low(data);

                            tindex += tdata.proxyTriangleChunk.startIndex;
                            nor += triangleNormals[tindex] * ((flipFlag & 0x1) == 0 ? 1 : -1);
                            tan += triangleTangents[tindex] * ((flipFlag & 0x2) == 0 ? 1 : -1);
                        }

                        float ln = math.length(nor);
                        float lt = math.length(tan);
                        if (ln > 1e-06f && lt > 1e-06f)
                        {
                            nor = nor / ln;
                            tan = tan / lt;

                            float dot = math.dot(nor, tan);
                            if (dot != 1.0f && dot != -1.0f)
                            {
                                float3 binor = math.normalize(math.cross(nor, tan));
                                var rot = quaternion.LookRotation(binor, nor);

                                rot = math.mul(rot, normalAdjustmentRotations[vindex].value * tdata.negativeScaleQuaternionValue);

                                rotations[vindex] = rot;
                            }
                        }
                    }
                }
            }
        }

        internal static void SimulationPostProxyMeshUpdateWorldTransform(
            DataChunk chunk,
            ref TeamManager.TeamData tdata,
            ref NativeArray<float3> positions,
            ref NativeArray<quaternion> rotations,
            ref NativeArray<quaternion> vertexToTransformRotations,
            ref NativeArray<float3> transformPositionArray,
            ref NativeArray<quaternion> transformRotationArray
            )
        {
            if (tdata.proxyMeshType == VirtualMesh.MeshType.ProxyBoneMesh)
            {
                int vindex = tdata.proxyCommonChunk.startIndex + chunk.startIndex;
                for (int k = 0; k < chunk.dataLength; k++, vindex++)
                {
                    var pos = positions[vindex];
                    var rot = rotations[vindex];

                    int boneIndex = tdata.proxyBoneChunk.startIndex + chunk.startIndex + k;
                    quaternion v2t = vertexToTransformRotations[boneIndex];

                    rot = math.mul(rot, v2t.value * tdata.negativeScaleQuaternionValue);

                    int tindex = tdata.proxyTransformChunk.startIndex + chunk.startIndex + k;
                    transformPositionArray[tindex] = pos;
                    transformRotationArray[tindex] = rot;
                }
            }
        }

        internal static void SimulationPostProxyMeshUpdateLocalTransform(
            ref TeamManager.TeamData tdata,
            ref NativeArray<VertexAttribute> attributes,
            ref NativeArray<int> parentIndices,
            ref NativeArray<float3> transformPositionArray,
            ref NativeArray<quaternion> transformRotationArray,
            ref NativeArray<float3> transformScaleArray,
            ref NativeArray<float3> transformLocalPositionArray,
            ref NativeArray<quaternion> transformLocalRotationArray
            )
        {
            if (tdata.proxyMeshType == VirtualMesh.MeshType.ProxyBoneMesh)
            {
                int vindex = tdata.proxyCommonChunk.startIndex;
                for (int k = 0; k < tdata.proxyCommonChunk.dataLength; k++, vindex++)
                {
                    int parentIndex = parentIndices[vindex];
                    if (parentIndex < 0)
                        continue;

                    var attr = attributes[vindex];
                    if (attr.IsMove() == false)
                        continue;

                    int tindex = tdata.proxyTransformChunk.startIndex + k;
                    int ptindex = tdata.proxyTransformChunk.startIndex + parentIndex;
                    var ppos = transformPositionArray[ptindex];
                    var prot = transformRotationArray[ptindex];
                    var pscl = transformScaleArray[ptindex];
                    var pos = transformPositionArray[tindex];
                    var rot = transformRotationArray[tindex];

#if true
                    var iprot = math.inverse(prot);
                    var v = pos - ppos;
                    var lpos = math.mul(iprot, v);

                    lpos /= pscl;
                    var lrot = math.mul(iprot, rot);
#endif

                    lrot = lrot.value * tdata.negativeScaleQuaternionValue;

                    transformLocalPositionArray[tindex] = lpos;
                    transformLocalRotationArray[tindex] = lrot;
                }
            }
        }

        internal JobHandle PostMappingMeshUpdateBatchSchedule(JobHandle jobHandle, int workerCount)
        {
            if (MagicaManager.Team.MappingCount == 0)
                return jobHandle;

            var tm = MagicaManager.Team;
            var bm = MagicaManager.Bone;
            var rm = MagicaManager.Render;

            var calcMeshConvert_A_Job = new CalcMeshConvert_A_Job()
            {
                teamDataArray = tm.teamDataArray.GetNativeArray(),
                transformPositionArray = bm.positionArray.GetNativeArray(),
                transformRotationArray = bm.rotationArray.GetNativeArray(),
                transformScaleArray = bm.scaleArray.GetNativeArray(),
                mappingDataArray = tm.mappingDataArray.GetNativeArray(),
                renderDataWorkArray = rm.renderDataWorkArray.GetNativeArray(),
            };
            jobHandle = calcMeshConvert_A_Job.Schedule(tm.MappingCount, 1, jobHandle);

            var calcMeshConvert_B_Job = new CalcMeshConvert_B_Job()
            {
                workerCount = workerCount,
                teamDataArray = tm.teamDataArray.GetNativeArray(),
                mappingDataArray = tm.mappingDataArray.GetNativeArray(),
                mappingAttributes = mappingAttributes.GetNativeArray(),
                mappingLocalPositions = mappingLocalPositins.GetNativeArray(),
                mappingLocalNormals = mappingLocalNormals.GetNativeArray(),
                mappingLocalTangents = mappingLocalTangents.GetNativeArray(),
                mappingBoneWeights = mappingBoneWeights.GetNativeArray(),
#if MC2_DEBUG
                mappingPositions = mappingPositions.GetNativeArray(),
#endif
                mappingReferenceIndices = mappingReferenceIndices.GetNativeArray(),
                proxyPositions = positions.GetNativeArray(),
                proxyRotations = rotations.GetNativeArray(),
                proxyVertexBindPosePositions = vertexBindPosePositions.GetNativeArray(),
                proxyVertexBindPoseRotations = vertexBindPoseRotations.GetNativeArray(),
                renderDataWorkArray = rm.renderDataWorkArray.GetNativeArray(),
                renderMeshPositions = rm.renderMeshPositions.GetNativeArray(),
                renderMeshNormals = rm.renderMeshNormals.GetNativeArray(),
                renderMeshTangents = rm.renderMeshTangents.GetNativeArray(),
                renderMeshBoneWeights = rm.renderMeshBoneWeights.GetNativeArray(),
            };
            jobHandle = calcMeshConvert_B_Job.Schedule(tm.MappingCount * workerCount, 1, jobHandle);

            var postRenderDataJob = new PostRenderMeshWorkDataBatchJob()
            {
                renderDataWorkArray = rm.renderDataWorkArray.GetNativeArray(),
                mappingDataArray = tm.mappingDataArray.GetNativeArray(),
            };
            jobHandle = postRenderDataJob.Schedule(rm.RenderDataWorkCount, 8, jobHandle);

            return jobHandle;
        }

        [BurstCompile]
        struct CalcMeshConvert_A_Job : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<TeamManager.TeamData> teamDataArray;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> transformPositionArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> transformRotationArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> transformScaleArray;

            public NativeArray<TeamManager.MappingData> mappingDataArray;

            [Unity.Collections.ReadOnly]
            public NativeArray<RenderManager.RenderDataWork> renderDataWorkArray;

            public void Execute(int index)
            {
                var mdata = mappingDataArray[index];
                if (mdata.IsValid() == false)
                    return;

                var tdata = teamDataArray[mdata.teamId];
                if (tdata.IsProcess == false)
                    return;

                var wdata = renderDataWorkArray[mdata.renderDataWorkIndex];
                if (wdata.UseCustomMesh == false)
                    return;

                {
                    var pos = transformPositionArray[mdata.centerTransformIndex];
                    var rot = transformRotationArray[mdata.centerTransformIndex];
                    var scl = transformScaleArray[mdata.centerTransformIndex];
                    var irot = math.inverse(rot);

                    var ppos = transformPositionArray[tdata.centerTransformIndex];
                    var prot = transformRotationArray[tdata.centerTransformIndex];
                    var pscl = transformScaleArray[tdata.centerTransformIndex];

                    bool sameSpace = MathUtility.CompareTransform(pos, rot, scl, ppos, prot, pscl);
                    mdata.sameSpace = sameSpace;

                    mdata.toMappingMatrix = math.inverse(MathUtility.LocalToWorldMatrix(pos, rot, scl));
                    mdata.toMappingRotation = irot;

                    var initScaleLength = math.length(tdata.initScale);
                    Develop.Assert(initScaleLength > 0.0f);
                    mdata.scaleRatio = math.length(pscl) / initScaleLength;
                }

                bool useTangent = tdata.IsTangent;
                bool modifyBoneWeight = wdata.HasBoneWeight && mdata.flag.IsSet(TeamManager.MappingDataFlag_ModifyBoneWeight);

                mdata.flag.SetBits(TeamManager.MappingDataFlag_ChangePositionNormal, true);
                mdata.flag.SetBits(TeamManager.MappingDataFlag_ChangeTangent, useTangent);
                mdata.flag.SetBits(TeamManager.MappingDataFlag_ChangeBoneWeight, modifyBoneWeight);
                mappingDataArray[index] = mdata;
            }
        }

        [BurstCompile]
        struct CalcMeshConvert_B_Job : IJobParallelFor
        {
            public int workerCount;

            [Unity.Collections.ReadOnly]
            public NativeArray<TeamManager.TeamData> teamDataArray;

            [Unity.Collections.ReadOnly]
            public NativeArray<TeamManager.MappingData> mappingDataArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> mappingAttributes;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> mappingLocalPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> mappingLocalNormals;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> mappingLocalTangents;
            [Unity.Collections.ReadOnly]
            public NativeArray<VirtualMeshBoneWeight> mappingBoneWeights;
#if MC2_DEBUG
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> mappingPositions;
#endif
            [Unity.Collections.ReadOnly]
            public NativeArray<int> mappingReferenceIndices;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> proxyPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> proxyRotations;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> proxyVertexBindPosePositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> proxyVertexBindPoseRotations;

            [Unity.Collections.ReadOnly]
            public NativeArray<RenderManager.RenderDataWork> renderDataWorkArray;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> renderMeshPositions;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> renderMeshNormals;
            [NativeDisableParallelForRestriction]
            public NativeArray<float4> renderMeshTangents;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<BoneWeight> renderMeshBoneWeights;

            public void Execute(int dataIndex)
            {
                int localIndex = dataIndex / workerCount;
                int workerIndex = dataIndex % workerCount;

                var mdata = mappingDataArray[localIndex];
                if (mdata.IsValid() == false)
                    return;

                var tdata = teamDataArray[mdata.teamId];
                if (tdata.IsProcess == false)
                    return;

                var wdata = renderDataWorkArray[mdata.renderDataWorkIndex];
                if (wdata.UseCustomMesh == false)
                    return;

                var chunk = MathUtility.GetWorkerChunk(mdata.mappingCommonChunk.dataLength, workerCount, workerIndex);
                if (chunk.IsValid == false)
                    return;

                bool useTangent = tdata.IsTangent;
                float4 negativeScl = new float4(tdata.negativeScaleDirection, 1);
                float3 proxyScl = tdata.initScale * mdata.scaleRatio;
                bool modifyBoneWeight = wdata.HasBoneWeight && mdata.flag.IsSet(TeamManager.MappingDataFlag_ModifyBoneWeight);

                int mvindex = mdata.mappingCommonChunk.startIndex + chunk.startIndex;
                for (int k = 0; k < chunk.dataLength; k++, mvindex++)
                {
                    var attr = mappingAttributes[mvindex];
                    if (attr.IsInvalid())
                        continue;

                    if (attr.IsFixed())
                        continue;

                    float4x3 _pose = 0;
                    _pose.c0 = new float4(mappingLocalPositions[mvindex], 1);
                    _pose.c1 = new float4(mappingLocalNormals[mvindex], 0);
                    _pose.c2 = math.select(0, new float4(mappingLocalTangents[mvindex], 0), useTangent);

                    if (mdata.sameSpace == false)
                    {
                        _pose = math.mul(mdata.toProxyMatrix, _pose);
                    }

                    _pose *= new float4x3(negativeScl, negativeScl, negativeScl);

                    var bw = mappingBoneWeights[mvindex];
                    int wcnt = bw.Count;
                    float4x3 _opose = 0;
                    for (int i = 0; i < wcnt; i++)
                    {
                        float w = bw.weights[i];

                        int tvindex = bw.boneIndices[i] + tdata.proxyCommonChunk.startIndex;

                        float3 bipos = proxyVertexBindPosePositions[tvindex];
                        quaternion birot = proxyVertexBindPoseRotations[tvindex];

                        bipos *= tdata.negativeScaleDirection;
                        birot = birot.value * tdata.negativeScaleQuaternionValue;

                        float3 pos = math.mul(birot, _pose.c0.xyz + bipos);
                        float3 nor = math.mul(birot, _pose.c1.xyz);
                        float3 tan = math.mul(birot, _pose.c2.xyz);

                        float3 ppos = proxyPositions[tvindex];
                        quaternion prot = proxyRotations[tvindex];

                        pos = math.mul(prot, pos * proxyScl) + ppos;
                        nor = math.mul(prot, nor);
                        tan = math.mul(prot, tan);

                        _opose.c0.xyz += pos * w;
                        _opose.c1.xyz += nor * w;
                        _opose.c2.xyz += tan * w;
                    }

                    _opose.c0.w = 1;
                    _opose = math.mul(mdata.toMappingMatrix, _opose);

#if MC2_DEBUG

                    mappingPositions[mvindex] = _opose.c0.xyz;
#endif
#if true
                    int buffIndex = mappingReferenceIndices[mvindex];

                    int windex = wdata.renderMeshPositionAndNormalChunk.startIndex + buffIndex;
                    renderMeshPositions[windex] = _opose.c0.xyz;
                    renderMeshNormals[windex] = math.normalize(_opose.c1.xyz);

                    if (useTangent)
                    {
                        windex = wdata.renderMeshTangentChunk.startIndex + buffIndex;
                        float4 tan = renderMeshTangents[windex];
                        renderMeshTangents[windex] = new float4(math.normalize(_opose.c2.xyz), tan.w);
                    }
#endif
                    if (modifyBoneWeight)
                    {
                        windex = wdata.renderMeshBoneWeightChunk.startIndex + buffIndex;
                        renderMeshBoneWeights[windex] = wdata.centerBoneWeight;
                    }
                }
            }
        }

        [BurstCompile]
        struct PostRenderMeshWorkDataBatchJob : IJobParallelFor
        {
            public NativeArray<RenderManager.RenderDataWork> renderDataWorkArray;

            [NativeDisableParallelForRestriction]
            public NativeArray<TeamManager.MappingData> mappingDataArray;

            public void Execute(int windex)
            {
                var wdata = renderDataWorkArray[windex];
                if (wdata.IsValid() == false)
                    return;
                if (wdata.UseCustomMesh == false)
                    return;

                bool changePositionNormal = false;
                bool changeTangent = false;
                bool changeBoneWeight = false;
                int mcnt = wdata.mappingDataIndexList.Length;
                for (int k = 0; k < mcnt; k++)
                {
                    int mindex = wdata.mappingDataIndexList[k];
                    var mdata = mappingDataArray[mindex];

                    if (mdata.flag.IsSet(TeamManager.MappingDataFlag_ChangePositionNormal))
                    {
                        changePositionNormal = true;
                        mdata.flag.SetBits(TeamManager.MappingDataFlag_ChangePositionNormal, false);
                    }
                    if (mdata.flag.IsSet(TeamManager.MappingDataFlag_ChangeTangent))
                    {
                        changeTangent = true;
                        mdata.flag.SetBits(TeamManager.MappingDataFlag_ChangeTangent, false);
                    }
                    if (mdata.flag.IsSet(TeamManager.MappingDataFlag_ChangeBoneWeight))
                    {
                        changeBoneWeight = true;
                        mdata.flag.SetBits(TeamManager.MappingDataFlag_ChangeBoneWeight, false);
                        mdata.flag.SetBits(TeamManager.MappingDataFlag_ModifyBoneWeight, false);
                    }

                    mappingDataArray[mindex] = mdata;
                }

                wdata.flag.SetBits(RenderManager.RenderDataFlag_WritePositionNormal, changePositionNormal);
                wdata.flag.SetBits(RenderManager.RenderDataFlag_WriteTangent, changeTangent);
                wdata.flag.SetBits(RenderManager.RenderDataFlag_WriteBoneWeight, changeBoneWeight);

                renderDataWorkArray[windex] = wdata;
            }
        }

        public void InformationLog(StringBuilder allsb)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"========== VMesh Manager ==========");
            if (IsValid() == false)
            {
                sb.AppendLine($"VirtualMesh Manager. Invalid.");
            }
            else
            {
                sb.AppendLine($"VirtualMesh Manager.");
                sb.AppendLine($"  -ProxyVertexCount:{ProxyVertexCount}");
                sb.AppendLine($"  -ProxyEdgeCount:{ProxyEdgeCount}");
                sb.AppendLine($"  -ProxyTriangleCount:{ProxyTriangleCount}");
                sb.AppendLine($"  -ProxyBaseLineCount:{ProxyBaseLineCount}");
                sb.AppendLine($"  -ProxyLocalPositionCount:{ProxyLocalPositionCount}");

                sb.AppendLine($"  [ProxyMesh]");
                sb.AppendLine($"    -teamIds:{teamIds.ToSummary()}");
                sb.AppendLine($"    -attributes:{attributes.ToSummary()}");
                sb.AppendLine($"    -vertexToTriangles:{vertexToTriangles.ToSummary()}");
                sb.AppendLine($"    -vertexBindPosePositions:{vertexBindPosePositions.ToSummary()}");
                sb.AppendLine($"    -vertexBindPoseRotations:{vertexBindPoseRotations.ToSummary()}");
                sb.AppendLine($"    -vertexDepths:{vertexDepths.ToSummary()}");
                sb.AppendLine($"    -vertexRootIndices:{vertexRootIndices.ToSummary()}");
                sb.AppendLine($"    -vertexLocalPositions:{vertexLocalPositions.ToSummary()}");
                sb.AppendLine($"    -vertexLocalRotations:{vertexLocalRotations.ToSummary()}");
                sb.AppendLine($"    -vertexParentIndices:{vertexParentIndices.ToSummary()}");
                sb.AppendLine($"    -vertexChildIndexArray:{vertexChildIndexArray.ToSummary()}");
                sb.AppendLine($"    -vertexChildDataArray:{vertexChildDataArray.ToSummary()}");
                sb.AppendLine($"    -normalAdjustmentRotations:{normalAdjustmentRotations.ToSummary()}");
                sb.AppendLine($"    -uv:{uv.ToSummary()}");

                sb.AppendLine($"    -triangleTeamIdArray:{triangleTeamIdArray.ToSummary()}");
                sb.AppendLine($"    -triangles:{triangles.ToSummary()}");
                sb.AppendLine($"    -triangleNormals:{triangleNormals.ToSummary()}");
                sb.AppendLine($"    -triangleTangents:{triangleTangents.ToSummary()}");

                sb.AppendLine($"    -edgeTeamIdArray:{edgeTeamIdArray.ToSummary()}");
                sb.AppendLine($"    -edges:{edges.ToSummary()}");
                sb.AppendLine($"    -edgeFlags:{edgeFlags.ToSummary()}");

                sb.AppendLine($"    -baseLineFlags:{baseLineFlags.ToSummary()}");
                sb.AppendLine($"    -baseLineTeamIds:{baseLineTeamIds.ToSummary()}");
                sb.AppendLine($"    -baseLineStartDataIndices:{baseLineStartDataIndices.ToSummary()}");
                sb.AppendLine($"    -baseLineDataCounts:{baseLineDataCounts.ToSummary()}");
                sb.AppendLine($"    -baseLineData:{baseLineData.ToSummary()}");

                sb.AppendLine($"  [Mesh Common]");
                sb.AppendLine($"    -localPositions:{localPositions.ToSummary()}");
                sb.AppendLine($"    -localNormals:{localNormals.ToSummary()}");
                sb.AppendLine($"    -localTangents:{localTangents.ToSummary()}");
                sb.AppendLine($"    -boneWeights:{boneWeights.ToSummary()}");
                sb.AppendLine($"    -skinBoneTransformIndices:{skinBoneTransformIndices.ToSummary()}");
                sb.AppendLine($"    -skinBoneBindPoses:{skinBoneBindPoses.ToSummary()}");

                sb.AppendLine($"  [Mesh Other]");
                sb.AppendLine($"    -vertexToTransformRotations:{vertexToTransformRotations.ToSummary()}");
                sb.AppendLine($"    -positions:{positions.ToSummary()}");
                sb.AppendLine($"    -rotations:{rotations.ToSummary()}");

                sb.AppendLine($"  [Mapping]");
                sb.AppendLine($"    -MappingVertexCount:{MappingVertexCount}");
                sb.AppendLine($"    -mappingReferenceIndices:{mappingReferenceIndices.ToSummary()}");
                sb.AppendLine($"    -mappingAttributes:{mappingAttributes.ToSummary()}");
                sb.AppendLine($"    -mappingLocalPositins:{mappingLocalPositins.ToSummary()}");
                sb.AppendLine($"    -mappingLocalNormals:{mappingLocalNormals.ToSummary()}");
                sb.AppendLine($"    -mappingBoneWeights:{mappingBoneWeights.ToSummary()}");

            }
            sb.AppendLine();
            Debug.Log(sb.ToString());
            allsb.Append(sb);
        }
    }
}
