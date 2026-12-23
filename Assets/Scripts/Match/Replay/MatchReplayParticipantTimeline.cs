using System;
using System.Collections.Generic;

[Serializable]
public sealed class MatchReplayParticipantEvent
{
    public MatchParticipantChange Change;

    internal MatchReplayParticipantEvent Copy()
    {
        MatchParticipantChange copy = Change;
        copy.Health = CopyHealth(Change.Health, 0d);
        copy.Ammo = CopyAmmo(Change.Ammo);
        copy.Throwables = CopyThrowables(Change.Throwables);
        copy.RespawnLoadout = CopyLoadout(Change.RespawnLoadout);
        return new MatchReplayParticipantEvent { Change = copy };
    }

    internal static CharacterHealthSimulationState CopyHealth(CharacterHealthSimulationState health,
        double elapsed)
    {
        if (health == null) return null;
        return new CharacterHealthSimulationState
        {
            MaximumHealth = health.MaximumHealth,
            CurrentHealth = health.CurrentHealth,
            IsDead = health.IsDead,
            RecoveryEnabled = health.RecoveryEnabled,
            HasRecoveryTime = health.HasRecoveryTime,
            RecoveryTimeRemaining = health.HasRecoveryTime ? health.RecoveryTimeRemaining - (float)elapsed : 0f
        };
    }

    internal static WeaponAmmoSimulationState CopyAmmo(WeaponAmmoSimulationState ammo)
    {
        if (ammo == null) return null;
        return new WeaponAmmoSimulationState
        {
            WeaponId = ammo.WeaponId,
            MagazineAmmo = ammo.MagazineAmmo,
            ReserveAmmo = ammo.ReserveAmmo,
            MagazineCapacity = ammo.MagazineCapacity,
            MaximumReserveAmmo = ammo.MaximumReserveAmmo
        };
    }

    internal static ThrowableInventoryState CopyThrowables(ThrowableInventoryState state)
    {
        if (state == null) return null;
        return new ThrowableInventoryState
        {
            TacticalIds = (string[])state.TacticalIds?.Clone(),
            TacticalCounts = (int[])state.TacticalCounts?.Clone(),
            DamageIds = (string[])state.DamageIds?.Clone(),
            DamageCounts = (int[])state.DamageCounts?.Clone()
        };
    }

    internal static WeaponRespawnLoadout CopyLoadout(WeaponRespawnLoadout state)
    {
        if (state == null) return null;
        return new WeaponRespawnLoadout
        {
            PrimaryResourceId = state.PrimaryResourceId,
            SidearmResourceId = state.SidearmResourceId,
            RestoreOnRespawn = state.RestoreOnRespawn
        };
    }
}

public static class MatchReplayParticipantTimeline
{
    private sealed class State
    {
        internal readonly Dictionary<string, WeaponAmmoSimulationState> Ammo =
            new Dictionary<string, WeaponAmmoSimulationState>(StringComparer.Ordinal);
        internal readonly MatchReplayActorBootstrap Actor;
        internal double HealthTime;
        internal double RespawnAt;
        internal int QueueOrder = -1;

        internal State(MatchReplayActorBootstrap initial, MatchReplayActorBootstrap pose, double time)
        {
            Actor = pose.CopyForClip();
            Actor.HealthState = initial.HealthState;
            HealthTime = time;
            Actor.Armor = initial.Armor;
            Actor.HasHelmet = initial.HasHelmet;
            Actor.PrimaryWeaponResourceId = initial.PrimaryWeaponResourceId;
            Actor.SidearmWeaponResourceId = initial.SidearmWeaponResourceId;
            Actor.CurrentWeaponIndex = initial.CurrentWeaponIndex;
            Actor.CurrentWeaponId = initial.CurrentWeaponId;
            Actor.HasBombSlot = initial.HasBombSlot;
            Actor.RespawnLoadout = initial.RespawnLoadout;
            Actor.Throwables = initial.Throwables;
            Actor.AutoRespawnEnabled = initial.AutoRespawnEnabled;
            Actor.RespawnDelay = initial.RespawnDelay;
            Actor.SpawnZoneObjectId = initial.SpawnZoneObjectId;
            Actor.MagazineAmmo = initial.MagazineAmmo;
            Actor.ReserveAmmo = initial.ReserveAmmo;
            Actor.Combat = pose.Combat?.CopyWithoutAmmo();
            if (initial.Combat?.Ammo == null) return;
            foreach (WeaponAmmoSimulationState ammo in initial.Combat.Ammo)
            {
                if (ammo?.WeaponId != null) Ammo[ammo.WeaponId] = ammo;
            }
        }

