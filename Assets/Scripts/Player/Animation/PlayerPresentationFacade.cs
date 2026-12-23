using System;
using System.Collections.Generic;
using UnityEngine;

public static class PlayerPresentationFacade
{
    public static PlayerPresentationRig CreateThirdPersonRig(
        PlayerInfo player,
        Transform parent,
        string displayName)
    {
        if (!player || !parent)
        {
            return null;
        }

        PlayerCharacterModelCtrl models = player.GetComponent<PlayerCharacterModelCtrl>();
        Animator sourceAnimator = models ? models.CurrentBodyAnimator : null;
        if (!sourceAnimator)
        {
            return null;
        }

        GameObject clone = InstantiateInactive(sourceAnimator.gameObject, parent);
        if (!clone)
        {
            return null;
        }

        clone.name = string.IsNullOrWhiteSpace(displayName)
            ? player.PlayerName + "_第三人称展示"
            : displayName;
        KeepOnlyBodyRenderers(models, sourceAnimator.transform, clone.transform);
        RemoveClonedWeapon(player, sourceAnimator.transform, clone.transform, false);
        StripGameplayComponents(clone, true);
        SetPhysicsDisabled(clone);
        clone.SetActive(true);

        Animator animator = clone.GetComponentInChildren<Animator>(true);
        if (animator)
        {
            animator.enabled = true;
            animator.speed = 1f;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind();
            animator.Update(0f);
        }
        PlayerAnimationView view = EnsureAnimationView(
            clone,
            PlayerViewType.ThirdPerson,
            animator,
            true);
        return new PlayerPresentationRig(clone, animator, view);
    }

    public static PlayerPresentationRig CreateFirstPersonRig(
        PlayerInfo player,
        Transform parent,
        string displayName)
    {
        if (!player || !parent)
        {
            return null;
        }

        PlayerCharacterModelCtrl models = player.GetComponent<PlayerCharacterModelCtrl>();
        Transform sourceRoot = models ? models.FirstPersonVisualRoot : null;
        if (!sourceRoot)
        {
            return null;
        }

        PlayerWeaponViewCtrl weaponView = player.GetComponent<PlayerWeaponViewCtrl>();
        PlayerAnimationView sourceView = sourceRoot.GetComponent<PlayerAnimationView>();
        Animator sourceAnimator = sourceView ? sourceView.CharacterAnimator : null;
        string animatorPath = CalculatePath(
            sourceAnimator ? sourceAnimator.transform : null,
            sourceRoot);
        HashSet<string> visiblePaths = CollectFirstPersonRendererPaths(
            models,
            weaponView,
            sourceRoot);
        GameObject clone = InstantiateInactive(sourceRoot.gameObject, parent);
        if (!clone)
        {
            return null;
        }

        clone.name = string.IsNullOrWhiteSpace(displayName)
            ? player.PlayerName + "_第一人称展示"
            : displayName;
        StripGameplayComponents(clone, true);
        SetPhysicsDisabled(clone);
        SetRendererPathWhitelist(clone.transform, visiblePaths);
        PlayerAnimationView view = clone.GetComponent<PlayerAnimationView>();
        Transform clonedAnimatorTransform = FindPath(clone.transform, animatorPath);
        Animator animator = clonedAnimatorTransform
            ? clonedAnimatorTransform.GetComponent<Animator>()
            : clone.GetComponentInChildren<Animator>(true);
        if (animator && sourceAnimator)
        {
            animator.avatar = sourceAnimator.avatar;
            animator.runtimeAnimatorController = sourceAnimator.runtimeAnimatorController;
        }
        if (view && animator)
        {
            view.SetCharacterAnimator(animator);
        }
        clone.SetActive(true);

        animator = view ? view.CharacterAnimator : clone.GetComponentInChildren<Animator>(true);
        if (animator)
        {
            animator.enabled = true;
            animator.speed = 1f;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind();
            animator.Update(0f);
        }
        return new PlayerPresentationRig(clone, animator, view);
    }

