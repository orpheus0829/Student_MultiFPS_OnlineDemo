using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class AIFireActuator
{
    private enum FirePhase
    {
        Aiming,
        Firing
    }

    private readonly Action<GJInputAction, PlayerInputPhase, Vector2> _send;
    private readonly Func<int, bool> _selectWeapon;
    private readonly WeaponCombatCtrl _combat;
    private readonly WeaponActionCtrl _actions;
    private readonly PlayerWeaponInventoryCtrl _inventory;
    private readonly PlayerMoveCtrl _move;
    private readonly HashSet<string> _knownExhaustedWeapons =
        new HashSet<string>(StringComparer.Ordinal);
    private readonly Dictionary<string, WeaponDefinitionSO> _observedWeaponData =
        new Dictionary<string, WeaponDefinitionSO>(StringComparer.Ordinal);
    private AIDifficultyProfile _profile;
    private FirePhase _phase;
    private float _nextTriggerTime;
    private float _nextMeleeTime;
    private bool _isFiring;
    private bool _isAiming;
    private bool _isSwitching;
    private bool _isReloading;
    private float _switchTimeout;

    public string PhaseName { get { return _phase.ToString(); } }
    public bool NeedsMeleeApproach { get; private set; }

    public AIFireActuator(
        Action<GJInputAction, PlayerInputPhase, Vector2> send,
        WeaponCombatCtrl combat,
        WeaponActionCtrl actions,
        PlayerWeaponInventoryCtrl inventory,
        PlayerMoveCtrl move,
        AIDifficultyProfile profile,
        Func<int, bool> selectWeapon)
    {
        _send = send;
        _selectWeapon = selectWeapon;
        _combat = combat;
        _actions = actions;
        _inventory = inventory;
        _move = move;
        _profile = profile;
    }

    public void SetProfile(AIDifficultyProfile profile)
    {
        _profile = profile;
    }

    public void Enable()
    {
        _actions.ActionStarted += HandleActionStarted;
        _actions.ActionCompleted += HandleActionCompleted;
        _actions.ActionCanceled += HandleActionCanceled;
    }

    public void Disable()
    {
        _actions.ActionStarted -= HandleActionStarted;
        _actions.ActionCompleted -= HandleActionCompleted;
        _actions.ActionCanceled -= HandleActionCanceled;
        _isReloading = false;
    }

    public void Tick(AIIntent intent, float angularError, bool protectedByCover)
    {
        NeedsMeleeApproach = false;
        if (_isSwitching)
        {
            SetFiring(false);
            SetAiming(false);
            if (!_inventory.IsSwitching || Time.time >= _switchTimeout)
            {
                _isSwitching = false;
            }
            return;
        }
        SetAiming(intent.Aim);
        WeaponDefinitionSO weapon = _actions.CurrentWeaponData;
        if (!weapon)
        {
            SetFiring(false);
            return;
        }
        RememberCurrentAmmo();
        float ammoRatio = _combat.MagazineAmmo /
            Mathf.Max(1f, weapon.Ammo.MagazineCapacity);
        bool empty = _combat.MagazineAmmo <= 0;
        bool tactical = _profile.TacticalReloadRatio > 0f &&
            ammoRatio < _profile.TacticalReloadRatio && protectedByCover;
        if (intent.Melee && _profile.CanMelee)
        {
            SetFiring(false);
            TryPunch();
            return;
        }
        if (_isReloading || IsReloadAction(_actions.CurrentAction))
        {
            SetFiring(false);
            return;
        }
        if ((empty || tactical) && _combat.ReserveAmmo > 0)
        {
            SetFiring(false);
            if (!_actions.IsBusy)
            {
                _isReloading = true;
                _send(GJInputAction.Reload, PlayerInputPhase.Started, Vector2.zero);
                if (!_actions.IsBusy)
                {
                    _isReloading = false;
                }
            }
            return;
        }
        if (empty && _combat.ReserveAmmo <= 0)
        {
            SetFiring(false);
            if (_profile.CanSwitchWeapon && TrySwitchWeapon())
            {
                return;
            }
            NeedsMeleeApproach = _profile.CanMelee &&
                intent.Target != null && intent.Target.Visible &&
                AreAllFirearmsKnownExhausted();
            return;
        }
        bool movingFire = intent.AllowMovingFire || _move && _move.IsSliding;
        float angularGate = movingFire
            ? _profile.FireSpreadGate * 1.25f
            : _profile.FireSpreadGate;
        bool accurate = angularError <= angularGate;
        bool inRange = intent.Target == null ||
            intent.Target.Distance <= weapon.Damage.MaximumHitRange;
        SetFiring(intent.Fire && accurate && inRange);
        RefreshTrigger(weapon);
    }

    public void Stop()
    {
        NeedsMeleeApproach = false;
        SetFiring(false);
        SetAiming(false);
    }

    public void Reset()
    {
        Stop();
        _isSwitching = false;
        _isReloading = false;
        _nextTriggerTime = 0f;
        _nextMeleeTime = 0f;
        _knownExhaustedWeapons.Clear();
        _observedWeaponData.Clear();
    }

    private void RefreshTrigger(WeaponDefinitionSO weapon)
    {
        if (!_isFiring || Time.time < _nextTriggerTime ||
            Time.time < _combat.NextShotTime || _combat.IsBurstInProgress)
        {
            return;
        }

        if (_combat.FireMode == WeaponFireMode.Automatic)
        {
            if (!_combat.IsFireHeld)
            {
                _send(GJInputAction.Fire, PlayerInputPhase.Started, Vector2.zero);
            }
            _nextTriggerTime = Time.time + 0.12f;
            return;
        }

        _send(GJInputAction.Fire, PlayerInputPhase.Canceled, Vector2.zero);
        _send(GJInputAction.Fire, PlayerInputPhase.Started, Vector2.zero);
        _nextTriggerTime = Time.time + GetTriggerInterval(weapon, _combat.FireMode);
    }

    private void RememberCurrentAmmo()
    {
        string resourceId = _inventory.CurrentWeaponResourceId;
        if (string.IsNullOrEmpty(resourceId))
        {
            return;
        }

        WeaponDefinitionSO currentData = _actions.CurrentWeaponData;
        if (currentData)
        {
            _observedWeaponData[resourceId] = currentData;
        }

        if (_combat.MagazineAmmo > 0 || _combat.ReserveAmmo > 0)
        {
            _knownExhaustedWeapons.Remove(resourceId);
        }
        else
        {
            _knownExhaustedWeapons.Add(resourceId);
        }

        for (int index = 0; index < _inventory.WeaponResourceIds.Count; index++)
        {
            string candidateId = _inventory.GetWeaponResourceId(index);
            if (candidateId == resourceId ||
                !_knownExhaustedWeapons.Contains(candidateId) ||
                !_observedWeaponData.TryGetValue(candidateId, out WeaponDefinitionSO data))
            {
                continue;
            }

            _combat.TryGetAmmo(data, out int magazineAmmo, out int reserveAmmo);
            if (magazineAmmo > 0 || reserveAmmo > 0)
            {
                _knownExhaustedWeapons.Remove(candidateId);
            }
        }
    }

    private bool TrySwitchWeapon()
    {
        int count = _inventory.WeaponResourceIds.Count;
        for (int offset = 1; offset < count; offset++)
        {
            int index = (_inventory.CurrentWeaponIndex + offset) % count;
            string resourceId = _inventory.GetWeaponResourceId(index);
            if (string.IsNullOrEmpty(resourceId) ||
                resourceId == PlayerWeaponInventoryCtrl.BombSlotResourceId ||
                _knownExhaustedWeapons.Contains(resourceId))
            {
                continue;
            }
            SetFiring(false);
            SetAiming(false);
            if (_selectWeapon(index))
            {
                _isSwitching = true;
                _switchTimeout = Time.time + 1.5f;
                return true;
            }
        }
        return false;
    }

    private bool AreAllFirearmsKnownExhausted()
    {
        int count = _inventory.WeaponResourceIds.Count;
        for (int index = 0; index < count; index++)
        {
            string resourceId = _inventory.GetWeaponResourceId(index);
            if (!string.IsNullOrEmpty(resourceId) &&
                resourceId != PlayerWeaponInventoryCtrl.BombSlotResourceId &&
                !_knownExhaustedWeapons.Contains(resourceId))
            {
                return false;
            }
        }
        return true;
    }

    private void TryPunch()
    {
        if (Time.time < _nextMeleeTime)
        {
            return;
        }
        _nextMeleeTime = Time.time + 0.7f;
        _send(GJInputAction.Punch, PlayerInputPhase.Started, Vector2.zero);
    }

    private void SetFiring(bool active)
    {
        if (_isFiring == active)
        {
            return;
        }
        _isFiring = active;
        _phase = active ? FirePhase.Firing : FirePhase.Aiming;
        if (!active)
        {
            _send(GJInputAction.Fire, PlayerInputPhase.Canceled, Vector2.zero);
            _nextTriggerTime = Time.time;
            return;
        }

        if (_combat.FireMode == WeaponFireMode.Automatic)
        {
            _send(GJInputAction.Fire, PlayerInputPhase.Started, Vector2.zero);
            _nextTriggerTime = Time.time + 0.12f;
        }
        else
        {
            _nextTriggerTime = Mathf.Max(Time.time, _combat.NextShotTime);
        }
    }

    private void SetAiming(bool active)
    {
        if (_isAiming == active) return;
        _isAiming = active;
        _send(GJInputAction.Aim,
            active ? PlayerInputPhase.Started : PlayerInputPhase.Canceled, Vector2.zero);
    }

    private void HandleActionStarted(WeaponActionDefinition action, bool startedWhileAiming)
    {
        if (action != null && IsReloadAction(action.ActionType))
        {
            _isReloading = true;
            SetFiring(false);
        }
    }

    private void HandleActionCompleted(WeaponActionType actionType)
    {
        if (IsReloadAction(actionType) && !IsReloadAction(_actions.CurrentAction))
        {
            _isReloading = false;
        }
    }

    private void HandleActionCanceled(
        WeaponActionType actionType,
        WeaponActionCancelReason reason)
    {
        if (IsReloadAction(actionType))
        {
            _isReloading = false;
        }
    }

    private static bool IsReloadAction(WeaponActionDefinition action)
    {
        return action != null && IsReloadAction(action.ActionType);
    }

    private static bool IsReloadAction(WeaponActionType actionType)
    {
        return actionType == WeaponActionType.Reload ||
            actionType == WeaponActionType.EmptyReload ||
            actionType == WeaponActionType.PerRoundStart ||
            actionType == WeaponActionType.PerRoundInsert ||
            actionType == WeaponActionType.PerRoundEnd;
    }

    private static float GetTriggerInterval(
        WeaponDefinitionSO weapon,
        WeaponFireMode fireMode)
    {
        if (!weapon)
        {
            return 0.12f;
        }
        if (fireMode == WeaponFireMode.Burst)
        {
            float shotInterval = 60f /
                Mathf.Max(1f, weapon.Fire.BurstRpm);
            return Mathf.Max(
                0.06f,
                shotInterval * Mathf.Max(1, weapon.Fire.BurstCount) +
                weapon.Fire.BurstCooldown);
        }

        return 60f / Mathf.Max(1f, weapon.Fire.SemiAutomaticRpm);
    }
}
