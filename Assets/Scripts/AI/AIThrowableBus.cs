using System;
using UnityEngine;

public readonly struct AIThrowableObservation
{
    public Vector3 Position { get; }
    public ThrowableEffectType EffectType { get; }
    public Transform Source { get; }

    public AIThrowableObservation(Vector3 position, ThrowableEffectType effectType,
        Transform source)
    {
        Position = position;
        EffectType = effectType;
        Source = source;
    }
}

public static class AIThrowableBus
{
    public static event Action<AIThrowableObservation> Observed;

    public static void Emit(Vector3 position, ThrowableEffectType effectType,
        Transform source = null)
    {
        if (GameplaySimulation.IsReplay(source))
        {
            return;
        }
        Observed?.Invoke(new AIThrowableObservation(position, effectType, source));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        Observed = null;
    }
}