    public static GameObject CloneCurrentThirdPersonWeapon(
        PlayerInfo player,
        GameObject targetActor,
        string displayName)
    {
        if (!player || !targetActor)
        {
            return null;
        }

        PlayerWeaponViewCtrl weaponView = player.GetComponent<PlayerWeaponViewCtrl>();
        PlayerCharacterModelCtrl models = player.GetComponent<PlayerCharacterModelCtrl>();
        GameObject source = weaponView ? weaponView.ThirdPersonWeapon : null;
        Animator sourceAnimator = models ? models.CurrentBodyAnimator : null;
        Animator targetAnimator = targetActor.GetComponentInChildren<Animator>(true);
        if (!source || !sourceAnimator || !sourceAnimator.isHuman ||
            !targetAnimator || !targetAnimator.isHuman)
        {
            return null;
        }

        Transform sourceHand = sourceAnimator.GetBoneTransform(HumanBodyBones.RightHand);
        Transform targetHand = targetAnimator.GetBoneTransform(HumanBodyBones.RightHand);
        if (!sourceHand || !targetHand)
        {
            return null;
        }

        Vector3 localPosition = sourceHand.InverseTransformPoint(source.transform.position);
        Quaternion localRotation = Quaternion.Inverse(sourceHand.rotation) * source.transform.rotation;
        Vector3 localScale = DivideLossyScale(source.transform.lossyScale, targetHand.lossyScale);
        GameObject clone = InstantiateInactive(source, targetHand);
        if (!clone)
        {
            return null;
        }

        clone.name = string.IsNullOrWhiteSpace(displayName) ? source.name : displayName;
        clone.transform.localPosition = localPosition;
        clone.transform.localRotation = localRotation;
        clone.transform.localScale = localScale;
        StripGameplayComponents(clone, false);
        SetPhysicsDisabled(clone);
        SetRenderersVisible(clone, true);
        clone.SetActive(true);
        return clone;
    }

    public static Transform CreateThirdPersonWeaponMount(
        PlayerInfo player,
        Animator targetAnimator,
        string displayName = "第三人称武器挂点")
    {
        if (!player || !targetAnimator || !targetAnimator.isHuman)
        {
            return null;
        }

        PlayerCharacterModelCtrl models = player.GetComponent<PlayerCharacterModelCtrl>();
        PlayerWeaponViewCtrl weaponView = player.GetComponent<PlayerWeaponViewCtrl>();
        Animator sourceAnimator = models ? models.CurrentBodyAnimator : null;
        Transform sourceMount = weaponView ? weaponView.ThirdPersonWeaponRoot : null;
        if (!sourceAnimator || !sourceAnimator.isHuman || !sourceMount)
        {
            return null;
        }

        Transform sourceHand = sourceAnimator.GetBoneTransform(HumanBodyBones.RightHand);
        Transform targetHand = targetAnimator.GetBoneTransform(HumanBodyBones.RightHand);
        if (!sourceHand || !targetHand)
        {
            return null;
        }

        GameObject mountObject = new GameObject(string.IsNullOrWhiteSpace(displayName)
            ? "第三人称武器挂点"
            : displayName);
        Transform mount = mountObject.transform;
        mount.SetParent(targetHand, false);
        mount.localPosition = sourceHand.InverseTransformPoint(sourceMount.position);
        mount.localRotation = Quaternion.Inverse(sourceHand.rotation) * sourceMount.rotation;
        mount.localScale = DivideLossyScale(sourceMount.lossyScale, targetHand.lossyScale);
        return mount;
    }

    public static string CalculatePath(Transform target, Transform root)
    {
        if (!target || !root || (target != root && !target.IsChildOf(root)))
        {
            return string.Empty;
        }
        return target == root ? "." : AnimationUtilityRuntime.CalculatePath(target, root);
    }

    public static Transform FindPath(Transform root, string path)
    {
        if (!root || string.IsNullOrEmpty(path))
        {
            return null;
        }
        return path == "." ? root : root.Find(path);
    }

