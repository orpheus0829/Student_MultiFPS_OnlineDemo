// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace MagicaCloth2
{
    [System.Serializable]
    public struct AABB : IEquatable<AABB>
    {
        public float3 Min;

        public float3 Max;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public AABB(in float3 min, in float3 max)
        {
            Min = min;
            Max = max;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AABB CreateFromCenterAndExtents(float3 center, float3 extents)
        {
            return CreateFromCenterAndHalfExtents(center, extents * 0.5f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AABB CreateFromCenterAndHalfExtents(float3 center, float3 halfExtents)
        {
            return new AABB(center - halfExtents, center + halfExtents);
        }

        public float3 Extents => Max - Min;

        public float3 HalfExtents => (Max - Min) * 0.5f;

        public float3 Center => (Max + Min) * 0.5f;

        public float MaxSideLength
        {
            get
            {
                var ext = Extents;
                return math.max(math.max(ext.x, ext.y), ext.z);
            }
        }

        public bool IsValid => math.all(Min <= Max);

        public float SurfaceArea
        {
            get
            {
                float3 diff = Max - Min;
                return 2 * math.dot(diff, diff.yzx);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Contains(in float3 point) => math.all(point >= Min & point <= Max);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Contains(in AABB aabb) => math.all((Min <= aabb.Min) & (Max >= aabb.Max));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Overlaps(in AABB aabb)
        {
            return math.all(Max >= aabb.Min & Min <= aabb.Max);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Expand(float signedDistance)
        {
            Min -= signedDistance;
            Max += signedDistance;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Encapsulate(in AABB aabb)
        {
            Min = math.min(Min, aabb.Min);
            Max = math.max(Max, aabb.Max);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Encapsulate(in float3 point)
        {
            Min = math.min(Min, point);
            Max = math.max(Max, point);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Equals(AABB other)
        {
            return Min.Equals(other.Min) && Max.Equals(other.Max);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Transform(in float4x4 toM)
        {
            float3 min = math.transform(toM, Min);
            float3 max = math.transform(toM, Max);
            Min = math.min(min, max);
            Max = math.max(min, max);
        }

        public override string ToString()
        {
            return $"AABB Center:{Center}, HalfExtents:{HalfExtents}, Min:{Min}, Max:{Max}";
        }
    }

}
