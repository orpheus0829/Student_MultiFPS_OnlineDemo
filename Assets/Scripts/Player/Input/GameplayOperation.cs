using System;
using UnityEngine;

public enum GameplayOperationKind
{
    Input = 0,
    AimDirection = 1,
    Interaction = 2,
    Signal = 3,
    Purchase = 4,
    WeaponSelection = 5,
    Respawn = 6,
    Authority = 7,
    SpawnProtection = 8,
    MovementLock = 9,
    CameraControl = 10,
    AccessoryEquipment = 11,
    GloveSkin = 12,
    MotionState = 13,
    DamageState = 14
}

[Serializable]
public struct GameplayOperation
{
    public GameplayOperationKind Kind;
    public GJInputAction Action;
    public PlayerInputPhase Phase;
    public Vector2 Value;
    public Vector3 Origin;
    public Vector3 Direction;
    public string TargetId;
    public string ResourceId;
    public string StringValue;
    public int IntValue;
    public bool BoolValue;
    public MatchReplaySpawnProtection Protection;
    public PlayerMotionSimulationState Motion;
    public CombatDamageSimulationState Damage;
}

[Serializable]
public sealed class PlayerMotionSimulationState
{
    public Vector3 Position;
    public Quaternion Rotation;
    public PlayerMoveSimulationState Movement;

    public PlayerMotionSimulationState CreateSnapshot()
    {
        return new PlayerMotionSimulationState
        {
            Position = Position,
            Rotation = Rotation,
            Movement = Movement?.CreateSnapshot()
        };
    }
}

[Serializable]
public sealed class CombatDamageSimulationState
{
    public string TargetId;
    public string InstigatorId;
    public DamageOutcome Outcome;
    public CharacterHealthSimulationState Health;
    public bool HasArmor;
    public float Armor;
    public bool HasHelmet;
    public float HelmetDurability;
    public string SourceId;
    public string SourceName;
    public string SourceIconId;
    public bool AllowFriendlyFire;
    public bool HasWeaponCategory;
    public WeaponCategory WeaponCategory;
    public DamageKillReason KillReasons;
    public BodyPart BodyPart;
    public float RequestedDamage;
    public float AppliedDamage;
    public float RagdollImpulse = 21f;
    public bool HasRagdollImpulse;
    public float RemainingHealth;
    public float HitDistance;
    public bool HasHitPoint;
    public Vector3 HitPoint;
    public Vector3 HitDirection;
    public int HitScore;
    public int KillScore;

    public CombatDamageSimulationState CreateSnapshot()
    {
        CombatDamageSimulationState snapshot = (CombatDamageSimulationState)MemberwiseClone();
        if (Health != null)
        {
            snapshot.Health = new CharacterHealthSimulationState
            {
                MaximumHealth = Health.MaximumHealth,
                CurrentHealth = Health.CurrentHealth,
                IsDead = Health.IsDead,
                RecoveryEnabled = Health.RecoveryEnabled,
                HasRecoveryTime = Health.HasRecoveryTime,
                RecoveryTimeRemaining = Health.RecoveryTimeRemaining
            };
        }
        return snapshot;
    }
}
