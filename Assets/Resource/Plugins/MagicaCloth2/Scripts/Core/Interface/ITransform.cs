// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Collections.Generic;
using UnityEngine;

namespace MagicaCloth2
{
    interface ITransform
    {
        void GetUsedTransform(HashSet<Transform> transformSet);

        void ReplaceTransform(Dictionary<int, Transform> replaceDict);
    }
}
