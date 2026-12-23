// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public partial class VirtualMesh
    {
        public void ConvertProxyMesh(
            ClothSerializeData sdata,
            TransformRecord clothTransformRecord,
            List<TransformRecord> customSkinningBoneRecords,
            TransformRecord normalAdjustmentTransformRecord
            )
        {
            try
            {
                if (IsError)
                {
                    throw new MagicaClothProcessingException();
                }

                if (sdata.customSkinningSetting.enable && sdata.IsBoneSpring() == false)
                {
                    SetCustomSkinningBones(clothTransformRecord, customSkinningBoneRecords);
                }

                vertexToTriangles = new NativeArray<FixedList32Bytes<uint>>(VertexCount, Allocator.Persistent);

                vertexBindPosePositions = new NativeArray<float3>(VertexCount, Allocator.Persistent);
                vertexBindPoseRotations = new NativeArray<quaternion>(VertexCount, Allocator.Persistent);

                vertexToTransformRotations = new NativeArray<quaternion>(VertexCount, Allocator.Persistent);
                JobUtility.FillRun(vertexToTransformRotations, VertexCount, quaternion.identity);

                using var vertexDataBuilder = new MultiDataBuilder<ushort>(VertexCount, VertexCount * 4);
                using var edgeSet = new NativeParallelHashSet<int2>(VertexCount * 2, Allocator.Persistent);
                if (TriangleCount > 0)
                {
                    var calcTriangleVertexToVertexJob = new Proxy_CalcVertexToVertexFromTriangleJob()
                    {
                        triangleCount = TriangleCount,
                        triangles = triangles.GetNativeArray(),
                        vertexToVertexMap = vertexDataBuilder.Map,
                        edgeSet = edgeSet,
                    };
                    calcTriangleVertexToVertexJob.Run();
                }
                if (LineCount > 0)
                {
                    var calcLineVertexToVertexJob = new Proxy_CalcVertexToVertexFromLineJob()
                    {
                        lineCount = LineCount,
                        lines = lines.GetNativeArray(),
                        vertexToVertexMap = vertexDataBuilder.Map,
                        edgeSet = edgeSet,
                    };
                    calcLineVertexToVertexJob.Run();
                }

                edges = edgeSet.ToNativeArray(Allocator.Persistent);

                vertexDataBuilder.ToNativeArray(out vertexToVertexIndexArray, out vertexToVertexDataArray);

#if false
                for (int i = 0; i < VertexCount; i++)
                {
                    uint pack = vertexToVertexIndexArray[i];
                    int cnt = DataUtility.Unpack10_22Hi(pack);
                    Debug.Assert(cnt > 0);
                    Debug.Log($"[{i}] cnt:{cnt}");
                }
#endif
#if false
                var convertInvalidJob = new Proxy_ConvertInvalidToFixedJob()
                {
                    attributes = attributes.GetNativeArray(),
                    vertexToVertexIndexArray = vertexToVertexIndexArray,
                    vertexToVertexDataArray = vertexToVertexDataArray,
                };
                convertInvalidJob.Run(VertexCount);
#endif

                if (TriangleCount > 0)
                {
                    edgeToTriangles = new NativeParallelMultiHashMap<int2, ushort>(TriangleCount * 2, Allocator.Persistent);
                    var calcEdgeToTriangleJob = new Proxy_CalcEdgeToTriangleJob()
                    {
                        tcnt = TriangleCount,
                        triangles = triangles.GetNativeArray(),
                        edgeToTriangles = edgeToTriangles,
                    };
                    calcEdgeToTriangleJob.Run();

                    using var triNormals = new NativeArray<float3>(TriangleCount, Allocator.Persistent);
                    var calcTriangleNormalJob = new Proxy_CalcTriangleNormalJob()
                    {
                        triangles = triangles.GetNativeArray(),
                        localPositins = localPositions.GetNativeArray(),
                        triangleNormals = triNormals,
                    };
                    calcTriangleNormalJob.Run(TriangleCount);

                    OptimizeTriangleDirection(triNormals, Define.System.SameSurfaceAngle);

                    using var triTangents = new NativeArray<float3>(TriangleCount, Allocator.Persistent);
                    var calcTriangleTangentJob = new Proxy_CalcTriangleTangentJob()
                    {
                        triangles = triangles.GetNativeArray(),
                        localPositins = localPositions.GetNativeArray(),
                        uv = uv.GetNativeArray(),
                        triangleTangents = triTangents,
                    };
                    calcTriangleTangentJob.Run(TriangleCount);

                    var createVertexToTriangleJob = new Proxy_CreateVertexToTrianglesJob()
                    {
                        triangles = triangles.GetNativeArray(),
                        vertexToTriangles = vertexToTriangles,
                    };
                    createVertexToTriangleJob.Run();

                    var organizeVertexToTriangleJob = new Proxy_OrganizeVertexToTrianglsJob()
                    {
                        vertexToTriangles = vertexToTriangles,
                        triangleNormals = triNormals,
                        triangleTangents = triTangents,
                        attributes = attributes.GetNativeArray(),
                    };
                    organizeVertexToTriangleJob.Run(VertexCount);

                    var calcVertexNormalTangentBindposeJob = new Proxy_CalcVertexNormalTangentFromTriangleJob()
                    {
                        triangleNormals = triNormals,
                        triangleTangents = triTangents,
                        vertexToTriangles = vertexToTriangles,
                        localNormals = localNormals.GetNativeArray(),
                        localTangents = localTangents.GetNativeArray(),
                    };
                    calcVertexNormalTangentBindposeJob.Run(VertexCount);
                }
                else
                {
                    edgeToTriangles = new NativeParallelMultiHashMap<int2, ushort>(1, Allocator.Persistent);
                }

                ProxyCreateFixedListAndAABB();

                if (isBoneCloth)
                {
                    CreateTransformBaseLine();
                }
                else
                {
                    CreateMeshBaseLine();
                }

                ProxyNormalAdjustment(sdata, normalAdjustmentTransformRecord);

                if (isBoneCloth)
                {
                    var calcVertexToTransformJob = new Proxy_CalcVertexToTransformJob()
                    {
                        invRot = initInverseRotation,
                        localNormals = localNormals.GetNativeArray(),
                        localTangents = localTangents.GetNativeArray(),
                        vertexToTransformRotations = vertexToTransformRotations,
                        transformRotations = transformData.rotationArray.GetNativeArray(),
                    };
                    calcVertexToTransformJob.Run(VertexCount);
                }

                var calcVertexBindposeJob = new Proxy_CalcVertexBindPoseJob2()
                {
                    localPositions = localPositions.GetNativeArray(),
                    localNormals = localNormals.GetNativeArray(),
                    localTangents = localTangents.GetNativeArray(),
                    vertexBindPosePositions = vertexBindPosePositions,
                    vertexBindPoseRotations = vertexBindPoseRotations,
                };
                calcVertexBindposeJob.Run(VertexCount);

                edgeFlags = new NativeArray<ExBitFlag8>(EdgeCount, Allocator.Persistent);
                if (EdgeCount > 0)
                {
                    var createEdgeFlagJob = new Proxy_CreateEdgeFlagJob()
                    {
                        edges = edges,
                        edgeToTriangles = edgeToTriangles,
                        edgeFlags = edgeFlags,
                    };
                    createEdgeFlagJob.Run(EdgeCount);
                }

                CreateBaseLinePose();

                CreateVertexRootAndDepth();


                if (sdata.customSkinningSetting.enable && sdata.IsBoneSpring() == false)
                {
                    CreateCustomSkinning(sdata.customSkinningSetting, customSkinningBoneRecords);
                }

                if (isBoneCloth)
                    meshType = MeshType.ProxyBoneMesh;
                else
                    meshType = MeshType.ProxyMesh;
            }
            catch (MagicaClothProcessingException)
            {
                if (result.IsError() == false)
                    result.SetError(Define.Result.ProxyMesh_UnknownError);
                result.DebugLog();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                result.SetError(Define.Result.ProxyMesh_Exception);
            }
            finally
            {
            }
        }

#if false
        [BurstCompile]
        struct Proxy_ConvertInvalidToFixedJob : IJobParallelFor
        {
            public NativeArray<VertexAttribute> attributes;
            [Unity.Collections.ReadOnly]
            public NativeArray<uint> vertexToVertexIndexArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<ushort> vertexToVertexDataArray;

            public void Execute(int vindex)
            {
                var attr = attributes[vindex];

                if (attr.IsInvalid())
                {
                    var pack = vertexToVertexIndexArray[vindex];
                    DataUtility.Unpack10_22(pack, out var dcnt, out var dstart);
                    for (int i = 0; i < dcnt; i++)
                    {
                        int tvindex = vertexToVertexDataArray[dstart + i];
                        var tattr = attributes[tvindex];
                        if (tattr.IsMove())
                        {
                            attr.SetFlag(VertexAttribute.Flag_Ignore, true);
                            attr.SetFlag(VertexAttribute.Flag_Fixed, true);
                            attributes[vindex] = attr;
                            return;
                        }
                    }
                }
            }
        }
#endif

        void ProxyNormalAdjustment(ClothSerializeData sdata, TransformRecord normalAdjustmentTransformRecord)
        {
            int vcnt = VertexCount;
            if (vcnt == 0)
                return;

            normalAdjustmentRotations = new NativeArray<quaternion>(vcnt, Allocator.Persistent);
            JobUtility.FillRun(normalAdjustmentRotations, vcnt, quaternion.identity);

            var mode = sdata.normalAlignmentSetting.alignmentMode;
            if (mode == NormalAlignmentSettings.AlignmentMode.None)
                return;

            if (mode == NormalAlignmentSettings.AlignmentMode.BoundingBoxCenter || mode == NormalAlignmentSettings.AlignmentMode.Transform)
            {
                float3 center;
                if (mode == NormalAlignmentSettings.AlignmentMode.BoundingBoxCenter)
                {
                    center = boundingBox.Value.Center;
                }
                else
                {
                    center = math.transform(initWorldToLocal, normalAdjustmentTransformRecord.position);
                }

                var job1 = new ProxyNormalRadiationAdjustmentJob()
                {
                    center = center,
                    localPositions = localPositions.GetNativeArray(),

                    localNormals = localNormals.GetNativeArray(),
                    localTangents = localTangents.GetNativeArray(),
                    normalAdjustmentRotations = normalAdjustmentRotations,
                };
                job1.Run(vcnt);
            }
        }

        [BurstCompile]
        struct ProxyNormalRadiationAdjustmentJob : IJobParallelFor
        {
            public float3 center;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;

            public NativeArray<float3> localNormals;
            public NativeArray<float3> localTangents;
            [Unity.Collections.WriteOnly]
            public NativeArray<quaternion> normalAdjustmentRotations;

            public void Execute(int vindex)
            {
                var lpos = localPositions[vindex];
                var v = lpos - center;
                if (math.length(v) < Define.System.Epsilon)
                    return;

                var n = math.normalize(v);

                var ln = localNormals[vindex];
                var lt = localTangents[vindex];
                var lrot = MathUtility.ToRotation(ln, lt);

                float dot = math.dot(n, lt);
                if (dot < 0.99f)
                {
                    float3 bn = math.normalize(math.cross(n, lt));
                    lt = math.normalize(math.cross(bn, n));
                }
                else
                {
                    var lbn = math.normalize(math.cross(ln, lt));
                    lt = math.normalize(math.cross(lbn, n));
                }

                localNormals[vindex] = n;
                localTangents[vindex] = lt;
                var nrot = MathUtility.ToRotation(n, lt);

                normalAdjustmentRotations[vindex] = math.mul(math.inverse(lrot), nrot);
            }
        }

        void ProxyCreateFixedListAndAABB()
        {
            localCenterPosition = new NativeReference<float3>(0, Allocator.Persistent);

            using var fixedList = new NativeList<ushort>(VertexCount / 20 + 1, Allocator.TempJob);
            var job = new ProxyCreateFixedListAndAABBJob()
            {
                vcnt = VertexCount,
                attributes = attributes.GetNativeArray(),
                localPositions = localPositions.GetNativeArray(),
                vertexToVertexIndexArray = vertexToVertexIndexArray,
                vertexToVertexDataArray = vertexToVertexDataArray,

                outAABB = boundingBox,
                fixedList = fixedList,
                localCenterPosition = localCenterPosition,
            };
            job.Run();

            if (fixedList.Length > 0)
            {
#if MC2_COLLECTIONS_200
                centerFixedList = fixedList.AsArray().ToArray();
#else
                centerFixedList = fixedList.ToArray();
#endif
            }
        }

        [BurstCompile]
        struct ProxyCreateFixedListAndAABBJob : IJob
        {
            public int vcnt;
            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> attributes;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<uint> vertexToVertexIndexArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<ushort> vertexToVertexDataArray;

            [Unity.Collections.WriteOnly]
            public NativeReference<AABB> outAABB;
            [Unity.Collections.WriteOnly]
            public NativeList<ushort> fixedList;
            [Unity.Collections.WriteOnly]
            public NativeReference<float3> localCenterPosition;

            public void Execute()
            {
                fixedList.Clear();

                float3 lcenpos = 0;
                int fixcnt = 0;

                int cnt = 0;
                float3 min = float.MaxValue;
                float3 max = float.MinValue;
                for (int i = 0; i < vcnt; i++)
                {
                    var lpos = localPositions[i];

                    if (attributes[i].IsMove() == false)
                    {
                        var pack = vertexToVertexIndexArray[i];
                        DataUtility.Unpack12_20(pack, out var dcnt, out var dstart);
                        int j = 0;
                        for (; j < dcnt; j++)
                        {
                            int tindex = vertexToVertexDataArray[dstart + j];
                            if (attributes[tindex].IsMove())
                            {
                                break;
                            }
                        }
                        if (j == dcnt && dcnt > 0)
                            continue;

                        fixedList.Add((ushort)i);

                        lcenpos += lpos;
                        fixcnt++;
                    }

                    min = math.min(min, lpos);
                    max = math.max(max, lpos);
                    cnt++;
                }

                outAABB.Value = cnt > 0 ? new AABB(min, max) : new AABB();

                if (fixcnt > 0)
                    lcenpos = lcenpos / fixcnt;
                localCenterPosition.Value = lcenpos;
            }
        }


        void OptimizeTriangleDirection(NativeArray<float3> triangleNormals, float sameSurfaceAngle)
        {
            if (TriangleCount == 0)
                return;

            int startIndex = 0;
            var useTriSet = new HashSet<int>();
            var triQueue = new Queue<int>(TriangleCount / 2);
            var layerList = new List<int>(TriangleCount);
            while (startIndex < TriangleCount)
            {
                if (useTriSet.Contains(startIndex))
                {
                    startIndex++;
                    continue;
                }
                useTriSet.Add(startIndex);
                triQueue.Clear();
                triQueue.Enqueue(startIndex);
                layerList.Clear();
                int openCount = 0;
                int closeCount = 0;


                while (triQueue.Count > 0)
                {
                    int tindex = triQueue.Dequeue();
                    var n = triangleNormals[tindex];
                    int3 tri = triangles[tindex];
                    layerList.Add(tindex);


                    int2x3 edges = new int2x3(
                        DataUtility.PackInt2(tri.xy),
                        DataUtility.PackInt2(tri.yz),
                        DataUtility.PackInt2(tri.zx)
                        );
                    for (int i = 0; i < 3; i++)
                    {
                        int2 edge = edges[i];

                        if (edgeToTriangles.ContainsKey(edge) == false)
                            continue;

                        foreach (var data in edgeToTriangles.GetValuesForKey(edge))
                        {
                            int tindex2 = data;

                            if (useTriSet.Contains(tindex2))
                                continue;

                            int3 tri2 = triangles[tindex2];
                            var n2 = triangleNormals[tindex2];
                            float ang = CalcTwoTriangleAngle(tri, tri2, edge);

                            if (ang > sameSurfaceAngle)
                                continue;

                            if (math.dot(n, n2) < 0.0f)
                            {
                                tri2 = MathUtility.FlipTriangle(tri2);
                                triangles[tindex2] = tri2;
                                triangleNormals[tindex2] = -n2;
                            }

                            if (CheckTwoTriangleOpen(tri, tri2, edge, n))
                                openCount++;
                            else
                                closeCount++;

                            useTriSet.Add(tindex2);
                            triQueue.Enqueue(tindex2);
                        }
                    }
                }

                if (closeCount > openCount)
                {
                    foreach (int tindex in layerList)
                    {
                        triangles[tindex] = MathUtility.FlipTriangle(triangles[tindex]);
                        triangleNormals[tindex] = -triangleNormals[tindex];
                    }
                }
            }
        }


        [BurstCompile]
        struct Proxy_CalcTriangleNormalJob : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<int3> triangles;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositins;

            [Unity.Collections.WriteOnly]
            public NativeArray<float3> triangleNormals;

            public void Execute(int tindex)
            {
                int3 tri = triangles[tindex];

                var p0 = localPositins[tri.x];
                var p1 = localPositins[tri.y];
                var p2 = localPositins[tri.z];
                var n = MathUtility.TriangleNormal(p0, p1, p2);
                triangleNormals[tindex] = n;
            }
        }

        [BurstCompile]
        struct Proxy_CalcTriangleTangentJob : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<int3> triangles;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositins;
            [Unity.Collections.ReadOnly]
            public NativeArray<float2> uv;

            [Unity.Collections.WriteOnly]
            public NativeArray<float3> triangleTangents;

            public void Execute(int tindex)
            {
                int3 tri = triangles[tindex];

                var p0 = localPositins[tri.x];
                var p1 = localPositins[tri.y];
                var p2 = localPositins[tri.z];
                var uv0 = uv[tri.x];
                var uv1 = uv[tri.y];
                var uv2 = uv[tri.z];
                var tan = MathUtility.TriangleTangent(p0, p1, p2, uv0, uv1, uv2);
                Develop.Assert(math.lengthsq(tan) > 0.0f);
                triangleTangents[tindex] = tan;
            }
        }

        [BurstCompile]
        unsafe struct Proxy_CreateVertexToTrianglesJob : IJob
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<int3> triangles;

            public NativeArray<FixedList32Bytes<uint>> vertexToTriangles;

            public void Execute()
            {
                var ptr = (FixedList32Bytes<uint>*)vertexToTriangles.GetUnsafePtr();

                int tcnt = triangles.Length;
                for (uint tindex = 0; tindex < tcnt; tindex++)
                {
                    int3 tri = triangles[(int)tindex];

                    var vset_x = (ptr + tri.x);
                    var vset_y = (ptr + tri.y);
                    var vset_z = (ptr + tri.z);

                    if (vset_x->Length < 7)
                        vset_x->MC2Set(tindex);
                    if (vset_y->Length < 7)
                        vset_y->MC2Set(tindex);
                    if (vset_z->Length < 7)
                        vset_z->MC2Set(tindex);
                }
            }
        }

        [BurstCompile]
        struct Proxy_OrganizeVertexToTrianglsJob : IJobParallelFor
        {
            public NativeArray<FixedList32Bytes<uint>> vertexToTriangles;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> triangleNormals;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> triangleTangents;

            public NativeArray<VertexAttribute> attributes;

            public void Execute(int vindex)
            {
                var tset = vertexToTriangles[vindex];
                int tcnt = tset.Length;
                if (tcnt == 0)
                    return;

                var attr = attributes[vindex];
                attr.SetFlag(VertexAttribute.Flag_Triangle, true);
                attributes[vindex] = attr;

                float3 finalNormal = 0;
                float3 finalTangent = 0;
                for (int i = 0; i < tcnt; i++)
                {
                    int tindex = (int)tset[i];
                    finalNormal += triangleNormals[tindex];
                    finalTangent += triangleTangents[tindex];
                }


                if (math.length(finalNormal) < 0.5f)
                {
                    float maxDist = -1;
                    finalNormal = 0;

                    for (int i = 0; i < tcnt; i++)
                    {
                        int tindex1 = (int)tset[i];
                        float3 n = 0;
                        float3 tn1 = triangleNormals[tindex1];

                        for (int j = 0; j < tcnt; j++)
                        {
                            int tindex2 = (int)tset[j];
                            if (tindex2 == tindex1)
                                continue;

                            float3 tn2 = triangleNormals[tindex2];
                            if (math.dot(tn1, tn2) >= 0.0f)
                                n += tn2;
                            else
                                n += -tn2;
                        }

                        float ndist = math.lengthsq(n);
                        if (ndist > maxDist)
                        {
                            maxDist = ndist;
                            finalNormal = tn1;
                        }
                    }
                }
                else
                {
                    finalNormal = math.normalize(finalNormal);
                }

                if (math.length(finalTangent) < 0.5f)
                {
                    float maxDist = -1;
                    finalTangent = 0;

                    for (int i = 0; i < tcnt; i++)
                    {
                        int tindex1 = (int)tset[i];
                        float3 n = 0;
                        float3 tt1 = triangleTangents[tindex1];

                        for (int j = 0; j < tcnt; j++)
                        {
                            int tindex2 = (int)tset[j];
                            if (tindex2 == tindex1)
                                continue;

                            float3 tt2 = triangleTangents[tindex2];
                            if (math.dot(tt1, tt2) >= 0.0f)
                                n += tt2;
                            else
                                n += -tt2;
                        }

                        float ndist = math.lengthsq(n);
                        if (ndist > maxDist)
                        {
                            maxDist = ndist;
                            finalTangent = tt1;
                        }
                    }
                }
                else
                {
                    finalTangent = math.normalize(finalTangent);
                }

                for (int i = 0; i < tcnt; i++)
                {
                    int tindex = (int)tset[i];

                    float3 tn = triangleNormals[tindex];
                    float3 tt = triangleTangents[tindex];

                    int flipFlag = 0;
                    if (math.dot(finalNormal, tn) < 0.0f)
                        flipFlag |= 0x1;
                    if (math.dot(finalTangent, tt) < 0.0f)
                        flipFlag |= 0x2;

                    tset[i] = DataUtility.Pack12_20(flipFlag, tindex);
                }


                vertexToTriangles[vindex] = tset;
            }
        }

        [BurstCompile]
        struct Proxy_CalcVertexNormalTangentFromTriangleJob : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> triangleNormals;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> triangleTangents;

            [Unity.Collections.ReadOnly]
            public NativeArray<FixedList32Bytes<uint>> vertexToTriangles;
            public NativeArray<float3> localNormals;
            public NativeArray<float3> localTangents;

            public void Execute(int vindex)
            {
                var tset = vertexToTriangles[vindex];
                int tcnt = tset.Length;
                if (tcnt > 0)
                {
                    float3 nor = 0;
                    float3 tan = 0;

                    for (int i = 0; i < tcnt; i++)
                    {
                        uint data = tset[i];
                        int flipFlag = DataUtility.Unpack12_20Hi(data);
                        int tindex = DataUtility.Unpack12_20Low(data);

                        nor += triangleNormals[tindex] * ((flipFlag & 0x1) == 0 ? 1 : -1);
                        tan += triangleTangents[tindex] * ((flipFlag & 0x2) == 0 ? 1 : -1);



                    }

                    nor = math.normalize(nor);

                    float3 binor = math.normalize(math.cross(nor, tan));

                    localNormals[vindex] = nor;
                    localTangents[vindex] = binor;
                }
            }
        }

        [BurstCompile]
        struct Proxy_CalcVertexToTransformJob : IJobParallelFor
        {
            public quaternion invRot;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localNormals;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localTangents;
            [Unity.Collections.WriteOnly]
            public NativeArray<quaternion> vertexToTransformRotations;

            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> transformRotations;

            public void Execute(int vindex)
            {
                var trot = math.mul(invRot, transformRotations[vindex]);

                var vrot = MathUtility.ToRotation(localNormals[vindex], localTangents[vindex]);

                var toRot = math.mul(math.inverse(vrot), trot);

                vertexToTransformRotations[vindex] = toRot;
            }
        }

        [BurstCompile]
        struct Proxy_CalcEdgeToTriangleJob : IJob
        {
            public int tcnt;
            [Unity.Collections.ReadOnly]
            public NativeArray<int3> triangles;
            public NativeParallelMultiHashMap<int2, ushort> edgeToTriangles;

            public void Execute()
            {
                for (int i = 0; i < tcnt; i++)
                {
                    var tri = triangles[i];
                    int2x3 edges = new int2x3(
                        DataUtility.PackInt2(tri.xy),
                        DataUtility.PackInt2(tri.yz),
                        DataUtility.PackInt2(tri.zx)
                        );
                    for (int j = 0; j < 3; j++)
                    {
                        int2 edge = edges[j];
                        edgeToTriangles.MC2UniqueAdd(edge, (ushort)i);
                    }
                }
            }
        }

        [BurstCompile]
        struct Proxy_CalcVertexBindPoseJob2 : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localNormals;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localTangents;

            [Unity.Collections.WriteOnly]
            public NativeArray<float3> vertexBindPosePositions;
            [Unity.Collections.WriteOnly]
            public NativeArray<quaternion> vertexBindPoseRotations;

            public void Execute(int vindex)
            {
                float3 lpos = localPositions[vindex];
                var lnor = localNormals[vindex];
                var ltan = localTangents[vindex];

                quaternion rot = MathUtility.ToRotation(lnor, ltan);
                vertexBindPosePositions[vindex] = -lpos;
                vertexBindPoseRotations[vindex] = math.inverse(rot);
            }
        }

        [BurstCompile]
        struct Proxy_CalcVertexToVertexFromTriangleJob : IJob
        {
            public int triangleCount;

            [Unity.Collections.ReadOnly]
            public NativeArray<int3> triangles;
            public NativeParallelMultiHashMap<int, ushort> vertexToVertexMap;
            public NativeParallelHashSet<int2> edgeSet;

            public void Execute()
            {
                for (int i = 0; i < triangleCount; i++)
                {
                    int3 tri = triangles[i];

                    ushort x = (ushort)tri.x;
                    ushort y = (ushort)tri.y;
                    ushort z = (ushort)tri.z;

                    vertexToVertexMap.MC2UniqueAdd(tri.x, y);
                    vertexToVertexMap.MC2UniqueAdd(tri.x, z);
                    vertexToVertexMap.MC2UniqueAdd(tri.y, x);
                    vertexToVertexMap.MC2UniqueAdd(tri.y, z);
                    vertexToVertexMap.MC2UniqueAdd(tri.z, x);
                    vertexToVertexMap.MC2UniqueAdd(tri.z, y);

                    edgeSet.Add(DataUtility.PackInt2(tri.xy));
                    edgeSet.Add(DataUtility.PackInt2(tri.yz));
                    edgeSet.Add(DataUtility.PackInt2(tri.zx));
                }
            }
        }

        [BurstCompile]
        struct Proxy_CalcVertexToVertexFromLineJob : IJob
        {
            public int lineCount;

            [Unity.Collections.ReadOnly]
            public NativeArray<int2> lines;
            public NativeParallelMultiHashMap<int, ushort> vertexToVertexMap;
            public NativeParallelHashSet<int2> edgeSet;

            public void Execute()
            {
                for (int i = 0; i < lineCount; i++)
                {
                    int2 line = lines[i];

                    vertexToVertexMap.MC2UniqueAdd(line.x, (ushort)line.y);
                    vertexToVertexMap.MC2UniqueAdd(line.y, (ushort)line.x);

                    edgeSet.Add(DataUtility.PackInt2(line));
                }
            }
        }

        [BurstCompile]
        struct Proxy_CreateEdgeFlagJob : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<int2> edges;
            [Unity.Collections.ReadOnly]
            public NativeParallelMultiHashMap<int2, ushort> edgeToTriangles;

            [Unity.Collections.WriteOnly]
            public NativeArray<ExBitFlag8> edgeFlags;

            public void Execute(int eindex)
            {
                var flag = new ExBitFlag8();

                var edge = edges[eindex];
                if (edgeToTriangles.ContainsKey(edge))
                {
                    if (edgeToTriangles.CountValuesForKey(edge) <= 1)
                    {
                        flag.SetFlag(EdgeFlag_Cut, true);
                    }
                }

                edgeFlags[eindex] = flag;
            }
        }

        struct SkinningBoneInfo
        {
            public int parentTransformIndex;
            public float3 parentPos;
            public int childTransformIndex;
            public float3 childPos;
        }

        void CreateCustomSkinning(CustomSkinningSettings setting, List<TransformRecord> bones)
        {
            if (CustomSkinningBoneCount == 0)
                return;

            using var boneInfoList = new NativeList<SkinningBoneInfo>(CustomSkinningBoneCount * 2, Allocator.Persistent);
            for (int i = 0; i < CustomSkinningBoneCount; i++)
            {
                int tindex = customSkinningBoneIndices[i];
                if (tindex == -1)
                    continue;

#if MC2_CUSTOM_SKINNING_V1
                int pid = bones[i].pid;
                if (pid == 0)
                    continue;
                int pindex = bones.FindIndex(x => x.id == pid);
                if (pindex < 0)
                    continue;

                var info = new SkinningBoneInfo();
                info.parentTransformIndex = customSkinningBoneIndices[pindex];
                info.parentPos = bones[pindex].localPosition;
                info.childTransformIndex = tindex;
                info.childPos = bones[i].localPosition;

                if (math.distance(info.parentPos, info.childPos) < Define.System.Epsilon)
                    continue;
#else
                var info = new SkinningBoneInfo();
                info.childTransformIndex = tindex;
                info.childPos = bones[i].localPosition;
#endif

                boneInfoList.Add(info);
            }
            if (boneInfoList.Length == 0)
                return;

#if MC2_CUSTOM_SKINNING_V1
            var job = new Proxy_CalcCustomSkinningWeightsJob()
            {
                isBoneCloth = isBoneCloth,
                angularAttenuation = Define.System.CustomSkinningAngularAttenuation,
                distanceReduction = Define.System.CustomSkinningDistanceReduction,
                distancePow = Define.System.CustomSkinningDistancePow,

                attributes = attributes.GetNativeArray(),
                localPositions = localPositions.GetNativeArray(),
                boneInfoList = boneInfoList,
                boneWeights = boneWeights.GetNativeArray(),
            };
#else
            var job = new Proxy_CalcCustomSkinningWeightsJobV2()
            {
                isBoneCloth = isBoneCloth,
                angularAttenuation = Define.System.CustomSkinningAngularAttenuation,
                distanceReduction = Define.System.CustomSkinningDistanceReduction,
                distancePow = Define.System.CustomSkinningDistancePow,

                attributes = attributes.GetNativeArray(),
                localPositions = localPositions.GetNativeArray(),
                boneInfoList = boneInfoList,
                boneWeights = boneWeights.GetNativeArray(),
            };
#endif
            job.Run(VertexCount);
        }

