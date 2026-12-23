using System;
using UnityEngine;

[Serializable]
public sealed class AnimatorSimulationState
{
    [Serializable]
    public sealed class Parameter
    {
        public int Hash;
        public AnimatorControllerParameterType Type;
        public float FloatValue;
        public int IntValue;
        public bool BoolValue;
    }

    [Serializable]
    public sealed class Layer
    {
        public string Name;
        public float Weight;
        public int StateHash;
        public float NormalizedTime;
        public bool IsInTransition;
        public int NextStateHash;
        public float NextNormalizedTime;
        public float NextStateLength;
        public float TransitionDuration;
        public float TransitionNormalizedTime;
        public DurationUnit TransitionDurationUnit;
    }

    public string ControllerName;
    public float Speed;
    public Parameter[] Parameters = Array.Empty<Parameter>();
    public Layer[] Layers = Array.Empty<Layer>();

    public static AnimatorSimulationState Capture(Animator animator)
    {
        if (!animator || !animator.runtimeAnimatorController || !animator.isInitialized)
        {
            return null;
        }

        AnimatorSimulationState snapshot = new AnimatorSimulationState
        {
            ControllerName = animator.runtimeAnimatorController.name,
            Speed = animator.speed,
            Parameters = new Parameter[animator.parameterCount],
            Layers = new Layer[animator.layerCount]
        };
        AnimatorControllerParameter[] parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            AnimatorControllerParameter parameter = parameters[i];
            Parameter value = new Parameter { Hash = parameter.nameHash, Type = parameter.type };
            switch (parameter.type)
            {
                case AnimatorControllerParameterType.Float:
                    value.FloatValue = animator.GetFloat(parameter.nameHash);
                    break;
                case AnimatorControllerParameterType.Int:
                    value.IntValue = animator.GetInteger(parameter.nameHash);
                    break;
                case AnimatorControllerParameterType.Bool:
                case AnimatorControllerParameterType.Trigger:
                    value.BoolValue = animator.GetBool(parameter.nameHash);
                    break;
            }
            snapshot.Parameters[i] = value;
        }
        for (int i = 0; i < snapshot.Layers.Length; i++)
        {
            AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(i);
            Layer layer = new Layer
            {
                Name = animator.GetLayerName(i),
                Weight = animator.GetLayerWeight(i),
                StateHash = current.fullPathHash,
                NormalizedTime = current.normalizedTime,
                IsInTransition = animator.IsInTransition(i)
            };
            if (layer.IsInTransition)
            {
                AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(i);
                AnimatorTransitionInfo transition = animator.GetAnimatorTransitionInfo(i);
                layer.NextStateHash = next.fullPathHash;
                layer.NextNormalizedTime = next.normalizedTime;
                layer.NextStateLength = next.length;
                layer.TransitionDuration = transition.duration;
                layer.TransitionNormalizedTime = transition.normalizedTime;
                layer.TransitionDurationUnit = transition.durationUnit;
            }
            snapshot.Layers[i] = layer;
        }
        return snapshot;
    }

    public void Restore(Animator animator)
    {
        if (string.IsNullOrEmpty(ControllerName) &&
            (Parameters == null || Parameters.Length == 0) &&
            (Layers == null || Layers.Length == 0)) return;
        if (!animator || !animator.runtimeAnimatorController)
        {
            throw new InvalidOperationException("无法恢复未绑定控制器的 Animator。");
        }
        if (!string.Equals(ControllerName, animator.runtimeAnimatorController.name,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Animator 控制器与初态不一致：" + ControllerName +
                " / " + animator.runtimeAnimatorController.name);
        }

        bool fireEvents = animator.fireEvents;
        animator.fireEvents = false;
        try
        {
            RestoreParameters(animator, false);
            animator.speed = Speed;
            for (int i = 0; i < Layers.Length; i++)
            {
                Layer layer = Layers[i];
                int index = animator.GetLayerIndex(layer.Name);
                if (index < 0 || layer.StateHash == 0)
                {
                    continue;
                }
                RequireState(animator, index, layer.StateHash);
                animator.SetLayerWeight(index, layer.Weight);
                animator.Play(layer.StateHash, index, layer.NormalizedTime);
            }
            animator.Update(0f);
            for (int i = 0; i < Layers.Length; i++)
            {
                Layer layer = Layers[i];
                if (!layer.IsInTransition || layer.NextStateHash == 0)
                {
                    continue;
                }
                int index = animator.GetLayerIndex(layer.Name);
                if (index < 0)
                {
                    continue;
                }
                RequireState(animator, index, layer.NextStateHash);
                if (layer.TransitionDurationUnit == DurationUnit.Fixed)
                {
                    animator.CrossFadeInFixedTime(layer.NextStateHash, layer.TransitionDuration,
                        index, layer.NextNormalizedTime * layer.NextStateLength,
                        layer.TransitionNormalizedTime);
                }
                else
                {
                    animator.CrossFade(layer.NextStateHash, layer.TransitionDuration, index,
                        layer.NextNormalizedTime, layer.TransitionNormalizedTime);
                }
            }
            animator.Update(0f);
            RestoreParameters(animator, true);
        }
        finally
        {
            animator.fireEvents = fireEvents;
        }
    }

    private void RestoreParameters(Animator animator, bool restoreTriggers)
    {
        for (int i = 0; i < Parameters.Length; i++)
        {
            Parameter parameter = Parameters[i];
            switch (parameter.Type)
            {
                case AnimatorControllerParameterType.Float:
                    animator.SetFloat(parameter.Hash, parameter.FloatValue);
                    break;
                case AnimatorControllerParameterType.Int:
                    animator.SetInteger(parameter.Hash, parameter.IntValue);
                    break;
                case AnimatorControllerParameterType.Bool:
                    animator.SetBool(parameter.Hash, parameter.BoolValue);
                    break;
                case AnimatorControllerParameterType.Trigger:
                    animator.ResetTrigger(parameter.Hash);
                    if (restoreTriggers && parameter.BoolValue)
                    {
                        animator.SetTrigger(parameter.Hash);
                    }
                    break;
            }
        }
    }

    private static void RequireState(Animator animator, int layer, int hash)
    {
        if (!animator.HasState(layer, hash))
        {
            throw new InvalidOperationException("Animator 初态缺少状态：" +
                animator.GetLayerName(layer) + " / " + hash);
        }
    }
}
