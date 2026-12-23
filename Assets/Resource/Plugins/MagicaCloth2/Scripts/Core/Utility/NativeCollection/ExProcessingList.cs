// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace MagicaCloth2
{
    public unsafe class ExProcessingList<T> : IDisposable, IValid where T : struct
    {
        public NativeReference<int> Counter;

        public NativeArray<T> Buffer;

        public void Dispose()
        {
            if (Counter.IsCreated)
                Counter.Dispose();
            if (Buffer.IsCreated)
                Buffer.Dispose();
        }

        public bool IsValid()
        {
            return Counter.IsCreated;
        }

        public ExProcessingList()
        {
            Counter = new NativeReference<int>(Allocator.Persistent);
        }

        public void UpdateBuffer(int capacity)
        {
            if (Buffer.IsCreated == false || Buffer.Length < capacity)
            {
                if (Buffer.IsCreated)
                    Buffer.Dispose();
                Buffer = new NativeArray<T>(capacity, Allocator.Persistent);
            }
        }

        public int* GetJobSchedulePtr()
        {
            return (int*)Counter.GetUnsafePtrWithoutChecks();
        }

        public override string ToString()
        {
            int counter = Counter.IsCreated ? Counter.Value : 0;
            int bufferLength = Buffer.IsCreated ? Buffer.Length : 0;
            return $"ExProcessingList BufferLength:{bufferLength} Counter:{counter}";
        }
    }
}