#if !MC2_CUSTOM_SKINNING_V1
        [BurstCompile]
        struct Proxy_CalcCustomSkinningWeightsJobV2 : IJobParallelFor
        {
            public bool isBoneCloth;
            public float angularAttenuation;
            public float distanceReduction;
            public float distancePow;

            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> attributes;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeList<SkinningBoneInfo> boneInfoList;
            [Unity.Collections.WriteOnly]
            public NativeArray<VirtualMeshBoneWeight> boneWeights;

            public void Execute(int vindex)
            {
                if (attributes[vindex].IsDontMove())
                    return;

                var lpos = localPositions[vindex];

                var costList = new ExCostSortedList4(-1);
                int bcnt = boneInfoList.Length;
                for (int i = 0; i < bcnt; i++)
                {
                    var binfo = boneInfoList[i];
                    var bpos = binfo.childPos;
                    int boneIndex = binfo.childTransformIndex;

                    var v = lpos - bpos;
                    float dist = math.length(v);

                    int nowIndex = costList.indexOf(boneIndex);
                    if (nowIndex >= 0)
                    {
                        if (dist < costList.costs[nowIndex])
                        {
                            costList.RemoveItem(boneIndex);
                            costList.Add(dist, boneIndex);
                        }
                    }
                    else
                        costList.Add(dist, boneIndex);
                }

                int cnt = costList.Count;
                float mindist = costList.MinCost * distanceReduction;
                for (int i = 0; i < cnt; i++)
                    costList.costs[i] = costList.costs[i] - mindist;

                for (int i = 0; i < cnt; i++)
                    costList.costs[i] = math.pow(costList.costs[i], distancePow);

                if (costList.MinCost < Define.System.Epsilon)
                {
                    costList.costs = new float4(1, 0, 0, 0);
                    costList.data = new int4(costList.data[0], 0, 0, 0);
                }
                else
                {
                    cnt = costList.Count;
                    float sum = 0;
                    for (int i = 0; i < cnt; i++)
                    {
                        sum += 1.0f / costList.costs[i];
                    }

                    for (int i = 0; i < cnt; i++)
                    {
                        costList.costs[i] = (1.0f / costList.costs[i]) / sum;
                    }

                    const float InvalidWeight = 0.001f;
                    sum = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        if (costList.costs[i] < InvalidWeight || i >= cnt)
                        {
                            costList.costs[i] = 0.0f;
                            costList.data[i] = 0;
                        }
                        else
                        {
                            sum += costList.costs[i];
                        }
                    }
                    Debug.Assert(sum > 0);
                    costList.costs /= sum;
                }

                var bw = new VirtualMeshBoneWeight(costList.data, costList.costs);
                boneWeights[vindex] = bw;
            }
        }
