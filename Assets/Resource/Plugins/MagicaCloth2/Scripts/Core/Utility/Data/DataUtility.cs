// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Runtime.CompilerServices;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public class DataUtility
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int2 PackInt2(int d0, int d1)
        {
            return d0 < d1 ? new int2(d0, d1) : new int2(d1, d0);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int2 PackInt2(in int2 d) => PackInt2(d.x, d.y);

        public static int3 PackInt3(int d0, int d1, int d2)
        {
            if (d0 < d1 && d0 < d2)
            {
                if (d1 < d2)
                    return new int3(d0, d1, d2);
                else
                    return new int3(d0, d2, d1);
            }
            if (d1 < d2)
            {
                if (d0 < d2)
                    return new int3(d1, d0, d2);
                else
                    return new int3(d1, d2, d0);
            }
            else
            {
                if (d0 < d1)
                    return new int3(d2, d0, d1);
                else
                    return new int3(d2, d1, d0);
            }
        }

        public static int3 PackInt3(in int3 d) => PackInt3(d.x, d.y, d.z);

        public static int4 PackInt4(int d0, int d1, int d2, int d3)
        {
            int w;

            if (d0 > d3)
            {
                w = d0;
                d0 = d3;
                d3 = w;
            }
            if (d1 > d2)
            {
                w = d1;
                d1 = d2;
                d2 = w;
            }

            if (d0 > d1)
            {
                w = d0;
                d0 = d1;
                d1 = w;
            }
            if (d2 > d3)
            {
                w = d2;
                d2 = d3;
                d3 = w;
            }

            if (d1 > d2)
            {
                w = d1;
                d1 = d2;
                d2 = w;
            }

            return new int4(d0, d1, d2, d3);
        }

        public static int4 PackInt4(int4 d) => PackInt4(d.x, d.y, d.z, d.w);


        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint Pack32(int hi, int low)
        {
            return (uint)hi << 16 | (uint)low & 0xffff;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint Pack32Sort(int a, int b)
        {
            if (a > b)
            {
                return (uint)b << 16 | (uint)a & 0xffff;
            }
            else
            {
                return (uint)a << 16 | (uint)b & 0xffff;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Unpack32Hi(uint pack)
        {
            return (int)((pack >> 16) & 0xffff);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Unpack32Low(uint pack)
        {
            return (int)(pack & 0xffff);
        }

#if false
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint Pack10_22(int hi, int low)
        {
            return (uint)hi << 22 | (uint)low & 0x3fffff;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Unpack10_22Hi(uint pack)
        {
            return (int)((pack >> 22) & 0x3ff);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Unpack10_22Low(uint pack)
        {
            return (int)(pack & 0x3fffff);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Unpack10_22(uint pack, out int hi, out int low)
        {
            hi = (int)((pack >> 22) & 0x3ff);
            low = (int)(pack & 0x3fffff);
        }
#endif

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint Pack12_20(int hi, int low)
        {
            return (uint)hi << 20 | (uint)low & 0xfffff;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Unpack12_20Hi(uint pack)
        {
            return (int)((pack >> 20) & 0xfff);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Unpack12_20Low(uint pack)
        {
            return (int)(pack & 0xfffff);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Unpack12_20(uint pack, out int hi, out int low)
        {
            hi = (int)((pack >> 20) & 0xfff);
            low = (int)(pack & 0xfffff);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong Pack64(int x, int y, int z, int w)
        {
            return (((ulong)x) & 0xffff) << 48 | (((ulong)y) & 0xffff) << 32 | (((ulong)z) & 0xffff) << 16 | ((ulong)w) & 0xffff;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong Pack64(in int4 a)
        {
            return Pack64(a.x, a.y, a.z, a.w);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int4 Unpack64(in ulong pack)
        {
            return new int4(
                (int)((pack >> 48) & 0xffff),
                (int)((pack >> 32) & 0xffff),
                (int)((pack >> 16) & 0xffff),
                (int)(pack & 0xffff)
                );
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Unpack64X(in ulong pack)
        {
            return (int)((pack >> 48) & 0xffff);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Unpack64Y(in ulong pack)
        {
            return (int)((pack >> 32) & 0xffff);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Unpack64Z(in ulong pack)
        {
            return (int)((pack >> 16) & 0xffff);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Unpack64W(in ulong pack)
        {
            return (int)(pack & 0xffff);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint Pack32(int x, int y, int z, int w)
        {
            return (((uint)x) & 0xff) << 24 | (((uint)y) & 0xff) << 16 | (((uint)z) & 0xff) << 8 | ((uint)w) & 0xff;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong Pack32(in int4 a)
        {
            return Pack64(a.x, a.y, a.z, a.w);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int4 Unpack32(in uint pack)
        {
            return new int4(
                (int)((pack >> 24) & 0xff),
                (int)((pack >> 16) & 0xff),
                (int)((pack >> 8) & 0xff),
                (int)(pack & 0xff)
                );
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int RemainingData(in int3 data, in int2 use)
        {
            if (data.x != use.x && data.x != use.y)
                return data.x;
            if (data.y != use.x && data.y != use.y)
                return data.y;
            return data.z;
        }

        public static float4x4 ConvertAnimationCurve(AnimationCurve curve)
        {
            float4x4 m = 0;
            for (int i = 0; i < 16; i++)
            {
                float time = i / 15.0f;
                float val = curve.Evaluate(time);
                m.MC2SetValue(i, val);
            }

            return m;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float EvaluateCurve(in float4x4 curve, float time)
        {
            const float interval = 1.0f / 15.0f;
            int index = (int)(math.saturate(time) * 15);
            time -= index * interval;
            float t = time / interval;
            return math.lerp(curve.MC2GetValue(index), curve.MC2GetValue(index + 1), t);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ExBitFlag16 SetColliderType(ExBitFlag16 flag, ColliderManager.ColliderType ctype)
        {
            flag.Value = (ushort)((flag.Value & 0xfff0) | (ushort)ctype);
            return flag;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ColliderManager.ColliderType GetColliderType(in ExBitFlag16 flag)
        {
            return (ColliderManager.ColliderType)(flag.Value & 0x000f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ExBitFlag16 SetSymmetryType(ExBitFlag16 flag, ColliderManager.SymmetryType stype)
        {
            flag.Value = (ushort)((flag.Value & 0xff0f) | (((ushort)stype) << 4));
            return flag;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ColliderManager.SymmetryType GetSymmetryType(in ExBitFlag16 flag)
        {
            return (ColliderManager.SymmetryType)((flag.Value & 0x00f0) >> 4);
        }

        public static void ArrayCopy<T>(T[] src, ref T[] dst)
        {
            if (src == null)
            {
                dst = null;
                return;
            }
            if (src.Length == 0)
            {
                dst = new T[0];
            }
            else
            {
                dst = new T[src.Length];
                Array.Copy(src, dst, src.Length);
            }
        }
    }
}
