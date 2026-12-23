using UnityEngine;

public static class CharacterAnimatedFootBinding
{
    public static void Bind(Animator animator)
    {
        if (!animator || !animator.isHuman)
        {
            return;
        }

        BindToe(animator, "つま先.L", HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes);
        BindToe(animator, "つま先.R", HumanBodyBones.RightFoot, HumanBodyBones.RightToes);
    }

    private static void BindToe(
        Animator animator, string toeName, HumanBodyBones footBone, HumanBodyBones toeBone)
    {
        if (animator.GetBoneTransform(toeBone))
        {
            return;
        }

        Transform animatedFoot = animator.GetBoneTransform(footBone);
        if (!animatedFoot)
        {
            return;
        }

        Transform[] bones = animator.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < bones.Length; i++)
        {
            Transform toe = bones[i];
            if (toe.name != toeName || toe.IsChildOf(animatedFoot) ||
                animatedFoot.IsChildOf(toe))
            {
                continue;
            }

            toe.SetParent(animatedFoot, true);
        }
    }
}