#endif

#if MC2_CUSTOM_SKINNING_V1
        [BurstCompile]
        struct Proxy_CalcCustomSkinningWeightsJob : IJobParallelFor
        {
            public bool isBoneCloth;
            public float angularAttenuation;
            public float distanceReduction;
            public float distancePow;

            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> attributes;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeList<SkinningBoneInfo> boneInfoList;
            [Unity.Collections.WriteOnly]
            public NativeArray<VirtualMeshBoneWeight> boneWeights;

            public void Execute(int vindex)
            {
                if (isBoneCloth && attributes[vindex].IsFixed())
                    return;

                var lpos = localPositions[vindex];

                var costList = new ExCostSortedList4(-1);
                int bcnt = boneInfoList.Length;
                for (int i = 0; i < bcnt; i++)
                {
                    var binfo = boneInfoList[i];
                    float3 d = MathUtility.ClosestPtPointSegment(lpos, binfo.parentPos, binfo.childPos);

                    var v = lpos - d;
                    var bv = binfo.childPos - binfo.parentPos;
                    float dot = math.dot(math.normalize(v), math.normalize(bv));
                    float ratio = 1.0f + math.abs(dot) * angularAttenuation;

                    for (int j = 0; j < 2; j++)
                    {
                        int boneIndex = j == 0 ? binfo.parentTransformIndex : binfo.childTransformIndex;
                        float dist = j == 0 ? math.distance(lpos, binfo.parentPos) : math.distance(lpos, binfo.childPos);
                        dist *= ratio;

                        int nowIndex = costList.indexOf(boneIndex);
                        if (nowIndex >= 0)
                        {
                            if (dist < costList.costs[nowIndex])
                            {
                                costList.RemoveItem(boneIndex);
                                costList.Add(dist, boneIndex);
                            }
                        }
                        else
                            costList.Add(dist, boneIndex);
                    }
                }

                int cnt = costList.Count;
                float mindist = costList.MinCost * distanceReduction;
                costList.costs -= mindist;

                costList.costs = math.pow(costList.costs, distancePow);

                float min = math.max(costList.MinCost, 1e-06f);
                float sum = 0;
                for (int i = 0; i < cnt; i++)
                {
                    costList.costs[i] = min / costList.costs[i];
                    sum += costList.costs[i];
                }

                costList.costs /= sum;

                sum = 0;
                for (int i = 0; i < 4; i++)
                {
                    if (costList.costs[i] < 0.01f || i >= cnt)
                    {
                        costList.costs[i] = 0.0f;
                        costList.data[i] = 0;
                    }
                    else
                    {
                        sum += costList.costs[i];
                    }
                }
                Debug.Assert(sum > 0);

                costList.costs /= sum;


                var bw = new VirtualMeshBoneWeight(costList.data, costList.costs);
                boneWeights[vindex] = bw;
            }
        }
