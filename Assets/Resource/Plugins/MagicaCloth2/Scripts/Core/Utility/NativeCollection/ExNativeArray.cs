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
    public class ExNativeArray<T> : IDisposable where T : unmanaged
    {
        NativeArray<T> nativeArray;

        List<DataChunk> emptyChunks = new List<DataChunk>();

        int useCount;

        public void Dispose()
        {
            if (nativeArray.IsCreated)
            {
                nativeArray.Dispose();
            }
            emptyChunks.Clear();
            useCount = 0;
        }

        public bool IsValid => nativeArray.IsCreated;

        public int Length => nativeArray.IsCreated ? nativeArray.Length : 0;

        public int Count => useCount;

        public ExNativeArray()
        {
        }

        public ExNativeArray(int emptyLength, bool create = false) : this()
        {
            if (emptyLength > 0)
            {
                nativeArray = new NativeArray<T>(emptyLength, Allocator.Persistent);
                var chunk = new DataChunk(0, emptyLength);
                emptyChunks.Add(chunk);

                if (create)
                {
                    AddRange(emptyLength);
                }
            }
            else if (create)
            {
                nativeArray = new NativeArray<T>(0, Allocator.Persistent);
            }
        }

        public ExNativeArray(int emptyLength, T fillData) : this(emptyLength)
        {
            if (emptyLength > 0)
                Fill(fillData);
        }

        public ExNativeArray(NativeArray<T> dataArray) : this()
        {
            AddRange(dataArray);
        }

        public ExNativeArray(T[] dataArray) : this()
        {
            AddRange(dataArray);
        }

#if false
        public void SetUseCount(int count)
        {
            useCount = count;
            emptyChunks.Clear();
            if (useCount > Length)
            {
                var chunk = new DataChunk(useCount, Length - useCount);
                emptyChunks.Add(chunk);
            }
        }
#endif

        public DataChunk AddRange(int dataLength)
        {
            if (dataLength == 0)
            {
                if (nativeArray.IsCreated == false)
                    nativeArray = new NativeArray<T>(0, Allocator.Persistent);

                return DataChunk.Empty;
            }

            var chunk = GetEmptyChunk(dataLength);

            if (chunk.IsValid == false)
            {
                int nowLength = Length;
                int nextLength = Length + math.max(dataLength, nowLength);
                if (nowLength == 0)
                {
                    if (nativeArray.IsCreated)
                        nativeArray.Dispose();
                    nativeArray = new NativeArray<T>(nextLength, Allocator.Persistent);
                    chunk.dataLength = dataLength;
                }
                else
                {
                    var newNativeArray = new NativeArray<T>(nextLength, Allocator.Persistent);

                    NativeArray<T>.Copy(nativeArray, newNativeArray, nowLength);
                    nativeArray.Dispose();
                    nativeArray = newNativeArray;

                    chunk.startIndex = nowLength;
                    chunk.dataLength = dataLength;

                    int last = nowLength + dataLength;
                    if (last < nextLength)
                    {
                        var emptyChunk = new DataChunk(last, nextLength - last);
                        AddEmptyChunk(emptyChunk);
                    }
                }
            }

            useCount = math.max(useCount, chunk.startIndex + chunk.dataLength);

            return chunk;
        }

        public DataChunk AddRange(int dataLength, T fillData = default(T))
        {
            var chunk = AddRange(dataLength);
            Fill(chunk, fillData);
            return chunk;
        }

        public DataChunk AddRange(T[] array)
        {
            if (array == null || array.Length == 0)
                return DataChunk.Empty;

            int dataLength = array.Length;
            var chunk = AddRange(dataLength);

            NativeArray<T>.Copy(array, 0, nativeArray, chunk.startIndex, dataLength);

            return chunk;
        }

        public DataChunk AddRange(NativeArray<T> narray, int length = 0)
        {
            if (narray.IsCreated == false || narray.Length == 0)
                return DataChunk.Empty;

            int dataLength = length > 0 ? length : narray.Length;
            var chunk = AddRange(dataLength);
            NativeArray<T>.Copy(narray, 0, nativeArray, chunk.startIndex, dataLength);

            return chunk;
        }

        public DataChunk AddRange(ExNativeArray<T> exarray)
        {
            return AddRange(exarray.GetNativeArray(), exarray.Count);
        }

        public DataChunk AddRange(ExSimpleNativeArray<T> exarray)
        {
            return AddRange(exarray.GetNativeArray(), exarray.Count);
        }

        public unsafe DataChunk AddRange<U>(U[] array) where U : struct
        {
            if (array == null || array.Length == 0)
                return DataChunk.Empty;

            int dstSize = UnsafeUtility.SizeOf<T>();
            int dataLength = array.Length;
            var chunk = AddRange(dataLength);

            ulong src_gcHandle;
            void* src_p = UnsafeUtility.PinGCArrayAndGetDataAddress(array, out src_gcHandle);
            byte* dst_p = (byte*)nativeArray.GetUnsafePtr();

            UnsafeUtility.MemCpy(dst_p + chunk.startIndex * dstSize, src_p, dataLength * dstSize);
            UnsafeUtility.ReleaseGCObject(src_gcHandle);

            return chunk;
        }

        public DataChunk AddRange<U>(NativeArray<U> udata) where U : struct
        {
            if (udata.IsCreated == false || udata.Length == 0)
                return DataChunk.Empty;

            int dataLength = udata.Length;
            var chunk = AddRange(dataLength);

            NativeArray<T>.Copy(udata.Reinterpret<T>(), 0, nativeArray, chunk.startIndex, dataLength);

            return chunk;
        }

        public unsafe DataChunk AddRangeTypeChange<U>(U[] array) where U : struct
        {
            if (array == null || array.Length == 0)
                return DataChunk.Empty;

            int srcSize = UnsafeUtility.SizeOf<U>();
            int dstSize = UnsafeUtility.SizeOf<T>();

            int dataLength = (array.Length * srcSize) / dstSize;
            var chunk = AddRange(dataLength);

            ulong src_gcHandle;
            void* src_p = UnsafeUtility.PinGCArrayAndGetDataAddress(array, out src_gcHandle);
            byte* dst_p = (byte*)nativeArray.GetUnsafePtr();

            UnsafeUtility.MemCpy(dst_p + chunk.startIndex * dstSize, src_p, dataLength * dstSize);
            UnsafeUtility.ReleaseGCObject(src_gcHandle);

            return chunk;
        }

        public unsafe DataChunk AddRangeStride<U>(U[] array) where U : struct
        {
            if (array == null || array.Length == 0)
                return DataChunk.Empty;

            int srcSize = UnsafeUtility.SizeOf<U>();
            int dstSize = UnsafeUtility.SizeOf<T>();
            int dataLength = array.Length;
            var chunk = AddRange(dataLength);

            ulong src_gcHandle;
            void* src_p = UnsafeUtility.PinGCArrayAndGetDataAddress(array, out src_gcHandle);
            byte* dst_p = (byte*)nativeArray.GetUnsafePtr();
            int elementSize = math.min(srcSize, dstSize);

            UnsafeUtility.MemCpyStride(dst_p + chunk.startIndex * dstSize, dstSize, src_p, srcSize, elementSize, dataLength);
            UnsafeUtility.ReleaseGCObject(src_gcHandle);

            return chunk;
        }

        public DataChunk Add(T data)
        {
            var chunk = AddRange(1);
            nativeArray[chunk.startIndex] = data;
            return chunk;
        }

        public DataChunk Expand(DataChunk c, int newDataLength)
        {
            Develop.Assert(c.IsValid);
            if (c.IsValid == false)
                return c;
            if (newDataLength <= c.dataLength)
                return c;

            var nc = AddRange(newDataLength);

            NativeArray<T>.Copy(nativeArray, c.startIndex, nativeArray, nc.startIndex, c.dataLength);

            Remove(c);

            return nc;
        }

        public DataChunk ExpandAndFill(DataChunk c, int newDataLength, T fillData = default(T), T clearData = default(T))
        {
            Develop.Assert(c.IsValid);
            if (c.IsValid == false)
                return c;
            if (newDataLength <= c.dataLength)
                return c;

            var nc = AddRange(newDataLength, fillData);

            NativeArray<T>.Copy(nativeArray, c.startIndex, nativeArray, nc.startIndex, c.dataLength);

            RemoveAndFill(c, clearData);

            return nc;
        }

        public T[] ToArray()
        {
            return nativeArray.ToArray();
        }

        public void CopyTo(T[] array)
        {
            NativeArray<T>.Copy(nativeArray, array);
        }

        public void CopyTo(T[] array, int startIndex)
        {
            Debug.Assert(array != null);
            NativeArray<T>.Copy(nativeArray, startIndex, array, 0, array.Length);
        }

        public void CopyTo<U>(U[] array) where U : struct
        {
            NativeArray<U>.Copy(nativeArray.Reinterpret<U>(), array);
        }

        public void CopyFrom(NativeArray<T> array)
        {
            NativeArray<T>.Copy(array, nativeArray);
        }

        public void CopyFrom(T[] array, int startIndex)
        {
            Debug.Assert(array != null);
            NativeArray<T>.Copy(array, 0, nativeArray, startIndex, array.Length);
        }

        public void CopyFrom<U>(NativeArray<U> array) where U : struct
        {
            NativeArray<T>.Copy(array.Reinterpret<T>(), nativeArray);
        }

        public void CopyFrom<U>(NativeArray<U> array, int dstIndex, int length) where U : struct
        {
            NativeArray<T>.Copy(array.Reinterpret<T>(), 0, nativeArray, dstIndex, length);
        }

        public unsafe void CopyTypeChange<U>(U[] array) where U : struct
        {
            int srcSize = UnsafeUtility.SizeOf<T>();
            int dstSize = UnsafeUtility.SizeOf<U>();
            int dataLength = (Length * srcSize) / dstSize;

            byte* src_p = (byte*)nativeArray.GetUnsafePtr();
            ulong dst_gcHandle;
            void* dst_p = UnsafeUtility.PinGCArrayAndGetDataAddress(array, out dst_gcHandle);

            UnsafeUtility.MemCpy(dst_p, src_p, dataLength * dstSize);
            UnsafeUtility.ReleaseGCObject(dst_gcHandle);
        }

        public unsafe void CopyTypeChangeStride<U>(U[] array) where U : struct
        {
            int srcSize = UnsafeUtility.SizeOf<T>();
            int dstSize = UnsafeUtility.SizeOf<U>();
            int dataLength = Length;

            byte* src_p = (byte*)nativeArray.GetUnsafePtr();
            ulong dst_gcHandle;
            void* dst_p = UnsafeUtility.PinGCArrayAndGetDataAddress(array, out dst_gcHandle);

            int elementSize = srcSize;

            UnsafeUtility.MemCpyStride(dst_p, dstSize, src_p, srcSize, elementSize, dataLength);
            UnsafeUtility.ReleaseGCObject(dst_gcHandle);
        }

        public void AddEmpty(int dataLength)
        {
            var chunk = AddRange(dataLength);
            Remove(chunk);
        }

        public void Remove(DataChunk chunk)
        {
            if (chunk.IsValid == false)
                return;

            AddEmptyChunk(chunk);

            if ((chunk.startIndex + chunk.dataLength) == useCount)
            {
                useCount = 0;
                foreach (var echunk in emptyChunks)
                {
                    useCount = math.max(useCount, echunk.startIndex);
                }
            }
        }

        public void Remove(int index)
        {
            Remove(new DataChunk(index));
        }

        public void RemoveAndFill(DataChunk chunk, T clearData = default(T))
        {
            Remove(chunk);

            Fill(chunk, clearData);
        }

        public void Fill(T fillData = default(T))
        {
            if (IsValid == false)
                return;

            FillInternal(0, nativeArray.Length, fillData);
        }

        public void Fill(DataChunk chunk, T fillData = default(T))
        {
            if (IsValid == false || chunk.IsValid == false)
                return;

            FillInternal(chunk.startIndex, chunk.dataLength, fillData);
        }

        unsafe void FillInternal(int start, int size, T fillData = default(T))
        {
            void* dst_p = nativeArray.GetUnsafePtr();
            int index = start;
            for (int i = 0; i < size; i++, index++)
            {
                UnsafeUtility.WriteArrayElement<T>(dst_p, index, fillData);
            }
        }


        public void Clear()
        {
            emptyChunks.Clear();
            useCount = 0;

            if (IsValid && Length > 0)
            {
                var chunk = new DataChunk(0, Length);
                emptyChunks.Add(chunk);
            }
        }

        public T this[int index]
        {
            get
            {
                return nativeArray[index];
            }
            set
            {
                nativeArray[index] = value;
            }
        }

        public unsafe ref T GetRef(int index)
        {
            T* p = (T*)nativeArray.GetUnsafePtr();
            return ref *(p + index);
        }


        public NativeArray<T> GetNativeArray()
        {
            return nativeArray;
        }

        public NativeArray<U> GetNativeArray<U>() where U : struct
        {
            return nativeArray.Reinterpret<U>();
        }

        DataChunk GetEmptyChunk(int dataLength)
        {
            if (dataLength <= 0)
                return new DataChunk();

            for (int i = 0; i < emptyChunks.Count; i++)
            {
                var c = emptyChunks[i];
                if (dataLength == c.dataLength)
                {
                    emptyChunks.RemoveAtSwapBack(i);
                    return c;
                }
                else if (dataLength < c.dataLength)
                {
                    var chunk = new DataChunk();
                    chunk.startIndex = c.startIndex;
                    chunk.dataLength = dataLength;
                    c.startIndex += dataLength;
                    c.dataLength -= dataLength;
                    emptyChunks[i] = c;
                    return chunk;
                }
            }

            return new DataChunk();
        }

        void AddEmptyChunk(DataChunk chunk)
        {
            if (chunk.IsValid == false)
                return;

            for (int i = 0; i < emptyChunks.Count; i++)
            {
                var c = emptyChunks[i];
                if ((c.startIndex + c.dataLength) == chunk.startIndex)
                {
                    c.dataLength += chunk.dataLength;
                    chunk = c;

                    emptyChunks.RemoveAtSwapBack(i);
                    break;
                }
            }

            for (int i = 0; i < emptyChunks.Count; i++)
            {
                var c = emptyChunks[i];
                if (c.startIndex == (chunk.startIndex + chunk.dataLength))
                {
                    chunk.dataLength += c.dataLength;

                    emptyChunks.RemoveAtSwapBack(i);
                    break;
                }
            }

            emptyChunks.Add(chunk);
        }

        public override string ToString()
        {
            StringBuilder sb = new StringBuilder();

            sb.AppendLine($"ExNativeArray Length:{Length} Count:{Count} IsValid:{IsValid}");
            sb.AppendLine("---- Datas[100] ----");
            if (IsValid)
            {
                for (int i = 0; i < Length && i < 100; i++)
                {
                    sb.AppendLine(nativeArray[i].ToString());
                }
            }

            sb.AppendLine("---- Empty Chunks ----");
            foreach (var c in emptyChunks)
            {
                sb.AppendLine(c.ToString());
            }
            sb.AppendLine();

            return sb.ToString();
        }

        public string ToSummary()
        {
            return $"ExNativeArray Length:{Length} Count:{Count} IsValid:{IsValid}";
        }
    }
}
