// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MagicaCloth2
{
    public abstract class ColliderComponent : ClothBehaviour, IDataValidate, ITransform
    {
        public Vector3 center;

        [SerializeField]
        protected Vector3 size;

        public ColliderSymmetryMode symmetryMode = ColliderSymmetryMode.None;

        public Transform symmetryTarget = null;

        public abstract ColliderManager.ColliderType GetColliderType();

        public abstract void DataValidate();

        private HashSet<int> teamIdSet = new HashSet<int>();

        public ColliderSymmetryMode? ActiveSymmetryMode { get; private set; } = null;

        public Transform ActiveSymmetryTarget { get; private set; }

        public virtual Vector3 GetSize() => size;

        public void SetSize(Vector3 size) => this.size = size;

        public void SetSizeX(float size) => this.size.x = size;
        public void SetSizeY(float size) => this.size.y = size;
        public void SetSizeZ(float size) => this.size.z = size;

        public virtual float GetScale()
        {
            return transform.lossyScale.x;
        }

        public virtual bool IsReverseDirection() => false;

        internal void Register(int teamId)
        {
            teamIdSet.Add(teamId);
        }

        internal bool Exit(int teamId)
        {
            teamIdSet.Remove(teamId);
            return teamIdSet.Count == 0;
        }

        public void UpdateParameters()
        {
            DataValidate();

            var oldActiveSymmetryMode = ActiveSymmetryMode;
            var oldActiveSymmetryTarget = ActiveSymmetryTarget;
            SetActiveSymmetryMode(firstOnly: false);
            bool changeSymmetry = oldActiveSymmetryMode != ActiveSymmetryMode || oldActiveSymmetryTarget != ActiveSymmetryTarget;

            foreach (int teamId in teamIdSet)
            {
                MagicaManager.Collider.UpdateParameters(this, teamId, changeSymmetry);
            }
        }

        public ColliderSymmetryMode CalcSymmetryMode(out Transform symmetryParent)
        {
            symmetryParent = symmetryTarget;

            var parent = transform.parent;
            if (parent == null)
                return ColliderSymmetryMode.None;

            switch (symmetryMode)
            {
                case ColliderSymmetryMode.None:
                    return ColliderSymmetryMode.None;
                case ColliderSymmetryMode.AutomaticHumanBody:
                case ColliderSymmetryMode.AutomaticTarget:
                    break;
                case ColliderSymmetryMode.X_Symmetry:
                case ColliderSymmetryMode.Y_Symmetry:
                case ColliderSymmetryMode.Z_Symmetry:
                case ColliderSymmetryMode.XYZ_Symmetry:
                    if (symmetryParent == null)
                        symmetryParent = parent;
                    return symmetryMode;
                default:
                    Develop.LogError("Unknown symmetry mode.");
                    return ColliderSymmetryMode.None;
            }

            Animator ani = symmetryMode == ColliderSymmetryMode.AutomaticHumanBody ? gameObject.GetComponentInParent<Animator>(true) : null;

            var target = symmetryMode == ColliderSymmetryMode.AutomaticTarget ? symmetryTarget : null;
            if (target == null && ani)
            {
                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.Hips, HumanBodyBones.Hips);
                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg);
                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftUpperLeg);

                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg);
                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftLowerLeg);

                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot);
                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.RightFoot, HumanBodyBones.LeftFoot);

                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.Spine, HumanBodyBones.Spine);
                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.Chest, HumanBodyBones.Chest);
                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.Neck, HumanBodyBones.Neck);
                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.Head, HumanBodyBones.Head);

                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder);
                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.RightShoulder, HumanBodyBones.LeftShoulder);

                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm);
                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftUpperArm);

                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm);
                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftLowerArm);

                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.LeftHand, HumanBodyBones.RightHand);
                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.RightHand, HumanBodyBones.LeftHand);

                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.LeftToes, HumanBodyBones.RightToes);
                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.RightToes, HumanBodyBones.LeftToes);

                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.Jaw, HumanBodyBones.Jaw);
                GetHumanoidSymmetryBone(ref target, parent, ani, HumanBodyBones.UpperChest, HumanBodyBones.UpperChest);
            }
            if (target == null)
                target = parent;
            symmetryParent = target;

            bool sameParent = target == parent;

            var x = parent.right;
            var y = parent.up;
            var z = parent.forward;
            var sx = target.right;
            var sy = target.up;
            var sz = target.forward;

            Vector3 H = Vector3.right;
            if (ani)
                H = ani.transform.right;
            else
            {
                var commonParent = FindCommonParent(transform, symmetryParent);
                if (commonParent)
                {
                    H = commonParent.right;
                }
            }

            float xdot = Mathf.Abs(Vector3.Dot(H, x));
            float ydot = Mathf.Abs(Vector3.Dot(H, y));
            float zdot = Mathf.Abs(Vector3.Dot(H, z));

            bool xsign = Vector3.Dot(x, sx) >= 0.0f;
            bool ysign = Vector3.Dot(y, sy) >= 0.0f;
            bool zsign = Vector3.Dot(z, sz) >= 0.0f;

            if (xdot > ydot && xdot > zdot)
            {
                if (sameParent)
                    return ColliderSymmetryMode.X_Symmetry;
                if (Vector3.Dot(H, x) * Vector3.Dot(H, sx) > 0.0f)
                {
                    if (ysign == false && zsign == false)
                        return ColliderSymmetryMode.XYZ_Symmetry;
                    else
                        return ColliderSymmetryMode.X_Symmetry;
                }
                else if (zsign)
                    return ColliderSymmetryMode.Y_Symmetry;
                else
                    return ColliderSymmetryMode.Z_Symmetry;
            }
            else if (ydot > xdot && ydot > zdot)
            {
                if (sameParent)
                    return ColliderSymmetryMode.Y_Symmetry;
                if (Vector3.Dot(H, y) * Vector3.Dot(H, sy) > 0.0f)
                {
                    if (xsign == false && zsign == false)
                        return ColliderSymmetryMode.XYZ_Symmetry;
                    else
                        return ColliderSymmetryMode.Y_Symmetry;
                }
                else if (zsign)
                    return ColliderSymmetryMode.X_Symmetry;
                else
                    return ColliderSymmetryMode.Z_Symmetry;
            }
            else
            {
                if (sameParent)
                    return ColliderSymmetryMode.Z_Symmetry;
                if (Vector3.Dot(H, z) * Vector3.Dot(H, sz) > 0.0f)
                {
                    if (xsign == false && ysign == false)
                        return ColliderSymmetryMode.XYZ_Symmetry;
                    else
                        return ColliderSymmetryMode.Z_Symmetry;
                }
                else if (xsign)
                    return ColliderSymmetryMode.Y_Symmetry;
                else
                    return ColliderSymmetryMode.X_Symmetry;
            }
        }

        bool GetHumanoidSymmetryBone(ref Transform target, Transform parent, Animator ani, HumanBodyBones src, HumanBodyBones dst)
        {
            var bone = ani.GetBoneTransform(src);
            if (bone && parent == bone)
            {
                var bone2 = ani.GetBoneTransform(dst);
                if (bone2)
                {
                    target = bone2;
                    return true;
                }
            }

            return false;
        }

        Transform FindCommonParent(Transform at, Transform bt)
        {
            if (at == null || bt == null)
                return null;

            var atParents = new HashSet<Transform>(16);
            Transform current = at;
            while (current != null)
            {
                atParents.Add(current);
                current = current.parent;
            }

            current = bt;
            while (current != null)
            {
                if (atParents.Contains(current))
                    return current;
                current = current.parent;
            }

            return null;
        }

        internal void SetActiveSymmetryMode(bool firstOnly)
        {
            if (ActiveSymmetryMode.HasValue == false || firstOnly == false)
            {
                ActiveSymmetryMode = CalcSymmetryMode(out var target);
                ActiveSymmetryTarget = target;
            }
        }

        public int UseTeamCount => teamIdSet.Count;

        public void GetUsedTransform(HashSet<Transform> transformSet)
        {
            if (symmetryTarget)
                transformSet.Add(symmetryTarget);
        }

        public void ReplaceTransform(Dictionary<int, Transform> replaceDict)
        {
            if (symmetryTarget)
            {
                int id = symmetryTarget.GetInstanceID();
                if (id != 0 && replaceDict.ContainsKey(id))
                    symmetryTarget = replaceDict[id];
            }
        }

        protected virtual void Start()
        {
            SetActiveSymmetryMode(firstOnly: true);
        }

        protected virtual void OnValidate()
        {
            UpdateParameters();
        }

        protected virtual void OnEnable()
        {
            foreach (int teamId in teamIdSet)
            {
                MagicaManager.Collider.EnableCollider(this, teamId, true);
            }
        }

        protected virtual void OnDisable()
        {
            foreach (int teamId in teamIdSet)
            {
                MagicaManager.Collider?.EnableCollider(this, teamId, false);
            }
        }

        protected virtual void OnDestroy()
        {
            if (teamIdSet.Count > 0)
            {
                var teamList = teamIdSet.ToList();
                foreach (int teamId in teamList)
                {
                    MagicaManager.Collider?.RemoveCollider(this, teamId);
                }
                teamIdSet.Clear();
            }
        }
    }
}