    public static void SetPhysicsDisabled(GameObject root)
    {
        if (!root)
        {
            return;
        }
        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = false;
        }
        Rigidbody[] bodies = root.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < bodies.Length; i++)
        {
            bodies[i].isKinematic = true;
            bodies[i].detectCollisions = false;
        }
    }

    public static void SetRenderersVisible(GameObject root, bool visible)
    {
        if (!root)
        {
            return;
        }
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].enabled = visible;
            renderers[i].forceRenderingOff = !visible;
        }
    }

    public static void PrepareExternalVisual(
        GameObject root,
        bool keepAnimationView = false)
    {
        if (!root)
        {
            return;
        }
        StripGameplayComponents(root, keepAnimationView);
        SetPhysicsDisabled(root);
    }

    public static PlayerAnimationView EnsureAnimationView(
        GameObject root,
        PlayerViewType viewType,
        Animator animator,
        bool removeOtherViews = false)
    {
        if (!root || !animator)
        {
            return null;
        }
        PlayerAnimationView view = FindAnimationView(root, viewType);
        if (!view)
        {
            view = root.AddComponent<PlayerAnimationView>();
        }
        view.ConfigurePresentation(viewType, animator, view.WeaponRoot);
        if (removeOtherViews)
        {
            RemoveOtherAnimationViews(root, view);
        }
        return view;
    }

    private static GameObject InstantiateInactive(GameObject source, Transform parent)
    {
        if (!source || !parent)
        {
            return null;
        }
        bool parentWasActive = parent.gameObject.activeSelf;
        parent.gameObject.SetActive(false);
        GameObject clone = UnityEngine.Object.Instantiate(source, parent);
        clone.SetActive(false);
        parent.gameObject.SetActive(parentWasActive);
        return clone;
    }

    private static void KeepOnlyBodyRenderers(
        PlayerCharacterModelCtrl models,
        Transform sourceRoot,
        Transform cloneRoot)
    {
        if (!models || !sourceRoot || !cloneRoot)
        {
            return;
        }
        HashSet<string> paths = new HashSet<string>(StringComparer.Ordinal);
        Renderer[] body = models.GetCurrentBodyRenderers();
        for (int i = 0; i < body.Length; i++)
        {
            Renderer renderer = body[i];
            if (renderer && renderer.transform.IsChildOf(sourceRoot))
            {
                paths.Add(AnimationUtilityRuntime.CalculatePath(renderer.transform, sourceRoot));
            }
        }
        SetRendererPathWhitelist(cloneRoot, paths);
    }

    private static HashSet<string> CollectFirstPersonRendererPaths(
        PlayerCharacterModelCtrl models,
        PlayerWeaponViewCtrl weaponView,
        Transform sourceRoot)
    {
        HashSet<string> paths = new HashSet<string>(StringComparer.Ordinal);
        Renderer arms = models ? models.GetCurrentArmsRenderer() : null;
        if (arms && arms.transform.IsChildOf(sourceRoot))
        {
            paths.Add(AnimationUtilityRuntime.CalculatePath(arms.transform, sourceRoot));
        }
        Renderer sleeve = models ? models.GetCurrentSleeveRenderer() : null;
        if (sleeve && sleeve.transform.IsChildOf(sourceRoot))
        {
            paths.Add(AnimationUtilityRuntime.CalculatePath(sleeve.transform, sourceRoot));
        }
        GameObject weapon = weaponView ? weaponView.FirstPersonWeapon : null;
        if (weapon && weapon.transform.IsChildOf(sourceRoot))
        {
            Renderer[] weaponRenderers = weapon.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < weaponRenderers.Length; i++)
            {
                paths.Add(AnimationUtilityRuntime.CalculatePath(
                    weaponRenderers[i].transform,
                    sourceRoot));
            }
        }
        return paths;
    }

    private static void SetRendererPathWhitelist(
        Transform root,
        HashSet<string> visiblePaths)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            string path = AnimationUtilityRuntime.CalculatePath(renderers[i].transform, root);
            bool visible = visiblePaths.Contains(path);
            renderers[i].enabled = visible;
            renderers[i].forceRenderingOff = !visible;
        }
    }

    private static void RemoveClonedWeapon(
        PlayerInfo player,
        Transform sourceRoot,
        Transform cloneRoot,
        bool firstPerson)
    {
        PlayerWeaponViewCtrl weaponView = player.GetComponent<PlayerWeaponViewCtrl>();
        GameObject sourceWeapon = weaponView
            ? (firstPerson ? weaponView.FirstPersonWeapon : weaponView.ThirdPersonWeapon)
            : null;
        if (!sourceWeapon || !sourceWeapon.transform.IsChildOf(sourceRoot))
        {
            return;
        }
        string path = AnimationUtilityRuntime.CalculatePath(sourceWeapon.transform, sourceRoot);
        Transform clonedWeapon = cloneRoot.Find(path);
        if (clonedWeapon)
        {
            UnityEngine.Object.DestroyImmediate(clonedWeapon.gameObject);
        }
    }

    private static void StripGameplayComponents(GameObject root, bool keepAnimationView)
    {
        MonoBehaviour[] behaviours = root.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = behaviours.Length - 1; i >= 0; i--)
        {
            MonoBehaviour behaviour = behaviours[i];
            if (behaviour is IPlayerPresentationCloneComponent presentationComponent)
            {
                presentationComponent.PreparePresentationClone();
                continue;
            }
            if (!behaviour || keepAnimationView && behaviour is PlayerAnimationView)
            {
                continue;
            }
            UnityEngine.Object.DestroyImmediate(behaviour);
        }
        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        for (int i = colliders.Length - 1; i >= 0; i--)
        {
            if (colliders[i]) UnityEngine.Object.DestroyImmediate(colliders[i]);
        }
        Joint[] joints = root.GetComponentsInChildren<Joint>(true);
        for (int i = joints.Length - 1; i >= 0; i--)
        {
            if (joints[i]) UnityEngine.Object.DestroyImmediate(joints[i]);
        }
        Rigidbody[] bodies = root.GetComponentsInChildren<Rigidbody>(true);
        for (int i = bodies.Length - 1; i >= 0; i--)
        {
            if (bodies[i]) UnityEngine.Object.DestroyImmediate(bodies[i]);
        }
        Behaviour[] remaining = root.GetComponentsInChildren<Behaviour>(true);
        for (int i = 0; i < remaining.Length; i++)
        {
            if (remaining[i] && !(remaining[i] is Animator) &&
                !(remaining[i] is PlayerAnimationView) &&
                !(remaining[i] is IPlayerPresentationCloneComponent))
            {
                remaining[i].enabled = false;
            }
        }
    }

    private static PlayerAnimationView FindAnimationView(
        GameObject root,
        PlayerViewType viewType)
    {
        if (!root)
        {
            return null;
        }
        PlayerAnimationView[] views = root.GetComponentsInChildren<PlayerAnimationView>(true);
        for (int i = 0; i < views.Length; i++)
        {
            if (views[i] && views[i].ViewType == viewType)
            {
                return views[i];
            }
        }
        return null;
    }

    private static void RemoveOtherAnimationViews(
        GameObject root,
        PlayerAnimationView retainedView)
    {
        PlayerAnimationView[] views = root.GetComponentsInChildren<PlayerAnimationView>(true);
        for (int i = views.Length - 1; i >= 0; i--)
        {
            if (views[i] && views[i] != retainedView)
            {
                UnityEngine.Object.DestroyImmediate(views[i]);
            }
        }
    }

    private static Vector3 DivideLossyScale(Vector3 child, Vector3 parent)
    {
        return new Vector3(
            child.x / Mathf.Max(0.0001f, Mathf.Abs(parent.x)),
            child.y / Mathf.Max(0.0001f, Mathf.Abs(parent.y)),
            child.z / Mathf.Max(0.0001f, Mathf.Abs(parent.z)));
    }
}

