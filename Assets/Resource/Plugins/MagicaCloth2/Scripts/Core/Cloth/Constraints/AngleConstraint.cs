// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Text;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public class AngleConstraint : IDisposable
    {
        [System.Serializable]
        public class RestorationSerializeData : IDataValidate
        {
            public bool useAngleRestoration;

            public CurveSerializeData stiffness;

            [Range(0.0f, 1.0f)]
            public float velocityAttenuation;

            [Range(0.0f, 1.0f)]
            public float gravityFalloff;

            public RestorationSerializeData()
            {
                useAngleRestoration = true;
                stiffness = new CurveSerializeData(0.2f, 1.0f, 0.2f, true);
                velocityAttenuation = 0.8f;
                gravityFalloff = 0.0f;
            }

            public void DataValidate()
            {
                stiffness.DataValidate(0.0f, 1.0f);
                velocityAttenuation = Mathf.Clamp01(velocityAttenuation);
                gravityFalloff = Mathf.Clamp01(gravityFalloff);
            }

            public RestorationSerializeData Clone()
            {
                return new RestorationSerializeData()
                {
                    useAngleRestoration = useAngleRestoration,
                    stiffness = stiffness.Clone(),
                    velocityAttenuation = velocityAttenuation,
                    gravityFalloff = gravityFalloff,
                };
            }
        }

        [System.Serializable]
        public class LimitSerializeData : IDataValidate
        {
            public bool useAngleLimit;

            public CurveSerializeData limitAngle;

            [Range(0.0f, 1.0f)]
            public float stiffness;

            public LimitSerializeData()
            {
                useAngleLimit = false;
                limitAngle = new CurveSerializeData(60.0f, 0.0f, 1.0f);
                stiffness = 1.0f;
            }

            public void DataValidate()
            {
                limitAngle.DataValidate(0.0f, 180.0f);
                stiffness = Mathf.Clamp01(stiffness);
            }

            public LimitSerializeData Clone()
            {
                return new LimitSerializeData()
                {
                    useAngleLimit = useAngleLimit,
                    limitAngle = limitAngle.Clone(),
                    stiffness = stiffness,
                };
            }
        }

        public struct AngleConstraintParams
        {
            public bool useAngleRestoration;

            public float4x4 restorationStiffness;

            public float restorationVelocityAttenuation;

            public float restorationGravityFalloff;


            public bool useAngleLimit;

            public float4x4 limitCurveData;

            public float limitstiffness;

            public void Convert(RestorationSerializeData restorationData, LimitSerializeData limitData)
            {
                useAngleRestoration = restorationData.useAngleRestoration;
                restorationStiffness = restorationData.stiffness.ConvertFloatArray() * 0.2f;
                restorationVelocityAttenuation = restorationData.velocityAttenuation;
                restorationGravityFalloff = restorationData.gravityFalloff;

                useAngleLimit = limitData.useAngleLimit;
                limitCurveData = limitData.limitAngle.ConvertFloatArray();
                limitstiffness = limitData.stiffness;
            }
        }

        public AngleConstraint()
        {
        }

        public void Dispose()
        {
        }

        public override string ToString()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"[AngleConstraint]");
            return sb.ToString();
        }

        internal static void SolverConstraint(
            DataChunk chunk,
            in float4 simulationPower,
            ref TeamManager.TeamData tdata,
            ref ClothParameters param,
            ref NativeArray<VertexAttribute> attributes,
            ref NativeArray<float> vertexDepths,
            ref NativeArray<int> vertexParentIndices,
            ref NativeArray<ushort> baseLineStartDataIndices,
            ref NativeArray<ushort> baseLineDataCounts,
            ref NativeArray<ushort> baseLineData,
            ref NativeArray<float3> nextPosArray,
            ref NativeArray<float3> velocityPosArray,
            ref NativeArray<float> frictionArray,
            ref NativeArray<float3> stepBasicPositionBuffer,
            ref NativeArray<quaternion> stepBasicRotationBuffer,
            ref NativeArray<float> lengthBufferArray,
            ref NativeArray<float3> localPosBufferArray,
            ref NativeArray<quaternion> localRotBufferArray,
            ref NativeArray<quaternion> rotationBufferArray,
            ref NativeArray<float3> restorationVectorBufferArray
            )
        {
            var angleParam = param.angleConstraint;
            if (angleParam.useAngleLimit == false && angleParam.useAngleRestoration == false)
                return;

            int d_start = tdata.baseLineDataChunk.startIndex;
            int p_start = tdata.particleChunk.startIndex;
            int v_start = tdata.proxyCommonChunk.startIndex;

            bool useAngleLimit = angleParam.useAngleLimit;
            bool useAngleRestoration = angleParam.useAngleRestoration;

            float limitStiffness = angleParam.limitstiffness;
            float restorationAttn = angleParam.restorationVelocityAttenuation;

            float gravityFalloff = math.lerp(1.0f - angleParam.restorationGravityFalloff, 1.0f, tdata.gravityDot);

            int bindex = tdata.baseLineChunk.startIndex + chunk.startIndex;
            for (int a = 0; a < chunk.dataLength; a++, bindex++)
            {
                int start = baseLineStartDataIndices[bindex];
                int dcnt = baseLineDataCounts[bindex];

                int dataIndex = start + d_start;
                for (int i = 0; i < dcnt; i++, dataIndex++)
                {
                    int l_index = baseLineData[dataIndex];
                    int pindex = p_start + l_index;
                    int vindex = v_start + l_index;

                    var npos = nextPosArray[pindex];
                    var bpos = stepBasicPositionBuffer[pindex];
                    var brot = stepBasicRotationBuffer[pindex];

                    rotationBufferArray[pindex] = brot;

                    if (i > 0)
                    {
                        int p_l_index = vertexParentIndices[vindex];
                        int p_pindex = p_l_index + p_start;
                        var pnpos = nextPosArray[p_pindex];
                        var pbpos = stepBasicPositionBuffer[p_pindex];
                        var pbrot = stepBasicRotationBuffer[p_pindex];

                        if (useAngleLimit)
                        {
                            float vlen = math.distance(npos, pnpos);

                            var bv = bpos - pbpos;
                            float bvlen = math.length(bv);
                            if (vlen < Define.System.Epsilon || bvlen < Define.System.Epsilon)
                            {
                                lengthBufferArray[pindex] = 0;
                                localPosBufferArray[pindex] = 0;
                                localRotBufferArray[pindex] = quaternion.identity;
                            }
                            else
                            {
                                var v = bv / bvlen;
                                var ipq = math.inverse(pbrot);
                                float3 localPos = math.mul(ipq, v);
                                quaternion localRot = math.mul(ipq, brot);

                                lengthBufferArray[pindex] = vlen;
                                localPosBufferArray[pindex] = localPos;
                                localRotBufferArray[pindex] = localRot;
                            }
                        }

                        if (useAngleRestoration)
                        {
                            float3 rv = bpos - pbpos;
                            restorationVectorBufferArray[pindex] = rv;
                        }
                    }
                }

                for (int k = 0; k < Define.System.AngleLimitIteration; k++)
                {
                    float iterationRatio = (float)k / (Define.System.AngleLimitIteration - 1);

                    float limitRotRatio = 0.4f;
                    float restorationRotRatio = math.lerp(0.1f, 0.5f, iterationRatio);

                    dataIndex = start + d_start;
                    for (int i = 0; i < dcnt; i++, dataIndex++)
                    {
                        int l_index = baseLineData[dataIndex];
                        int pindex = p_start + l_index;
                        int vindex = v_start + l_index;


                        float3 cpos = nextPosArray[pindex];
                        float cdepth = vertexDepths[vindex];
                        var cattr = attributes[vindex];
                        var cInvMass = MathUtility.CalcInverseMass(frictionArray[pindex]);

                        if (cattr.IsMove() == false)
                            continue;

                        int p_pindex = vertexParentIndices[vindex] + p_start;
                        int p_vindex = vertexParentIndices[vindex] + v_start;
                        float3 ppos = nextPosArray[p_pindex];
                        var pattr = attributes[p_vindex];
                        var pInvMass = MathUtility.CalcInverseMass(frictionArray[p_pindex]);

                        if (useAngleLimit)
                        {
                            quaternion prot = rotationBufferArray[p_pindex];
                            float3 localPos = localPosBufferArray[pindex];
                            quaternion localRot = localRotBufferArray[pindex];

                            float3 v = cpos - ppos;
                            float vlen = math.length(v);
                            if (vlen < Define.System.Epsilon)
                            {
                                goto EndAngleLimit;
                            }

                            float3 tv = math.mul(prot, localPos);
                            float tvlen = math.length(tv);
                            if (tvlen < Define.System.Epsilon)
                            {
                                float3 add = ppos - cpos;
                                nextPosArray[pindex] = ppos;
                                velocityPosArray[pindex] = velocityPosArray[pindex] + add;
                                rotationBufferArray[pindex] = math.mul(prot, localRot);
                                goto EndAngleLimit;
                            }

                            v /= vlen;
                            tv /= tvlen;

                            float blen = lengthBufferArray[pindex];
                            vlen = math.lerp(vlen, blen, 0.5f);
                            if (blen < Define.System.Epsilon || vlen < Define.System.Epsilon)
                            {
                                goto EndAngleLimit;
                            }
                            v = v * vlen;

                            float maxAngleDeg = angleParam.limitCurveData.MC2EvaluateCurve(cdepth);
                            float maxAngleRad = math.radians(maxAngleDeg);
                            float angle = MathUtility.Angle(v, tv);
                            float3 rv = v;
                            if (angle > maxAngleRad)
                            {
                                float recoveryAngle = math.lerp(angle, maxAngleRad, limitStiffness);

                                MathUtility.ClampAngle(v, tv, recoveryAngle, out rv);
                            }

                            float3 rotPos = ppos + v * limitRotRatio;

                            float3 pfpos = rotPos - rv * limitRotRatio;
                            float3 cfpos = rotPos + rv * (1.0f - limitRotRatio);

                            float3 padd = pfpos - ppos;
                            float3 cadd = cfpos - cpos;

                            cadd *= cInvMass;
                            padd *= pInvMass;

                            const float attn = Define.System.AngleLimitAttenuation;

                            if (cattr.IsMove())
                            {
                                cpos += cadd;
                                nextPosArray[pindex] = cpos;
                                velocityPosArray[pindex] = velocityPosArray[pindex] + cadd * attn;
                            }

                            if (pattr.IsMove())
                            {
                                ppos += padd;
                                nextPosArray[p_pindex] = ppos;
                                velocityPosArray[p_pindex] = velocityPosArray[p_pindex] + padd * attn;
                            }

                            v = cpos - ppos;
                            vlen = math.length(v);
                            if (vlen < Define.System.Epsilon)
                            {
                                goto EndAngleLimit;
                            }
                            v /= vlen;
                            var nrot = math.mul(prot, localRot);
                            var q = MathUtility.FromToRotationWithoutNormalize(tv, v);
                            nrot = math.mul(q, nrot);
                            rotationBufferArray[pindex] = nrot;
                        }

                        EndAngleLimit:

                        if (useAngleRestoration)
                        {

                            float3 tv = restorationVectorBufferArray[pindex];
                            float tvlen = math.length(tv);
                            if (tvlen < Define.System.Epsilon)
                            {
                                float3 add = ppos - cpos;
                                nextPosArray[pindex] = ppos;
                                velocityPosArray[pindex] = velocityPosArray[pindex] + add;
                                continue;
                            }

                            float3 v = cpos - ppos;
                            float vlen = math.length(v);
                            if (vlen < Define.System.Epsilon)
                            {
                                continue;
                            }

                            float restorationStiffness = angleParam.restorationStiffness.MC2EvaluateCurveClamp01(cdepth);
                            restorationStiffness = math.saturate(restorationStiffness * simulationPower.w);


                            restorationStiffness *= gravityFalloff;

                            var q = MathUtility.FromToRotationWithoutNormalize(v / vlen, tv / tvlen, restorationStiffness);
                            float3 rv = math.mul(q, v);

                            float3 rotPos = ppos + v * restorationRotRatio;

                            float3 pfpos = rotPos - rv * restorationRotRatio;
                            float3 cfpos = rotPos + rv * (1.0f - restorationRotRatio);

                            float3 padd = pfpos - ppos;
                            float3 cadd = cfpos - cpos;

                            padd *= cInvMass;
                            cadd *= pInvMass;

                            if (cattr.IsMove())
                            {
                                cpos += cadd;
                                nextPosArray[pindex] = cpos;
                                velocityPosArray[pindex] = velocityPosArray[pindex] + cadd * restorationAttn;
                            }

                            if (pattr.IsMove())
                            {
                                ppos += padd;
                                nextPosArray[p_pindex] = ppos;
                                velocityPosArray[p_pindex] = velocityPosArray[p_pindex] + padd * restorationAttn;
                            }
                        }
                    }
                }
            }

            bindex = tdata.baseLineChunk.startIndex + chunk.startIndex;
            for (int a = 0; a < chunk.dataLength; a++, bindex++)
            {
                int start = baseLineStartDataIndices[bindex];
                int dcnt = baseLineDataCounts[bindex];

                int dataIndex = start + d_start;
                for (int i = 0; i < dcnt; i++, dataIndex++)
                {
                    int l_index = baseLineData[dataIndex];
                    int pindex = p_start + l_index;

                    lengthBufferArray[pindex] = 0;
                    localPosBufferArray[pindex] = 0;
                    restorationVectorBufferArray[pindex] = 0;
                }
            }
        }
    }
}
