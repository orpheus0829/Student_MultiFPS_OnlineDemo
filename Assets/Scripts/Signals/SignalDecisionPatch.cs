using UnityEngine;

public enum SignalDecisionKind
{
    EnemyIntel,
    Observe,
    Attack,
    Defend
}

public readonly struct SignalDecisionPatch
{
    private readonly Vector3 _positionOffset;

    public SignalMessage Source { get; }
    public SignalDecisionKind Kind { get; }
    public CharacterHealth Enemy { get; }
    public float ExpiresAt { get; }
    public int Priority { get; }
    public float ReceiveRadius { get; }
    public float ArrivalRadius { get; }
    public float SpreadRadius { get; }
    public float Confidence { get; }
    public Vector3 Position
    {
        get { return Source != null ? Source.Position + _positionOffset : Vector3.zero; }
    }

    public SignalDecisionPatch(SignalMessage source, SignalDecisionKind kind,
        float duration, int priority, float receiveRadius, float arrivalRadius,
        float spreadRadius, CharacterHealth enemy = null, float confidence = 0f)
    {
        Source = source;
        Kind = kind;
        Enemy = enemy;
        ExpiresAt = source != null
            ? source.CreatedAt + Mathf.Min(source.Duration, Mathf.Max(0.1f, duration)) : 0f;
        Priority = priority;
        ReceiveRadius = Mathf.Max(0f, receiveRadius);
        ArrivalRadius = Mathf.Max(0.8f, arrivalRadius);
        SpreadRadius = Mathf.Max(0f, spreadRadius);
        Confidence = Mathf.Clamp01(confidence);
        _positionOffset = enemy && source != null
            ? enemy.transform.position - source.Position : Vector3.zero;
    }

    public bool CanApply(PlayerInfo receiver)
    {
        return Source != null && Time.unscaledTime < ExpiresAt &&
            TacticalSignalMgr.CanObserve(Source, receiver) &&
            (Kind != SignalDecisionKind.EnemyIntel ||
             Enemy && Enemy.isActiveAndEnabled && CombatDamage.CanDamage(Enemy, receiver));
    }
}
