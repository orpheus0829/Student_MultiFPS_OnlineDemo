// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public class ColliderCollisionConstraint : IDisposable
    {
        public enum Mode
        {
            None = 0,
            Point = 1,
            Edge = 2,
        }

        [System.Serializable]
        public class SerializeData : IDataValidate, ITransform
        {
            public Mode mode;

            [Range(0.0f, 0.5f)]
            public float friction;

            public List<ColliderComponent> colliderList = new List<ColliderComponent>();

            public List<Transform> collisionBones = new List<Transform>();

            public CurveSerializeData limitDistance = new CurveSerializeData(0.05f);


            public SerializeData()
            {
                mode = Mode.Point;
                friction = 0.05f;
            }

            public void DataValidate()
            {
                friction = Mathf.Clamp(friction, 0.0f, 0.5f);
                limitDistance.DataValidate(0.0f, 1.0f);
            }

            public SerializeData Clone()
            {
                return new SerializeData()
                {
                    mode = mode,
                    friction = friction,
                    colliderList = new List<ColliderComponent>(colliderList),
                    collisionBones = new List<Transform>(collisionBones),
                };
            }

            public override int GetHashCode()
            {
                int hash = 0;
                foreach (var t in collisionBones)
                {
                    if (t)
                        hash += t.GetInstanceID();
                }

                return hash;
            }

            public void GetUsedTransform(HashSet<Transform> transformSet)
            {
                colliderList.ForEach(x =>
                {
                    if (x)
                        x.GetUsedTransform(transformSet);
                });
                foreach (var t in collisionBones)
                {
                    if (t)
                        transformSet.Add(t);
                }
            }

            public void ReplaceTransform(Dictionary<int, Transform> replaceDict)
            {
                colliderList.ForEach(x =>
                {
                    if (x)
                        x.ReplaceTransform(replaceDict);
                });
                for (int i = 0; i < collisionBones.Count; i++)
                {
                    var t = collisionBones[i];
                    if (t && replaceDict.ContainsKey(t.GetInstanceID()))
                    {
                        collisionBones[i] = replaceDict[t.GetInstanceID()];
                    }
                }
            }

            public int ColliderLength => colliderList.Count;
        }

        public struct ColliderCollisionConstraintParams
        {
            public Mode mode;

            public float dynamicFriction;

            public float staticFriction;

            public float4x4 limitDistance;

            public void Convert(SerializeData sdata, ClothProcess.ClothType clothType)
            {
                switch (clothType)
                {
                    case ClothProcess.ClothType.BoneCloth:
                    case ClothProcess.ClothType.MeshCloth:
                        mode = sdata.mode;
                        dynamicFriction = sdata.friction * Define.System.ColliderCollisionDynamicFrictionRatio;
                        staticFriction = sdata.friction * Define.System.ColliderCollisionStaticFrictionRatio;
                        break;
                    case ClothProcess.ClothType.BoneSpring:
                        mode = Mode.Point;
                        limitDistance = sdata.limitDistance.ConvertFloatArray();
                        dynamicFriction = Define.System.BoneSpringCollisionFriction;
                        staticFriction = Define.System.BoneSpringCollisionFriction;
                        break;
                }
            }
        }

        public ColliderCollisionConstraint()
        {
        }


        public void Dispose()
        {
        }

        public override string ToString()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"[ColliderCollisionConstraint]");
            return sb.ToString();
        }

        internal static void SolverPointConstraint(
            DataChunk chunk,
            ref TeamManager.TeamData tdata,
            ref ClothParameters param,
            ref NativeArray<VertexAttribute> attributes,
            ref NativeArray<float> vertexDepths,
            ref NativeArray<float3> nextPosArray,
            ref NativeArray<float> frictionArray,
            ref NativeArray<float3> collisionNormalArray,
            ref NativeArray<float3> velocityPosArray,
            ref NativeArray<float3> basePosArray,
            ref NativeArray<ExBitFlag16> colliderFlagArray,
            ref NativeArray<ColliderManager.WorkData> colliderWorkDataArray
            )
        {
            if (tdata.UseColliderCount == 0)
                return;
            if (param.colliderCollisionConstraint.mode != Mode.Point)
                return;
            if (chunk.IsValid == false)
                return;

            bool isSpring = tdata.IsSpring;

            int pindex = tdata.particleChunk.startIndex + chunk.startIndex;
            int vindex = tdata.proxyCommonChunk.startIndex + chunk.startIndex;
            for (int k = 0; k < chunk.dataLength; k++, pindex++, vindex++)
            {
                var nextPos = nextPosArray[pindex];
                var attr = attributes[vindex];
                if (attr.IsInvalid() || attr.IsDisableCollision())
                    continue;
                if (attr.IsMove() == false && tdata.IsSpring == false)
                    continue;
                float depth = vertexDepths[vindex];

                var basePos = isSpring ? basePosArray[pindex] : float3.zero;

                float radius = math.max(param.radiusCurveData.MC2EvaluateCurve(depth), 0.0001f);

                radius *= tdata.scaleRatio;

                float mindist = float.MaxValue;

                int collisionColliderId = -1;
                float3 collisionNormal = 0;
                float3 n = 0;

                float3 addPos = 0;
                int addCnt = 0;
                float3 addN = 0;

                float cfr = radius * 1.0f;

                var aabb = new AABB(nextPos - radius, nextPos + radius);
                aabb.Expand(cfr);

                float maxLength = isSpring ? math.max(param.colliderCollisionConstraint.limitDistance.MC2EvaluateCurve(depth), 0.0001f) * tdata.scaleRatio : -1;

                int cindex = tdata.colliderChunk.startIndex;
                int ccnt = tdata.colliderCount;
                for (int i = 0; i < ccnt; i++, cindex++)
                {
                    var cflag = colliderFlagArray[cindex];
                    if (cflag.IsSet(ColliderManager.Flag_Valid) == false)
                        continue;
                    if (cflag.IsSet(ColliderManager.Flag_Enable) == false)
                        continue;

                    var ctype = DataUtility.GetColliderType(cflag);
                    var cwork = colliderWorkDataArray[cindex];
                    float dist = 100.0f;
                    float3 _nextPos = nextPos;
                    switch (ctype)
                    {
                        case ColliderManager.ColliderType.Sphere:
                            dist = PointSphereColliderDetection(ref _nextPos, basePos, radius, aabb, cwork, isSpring, maxLength, out n);
                            break;
                        case ColliderManager.ColliderType.CapsuleX_Center:
                        case ColliderManager.ColliderType.CapsuleY_Center:
                        case ColliderManager.ColliderType.CapsuleZ_Center:
                        case ColliderManager.ColliderType.CapsuleX_Start:
                        case ColliderManager.ColliderType.CapsuleY_Start:
                        case ColliderManager.ColliderType.CapsuleZ_Start:
                            dist = PointCapsuleColliderDetection(ref _nextPos, radius, aabb, cwork, out n);
                            break;
                        case ColliderManager.ColliderType.Plane:
                            dist = PointPlaneColliderDetction(ref _nextPos, radius, cwork, out n);
                            break;
                        default:
                            Debug.LogError($"unknown collider type:{ctype}");
                            break;
                    }

                    if (dist <= 0.0f)
                    {
                        addPos += (_nextPos - nextPos);
                        addN += n;
                        addCnt++;
                    }

                    if (dist <= cfr)
                    {
                        collisionColliderId = cindex;
                        collisionNormal += n;
                        mindist = math.min(mindist, dist);
                    }
                }

                if (addCnt > 0)
                {
                    addN /= addCnt;
                    float len = math.length(addN);
                    if (len < Define.System.Epsilon)
                    {
                        addPos = 0;
                    }
                    else
                    {
                        float t = math.min(len, 1.0f);
                        addPos /= addCnt;
                        nextPos += addPos * t;
                    }
                }

                if (collisionColliderId >= 0 && cfr > 0.0f && math.lengthsq(collisionNormal) > 1e-06f)
                {
                    var friction = 1.0f - math.saturate(mindist / cfr);
                    frictionArray[pindex] = math.max(friction, frictionArray[pindex]);

                    collisionNormal = math.normalize(collisionNormal);
                }
                collisionNormalArray[pindex] = collisionNormal;

                nextPosArray[pindex] = nextPos;

                if (isSpring && addCnt > 0)
                {
                    velocityPosArray[pindex] = velocityPosArray[pindex] + addPos;
                }
            }
        }

        static float PointSphereColliderDetection(
            ref float3 nextpos,
            in float3 basePos,
            float radius,
            in AABB aabb,
            in ColliderManager.WorkData cwork,
            bool isSpring,
            float maxLength,
            out float3 normal
            )
        {
            normal = 0;

            if (aabb.Overlaps(cwork.aabb) == false)
                return float.MaxValue;

            var oldpos = nextpos;

            float3 coldpos = cwork.oldPos.c0;
            float3 cpos = cwork.nextPos.c0;
            float cradius = cwork.radius.x;

            float3 c, n, v;
            v = nextpos - coldpos;
            Develop.Assert(math.length(v) > 0.0f);
            n = math.normalize(v);
            c = cpos + n * (cradius + radius);

            normal = n;

            float dist = MathUtility.IntersectPointPlaneDist(c, n, nextpos, out nextpos);

#if true
            if (maxLength > 0.0f)
            {
                nextpos = MathUtility.ClampDistance(basePos, nextpos, maxLength);

                float l = math.distance(basePos, nextpos);
                float t = math.saturate(l / radius);
                t = math.lerp(0.0f, 0.85f, t);
                nextpos = math.lerp(nextpos, oldpos, t);

                dist *= 3.0f;
            }
#endif

            return dist;
        }

        static float PointPlaneColliderDetction(
            ref float3 nextpos,
            float radius,
            in ColliderManager.WorkData cwork,
            out float3 normal
            )
        {

            var cpos = cwork.nextPos.c0;
            var n = cwork.oldPos.c0;

            normal = n;

            return MathUtility.IntersectPointPlaneDist(cpos + n * radius, n, nextpos, out nextpos);
        }

        static float PointCapsuleColliderDetection(
            ref float3 nextpos,
            float radius,
            in AABB aabb,
            in ColliderManager.WorkData cwork,
            out float3 normal
            )
        {
            normal = 0;

            if (aabb.Overlaps(cwork.aabb) == false)
                return float.MaxValue;

            float3 soldpos = cwork.oldPos.c0;
            float3 eoldpos = cwork.oldPos.c1;
            float3 spos = cwork.nextPos.c0;
            float3 epos = cwork.nextPos.c1;
            float sr = cwork.radius.x;
            float er = cwork.radius.y;

            float t = MathUtility.ClosestPtPointSegmentRatio(nextpos, soldpos, eoldpos);
            float r = math.lerp(sr, er, t);
            float3 d = math.lerp(soldpos, eoldpos, t);
            float3 v = nextpos - d;

            float3 lv = math.mul(cwork.inverseOldRot, v);

            d = math.lerp(spos, epos, t);
            v = math.mul(cwork.rot, lv);
            Develop.Assert(math.length(v) > 0.0f);
            float3 n = math.normalize(v);
            float3 c = d + n * (r + radius);

            normal = n;

            return MathUtility.IntersectPointPlaneDist(c, n, nextpos, out nextpos);
        }

        internal unsafe static void SolverEdgeConstraint(
            DataChunk chunk,
            ref TeamManager.TeamData tdata,
            ref ClothParameters param,
            ref NativeArray<VertexAttribute> attributes,
            ref NativeArray<float> vertexDepths,
            ref NativeArray<int2> edges,
            ref NativeArray<float3> nextPosArray,
            ref NativeArray<ExBitFlag16> colliderFlagArray,
            ref NativeArray<ColliderManager.WorkData> colliderWorkDataArray,
            ref NativeArray<float3> tempVectorBufferA,
            ref NativeArray<float3> tempVectorBufferB,
            ref NativeArray<int> tempCountBuffer,
            ref NativeArray<float> tempFloatBufferA
            )
        {
            if (tdata.UseColliderCount == 0)
                return;
            if (param.colliderCollisionConstraint.mode != Mode.Edge)
                return;
            if (chunk.IsValid == false)
                return;

            int* vecAPt = (int*)tempVectorBufferA.GetUnsafePtr();
            int* vecBPt = (int*)tempVectorBufferB.GetUnsafePtr();
            int* cntPt = (int*)tempCountBuffer.GetUnsafePtr();
            int* floatPt = (int*)tempFloatBufferA.GetUnsafePtr();

            int vstart = tdata.proxyCommonChunk.startIndex;
            int eindex = tdata.proxyEdgeChunk.startIndex + chunk.startIndex;
            for (int k = 0; k < chunk.dataLength; k++, eindex++)
            {
                int2 edge = edges[eindex];
                int2 vE = edge + vstart;
                var attrE0 = attributes[vE.x];
                var attrE1 = attributes[vE.y];
                if (attrE0.IsMove() == false && attrE1.IsMove() == false)
                    continue;
                int pstart = tdata.particleChunk.startIndex;
                int2 pE = edge + pstart;
                float3x2 nextPosE = new float3x2(nextPosArray[pE.x], nextPosArray[pE.y]);
                float2 depthE = new float2(vertexDepths[vE.x], vertexDepths[vE.y]);
                float2 radiusE = new float2(param.radiusCurveData.MC2EvaluateCurve(depthE.x), param.radiusCurveData.MC2EvaluateCurve(depthE.y));

                radiusE *= tdata.scaleRatio;

                float cfr = (radiusE.x + radiusE.y) * 0.5f * 1.0f;

                float mindist = float.MaxValue;
                int collisionColliderId = -1;
                float3 collisionNormal = 0;
                float3 n = 0;

                var aabbE = new AABB(nextPosE.c0 - radiusE.x, nextPosE.c0 + radiusE.x);
                var aabbE1 = new AABB(nextPosE.c1 - radiusE.y, nextPosE.c1 + radiusE.y);
                aabbE.Encapsulate(aabbE1);
                aabbE.Expand(cfr);

                float3x2 addPos = 0;
                int addCnt = 0;
                float3 addN = 0;

                int cindex = tdata.colliderChunk.startIndex;
                int ccnt = tdata.colliderCount;
                for (int i = 0; i < ccnt; i++, cindex++)
                {
                    var cflag = colliderFlagArray[cindex];
                    if (cflag.IsSet(ColliderManager.Flag_Valid) == false)
                        continue;
                    if (cflag.IsSet(ColliderManager.Flag_Enable) == false)
                        continue;

                    var ctype = DataUtility.GetColliderType(cflag);
                    var cwork = colliderWorkDataArray[cindex];
                    float dist = 100.0f;
                    float3x2 _nextPos = nextPosE;
                    switch (ctype)
                    {
                        case ColliderManager.ColliderType.Sphere:
                            dist = EdgeSphereColliderDetection(ref _nextPos, radiusE, aabbE, cfr, cwork, out n);
                            break;
                        case ColliderManager.ColliderType.CapsuleX_Center:
                        case ColliderManager.ColliderType.CapsuleY_Center:
                        case ColliderManager.ColliderType.CapsuleZ_Center:
                        case ColliderManager.ColliderType.CapsuleX_Start:
                        case ColliderManager.ColliderType.CapsuleY_Start:
                        case ColliderManager.ColliderType.CapsuleZ_Start:
                            dist = EdgeCapsuleColliderDetection(ref _nextPos, radiusE, aabbE, cfr, cwork, out n);
                            break;
                        case ColliderManager.ColliderType.Plane:
                            dist = EdgePlaneColliderDetection(ref _nextPos, radiusE, cwork, out n);
                            break;
                        default:
                            Debug.LogError($"Unknown collider type:{ctype}");
                            break;
                    }

                    if (dist <= 0.0f)
                    {
                        addPos += (_nextPos - nextPosE);
                        addN += n;
                        addCnt++;
                    }

                    if (dist <= cfr)
                    {
                        collisionColliderId = cindex;
                        collisionNormal += n;
                        mindist = math.min(mindist, dist);
                    }
                }

                if (addCnt > 0)
                {
                    addN /= addCnt;
                    float len = math.length(addN);
                    if (len > Define.System.Epsilon)
                    {
                        float t = math.min(len, 1.0f);
                        addPos /= addCnt;
                        addPos *= t;

                        InterlockUtility.AddFloat3(pE.x, addPos.c0, cntPt, vecAPt);
                        InterlockUtility.AddFloat3(pE.y, addPos.c1, cntPt, vecAPt);
                    }
                }

                if (collisionColliderId >= 0 && cfr > 0.0f && math.lengthsq(collisionNormal) > 1e-06f)
                {
                    var friction = 1.0f - math.saturate(mindist / cfr);

                    InterlockUtility.Max(pE.x, friction, floatPt);
                    InterlockUtility.Max(pE.y, friction, floatPt);

                    collisionNormal = math.normalize(collisionNormal);

                    InterlockUtility.AddFloat3(pE.x, collisionNormal, vecBPt);
                    InterlockUtility.AddFloat3(pE.y, collisionNormal, vecBPt);
                }
            }
        }

        internal unsafe static void SumEdgeConstraint(
            DataChunk chunk,
            ref TeamManager.TeamData tdata,
            ref ClothParameters param,
            ref NativeArray<float3> nextPosArray,
            ref NativeArray<float> frictionArray,
            ref NativeArray<float3> collisionNormalArray,
            ref NativeArray<float3> tempVectorBufferA,
            ref NativeArray<float3> tempVectorBufferB,
            ref NativeArray<int> tempCountBuffer,
            ref NativeArray<float> tempFloatBufferA
            )
        {
            if (tdata.UseColliderCount == 0)
                return;
            if (param.colliderCollisionConstraint.mode != Mode.Edge)
                return;
            if (chunk.IsValid == false)
                return;

            int* vecAPt = (int*)tempVectorBufferA.GetUnsafePtr();
            int* vecBPt = (int*)tempVectorBufferB.GetUnsafePtr();
            int* cntPt = (int*)tempCountBuffer.GetUnsafePtr();
            int* floatPt = (int*)tempFloatBufferA.GetUnsafePtr();

            int pindex = tdata.particleChunk.startIndex + chunk.startIndex;
            int vindex = tdata.proxyCommonChunk.startIndex + chunk.startIndex;
            for (int k = 0; k < chunk.dataLength; k++, pindex++, vindex++)
            {
                int count = tempCountBuffer[pindex];
                if (count > 0)
                {
                    float3 add = InterlockUtility.ReadAverageFloat3(pindex, cntPt, vecAPt);

                    nextPosArray[pindex] = nextPosArray[pindex] + add;
                }

                float f = InterlockUtility.ReadFloat(pindex, floatPt);
                if (f > 0.0f && f > frictionArray[pindex])
                {
                    frictionArray[pindex] = f;
                }

                float3 n = InterlockUtility.ReadFloat3(pindex, vecBPt);
                if (math.lengthsq(n) > 0.0f)
                {
                    n = math.normalize(n);
                    collisionNormalArray[pindex] = n;
                }

                tempVectorBufferA[pindex] = 0;
                tempVectorBufferB[pindex] = 0;
                tempCountBuffer[pindex] = 0;
                tempFloatBufferA[pindex] = 0;
            }
        }

        static float EdgeSphereColliderDetection(
            ref float3x2 nextPosE,
            in float2 radiusE,
            in AABB aabbE,
            float cfr,
            in ColliderManager.WorkData cwork,
            out float3 normal
            )
        {
            normal = 0;

            if (aabbE.Overlaps(cwork.aabb) == false)
                return float.MaxValue;

            float3 coldpos = cwork.oldPos.c0;
            float3 cpos = cwork.nextPos.c0;
            float cradius = cwork.radius.x;

            float s;
            s = MathUtility.ClosestPtPointSegmentRatio(coldpos, nextPosE.c0, nextPosE.c1);
            float3 c = math.lerp(nextPosE.c0, nextPosE.c1, s);

            var v = c - coldpos;
            float clen = math.length(v);
            if (clen < 1e-09f)
                return float.MaxValue;

            float3 n = v / clen;
            normal = n;

            float3 db = cpos - coldpos;

            float l1 = math.dot(n, db);
            float l = clen - l1;

            float rA = math.lerp(radiusE.x, radiusE.y, s);
            float rB = cradius;
            float thickness = rA + rB;

            if (l > (thickness + cfr))
                return float.MaxValue;

            v = c - cpos;
            l = math.dot(n, v);
            if (l > thickness)
            {
                return l - thickness;
            }

            float C = thickness - l;

            float2 b = new float2(1.0f - s, s);

            float3x2 grad = new float3x2(n * b.x, n * b.y);

            float S = math.dot(b, b);
            if (S == 0.0f)
                return float.MaxValue;

            S = C / S;

            float3x2 corr = grad * S;

            nextPosE += corr;

            return -C;
        }

        static float EdgeCapsuleColliderDetection(
            ref float3x2 nextPosE,
            in float2 radiusE,
            in AABB aabbE,
            float cfr,
            in ColliderManager.WorkData cwork,
            out float3 normal
            )
        {
            normal = 0;

            if (aabbE.Overlaps(cwork.aabb) == false)
                return float.MaxValue;

            float3 soldpos = cwork.oldPos.c0;
            float3 eoldpos = cwork.oldPos.c1;
            float3 spos = cwork.nextPos.c0;
            float3 epos = cwork.nextPos.c1;
            float sr = cwork.radius.x;
            float er = cwork.radius.y;

            float s, t;
            float3 cA, cB;
            float csqlen = MathUtility.ClosestPtSegmentSegment(nextPosE.c0, nextPosE.c1, soldpos, eoldpos, out s, out t, out cA, out cB);
            float clen = math.sqrt(csqlen);
            if (clen < 1e-09f)
                return float.MaxValue;

            var v = cA - cB;
            float3 n = v / clen;
            normal = n;

#if !MC2_DISABLE_EDGE_COLLISION_EXTENSION
            if (sr != er)
            {
                float3 soldpos2 = soldpos + n * sr;
                float3 eoldpos2 = eoldpos + n * er;

                MathUtility.ClosestPtSegmentSegment2(nextPosE.c0, nextPosE.c1, soldpos2, eoldpos2, out s, out t);

                cA = math.lerp(nextPosE.c0, nextPosE.c1, s);
                cB = math.lerp(soldpos, eoldpos, t);
                v = cA - cB;
                clen = math.length(v);
                n = v / clen;
                normal = n;
            }
#endif

            float3 dB0 = spos - soldpos;
            float3 dB1 = epos - eoldpos;


            float3 db = math.lerp(dB0, dB1, t);

            float l1 = math.dot(n, db);
            float l = clen - l1;

            float rA = math.lerp(radiusE.x, radiusE.y, s);
            float rB = math.lerp(sr, er, t);
            float thickness = rA + rB;

            if (l > (thickness + cfr))
                return float.MaxValue;

            var d = math.lerp(spos, epos, t);
            v = cA - d;
            l = math.dot(n, v);
            if (l > thickness)
            {
                return l - thickness;
            }

            float C = thickness - l;

            float2 b = new float2(1.0f - s, s);

            float3x2 grad = new float3x2(n * b.x, n * b.y);

            float S = math.dot(b, b);
            if (S == 0.0f)
                return float.MaxValue;

            S = C / S;

            float3x2 corr = grad * S;

            nextPosE += corr;

            return -C;
        }

        static float EdgePlaneColliderDetection(
            ref float3x2 nextPosE,
            in float2 radiusE,
            in ColliderManager.WorkData cwork,
            out float3 normal
            )
        {

            var cpos = cwork.nextPos.c0;
            var n = cwork.oldPos.c0;

            normal = n;

            float dist0 = MathUtility.IntersectPointPlaneDist(cpos + n * radiusE.x, n, nextPosE.c0, out nextPosE.c0);
            float dist1 = MathUtility.IntersectPointPlaneDist(cpos + n * radiusE.y, n, nextPosE.c1, out nextPosE.c1);

            return math.min(dist0, dist1);
        }
    }
}