#endif

        public void ApplySelectionAttribute(SelectionData selectionData)
        {
            try
            {

                using var selectionPositions = selectionData.GetPositionNativeArray();
                using var selectionAttributes = selectionData.GetAttributeNativeArray();

                float searchRadius = math.max(averageVertexDistance.Value, selectionData.maxConnectionDistance);
                searchRadius = math.max(searchRadius, Define.System.MinimumGridSize);
                float gridSize = searchRadius * 1.5f;

                using var gridMap = SelectionData.CreateGridMapRun(gridSize, selectionPositions, selectionAttributes);

                var applyJob = new Proxy_ApplySelectionJob()
                {
                    gridSize = gridSize,
                    radius = searchRadius,
                    localPositions = localPositions.GetNativeArray(),
                    attributes = attributes.GetNativeArray(),

                    gridMap = gridMap.GetMultiHashMap(),
                    selectionPositions = selectionPositions,
                    selectionAttributes = selectionAttributes,
                };
                applyJob.Run(VertexCount);

                if (isBoneCloth)
                {
                    var transformFlagJob = new Proxy_BoneClothApplayTransformFlagJob()
                    {
                        attributes = attributes.GetNativeArray(),
                        transformFlags = transformData.flagArray.GetNativeArray(),
                    };
                    transformFlagJob.Run(VertexCount);
                }
            }
            catch (Exception)
            {
                result.SetError(Define.Result.ProxyMesh_ApplySelectionError);
            }
        }

        [BurstCompile]
        struct Proxy_ApplySelectionJob : IJobParallelFor
        {
            public float gridSize;
            public float radius;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            public NativeArray<VertexAttribute> attributes;

            [Unity.Collections.ReadOnly]
            public NativeParallelMultiHashMap<int3, int> gridMap;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> selectionPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> selectionAttributes;

            public void Execute(int vindex)
            {
                float3 pos = localPositions[vindex];

                var attr = attributes[vindex];

                float minDist = float.MaxValue;
                VertexAttribute minAttr = VertexAttribute.Invalid;
                foreach (int3 grid in GridMap<int>.GetArea(pos, radius, gridMap, gridSize))
                {
                    if (gridMap.ContainsKey(grid) == false)
                        continue;

                    foreach (int tindex in gridMap.GetValuesForKey(grid))
                    {
                        float3 tpos = selectionPositions[tindex];
                        float dist = math.distance(pos, tpos);
                        if (dist > radius)
                            continue;
                        if (dist > minDist)
                            continue;

                        minDist = dist;
                        minAttr = selectionAttributes[tindex];
                    }
                }

                attr.SetFlag(minAttr, true);
                attributes[vindex] = attr;
            }
        }

        [BurstCompile]
        struct Proxy_BoneClothApplayTransformFlagJob : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> attributes;

            public NativeArray<ExBitFlag8> transformFlags;

            public void Execute(int vindex)
            {
                var attr = attributes[vindex];

                var flag = transformFlags[vindex];

                if (attr.IsMove())
                    flag.SetFlag(TransformManager.Flag_LocalPosRotWrite, true);
                else if (attr.IsFixed())
                    flag.SetFlag(TransformManager.Flag_WorldRotWrite, true);

                if (attr.IsInvalid() == false)
                    flag.SetFlag(TransformManager.Flag_Restore, true);

                transformFlags[vindex] = flag;
            }
        }

        void CreateMeshBaseLine()
        {
            int vcnt = VertexCount;
            vertexParentIndices = new NativeArray<int>(vcnt, Allocator.Persistent);
            using var dataBuilder = new MultiDataBuilder<ushort>(vcnt, vcnt);

            JobUtility.FillRun(vertexParentIndices, vcnt, -1);

            using var fixedList = new NativeList<int>(vcnt, Allocator.Persistent);
            var job1 = new BaseLine_Mesh_CareteFixedListJob()
            {
                vcnt = vcnt,
                attribues = attributes.GetNativeArray(),
                fixedList = fixedList,
            };
            job1.Run();

            if (fixedList.Length == 0)
            {
                vertexChildIndexArray = new NativeArray<uint>(vcnt, Allocator.Persistent, NativeArrayOptions.ClearMemory);
                vertexChildDataArray = new NativeArray<ushort>(0, Allocator.Persistent);
                return;
            }

            using var nextList = new NativeList<BaseLineWork>(vcnt, Allocator.Persistent);
            using var markBuff = new NativeArray<byte>(vcnt, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            using var vertexMap = new NativeParallelHashMap<int, BaseLineWork>(vcnt, Allocator.Persistent);
            var job2 = new BaseLine_Mesh_CreateParentJob2()
            {
                vcnt = vcnt,
                avgDist = averageVertexDistance.Value,

                attribues = attributes.GetNativeArray(),
                localPositions = localPositions.GetNativeArray(),
                vertexToVertexIndexArray = vertexToVertexIndexArray,
                vertexToVertexDataArray = vertexToVertexDataArray,

                vertexParentIndices = vertexParentIndices,
                vertexChildMap = dataBuilder.Map,

                fixedList = fixedList,
                nextList = nextList,

                markBuff = markBuff,
                vertexMap = vertexMap,
            };
            job2.Run();

            var stack = new Stack<int>(vcnt);
            var lineFlags = new List<ExBitFlag8>(fixedList.Length);
            var startIndices = new List<ushort>(fixedList.Length);
            var dataCounts = new List<ushort>(fixedList.Length);
            var indices = new List<ushort>(vcnt);
            for (int i = 0; i < fixedList.Length; i++)
            {
                int fvindex = fixedList[i];
                if (dataBuilder.GetDataCount(fvindex) == 0)
                    continue;

                stack.Clear();
                stack.Push(fvindex);

                ushort start = (ushort)indices.Count;
                ushort count = 0;
                ExBitFlag8 lineflag = new ExBitFlag8();

                while (stack.Count > 0)
                {
                    int vindex = stack.Pop();
                    indices.Add((ushort)vindex);
                    count++;

                    if (attributes[vindex].IsSet(VertexAttribute.Flag_Triangle) == false)
                    {
                        lineflag.SetFlag(BaseLineFlag_IncludeLine, true);
                    }

                    if (dataBuilder.Map.ContainsKey(vindex))
                    {
                        foreach (var data in dataBuilder.Map.GetValuesForKey(vindex))
                        {
                            stack.Push(data);
                        }
                    }
                }

                lineFlags.Add(lineflag);
                startIndices.Add(start);
                dataCounts.Add(count);
            }
            baseLineFlags = new NativeArray<ExBitFlag8>(lineFlags.ToArray(), Allocator.Persistent);
            baseLineStartDataIndices = new NativeArray<ushort>(startIndices.ToArray(), Allocator.Persistent);
            baseLineDataCounts = new NativeArray<ushort>(dataCounts.ToArray(), Allocator.Persistent);
            baseLineData = new NativeArray<ushort>(indices.ToArray(), Allocator.Persistent);

            (ushort[] dataArry, uint[] indexArray) = dataBuilder.ToArray();
            vertexChildIndexArray = new NativeArray<uint>(indexArray, Allocator.Persistent);
            vertexChildDataArray = new NativeArray<ushort>(dataArry, Allocator.Persistent);
        }

        struct BaseLineWork : IComparable<BaseLineWork>
        {
            public int vindex;
            public float dist;

            public int CompareTo(BaseLineWork other)
            {
                return (int)math.sign(dist - other.dist);
            }
        }

        [BurstCompile]
        struct BaseLine_Mesh_CreateParentJob2 : IJob
        {
            public int vcnt;
            public float avgDist;

            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> attribues;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<uint> vertexToVertexIndexArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<ushort> vertexToVertexDataArray;

            public NativeArray<int> vertexParentIndices;
            public NativeParallelMultiHashMap<int, ushort> vertexChildMap;

            [Unity.Collections.ReadOnly]
            public NativeList<int> fixedList;
            public NativeList<BaseLineWork> nextList;

            public NativeArray<byte> markBuff;
            public NativeParallelHashMap<int, BaseLineWork> vertexMap;

            public void Execute()
            {

                foreach (int vindex in fixedList)
                {
                    nextList.Add(new BaseLineWork() { vindex = vindex, dist = 0 });
                }
                int level = 0;

                while (nextList.Length > 0)
                {
                    foreach (var data in nextList)
                    {
                        int vindex = data.vindex;

                        var attr = attribues[vindex];
                        if (attr.IsDontMove())
                            continue;

                        var pos = localPositions[vindex];

                        var cost = new ExCostSortedList1(-1, -1);
                        DataUtility.Unpack12_20(vertexToVertexIndexArray[vindex], out var dcnt, out var dstart);
                        for (int i = 0; i < dcnt; i++)
                        {
                            int tindex = vertexToVertexDataArray[dstart + i];
                            if (markBuff[tindex] == 0)
                                continue;
                            var tpos = localPositions[tindex];

                            if (attribues[tindex].IsDontMove())
                            {
                                float tdist = math.distance(pos, tpos);
                                cost.Add(tdist, tindex);
                            }
                            else
                            {
                                int pindex = vertexParentIndices[tindex];
                                var v1 = tpos - pos;
                                var v2 = localPositions[pindex] - tpos;
                                float ang = MathUtility.Angle(v1, v2);
                                cost.Add(ang, tindex);
                            }
                        }
                        if (cost.IsValid)
                        {
                            int pindex = cost.data;
                            vertexParentIndices[vindex] = pindex;
                            markBuff[vindex] = 1;
                        }
                    }

                    foreach (var data in nextList)
                    {
                        int vindex = data.vindex;

                        markBuff[vindex] = 2;

                        int pindex = vertexParentIndices[vindex];
                        if (pindex >= 0)
                        {
                            vertexChildMap.MC2UniqueAdd(pindex, (ushort)vindex);
                        }
                    }

                    vertexMap.Clear();
                    int mapcnt = 0;
                    foreach (var data in nextList)
                    {
                        int vindex = data.vindex;

                        DataUtility.Unpack12_20(vertexToVertexIndexArray[vindex], out var dcnt, out var dstart);
                        if (dcnt == 0)
                            continue;

                        var pos = localPositions[vindex];

                        for (int i = 0; i < dcnt; i++)
                        {
                            int tindex = vertexToVertexDataArray[dstart + i];
                            var tattr = attribues[tindex];
                            if (tattr.IsInvalid())
                                continue;
                            if (markBuff[tindex] != 0)
                                continue;

                            float dist = math.distance(pos, localPositions[tindex]);
                            if (vertexMap.ContainsKey(tindex))
                            {
                                var d = vertexMap[tindex];
                                if (dist < d.dist)
                                {
                                    d.dist = dist;
                                    vertexMap[tindex] = d;
                                }
                            }
                            else
                            {
                                vertexMap.Add(tindex, new BaseLineWork() { vindex = tindex, dist = dist });
                                mapcnt++;
                            }
                        }
                    }

                    nextList.Clear();
                    if (mapcnt > 0)
                    {
                        foreach (var kv in vertexMap)
                        {
                            nextList.Add(kv.Value);
                        }

                        nextList.Sort();
                    }

                    level++;
                }
            }
        }

        [BurstCompile]
        struct BaseLine_Mesh_CareteFixedListJob : IJob
        {
            public int vcnt;
            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> attribues;

            public NativeList<int> fixedList;

            public void Execute()
            {
                for (int i = 0; i < vcnt; i++)
                {
                    var attr = attribues[i];
                    if (attr.IsFixed())
                    {
                        fixedList.Add(i);
                    }
                }
            }
        }

        void CreateTransformBaseLine()
        {
            int vcnt = VertexCount;
            vertexParentIndices = new NativeArray<int>(vcnt, Allocator.Persistent);
            using var dataBuilder = new MultiDataBuilder<ushort>(vcnt, vcnt * 2);

            var idToIndexDict = new Dictionary<int, int>(vcnt);
            var idArray = transformData.idArray.GetNativeArray();
            var parentIdArray = transformData.parentIdArray.GetNativeArray();
            for (int i = 0; i < vcnt; i++)
            {
                idToIndexDict.Add(idArray[i], i);
            }
            for (int index = 0; index < vcnt; index++)
            {
                int pid = parentIdArray[index];
                if (idToIndexDict.ContainsKey(pid))
                    vertexParentIndices[index] = idToIndexDict[pid];
                else
                    vertexParentIndices[index] = -1;
            }

            var job = new BaseLine_Bone_CreateBoneChildInfoJob()
            {
                vcnt = vcnt,
                parentIndices = vertexParentIndices,
                childMap = dataBuilder.Map,
            };
            job.Run();

            int rootCount = transformData.RootCount;
            Debug.Assert(rootCount > 0);
            var rootStack = new Stack<int>(vcnt);
            var stack = new Stack<int>(vcnt);
            var lineFlags = new List<ExBitFlag8>(rootCount);
            var startIndices = new List<ushort>(rootCount);
            var dataCounts = new List<ushort>(rootCount);
            var indices = new List<ushort>(vcnt);
            foreach (int id in transformData.rootIdList)
            {
                rootStack.Clear();
                int rootIndex = idToIndexDict[id];
                rootStack.Push(rootIndex);

                while (rootStack.Count > 0)
                {
                    int index0 = rootStack.Pop();
                    var attr = attributes[index0];
                    if (attr.IsDontMove() == false)
                        continue;

                    bool hasMove = false;
                    foreach (var data in dataBuilder.Map.GetValuesForKey(index0))
                    {
                        if (attributes[data].IsMove())
                            hasMove = true;
                    }

                    if (hasMove == false)
                    {
                        foreach (var data in dataBuilder.Map.GetValuesForKey(index0))
                        {
                            if (attributes[data].IsDontMove())
                                rootStack.Push(data);
                        }
                        continue;
                    }

                    stack.Clear();
                    stack.Push(index0);
                    ushort start = (ushort)indices.Count;
                    ushort count = 0;
                    ExBitFlag8 lineflag = new ExBitFlag8();

                    while (stack.Count > 0)
                    {
                        int index = stack.Pop();
                        indices.Add((ushort)index);
                        count++;

                        if (attributes[index].IsSet(VertexAttribute.Flag_Triangle) == false)
                        {
                            lineflag.SetFlag(BaseLineFlag_IncludeLine, true);
                        }

                        if (dataBuilder.Map.ContainsKey(index))
                        {
                            foreach (var data in dataBuilder.Map.GetValuesForKey(index))
                            {
                                if (attributes[data].IsDontMove())
                                    continue;

                                stack.Push(data);
                            }
                        }
                    }

                    lineFlags.Add(lineflag);
                    startIndices.Add(start);
                    dataCounts.Add(count);
                }
            }
            baseLineFlags = new NativeArray<ExBitFlag8>(lineFlags.ToArray(), Allocator.Persistent);
            baseLineStartDataIndices = new NativeArray<ushort>(startIndices.ToArray(), Allocator.Persistent);
            baseLineDataCounts = new NativeArray<ushort>(dataCounts.ToArray(), Allocator.Persistent);
            baseLineData = new NativeArray<ushort>(indices.ToArray(), Allocator.Persistent);

            dataBuilder.ToNativeArray(out vertexChildIndexArray, out vertexChildDataArray);
        }

        [BurstCompile]
        struct BaseLine_Bone_CreateBoneChildInfoJob : IJob
        {
            public int vcnt;

            [Unity.Collections.ReadOnly]
            public NativeArray<int> parentIndices;
            public NativeParallelMultiHashMap<int, ushort> childMap;

            public void Execute()
            {
                for (int i = 0; i < vcnt; i++)
                {
                    int pindex = parentIndices[i];
                    if (pindex >= 0)
                    {
                        childMap.Add(pindex, (ushort)i);
                    }
                }
            }
        }

        void CreateBaseLinePose()
        {
            int dataCount = baseLineData.Length;
            vertexLocalPositions = new NativeArray<float3>(VertexCount, Allocator.Persistent);
            vertexLocalRotations = new NativeArray<quaternion>(VertexCount, Allocator.Persistent);
            var calcLinePoseJob = new BaseLine_CalcLocalPositionRotationJob()
            {
                parentIndices = vertexParentIndices,
                localPositions = localPositions.GetNativeArray(),
                localNormals = localNormals.GetNativeArray(),
                localTangents = localTangents.GetNativeArray(),
                baseLineIndices = baseLineData,
                vertexLocalPositions = vertexLocalPositions,
                vertexLocalRotations = vertexLocalRotations,
            };
            calcLinePoseJob.Run(dataCount);
        }

        [BurstCompile]
        struct BaseLine_CalcLocalPositionRotationJob : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeArray<int> parentIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localNormals;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localTangents;


            [Unity.Collections.ReadOnly]
            public NativeArray<ushort> baseLineIndices;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<float3> vertexLocalPositions;
            [NativeDisableParallelForRestriction]
            [Unity.Collections.WriteOnly]
            public NativeArray<quaternion> vertexLocalRotations;

            public void Execute(int index)
            {
                int vindex = baseLineIndices[index];

                int pindex = parentIndices[vindex];
                if (pindex >= 0)
                {
                    float3 ppos = localPositions[pindex];
                    float3 pnor = localNormals[pindex];
                    float3 ptan = localTangents[pindex];
                    quaternion prot = MathUtility.ToRotation(pnor, ptan);
                    quaternion iprot = math.inverse(prot);

                    float3 pos = localPositions[vindex];
                    float3 nor = localNormals[vindex];
                    float3 tan = localTangents[vindex];
                    quaternion rot = MathUtility.ToRotation(nor, tan);

                    float3 lpos = math.mul(iprot, pos - ppos);
                    quaternion lrot = math.mul(iprot, rot);
                    vertexLocalPositions[vindex] = lpos;
                    vertexLocalRotations[vindex] = lrot;

                }
                else
                {
                    vertexLocalPositions[vindex] = 0;
                    vertexLocalRotations[vindex] = quaternion.identity;

                }
            }
        }

        void CreateVertexRootAndDepth()
        {
            int vcnt = VertexCount;
            vertexDepths = new NativeArray<float>(vcnt, Allocator.Persistent);
            vertexRootIndices = new NativeArray<int>(vcnt, Allocator.Persistent);

            using var rootLengthArray = new NativeArray<float>(vcnt, Allocator.Persistent);

            var job = new BaseLine_CalcMaxBaseLineLengthJob()
            {
                vcnt = vcnt,
                attribues = attributes.GetNativeArray(),
                localPositions = localPositions.GetNativeArray(),
                vertexParentIndices = vertexParentIndices,

                vertexDepths = vertexDepths,
                vertexRootIndices = vertexRootIndices,

                rootLengthArray = rootLengthArray,
            };
            job.Run();

        }

        [BurstCompile]
        struct BaseLine_CalcMaxBaseLineLengthJob : IJob
        {
            public int vcnt;

            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> attribues;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> vertexParentIndices;

            [Unity.Collections.WriteOnly]
            public NativeArray<float> vertexDepths;
            [Unity.Collections.WriteOnly]
            public NativeArray<int> vertexRootIndices;

            public NativeArray<float> rootLengthArray;


            public void Execute()
            {
                float maxLen = 0;

                for (int i = 0; i < vcnt; i++)
                {
                    int rootIndex = -1;
                    float rootLen = 0;

                    if (attribues[i].IsMove())
                    {
                        int cindex = i;
                        int pindex = vertexParentIndices[cindex];
                        while (pindex >= 0)
                        {
                            var pos = localPositions[cindex];
                            var ppos = localPositions[pindex];
                            float dist = math.distance(pos, ppos);
                            rootLen += dist;
                            rootIndex = pindex;

                            if (attribues[pindex].IsMove() == false)
                                break;

                            cindex = pindex;
                            pindex = vertexParentIndices[cindex];
                        }
                    }

                    vertexRootIndices[i] = rootIndex;
                    rootLengthArray[i] = rootLen;

                    maxLen = math.max(maxLen, rootLen);
                }

                if (maxLen > Define.System.Epsilon)
                {
                    for (int i = 0; i < vcnt; i++)
                    {
                        var rootLen = rootLengthArray[i];
                        float depth = math.saturate(rootLen / maxLen);
                        vertexDepths[i] = depth;
                    }
                }
            }
        }

