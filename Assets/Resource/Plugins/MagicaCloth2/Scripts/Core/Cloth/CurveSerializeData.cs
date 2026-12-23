// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    [System.Serializable]
    public class CurveSerializeData
    {
        public float value;

        public bool useCurve;

        public AnimationCurve curve = AnimationCurve.Linear(0.0f, 1.0f, 1.0f, 1.0f);

        public CurveSerializeData()
        {
        }

        public CurveSerializeData(float value)
        {
            this.value = value;
            useCurve = false;
            curve = AnimationCurve.Linear(0.0f, 1.0f, 1.0f, 1.0f);
        }

        public CurveSerializeData(float value, float curveStart, float curveEnd, bool useCurve = true)
        {
            this.value = value;
            this.useCurve = useCurve;
            curve = AnimationCurve.Linear(0.0f, Mathf.Clamp01(curveStart), 1.0f, Mathf.Clamp01(curveEnd));
        }

        public CurveSerializeData(float value, AnimationCurve curve)
        {
            this.value = value;
            useCurve = true;
            this.curve = curve;
        }

        public void SetValue(float value)
        {
            this.value = value;
            useCurve = false;
        }

        public void SetValue(float value, float curveStart, float curveEnd, bool useCurve = true)
        {
            this.value = value;
            this.useCurve = useCurve;
            curve = AnimationCurve.Linear(0.0f, Mathf.Clamp01(curveStart), 1.0f, Mathf.Clamp01(curveEnd));
        }

        public void SetValue(float value, AnimationCurve curve)
        {
            this.value = value;
            useCurve = true;
            this.curve = curve;
        }

        public void DataValidate(float min, float max)
        {
            value = Mathf.Clamp(value, min, max);
        }

        public float Evaluate(float time)
        {
            if (useCurve)
                return curve.Evaluate(time) * value;
            else
                return value;
        }

        public float4x4 ConvertFloatArray()
        {
            if (useCurve)
            {
                return DataUtility.ConvertAnimationCurve(curve) * value;
            }
            else
            {
                return value;
            }
        }

        public CurveSerializeData Clone()
        {
            var cdata = new CurveSerializeData()
            {
                value = value,
                useCurve = useCurve,
            };
            var c = new AnimationCurve(curve.keys);
            c.preWrapMode = curve.preWrapMode;
            c.postWrapMode = curve.postWrapMode;
            cdata.curve = c;

            return cdata;
        }
    }
}
