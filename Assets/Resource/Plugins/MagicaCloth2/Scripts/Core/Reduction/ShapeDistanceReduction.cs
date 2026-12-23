// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace MagicaCloth2
{
    public class ShapeDistanceReduction : StepReductionBase
    {
        public ShapeDistanceReduction(
            string name,
            VirtualMesh mesh,
            ReductionWorkData workingData,
            float startMergeLength,
            float endMergeLength,
            int maxStep,
            bool dontMakeLine,
            float joinPositionAdjustment
            )
            : base($"ShapeReduction [{name}]", mesh, workingData, startMergeLength, endMergeLength, maxStep, dontMakeLine, joinPositionAdjustment)
        {
        }

        public override void Dispose()
        {
            base.Dispose();
        }

        protected override void StepInitialize()
        {
            base.StepInitialize();
        }

        protected override void CustomReductionStep()
        {
            var searchJob = new SearchJoinEdgeJob()
            {
                vcnt = vmesh.VertexCount,
                radius = nowMergeLength,
                dontMakeLine = dontMakeLine,
                localPositions = vmesh.localPositions.GetNativeArray(),
                joinIndices = workData.vertexJoinIndices,
                vertexToVertexMap = workData.vertexToVertexMap,
                joinEdgeList = joinEdgeList,
            };
            searchJob.Run();
        }

        [BurstCompile]
        struct SearchJoinEdgeJob : IJob
        {
            public int vcnt;
            public float radius;
            public bool dontMakeLine;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> joinIndices;
            [Unity.Collections.ReadOnly]
            public NativeParallelMultiHashMap<ushort, ushort> vertexToVertexMap;

            public NativeList<JoinEdge> joinEdgeList;

            public void Execute()
            {
                for (int vindex = 0; vindex < vcnt; vindex++)
                {
                    if (joinIndices[vindex] >= 0)
                        continue;

                    int vcnt = vertexToVertexMap.CountValuesForKey((ushort)vindex);
                    if (vcnt == 0)
                        continue;

                    float3 pos = localPositions[vindex];

                    float linkCount = math.max(vcnt - 1, 1);

                    float minCost = float.MaxValue;
                    int minVindex = -1;
                    foreach (ushort tvindex in vertexToVertexMap.GetValuesForKey((ushort)vindex))
                    {

                        float3 tpos = localPositions[tvindex];
                        float dist = math.distance(pos, tpos);
                        if (dist > radius)
                            continue;

                        float tlinkCount = math.max(vertexToVertexMap.CountValuesForKey(tvindex) - 1, 1);

                        if (CheckJoin2(vertexToVertexMap, vindex, tvindex, dontMakeLine) == false)
                            continue;

                        float cost = dist * (1.0f + (linkCount + tlinkCount) / 2.0f);

                        if (cost < minCost)
                        {
                            minCost = cost;
                            minVindex = tvindex;
                        }
                    }
                    if (minVindex >= 0)
                    {
                        var pair = new JoinEdge()
                        {
                            vertexPair = new int2(vindex, minVindex),
                            cost = minCost,
                        };
                        joinEdgeList.Add(pair);
                    }
                }
            }
        }
    }
}
