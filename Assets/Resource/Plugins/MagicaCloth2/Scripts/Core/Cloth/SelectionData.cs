// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace MagicaCloth2
{
    [System.Serializable]
    public class SelectionData : IValid
    {
        public float3[] positions;

        public VertexAttribute[] attributes;

        public float maxConnectionDistance;

        public bool userEdit = false;

        public SelectionData() { }

        public SelectionData(int cnt)
        {
            positions = new float3[cnt];
            attributes = new VertexAttribute[cnt];
        }

        public SelectionData(VirtualMesh vmesh, float4x4 transformMatrix)
        {
            if (vmesh != null && vmesh.VertexCount > 0)
            {
                using var posArray = new NativeArray<float3>(vmesh.localPositions.GetNativeArray(), Allocator.TempJob);
                var job = new TransformPositionJob()
                {
                    transformMatrix = transformMatrix,
                    localPositions = posArray,
                };
                job.Run(vmesh.VertexCount);

                positions = posArray.ToArray();
                attributes = vmesh.attributes.ToArray();
                maxConnectionDistance = vmesh.maxVertexDistance.Value;
            }
        }

        [BurstCompile]
        struct TransformPositionJob : IJobParallelFor
        {
            public float4x4 transformMatrix;
            public NativeArray<float3> localPositions;

            public void Execute(int index)
            {
                var pos = localPositions[index];
                pos = math.transform(transformMatrix, pos);
                localPositions[index] = pos;
            }
        }

        public int Count
        {
            get
            {
                return positions?.Length ?? 0;
            }
        }

        public bool IsValid()
        {
            if (positions == null || positions.Length == 0)
                return false;
            if (attributes == null || attributes.Length == 0)
                return false;
            if (positions.Length != attributes.Length)
                return false;

            return true;
        }

        public bool IsUserEdit() => userEdit;

        public SelectionData Clone()
        {
            var sdata = new SelectionData();
            sdata.positions = positions?.Clone() as float3[];
            sdata.attributes = attributes?.Clone() as VertexAttribute[];
            sdata.maxConnectionDistance = maxConnectionDistance;
            sdata.userEdit = userEdit;

            return sdata;
        }




        public bool Compare(SelectionData sdata)
        {

            if (positions?.Length != sdata.positions?.Length)
                return false;

            if (attributes?.Length != sdata.attributes?.Length)
                return false;

            if (userEdit != sdata.userEdit)
                return false;

            int cnt = attributes.Length;
            for (int i = 0; i < cnt; i++)
            {
                if (attributes[i] != sdata.attributes[i])
                    return false;
                if (positions[i].Equals(sdata.positions[i]) == false)
                    return false;
            }

            return true;
        }

        public void AddRange(float3[] addPositions, VertexAttribute[] addAttributes = null)
        {
            if (Count == 0)
            {
                positions = addPositions;
                attributes = addAttributes != null ? addAttributes : new VertexAttribute[addPositions.Length];
            }
            else
            {
                int cnt = Count;
                int addCnt = addPositions.Length;
                float3[] newPositions = new float3[cnt + addCnt];
                VertexAttribute[] newAttribues = new VertexAttribute[cnt + addCnt];

                Array.Copy(positions, 0, newPositions, 0, cnt);
                Array.Copy(addPositions, 0, newPositions, cnt, addCnt);

                Array.Copy(attributes, 0, newAttribues, 0, cnt);
                if (addAttributes != null)
                {
                    Array.Copy(addAttributes, 0, newAttribues, cnt, addCnt);
                }

                positions = newPositions;
                attributes = newAttribues;
            }
        }

        public void Fill(VertexAttribute attr)
        {
            Array.Fill(attributes, attr);
        }

        public NativeArray<float3> GetPositionNativeArray()
        {
            return new NativeArray<float3>(positions, Allocator.Persistent);
        }

        public NativeArray<float3> GetPositionNativeArray(float4x4 transformMatrix)
        {
            var posArray = GetPositionNativeArray();
            var job = new TransformPositionJob()
            {
                transformMatrix = transformMatrix,
                localPositions = posArray,
            };
            job.Run(Count);

            return posArray;
        }

        public NativeArray<VertexAttribute> GetAttributeNativeArray()
        {
            return new NativeArray<VertexAttribute>(attributes, Allocator.Persistent);
        }

        public static GridMap<int> CreateGridMapRun(
            float gridSize,
            in NativeArray<float3> positions,
            in NativeArray<VertexAttribute> attributes,
            bool move = true, bool fix = true, bool ignore = true, bool invalid = true
            )
        {
            var gridMap = new GridMap<int>(positions.Length);

            var job = new CreateGridMapJob()
            {
                move = move,
                fix = fix,
                ignore = ignore,
                invalid = invalid,
                gridMap = gridMap.GetMultiHashMap(),
                gridSize = gridSize,
                positions = positions,
                attribute = attributes,
            };
            job.Run();

            return gridMap;
        }

        [BurstCompile]
        struct CreateGridMapJob : IJob
        {
            public bool move;
            public bool fix;
            public bool ignore;
            public bool invalid;

            public NativeParallelMultiHashMap<int3, int> gridMap;
            public float gridSize;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> positions;
            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> attribute;

            public void Execute()
            {
                int cnt = positions.Length;
                for (int i = 0; i < cnt; i++)
                {
                    var attr = attribute[i];
                    if (move == false && attr.IsMove())
                        continue;
                    if (fix == false && attr.IsFixed())
                        continue;
                    if (invalid == false && attr.IsInvalid())
                        continue;

                    var pos = positions[i];

                    GridMap<int>.AddGrid(pos, i, gridMap, gridSize);
                }
            }
        }

        public void Merge(SelectionData from)
        {
            if (from.Count == 0)
                return;

            var cnt = Count + from.Count;
            var newPositions = new List<float3>(cnt);
            var newAttributes = new List<VertexAttribute>(cnt);
            if (positions != null)
                newPositions.AddRange(positions);
            if (attributes != null)
                newAttributes.AddRange(attributes);
            newPositions.AddRange(from.positions);
            newAttributes.AddRange(from.attributes);

            positions = newPositions.ToArray();
            attributes = newAttributes.ToArray();
            maxConnectionDistance = math.max(maxConnectionDistance, from.maxConnectionDistance);
            userEdit = userEdit || from.userEdit;
        }

        public void ConvertFrom(SelectionData from)
        {
            if (from.Count == 0)
                return;
            if (Count == 0)
                return;

            using var toPositions = GetPositionNativeArray();
            using var toAttributes = GetAttributeNativeArray();

            using var fromPositions = from.GetPositionNativeArray();
            using var fromAttributes = from.GetAttributeNativeArray();

            using var aabb = new NativeReference<AABB>(Allocator.TempJob);
            JobUtility.CalcAABBRun(toPositions, Count, aabb);
            float serachRadius = aabb.Value.MaxSideLength * 0.2f;
            serachRadius = math.max(serachRadius, Define.System.MinimumGridSize);

            float gridSize = serachRadius * 0.5f;
            using var gridMap = CreateGridMapRun(gridSize, fromPositions, fromAttributes);

            var job = new ConvertSelectionJob()
            {
                gridSize = gridSize,
                radius = serachRadius,
                toPositions = toPositions,
                toAttributes = toAttributes,
                gridMap = gridMap.GetMultiHashMap(),
                fromPositions = fromPositions,
                fromAttributes = fromAttributes,
            };
            job.Run(Count);

            positions = toPositions.ToArray();
            attributes = toAttributes.ToArray();
        }

        [BurstCompile]
        struct ConvertSelectionJob : IJobParallelFor
        {
            public float gridSize;
            public float radius;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> toPositions;
            [Unity.Collections.WriteOnly]
            public NativeArray<VertexAttribute> toAttributes;

            [Unity.Collections.ReadOnly]
            public NativeParallelMultiHashMap<int3, int> gridMap;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> fromPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> fromAttributes;

            public void Execute(int vindex)
            {
                float3 pos = toPositions[vindex];

                VertexAttribute attr = VertexAttribute.Invalid;

                float minDist = float.MaxValue;
                foreach (int3 grid in GridMap<int>.GetArea(pos, radius, gridMap, gridSize))
                {
                    if (gridMap.ContainsKey(grid) == false)
                        continue;

                    foreach (int tindex in gridMap.GetValuesForKey(grid))
                    {
                        float3 tpos = fromPositions[tindex];
                        float dist = math.distance(pos, tpos);
                        if (dist > radius)
                            continue;
                        if (dist > minDist)
                            continue;

                        minDist = dist;
                        attr = fromAttributes[tindex];
                    }
                }

                toAttributes[vindex] = attr;
            }
        }
    }
}