        internal void Apply(MatchParticipantChange change)
        {
            switch (change.Kind)
            {
                case MatchParticipantChangeKind.Health:
                    Actor.HealthState = change.Health;
                    HealthTime = change.SimulationTime;
                    if (change.Health != null && !change.Health.IsDead) QueueOrder = -1;
                    break;
                case MatchParticipantChangeKind.Armor:
                    Actor.Armor = change.Armor;
                    Actor.HasHelmet = change.HasHelmet;
                    break;
                case MatchParticipantChangeKind.Weapons:
                    Actor.PrimaryWeaponResourceId = change.PrimaryWeaponResourceId;
                    Actor.SidearmWeaponResourceId = change.SidearmWeaponResourceId;
                    Actor.CurrentWeaponIndex = change.CurrentWeaponIndex;
                    Actor.CurrentWeaponId = change.CurrentWeaponId;
                    Actor.HasBombSlot = change.HasBombSlot;
                    Actor.RespawnLoadout = change.RespawnLoadout;
                    break;
                case MatchParticipantChangeKind.Ammo:
                    if (change.Ammo?.WeaponId != null) Ammo[change.Ammo.WeaponId] = change.Ammo;
                    Actor.CurrentWeaponId = change.CurrentWeaponId;
                    break;
                case MatchParticipantChangeKind.Throwables:
                    Actor.Throwables = change.Throwables;
                    break;
                case MatchParticipantChangeKind.Respawn:
                    Actor.AutoRespawnEnabled = change.AutoRespawnEnabled;
                    Actor.RespawnDelay = change.RespawnDelay;
                    Actor.SpawnZoneObjectId = change.SpawnZoneObjectId;
                    QueueOrder = change.RespawnRemaining >= 0f ? change.RespawnQueueOrder : -1;
                    RespawnAt = change.SimulationTime + change.RespawnRemaining;
                    break;
            }
        }

        internal void WriteTo(MatchReplayBootstrap result, double time)
        {
            Actor.HealthState = MatchReplayParticipantEvent.CopyHealth(Actor.HealthState,
                Math.Max(0d, time - HealthTime));
            if (Actor.HealthState != null)
            {
                Actor.Health = Actor.HealthState.CurrentHealth;
                Actor.MaxHealth = Actor.HealthState.MaximumHealth;
                Actor.IsAlive = !Actor.HealthState.IsDead;
            }
            Actor.Throwables = MatchReplayParticipantEvent.CopyThrowables(Actor.Throwables);
            Actor.RespawnLoadout = MatchReplayParticipantEvent.CopyLoadout(Actor.RespawnLoadout);
            foreach (WeaponAmmoSimulationState ammo in Ammo.Values)
            {
                Actor.Combat?.Ammo.Add(MatchReplayParticipantEvent.CopyAmmo(ammo));
                if (ammo.WeaponId != Actor.CurrentWeaponId) continue;
                Actor.MagazineAmmo = ammo.MagazineAmmo;
                Actor.ReserveAmmo = ammo.ReserveAmmo;
            }
            result.Actors.Add(Actor);
            if (Actor.IsAlive || !Actor.AutoRespawnEnabled || QueueOrder < 0) return;
            result.PendingRespawns.Add(new MatchReplayRespawnRequestState
            {
                ZoneObjectId = Actor.SpawnZoneObjectId,
                ActorSlot = Actor.Slot,
                QueueOrder = QueueOrder,
                RemainingTime = (float)Math.Max(0d, RespawnAt - time)
            });
        }
    }

    public static MatchReplayBootstrap Materialize(MatchReplayBootstrap initial, MatchReplayBootstrap pose,
        IReadOnlyList<MatchReplayParticipantEvent> events)
    {
        if (initial == pose) return initial;
        MatchReplayBootstrap result = pose.CopyForClip();
        result.Actors.Clear();
        result.PendingRespawns.Clear();
        var states = new Dictionary<int, State>(initial.Actors.Count);
        foreach (MatchReplayActorBootstrap actor in initial.Actors)
        {
            MatchReplayActorBootstrap motion = pose.Actors.Find(candidate => candidate.Slot == actor.Slot);
            if (motion != null) states.Add(actor.Slot, new State(actor, motion, initial.Clock.Time));
        }
        if (initial.PendingRespawns != null) foreach (MatchReplayRespawnRequestState request in initial.PendingRespawns)
        {
            if (!states.TryGetValue(request.ActorSlot, out State state)) continue;
            state.QueueOrder = request.QueueOrder;
            state.RespawnAt = initial.Clock.Time + request.RemainingTime;
        }
        if (events == null) events = Array.Empty<MatchReplayParticipantEvent>();
        int firstEvent = Math.Max(0, Math.Min(initial.ParticipantEventCount, events.Count));
        int lastEvent = Math.Max(firstEvent, Math.Min(pose.ParticipantEventCount, events.Count));
        for (int i = firstEvent; i < lastEvent; i++)
        {
            MatchParticipantChange change = events[i].Change;
            if (change.RoundIndex == initial.Stamp.RoundIndex && states.TryGetValue(change.Slot, out State state))
                state.Apply(change);
        }
        foreach (MatchReplayActorBootstrap actor in pose.Actors)
        {
            if (states.TryGetValue(actor.Slot, out State state)) state.WriteTo(result, pose.Clock.Time);
        }
        result.PendingRespawns.Sort((a, b) => a.QueueOrder.CompareTo(b.QueueOrder));
        return result;
    }
}
