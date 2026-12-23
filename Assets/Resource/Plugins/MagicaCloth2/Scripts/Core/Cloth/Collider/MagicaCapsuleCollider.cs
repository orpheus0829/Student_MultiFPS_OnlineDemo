// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using UnityEngine;

namespace MagicaCloth2
{
    [AddComponentMenu("MagicaCloth2/MagicaCapsuleCollider")]
    [HelpURL("https://magicasoft.jp/en/mc2_capsulecollidercomponent/")]
    public class MagicaCapsuleCollider : ColliderComponent
    {
        public enum Direction
        {
            [InspectorName("X-Axis")]
            X = 0,

            [InspectorName("Y-Axis")]
            Y = 1,

            [InspectorName("Z-Axis")]
            Z = 2,
        }

        public Direction direction = Direction.X;

        public bool reverseDirection = false;

        public bool radiusSeparation = false;

        public bool alignedOnCenter = true;


        public override ColliderManager.ColliderType GetColliderType()
        {
            if (direction == Direction.X)
                return alignedOnCenter ? ColliderManager.ColliderType.CapsuleX_Center : ColliderManager.ColliderType.CapsuleX_Start;
            else if (direction == Direction.Y)
                return alignedOnCenter ? ColliderManager.ColliderType.CapsuleY_Center : ColliderManager.ColliderType.CapsuleY_Start;
            else
                return alignedOnCenter ? ColliderManager.ColliderType.CapsuleZ_Center : ColliderManager.ColliderType.CapsuleZ_Start;
        }

        public void SetSize(float startRadius, float endRadius, float length)
        {
            SetSize(new Vector3(startRadius, endRadius, length));
            radiusSeparation = startRadius != endRadius;
        }

        public override Vector3 GetSize()
        {
            if (radiusSeparation)
                return size;
            else
            {
                return new Vector3(size.x, size.x, size.z);
            }
        }

        public Vector3 GetLocalDir()
        {
            float rev = reverseDirection ? -1 : 1;

            if (direction == Direction.X)
                return Vector3.right * rev;
            else if (direction == Direction.Y)
                return Vector3.up * rev;
            else
                return Vector3.forward * rev;
        }

        public Vector3 GetLocalUp()
        {
            if (direction == Direction.X)
                return Vector3.up;
            else if (direction == Direction.Y)
                return Vector3.forward;
            else
                return Vector3.up;
        }

        public override bool IsReverseDirection() => reverseDirection;

        public override void DataValidate()
        {
            size.x = Mathf.Max(size.x, 0.001f);
            size.y = Mathf.Max(size.y, 0.001f);
            size.z = Mathf.Max(size.z, 0.001f);
        }
    }
}
