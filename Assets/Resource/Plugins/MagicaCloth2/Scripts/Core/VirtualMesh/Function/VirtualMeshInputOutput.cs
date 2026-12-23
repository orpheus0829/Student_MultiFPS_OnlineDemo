// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public partial class VirtualMesh
    {
        public void ImportFrom(RenderSetupData rsetup, int uvChannel)
        {
            try
            {
                if (rsetup == null)
                {
                    result.SetError(Define.Result.VirtualMesh_InvalidSetup);
                    throw new MagicaClothProcessingException();
                }
                if (rsetup.IsFaild())
                {
                    result.SetError(Define.Result.VirtualMesh_InvalidSetup);
                    throw new MagicaClothProcessingException();
                }

                if (transformData == null)
                    transformData = new TransformData(rsetup.TransformCount);
                int[] indices = transformData.AddTransformRange(
                    rsetup.transformList,
                    rsetup.transformIdList,
                    rsetup.transformParentIdList,
                    rsetup.rootTransformIdList,
                    rsetup.transformLocalPositions,
                    rsetup.transformLocalRotations,
                    rsetup.transformPositions,
                    rsetup.transformRotations,
                    rsetup.transformScales,
                    rsetup.transformInverseRotations
                    );

                centerTransformIndex = indices[rsetup.renderTransformIndex];

                initLocalToWorld = rsetup.initRenderLocalToWorld;
                initWorldToLocal = rsetup.initRenderWorldtoLocal;
                initRotation = rsetup.initRenderRotation;
                initInverseRotation = math.inverse(initRotation);
                initScale = rsetup.initRenderScale;

                if (rsetup.setupType == RenderSetupData.SetupType.MeshCloth)
                {
                    meshType = MeshType.NormalMesh;
                    isBoneCloth = false;
                    ImportMeshType(rsetup, indices, uvChannel);

                    if (rsetup.hasBoneWeight)
                    {
                        ImportMeshSkinning();
                    }
                }
                else if (rsetup.setupType == RenderSetupData.SetupType.BoneCloth || rsetup.setupType == RenderSetupData.SetupType.BoneSpring)
                {
                    meshType = MeshType.NormalBoneMesh;
                    isBoneCloth = true;
                    ImportBoneType(rsetup, indices);
                }
                else
                {
                    result.SetError(Define.Result.RenderSetup_InvalidType);
                    throw new IndexOutOfRangeException();
                }

                boundingBox = new NativeReference<AABB>(Allocator.Persistent);
                JobUtility.CalcAABBRun(localPositions.GetNativeArray(), VertexCount, boundingBox);

                switch (rsetup.setupType)
                {
                    case RenderSetupData.SetupType.BoneCloth:
                    case RenderSetupData.SetupType.BoneSpring:
                        if (TriangleCount > 0)
                        {
                            JobUtility.CalcUVWithSphereMappingRun(
                                localPositions.GetNativeArray(),
                                VertexCount,
                                boundingBox,
                                uv.GetNativeArray()
                                );
                        }
                        break;
                }

                CalcAverageAndMaxVertexDistanceRun();
            }
            catch (Exception)
            {
                if (result.IsNone()) result.SetError(Define.Result.VirtualMesh_ImportError);
                throw;
            }
            finally
            {
            }
        }

        void ImportMeshType(RenderSetupData rsetup, int[] transformIndices, int uvChannel)
        {
            skinRootIndex = transformIndices[rsetup.skinRootBoneIndex];

            skinBoneTransformIndices.AddRange(transformIndices, rsetup.skinBoneCount);

            skinBoneBindPoses.AddRange(rsetup.bindPoseList.ToArray());

            var meshData = rsetup.meshDataArray[0];
            int vcnt = meshData.vertexCount;
            localPositions.AddRange(vcnt);
            localNormals.AddRange(vcnt);
            localTangents.AddRange(vcnt);
            uv.AddRange(vcnt);
            boneWeights.AddRange(vcnt);


            meshData.GetVertices(localPositions.GetNativeArray<Vector3>());
            meshData.GetNormals(localNormals.GetNativeArray<Vector3>());
            if (meshData.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent))
            {
                using var tangents = new NativeArray<Vector4>(vcnt, Allocator.TempJob);
                meshData.GetTangents(tangents);
                localTangents.CopyFromWithTypeChangeStride(tangents);
            }
            else
            {
                Develop.DebugLogWarning($"[{name}] Tangents not found!");
                var job = new Import_GenerateTangentJob()
                {
                    localNormals = localNormals.GetNativeArray(),
                    localTangents = localTangents.GetNativeArray(),
                };
                job.Run(vcnt);
            }
            if (meshData.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0))
            {
                uvChannel = Mathf.Clamp(uvChannel, 0, 7);
                UnityEngine.Rendering.VertexAttribute useTexCoord = UnityEngine.Rendering.VertexAttribute.TexCoord0 + uvChannel;
                if (meshData.HasVertexAttribute(useTexCoord) == false)
                {
                    Develop.LogWarning($"[{name}] UV{uvChannel} not found! => Use UV0.");
                    uvChannel = 0;
                }
                meshData.GetUVs(uvChannel, uv.GetNativeArray<Vector2>());
            }
            else
            {
                Develop.LogWarning($"[{name}] UV0 not found!");
            }

            attributes.AddRange(vcnt);

            referenceIndices.AddRange(vcnt);

            using var startBoneWeightIndices = new NativeArray<int>(vcnt, Allocator.TempJob);

            JobUtility.SerialNumberRun(referenceIndices.GetNativeArray(), vcnt);

            if (rsetup.hasBoneWeight)
            {
                var importBoneWeightJob1 = new Import_BoneWeightJob1()
                {
                    vcnt = vcnt,
                    bonesPerVertexArray = rsetup.bonesPerVertexArray,
                    startBoneWeightIndices = startBoneWeightIndices,
                };
                importBoneWeightJob1.Run();

                var importBoneWeightJob2 = new Import_BoneWeightJob2()
                {
                    startBoneWeightIndices = startBoneWeightIndices,
                    boneWeightArray = rsetup.boneWeightArray,
                    bonesPerVertexArray = rsetup.bonesPerVertexArray,
                    boneWeights = boneWeights.GetNativeArray(),
                };
                importBoneWeightJob2.Run(vcnt);
            }
            else
            {
                JobUtility.FillRun(boneWeights.GetNativeArray(), vcnt, new VirtualMeshBoneWeight(0, new float4(1, 0, 0, 0)));
            }

            for (int i = 0; i < meshData.subMeshCount; i++)
            {
                var submeshData = meshData.GetSubMesh(i);
                using var triangleIndices = new NativeArray<int>(submeshData.indexCount, Allocator.Persistent);
                meshData.GetIndices(triangleIndices, i);

                triangles.AddRangeTypeChange(triangleIndices);
            }
        }

        [BurstCompile]
        struct Import_GenerateTangentJob : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localNormals;
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> localTangents;

            public void Execute(int vindex)
            {
                var nor = localNormals[vindex];
                float3 tan = math.up();
                if (math.dot(nor, tan) < 0.9)
                {
                    tan = math.normalize(math.cross(nor, tan));
                }
                else
                {
                    tan = math.normalize(math.cross(nor, math.right()));
                }
                localTangents[vindex] = tan;
            }
        }


        void ImportMeshSkinning()
        {
            var job = new Import_CalcSkinningJob()
            {
                localPositions = localPositions.GetNativeArray(),
                localNormals = localNormals.GetNativeArray(),
                localTangents = localTangents.GetNativeArray(),
                boneWeights = boneWeights.GetNativeArray(),
                skinBoneTransformIndices = skinBoneTransformIndices.GetNativeArray(),
                bindPoses = skinBoneBindPoses.GetNativeArray(),

                transformPositionArray = transformData.positionArray.GetNativeArray(),
                transformRotationArray = transformData.rotationArray.GetNativeArray(),
                transformScaleArray = transformData.scaleArray.GetNativeArray(),

                toM = initWorldToLocal,
            };
            job.Run(VertexCount);
        }

        [BurstCompile]
        struct Import_CalcSkinningJob : IJobParallelFor
        {
            public NativeArray<float3> localPositions;
            public NativeArray<float3> localNormals;
            public NativeArray<float3> localTangents;
            [Unity.Collections.ReadOnly]
            public NativeArray<VirtualMeshBoneWeight> boneWeights;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> skinBoneTransformIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<float4x4> bindPoses;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> transformPositionArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> transformRotationArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> transformScaleArray;

            public float4x4 toM;

            public void Execute(int vindex)
            {
                var bw = boneWeights[vindex];
                int wcnt = bw.Count;
                float3 wpos = 0;
                float3 wnor = 0;
                float3 wtan = 0;
                for (int i = 0; i < wcnt; i++)
                {
                    float w = bw.weights[i];

                    int boneIndex = bw.boneIndices[i];
                    float4x4 bp = bindPoses[boneIndex];
                    float4 lpos = new float4(localPositions[vindex], 1);
                    float4 lnor = new float4(localNormals[vindex], 0);
                    float4 ltan = new float4(localTangents[vindex], 0);

                    float3 pos = math.mul(bp, lpos).xyz;
                    float3 nor = math.mul(bp, lnor).xyz;
                    float3 tan = math.mul(bp, ltan).xyz;

                    int tindex = skinBoneTransformIndices[boneIndex];
                    var tpos = transformPositionArray[tindex];
                    var trot = transformRotationArray[tindex];
                    var tscl = transformScaleArray[tindex];
                    MathUtility.TransformPositionNormalTangent(tpos, trot, tscl, ref pos, ref nor, ref tan);

                    wpos += pos * w;
                    wnor += nor * w;
                    wtan += tan * w;
                }

                localPositions[vindex] = MathUtility.TransformPoint(wpos, toM);
                localNormals[vindex] = MathUtility.TransformNormal(wnor, toM, math.up());
                localTangents[vindex] = MathUtility.TransformNormal(wtan, toM, math.right());
            }
        }


        [BurstCompile]
        struct Import_BoneWeightJob1 : IJob
        {
            public int vcnt;

            [Unity.Collections.ReadOnly]
            public NativeArray<byte> bonesPerVertexArray;

            [Unity.Collections.WriteOnly]
            public NativeArray<int> startBoneWeightIndices;

            public void Execute()
            {
                int sindex = 0;
                for (int i = 0; i < vcnt; i++)
                {
                    startBoneWeightIndices[i] = sindex;
                    sindex += bonesPerVertexArray[i];
                }
            }
        }

        [BurstCompile]
        struct Import_BoneWeightJob2 : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<int> startBoneWeightIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<BoneWeight1> boneWeightArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<byte> bonesPerVertexArray;

            [Unity.Collections.WriteOnly]
            public NativeArray<VirtualMeshBoneWeight> boneWeights;

            public void Execute(int vindex)
            {
                int sindex = startBoneWeightIndices[vindex];
                int wcnt = bonesPerVertexArray[vindex];
                var bw = new VirtualMeshBoneWeight();

                int index = 0;
                for (int i = 0; i < wcnt && i < 4; i++)
                {
                    var bw1 = boneWeightArray[sindex + i];
                    if (bw1.weight > 0.0f)
                    {
                        bw.weights[index] = bw1.weight;
                        bw.boneIndices[index] = bw1.boneIndex;
                        index++;
                    }
                }

                if (wcnt > 4)
                {
                    bw.AdjustWeight();
                }

                boneWeights[vindex] = bw;
            }
        }

        void ImportBoneType(RenderSetupData rsetup, int[] transformIndices)
        {
            int vcnt = rsetup.TransformCount - 1;
            localPositions.AddRange(vcnt);
            localNormals.AddRange(vcnt);
            localTangents.AddRange(vcnt);
            uv.AddRange(vcnt);
            boneWeights.AddRange(vcnt);
            attributes.AddRange(vcnt);
            referenceIndices.AddRange(vcnt);

            skinBoneTransformIndices.AddRange(transformIndices, rsetup.skinBoneCount);
            skinBoneBindPoses.AddRange(vcnt);

            var WtoL = rsetup.initRenderWorldtoLocal;
            var LtoW = rsetup.initRenderLocalToWorld;
            var boneVertexJob = new Import_BoneVertexJob()
            {
                WtoL = WtoL,
                LtoW = LtoW,

                transformPositions = rsetup.transformPositions,
                transformRotations = rsetup.transformRotations,
                transformScales = rsetup.transformScales,

                localPositions = localPositions.GetNativeArray(),
                localNormals = localNormals.GetNativeArray(),
                localTangents = localTangents.GetNativeArray(),
                boneWeights = boneWeights.GetNativeArray(),
                skinBoneBindPoses = skinBoneBindPoses.GetNativeArray(),
            };
            boneVertexJob.Run(vcnt);

            JobUtility.SerialNumberRun(referenceIndices.GetNativeArray(), vcnt);

            if (rsetup.boneConnectionMode == RenderSetupData.BoneConnectionMode.Line)
            {
                var lineList = new List<int2>(vcnt);
                for (int i = 0; i < vcnt; i++)
                {
                    int pindex = rsetup.GetParentTransformIndex(i, true);
                    if (pindex >= 0)
                    {
                        int2 line = DataUtility.PackInt2(pindex, i);
                        lineList.Add(line);
                    }
                }

                if (rsetup.setupType == RenderSetupData.SetupType.BoneSpring)
                {
                    attributes.Fill(0, vcnt, VertexAttribute.DisableCollision);

                    if (rsetup.collisionBoneIndexList != null)
                    {
                        foreach (int index in rsetup.collisionBoneIndexList)
                        {
                            if (index >= 0)
                            {
                                attributes[index] = VertexAttribute.Invalid;
                            }
                        }
                    }
                }

                if (lineList.Count > 0)
                    lines = new ExSimpleNativeArray<int2>(lineList.ToArray());
            }
            else
            {
                var idToIndexDict = new Dictionary<int, int>(vcnt);
                for (int i = 0; i < vcnt; i++)
                {
                    if (idToIndexDict.ContainsKey(rsetup.transformIdList[i]) == false)
                        idToIndexDict.Add(rsetup.transformIdList[i], i);
                }

                bool loopConnection = rsetup.boneConnectionMode == RenderSetupData.BoneConnectionMode.SequentialLoopMesh;

                bool sequentialConnection = rsetup.boneConnectionMode == RenderSetupData.BoneConnectionMode.SequentialLoopMesh
                    || rsetup.boneConnectionMode == RenderSetupData.BoneConnectionMode.SequentialNonLoopMesh;

                var rootTransformIdList = new List<int>(rsetup.rootTransformIdList);
                int rootCnt = rootTransformIdList.Count;
                const int firstRootIndex = 0;
                int lastRootIndex = rootCnt - 1;

                if (rsetup.boneConnectionMode == RenderSetupData.BoneConnectionMode.AutomaticMesh)
                {
                    var tempRootIdList = new List<int>(rootTransformIdList);

                    rootTransformIdList.Clear();
                    rootTransformIdList.Add(tempRootIdList[0]);
                    float lastDist = 0;
                    while (tempRootIdList.Count > 0)
                    {
                        int rootId = rootTransformIdList[rootTransformIdList.Count - 1];
                        tempRootIdList.Remove(rootId);
                        int vindex = idToIndexDict[rootId];
                        var pos = localPositions[vindex];

                        float minDist = float.MaxValue;
                        int minId = 0;
                        for (int i = 0; i < tempRootIdList.Count; i++)
                        {
                            int rootId2 = tempRootIdList[i];
                            int vindex2 = idToIndexDict[rootId2];
                            var pos2 = localPositions[vindex2];

                            float dist = math.distance(pos, pos2);
                            if (dist < minDist)
                            {
                                minDist = dist;
                                minId = rootId2;
                            }

                        }
                        if (minId != 0)
                        {
                            if (lastDist == 0 || minDist < lastDist * 1.5f)
                            {
                                rootTransformIdList.Add(minId);
                                lastDist = lastDist == 0 ? minDist : (lastDist + minDist) * 0.5f;
                            }
                            else
                            {
                                rootTransformIdList.Reverse();
                                lastDist = 0;
                            }
                        }
                    }

                    if (rootTransformIdList.Count >= 3)
                    {
                        int rootId1 = rootTransformIdList[0];
                        int rootId2 = rootTransformIdList[rootTransformIdList.Count - 1];
                        int vindex1 = idToIndexDict[rootId1];
                        int vindex2 = idToIndexDict[rootId2];
                        var pos1 = localPositions[vindex1];
                        var pos2 = localPositions[vindex2];
                        float dist = math.distance(pos1, pos2);
                        if (dist < lastDist * 1.5f)
                        {
                            loopConnection = true;
                        }
                    }


                }

                var linkList = new FixedList128Bytes<int>[vcnt];
                var vertexLvList = new int[vcnt];
                var vertexRootIndex = new int[vcnt];
                var lvIndexList = new List<FixedList512Bytes<int>>();
                var mainEdgeSet = new HashSet<uint>();

                var stack = new Stack<int>(vcnt);
                var lvstack = new Stack<int>(vcnt);
                for (int i = 0; i < rootCnt; i++)
                {
                    stack.Clear();
                    stack.Push(rootTransformIdList[i]);
                    lvstack.Clear();
                    lvstack.Push(0);

                    while (stack.Count > 0)
                    {
                        int id = stack.Pop();
                        int lv = lvstack.Pop();
                        int vindex = idToIndexDict[id];
                        var pos = localPositions[vindex];

                        if (lvIndexList.Count <= lv)
                            lvIndexList.Add(new FixedList512Bytes<int>());
                        var indexList = lvIndexList[lv];
                        indexList.Add(vindex);
                        lvIndexList[lv] = indexList;

                        var link = new FixedList128Bytes<int>();

                        int pid = rsetup.transformParentIdList[vindex];
                        if (idToIndexDict.ContainsKey(pid))
                        {
                            int vindex2 = idToIndexDict[pid];
                            link.Add(vindex2);

                            uint mainEdge = DataUtility.Pack32Sort(vindex, vindex2);
                            mainEdgeSet.Add(mainEdge);
                        }

                        var clist = rsetup.transformChildIdList[vindex];
                        if (clist.Length > 0)
                        {
                            for (int j = 0; j < clist.Length; j++)
                            {
                                int cid = clist[j];
                                stack.Push(cid);
                                lvstack.Push(lv + 1);

                                int vindex2 = idToIndexDict[cid];
                                link.Add(vindex2);

                                uint mainEdge = DataUtility.Pack32Sort(vindex, vindex2);
                                mainEdgeSet.Add(mainEdge);
                            }
                        }

                        linkList[vindex] = link;
                        vertexLvList[vindex] = lv;
                        vertexRootIndex[vindex] = i;
                    }
                }


                uint startEndRootIndexPack = DataUtility.Pack32Sort(firstRootIndex, lastRootIndex);
                for (int i = 0; i < vcnt; i++)
                {
                    int lv = vertexLvList[i];
                    var lvList = lvIndexList[lv];
                    var pos = localPositions[i];
                    var link = linkList[i];
                    var rootIndex = vertexRootIndex[i];

                    float firstDist = float.MaxValue;
                    int firstIndex = -1;
                    foreach (var vindex in lvList)
                    {
                        if (vindex == i)
                            continue;

                        var rootIndex2 = vertexRootIndex[vindex];
                        bool firstLast = startEndRootIndexPack == DataUtility.Pack32Sort(rootIndex, rootIndex2) && startEndRootIndexPack > 0;
                        if (loopConnection == false && firstLast)
                            continue;

                        if (sequentialConnection && !(loopConnection && firstLast))
                        {

                            if (math.abs(rootIndex - rootIndex2) > 1)
                                continue;
                        }

                        var pos2 = localPositions[vindex];
                        float dist = math.distance(pos, pos2);
                        if (dist < firstDist)
                        {
                            firstDist = dist;
                            firstIndex = vindex;
                        }
                    }
                    if (firstIndex >= 0)
                    {
                        link.Add(firstIndex);

                        firstDist = sequentialConnection ? float.MaxValue : firstDist * 1.5f;
                        foreach (var vindex in lvList)
                        {
                            if (vindex == i || vindex == firstIndex)
                                continue;

                            var rootIndex2 = vertexRootIndex[vindex];
                            bool firstLast = startEndRootIndexPack == DataUtility.Pack32Sort(rootIndex, rootIndex2) && startEndRootIndexPack > 0;
                            if (loopConnection == false && firstLast)
                                continue;

                            if (sequentialConnection && !(loopConnection && firstLast))
                            {
                                if (math.abs(rootIndex - rootIndex2) > 1)
                                    continue;
                            }

                            var pos2 = localPositions[vindex];
                            float dist = math.distance(pos, pos2);
                            if (dist <= firstDist)
                            {
                                link.Add(vindex);
                            }
                        }
                    }

                    linkList[i] = link;

                }

                var edgeSet = new HashSet<int2>();
                var triangleEdgeSet = new HashSet<int2>();
                var triangleSet = new HashSet<int3>();
                for (int i = 0; i < vcnt; i++)
                {
                    var link = linkList[i];
                    if (link.Length == 0)
                    {
                        Debug.LogError($"Connection 0! [{i}]");
                        continue;
                    }
                    if (link.Length == 1)
                    {
                        edgeSet.Add(DataUtility.PackInt2(i, link[0]));
                    }
                    else
                    {
                        for (int j = 0; j < link.Length; j++)
                        {
                            int vindex1 = link[j];
                            edgeSet.Add(DataUtility.PackInt2(i, vindex1));
                        }

                        int rootIndex = vertexRootIndex[i];

                        var pos = localPositions[i];
                        for (int j = 0; j < link.Length - 1; j++)
                        {
                            int vindex1 = link[j];
                            var pos1 = localPositions[vindex1];
                            var v1 = pos1 - pos;
                            for (int k = j + 1; k < link.Length; k++)
                            {
                                int vindex2 = link[k];
                                var pos2 = localPositions[vindex2];
                                var v2 = pos2 - pos;

                                if (math.lengthsq(v1) < 1e-06f || math.lengthsq(v2) < 1e-06f)
                                    continue;

                                var ang = math.degrees(MathUtility.Angle(v1, v2));
                                if (ang >= Define.System.ProxyMeshBoneClothTriangleAngle)
                                    continue;

                                int rootIndex1 = vertexRootIndex[vindex1];
                                int rootIndex2 = vertexRootIndex[vindex2];
                                if (rootIndex1 != rootIndex && rootIndex2 != rootIndex && rootIndex1 != rootIndex2)
                                    continue;

                                int mainEdgeCount = 0;
                                mainEdgeCount += mainEdgeSet.Contains(DataUtility.Pack32Sort(i, vindex1)) ? 1 : 0;
                                mainEdgeCount += mainEdgeSet.Contains(DataUtility.Pack32Sort(i, vindex2)) ? 1 : 0;
                                mainEdgeCount += mainEdgeSet.Contains(DataUtility.Pack32Sort(vindex1, vindex2)) ? 1 : 0;
                                if (mainEdgeCount == 0)
                                    continue;

                                int3 tri = DataUtility.PackInt3(i, vindex1, vindex2);

                                if (triangleSet.Contains(tri) == false)
                                {
                                    triangleSet.Add(tri);

                                    triangleEdgeSet.Add(DataUtility.PackInt2(i, vindex1));
                                    triangleEdgeSet.Add(DataUtility.PackInt2(i, vindex2));
                                }
                            }
                        }
                    }
                }

                if (triangleSet.Count > 0)
                {
                    triangles = new ExSimpleNativeArray<int3>(triangleSet.Count);
                    int index = 0;
                    foreach (int3 tri in triangleSet)
                    {
                        triangles[index] = tri;
                        index++;
                    }
                }

                foreach (int2 edge in triangleEdgeSet)
                {
                    edgeSet.Remove(edge);
                }
                if (edgeSet.Count > 0)
                {
                    lines = new ExSimpleNativeArray<int2>(edgeSet.Count);
                    int index = 0;
                    foreach (int2 line in edgeSet)
                    {
                        lines[index] = line;
                        index++;
                    }
                }
            }
        }

        [BurstCompile]
        struct Import_BoneVertexJob : IJobParallelFor
        {
            public float4x4 WtoL;
            public float4x4 LtoW;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> transformPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> transformRotations;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> transformScales;

            [Unity.Collections.WriteOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> localNormals;
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> localTangents;
            [Unity.Collections.WriteOnly]
            public NativeArray<VirtualMeshBoneWeight> boneWeights;
            [Unity.Collections.WriteOnly]
            public NativeArray<float4x4> skinBoneBindPoses;

            public void Execute(int vindex)
            {
                float3 pos = transformPositions[vindex];
                quaternion rot = transformRotations[vindex];
                float3 scl = transformScales[vindex];

#if true
                float3 lpos = MathUtility.InverseTransformPoint(pos, WtoL);
                float3 lnor, ltan;
                lnor = math.mul(rot, math.up());
                ltan = math.mul(rot, math.forward());
                lnor = MathUtility.InverseTransformDirection(lnor, WtoL);
                ltan = MathUtility.InverseTransformDirection(ltan, WtoL);
#endif

                localPositions[vindex] = lpos;
                localNormals[vindex] = lnor;
                localTangents[vindex] = ltan;

                var bw = new VirtualMeshBoneWeight(new int4(vindex, 0, 0, 0), new float4(1, 0, 0, 0));
                boneWeights[vindex] = bw;

                var ltow = float4x4.TRS(pos, rot, scl);
                var wtol = math.inverse(ltow);
                var bindPose = math.mul(wtol, LtoW);
                skinBoneBindPoses[vindex] = bindPose;
            }
        }


        public void ImportFrom(RenderData renderData, int uvChannel)
        {
            try
            {
                if (renderData == null)
                {
                    result.SetError(Define.Result.VirtualMesh_InvalidRenderData);
                    throw new MagicaClothProcessingException();
                }

                ImportFrom(renderData.setupData, uvChannel);
            }
            catch (MagicaClothProcessingException)
            {
                if (result.IsError() == false)
                    result.SetError(Define.Result.VirtualMesh_ImportError);
                throw;
            }
            catch (Exception)
            {
                result.SetError(Define.Result.VirtualMesh_ImportError);
                throw;
            }
        }

        public void SelectionMesh(
            SelectionData selectionData,
            float4x4 selectionLocalToWorldMatrix,
            float mergin
            )
        {
            try
            {
                if (selectionData == null || selectionData.IsValid() == false)
                {
                    result.SetError(Define.Result.VirtualMesh_InvalidSelection);
                    throw new MagicaClothProcessingException();
                }

                int selectionCount = selectionData.Count;
                using var selectionPositions = selectionData.GetPositionNativeArray();
                using var selectionAttribues = selectionData.GetAttributeNativeArray();

                bool sameSpace = MathUtility.CompareMatrix(selectionLocalToWorldMatrix, initLocalToWorld);
                if (sameSpace == false)
                {
                    var toM = MathUtility.Transform(selectionLocalToWorldMatrix, initWorldToLocal);
                    JobUtility.TransformPositionRun(selectionPositions, selectionCount, toM);
                }

                Develop.DebugLog($"Selection.mergin:{mergin}");

                float gridSize = mergin * 1.0f;
                using var gridMap = SelectionData.CreateGridMapRun(gridSize, selectionPositions, selectionAttribues, move: true, fix: true, ignore: true, invalid: false);

                using var newTriangleList = new NativeList<int3>(TriangleCount, Allocator.Persistent);
                using var newVertexRemapIndices = new NativeArray<int>(VertexCount, Allocator.Persistent);
                using var newVertexCount = new NativeReference<int>(Allocator.Persistent);
                var selectGridJob = new Select_GridJob()
                {
                    gridSize = gridSize,
                    gridMap = gridMap.GetMultiHashMap(),

                    selectionCount = selectionCount,
                    selectionPositions = selectionPositions,
                    selectionAttributes = selectionAttribues,

                    vertexCount = VertexCount,
                    triangleCount = TriangleCount,
                    searchRadius = mergin,
                    meshPositions = localPositions.GetNativeArray(),
                    meshTriangles = triangles.GetNativeArray(),

                    newTriangles = newTriangleList,
                    newVertexRemapIndices = newVertexRemapIndices,
                    newVertexCount = newVertexCount,
                };
                selectGridJob.Run();

                if (newVertexCount.Value < VertexCount)
                {
                    int nvcnt = newVertexCount.Value;
                    var newReferenceIndices = new ExSimpleNativeArray<int>(nvcnt);
                    var newAttributes = new ExSimpleNativeArray<VertexAttribute>(nvcnt);
                    var newLocalPositions = new ExSimpleNativeArray<float3>(nvcnt);
                    var newLocalNormals = new ExSimpleNativeArray<float3>(nvcnt);
                    var newLocalTangents = new ExSimpleNativeArray<float3>(nvcnt);
                    var newUv = new ExSimpleNativeArray<float2>(nvcnt);
                    var newBoneWeights = new ExSimpleNativeArray<VirtualMeshBoneWeight>(nvcnt);

                    var packVertexJob = new Select_PackVertexJob()
                    {
                        vertexCount = VertexCount,
                        newVertexRemapIndices = newVertexRemapIndices,

                        attributes = attributes.GetNativeArray(),
                        localPositions = localPositions.GetNativeArray(),
                        localNormals = localNormals.GetNativeArray(),
                        localTangents = localTangents.GetNativeArray(),
                        uv = uv.GetNativeArray(),
                        boneWeights = boneWeights.GetNativeArray(),

                        newReferenceIndices = newReferenceIndices.GetNativeArray(),
                        newAttributes = newAttributes.GetNativeArray(),
                        newLocalPositions = newLocalPositions.GetNativeArray(),
                        newLocalNormals = newLocalNormals.GetNativeArray(),
                        newLocalTangents = newLocalTangents.GetNativeArray(),
                        newUv = newUv.GetNativeArray(),
                        newBoneWeights = newBoneWeights.GetNativeArray(),

                    };
                    packVertexJob.Run();

                    referenceIndices.Dispose();
                    attributes.Dispose();
                    localPositions.Dispose();
                    localNormals.Dispose();
                    localTangents.Dispose();
                    uv.Dispose();
                    boneWeights.Dispose();

                    referenceIndices = newReferenceIndices;
                    attributes = newAttributes;
                    localPositions = newLocalPositions;
                    localNormals = newLocalNormals;
                    localTangents = newLocalTangents;
                    uv = newUv;
                    boneWeights = newBoneWeights;

                    var newTriangles = new ExSimpleNativeArray<int3>(newTriangleList);
                    triangles.Dispose();
                    triangles = newTriangles;
                }
            }
            catch (MagicaClothProcessingException)
            {
                if (result.IsError() == false)
                    result.SetError(Define.Result.VirtualMesh_SelectionUnknownError);
                result.DebugLog();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                result.SetError(Define.Result.VirtualMesh_SelectionException);
            }
            finally
            {
            }
        }

        [BurstCompile]
        struct Select_PackVertexJob : IJob
        {
            public int vertexCount;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> newVertexRemapIndices;

            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> attributes;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localNormals;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localTangents;
            [Unity.Collections.ReadOnly]
            public NativeArray<float2> uv;
            [Unity.Collections.ReadOnly]
            public NativeArray<VirtualMeshBoneWeight> boneWeights;

            [Unity.Collections.WriteOnly]
            public NativeArray<int> newReferenceIndices;
            [Unity.Collections.WriteOnly]
            public NativeArray<VertexAttribute> newAttributes;
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> newLocalPositions;
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> newLocalNormals;
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> newLocalTangents;
            [Unity.Collections.WriteOnly]
            public NativeArray<float2> newUv;
            [Unity.Collections.WriteOnly]
            public NativeArray<VirtualMeshBoneWeight> newBoneWeights;

            public void Execute()
            {
                for (int i = 0; i < vertexCount; i++)
                {
                    int remapIndex = newVertexRemapIndices[i];
                    if (remapIndex >= 0)
                    {
                        newReferenceIndices[remapIndex] = i;
                        newAttributes[remapIndex] = attributes[i];
                        newLocalPositions[remapIndex] = localPositions[i];
                        newLocalNormals[remapIndex] = localNormals[i];
                        newLocalTangents[remapIndex] = localTangents[i];
                        newUv[remapIndex] = uv[i];
                        newBoneWeights[remapIndex] = boneWeights[i];
                    }
                }
            }
        }

        [BurstCompile]
        struct Select_GridJob : IJob
        {
            public float gridSize;
            [Unity.Collections.ReadOnly]
            public NativeParallelMultiHashMap<int3, int> gridMap;

            public int selectionCount;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> selectionPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> selectionAttributes;

            public int vertexCount;
            public int triangleCount;
            public float searchRadius;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> meshPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<int3> meshTriangles;

            public NativeList<int3> newTriangles;
            public NativeArray<int> newVertexRemapIndices;
            [Unity.Collections.WriteOnly]
            public NativeReference<int> newVertexCount;

            public void Execute()
            {
                for (int vindex = 0; vindex < vertexCount; vindex++)
                {
                    var pos = meshPositions[vindex];
                    var remapIndex = -1;

#if true
                    foreach (int3 grid in GridMap<int>.GetArea(pos, searchRadius, gridMap, gridSize))
                    {
                        if (gridMap.ContainsKey(grid) == false)
                            continue;

                        foreach (int sindex in gridMap.GetValuesForKey(grid))
                        {
                            float3 spos = selectionPositions[sindex];
                            float dist = math.distance(pos, spos);
                            if (dist > searchRadius)
                                continue;

                            remapIndex = 1;
                            break;
                        }

                        if (remapIndex >= 0)
                            break;
                    }
#endif
#if false
                    var nearAttr = VertexAttribute.Invalid;
                    float nearDist = float.MaxValue;
                    bool nearMove = false;
                    foreach (int3 grid in GridMap<int>.GetArea(pos, searchRadius, gridMap, gridSize))
                    {
                        if (gridMap.ContainsKey(grid) == false)
                            continue;

                        foreach (int sindex in gridMap.GetValuesForKey(grid))
                        {
                            float3 spos = selectionPositions[sindex];
                            float dist = math.distance(pos, spos);
                            var attr = selectionAttributes[sindex];

                            if (dist < nearDist)
                            {
                                nearDist = dist;
                                nearAttr = attr;
                            }

                            if (dist <= searchRadius && attr.IsMove())
                            {
                                nearMove = true;
                            }
                        }
                    }
                    if (nearAttr.IsInvalid() == false)
                    {
                        remapIndex = 1;
                    }
                    else
                    {
                        if (nearMove)
                            remapIndex = 1;
                    }
#endif

                    newVertexRemapIndices[vindex] = remapIndex;
                }

                for (int tindex = 0; tindex < triangleCount; tindex++)
                {
                    int3 tri = meshTriangles[tindex];
                    if (newVertexRemapIndices[tri.x] >= 0 || newVertexRemapIndices[tri.y] >= 0 || newVertexRemapIndices[tri.z] >= 0)
                    {
                        newTriangles.Add(tri);
                    }
                }

                int ntcnt = newTriangles.Length;
                for (int i = 0; i < ntcnt; i++)
                {
                    int3 tri = newTriangles[i];

                    newVertexRemapIndices[tri.x] = 1;
                    newVertexRemapIndices[tri.y] = 1;
                    newVertexRemapIndices[tri.z] = 1;
                }

                int newIndex = 0;
                for (int i = 0; i < vertexCount; i++)
                {
                    int remapIndex = newVertexRemapIndices[i];
                    if (remapIndex >= 0)
                    {
                        newVertexRemapIndices[i] = newIndex;
                        newIndex++;
                    }
                }
                newVertexCount.Value = newIndex;

                int newTriCount = newTriangles.Length;
                for (int i = 0; i < newTriCount; i++)
                {
                    int3 tri = newTriangles[i];
                    tri.x = newVertexRemapIndices[tri.x];
                    tri.y = newVertexRemapIndices[tri.y];
                    tri.z = newVertexRemapIndices[tri.z];
                    newTriangles[i] = tri;
                }
            }
        }

        public float CalcSelectionMergin(ReductionSettings settings)
        {
            float aveDist = averageVertexDistance.Value;
            float reductionDist = 0;
            if (settings != null && settings.IsEnabled)
            {
                reductionDist = boundingBox.Value.MaxSideLength * settings.GetMaxConnectionDistance();
            }

            float mergin = math.max(aveDist, reductionDist);

            mergin *= 1.5f;


            return mergin;
        }


        public void AddMesh(VirtualMesh cmesh)
        {
            try
            {
                if (IsError)
                    throw new InvalidOperationException();

                if (cmesh == null || cmesh.IsSuccess == false || cmesh.IsError)
                    throw new InvalidOperationException();

                int skinBoneStart = SkinBoneCount;
                int vertexStart = VertexCount;
                int triangleStart = TriangleCount;
                int lineStart = LineCount;
                int transformStart = transformData.Count;

                float4x4 toM = cmesh.CenterTransformTo(this);

                int skinBoneCount = cmesh.SkinBoneCount;
                skinBoneTransformIndices.AddRange(skinBoneCount);
                for (int i = 0; i < skinBoneCount; i++)
                {
                    int stindex = cmesh.skinBoneTransformIndices[i];
                    int tindex = transformData.AddTransform(cmesh.transformData, stindex, checkDuplicate: true);
                    skinBoneTransformIndices[skinBoneStart + i] = tindex;
                }

                int vcnt = cmesh.VertexCount;
                cmesh.mergeChunk = new DataChunk(VertexCount, vcnt);

                attributes.AddRange(vcnt);
                localPositions.AddRange(vcnt);
                localNormals.AddRange(vcnt);
                localTangents.AddRange(vcnt);
                uv.AddRange(vcnt);
                boneWeights.AddRange(vcnt);

                var copyVerticesJob = new Add_CopyVerticesJob()
                {
                    vertexOffset = vertexStart,
                    skinBoneOffset = skinBoneStart,

                    toM = toM,

                    srcAttributes = cmesh.attributes.GetNativeArray(),
                    srclocalPositions = cmesh.localPositions.GetNativeArray(),
                    srclocalNormals = cmesh.localNormals.GetNativeArray(),
                    srclocalTangents = cmesh.localTangents.GetNativeArray(),
                    srcUV = cmesh.uv.GetNativeArray(),
                    srcBoneWeights = cmesh.boneWeights.GetNativeArray(),

                    dstAttributes = attributes.GetNativeArray(),
                    dstlocalPositions = localPositions.GetNativeArray(),
                    dstlocalNormals = localNormals.GetNativeArray(),
                    dstlocalTangents = localTangents.GetNativeArray(),
                    dstUV = uv.GetNativeArray(),
                    dstBoneWeights = boneWeights.GetNativeArray(),
                    dstSkinBoneIndices = skinBoneTransformIndices.GetNativeArray(),
                };
                copyVerticesJob.Run(cmesh.VertexCount);


                {
                    skinBoneBindPoses.AddRange(skinBoneCount);
                    var job = new Add_CalcBindPoseJob()
                    {
                        skinBoneOffset = skinBoneStart,
                        srcSkinBoneTransformIndices = cmesh.skinBoneTransformIndices.GetNativeArray(),
                        srcTransformPositionArray = cmesh.transformData.positionArray.GetNativeArray(),
                        srcTransformRotationArray = cmesh.transformData.rotationArray.GetNativeArray(),
                        srcTransformScaleArray = cmesh.transformData.scaleArray.GetNativeArray(),
                        dstCenterLocalToWorldMatrix = initLocalToWorld,
                        dstSkinBoneBindPoses = skinBoneBindPoses.GetNativeArray(),
                    };
                    job.Run(skinBoneCount);
                }

                if (cmesh.TriangleCount > 0)
                {
                    triangles.AddRange(cmesh.TriangleCount);
                    var copyTriangleJob = new JobUtility.AddInt3DataCopyJob()
                    {
                        dstOffset = triangleStart,
                        addData = vertexStart,
                        srcData = cmesh.triangles.GetNativeArray(),
                        dstData = triangles.GetNativeArray(),
                    };
                    copyTriangleJob.Run(cmesh.TriangleCount);
                }

                if (cmesh.LineCount > 0)
                {
                    lines.AddRange(cmesh.LineCount);
                    var copyLineJob = new JobUtility.AddInt2DataCopyJob()
                    {
                        dstOffset = lineStart,
                        addData = vertexStart,
                        srcData = cmesh.lines.GetNativeArray(),
                        dstData = lines.GetNativeArray(),
                    };
                    copyLineJob.Run(cmesh.LineCount);
                }

                float3 bmin = cmesh.boundingBox.Value.Min;
                float3 bmax = cmesh.boundingBox.Value.Max;
                bmin = math.transform(toM, bmin);
                bmax = math.transform(toM, bmax);
                var aabb = new AABB(bmin, bmax);
                if (boundingBox.IsCreated)
                {
                    var bounds = boundingBox.Value;
                    bounds.Encapsulate(aabb);
                    boundingBox.Value = bounds;
                }
                else
                    boundingBox = new NativeReference<AABB>(aabb, Allocator.Persistent);

                float scaleRatio = math.length(cmesh.initScale) / math.length(initScale);
                averageVertexDistance.Value = math.max(averageVertexDistance.Value, cmesh.averageVertexDistance.Value * scaleRatio);
                maxVertexDistance.Value = math.max(maxVertexDistance.Value, cmesh.maxVertexDistance.Value * scaleRatio);


#if false
                int maxBoneIndex = 0;
                for (int i = 0; i < VertexCount; i++)
                {
                    var bw = boneWeights[i];
                    for (int j = 0; j < 4; j++)
                    {
                        if (bw.weights[j] > 0.0f)
                            maxBoneIndex = math.max(maxBoneIndex, bw.boneIndices[j]);
                    }
                }
                Debug.Log($"MaxBoneIndex:{maxBoneIndex}");
#endif
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                result.SetError();
                throw;
            }
            finally
            {
            }
        }

        [BurstCompile]
        struct Add_CalcBindPoseJob : IJobParallelFor
        {
            public int skinBoneOffset;

            [Unity.Collections.ReadOnly]
            public NativeArray<int> srcSkinBoneTransformIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> srcTransformPositionArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> srcTransformRotationArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> srcTransformScaleArray;

            public float4x4 dstCenterLocalToWorldMatrix;

            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float4x4> dstSkinBoneBindPoses;

            public void Execute(int boneIndex)
            {
                int srcIndex = srcSkinBoneTransformIndices[boneIndex];
                var tpos = srcTransformPositionArray[srcIndex];
                var trot = srcTransformRotationArray[srcIndex];
                var tscl = srcTransformScaleArray[srcIndex];

                var ltow = float4x4.TRS(tpos, trot, tscl);
                var wtol = math.inverse(ltow);

                var bindPose = math.mul(wtol, dstCenterLocalToWorldMatrix);
                dstSkinBoneBindPoses[skinBoneOffset + boneIndex] = bindPose;
            }
        }

        [BurstCompile]
        struct Add_CopyVerticesJob : IJobParallelFor
        {
            public int vertexOffset;
            public int skinBoneOffset;

            public float4x4 toM;

            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> srcAttributes;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> srclocalPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> srclocalNormals;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> srclocalTangents;
            [Unity.Collections.ReadOnly]
            public NativeArray<float2> srcUV;
            [Unity.Collections.ReadOnly]
            public NativeArray<VirtualMeshBoneWeight> srcBoneWeights;

            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<VertexAttribute> dstAttributes;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> dstlocalPositions;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> dstlocalNormals;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> dstlocalTangents;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float2> dstUV;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<VirtualMeshBoneWeight> dstBoneWeights;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> dstSkinBoneIndices;

            public void Execute(int vindex)
            {
                int dindex = vertexOffset + vindex;

                float3 lpos = srclocalPositions[vindex];
                float3 lnor = srclocalNormals[vindex];
                float3 ltan = srclocalTangents[vindex];


                lpos = MathUtility.TransformPoint(lpos, toM);
                lnor = MathUtility.TransformDirection(lnor, toM);
                ltan = MathUtility.TransformDirection(ltan, toM);

                dstlocalPositions[dindex] = lpos;
                dstlocalNormals[dindex] = lnor;
                dstlocalTangents[dindex] = ltan;
                dstUV[dindex] = srcUV[vindex];

                if (vindex < srcBoneWeights.Length)
                {
                    var bw = srcBoneWeights[vindex];
                    bw.boneIndices += skinBoneOffset;

                    for (int i = 0; i < 4; i++)
                    {
                        if (bw.weights[i] < 1e-06f)
                            continue;

                        int bindex = bw.boneIndices[i];
                        int tindex = dstSkinBoneIndices[bindex];
                        for (int j = 0; j < bindex; j++)
                        {
                            if (dstSkinBoneIndices[j] == tindex)
                            {
                                bw.boneIndices[i] = j;
                                break;
                            }
                        }
                    }

                    dstBoneWeights[dindex] = bw;
                }

                dstAttributes[dindex] = srcAttributes[vindex];

            }
        }

        public void SetTransform(Transform center, Transform skinRoot = null, int centerId = 0, int skinRootId = 0)
        {
            SetCenterTransform(center, centerId);
            if (skinRoot != null)
                SetSkinRoot(skinRoot, skinRootId);
            else
                SetSkinRoot(center, centerId);

            initLocalToWorld = center.localToWorldMatrix;
            initWorldToLocal = math.inverse(initLocalToWorld);
            initRotation = center.rotation;
            initInverseRotation = math.inverse(initRotation);
            initScale = center.lossyScale;
        }

        public void SetTransform(TransformRecord centerRecord, TransformRecord skinRootRecord = null)
        {
            centerTransformIndex = transformData.AddTransform(centerRecord);
            if (skinRootRecord != null)
                skinRootIndex = transformData.AddTransform(skinRootRecord);
            else
                skinRootIndex = centerTransformIndex;

            initLocalToWorld = centerRecord.localToWorldMatrix;
            initWorldToLocal = centerRecord.worldToLocalMatrix;
            initRotation = centerRecord.rotation;
            initInverseRotation = math.inverse(initRotation);
            initScale = centerRecord.scale;
        }

        public void SetCenterTransform(Transform t, int tid = 0)
        {
            if (t)
            {
                if (centerTransformIndex >= 0)
                {
                    transformData.ReplaceTransform(centerTransformIndex, t, tid);
                }
                else
                {
                    centerTransformIndex = transformData.AddTransform(t, tid);
                }
            }
        }

        public void SetSkinRoot(Transform t, int tid = 0)
        {
            if (t)
            {
                if (skinRootIndex >= 0)
                {
                    transformData.ReplaceTransform(skinRootIndex, t, tid);
                }
                else
                {
                    skinRootIndex = transformData.AddTransform(t, tid);
                }
            }
        }

        public Transform GetCenterTransform()
        {
            return transformData.GetTransformFromIndex(centerTransformIndex);
        }

        public void SetCustomSkinningBones(TransformRecord clothTransformRecord, List<TransformRecord> bones)
        {
            if (bones == null || bones.Count == 0)
                return;

            customSkinningBoneIndices = new int[bones.Count];
            for (int i = 0; i < bones.Count; i++)
            {
                var rd = bones[i];
                int index = -1;
                if (rd.IsValid())
                {
                    rd.localPosition = clothTransformRecord.worldToLocalMatrix.MultiplyPoint(rd.position);

                    index = skinBoneTransformIndices.Count;
                    int tindex = transformData.AddTransform(rd, checkDuplicate: false);
                    skinBoneTransformIndices.Add(tindex);
                    var bindPose = math.mul(rd.worldToLocalMatrix, initLocalToWorld);
                    skinBoneBindPoses.Add(bindPose);
                }
                customSkinningBoneIndices[i] = index;
            }
        }

        public bool CompareSpace(VirtualMesh target)
        {
            return MathUtility.CompareMatrix(initLocalToWorld, target.initLocalToWorld);
        }

        public float4x4 CenterTransformTo(VirtualMesh to)
        {
            bool sameSpace = CompareSpace(to);
            return sameSpace ? float4x4.identity : MathUtility.Transform(initLocalToWorld, to.initWorldToLocal);
        }

#if false
        public Mesh ExportToMesh(bool buildSkinning = false, bool recalculationNormals = false, bool recalculationBounds = true)
        {
            Debug.Assert(IsSuccess);

            var mesh = new Mesh();
            mesh.MarkDynamic();

            var newVertices = new Vector3[VertexCount];
            var newNormals = new Vector3[VertexCount];
            localPositions.CopyTo(newVertices);
            localNormals.CopyTo(newNormals);

            using var tangentArray = new NativeArray<Vector4>(VertexCount, Allocator.TempJob);
            JobUtility.FillRun(tangentArray, VertexCount, new Vector4(0, 0, 0, -1));
            var newTangents = tangentArray.ToArray();
            localTangents.CopyToWithTypeChangeStride(newTangents);

            mesh.vertices = newVertices;
            if (recalculationNormals == false)
                mesh.normals = newNormals;
            mesh.tangents = newTangents;

            var newUvs = new Vector2[VertexCount];
            uv.CopyTo(newUvs);
            mesh.uv = newUvs;

            if (TriangleCount > 0)
            {
                var newTriangles = new int[TriangleCount * 3];
                triangles.CopyToWithTypeChange(newTriangles);
                mesh.triangles = newTriangles;
            }

            if (buildSkinning)
            {
                var newBoneWeights = new BoneWeight[VertexCount];
                boneWeights.CopyTo(newBoneWeights);
                mesh.boneWeights = newBoneWeights;

                var newBindPoses = new Matrix4x4[SkinBoneCount];
                skinBoneBindPoses.CopyTo(newBindPoses);
                mesh.bindposes = newBindPoses;
            }

            if (recalculationNormals)
                mesh.RecalculateNormals();
            if (recalculationBounds)
                mesh.RecalculateBounds();


            return mesh;
        }
#endif
    }
}
