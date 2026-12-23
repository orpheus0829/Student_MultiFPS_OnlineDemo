// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using UnityEngine;

namespace MagicaCloth2
{
    [System.Serializable]
    public class WindSettings : IValid, IDataValidate
    {
        [Range(0.0f, 2.0f)]
        public float influence = 1.0f;

        [Range(0.0f, 2.0f)]
        public float frequency = 1.0f;

        [Range(0.0f, 2.0f)]
        public float turbulence = 1.0f;

        [Range(0.0f, 1.0f)]
        public float blend = 0.7f;

        [Range(0.0f, 1.0f)]
        public float synchronization = 0.7f;

        [Range(0.0f, 1.0f)]
        public float depthWeight = 0.0f;

        [Range(0.0f, 10.0f)]
        public float movingWind = 0.0f;

        public bool IsValid()
        {
            return influence > Define.System.Epsilon;
        }

        public void DataValidate()
        {
            influence = Mathf.Clamp(influence, 0.0f, 2.0f);
            frequency = Mathf.Clamp(frequency, 0.0f, 2.0f);
            turbulence = Mathf.Clamp(turbulence, 0.0f, 2.0f);
            blend = Mathf.Clamp01(blend);
            synchronization = Mathf.Clamp01(synchronization);
            depthWeight = Mathf.Clamp01(depthWeight);
            movingWind = Mathf.Clamp(movingWind, 0.0f, 10.0f);
        }

        public WindSettings Clone()
        {
            return new WindSettings()
            {
                influence = influence,
                frequency = frequency,
                turbulence = turbulence,
                blend = blend,
                synchronization = synchronization,
                depthWeight = depthWeight,
                movingWind = movingWind,
            };
        }
    }
}