#if false
        public void CreateAngleCalcLocalRotation(NormalCalcMode normalCalcMode, float3 normalCalcCenter)
        {
            if (VertexCount == 0)
                return;

            vertexAngleCalcLocalRotations = new NativeArray<quaternion>(VertexCount, Allocator.Persistent);
            JobUtility.FillRun(vertexAngleCalcLocalRotations, VertexCount, quaternion.identity);

            var job = new AngleCalcLocalRotationJob()
            {
                calcMode = normalCalcMode,
                calcPoint = normalCalcCenter,

                attribues = attributes.GetNativeArray(),
                localPositions = localPositions.GetNativeArray(),
                localNormals = localNormals.GetNativeArray(),
                localTangents = localTangents.GetNativeArray(),
                vertexParentIndices = vertexParentIndices,
                vertexChildIndices = vertexChildIndices,
                vertexAngleCalcLocalRotations = vertexAngleCalcLocalRotations,
            };
            job.Run(VertexCount);
        }

        [BurstCompile]
        struct AngleCalcLocalRotationJob : IJobParallelFor
        {
            public NormalCalcMode calcMode;
            public float3 calcPoint;
            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> attribues;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localNormals;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localTangents;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> vertexParentIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<ExFixedSet32Bytes<ushort>> vertexChildIndices;

            [Unity.Collections.WriteOnly]
            public NativeArray<quaternion> vertexAngleCalcLocalRotations;

            public void Execute(int vindex)
            {
                float3 z = 0;
                var clist = vertexChildIndices[vindex];
                int pindex = vertexParentIndices[vindex];
                var pos = localPositions[vindex];
                var nor = localNormals[vindex];
                var tan = localTangents[vindex];
                var bin = MathUtility.Binormal(nor, tan);
                if (clist.Count > 0)
                {
                    for (int i = 0; i < clist.Count; i++)
                    {
                        int cindex = clist.Get(i);
                        var cpos = localPositions[cindex];
                        z += (cpos - pos);
                    }
                    z = math.normalize(z);
                }
                else if (pindex >= 0)
                {
                    var ppos = localPositions[pindex];
                    z = math.normalize(pos - ppos);
                }
                else
                    return;

                float3 y = 0;
                if (calcMode == NormalCalcMode.Auto)
                {
                    float norDot = math.abs(math.dot(z, nor));
                    float tanDot = math.abs(math.dot(z, tan));
                    y = norDot < tanDot ? nor : tan;
                }
                else if (calcMode == NormalCalcMode.X_Axis)
                {
                    y = bin;
                }
                else if (calcMode == NormalCalcMode.Y_Axis)
                {
                    y = tan;
                }
                else if (calcMode == NormalCalcMode.Z_Axis)
                {
                    y = nor;
                }
                else if (calcMode == NormalCalcMode.Point_Outside)
                {
                    y = math.normalize(pos - calcPoint);
                }
                else if (calcMode == NormalCalcMode.Point_Inside)
                {
                    y = math.normalize(calcPoint - pos);
                }
                else
                {
                    Debug.LogError("まだ未実装！");
                    return;
                }

                float3 x = math.cross(z, y);

                y = math.cross(x, z);

                var angleRot = quaternion.LookRotation(z, y);

                var rot = MathUtility.ToRotation(nor, tan);

                angleRot = math.mul(math.inverse(rot), angleRot);


                vertexAngleCalcLocalRotations[vindex] = angleRot;
            }
        }
#endif
    }
}
