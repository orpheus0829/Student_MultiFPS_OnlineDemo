// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public class DistanceConstraint : IDisposable
    {
        [System.Serializable]
        public class SerializeData : IDataValidate
        {
            public CurveSerializeData stiffness;

            public SerializeData()
            {
                stiffness = new CurveSerializeData(1.0f, 1.0f, 0.5f, false);
            }

            public void DataValidate()
            {
                stiffness.DataValidate(0.0f, 1.0f);
            }

            public SerializeData Clone()
            {
                return new SerializeData()
                {
                    stiffness = stiffness.Clone(),
                };
            }
        }

        public struct DistanceConstraintParams
        {
            public float4x4 restorationStiffness;

            public float velocityAttenuation;

            public void Convert(SerializeData sdata, ClothProcess.ClothType clothType)
            {
                switch (clothType)
                {
                    case ClothProcess.ClothType.BoneCloth:
                    case ClothProcess.ClothType.MeshCloth:
                        restorationStiffness = sdata.stiffness.ConvertFloatArray();
                        break;
                    case ClothProcess.ClothType.BoneSpring:
                        restorationStiffness = Define.System.BoneSpringDistanceStiffness;
                        break;
                }
                velocityAttenuation = Define.System.DistanceVelocityAttenuation;
            }
        }

        public const int TypeCount = 2;

        [System.Serializable]
        public class ConstraintData : IValid
        {
            public ResultCode result;

            public uint[] indexArray;
            public ushort[] dataArray;
            public float[] distanceArray;

            public bool IsValid()
            {
                return indexArray != null && indexArray.Length > 0;
            }
        }

        public ExNativeArray<uint> indexArray;

        public ExNativeArray<ushort> dataArray;

        public ExNativeArray<float> distanceArray;

        public int DataCount => indexArray?.Count ?? 0;

        public DistanceConstraint()
        {
            indexArray = new ExNativeArray<uint>(0, true);
            dataArray = new ExNativeArray<ushort>(0, true);
            distanceArray = new ExNativeArray<float>(0, true);
        }

        public void Dispose()
        {
            indexArray?.Dispose();
            dataArray?.Dispose();
            distanceArray?.Dispose();
        }

        public override string ToString()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"[DistanceConstraint]");
            sb.AppendLine($"  -indexArray:{indexArray.ToSummary()}");
            sb.AppendLine($"  -dataArray:{dataArray.ToSummary()}");
            sb.AppendLine($"  -distanceArray:{distanceArray.ToSummary()}");

            return sb.ToString();
        }

        public static ConstraintData CreateData(VirtualMesh proxyMesh, in ClothParameters parameters)
        {
            var constraintData = new ConstraintData();

            NativeParallelMultiHashMap<int, ushort> vvMap = default;

            try
            {
                int vcnt = proxyMesh.VertexCount;

                vvMap = JobUtility.ToNativeMultiHashMap(proxyMesh.vertexToVertexIndexArray, proxyMesh.vertexToVertexDataArray);

                var connectSet = new HashSet<uint>();
                using var verticalConnection = new MultiDataBuilder<ushort>(vcnt, vcnt * 2);
                using var horizontalConnection = new MultiDataBuilder<ushort>(vcnt, vcnt * 2);

                for (int i = 0; i < vcnt; i++)
                {
                    if (vvMap.ContainsKey(i) == false)
                        continue;

                    var attr = proxyMesh.attributes[i];
                    int pindex = proxyMesh.vertexParentIndices[i];

                    foreach (var data in vvMap.GetValuesForKey(i))
                    {
                        int tindex = data;
                        var t_attr = proxyMesh.attributes[tindex];
                        int t_pindex = proxyMesh.vertexParentIndices[tindex];

                        if (attr.IsMove() == false && t_attr.IsMove() == false)
                            continue;

                        if (attr.IsInvalid() || t_attr.IsInvalid())
                            continue;

                        if (tindex == pindex || i == t_pindex)
                        {
                            verticalConnection.Add(i, data);
                        }
                        else
                        {
                            horizontalConnection.Add(i, data);
                        }
                        uint pack = DataUtility.Pack32Sort(i, tindex);
                        connectSet.Add(pack);
                    }
                }

#if true
                if (proxyMesh.edgeToTriangles.IsCreated)
                {
                    int ecnt = proxyMesh.EdgeCount;
                    for (int l = 0; l < ecnt; l++)
                    {
                        int2 edge = proxyMesh.edges[l];
                        var tset = proxyMesh.edgeToTriangles.MC2ToFixedList128Bytes(edge);
                        int tcnt = tset.Length;
                        if (tcnt < 2)
                            continue;

                        var p1 = proxyMesh.localPositions[edge.x];
                        var p2 = proxyMesh.localPositions[edge.y];
                        float edgeLength1 = math.length(p1 - p2);
                        if (edgeLength1 < Define.System.Epsilon)
                            continue;
                        var v1 = math.normalize(p1 - p2);
                        var cen = (p1 + p2) * 0.5f;

                        for (int i = 0; i < tcnt - 1; i++)
                        {
                            int3 tri1 = proxyMesh.triangles[tset[i]];
                            int e3 = MathUtility.GetUnuseTriangleIndex(tri1, edge);
                            var p3 = proxyMesh.localPositions[e3];
                            var attr3 = proxyMesh.attributes[e3];
                            var n1 = MathUtility.TriangleNormal(p1, p2, p3);
                            for (int j = i + 1; j < tcnt; j++)
                            {
                                int3 tri2 = proxyMesh.triangles[tset[j]];
                                int e4 = MathUtility.GetUnuseTriangleIndex(tri2, edge);
                                var p4 = proxyMesh.localPositions[e4];
                                var attr4 = proxyMesh.attributes[e4];
                                var n2 = MathUtility.TriangleNormal(p1, p2, p4);

                                if (attr3.IsMove() == false && attr4.IsMove() == false)
                                    continue;

                                float dot = math.abs(math.dot(n1, n2));
                                if (dot < 0.9396926f)
                                    continue;

                                float edgeLength2 = math.length(p3 - p4);
                                float ratio = math.abs(edgeLength2 / edgeLength1 - 1.0f);
                                if (ratio <= 0.3f)
                                {
                                    uint pack = DataUtility.Pack32Sort(e3, e4);
                                    if (connectSet.Contains(pack) == false)
                                    {
                                        connectSet.Add(pack);
                                        horizontalConnection.Add(e3, (ushort)e4);
                                        horizontalConnection.Add(e4, (ushort)e3);
                                    }
                                }
                            }
                        }
                    }
                }
#endif
                (var dataArryaV, var indexArrayV) = verticalConnection.ToArray();
                (var dataArryaH, var indexArrayH) = horizontalConnection.ToArray();

                int total = (dataArryaV?.Length ?? 0) + (dataArryaH?.Length ?? 0);
                if (total > 0)
                {
                    var indexList = new List<uint>(vcnt);
                    var dataList = new List<ushort>(total);
                    var distanceList = new List<float>(total);
                    for (int i = 0; i < vcnt; i++)
                    {
                        int start = dataList.Count;
                        int cnt = 0;

                        float3 pos = proxyMesh.localPositions[i];

                        for (int k = 0; k < TypeCount; k++)
                        {
                            DataUtility.Unpack12_20(k == 0 ? indexArrayV[i] : indexArrayH[i], out var dcnt, out var dstart);
                            for (int j = 0; j < dcnt; j++)
                            {
                                ushort data = k == 0 ? dataArryaV[dstart + j] : dataArryaH[dstart + j];
                                var tpos = proxyMesh.localPositions[data];
                                float dist = math.distance(pos, tpos);
                                if (dist < 1e-06f)
                                    continue;

                                dataList.Add(data);
                                distanceList.Add(k == 0 ? dist : -dist);
                                cnt++;
                            }
                        }

                        uint pack = DataUtility.Pack12_20(cnt, start);
                        indexList.Add(pack);
                    }

                    constraintData.indexArray = indexList.ToArray();
                    constraintData.dataArray = dataList.ToArray();
                    constraintData.distanceArray = distanceList.ToArray();
                }

                constraintData.result.SetSuccess();
            }
            catch (Exception exception)
            {
                Debug.LogError(exception);
                constraintData.result.SetError(Define.Result.Constraint_CreateDistanceException);
                throw;
            }
            finally
            {
                if (vvMap.IsCreated)
                    vvMap.Dispose();
            }

            return constraintData;
        }

        internal void Register(ClothProcess cprocess)
        {
            if (cprocess?.distanceConstraintData?.IsValid() ?? false)
            {
                ref var tdata = ref MagicaManager.Team.GetTeamDataRef(cprocess.TeamId);

                tdata.distanceStartChunk = indexArray.AddRange(cprocess.distanceConstraintData.indexArray);
                tdata.distanceDataChunk = dataArray.AddRange(cprocess.distanceConstraintData.dataArray);
                distanceArray.AddRange(cprocess.distanceConstraintData.distanceArray);
            }
        }

        internal void Exit(ClothProcess cprocess)
        {
            if (cprocess != null && cprocess.TeamId > 0)
            {
                ref var tdata = ref MagicaManager.Team.GetTeamDataRef(cprocess.TeamId);

                indexArray.Remove(tdata.distanceStartChunk);
                dataArray.Remove(tdata.distanceDataChunk);
                distanceArray.Remove(tdata.distanceDataChunk);

                tdata.distanceStartChunk.Clear();
                tdata.distanceDataChunk.Clear();
            }
        }

        internal static void SolverConstraint(
            DataChunk chunk,
            float4 simulationPower,
            ref TeamManager.TeamData tdata,
            ref ClothParameters param,
            ref NativeArray<VertexAttribute> attributes,
            ref NativeArray<float> depthArray,
            ref NativeArray<float3> nextPosArray,
            ref NativeArray<float3> basePosArray,
            ref NativeArray<float3> velocityPosArray,
            ref NativeArray<float> frictionArray,
            ref NativeArray<uint> indexArray,
            ref NativeArray<ushort> dataArray,
            ref NativeArray<float> distanceArray
            )
        {
            var sc = tdata.distanceStartChunk;
            var dc = tdata.distanceDataChunk;
            if (sc.dataLength == 0)
                return;
            int c_start = sc.startIndex;
            int d_start = dc.startIndex;

            float blendRatio = tdata.animationPoseRatio;

            float scl = tdata.InitScale * tdata.scaleRatio;

            bool isSpring = tdata.IsSpring;

            int p_start = tdata.particleChunk.startIndex;
            int pindex = p_start + chunk.startIndex;
            int v_start = tdata.proxyCommonChunk.startIndex;
            int vindex = v_start + chunk.startIndex;
            int dataIndex = chunk.startIndex;
            for (int k = 0; k < chunk.dataLength; k++, pindex++, vindex++, dataIndex++)
            {
                var nextPos = nextPosArray[pindex];
                var attr = attributes[vindex];
                float depth = depthArray[vindex];
                float friction = frictionArray[pindex];

                if (attr.IsInvalid())
                    continue;

                if (attr.IsDontMove() && isSpring == false)
                    continue;

                float fixMass = isSpring ? 10.0f : 50.0f;

                float invMass = MathUtility.CalcInverseMass(friction, depth, attr.IsDontMove(), fixMass);

                float stiffness = param.distanceConstraint.restorationStiffness.MC2EvaluateCurveClamp01(depth);
                stiffness *= simulationPower.y;

                var pack = indexArray[c_start + dataIndex];
                DataUtility.Unpack12_20(pack, out int dcnt, out int dstart);

                if (dcnt > 0)
                {
                    float3 basePos = basePosArray[pindex];

                    float3 addPos = 0;
                    int addCnt = 0;

                    int start = d_start + dstart;
                    for (int i = 0; i < dcnt; i++)
                    {
                        int t_l_index = dataArray[start + i];
                        float restDist = distanceArray[start + i];

                        float finalStiffness = math.saturate(restDist >= 0.0f ? stiffness : stiffness * Define.System.DistanceHorizontalStiffness);

                        int tpindex = p_start + t_l_index;
                        int tvindex = v_start + t_l_index;
                        var t_nextPos = nextPosArray[tpindex];
                        float3 t_basePos = basePosArray[tpindex];
                        float t_depth = depthArray[tvindex];
                        float t_friction = frictionArray[tpindex];
                        var t_attr = attributes[tvindex];

                        float t_invMass = MathUtility.CalcInverseMass(t_friction, t_depth, t_attr.IsDontMove(), fixMass);

                        float restLength = math.lerp(math.abs(restDist) * scl, math.distance(basePos, t_basePos), blendRatio);

                        var v = t_nextPos - nextPos;

                        float distance = math.length(v);

                        if (distance < Define.System.Epsilon)
                            continue;

                        float3 n = math.normalize(v);
                        float3 corr = (distance - restLength) * finalStiffness * n / (invMass + t_invMass);
                        float3 corr0 = invMass * corr;

                        addPos += corr0;
                        addCnt++;
                    }

                    if (addCnt > 0)
                    {
                        addPos = addPos / addCnt;
                        nextPos += addPos;
                        nextPosArray[pindex] = nextPos;

                        float attn = param.distanceConstraint.velocityAttenuation;
                        velocityPosArray[pindex] = velocityPosArray[pindex] + addPos * attn;
                    }
                }
            }
        }
    }
}
