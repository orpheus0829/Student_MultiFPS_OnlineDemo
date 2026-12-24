using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class MatchParticipantStateBinding : IDisposable
{
    private readonly MatchParticipant _participant;
    private readonly CharacterHealth _health;
    private readonly PlayerLifeCtrl _life;
    private readonly PlayerArmorCtrl _armor;
    private readonly PlayerWeaponInventoryCtrl _inventory;
    private readonly WeaponCombatCtrl _combat;
    private readonly PlayerThrowableCtrl _throwables;
    private readonly Action<MatchParticipant> _respawned;
    private readonly Action<MatchParticipantChange> _publish;
    private readonly Dictionary<string, WeaponAmmoSimulationState> _lastAmmo =
        new Dictionary<string, WeaponAmmoSimulationState>();
    private float _lastArmorAmount;
    private bool _lastHasHelmet;
    private float _lastHelmetDurability;
    private bool _disposed;

    public MatchParticipantStateBinding(MatchParticipant participant,
        Action<MatchParticipant> respawned, Action<MatchParticipantChange> publish)
    {
        _participant = participant;
        _respawned = respawned;
        _publish = publish;
        _health = participant.Health;
        _life = _health.GetComponent<PlayerLifeCtrl>();
        _armor = _health.GetComponent<PlayerArmorCtrl>();
        _inventory = _health.GetComponent<PlayerWeaponInventoryCtrl>();
        _combat = _health.GetComponent<WeaponCombatCtrl>();
        _throwables = _health.GetComponent<PlayerThrowableCtrl>();

        _health.HealthChanged += OnHealthChanged;
        if (_life)
        {
            _life.Respawned += OnRespawned;
            _life.RespawnScheduleChanged += OnRespawnScheduleChanged;
        }
        if (_armor)
        {
            _lastArmorAmount = _armor.Armor;
            _lastHasHelmet = _armor.HasHelmet;
            _lastHelmetDurability = _armor.HelmetDurability;
            _armor.ArmorChanged += OnArmorChanged;
        }
        if (_inventory) _inventory.InventoryChanged += OnWeaponsChanged;
        if (_combat) _combat.WeaponAmmoChanged += OnAmmoChanged;
        if (_throwables) _throwables.InventoryChanged += OnThrowablesChanged;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_health) _health.HealthChanged -= OnHealthChanged;
        if (_life)
        {
            _life.Respawned -= OnRespawned;
            _life.RespawnScheduleChanged -= OnRespawnScheduleChanged;
        }
        if (_armor) _armor.ArmorChanged -= OnArmorChanged;
        if (_inventory) _inventory.InventoryChanged -= OnWeaponsChanged;
        if (_combat) _combat.WeaponAmmoChanged -= OnAmmoChanged;
        if (_throwables) _throwables.InventoryChanged -= OnThrowablesChanged;
    }

    private void Publish(MatchParticipantChange change)
    {
        if (_disposed) return;
        change.Slot = _participant.Slot;
        _publish(change);
    }

    private void OnRespawned()
    {
        if (!_disposed) _respawned(_participant);
    }

    private void OnHealthChanged(float current, float maximum)
    {
        Publish(new MatchParticipantChange
        {
            Kind = MatchParticipantChangeKind.Health,
            Health = _health.CaptureSimulationState()
        });
    }

    private void OnArmorChanged(float current, float maximum)
    {
        if (Mathf.Approximately(_lastArmorAmount, current) &&
            _lastHasHelmet == _armor.HasHelmet &&
            Mathf.Approximately(_lastHelmetDurability, _armor.HelmetDurability)) return;
        _lastArmorAmount = current;
        _lastHasHelmet = _armor.HasHelmet;
        _lastHelmetDurability = _armor.HelmetDurability;
        Publish(new MatchParticipantChange
        {
            Kind = MatchParticipantChangeKind.Armor,
            Armor = current,
            HasHelmet = _armor.HasHelmet,
            HelmetDurability = _armor.HelmetDurability
        });
    }

    private void OnWeaponsChanged()
    {
        Publish(new MatchParticipantChange
        {
            Kind = MatchParticipantChangeKind.Weapons,
            PrimaryWeaponResourceId = _inventory.GetWeaponResourceId(PlayerWeaponInventoryCtrl.PrimarySlot),
            SidearmWeaponResourceId = _inventory.GetWeaponResourceId(PlayerWeaponInventoryCtrl.SidearmSlot),
            CurrentWeaponIndex = _inventory.CurrentWeaponIndex,
            HasBombSlot = _inventory.HasBombSlot,
            CurrentWeaponId = _combat ? _combat.CurrentWeaponId : string.Empty,
            RespawnLoadout = _inventory.CaptureRespawnLoadout()
        });
    }

    private void OnAmmoChanged(WeaponAmmoSimulationState ammo)
    {
        if (string.IsNullOrEmpty(ammo.WeaponId)) return;
        if (_lastAmmo.TryGetValue(ammo.WeaponId, out WeaponAmmoSimulationState previous) &&
            previous.MagazineAmmo == ammo.MagazineAmmo && previous.ReserveAmmo == ammo.ReserveAmmo &&
            previous.MagazineCapacity == ammo.MagazineCapacity &&
            previous.MaximumReserveAmmo == ammo.MaximumReserveAmmo) return;
        _lastAmmo[ammo.WeaponId] = ammo;
        Publish(new MatchParticipantChange
        {
            Kind = MatchParticipantChangeKind.Ammo,
            CurrentWeaponId = _combat.CurrentWeaponId,
            Ammo = ammo
        });
    }

    private void OnThrowablesChanged()
    {
        ThrowableInventoryState inventory = _throwables.CaptureInventory();
        if (inventory == null) return;
        Publish(new MatchParticipantChange
        {
            Kind = MatchParticipantChangeKind.Throwables,
            Throwables = inventory
        });
    }

    private void OnRespawnScheduleChanged()
    {
        PlayerSpawnZone zone = _life.SpawnZone;
        Publish(new MatchParticipantChange
        {
            Kind = MatchParticipantChangeKind.Respawn,
            SpawnZoneObjectId = zone ? GameplaySimulation.GetObjectId(zone.gameObject) : string.Empty,
            AutoRespawnEnabled = _life.AutoRespawnEnabled,
            RespawnDelay = _life.RespawnDelay,
            RespawnRemaining = _life.RespawnRemaining,
            RespawnQueueOrder = zone ? zone.GetRespawnQueueOrder(_life) : -1
        });
    }
}
