// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Runtime.CompilerServices;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public static class MathUtility
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Clamp1(float a)
        {
            return math.clamp(a, -1.0f, 1.0f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 Project(in float3 v, in float3 n)
        {
            return math.dot(v, n) * n;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 ProjectOnPlane(in float3 v, in float3 n)
        {
            return v - math.dot(v, n) * n;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Angle(in float3 v1, in float3 v2)
        {
            float len1 = math.length(v1);
            float len2 = math.length(v2);

            Develop.Assert(len1 * len2 > 0.0f);
            float cos_sita = math.dot(v1, v2) / (len1 * len2);

            float sita = math.acos(Clamp1(cos_sita));

            return sita;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 ClampVector(float3 v, float minlength, float maxlength)
        {
            float len = math.length(v);
            if (len > 1e-09f)
            {
                if (len > maxlength)
                {
                    v *= (maxlength / len);
                }
                else if (len < minlength)
                {
                    v *= (minlength / len);
                }
            }

            return v;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 ClampVector(float3 v, float maxlength)
        {
            float len = math.length(v);
            if (len > 1e-09f && len > maxlength)
            {
                v *= (maxlength / len);
            }

            return v;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 ClampDistance(float3 from, float3 to, float maxlength)
        {
            float len = math.distance(from, to);
            if (len <= maxlength)
                return to;

            Develop.Assert(len > 0.0f);
            float t = maxlength / len;
            return math.lerp(from, to, t);
        }

        public static bool ClampAngle(in float3 dir, in float3 basedir, float maxAngle, out float3 outdir)
        {
            float3 v1 = math.normalize(dir);
            float3 v2 = math.normalize(basedir);

            float c = Clamp1(math.dot(v1, v2));
            float angle = math.acos(c);

            if (angle <= maxAngle)
            {
                outdir = dir;
                return false;
            }

            Develop.Assert(angle != 0.0f);
            float t = (angle - maxAngle) / angle;

            float3 axis = math.cross(v1, v2);
            if (math.abs(1.0f + c) < 1e-06f)
            {
                angle = (float)math.PI;

                if (v1.x > v1.y && v1.x > v1.z)
                {
                    axis = math.cross(v1, new float3(0, 1, 0));
                }
                else
                {
                    axis = math.cross(v1, new float3(1, 0, 0));
                }
            }
            else if (math.abs(1.0f - c) < 1e-06f)
            {
                outdir = dir;
                return false;
            }
            var q = quaternion.AxisAngle(math.normalize(axis), angle * t);

            outdir = math.mul(q, dir);
            return true;
        }

        public static quaternion FromToRotation(in float3 from, in float3 to, float t = 1.0f)
        {
            float3 v1 = math.normalize(from);
            float3 v2 = math.normalize(to);

            float c = Clamp1(math.dot(v1, v2));
            float angle = math.acos(c);
            float3 axis = math.cross(v1, v2);

            if (math.abs(1.0f + c) < 1e-06f)
            {
                angle = (float)math.PI;

                if (v1.x > v1.y && v1.x > v1.z)
                {
                    axis = math.cross(v1, new float3(0, 1, 0));
                }
                else
                {
                    axis = math.cross(v1, new float3(1, 0, 0));
                }
            }
            else if (math.abs(1.0f - c) < 1e-06f)
            {
                return quaternion.identity;
            }

            return quaternion.AxisAngle(math.normalize(axis), angle * t);
        }

        public static quaternion FromToRotationWithoutNormalize(in float3 v1, in float3 v2, float t = 1.0f)
        {

            float c = Clamp1(math.dot(v1, v2));
            float angle = math.acos(c);
            float3 axis = math.cross(v1, v2);

            if (math.abs(1.0f + c) < 1e-06f)
            {
                angle = (float)math.PI;

                if (v1.x > v1.y && v1.x > v1.z)
                {
                    axis = math.cross(v1, new float3(0, 1, 0));
                }
                else
                {
                    axis = math.cross(v1, new float3(1, 0, 0));
                }
            }
            else if (math.abs(1.0f - c) < 1e-06f)
            {
                return quaternion.identity;
            }

            return quaternion.AxisAngle(math.normalize(axis), angle * t);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion FromToRotation(in quaternion from, in quaternion to)
        {
            return math.mul(to, math.inverse(from));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Angle(in quaternion a, in quaternion b)
        {
            const float PI2 = math.PI * 2.0f;

            float dot = math.dot(a, b);
            if (math.abs(dot) < 0.9999f)
            {
                var ang = math.acos(Clamp1(dot)) * 2.0f;
                return ang > math.PI ? PI2 - ang : ang;
            }
            else
                return 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion ClampAngle(quaternion from, quaternion to, float maxAngle)
        {
            var ang = Angle(from, to);
            if (ang <= maxAngle)
                return to;

            Develop.Assert(ang != 0.0f);
            float t = maxAngle / ang;

            return math.slerp(from, to, t);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion ToRotation(in float3 nor, in float3 tan)
        {
#if MC2_DEBUG
            float ln = math.length(nor);
            float lt = math.length(tan);
            Develop.Assert(ln > 0.99f && ln < 1.01f);
            Develop.Assert(lt > 0.99f && lt < 1.01f);
            float dot = math.dot(nor / ln, tan / lt);
            Develop.Assert(dot != 1.0f && dot != -1.0f);
#endif
            return quaternion.LookRotation(tan, nor);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ToNormalTangent(in quaternion rot, out float3 nor, out float3 tan)
        {
            nor = math.mul(rot, math.up());
            tan = math.mul(rot, math.forward());
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 ToNormal(in quaternion rot)
        {
            return math.mul(rot, math.up());
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 ToTangent(in quaternion rot)
        {
            return math.mul(rot, math.forward());
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 ToBinormal(in quaternion rot)
        {
            return math.mul(rot, math.right());
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 Binormal(in float3 nor, in float3 tan)
        {
            return math.cross(nor, tan);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 AxisToEuler(in float3 axis)
        {
            float angy = math.atan2(axis.x, axis.z);
            float angx = math.atan2(-axis.y, math.length(axis - new float3(0, axis.y, 0)));
            return new float3(angx, angy, 0);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion AxisQuaternion(float3 dir)
        {
            return quaternion.Euler(AxisToEuler(dir));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ToAngleAxis(in quaternion q, out float angle, out float3 axis)
        {
            float a = math.abs(q.value.w) < 0.9999f ? math.acos(q.value.w) : 0;
            angle = 2.0f * a;

            float s = math.sin(a);
            if (math.abs(s) < 1e-06f)
                axis = 0;
            else
                axis = q.value.xyz / s;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 ToEuler(in quaternion q)
        {
            float3 angles = 0;

            float qx = q.value.x;
            float qy = q.value.y;
            float qz = q.value.z;
            float qw = q.value.w;

            float sinX = 2f * (qw * qx - qz * qy);
            if (math.abs(sinX) >= 0.99999f)
            {
                angles.x = math.sign(sinX) * 90f;
                angles.y = math.atan2(2f * (qw * qy + qx * qz), 1f - 2f * (qx * qx + qy * qy));
                angles.y = math.degrees(angles.y);
                angles.z = 0f;
            }
            else
            {
                angles.x = math.asin(sinX);
                angles.y = math.atan2(2f * (qw * qy + qx * qz), 1f - 2f * (qx * qx + qy * qy));
                angles.z = math.atan2(2f * (qw * qz + qx * qy), 1f - 2f * (qx * qx + qz * qz));
                angles = math.degrees(angles);
            }

            return angles;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ClosestPtPointSegmentRatio(in float3 c, in float3 a, in float3 b)
        {
            float3 ab = b - a;
            float dot = math.dot(ab, ab);
            if (dot == 0.0f)
                return 0.0f;
            float t = math.dot(c - a, ab) / dot;
            t = math.saturate(t);
            return t;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ClosestPtPointSegmentRatioNoClamp(float3 c, float3 a, float3 b)
        {
            float3 ab = b - a;
            float dot = math.dot(ab, ab);
            Develop.Assert(dot != 0.0f);
            float t = math.dot(c - a, ab) / dot;
            return t;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 ClosestPtPointSegment(float3 c, float3 a, float3 b)
        {
            float3 ab = b - a;
            float dot = math.dot(ab, ab);
            Develop.Assert(dot != 0.0f);
            float t = math.dot(c - a, ab) / dot;
            t = math.saturate(t);
            return a + t * ab;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 ClosestPtPointSegmentNoClamp(float3 c, float3 a, float3 b)
        {
            float3 ab = b - a;
            float dot = math.dot(ab, ab);
            Develop.Assert(dot != 0.0f);
            float t = math.dot(c - a, ab) / dot;
            return a + t * ab;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ClosestPtSegmentSegment(in float3 p1, in float3 q1, in float3 p2, in float3 q2, out float s, out float t, out float3 c1, out float3 c2)
        {
            float3 d1 = q1 - p1;
            float3 d2 = q2 - p2;
            float3 r = p1 - p2;
            float a = math.dot(d1, d1);
            float e = math.dot(d2, d2);
            float f = math.dot(d2, r);
            if (a <= 1e-8f && e <= 1e-8f)
            {
                s = t = 0.0f;
                c1 = p1;
                c2 = p2;
                return math.dot(c1 - c2, c1 - c2);
            }
            if (a <= 1e-8f)
            {
                s = 0.0f;
                t = math.saturate(f / e);
            }
            else
            {
                float c = math.dot(d1, r);
                if (e <= 1e-8f)
                {
                    t = 0.0f;
                    s = math.saturate(-c / a);
                }
                else
                {
                    float b = math.dot(d1, d2);
                    float denom = a * e - b * b;
                    if (denom != 0.0f)
                    {
                        s = math.saturate((b * f - c * e) / denom);
                    }
                    else
                    {
                        s = 0.0f;
                    }
                    t = (b * s + f) / e;
                    if (t < 0.0f)
                    {
                        t = 0.0f;
                        s = math.saturate(-c / a);
                    }
                    else if (t > 1.0f)
                    {
                        t = 1.0f;
                        s = math.saturate((b - c) / a);
                    }
                }
            }

            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;

            return math.dot(c1 - c2, c1 - c2);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ClosestPtSegmentSegment2(in float3 p1, in float3 q1, in float3 p2, in float3 q2, out float s, out float t)
        {
            float3 d1 = q1 - p1;
            float3 d2 = q2 - p2;
            float3 r = p1 - p2;
            float a = math.dot(d1, d1);
            float e = math.dot(d2, d2);
            float f = math.dot(d2, r);
            if (a <= 1e-8f && e <= 1e-8f)
            {
                s = t = 0.0f;
            }
            else if (a <= 1e-8f)
            {
                s = 0.0f;
                t = math.saturate(f / e);
            }
            else
            {
                float c = math.dot(d1, r);
                if (e <= 1e-8f)
                {
                    t = 0.0f;
                    s = math.saturate(-c / a);
                }
                else
                {
                    float b = math.dot(d1, d2);
                    float denom = a * e - b * b;
                    if (denom != 0.0f)
                    {
                        s = math.saturate((b * f - c * e) / denom);
                    }
                    else
                    {
                        s = 0.0f;
                    }
                    t = (b * s + f) / e;
                    if (t < 0.0f)
                    {
                        t = 0.0f;
                        s = math.saturate(-c / a);
                    }
                    else if (t > 1.0f)
                    {
                        t = 1.0f;
                        s = math.saturate((b - c) / a);
                    }
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 ClosestPtPointTriangle(in float3 p, in float3 a, in float3 b, in float3 c, out float3 uvw)
        {
            uvw = 0;
            float v = 0, w = 0;

            var ab = b - a;
            var ac = c - a;
            var ap = p - a;
            float d1 = math.dot(ab, ap);
            float d2 = math.dot(ac, ap);
            if (d1 <= 0.0f && d2 <= 0.0f)
            {
                uvw.x = 1;
                return a;
            }

            var bp = p - b;
            float d3 = math.dot(ab, bp);
            float d4 = math.dot(ac, bp);
            if (d3 >= 0.0f && d4 <= d3)
            {
                uvw.y = 1;
                return b;
            }

            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0.0f && d1 >= 0.0f && d3 <= 0.0f)
            {
                Develop.Assert((d1 - d3) != 0.0f);
                v = d1 / (d1 - d3);
                uvw = new float3(1 - v, v, 0);
                return a + v * ab;
            }

            var cp = p - c;
            float d5 = math.dot(ab, cp);
            float d6 = math.dot(ac, cp);
            if (d6 >= 0.0f && d5 <= d6)
            {
                uvw.z = 1;
                return c;
            }

            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0.0f && d2 >= 0.0f && d6 <= 0.0f)
            {
                Develop.Assert((d2 - d6) != 0.0f);
                w = d2 / (d2 - d6);
                uvw = new float3(1 - w, 0, w);
                return a + w * ac;
            }

            float va = d3 * d6 - d5 * d4;
            if (va <= 0.0f && (d4 - d3) >= 0.0f && (d5 - d6) >= 0.0f)
            {
                float g = (d4 - d3) + (d5 - d6);
                Develop.Assert(g != 0.0f);
                w = (d4 - d3) / g;
                uvw = new float3(0, 1 - w, w);
                return b + w * (c - b);
            }

            float h = va + vb + vc;
            Develop.Assert(h != 0.0f);
            float denom = 1.0f / h;
            v = vb * denom;
            w = vc * denom;
            uvw = new float3(1 - v - w, v, w);
            return a + ab * v + ac * w;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool PointInTriangleUVW(float3 uvw)
        {
            return math.all(uvw);
        }


        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 TriangleCenter(in float3 p0, in float3 p1, in float3 p2)
        {
            return (p0 + p1 + p2) / 3.0f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 TriangleNormal(in float3 p0, in float3 p1, in float3 p2)
        {
            var c = math.cross(p1 - p0, p2 - p0);
#if MC2_DEBUG
            Develop.Assert(math.length(c) > 0.0f);
#endif
            return math.normalize(c);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float TriangleArea(in float3 p0, in float3 p1, in float3 p2)
        {
            var c = math.cross(p1 - p0, p2 - p0);
            return math.length(c);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsSafeTriangle(in float3 p0, in float3 p1, in float3 p2)
        {
            return TriangleArea(p0, p1, p2) > 1e-06f;
        }

        public static float3 TriangleTangent(in float3 p0, in float3 p1, in float3 p2, in float2 uv0, in float2 uv1, in float2 uv2)
        {
            float3 distBA = p1 - p0;
            float3 distCA = p2 - p0;
            float2 tdistBA = uv1 - uv0;
            float2 tdistCA = uv2 - uv0;
            float area = tdistBA.x * tdistCA.y - tdistBA.y * tdistCA.x;
            float3 tan = 0;
            if (area == 0.0f)
            {
#if MC2_DEBUG
                Debug.LogWarning($"Calc tangent area = 0!\np0:{p0},p1:{p1},p2:{p2}\nuv0:{uv0},uv1:{uv1},uv2:{uv2}");
#endif

                area = 1;
            }

            {
                float delta = 1.0f / area;
                tan = new float3(
                    (distBA.x * tdistCA.y) + (distCA.x * -tdistBA.y),
                    (distBA.y * tdistCA.y) + (distCA.y * -tdistBA.y),
                    (distBA.z * tdistCA.y) + (distCA.z * -tdistBA.y)
                    ) * delta;
                tan = -tan;
            }

            tan = math.normalizesafe(tan, 0);

            return tan;
        }

#if false
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion TriangleRotation(float3 p0, float3 p1, float3 p2)
        {
            var n = TriangleNormal(p0, p1, p2);
            var cen = TriangleCenter(p0, p1, p2);
            var tan = math.normalize(p0 - cen);
            return quaternion.LookRotation(tan, n);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion TriangleCenterRotation(float3 p0, float3 p1, float3 p2, float3 p3)
        {
            var n0 = TriangleNormal(p0, p2, p3);
            var n1 = TriangleNormal(p1, p3, p2);
            var n = (n0 + n1) * 0.5f;
            var tan = math.normalize(p3 - p2);
            return quaternion.LookRotation(tan, n);
        }
#endif

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float TriangleAngle(in float3 v0, in float3 v1, in float3 v2, in float3 v3)
        {
            var ev = v1 - v0;
            var va = v2 - v0;
            var vb = v3 - v0;
            var na = math.cross(va, ev);
            var nb = math.cross(ev, vb);
            float ang = Angle(na, nb);

            return ang;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float DistanceTriangleCenter(float3 p, float3 p0, float3 p1, float3 p2)
        {
            var cen = (p0 + p1 + p2) / 3.0f;
            return math.distance(p, cen);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float DirectionPointTriangle(float3 p, float3 a, float3 b, float3 c)
        {
            var ab = b - a;
            var ac = c - a;
            var ap = p - a;

            float3 n = math.cross(ab, ac);

            float d = math.dot(ap, n);
            return math.sign(d);
        }

        public static int2 GetRestTriangleVertex(int3 tri1, int3 tri2, int2 edge)
        {
            int2 r = -1;

            for (int i = 0; i < 3; i++)
            {
                var val = tri1[i];
                if (val != edge.x && val != edge.x && val != edge.y && val != edge.y)
                {
                    r[0] = val;
                    break;
                }
            }
            for (int i = 0; i < 3; i++)
            {
                var val = tri2[i];
                if (val != edge.x && val != edge.x && val != edge.y && val != edge.y)
                {
                    r[1] = val;
                    break;
                }
            }

            return r;
        }

        public static int2 GetCommonEdgeFromTrianglePair(int3 tri1, int3 tri2)
        {
            int2 e = 0;
            int eindex = 0;

            for (int i = 0; i < 3; i++)
            {
                if (tri1[i] == tri2.x || tri1[i] == tri2.y || tri1[i] == tri2.z)
                {
                    e[eindex] = tri1[i];
                    eindex++;
                }
            }
            if (eindex != 2)
            {
                Debug.LogError("Common edge nothing!");
                return 0;
            }

            if (e.x > e.y)
            {
                int w = e.x;
                e.x = e.y;
                e.y = w;
            }

            return e;
        }

        public static int4 GetTrianglePairIndices(int3 tri1, int3 tri2)
        {
            int2 e = GetCommonEdgeFromTrianglePair(tri1, tri2);
            Debug.Assert((e.x > 0 || e.y > 0) && e.x != e.y);

            int4 r = new int4(0, 0, e.x, e.y);
            for (int i = 0; i < 3; i++)
            {
                if (tri1[i] != e.x && tri1[i] != e.y)
                    r[0] = tri1[i];
                if (tri2[i] != e.x && tri2[i] != e.y)
                    r[1] = tri2[i];
            }

            return r;
        }

        public static int GetUnuseTriangleIndex(int3 tri, int2 edge)
        {
            if (tri.x != edge.x && tri.x != edge.y)
                return tri.x;
            if (tri.y != edge.x && tri.y != edge.y)
                return tri.y;
            if (tri.z != edge.x && tri.z != edge.y)
                return tri.z;

            return -1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetTrianglePairAngle(float3 pos0, float3 pos1, float3 pos2, float3 pos3)
        {
            var va = pos3 - pos2;
            var vb = pos0 - pos2;
            var vc = pos1 - pos2;

            var n0 = math.cross(va, vb);
            var n1 = math.cross(vc, va);

            float ang = Angle(n0, n1);
            return ang;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int3 FlipTriangle(in int3 tri)
        {
            return tri.xzy;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void GetTriangleSphere(float3 pos0, float3 pos1, float3 pos2, out float3 sc, out float sr)
        {
            float3 max = math.max(math.max(pos0, pos1), pos2);
            float3 min = math.min(math.min(pos0, pos1), pos2);
            sc = (min + max) * 0.5f;
            sr = math.distance(min, max) * 0.5f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 LocalToWorldMatrix(in float3 wpos, in quaternion wrot, in float3 wscl)
        {
            return Matrix4x4.TRS(wpos, wrot, wscl);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 WorldToLocalMatrix(in float3 wpos, in quaternion wrot, in float3 wscl)
        {
            return math.inverse(Matrix4x4.TRS(wpos, wrot, wscl));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 TransformPoint(in float3 pos, in float3 wpos, in quaternion wrot, in float3 wscl)
        {
            return math.transform(Matrix4x4.TRS(wpos, wrot, wscl), pos);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 TransformPoint(in float3 pos, in float4x4 m)
        {
            return math.transform(m, pos);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 TransformVector(in float3 vec, in float4x4 m)
        {
            return math.mul(m, new float4(vec, 0)).xyz;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 TransformDirection(in float3 dir, in float4x4 m)
        {
            float len = math.length(dir);
            if (len > 0.0f)
                return math.normalize(TransformVector(dir, m)) * len;
            else
                return dir;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 TransformNormal(in float3 dir, in float4x4 m, float3 errDir)
        {
            return math.normalizesafe(TransformVector(dir, m), errDir);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion TransformRotation(in quaternion rot, in float4x4 m, in float3 normalTangentFlip)
        {
            ToNormalTangent(rot, out float3 nor, out float3 tan);
            nor = math.mul(m, new float4(nor, 0)).xyz * normalTangentFlip.y;
            tan = math.mul(m, new float4(tan, 0)).xyz * normalTangentFlip.z;
            return quaternion.LookRotation(tan, nor);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float TransformDistance(in float dist, in float4x4 localToWorldMatrix)
        {
            var dist3 = math.mul(localToWorldMatrix, new float4(dist, dist, dist, 0)).xyz;
            return math.csum(dist3) / 3;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void TransformPositionNormalTangent(in float3 tpos, in quaternion trot, in float3 tscl, ref float3 pos, ref float3 nor, ref float3 tan)
        {
            pos *= tscl;
            pos = math.mul(trot, pos);
            pos += tpos;

            nor = math.mul(trot, nor);

            tan = math.mul(trot, tan);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float TransformLength(float length, in float4x4 matrix)
        {
            return math.length(math.mul(matrix, new float4(length, length, length, 0)).xyz) / 1.73205f;
        }


        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 InverseTransformPoint(in float3 pos, in float4x4 worldToLocalMatrix)
        {
            return math.transform(worldToLocalMatrix, pos);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 InverseTransformPoint(in float3 pos, in float3 wpos, in quaternion wrot, in float3 wscl)
        {
            return math.transform(math.inverse(Matrix4x4.TRS(wpos, wrot, wscl)), pos);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 InverseTransformVector(in float3 vec, in float4x4 worldToLocalMatrix)
        {
            return math.mul(worldToLocalMatrix, new float4(vec, 0)).xyz;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 InverseTransformVector(in float3 vec, in quaternion rot)
        {
            return math.mul(math.inverse(rot), vec);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 InverseTransformDirection(in float3 dir, in float4x4 worldToLocalMatrix)
        {
            float len = math.length(dir);
            if (len > 0.0f)
                return math.normalize(InverseTransformVector(dir, worldToLocalMatrix)) * len;
            else
                return dir;
        }


        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 Transform(in float4x4 fromLocalToWorldMatrix, in float4x4 toWorldToLocalMatrix)
        {
            return math.mul(toWorldToLocalMatrix, fromLocalToWorldMatrix);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool CompareMatrix(in float4x4 m1, in float4x4 m2)
        {
#if true
            var b4 = m1 == m2;
            return math.all(b4.c0) && math.all(b4.c1) && math.all(b4.c2) && math.all(b4.c3);
#else
            return math.hash(m1) == math.hash(m2);
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool CompareTransform(in float3 pos1, in quaternion rot1, in float3 scl1, in float3 pos2, in quaternion rot2, in float3 scl2)
        {
            return pos1.Equals(pos2) && rot1.Equals(rot2) && scl1.Equals(scl2);
        }

        public static bool IntersectSegmentTriangle(in float3 p, in float3 q, float3 a, float3 b, float3 c, bool doubleSide, out float u, out float v, out float w, out float t)
        {
            t = 0.0f;
            u = 0.0f;
            v = 0.0f;
            w = 0.0f;

            var ab = b - a;
            var ac = c - a;
            var qp = p - q;

            float3 n = math.cross(ab, ac);

            float d = math.dot(qp, n);

            if (math.abs(d) < 1e-09f)
                return false;

            if (doubleSide == false)
            {
                if (d <= 0.0f)
                    return false;
            }
            else if (d < 0.0f)
            {
                n = -n;
                float3 x = b;
                b = c;
                c = x;
                ab = b - a;
                ac = c - a;
                d = math.dot(qp, n);
            }

            var ap = p - a;
            t = math.dot(ap, n);
            if (t < 0.0f)
                return false;
            if (t > d)
                return false;

            float3 e = math.cross(qp, ap);
            v = math.dot(ac, e);
            if (v < 0.0f || v > d)
                return false;
            w = -math.dot(ab, e);
            if (w < 0.0f || (v + w) > d)
                return false;

            float ood = 1.0f / d;
            t *= ood;
            v *= ood;
            w *= ood;
            u = 1.0f - v - w;

            return true;
        }

        public static bool IntersectSegmentTriangle(in float3 p, in float3 q, float3 a, float3 b, float3 c)
        {
            var ab = b - a;
            var ac = c - a;
            var qp = p - q;

            float3 n = math.cross(ab, ac);

            float d = math.dot(qp, n);

            if (math.abs(d) < 1e-09f)
                return false;

            if (d < 0.0f)
            {
                n = -n;
                float3 x = b;
                b = c;
                c = x;
                ab = b - a;
                ac = c - a;
                d = math.dot(qp, n);
            }

            var ap = p - a;
            var t = math.dot(ap, n);
            if (t < 0.0f)
                return false;
            if (t > d)
                return false;

            float3 e = math.cross(qp, ap);
            var v = math.dot(ac, e);
            if (v < 0.0f || v > d)
                return false;
            var w = -math.dot(ab, e);
            if (w < 0.0f || (v + w) > d)
                return false;

            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float IntersectPointPlaneDist(in float3 planePos, in float3 planeDir, in float3 pos, out float3 outPos)
        {
            float3 v = pos - planePos;

            float3 gv = Project(v, planeDir);
            var len = math.length(gv);

            if (math.dot(planeDir, v) < 0.0f)
            {
                outPos = pos - gv;

                return -len;
            }
            else
            {
                outPos = pos;

                return len;
            }
        }


        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IntersectRaySphere(in float3 p, in float3 d, in float3 sc, in float sr, ref float t, ref float3 q)
        {
            float3 m = p - sc;
            float b = math.dot(m, d);
            float c = math.dot(m, m) - sr * sr;
            if (c > 0.0f && b > 0.0f)
                return false;
            float discr = b * b - c;
            if (discr < 0.0f)
                return false;
            t = -b - math.sqrt(discr);
            if (t < 0.0f)
                t = 0.0f;
            q = p + t * d;
            return true;
        }

        public static float SqDistPointSegment(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a;
            Vector3 ac = c - a;
            Vector3 bc = c - b;
            float e = Vector3.Dot(ac, ab);

            if (e <= 0)
                return Vector3.Dot(ac, ac);
            float f = Vector3.Dot(ab, ab);
            if (e >= f)
                return Vector3.Dot(bc, bc);

            Develop.Assert(f != 0.0f);
            return Vector3.Dot(ac, ac) - e * e / f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsNaN(float3 v)
        {
            return math.any(math.isnan(v));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsNaN(float4 v)
        {
            return math.any(math.isnan(v));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsNaN(quaternion q)
        {
            return math.any(math.isnan(q.value));
        }

        public static float3 ShiftPosition(in float3 oldPos, in float3 oldPivotPosition, in float3 shiftVector, in quaternion shiftRotation)
        {
            float3 lpos = oldPos - oldPivotPosition;
            lpos = math.mul(shiftRotation, lpos);
            lpos += shiftVector;
            return oldPivotPosition + lpos;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float CalcMass(float depth)
        {
            var a = (1.0f - depth);
            return 1.0f + a * a * Define.System.DepthMass;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float CalcInverseMass(float friction)
        {
            float mass = 1.0f + friction * Define.System.FrictionMass;

            Develop.Assert(mass > 0.0f);
            return 1.0f / mass;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float CalcInverseMass(float friction, float depth)
        {
            float mass = 1.0f;

            mass += friction * Define.System.FrictionMass;

            var a = (1.0f - depth);
            mass += a * a * Define.System.DepthMass;

            Develop.Assert(mass > 0.0f);
            return 1.0f / mass;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float CalcInverseMass(float friction, float depth, bool fix, float fixMass)
        {

            return fix ? (1.0f / fixMass) : CalcInverseMass(friction, depth);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float CalcSelfCollisionInverseMass(float friction, bool fix, float clothMass)
        {
            float mass = fix ? Define.System.SelfCollisionFixedMass : 1.0f + friction * Define.System.SelfCollisionFrictionMass;
            mass += clothMass * Define.System.SelfCollisionClothMass;
            Develop.Assert(mass > 0.0f);
            return 1.0f / mass;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int2 CalcSplitRange(int dataLength, int divCount, int divIndex)
        {
            if (dataLength <= 0)
                return -1;

            if (dataLength < divCount)
            {
                if (divIndex < dataLength)
                    return new int2(divIndex, divIndex + 1);
                else
                    return -1;
            }

            float segment = (float)dataLength / divCount;
            int start = (int)(segment * divIndex);
            int end = (divIndex == divCount - 1) ? dataLength : (int)(segment * (divIndex + 1));
            return new int2(start, end);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static DataChunk GetWorkerChunk(int dataLenght, int workerCount, int workerIndex)
        {
            int2 range = CalcSplitRange(dataLenght, workerCount, workerIndex);
            if (range.x < 0)
                return DataChunk.Empty;
            else
                return new DataChunk(range.x, range.y - range.x);
        }
    }
}