public sealed class PlayerPresentationRig : IDisposable
{
    public GameObject Root { get; }
    public Animator Animator { get; }
    public PlayerAnimationView AnimationView { get; }

    public PlayerPresentationRig(
        GameObject root,
        Animator animator,
        PlayerAnimationView animationView)
    {
        Root = root;
        Animator = animator;
        AnimationView = animationView;
    }

    public void ApplyAnimation(PlayerAnimationFrame frame)
    {
        if (AnimationView)
        {
            AnimationView.ApplyFrame(frame);
        }
    }

    public void Dispose()
    {
        if (Root)
        {
            UnityEngine.Object.Destroy(Root);
        }
    }
}

public sealed class PlayerPresentationVisibilityScope : IDisposable
{
    private readonly Dictionary<Renderer, RendererState> _states =
        new Dictionary<Renderer, RendererState>();

    private readonly struct RendererState
    {
        public readonly bool Enabled;
        public readonly bool ForceRenderingOff;

        public RendererState(Renderer renderer)
        {
            Enabled = renderer.enabled;
            ForceRenderingOff = renderer.forceRenderingOff;
        }
    }

    public void Suppress(PlayerInfo player)
    {
        if (!player)
        {
            return;
        }
        Renderer[] renderers = player.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (!renderer)
            {
                continue;
            }
            if (!_states.ContainsKey(renderer))
            {
                _states.Add(renderer, new RendererState(renderer));
            }
            renderer.forceRenderingOff = true;
        }
    }

    public void Restore()
    {
        foreach (KeyValuePair<Renderer, RendererState> pair in _states)
        {
            if (!pair.Key)
            {
                continue;
            }
            pair.Key.enabled = pair.Value.Enabled;
            pair.Key.forceRenderingOff = pair.Value.ForceRenderingOff;
        }
        _states.Clear();
    }

    public void Dispose()
    {
        Restore();
    }
}
