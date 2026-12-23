// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public class TetherConstraint : IDisposable
    {
        [System.Serializable]
        public class SerializeData : IDataValidate
        {
            [Range(0.0f, 1.0f)]
            public float distanceCompression;

            public SerializeData()
            {
                distanceCompression = 0.4f;
            }

            public void DataValidate()
            {
                distanceCompression = Mathf.Clamp(distanceCompression, 0.0f, 1.0f);
            }

            public SerializeData Clone()
            {
                return new SerializeData()
                {
                    distanceCompression = distanceCompression,
                };
            }
        }

        public struct TetherConstraintParams
        {
            public float compressionLimit;

            public float stretchLimit;

            public void Convert(SerializeData sdata, ClothProcess.ClothType clothType)
            {
                switch (clothType)
                {
                    case ClothProcess.ClothType.BoneCloth:
                    case ClothProcess.ClothType.MeshCloth:
                        compressionLimit = sdata.distanceCompression;
                        break;
                    case ClothProcess.ClothType.BoneSpring:
                        compressionLimit = Define.System.BoneSpringTetherCompressionLimit;
                        break;
                }
                stretchLimit = Define.System.TetherStretchLimit;
            }
        }

        public void Dispose()
        {
        }

        internal static void SolverConstraint(
            DataChunk chunk,
            ref TeamManager.TeamData tdata,
            ref ClothParameters param,
            ref InertiaConstraint.CenterData cdata,
            ref NativeArray<VertexAttribute> attributes,
            ref NativeArray<float> vertexDepths,
            ref NativeArray<int> vertexRootIndices,
            ref NativeArray<float3> nextPosArray,
            ref NativeArray<float3> velocityPosArray,
            ref NativeArray<float> frictionArray,
            ref NativeArray<float3> stepBasicPositionBuffer
            )
        {
            int p_start = tdata.particleChunk.startIndex;
            int pindex = p_start + chunk.startIndex;
            int vindex = tdata.proxyCommonChunk.startIndex + chunk.startIndex;
            for (int k = 0; k < chunk.dataLength; k++, pindex++, vindex++)
            {
                var attr = attributes[vindex];
                if (attr.IsMove() == false)
                    continue;

                int rootIndex = vertexRootIndices[vindex];
                if (rootIndex < 0)
                    continue;


                var nextPos = nextPosArray[pindex];
                var rootPos = nextPosArray[rootIndex + p_start];
                float depth = vertexDepths[vindex];
                float friction = frictionArray[pindex];

                float3 v = rootPos - nextPos;

                float distance = math.length(v);

                if (distance < Define.System.Epsilon)
                    continue;

                float3 calcPos = stepBasicPositionBuffer[pindex];
                float3 calcRootPos = stepBasicPositionBuffer[rootIndex + p_start];
                float calcDistance = math.distance(calcPos, calcRootPos);


                if (calcDistance == 0.0f)
                    continue;

                float ratio = distance / calcDistance;
#if true
                float dist = 0;
                float stiffness;
                float attn;
                float compressionLimit = 1.0f - param.tetherConstraint.compressionLimit;
                float stretchLimit = 1.0f + param.tetherConstraint.stretchLimit;
                if (ratio < compressionLimit)
                {
                    dist = distance - compressionLimit * calcDistance;
                    float t = math.saturate((compressionLimit - ratio) / Define.System.TetherStiffnessWidth);
                    stiffness = Define.System.TetherCompressionStiffness * t;
                    attn = Define.System.TetherCompressionVelocityAttenuation;
                }
                else if (ratio > stretchLimit)
                {
                    dist = distance - stretchLimit * calcDistance;
                    float t = math.saturate((ratio - stretchLimit) / Define.System.TetherStiffnessWidth);
                    stiffness = Define.System.TetherStretchStiffness * t;
                    attn = Define.System.TetherStretchVelocityAttenuation;
                }
                else
                    continue;

                float3 add = (v / distance) * (dist * stiffness);
#endif


                var oldPos = nextPos;
                nextPos += add;
                nextPosArray[pindex] = nextPos;

                velocityPosArray[pindex] = velocityPosArray[pindex] + add * attn;
            }
        }
    }
}
