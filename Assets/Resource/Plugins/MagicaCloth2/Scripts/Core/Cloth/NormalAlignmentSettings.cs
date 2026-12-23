// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Collections.Generic;
using UnityEngine;

namespace MagicaCloth2
{
    [System.Serializable]
    public class NormalAlignmentSettings : IValid, IDataValidate, ITransform
    {
        public enum AlignmentMode
        {
            None = 0,

            BoundingBoxCenter = 1,

            Transform = 2,
        }

        public AlignmentMode alignmentMode = AlignmentMode.None;

        public Transform adjustmentTransform;


        public void DataValidate()
        {
        }

        public bool IsValid()
        {
            switch (alignmentMode)
            {
                case AlignmentMode.None:
                case AlignmentMode.BoundingBoxCenter:
                case AlignmentMode.Transform:
                    return true;
            }

            return false;
        }

        public NormalAlignmentSettings Clone()
        {
            return new NormalAlignmentSettings()
            {
                alignmentMode = alignmentMode,
                adjustmentTransform = adjustmentTransform,
            };
        }

        public override int GetHashCode()
        {
            int hash = 0;
            hash += (int)alignmentMode * 105;
            if (adjustmentTransform)
            {
                hash += adjustmentTransform.GetInstanceID();
                hash += adjustmentTransform.position.GetHashCode();
            }

            return hash;
        }

        public void GetUsedTransform(HashSet<Transform> transformSet)
        {
            if (adjustmentTransform)
                transformSet.Add(adjustmentTransform);
        }

        public void ReplaceTransform(Dictionary<int, Transform> replaceDict)
        {
            if (adjustmentTransform && replaceDict.ContainsKey(adjustmentTransform.GetInstanceID()))
            {
                adjustmentTransform = replaceDict[adjustmentTransform.GetInstanceID()];
            }
        }
    }
}
