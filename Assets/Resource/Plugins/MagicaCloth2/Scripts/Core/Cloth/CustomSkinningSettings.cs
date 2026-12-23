// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MagicaCloth2
{
    [System.Serializable]
    public class CustomSkinningSettings : IValid, IDataValidate, ITransform
    {
        public bool enable = false;

        public List<Transform> skinningBones = new List<Transform>();

        public void DataValidate()
        {
        }

        public bool IsValid()
        {
            if (enable == false)
                return false;
            if (skinningBones.Count == 0)
                return false;
            if (skinningBones.Any(n => n != null) == false)
                return false;

            return true;
        }

        public CustomSkinningSettings Clone()
        {
            return new CustomSkinningSettings()
            {
                enable = enable,
                skinningBones = new List<Transform>(skinningBones),
            };
        }

        public override int GetHashCode()
        {
            int hash = 0;

#if false
            hash += enable.GetHashCode() * 101;
            hash += angularAttenuation.GetHashCode();
            hash += distanceReduction.GetHashCode();
            hash += distancePow.GetHashCode();
            foreach (var t in skinningBones)
                hash += t?.GetInstanceID() ?? 0;
#endif

            return hash;
        }

        public void GetUsedTransform(HashSet<Transform> transformSet)
        {
            foreach (var t in skinningBones)
            {
                if (t)
                    transformSet.Add(t);
            }
        }

        public void ReplaceTransform(Dictionary<int, Transform> replaceDict)
        {
            for (int i = 0; i < skinningBones.Count; i++)
            {
                var t = skinningBones[i];
                if (t && replaceDict.ContainsKey(t.GetInstanceID()))
                {
                    skinningBones[i] = replaceDict[t.GetInstanceID()];
                }
            }
        }
    }
}
