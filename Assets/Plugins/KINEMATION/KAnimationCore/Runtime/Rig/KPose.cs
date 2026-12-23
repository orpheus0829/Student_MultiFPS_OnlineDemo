using System;
using KINEMATION.KAnimationCore.Runtime.Core;

namespace KINEMATION.KAnimationCore.Runtime.Rig
{
    public enum ESpaceType
    {
        BoneSpace,
        ParentBoneSpace,
        ComponentSpace,
        WorldSpace
    }

    public enum EModifyMode
    {
        Add,
        Replace,
        Ignore
    }
    
    [Serializable]
    public struct KPose
    {
        public KRigElement element;
        public KTransform pose;
        public ESpaceType space;
        public EModifyMode modifyMode;
    }
}