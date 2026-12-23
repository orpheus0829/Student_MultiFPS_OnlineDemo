// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using Unity.Collections;

namespace MagicaCloth2
{
    public static class NativeArrayExtensions
    {
        public static void MC2DisposeSafe<T>(ref this NativeArray<T> array) where T : unmanaged
        {
            if (array.IsCreated)
                array.Dispose();
        }

        public static void MC2Resize<T>(ref this NativeArray<T> array, int size, Allocator allocator = Allocator.Persistent, NativeArrayOptions options = NativeArrayOptions.ClearMemory) where T : unmanaged
        {
            if (array.IsCreated == false || array.Length < size)
            {
                array.MC2DisposeSafe();
                array = new NativeArray<T>(size, allocator, options);
            }
        }

        public static byte[] MC2ToRawBytes<T>(ref this NativeArray<T> array) where T : unmanaged
        {
            if (array.IsCreated == false || array.Length == 0)
                return null;
            var slice = new NativeSlice<T>(array).SliceConvert<byte>();
            var bytes = new byte[slice.Length];
            slice.CopyTo(bytes);
            return bytes;
        }

        public static NativeArray<T> MC2FromRawBytes<T>(byte[] bytes, Allocator allocator = Allocator.Persistent) where T : unmanaged
        {
            if (bytes == null)
                return new NativeArray<T>();

            int structSize = Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf<T>();

            int length = bytes.Length / structSize;
            var array = new NativeArray<T>(length, allocator);
            if (length > 0)
            {
                using var byteArray = new NativeArray<byte>(bytes, Allocator.Temp);
                var slice = new NativeSlice<byte>(byteArray).SliceConvert<T>();
                slice.CopyTo(array);
            }
            return array;
        }
    }
}
