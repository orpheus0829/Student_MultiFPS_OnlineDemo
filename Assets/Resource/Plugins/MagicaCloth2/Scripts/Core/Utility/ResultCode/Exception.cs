// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;

namespace MagicaCloth2
{
    [Serializable]
    public class MagicaClothProcessingException : Exception
    {
        public MagicaClothProcessingException() : base() { }
        public MagicaClothProcessingException(string message) : base(message) { }
        public MagicaClothProcessingException(string message, Exception inner) : base(message, inner) { }
    }

    [Serializable]
    public class MagicaClothCanceledException : Exception
    {
        public MagicaClothCanceledException() : base() { }
        public MagicaClothCanceledException(string message) : base(message) { }
        public MagicaClothCanceledException(string message, Exception inner) : base(message, inner) { }
    }
}
