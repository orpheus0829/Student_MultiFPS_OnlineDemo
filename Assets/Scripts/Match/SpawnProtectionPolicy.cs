using UnityEngine;

public readonly struct SpawnProtectionPolicy
{
    public bool Enabled { get; }
    public bool HoldWhileInsideSpawnZone { get; }
    public float Duration { get; }
    public float ExitGraceDuration { get; }

    public SpawnProtectionPolicy(
        bool enabled,
        bool holdWhileInsideSpawnZone,
        float duration,
        float exitGraceDuration)
    {
        Enabled = enabled;
        HoldWhileInsideSpawnZone = holdWhileInsideSpawnZone;
        Duration = Mathf.Max(0f, duration);
        ExitGraceDuration = Mathf.Max(0f, exitGraceDuration);
    }
}
