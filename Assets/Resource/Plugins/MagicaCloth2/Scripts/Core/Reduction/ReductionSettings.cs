// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    [System.Serializable]
    public class ReductionSettings : IDataValidate
    {
        [Range(0.0f, 0.2f)]
        public float simpleDistance = 0.0f;

        [Range(0.0f, 0.2f)]
        public float shapeDistance = 0.0f;

        public bool IsEnabled => Define.System.ReductionEnable;

        public float GetMaxConnectionDistance()
        {
            return math.max(math.max(Define.System.ReductionSameDistance, simpleDistance), shapeDistance);
        }

        public ReductionSettings Clone()
        {
            return new ReductionSettings()
            {
                simpleDistance = simpleDistance,
                shapeDistance = shapeDistance,
            };
        }

        public void DataValidate()
        {
            simpleDistance = Mathf.Clamp(simpleDistance, 0.0f, 0.2f);
            shapeDistance = Mathf.Clamp(shapeDistance, 0.0f, 0.2f);
        }

        public override int GetHashCode()
        {
            int hash = 0;
            hash += simpleDistance.GetHashCode();
            hash += shapeDistance.GetHashCode();

            return hash;
        }

        public override string ToString()
        {
            return $"ReductionSettings. sameDist:{Define.System.ReductionSameDistance}, simpleDist:{simpleDistance}, shapeDist:{shapeDistance} maxStep:{Define.System.ReductionMaxStep}";
        }

    }
}
