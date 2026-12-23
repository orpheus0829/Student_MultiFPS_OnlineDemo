using System;

[Serializable]
public sealed class CharacterHealthSimulationState
{
    public float MaximumHealth;
    public float CurrentHealth;
    public bool IsDead;
    public bool RecoveryEnabled;
    public bool HasRecoveryTime;
    public float RecoveryTimeRemaining;
}
