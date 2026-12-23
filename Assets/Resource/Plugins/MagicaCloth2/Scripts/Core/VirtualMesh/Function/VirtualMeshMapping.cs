// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public partial class VirtualMesh
    {
        struct MappingWorkData
        {
            public float3 position;
            public int vertexIndex;
            public int proxyVertexIndex;
            public float proxyVertexDistance;
        }

        public void Mapping(VirtualMesh proxyMesh)
        {
            try
            {
                if (IsError)
                {
                    throw new MagicaClothProcessingException();
                }

                if (proxyMesh == null || proxyMesh.IsSuccess == false)
                {
                    result.SetError(Define.Result.MappingMesh_ProxyError);
                    throw new MagicaClothProcessingException();
                }

                result.SetProcess();

                var toP = CenterTransformTo(proxyMesh);

                using var mappingWorkData = new NativeArray<MappingWorkData>(VertexCount, Allocator.Persistent);

                if (mergeChunk.IsValid)
                {
                    Develop.DebugLog($"Direct Mapping！");
                    var directConnectionJob = new Mapping_DirectConnectionVertexDataJob()
                    {
                        toP = toP,
                        vcnt = VertexCount,
                        mergeChunk = mergeChunk,
                        localPositions = localPositions.GetNativeArray(),
                        attributes = attributes.GetNativeArray(),

                        joinIndices = proxyMesh.joinIndices,
                        proxyAttributes = proxyMesh.attributes.GetNativeArray(),
                        proxyLocalPositions = proxyMesh.localPositions.GetNativeArray(),

                        mappingWorkData = mappingWorkData,
                    };
                    directConnectionJob.Run();

                    var avgDist = proxyMesh.averageVertexDistance.Value;
                    float weightLength = avgDist * 1.5f;
                    using var useSet = new NativeParallelHashSet<ushort>(1024, Allocator.Persistent);
                    var calcDirectWeightJob = new Mapping_CalcDirectWeightJob()
                    {
                        vcnt = mappingWorkData.Length,
                        weightLength = weightLength,
                        mappingWorkData = mappingWorkData,

                        attributes = attributes.GetNativeArray(),
                        boneWeights = boneWeights.GetNativeArray(),

                        proxyLocalPositions = proxyMesh.localPositions.GetNativeArray(),
                        proxyVertexToVertexIndexArray = proxyMesh.vertexToVertexIndexArray,
                        proxyVertexToVertexDataArray = proxyMesh.vertexToVertexDataArray,

                        useSet = useSet,
                    };
                    calcDirectWeightJob.Run();
                }
                else
                {
                    float averageDistance = MathUtility.TransformLength(averageVertexDistance.Value, toP);
                    averageDistance = math.max(averageDistance, Define.System.MinimumGridSize);
                    float searchRadius = averageDistance * 2.5f;
                    Develop.DebugLog($"Search Mapping! searchRadius:{searchRadius}");

                    float gridSize = averageDistance * 1.5f;
                    using var gridMap = proxyMesh.CreateVertexIndexGridMapRun(gridSize);

                    var calcVertexDataJob = new Mapping_CalcConnectionVertexDataJob()
                    {
                        gridSize = gridSize,
                        searchRadius = searchRadius,

                        toP = toP,
                        vcnt = VertexCount,
                        localPositions = localPositions.GetNativeArray(),
                        boneWeights = boneWeights.GetNativeArray(),
                        transformIds = transformData.idArray.GetNativeArray(),
                        attributes = attributes.GetNativeArray(),

                        gridMap = gridMap.GetMultiHashMap(),
                        proxyAttributes = proxyMesh.attributes.GetNativeArray(),
                        proxyLocalPositions = proxyMesh.localPositions.GetNativeArray(),
                        proxyBoneWeights = proxyMesh.boneWeights.GetNativeArray(),
                        proxyTransformIds = proxyMesh.transformData.idArray.GetNativeArray(),

                        mappingWorkData = mappingWorkData,
                    };
                    calcVertexDataJob.Run();

                    if (mappingWorkData.Length > 0)
                    {
                        var calcWeightJob = new Mapping_CalcWeightJob()
                        {
                            mappingWorkData = mappingWorkData,
                            attributes = attributes.GetNativeArray(),
                            boneWeights = boneWeights.GetNativeArray(),

                            proxyAttributes = proxyMesh.attributes.GetNativeArray(),
                            proxyLocalPositions = proxyMesh.localPositions.GetNativeArray(),
                            proxyLocalNormals = proxyMesh.localNormals.GetNativeArray(),
                            proxyVertexToVertexIndexArray = proxyMesh.vertexToVertexIndexArray,
                            proxyVertexToVertexDataArray = proxyMesh.vertexToVertexDataArray,
                        };
                        calcWeightJob.Run(mappingWorkData.Length);
                    }
                }

                mappingProxyMesh = proxyMesh;

                toProxyMatrix = toP;
                toProxyRotation = math.mul(proxyMesh.initInverseRotation, initRotation);

                meshType = MeshType.Mapping;

                result.SetSuccess();
            }
            catch (MagicaClothProcessingException)
            {
                if (result.IsError() == false)
                    result.SetError(Define.Result.MappingMesh_UnknownError);
                result.DebugLog();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                result.SetError(Define.Result.MappingMesh_Exception);
            }
        }

        [BurstCompile]
        struct Mapping_DirectConnectionVertexDataJob : IJob
        {
            public float4x4 toP;

            public int vcnt;
            public DataChunk mergeChunk;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.WriteOnly]
            public NativeArray<VertexAttribute> attributes;

            [Unity.Collections.ReadOnly]
            public NativeArray<int> joinIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> proxyAttributes;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> proxyLocalPositions;

            [Unity.Collections.WriteOnly]
            public NativeArray<MappingWorkData> mappingWorkData;

            public void Execute()
            {
                for (int vindex = 0; vindex < vcnt; vindex++)
                {
                    int proxyVertexIndex = joinIndices[mergeChunk.startIndex + vindex];

                    var proxyAttr = proxyAttributes[proxyVertexIndex];

                    if (proxyAttr.IsInvalid())
                    {
                        attributes[vindex] = VertexAttribute.Invalid;
                        continue;
                    }

                    float3 pos = MathUtility.TransformPoint(localPositions[vindex], toP);

                    float3 proxyPos = proxyLocalPositions[proxyVertexIndex];

                    var wdata = new MappingWorkData()
                    {
                        position = pos,
                        vertexIndex = vindex,
                        proxyVertexIndex = proxyVertexIndex,
                        proxyVertexDistance = math.distance(pos, proxyPos),
                    };
                    mappingWorkData[vindex] = wdata;
                    attributes[vindex] = proxyAttr;
                }
            }
        }

        [BurstCompile]
        struct Mapping_CalcDirectWeightJob : IJob
        {
            public int vcnt;
            public float weightLength;
            [Unity.Collections.ReadOnly]
            public NativeArray<MappingWorkData> mappingWorkData;

            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> attributes;
            [Unity.Collections.WriteOnly]
            public NativeArray<VirtualMeshBoneWeight> boneWeights;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> proxyLocalPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<uint> proxyVertexToVertexIndexArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<ushort> proxyVertexToVertexDataArray;

            public NativeParallelHashSet<ushort> useSet;

            public void Execute()
            {
                var stack = new FixedList4096Bytes<ushort>();

                for (int vindex = 0; vindex < vcnt; vindex++)
                {
                    if (attributes[vindex].IsInvalid())
                        continue;

                    var wdata = mappingWorkData[vindex];
                    ushort pindex = (ushort)wdata.proxyVertexIndex;

                    useSet.Clear();
                    stack.Clear();

                    var weights = new ExCostSortedList4(-1);

                    stack.MC2Push(pindex);
                    while (stack.IsEmpty == false)
                    {
                        pindex = stack.MC2Pop();

                        if (useSet.Contains(pindex))
                            continue;
                        useSet.Add(pindex);

                        float dist = math.distance(wdata.position, proxyLocalPositions[pindex]);
                        if (dist > weightLength)
                            continue;

                        const float weightPow = 3.0f;
                        float w = Mathf.Clamp01(1.0f - dist / weightLength);
                        w = Mathf.Pow(w, weightPow);
                        weights.Add(1.0f - w, pindex);

                        DataUtility.Unpack12_20(proxyVertexToVertexIndexArray[pindex], out var dcnt, out var dstart);
                        for (int i = 0; i < dcnt && stack.MC2IsCapacity() == false; i++)
                        {
                            ushort tindex = proxyVertexToVertexDataArray[dstart + i];

                            if (useSet.Contains(tindex))
                                continue;

                            dist = math.distance(wdata.position, proxyLocalPositions[tindex]);
                            if (dist > weightLength)
                                continue;

                            stack.MC2Push(tindex);
                        }
                    }

                    if (weights.Count == 0)
                    {
                        weights.Add(1.0f, pindex);
                    }
                    else
                    {
                        int wcnt = weights.Count;
                        for (int i = 0; i < 4; i++)
                        {
                            if (i < wcnt)
                            {
                                weights.costs[i] = 1.0f - weights.costs[i];
                            }
                            else
                            {
                                weights.costs[i] = 0;
                                weights.data[i] = 0;
                            }
                        }
                        float total = math.csum(weights.costs);

                        if (total == 0.0f)
                        {
                            float w = 1.0f / wcnt;
                            for (int i = 0; i < wcnt; i++)
                                weights.costs[i] = w;
                        }
                        else
                            weights.costs = math.saturate(weights.costs / total);
                    }

                    boneWeights[vindex] = new VirtualMeshBoneWeight(weights.data, weights.costs);
                }
            }
        }

        [BurstCompile]
        struct Mapping_CalcConnectionVertexDataJob : IJob
        {
            public float gridSize;
            public float searchRadius;

            public float4x4 toP;

            public int vcnt;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<VirtualMeshBoneWeight> boneWeights;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> transformIds;
            [Unity.Collections.WriteOnly]
            public NativeArray<VertexAttribute> attributes;

            [Unity.Collections.ReadOnly]
            public NativeParallelMultiHashMap<int3, int> gridMap;
            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> proxyAttributes;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> proxyLocalPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<VirtualMeshBoneWeight> proxyBoneWeights;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> proxyTransformIds;

            [Unity.Collections.WriteOnly]
            public NativeArray<MappingWorkData> mappingWorkData;

            public void Execute()
            {
                for (int vindex = 0; vindex < vcnt; vindex++)
                {
                    float3 pos = MathUtility.TransformPoint(localPositions[vindex], toP);

                    VirtualMeshBoneWeight bw = boneWeights[vindex];
                    Debug.Assert(bw.IsValid);

                    int boneId = transformIds[bw.boneIndices[0]];


                    var nearVertex = new ExCostSortedList1(-1);
                    var weightVertex = new ExCostSortedList1(-1);
                    foreach (int3 grid in GridMap<int>.GetArea(pos, searchRadius, gridMap, gridSize))
                    {
                        if (gridMap.ContainsKey(grid) == false)
                            continue;

                        foreach (int tindex in gridMap.GetValuesForKey(grid))
                        {
                            var tpos = proxyLocalPositions[tindex];

                            float dist = math.distance(pos, tpos);
                            if (dist > searchRadius)
                                continue;

                            var tbw = proxyBoneWeights[tindex];
                            Debug.Assert(tbw.IsValid);
                            bool hasBone = false;
                            for (int j = 0; j < tbw.Count && hasBone == false; j++)
                            {
                                int tboneId = proxyTransformIds[tbw.boneIndices[j]];
                                if (tboneId == boneId)
                                    hasBone = true;
                            }

                            if (hasBone)
                            {
                                weightVertex.Add(dist, tindex);
                            }
                            {
                                nearVertex.Add(dist, tindex);
                            }
                        }
                    }

#if false
                    var connectionVertex = weightVertex.IsValid ? weightVertex : nearVertex;
#else
                    ExCostSortedList1 connectionVertex = nearVertex;
                    if (weightVertex.IsValid && weightVertex.Cost < nearVertex.Cost * 3.0f)
                    {
                        connectionVertex = weightVertex;
                    }
#endif

                    if (connectionVertex.IsValid == false)
                    {
                        attributes[vindex] = VertexAttribute.Invalid;
                        continue;
                    }

                    var connectionAttr = proxyAttributes[connectionVertex.Data];

                    if (connectionAttr.IsInvalid())
                    {
                        attributes[vindex] = VertexAttribute.Invalid;
                        continue;
                    }

                    var wdata = new MappingWorkData()
                    {
                        position = pos,
                        vertexIndex = vindex,
                        proxyVertexIndex = connectionVertex.Data,
                        proxyVertexDistance = connectionVertex.Cost,
                    };
                    mappingWorkData[vindex] = wdata;
                    attributes[vindex] = connectionAttr;
                }
            }
        }

        [BurstCompile]
        struct Mapping_CalcWeightJob : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<MappingWorkData> mappingWorkData;

            public NativeArray<VertexAttribute> attributes;
            [Unity.Collections.WriteOnly]
            public NativeArray<VirtualMeshBoneWeight> boneWeights;

            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> proxyAttributes;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> proxyLocalPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> proxyLocalNormals;
            [Unity.Collections.ReadOnly]
            public NativeArray<uint> proxyVertexToVertexIndexArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<ushort> proxyVertexToVertexDataArray;

            public void Execute(int vindex)
            {
                if (attributes[vindex].IsInvalid())
                    return;

                var wdata = mappingWorkData[vindex];
                int pindex = wdata.proxyVertexIndex;

#if false
                var pos = wdata.position;
                var ppos = proxyLocalPositions[pindex];
                var pnor = proxyLocalNormals[pindex];
                var v = pos - ppos;
                var vlen = math.length(v);
                if (vlen > 1e-06f)
                {
                    var pv = math.project(v, pnor);
                    var nlen = math.length(pv) * 0.5f;
                    pos = ppos + v * (vlen - nlen) / vlen;
                }
                float vertexDistance = math.distance(pos, ppos);
#endif
#if true
                var pos = wdata.position;
                var ppos = proxyLocalPositions[pindex];
                var pnor = proxyLocalNormals[pindex];
                var v = pos - ppos;
                pos = pos - math.project(v, pnor);
                float vertexDistance = math.distance(pos, ppos);
#endif
#if false
                float vertexDistance = wdata.proxyVertexDistance;
                var pos = wdata.position;
#endif


                float wradius = vertexDistance * 4.0f;
                var vertexDist = new ExCostSortedList4(-1);

                vertexDist.Add(vertexDistance, pindex);
                DataUtility.Unpack12_20(proxyVertexToVertexIndexArray[pindex], out var dcnt, out var dstart);
                for (int i = 0; i < dcnt; i++)
                {
                    int index2 = proxyVertexToVertexDataArray[dstart + i];
                    if (vertexDist.Contains(index2))
                        continue;

                    float3 tpos = proxyLocalPositions[index2];

                    float dist = math.distance(pos, tpos);

                    if (dist <= wradius)
                    {
                        vertexDist.Add(dist, index2);
                    }

                    DataUtility.Unpack12_20(proxyVertexToVertexIndexArray[index2], out var dcnt2, out var dstart2);
                    for (int j = 0; j < dcnt2; j++)
                    {
                        int index3 = proxyVertexToVertexDataArray[dstart2 + j];
                        if (index3 == pindex || index3 == index2)
                            continue;
                        if (vertexDist.Contains(index3))
                            continue;

                        tpos = proxyLocalPositions[index3];
                        dist = math.distance(pos, tpos);

                        if (dist <= wradius)
                        {
                            vertexDist.Add(dist, index3);
                        }
                    }
                }
                Debug.Assert(vertexDist.IsValid);

                float4 weights = CalcVertexWeights(vertexDist.costs);
                Debug.Assert(weights[0] > 0.0f);

                var bw = new VirtualMeshBoneWeight(vertexDist.data, weights);
                boneWeights[vindex] = bw;

                float fixedValue = 0;
                float moveValue = 0;
                int wcnt = bw.Count;
                for (int i = 0; i < wcnt; i++)
                {
                    pindex = bw.boneIndices[i];
                    var attr = proxyAttributes[pindex];
                    if (attr.IsMove())
                        moveValue += bw.weights[i];
                    else if (attr.IsFixed())
                        fixedValue += bw.weights[i];
                }
                attributes[vindex] = moveValue > fixedValue ? VertexAttribute.Move : VertexAttribute.Fixed;
            }
        }

        static float4 CalcVertexWeights(float4 distances)
        {
            Debug.Assert(distances[0] >= 0.0f);

#if false
            const float lengthCut = 0.5f;
            float cutdist = distances[0] * lengthCut;
            distances = distances - cutdist;
#endif

            distances = math.max(distances, 0);

#if true
            const float pow = 4.0f;
            distances = math.pow(distances, pow);
#endif

            float min = distances[0];
            for (int i = 0; i < 4; i++)
                distances[i] = distances[i] > 0.0f ? min / distances[i] : 0.0f;

            float sum = math.csum(distances);
            if (sum <= 0.0f)
            {
                return new float4(1, 0, 0, 0);
            }
            distances /= sum;

            const float removeWeight = 0.01f;
            for (int i = 3; i >= 1; i--)
            {
                if (distances[i] < removeWeight)
                    distances[i] = 0;
            }

            distances /= math.csum(distances);

            return distances;
        }
    }
}
