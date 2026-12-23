// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Runtime.CompilerServices;
using System.Threading;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace MagicaCloth2
{
    static class NativeReferenceExtensions
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        unsafe public static int MC2InterlockedStartIndex(ref this NativeReference<int> counter, int dataCount)
        {
            int* cntPt = (int*)counter.GetUnsafePtr();
            int start = Interlocked.Add(ref *cntPt, dataCount) - dataCount;
            return start;
        }
    }
}
