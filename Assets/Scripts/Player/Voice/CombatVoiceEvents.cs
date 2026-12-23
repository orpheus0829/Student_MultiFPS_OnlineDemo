using System;

public static class CombatVoiceEvents
{
    public static event Action<PlayerInfo, string, float, float> LinePublished;
    public static event Action<PlayerInfo, string, float, bool> LineStarted;
    public static event Action<PlayerInfo, PlayerInfo> EffectApplied;
    public static event Action<PlayerInfo> LineCleared;

    public static void RaiseLinePublished(PlayerInfo speaker, string subtitle,
        float duration, float hearingDistance)
    {
        LinePublished?.Invoke(speaker, subtitle, duration, hearingDistance);
    }

    public static void RaiseEffectApplied(PlayerInfo instigator, PlayerInfo victim)
    {
        EffectApplied?.Invoke(instigator, victim);
    }

    public static void RaiseLineCleared(PlayerInfo speaker)
    {
        LineCleared?.Invoke(speaker);
    }

    public static void RaiseLineStarted(PlayerInfo speaker, string subtitle,
        float duration, bool isLocal)
    {
        LineStarted?.Invoke(speaker, subtitle, duration, isLocal);
    }
}