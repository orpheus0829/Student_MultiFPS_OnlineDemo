// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace MagicaCloth2
{
    public static class MathExtensions
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float MC2GetValue(in this float4x4 m, int index)
        {
            index = math.clamp(index, 0, 15);
            return m[index / 4][index % 4];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void MC2SetValue(ref this float4x4 m, int index, float value)
        {
            index = math.clamp(index, 0, 15);
            m[index / 4][index % 4] = value;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float MC2EvaluateCurveClamp01(in this float4x4 m, float time)
        {
            return math.saturate(DataUtility.EvaluateCurve(m, time));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float MC2EvaluateCurve(in this float4x4 m, float time)
        {
            return DataUtility.EvaluateCurve(m, time);
        }
    }
}
