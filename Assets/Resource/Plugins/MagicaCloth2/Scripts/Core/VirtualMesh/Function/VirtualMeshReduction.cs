// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Threading;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public partial class VirtualMesh
    {

        public void Reduction(ReductionSettings settings, CancellationToken ct)
        {

            try
            {
                using var workData = new ReductionWorkData(this);

                InitReductionWorkData(workData);
                if (result.IsError())
                {
                    throw new MagicaClothProcessingException();
                }

                float maxSideLength = boundingBox.Value.MaxSideLength;
                if (maxSideLength < 1e-08f)
                {
                    result.SetError(Define.Result.Reduction_MaxSideLengthZero);
                    throw new MagicaClothProcessingException();
                }
                float sameDistance = maxSideLength * math.saturate(Define.System.ReductionSameDistance);
                float simpleDistance = maxSideLength * math.saturate(settings.simpleDistance);
                float shapeDistance = maxSideLength * math.saturate(settings.shapeDistance);
                Develop.DebugLog($"ReductionDista. maxSideLength:{maxSideLength}, same:{sameDistance}, simple:{simpleDistance}, shape:{shapeDistance}");

                ct.ThrowIfCancellationRequested();
#if true
                using (var sameReduction = new SameDistanceReduction(this.name, this, workData, sameDistance))
                {
                    sameReduction.Reduction();
                    if (sameReduction.Result.IsError())
                    {
                        result = sameReduction.Result;
                        throw new MagicaClothProcessingException();
                    }
                }
#endif

                ct.ThrowIfCancellationRequested();
                if (simpleDistance > sameDistance)
                {
                    float startDistance = math.min(sameDistance * 2.0f, simpleDistance);
                    using (var simpleReduction = new SimpleDistanceReduction(this.name, this, workData, startDistance, simpleDistance, Define.System.ReductionMaxStep, Define.System.ReductionDontMakeLine, Define.System.ReductionJoinPositionAdjustment))
                    {
                        simpleReduction.Reduction();
                        if (simpleReduction.Result.IsError())
                        {
                            result = simpleReduction.Result;
                            throw new MagicaClothProcessingException();
                        }
                    }
                }

                ct.ThrowIfCancellationRequested();
                if (shapeDistance > 0.0f && shapeDistance > simpleDistance)
                {
                    float startDistance = math.min(math.max(sameDistance * 2.0f, simpleDistance), shapeDistance);
                    using (var shapeReduction = new ShapeDistanceReduction(this.name, this, workData, startDistance, shapeDistance, Define.System.ReductionMaxStep, Define.System.ReductionDontMakeLine, Define.System.ReductionJoinPositionAdjustment))
                    {
                        shapeReduction.Reduction();
                        if (shapeReduction.Result.IsError())
                        {
                            result = shapeReduction.Result;
                            throw new MagicaClothProcessingException();
                        }
                    }
                }


                ct.ThrowIfCancellationRequested();
                Organization(settings, workData);
                if (result.IsError())
                {
                    throw new MagicaClothProcessingException();
                }


                ct.ThrowIfCancellationRequested();
                OrganizeStoreVirtualMesh(workData);
                if (result.IsError())
                {
                    throw new MagicaClothProcessingException();
                }

                CalcAverageAndMaxVertexDistanceRun();

                ct.ThrowIfCancellationRequested();
            }
            catch (MagicaClothProcessingException)
            {
                if (result.IsError() == false)
                    result.SetError(Define.Result.Reduction_UnknownError);
                result.DebugLog();
            }
            catch (OperationCanceledException)
            {
                result.SetCancel();
            }
            catch (Exception exception)
            {
                Debug.LogError(exception);
                result.SetError(Define.Result.Reduction_Exception);
            }
            finally
            {
            }

        }

        void InitReductionWorkData(ReductionWorkData workData)
        {
            try
            {
                int vertexCount = VertexCount;
                int triangleCount = TriangleCount;

                workData.vertexJoinIndices = new NativeArray<int>(vertexCount, Allocator.Persistent);
                JobUtility.FillRun(workData.vertexJoinIndices, vertexCount, -1);

                workData.vertexToVertexMap = new NativeParallelMultiHashMap<ushort, ushort>(vertexCount, Allocator.Persistent);
                new Reduction_InitVertexToVertexJob2()
                {
                    triangleCount = triangleCount,
                    triangles = triangles.GetNativeArray(),
                    vertexToVertexMap = workData.vertexToVertexMap,
                }.Run();
            }
            catch (Exception)
            {
                result.SetError(Define.Result.Reduction_InitError);
            }
        }

        [BurstCompile]
        unsafe struct Reduction_InitVertexToVertexJob2 : IJob
        {
            public int triangleCount;

            [Unity.Collections.ReadOnly]
            public NativeArray<int3> triangles;

            public NativeParallelMultiHashMap<ushort, ushort> vertexToVertexMap;

            public void Execute()
            {
                for (int i = 0; i < triangleCount; i++)
                {
                    int3 tri = triangles[i];

                    ushort x = (ushort)tri.x;
                    ushort y = (ushort)tri.y;
                    ushort z = (ushort)tri.z;

                    vertexToVertexMap.Add(x, y);
                    vertexToVertexMap.Add(x, z);
                    vertexToVertexMap.Add(y, x);
                    vertexToVertexMap.Add(y, z);
                    vertexToVertexMap.Add(z, x);
                    vertexToVertexMap.Add(z, y);
                }
            }
        }

#if false
        [BurstCompile]
        unsafe struct Reduction_InitVertexToVertexJob : IJob
        {
            public int triangleCount;

            [Unity.Collections.ReadOnly]
            public NativeArray<int3> triangles;

            public NativeArray<FixedList128Bytes<ushort>> vertexToVertexArray;

            public void Execute()
            {
                var arrayPtr = (FixedList128Bytes<ushort>*)vertexToVertexArray.GetUnsafePtr();

                for (int i = 0; i < triangleCount; i++)
                {
                    int3 tri = triangles[i];

                    var ptrx = (arrayPtr + tri.x);
                    var ptry = (arrayPtr + tri.y);
                    var ptrz = (arrayPtr + tri.z);

                    ushort x = (ushort)tri.x;
                    ushort y = (ushort)tri.y;
                    ushort z = (ushort)tri.z;
                    ptrx->SetLimit(y);
                    ptrx->SetLimit(z);
                    ptry->SetLimit(x);
                    ptry->SetLimit(z);
                    ptrz->SetLimit(x);
                    ptrz->SetLimit(y);
                }
            }
        }
#endif

        void Organization(ReductionSettings setting, ReductionWorkData workData)
        {
            try
            {
                OrganizationInit(setting, workData);

                OrganizationCreateRemapData(workData);

                OrganizationCreateBasicData(workData);

                OrganizationCreateLineTriangle(workData);
            }
            catch (Exception)
            {
                result.SetError(Define.Result.Reduction_OrganizationError);
            }
        }

        void OrganizationInit(ReductionSettings setting, ReductionWorkData workData)
        {
            workData.oldVertexCount = VertexCount;
            workData.newVertexCount = workData.oldVertexCount - workData.removeVertexCount;

            int newVertexCount = workData.newVertexCount;

            {
                workData.vertexRemapIndices = new NativeArray<int>(workData.oldVertexCount, Allocator.Persistent);

                workData.useSkinBoneMap = new NativeParallelHashMap<int, int>(SkinBoneCount, Allocator.Persistent);

                workData.newSkinBoneCount = new NativeReference<int>(Allocator.Persistent);
                workData.newSkinBoneTransformIndices = new NativeList<int>(SkinBoneCount, Allocator.Persistent);
                workData.newSkinBoneBindPoseList = new NativeList<float4x4>(SkinBoneCount, Allocator.Persistent);
            }

            {
                workData.newAttributes = new ExSimpleNativeArray<VertexAttribute>(newVertexCount);
                workData.newLocalPositions = new ExSimpleNativeArray<float3>(newVertexCount);
                workData.newLocalNormals = new ExSimpleNativeArray<float3>(newVertexCount);
                workData.newLocalTangents = new ExSimpleNativeArray<float3>(newVertexCount);
                workData.newUv = new ExSimpleNativeArray<float2>(newVertexCount);
                workData.newBoneWeights = new ExSimpleNativeArray<VirtualMeshBoneWeight>(newVertexCount);

                workData.newVertexToVertexMap = new NativeParallelMultiHashMap<ushort, ushort>(newVertexCount, Allocator.Persistent);
            }

            {
                workData.edgeSet = new NativeParallelHashSet<int2>(newVertexCount * 2, Allocator.Persistent);
                workData.triangleSet = new NativeParallelHashSet<int3>(newVertexCount, Allocator.Persistent);
                workData.newLineList = new NativeList<int2>(newVertexCount, Allocator.Persistent);
                workData.newTriangleList = new NativeList<int3>(newVertexCount, Allocator.Persistent);
            }
        }

        void OrganizationCreateRemapData(ReductionWorkData workData)
        {
            var vertexRemapJob = new Organize_RemapVertexJob()
            {
                oldVertexCount = workData.oldVertexCount,
                joinIndices = workData.vertexJoinIndices,
                vertexRemapIndices = workData.vertexRemapIndices,
            };
            vertexRemapJob.Run();

            using var useSkinBoneMapKeyList = new NativeList<int>(Allocator.Persistent);
            var collectUseSkinJob = new Organize_CollectUseSkinBoneJob()
            {
                oldVertexCount = workData.oldVertexCount,
                joinIndices = workData.vertexJoinIndices,
                oldBoneWeights = boneWeights.GetNativeArray(),
                oldBindPoses = skinBoneBindPoses.GetNativeArray(),
                useSkinBoneMap = workData.useSkinBoneMap,
                newSkinBoneTransformIndices = workData.newSkinBoneTransformIndices,
                newSkinBoneBindPoses = workData.newSkinBoneBindPoseList,
                newSkinBoneCount = workData.newSkinBoneCount,
                useSkinBoneMapKeyList = useSkinBoneMapKeyList,
            };
            collectUseSkinJob.Run();
        }

        [BurstCompile]
        struct Organize_RemapVertexJob : IJob
        {
            public int oldVertexCount;

            [Unity.Collections.ReadOnly]
            public NativeArray<int> joinIndices;
            public NativeArray<int> vertexRemapIndices;

            public void Execute()
            {
                int remapIndex = 0;
                for (int i = 0; i < oldVertexCount; i++)
                {
                    int join = joinIndices[i];
                    if (join < 0)
                    {
                        vertexRemapIndices[i] = remapIndex;
                        remapIndex++;
                    }
                }

                for (int i = 0; i < oldVertexCount; i++)
                {
                    int join = joinIndices[i];
                    if (join >= 0)
                    {
                        vertexRemapIndices[i] = vertexRemapIndices[join];
                    }
                }
            }
        }

        [BurstCompile]
        struct Organize_CollectUseSkinBoneJob : IJob
        {
            public int oldVertexCount;

            [Unity.Collections.ReadOnly]
            public NativeArray<int> joinIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<VirtualMeshBoneWeight> oldBoneWeights;
            [Unity.Collections.ReadOnly]
            public NativeArray<float4x4> oldBindPoses;

            public NativeParallelHashMap<int, int> useSkinBoneMap;

            public NativeList<int> newSkinBoneTransformIndices;
            public NativeList<float4x4> newSkinBoneBindPoses;
            public NativeReference<int> newSkinBoneCount;

            public NativeList<int> useSkinBoneMapKeyList;

            public void Execute()
            {
                for (int vindex = 0; vindex < oldVertexCount; vindex++)
                {
                    int join = joinIndices[vindex];
                    if (join >= 0)
                        continue;

                    var bw = oldBoneWeights[vindex];
                    for (int i = 0; i < 4; i++)
                    {
                        if (bw.weights[i] > 0.0f)
                        {

                            int index = bw.boneIndices[i];
                            useSkinBoneMap.TryAdd(bw.boneIndices[i], 0);
                        }
                    }
                }

                useSkinBoneMapKeyList.Clear();
                foreach (var kv in useSkinBoneMap)
                {
                    useSkinBoneMapKeyList.Add(kv.Key);
                }

                for (int i = 0; i < useSkinBoneMapKeyList.Length; i++)
                {
                    int oldBoneIndex = useSkinBoneMapKeyList[i];
                    useSkinBoneMap[oldBoneIndex] = i;

                    newSkinBoneTransformIndices.Add(i);

                    newSkinBoneBindPoses.Add(oldBindPoses[oldBoneIndex]);
                }

                newSkinBoneCount.Value = useSkinBoneMapKeyList.Length;
            }
        }

        void OrganizationCreateBasicData(ReductionWorkData workData)
        {
            int newVertexCount = workData.newVertexCount;
            int oldVertexCount = workData.oldVertexCount;

            var copyVertexJob = new Organize_CopyVertexJob()
            {
                joinIndices = workData.vertexJoinIndices,
                vertexRemapIndices = workData.vertexRemapIndices,
                oldAttributes = attributes.GetNativeArray(),
                oldLocalPositions = localPositions.GetNativeArray(),
                oldLocalNormals = localNormals.GetNativeArray(),
                oldLocalTangents = localTangents.GetNativeArray(),
                newAttributes = workData.newAttributes.GetNativeArray(),
                newLocalPositions = workData.newLocalPositions.GetNativeArray(),
                newLocalNormals = workData.newLocalNormals.GetNativeArray(),
                newLocalTangents = workData.newLocalTangents.GetNativeArray(),
            };
            copyVertexJob.Run(oldVertexCount);

            JobUtility.CalcUVWithSphereMappingRun(workData.newLocalPositions.GetNativeArray(), newVertexCount, workData.vmesh.boundingBox, workData.newUv.GetNativeArray());

            var remapBoneWeightJob = new Organize_RemapBoneWeightJob()
            {
                joinIndices = workData.vertexJoinIndices,
                vertexRemapIndices = workData.vertexRemapIndices,
                useSkinBoneMap = workData.useSkinBoneMap,
                oldSkinBoneIndices = skinBoneTransformIndices.GetNativeArray(),
                oldBoneWeights = boneWeights.GetNativeArray(),
                newBoneWeights = workData.newBoneWeights.GetNativeArray(),
            };
            remapBoneWeightJob.Run(oldVertexCount);

            var remapLinkPointArrayJob = new Organize_RemapLinkPointArrayJob()
            {
                joinIndices = workData.vertexJoinIndices,
                vertexRemapIndices = workData.vertexRemapIndices,
                oldVertexToVertexMap = workData.vertexToVertexMap,
                newVertexToVertexMap = workData.newVertexToVertexMap,
            };
            remapLinkPointArrayJob.Run(VertexCount);

        }

        [BurstCompile]
        struct Organize_CopyVertexJob : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<int> joinIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> vertexRemapIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> oldAttributes;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> oldLocalPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> oldLocalNormals;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> oldLocalTangents;

            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<VertexAttribute> newAttributes;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> newLocalPositions;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> newLocalNormals;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> newLocalTangents;

            public void Execute(int index)
            {
                int join = joinIndices[index];
                if (join < 0)
                {
                    int remapIndex = vertexRemapIndices[index];
                    newAttributes[remapIndex] = oldAttributes[index];
                    newLocalPositions[remapIndex] = oldLocalPositions[index];
                    newLocalNormals[remapIndex] = oldLocalNormals[index];
                    newLocalTangents[remapIndex] = oldLocalTangents[index];
                }
            }
        }

        [BurstCompile]
        struct Organize_RemapBoneWeightJob : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<int> joinIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> vertexRemapIndices;
            [Unity.Collections.ReadOnly]
            public NativeParallelHashMap<int, int> useSkinBoneMap;

            [Unity.Collections.ReadOnly]
            public NativeArray<int> oldSkinBoneIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<VirtualMeshBoneWeight> oldBoneWeights;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<VirtualMeshBoneWeight> newBoneWeights;

            public void Execute(int vindex)
            {
                int join = joinIndices[vindex];
                if (join < 0)
                {
                    int remapIndex = vertexRemapIndices[vindex];
                    var bw = oldBoneWeights[vindex];

                    for (int j = 0; j < 4; j++)
                    {
                        if (bw.weights[j] > 0.0f)
                        {
                            int oldBoneIndex = bw.boneIndices[j];
                            bw.boneIndices[j] = useSkinBoneMap[oldBoneIndex];
                        }
                        else
                        {
                            bw.boneIndices[j] = 0;
                        }
                    }
                    newBoneWeights[remapIndex] = bw;
                }
            }
        }

        [BurstCompile]
        struct Organize_RemapLinkPointArrayJob : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<int> joinIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> vertexRemapIndices;
            [Unity.Collections.ReadOnly]
            public NativeParallelMultiHashMap<ushort, ushort> oldVertexToVertexMap;
            [NativeDisableParallelForRestriction]
            public NativeParallelMultiHashMap<ushort, ushort> newVertexToVertexMap;

            public void Execute(int vindex)
            {
                int join = joinIndices[vindex];
                if (join >= 0)
                    return;

                int newIndex = vertexRemapIndices[vindex];

                foreach (var oldVertexIndex in oldVertexToVertexMap.GetValuesForKey((ushort)vindex))
                {
                    int newIndex2 = vertexRemapIndices[oldVertexIndex];
                    newVertexToVertexMap.MC2UniqueAdd((ushort)newIndex, (ushort)newIndex2);
                }

            }
        }

        void OrganizationCreateLineTriangle(ReductionWorkData workData)
        {
            var createLineTriangleJob = new Organize_CreateLineTriangleJob()
            {
                newVertexCount = workData.newVertexCount,
                newVertexToVertexMap = workData.newVertexToVertexMap,
                edgeSet = workData.edgeSet,
            };
            createLineTriangleJob.Run();

            var createLineTriangleJob2 = new Organize_CreateLineTriangleJob2()
            {
                newVertexToVertexMap = workData.newVertexToVertexMap,
                newLineList = workData.newLineList,
                edgeSet = workData.edgeSet,
                triangleSet = workData.triangleSet,
            };
            createLineTriangleJob2.Run();

            var createNewTriangleJob3 = new Organize_CreateNewTriangleJob3()
            {
                newTriangleList = workData.newTriangleList,
                triangleSet = workData.triangleSet,
            };
            createNewTriangleJob3.Run();
        }

        [BurstCompile]
        struct Organize_CreateLineTriangleJob : IJob
        {
            public int newVertexCount;

            [Unity.Collections.ReadOnly]
            public NativeParallelMultiHashMap<ushort, ushort> newVertexToVertexMap;

            [Unity.Collections.WriteOnly]
            public NativeParallelHashSet<int2> edgeSet;

            public void Execute()
            {
                for (int vindex = 0; vindex < newVertexCount; vindex++)
                {

                    foreach (ushort vindex2 in newVertexToVertexMap.GetValuesForKey((ushort)vindex))
                    {
                        int2 edge = DataUtility.PackInt2(vindex, vindex2);
                        edgeSet.Add(edge);

                    }
                }
            }
        }

        [BurstCompile]
        struct Organize_CreateLineTriangleJob2 : IJob
        {
            [Unity.Collections.ReadOnly]
            public NativeParallelMultiHashMap<ushort, ushort> newVertexToVertexMap;

            [Unity.Collections.WriteOnly]
            public NativeList<int2> newLineList;

            [Unity.Collections.ReadOnly]
            public NativeParallelHashSet<int2> edgeSet;
            [Unity.Collections.WriteOnly]
            public NativeParallelHashSet<int3> triangleSet;

            public void Execute()
            {
                foreach (int2 edge in edgeSet)
                {
                    int tcnt = 0;
                    foreach (ushort vindex in newVertexToVertexMap.GetValuesForKey((ushort)edge.x))
                    {
                        if (vindex == edge.x || vindex == edge.y)
                            continue;

                        if (newVertexToVertexMap.MC2Contains((ushort)edge.y, vindex))
                        {
                            int3 tri = DataUtility.PackInt3(edge.x, edge.y, vindex);
                            triangleSet.Add(tri);
                            tcnt++;

                        }
                    }
                    if (tcnt == 0)
                    {
                        newLineList.Add(edge);

                    }
                }
            }
        }

        [BurstCompile]
        struct Organize_CreateNewTriangleJob3 : IJob
        {
            [Unity.Collections.WriteOnly]
            public NativeList<int3> newTriangleList;

            [Unity.Collections.ReadOnly]
            public NativeParallelHashSet<int3> triangleSet;

            public void Execute()
            {
                foreach (int3 tri in triangleSet)
                {
                    int3 newTri = tri;
                    newTriangleList.Add(newTri);

                }
            }
        }

        void OrganizeStoreVirtualMesh(ReductionWorkData workData)
        {
            try
            {
                int vcnt = workData.newVertexCount;

                referenceIndices.Dispose();
                referenceIndices = new ExSimpleNativeArray<int>(vcnt);
                JobUtility.SerialNumberRun(referenceIndices.GetNativeArray(), vcnt);

                attributes.Dispose();
                attributes = workData.newAttributes;
                workData.newAttributes = null;

                localPositions.Dispose();
                localPositions = workData.newLocalPositions;
                workData.newLocalPositions = null;

                localNormals.Dispose();
                localNormals = workData.newLocalNormals;
                workData.newLocalNormals = null;

                localTangents.Dispose();
                localTangents = workData.newLocalTangents;
                workData.newLocalTangents = null;

                uv.Dispose();
                uv = workData.newUv;
                workData.newUv = null;

                boneWeights.Dispose();
                boneWeights = workData.newBoneWeights;
                workData.newBoneWeights = null;

                lines.Dispose();
                lines = new ExSimpleNativeArray<int2>(workData.newLineList);

                triangles.Dispose();
                triangles = new ExSimpleNativeArray<int3>(workData.newTriangleList);

                transformData.OrganizeReductionTransform(this, workData);

                skinBoneTransformIndices.Dispose();
                skinBoneTransformIndices = new ExSimpleNativeArray<int>(workData.newSkinBoneTransformIndices);

                skinBoneBindPoses.Dispose();
                skinBoneBindPoses = new ExSimpleNativeArray<float4x4>(workData.newSkinBoneBindPoseList);

                joinIndices = new NativeArray<int>(workData.vertexRemapIndices, Allocator.Persistent);
            }
            catch (Exception)
            {
                result.SetError(Define.Result.Reduction_StoreVirtualMeshError);
            }
        }
    }
}
