// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace MagicaCloth2
{
    public class SimpleDistanceReduction : StepReductionBase
    {
        private GridMap<int> gridMap;

        public SimpleDistanceReduction(
            string name,
            VirtualMesh mesh,
            ReductionWorkData workingData,
            float startMergeLength,
            float endMergeLength,
            int maxStep,
            bool dontMakeLine,
            float joinPositionAdjustment
            )
            : base($"SimpleDistanceReduction [{name}]", mesh, workingData, startMergeLength, endMergeLength, maxStep, dontMakeLine, joinPositionAdjustment)
        {
        }

        public override void Dispose()
        {
            base.Dispose();
            gridMap.Dispose();
        }

        protected override void StepInitialize()
        {
            base.StepInitialize();
            gridMap = new GridMap<int>(vmesh.VertexCount);
        }

        protected override void CustomReductionStep()
        {
            float gridSize = nowMergeLength * 2.0f;

            gridMap.GetMultiHashMap().Clear();

            var initGridJob = new InitGridJob()
            {
                vcnt = vmesh.VertexCount,
                gridSize = gridSize,
                localPositions = vmesh.localPositions.GetNativeArray(),
                joinIndices = workData.vertexJoinIndices,
                gridMap = gridMap.GetMultiHashMap(),
            };
            initGridJob.Run();

            var searchJob = new SearchJoinEdgeJob()
            {
                vcnt = vmesh.VertexCount,
                gridSize = gridSize,
                radius = nowMergeLength,
                localPositions = vmesh.localPositions.GetNativeArray(),
                joinIndices = workData.vertexJoinIndices,
                vertexToVertexMap = workData.vertexToVertexMap,
                gridMap = gridMap.GetMultiHashMap(),
                joinEdgeList = joinEdgeList,
            };
            searchJob.Run();
        }

        [BurstCompile]
        struct InitGridJob : IJob
        {
            public int vcnt;
            public float gridSize;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> joinIndices;

            public NativeParallelMultiHashMap<int3, int> gridMap;

            public void Execute()
            {
                for (int vindex = 0; vindex < vcnt; vindex++)
                {
                    if (joinIndices[vindex] >= 0)
                        continue;

                    GridMap<int>.AddGrid(localPositions[vindex], vindex, gridMap, gridSize);
                }
            }
        }

        [BurstCompile]
        struct SearchJoinEdgeJob : IJob
        {
            public int vcnt;
            public float gridSize;
            public float radius;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> joinIndices;

            [Unity.Collections.ReadOnly]
            public NativeParallelMultiHashMap<ushort, ushort> vertexToVertexMap;
            [Unity.Collections.ReadOnly]
            public NativeParallelMultiHashMap<int3, int> gridMap;

            [Unity.Collections.WriteOnly]
            public NativeList<JoinEdge> joinEdgeList;

            public void Execute()
            {
                for (int vindex = 0; vindex < vcnt; vindex++)
                {
                    if (joinIndices[vindex] >= 0)
                        continue;

                    float3 pos = localPositions[vindex];

                    float linkCount = math.max(vertexToVertexMap.CountValuesForKey((ushort)vindex) - 1, 1);

                    foreach (int3 grid in GridMap<int>.GetArea(pos, radius, gridMap, gridSize))
                    {
                        if (gridMap.ContainsKey(grid) == false)
                            continue;

                        foreach (int tindex in gridMap.GetValuesForKey(grid))
                        {
                            if (tindex == vindex)
                                continue;

                            float3 tpos = localPositions[tindex];
                            float dist = math.distance(pos, tpos);
                            if (dist > radius)
                                continue;

                            float tlinkCount = math.max(vertexToVertexMap.CountValuesForKey((ushort)tindex) - 1, 1);

                            float cost = dist * (1.0f + (linkCount + tlinkCount) / 2.0f);

                            var pair = new JoinEdge()
                            {
                                vertexPair = new int2(vindex, tindex),
                                cost = cost,
                            };
                            joinEdgeList.Add(pair);
                        }
                    }
                }
            }
        }
    }
}
