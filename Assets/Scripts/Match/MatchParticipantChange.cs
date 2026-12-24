using System;

public enum MatchParticipantChangeKind
{
    Health,
    Armor,
    Weapons,
    Ammo,
    Throwables,
    Respawn
}

[Serializable]
public struct MatchParticipantChange
{
    public MatchParticipantChangeKind Kind;
    public int Slot;
    public int RoundIndex;
    public double MatchTime;
    public double SimulationTime;

    public CharacterHealthSimulationState Health;
    public float Armor;
    public bool HasHelmet;
    public float HelmetDurability;

    public string PrimaryWeaponResourceId;
    public string SidearmWeaponResourceId;
    public int CurrentWeaponIndex;
    public bool HasBombSlot;
    public WeaponRespawnLoadout RespawnLoadout;
    public string CurrentWeaponId;
    public WeaponAmmoSimulationState Ammo;
    public ThrowableInventoryState Throwables;

    public string SpawnZoneObjectId;
    public bool AutoRespawnEnabled;
    public float RespawnDelay;
    public float RespawnRemaining;
    public int RespawnQueueOrder;
}
