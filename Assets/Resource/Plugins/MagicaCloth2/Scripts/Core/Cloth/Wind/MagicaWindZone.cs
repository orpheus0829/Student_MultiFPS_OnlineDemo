// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using UnityEngine;

namespace MagicaCloth2
{
    [AddComponentMenu("MagicaCloth2/MagicaWindZone")]
    [HelpURL("https://magicasoft.jp/en/mc2_windzone_component/")]
    public class MagicaWindZone : ClothBehaviour
    {
        public enum Mode
        {
            GlobalDirection = 0,

            SphereDirection = 1,

            BoxDirection = 2,

            SphereRadial = 10,
        }

        public Mode mode = Mode.GlobalDirection;

        public Vector3 size = new Vector3(10.0f, 10.0f, 10.0f);

        public float radius = 10.0f;

        [Range(0, 30)]
        public float main = 5.0f;

        [Range(0.0f, 1.0f)]
        public float turbulence = 1.0f;

        [Range(-180, 180)]
        public float directionAngleX = 0;

        [Range(-180, 180)]
        public float directionAngleY = 0;

        public AnimationCurve attenuation = AnimationCurve.EaseInOut(0.0f, 1.0f, 1.0f, 0.0f);

        public bool isAddition = false;

        public int WindId { get; private set; } = -1;


        protected void Awake()
        {
            WindId = MagicaManager.Wind.AddWind(this);
        }

        protected void OnEnable()
        {
            MagicaManager.Wind.SetEnable(WindId, true);
        }

        protected void OnDisable()
        {
            MagicaManager.Wind?.SetEnable(WindId, false);
        }

        protected void OnDestroy()
        {
            MagicaManager.Wind?.RemoveWind(WindId);
            WindId = -1;
        }

        public bool IsDirection()
        {
            switch (mode)
            {
                case Mode.GlobalDirection:
                case Mode.SphereDirection:
                case Mode.BoxDirection:
                    return true;
                default:
                    return false;
            }
        }

        public bool IsRadial()
        {
            switch (mode)
            {
                case Mode.SphereRadial:
                    return true;
                default:
                    return false;
            }
        }

        public bool IsAddition() => isAddition;

        public Vector3 GetWindDirection(bool localSpace = false)
        {
            var lq = Quaternion.Euler(directionAngleX, directionAngleY, 0.0f);
            var ldir = lq * Vector3.forward;
            return localSpace ? ldir : transform.TransformDirection(ldir);
        }

        public void SetWindDirection(Vector3 dir, bool localSpace = false)
        {
            Vector3 lv = localSpace ? dir : transform.InverseTransformDirection(dir);
            var angles = Quaternion.FromToRotation(Vector3.forward, lv).eulerAngles;
            directionAngleX = angles.x > 180 ? angles.x - 360 : angles.x;
            directionAngleY = angles.y > 180 ? angles.y - 360 : angles.y;
        }
    }
}
