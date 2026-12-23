// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public class MotionConstraint : IDisposable
    {
        [System.Serializable]
        public class SerializeData : IDataValidate
        {
            public bool useMaxDistance;

            public CurveSerializeData maxDistance;

            public bool useBackstop;

            [Range(0.1f, 10.0f)]
            public float backstopRadius;

            public CurveSerializeData backstopDistance;

            [Range(0.0f, 1.0f)]
            public float stiffness;

            public SerializeData()
            {
                useMaxDistance = false;
                maxDistance = new CurveSerializeData(0.3f);
                useBackstop = false;
                backstopRadius = 10.0f;
                backstopDistance = new CurveSerializeData(0.0f);
                stiffness = 1.0f;
            }

            public void DataValidate()
            {
                maxDistance.DataValidate(0.0f, 5.0f);

                backstopRadius = Mathf.Clamp(backstopRadius, 0.0f, 10.0f);
                backstopDistance.DataValidate(0.0f, 1.0f);

                stiffness = Mathf.Clamp01(stiffness);
            }

            public SerializeData Clone()
            {
                return new SerializeData()
                {
                    useMaxDistance = useMaxDistance,
                    maxDistance = maxDistance.Clone(),
                    useBackstop = useBackstop,
                    backstopRadius = backstopRadius,
                    backstopDistance = backstopDistance.Clone(),
                    stiffness = stiffness,
                };
            }
        }

        public struct MotionConstraintParams
        {
            public bool useMaxDistance;
            public float4x4 maxDistanceCurveData;

            public bool useBackstop;
            public float backstopRadius;
            public float4x4 backstopDistanceCurveData;

            public float stiffness;

            public void Convert(SerializeData sdata, ClothProcess.ClothType clothType)
            {
                useMaxDistance = clothType == ClothProcess.ClothType.BoneSpring ? false : sdata.useMaxDistance;
                maxDistanceCurveData = sdata.maxDistance.ConvertFloatArray();

                useBackstop = clothType == ClothProcess.ClothType.BoneSpring ? false : sdata.useBackstop;
                backstopRadius = sdata.backstopRadius;
                backstopDistanceCurveData = sdata.backstopDistance.ConvertFloatArray();

                stiffness = sdata.stiffness;
            }
        }

        public void Dispose()
        {
        }

        internal static void SolverConstraint(
            DataChunk chunk,
            ref TeamManager.TeamData tdata,
            ref ClothParameters param,
            ref NativeArray<VertexAttribute> attributes,
            ref NativeArray<float> vertexDepths,
            ref NativeArray<float3> basePosArray,
            ref NativeArray<quaternion> baseRotArray,
            ref NativeArray<float3> nextPosArray,
            ref NativeArray<float3> velocityPosArray,
            ref NativeArray<float> frictionArray,
            ref NativeArray<float3> collisionNormalArray
        )
        {
            if (param.motionConstraint.useMaxDistance == false && param.motionConstraint.useBackstop == false)
                return;

            float stiffness = param.motionConstraint.stiffness;

            float backstopRadius = param.motionConstraint.backstopRadius;

            int pindex = tdata.particleChunk.startIndex + chunk.startIndex;
            int vindex = tdata.proxyCommonChunk.startIndex + chunk.startIndex;
            for (int k = 0; k < chunk.dataLength; k++, pindex++, vindex++)
            {
                var attr = attributes[vindex];
                if (attr.IsMove() == false)
                    continue;

                var nextPos = nextPosArray[pindex];
                var basePos = basePosArray[pindex];
                float depth = vertexDepths[vindex];


                if (attr.IsMotion())
                {
                    var opos = nextPos;

                    float radius = math.max(param.radiusCurveData.MC2EvaluateCurve(depth), 0.0001f);

                    float cfr = radius * 1.0f;

                    depth = depth * depth;

                    var baseRot = baseRotArray[pindex];
                    float3 dir = math.up();
                    switch (param.normalAxis)
                    {
                        case ClothNormalAxis.Right:
                            dir = math.right();
                            break;
                        case ClothNormalAxis.Up:
                            dir = math.up();
                            break;
                        case ClothNormalAxis.Forward:
                            dir = math.forward();
                            break;
                        case ClothNormalAxis.InverseRight:
                            dir = -math.right();
                            break;
                        case ClothNormalAxis.InverseUp:
                            dir = -math.up();
                            break;
                        case ClothNormalAxis.InverseForward:
                            dir = -math.forward();
                            break;
                    }
                    dir = math.mul(baseRot, dir);

                    if (param.motionConstraint.useMaxDistance)
                    {
                        float maxDistance = param.motionConstraint.maxDistanceCurveData.MC2EvaluateCurve(depth);
                        var cen = basePos;
                        var v = MathUtility.ClampVector(nextPos - cen, maxDistance);
                        nextPos = cen + v;
                    }

                    if (param.motionConstraint.useBackstop)
                    {
                        float backstopDistance = param.motionConstraint.backstopDistanceCurveData.MC2EvaluateCurve(depth);
                        if (backstopRadius > 0.0f)
                        {
                            float3 cen = basePos + -dir * (backstopDistance + backstopRadius);
                            var v = nextPos - cen;
                            float len = math.length(v);
                            if (len > Define.System.Epsilon && len < (backstopRadius + cfr))
                            {
                                var n = v / len;
                                if (len < backstopRadius)
                                {
                                    nextPos = cen + n * backstopRadius;
                                }

#if false
                                float friction = 1.0f - math.saturate((len - backstopRadius) / cfr);
                                float nowFriction = frictionArray[pindex];
                                if (friction > nowFriction)
                                {
                                    frictionArray[pindex] = friction;

                                    collisionNormalArray[pindex] = n;
                                }
#endif
                            }
                        }
                    }

                    nextPos = math.lerp(opos, nextPos, stiffness);

                    nextPosArray[pindex] = nextPos;

                    var add = nextPos - opos;
                    const float attn = 0.95f;
                    velocityPosArray[pindex] = velocityPosArray[pindex] + add * attn;
                }
            }
        }
    }
}
