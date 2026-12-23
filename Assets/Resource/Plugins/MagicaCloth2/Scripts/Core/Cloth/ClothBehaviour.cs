// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using UnityEngine;

namespace MagicaCloth2
{
    public abstract class ClothBehaviour : MonoBehaviour
    {
        public virtual int GetMagicaHashCode()
        {
            return 0;
        }

        public bool IsGizmoVisible { get; set; }
        protected virtual void OnDrawGizmos() => IsGizmoVisible = true;
    }
}
