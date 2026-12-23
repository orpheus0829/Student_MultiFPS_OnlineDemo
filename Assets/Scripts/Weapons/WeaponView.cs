using UnityEngine;

[DisallowMultipleComponent]
public sealed class WeaponView : MonoBehaviour
{
    [SerializeField, ResourceId(typeof(WeaponDefinitionSO)), InspectorName("枪械数据 ID")]
    private string _weaponDataResourceId;

    [SerializeField, InspectorName("武器 Animator")]
    private Animator _weaponAnimator;

    public string WeaponDataResourceId
    {
        get { return _weaponDataResourceId; }
    }

    public Animator WeaponAnimator
    {
        get { return _weaponAnimator; }
    }

    public static void InitializeIdlePose(Animator animator)
    {
        if (!animator || !animator.runtimeAnimatorController)
        {
            return;
        }
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        if (animator.isActiveAndEnabled)
        {
            animator.Rebind();
            int idleHash = Animator.StringToHash("Idle");
            for (int layer = 0; layer < animator.layerCount; layer++)
            {
                int fullPathHash = Animator.StringToHash(animator.GetLayerName(layer) + ".Idle");
                if (animator.HasState(layer, fullPathHash))
                {
                    animator.Play(fullPathHash, layer, 0f);
                    break;
                }
                if (animator.HasState(layer, idleHash))
                {
                    animator.Play(idleHash, layer, 0f);
                    break;
                }
            }
            animator.Update(0f);
        }
        AnimationClip idle = WeaponAnimationClipResolver.GetFirstPersonIdle(animator.runtimeAnimatorController);
        if (idle)
        {
            idle.SampleAnimation(animator.gameObject, 0f);
        }
    }
}
