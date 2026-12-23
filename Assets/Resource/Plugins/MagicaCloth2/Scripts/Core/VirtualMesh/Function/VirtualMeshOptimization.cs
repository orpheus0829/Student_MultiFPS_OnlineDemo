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
        public void Optimization()
        {
            try
            {
                RemoveDuplicateTriangles();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                result.SetError(Define.Result.Optimize_Exception);
            }
        }

        void RemoveDuplicateTriangles()
        {
            if (TriangleCount < 2)
                return;

            using var edgeToTriangleList = new NativeParallelHashMap<int2, FixedList128Bytes<int>>(TriangleCount * 2, Allocator.Persistent);
            using var newTriangles = new NativeList<int3>(TriangleCount, Allocator.Persistent);

            using var useQuadSet = new NativeParallelHashSet<int4>(TriangleCount / 4, Allocator.Persistent);
            using var removeTriangleSet = new NativeParallelHashSet<int3>(TriangleCount / 4, Allocator.Persistent);

            var job1 = new Optimize_EdgeToTrianlgeJob()
            {
                tcnt = TriangleCount,
                triangles = triangles.GetNativeArray(),
                localPositions = localPositions.GetNativeArray(),
                edgeToTriangleList = edgeToTriangleList,
                newTriangles = newTriangles,

                useQuadSet = useQuadSet,
                removeTriangleSet = removeTriangleSet,
            };
            job1.Run();

            triangles?.Dispose();
            triangles = new ExSimpleNativeArray<int3>();
            if (newTriangles.Length > 0)
            {
                triangles.AddRange(newTriangles);
            }
        }

        [BurstCompile]
        struct Optimize_EdgeToTrianlgeJob : IJob
        {
            public int tcnt;
            [Unity.Collections.ReadOnly]
            public NativeArray<int3> triangles;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;

            public NativeParallelHashMap<int2, FixedList128Bytes<int>> edgeToTriangleList;
            [Unity.Collections.WriteOnly]
            public NativeList<int3> newTriangles;

            public NativeParallelHashSet<int4> useQuadSet;
            public NativeParallelHashSet<int3> removeTriangleSet;

            public void Execute()
            {
                for (int i = 0; i < tcnt; i++)
                {
                    int3 tri = triangles[i];
                    int2x3 edges = new int2x3(tri.xy, tri.yz, tri.zx);
                    for (int j = 0; j < 3; j++)
                    {
                        int2 edge = DataUtility.PackInt2(edges[j]);
                        if (edgeToTriangleList.ContainsKey(edge))
                        {
                            var tlist = edgeToTriangleList[edge];
                            tlist.MC2Set(i);
                            edgeToTriangleList[edge] = tlist;
                        }
                        else
                        {
                            var tlist = new FixedList128Bytes<int>();
                            tlist.MC2Set(i);
                            edgeToTriangleList.Add(edge, tlist);
                        }
                    }
                }


                foreach (var kv in edgeToTriangleList)
                {
                    int2 edge = kv.Key;
                    var px = localPositions[edge.x];
                    var py = localPositions[edge.y];
                    var tlist = kv.Value;
                    int tcnt = tlist.Length;
                    for (int i = 0; i < tcnt - 1; i++)
                    {
                        int3 tri1 = triangles[tlist[i]];
                        int z = DataUtility.RemainingData(tri1, edge);
                        var pz = localPositions[z];
                        for (int j = i + 1; j < tcnt; j++)
                        {
                            int3 tri2 = triangles[tlist[j]];
                            int w = DataUtility.RemainingData(tri2, edge);
                            var pw = localPositions[w];


                            float ang = math.degrees(MathUtility.TriangleAngle(px, py, pz, pw));


                            if (math.abs(ang) > Define.System.ProxyMeshTrianglePairAngle)
                                continue;

                            MathUtility.ClosestPtSegmentSegment(px, py, pz, pw, out var s, out var t, out _, out _);
                            if (s == 0.0f || s == 1.0f || t == 0.0f || t == 1.0f)
                                continue;

                            int4 quad = DataUtility.PackInt4(edge.x, edge.y, z, w);

                            if (useQuadSet.Contains(quad))
                            {
                                removeTriangleSet.Add(tri1);
                                removeTriangleSet.Add(tri2);
                            }
                            else
                            {
                                useQuadSet.Add(quad);
                            }
                        }
                    }
                }

                for (int i = 0; i < tcnt; i++)
                {
                    int3 tri = triangles[i];
                    if (removeTriangleSet.Contains(tri))
                        continue;

                    newTriangles.AddNoResize(tri);
                }
            }
        }

        bool CheckTwoTriangleOpen(in int3 tri1, in int3 tri2, in int2 edge, in float3 tri1n)
        {
            var sv0 = DataUtility.RemainingData(tri2, edge);
            var v = math.normalize(localPositions[sv0] - localPositions[edge.x]);
            return math.dot(tri1n, v) <= 0.0f;
        }

        float CalcTwoTriangleAngle(in int3 tri1, in int3 tri2, in int2 edge)
        {
            var sv1 = DataUtility.RemainingData(tri1, edge);
            var sv2 = DataUtility.RemainingData(tri2, edge);

            var va = localPositions[edge.y] - localPositions[edge.x];
            var vb = localPositions[sv1] - localPositions[edge.x];
            var vc = localPositions[sv2] - localPositions[edge.x];

            var n0 = math.cross(va, vb);
            var n1 = math.cross(vc, va);

            return math.degrees(MathUtility.Angle(n0, n1));
        }
    }
}
