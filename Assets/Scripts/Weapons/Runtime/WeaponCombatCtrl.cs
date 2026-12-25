using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[Serializable]
public sealed class WeaponAmmoSimulationState
{
    public string WeaponId;
    public int MagazineAmmo;
    public int ReserveAmmo;
    public int MagazineCapacity;
    public int MaximumReserveAmmo;
}

[Serializable]
public sealed class WeaponCombatSimulationState
{
    public List<WeaponAmmoSimulationState> Ammo = new List<WeaponAmmoSimulationState>();
    public WeaponFireMode FireMode;
    public bool IsFireHeld;
    public int BurstShotsRemaining;
    public float NextShotTime;
    public bool HasLastShot;
    public float LastShotTime;
    public float SpreadFromShots;
    public int RecoilShotIndex;
    public bool HasLastRecoilShot;
    public float LastRecoilShotTime;
    public Vector2 LastPatternPoint;
    public Vector2 RecoilTarget;
    public Vector2 RecoilApplied;

    public WeaponCombatSimulationState CopyWithoutAmmo()
    {
        var result = (WeaponCombatSimulationState)MemberwiseClone();
        result.Ammo = new List<WeaponAmmoSimulationState>();
        return result;
    }
}

[DisallowMultipleComponent]
public sealed class WeaponCombatCtrl : MonoBehaviour
{
    private Task _projectilePreparationTask;

    public Task ProjectilePreparationTask
    {
        get { return _projectilePreparationTask ?? Task.CompletedTask; }
    }
    [Header("动作与瞄准")]
    [SerializeField, InspectorName("枪械动作")] private WeaponActionCtrl _actionCtrl;
    [SerializeField, InspectorName("玩家瞄准")] private PlayerAimCtrl _aimCtrl;
    [SerializeField, InspectorName("玩家移动")] private PlayerMoveCtrl _moveCtrl;
    [SerializeField, InspectorName("枪械表现")] private PlayerWeaponViewCtrl _weaponViewCtrl;

    [Header("射击来源")]
    [SerializeField, InspectorName("第一人称相机")] private FirstPersonCameraCtrl _cameraCtrl;
    [SerializeField, InspectorName("攻击者信息")] private PlayerInfo _playerInfo;
    [SerializeField, InspectorName("可命中层")] private LayerMask _hitMask = ~0;

    [Header("场景命中")]
    [SerializeField, InspectorName("弹孔表现")] private BulletImpactCtrl _impactCtrl;

    private readonly Dictionary<WeaponDefinitionSO, WeaponAmmoState> _ammoStates =
        new Dictionary<WeaponDefinitionSO, WeaponAmmoState>();
    private readonly Dictionary<string, WeaponAmmoSimulationState> _restoredAmmoStates =
        new Dictionary<string, WeaponAmmoSimulationState>();
    private readonly RaycastHit[] _aimHits = new RaycastHit[128];

    private ResourceMgr _resourceMgr;
    private ObjectPool _projectilePool;
    private GameObject _projectilePrefab;
    private string _projectileResourceId;
    private int _projectileLoadVersion;
    private WeaponDefinitionSO _weaponData;
    private WeaponAmmoState _ammoState;
    private WeaponFireMode _fireMode;
    private bool _isFireHeld;
    private bool _remoteDriven;
    private int _burstShotsRemaining;
    private float _nextShotTime;
    private float _lastShotTime = float.NegativeInfinity;
    private float _spreadFromShots;
    private int _recoilShotIndex;
    private float _lastRecoilShotTime = float.NegativeInfinity;
    private Vector2 _lastPatternPoint;
    private Vector2 _recoilTarget;
    private Vector2 _recoilApplied;

    public string CurrentWeaponId => _weaponData ? _weaponData.Basic.WeaponId : string.Empty;

    public event Action<int, int> AmmoChanged;
    public event Action<WeaponAmmoSimulationState> WeaponAmmoChanged;
    public event Action<WeaponDefinitionSO> ShotFired;
    public string ProjectileResourceId { get { return _projectileResourceId; } }
    public event Action<WeaponDefinitionSO, WeaponProjectileCtrl, Ray> ProjectileLaunched;

    public WeaponCombatSimulationState CaptureActionState()
    {
        return new WeaponCombatSimulationState
        {
            FireMode = _fireMode,
            IsFireHeld = _isFireHeld,
            BurstShotsRemaining = _burstShotsRemaining,
            NextShotTime = _nextShotTime,
            HasLastShot = !float.IsNegativeInfinity(_lastShotTime),
            LastShotTime = float.IsNegativeInfinity(_lastShotTime) ? 0f : _lastShotTime,
            SpreadFromShots = _spreadFromShots,
            RecoilShotIndex = _recoilShotIndex,
            HasLastRecoilShot = !float.IsNegativeInfinity(_lastRecoilShotTime),
            LastRecoilShotTime = float.IsNegativeInfinity(_lastRecoilShotTime) ? 0f : _lastRecoilShotTime,
            LastPatternPoint = _lastPatternPoint,
            RecoilTarget = _recoilTarget,
            RecoilApplied = _recoilApplied
        };
    }

    public WeaponCombatSimulationState CaptureSimulationState()
    {
        WeaponCombatSimulationState state = CaptureActionState();
        foreach (KeyValuePair<WeaponDefinitionSO, WeaponAmmoState> entry in _ammoStates)
        {
            if (!entry.Key || entry.Value == null) continue;
            state.Ammo.Add(CaptureAmmo(entry.Key, entry.Value));
        }
        foreach (WeaponAmmoSimulationState pending in _restoredAmmoStates.Values)
        {
            state.Ammo.Add(CopyAmmoState(pending));
        }
        return state;
    }

    private static WeaponAmmoSimulationState CaptureAmmo(WeaponDefinitionSO weapon, WeaponAmmoState ammo)
    {
        return new WeaponAmmoSimulationState
        {
            WeaponId = weapon.Basic.WeaponId,
            MagazineAmmo = ammo.MagazineAmmo,
            ReserveAmmo = ammo.ReserveAmmo,
            MagazineCapacity = weapon.Ammo.MagazineCapacity,
            MaximumReserveAmmo = weapon.Ammo.MaximumReserveAmmo
        };
    }

    public void RestoreAmmo(WeaponAmmoSimulationState state)
    {
        if (state == null || string.IsNullOrEmpty(state.WeaponId)) return;

        if (_weaponData && CurrentWeaponId == state.WeaponId)
        {
            _ammoState ??= GetOrCreateAmmoState(_weaponData);
            if (_ammoState.MagazineAmmo == state.MagazineAmmo &&
                _ammoState.ReserveAmmo == state.ReserveAmmo) return;
            _ammoState.MagazineAmmo = state.MagazineAmmo;
            _ammoState.ReserveAmmo = state.ReserveAmmo;
            NotifyAmmoChanged();
            return;
        }

        foreach (KeyValuePair<WeaponDefinitionSO, WeaponAmmoState> entry in _ammoStates)
        {
            if (!entry.Key || entry.Key.Basic.WeaponId != state.WeaponId) continue;
            if (entry.Value.MagazineAmmo == state.MagazineAmmo &&
                entry.Value.ReserveAmmo == state.ReserveAmmo) return;
            entry.Value.MagazineAmmo = state.MagazineAmmo;
            entry.Value.ReserveAmmo = state.ReserveAmmo;
            WeaponAmmoChanged?.Invoke(CaptureAmmo(entry.Key, entry.Value));
            return;
        }

        if (_restoredAmmoStates.TryGetValue(state.WeaponId, out WeaponAmmoSimulationState pending) &&
            pending.MagazineAmmo == state.MagazineAmmo && pending.ReserveAmmo == state.ReserveAmmo &&
            pending.MagazineCapacity == state.MagazineCapacity &&
            pending.MaximumReserveAmmo == state.MaximumReserveAmmo) return;
        _restoredAmmoStates[state.WeaponId] = CopyAmmoState(state);
        WeaponAmmoChanged?.Invoke(CopyAmmoState(state));
    }

    public void RestoreSimulationState(WeaponCombatSimulationState state)
    {
        if (state == null) return;
        _ammoStates.Clear();
        _restoredAmmoStates.Clear();
        if (state.Ammo != null)
        {
            for (int i = 0; i < state.Ammo.Count; i++)
            {
                WeaponAmmoSimulationState ammo = state.Ammo[i];
                if (ammo == null || ammo.WeaponId == null) continue;
                _restoredAmmoStates[ammo.WeaponId] = CopyAmmoState(ammo);
            }
        }
        _ammoState = GetOrCreateAmmoState(_weaponData);
        _fireMode = state.FireMode;
        _isFireHeld = state.IsFireHeld;
        _burstShotsRemaining = state.BurstShotsRemaining;
        _nextShotTime = state.NextShotTime;
        _lastShotTime = state.HasLastShot ? state.LastShotTime : float.NegativeInfinity;
        _spreadFromShots = state.SpreadFromShots;
        _recoilShotIndex = state.RecoilShotIndex;
        _lastRecoilShotTime = state.HasLastRecoilShot ? state.LastRecoilShotTime : float.NegativeInfinity;
        _lastPatternPoint = state.LastPatternPoint;
        _recoilTarget = state.RecoilTarget;
        _recoilApplied = state.RecoilApplied;
        NotifyAmmoChanged();
    }

    private static WeaponAmmoSimulationState CopyAmmoState(WeaponAmmoSimulationState state)
    {
        return new WeaponAmmoSimulationState
        {
            WeaponId = state.WeaponId,
            MagazineAmmo = state.MagazineAmmo,
            ReserveAmmo = state.ReserveAmmo,
            MagazineCapacity = state.MagazineCapacity,
            MaximumReserveAmmo = state.MaximumReserveAmmo
        };
    }

    public int MagazineAmmo
    {
        get
        {
            return _ammoState != null ? _ammoState.MagazineAmmo : 0;
        }
    }

    public int ReserveAmmo
    {
        get
        {
            return _ammoState != null ? _ammoState.ReserveAmmo : 0;
        }
    }

    public void UnloadCurrentMagazineToReserve()
    {
        if (_ammoState == null || !_weaponData)
        {
            return;
        }
        _ammoState.ReserveAmmo += _ammoState.MagazineAmmo;
        _ammoState.MagazineAmmo = 0;
        NotifyAmmoChanged();
    }

    public void SetCurrentAmmo(int magazineAmmo, int reserveAmmo)
    {
        if (_ammoState == null || !_weaponData)
        {
            return;
        }

        _ammoState.MagazineAmmo = Mathf.Clamp(
            magazineAmmo, 0, _weaponData.Ammo.MagazineCapacity);
        _ammoState.ReserveAmmo = Mathf.Clamp(
            reserveAmmo, 0, _weaponData.Ammo.MaximumReserveAmmo);
        NotifyAmmoChanged();
    }

    public bool TryGetAmmo(
        WeaponDefinitionSO weaponData,
        out int magazineAmmo,
        out int reserveAmmo)
    {
        if (weaponData && _ammoStates.TryGetValue(
            weaponData,
            out WeaponAmmoState state))
        {
            magazineAmmo = state.MagazineAmmo;
            reserveAmmo = state.ReserveAmmo;
            return true;
        }
        if (weaponData && !string.IsNullOrEmpty(weaponData.Basic.WeaponId) &&
            _restoredAmmoStates.TryGetValue(
            weaponData.Basic.WeaponId, out WeaponAmmoSimulationState restored))
        {
            magazineAmmo = restored.MagazineAmmo;
            reserveAmmo = restored.ReserveAmmo;
            return true;
        }

        magazineAmmo = weaponData ? weaponData.Ammo.MagazineCapacity : 0;
        reserveAmmo = weaponData ? weaponData.Ammo.StartingReserveAmmo : 0;
        return false;
    }

    public bool CanFireDuringPerRoundReload
    {
        get
        {
            return _ammoState != null && _ammoState.MagazineAmmo > 0 &&
                _actionCtrl && _actionCtrl.CurrentAction != null &&
                IsPerRoundAction(_actionCtrl.CurrentAction.ActionType);
        }
    }

    public WeaponFireMode FireMode
    {
        get
        {
            return _fireMode;
        }
    }

    public bool IsFireHeld
    {
        get
        {
            return _isFireHeld;
        }
    }

    public float NextShotTime
    {
        get
        {
            return _nextShotTime;
        }
    }

    public bool IsBurstInProgress
    {
        get
        {
            return _fireMode == WeaponFireMode.Burst && _burstShotsRemaining > 0;
        }
    }

    public float CurrentSpreadDegrees
    {
        get
        {
            if (!_weaponData)
            {
                return 0f;
            }

            float spread = CalculateCurrentSpread();
            if (_weaponData.Fire.PelletsPerShot > 1)
            {
                spread = Mathf.Max(spread, _weaponData.Accuracy.PelletSpread);
            }
            return spread;
        }
    }

    private void Awake()
    {
        if (!_actionCtrl)
        {
            TryGetComponent(out _actionCtrl);
        }
        if (!_aimCtrl)
        {
            TryGetComponent(out _aimCtrl);
        }
        if (!_moveCtrl)
        {
            TryGetComponent(out _moveCtrl);
        }
        if (!_weaponViewCtrl)
        {
            TryGetComponent(out _weaponViewCtrl);
        }
        if (!_playerInfo)
        {
            TryGetComponent(out _playerInfo);
        }
        if (!_cameraCtrl)
        {
            _cameraCtrl = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        }
        if (!_impactCtrl)
        {
            TryGetComponent(out _impactCtrl);
        }

        if (!_actionCtrl || !_cameraCtrl)
        {
            Debug.LogError($"{name} 的枪械实战引用未配置完整。", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (!_actionCtrl)
        {
            return;
        }

        _actionCtrl.WeaponChanged += ReceiveWeaponChanged;
        _actionCtrl.MarkerReached += ReceiveActionMarker;
        _actionCtrl.ActionCompleted += ReceiveActionCompleted;
        ReceiveWeaponChanged(_actionCtrl.CurrentWeaponData);
    }

    private void Update()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(Update)))
        {
            return;
        }
        RecoverSpread();
        UpdateRecoil();
        ContinueFireInput();
    }

    private void OnDisable()
    {
        if (_actionCtrl)
        {
            _actionCtrl.WeaponChanged -= ReceiveWeaponChanged;
            _actionCtrl.MarkerReached -= ReceiveActionMarker;
            _actionCtrl.ActionCompleted -= ReceiveActionCompleted;
        }

        _isFireHeld = false;
        _burstShotsRemaining = 0;
        _projectileLoadVersion++;
        ReleaseProjectilePrefab();
    }

    public void SetRemoteDriven(bool remoteDriven)
    {
        _remoteDriven = remoteDriven;
        if (_remoteDriven)
        {
            _isFireHeld = false;
            _burstShotsRemaining = 0;
        }
    }

    public void ReceiveFireInput(PlayerInputPhase phase)
    {
        if (_remoteDriven)
        {
            return;
        }
        if (phase == PlayerInputPhase.Canceled)
        {
            _isFireHeld = false;
            return;
        }
        if (phase != PlayerInputPhase.Started)
        {
            return;
        }

        _isFireHeld = true;
        if (_fireMode == WeaponFireMode.Burst)
        {
            if (_burstShotsRemaining <= 0)
            {
                _burstShotsRemaining = Mathf.Max(1, _weaponData.Fire.BurstCount);
            }
        }

        TryFire();
    }

    public bool TryFire()
    {
        if (_remoteDriven)
        {
            return false;
        }
        if (!_weaponData || _ammoState == null || !_projectilePrefab ||
            GameplaySimulation.Time(this) < _nextShotTime)
        {
            return false;
        }
        if (!GetMuzzlePoint())
        {
            return false;
        }
        if (!CanFireFromMovement())
        {
            return false;
        }

        if (_actionCtrl.IsBusy)
        {
            WeaponActionDefinition currentAction = _actionCtrl.CurrentAction;
            bool isInspect = currentAction.ActionType == WeaponActionType.Inspect;
            bool isPerRoundReload = IsPerRoundAction(currentAction.ActionType);
            if (!isInspect && !isPerRoundReload && !_actionCtrl.CanFireAfterReloadCommit)
            {
                return false;
            }

            if (isPerRoundReload && _ammoState.MagazineAmmo <= 0)
            {
                return false;
            }

            if (!_actionCtrl.CancelCurrentAction(
                WeaponActionCancelReason.Manual,
                true))
            {
                return false;
            }
        }

        if (_ammoState.MagazineAmmo <= 0)
        {
            if (_weaponData.Ammo.AutoReloadWhenEmpty)
            {
                TryReload();
            }
            return false;
        }

        bool startedWhileAiming = _aimCtrl && _aimCtrl.IsAiming;
        return _actionCtrl.TryStartAction(WeaponActionType.Fire, startedWhileAiming);
    }

    public bool TryReload()
    {
        if (!_weaponData || _ammoState == null || _actionCtrl.IsBusy ||
            _ammoState.ReserveAmmo <= 0 ||
            _ammoState.MagazineAmmo >= _weaponData.Ammo.MagazineCapacity)
        {
            return false;
        }

        bool startedWhileAiming = _aimCtrl && _aimCtrl.IsAiming;
        if (_weaponData.Ammo.ReloadStyle == WeaponReloadStyle.PerRound)
        {
            return _actionCtrl.TryStartPerRoundReload(startedWhileAiming);
        }

        WeaponActionType actionType = _ammoState.MagazineAmmo <= 0 &&
            _actionCtrl.CurrentActionSet &&
            _actionCtrl.CurrentActionSet.TryGetAction(
                WeaponActionType.EmptyReload,
                out WeaponActionDefinition _)
            ? WeaponActionType.EmptyReload
            : WeaponActionType.Reload;
        return _actionCtrl.TryStartAction(actionType, startedWhileAiming);
    }

    public void ResetAllAmmoToFull()
    {
        List<WeaponAmmoSimulationState> changed = null;
        foreach (WeaponAmmoSimulationState pending in _restoredAmmoStates.Values)
        {
            if (pending.MagazineAmmo == pending.MagazineCapacity &&
                pending.ReserveAmmo == pending.MaximumReserveAmmo) continue;
            pending.MagazineAmmo = Mathf.Max(0, pending.MagazineCapacity);
            pending.ReserveAmmo = Mathf.Max(0, pending.MaximumReserveAmmo);
            if (WeaponAmmoChanged != null && pending.WeaponId != CurrentWeaponId)
            {
                changed ??= new List<WeaponAmmoSimulationState>();
                changed.Add(CopyAmmoState(pending));
            }
        }
        foreach (KeyValuePair<WeaponDefinitionSO, WeaponAmmoState> entry in _ammoStates)
        {
            WeaponDefinitionSO weaponData = entry.Key;
            if (!weaponData || entry.Value == null)
            {
                continue;
            }

            if (entry.Value.MagazineAmmo == weaponData.Ammo.MagazineCapacity &&
                entry.Value.ReserveAmmo == weaponData.Ammo.MaximumReserveAmmo) continue;
            entry.Value.MagazineAmmo = Mathf.Max(0, weaponData.Ammo.MagazineCapacity);
            entry.Value.ReserveAmmo = Mathf.Max(0, weaponData.Ammo.MaximumReserveAmmo);
            if (WeaponAmmoChanged != null && entry.Value != _ammoState)
            {
                changed ??= new List<WeaponAmmoSimulationState>();
                changed.Add(CaptureAmmo(weaponData, entry.Value));
            }
        }

        if (_weaponData && _ammoState == null)
        {
            _ammoState = GetOrCreateAmmoState(_weaponData);
            _ammoState.MagazineAmmo = Mathf.Max(0, _weaponData.Ammo.MagazineCapacity);
            _ammoState.ReserveAmmo = Mathf.Max(0, _weaponData.Ammo.MaximumReserveAmmo);
        }

        _isFireHeld = false;
        _burstShotsRemaining = 0;
        if (changed != null)
        {
            foreach (WeaponAmmoSimulationState ammo in changed) WeaponAmmoChanged?.Invoke(ammo);
        }
        NotifyAmmoChanged();
    }

    public bool TrySetFireMode(WeaponFireMode fireMode)
    {
        if (!_weaponData || !_weaponData.Fire.CanSwitchMode ||
            !IsFireModeAllowed(_weaponData.Fire.AllowedModes, fireMode))
        {
            return false;
        }

        _fireMode = fireMode;
        _burstShotsRemaining = 0;
        return true;
    }

    private void ContinueFireInput()
    {
        if (!_weaponData ||
            (_actionCtrl.IsBusy && !_actionCtrl.CanFireAfterReloadCommit) ||
            GameplaySimulation.Time(this) < _nextShotTime)
        {
            return;
        }

        if (_fireMode == WeaponFireMode.Automatic && _isFireHeld)
        {
            TryFire();
        }
        else if (_fireMode == WeaponFireMode.Burst && _burstShotsRemaining > 0)
        {
            TryFire();
        }
    }

    private void ReceiveWeaponChanged(WeaponDefinitionSO weaponData)
    {
        if (_cameraCtrl)
        {
            _cameraCtrl.ApplyRecoilAngles(-_recoilApplied);
        }
        _weaponData = weaponData;
        _projectilePreparationTask = LoadProjectilePrefabAsync(weaponData, ++_projectileLoadVersion);
        _ammoState = GetOrCreateAmmoState(weaponData);
        _fireMode = weaponData ? GetValidDefaultFireMode(weaponData.Fire) : WeaponFireMode.SemiAutomatic;
        _isFireHeld = false;
        _burstShotsRemaining = 0;
        _nextShotTime = 0f;
        _spreadFromShots = 0f;
        _recoilShotIndex = 0;
        _lastPatternPoint = Vector2.zero;
        _recoilTarget = Vector2.zero;
        _recoilApplied = Vector2.zero;
        NotifyAmmoChanged();
    }

    private void ReceiveActionMarker(
        WeaponActionType actionType,
        WeaponActionMarkerType markerType)
    {
        switch (markerType)
        {
            case WeaponActionMarkerType.FireShot:
                ExecuteShot();
                break;
            case WeaponActionMarkerType.AmmoCommit:
                CommitMagazineReload();
                break;
            case WeaponActionMarkerType.InsertRound:
                InsertOneRound();
                break;
        }
    }

    private void ReceiveActionCompleted(WeaponActionType actionType)
    {
        if (actionType == WeaponActionType.PerRoundStart)
        {
            ContinuePerRoundReload();
        }
        else if (actionType == WeaponActionType.PerRoundInsert)
        {
            if (CanInsertRound())
            {
                _actionCtrl.ContinuePerRoundReload();
            }
            else
            {
                _actionCtrl.FinishPerRoundReload();
            }
        }
    }

    private void ExecuteShot()
    {
        if (!_weaponData || _ammoState == null || _ammoState.MagazineAmmo <= 0)
        {
            return;
        }

        Transform muzzlePoint = GetMuzzlePoint();
        if (!muzzlePoint || (!_remoteDriven && !_projectilePrefab))
        {
            return;
        }

        _ammoState.MagazineAmmo--;
        if (_fireMode == WeaponFireMode.Burst && _burstShotsRemaining > 0)
        {
            _burstShotsRemaining--;
        }

        float shotInterval = 60f / Mathf.Max(1f, GetRoundsPerMinute());
        _nextShotTime = GameplaySimulation.Time(this) + shotInterval;
        if (_fireMode == WeaponFireMode.Burst && _burstShotsRemaining <= 0)
        {
            _nextShotTime += Mathf.Max(0f, _weaponData.Fire.BurstCooldown);
        }

        float spread = CalculateCurrentSpread();
        if (!_remoteDriven)
        {
            float maximumRange = Mathf.Max(0f, _weaponData.Damage.MaximumHitRange);
            Ray aimRay = _cameraCtrl.GetCenterAimRay();
            Ray centerRay = CreateProjectileRay(muzzlePoint.position, aimRay, maximumRange);
            int pelletCount = Mathf.Max(1, _weaponData.Fire.PelletsPerShot);
            DamageKillReason launchKillReasons = CaptureLaunchKillReasons();
            for (int i = 0; i < pelletCount; i++)
            {
                Ray shotRay = CreateSpreadRay(centerRay, spread, pelletCount > 1);
                SpawnProjectileWithKillReasons(shotRay, launchKillReasons);
            }
        }

        _spreadFromShots = Mathf.Min(
            _weaponData.Accuracy.MaximumSpread,
            _spreadFromShots + _weaponData.Accuracy.SpreadPerShot);
        _lastShotTime = GameplaySimulation.Time(this);
        AddShotRecoil();
        NotifyAmmoChanged();
        ShotFired?.Invoke(_weaponData);
        if (!_remoteDriven)
        {
            NetRoomFxTransport.Publish(NetRoomFxKind.Shot, this,
                muzzlePoint.position, transform.forward,
                _weaponData.Effects != null ? _weaponData.Effects.MuzzleFlashResourceId : string.Empty);
        }
    }

    private Ray CreateProjectileRay(Vector3 muzzlePosition, Ray aimRay, float maximumRange)
    {
        Vector3 aimPoint = aimRay.GetPoint(maximumRange);
        int hitCount = GameplaySimulationPhysics.RaycastNonAlloc(this,
            aimRay, _aimHits, maximumRange, _hitMask, QueryTriggerInteraction.Collide);
        float nearestDistance = float.PositiveInfinity;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = _aimHits[i];
            if (hit.distance < nearestDistance &&
                WeaponProjectileCtrl.CanHitCollider(hit.collider, transform))
            {
                nearestDistance = hit.distance;
                aimPoint = hit.point;
            }
        }

        Vector3 direction = aimPoint - muzzlePosition;
        if (direction.sqrMagnitude < 0.000001f)
        {
            direction = aimRay.direction;
        }
        return new Ray(muzzlePosition, direction.normalized);
    }

    private void SpawnProjectile(Ray shotRay)
    {
        SpawnProjectileWithKillReasons(shotRay, DamageKillReason.None);
    }

    private void SpawnProjectileWithKillReasons(Ray shotRay, DamageKillReason launchKillReasons)
    {
        if (!_projectilePool)
        {
            _projectilePool = ObjectPool.instance;
        }
        GameObject instance = _projectilePool.Spawn(
            _projectilePrefab,
            shotRay.origin,
            Quaternion.LookRotation(shotRay.direction, Vector3.up));
        if (!instance || !instance.TryGetComponent(out WeaponProjectileCtrl projectile))
        {
            if (instance)
            {
                _projectilePool.Despawn(instance);
            }
            Debug.LogError("子弹拖尾 Prefab 缺少 WeaponProjectileCtrl。", this);
            return;
        }

        projectile.InitializeWithKillReasons(
            _weaponData,
            _playerInfo,
            transform,
            _impactCtrl,
            _hitMask,
            shotRay.direction,
            launchKillReasons);
        ProjectileLaunched?.Invoke(_weaponData, projectile, shotRay);
        if (!string.IsNullOrWhiteSpace(_projectileResourceId) && _weaponData.Damage != null)
        {
            NetRoomFxTransport.Publish(NetRoomFxKind.Projectile, this,
                shotRay.origin, shotRay.direction, _projectileResourceId,
                _weaponData.Damage.ProjectileSpeed, -1, _weaponData.Damage.MaximumHitRange);
        }
    }

    private DamageKillReason CaptureLaunchKillReasons()
    {
        KillReasonShotContext context = new KillReasonShotContext(
            _weaponData.Basic.Category,
            !_moveCtrl || _moveCtrl.IsGrounded,
            _moveCtrl && _moveCtrl.IsSliding,
            _moveCtrl && _moveCtrl.IsVaulting,
            _aimCtrl && _aimCtrl.IsAiming);
        return KillReasonRegistry.EvaluateShot(context);
    }

    private Transform GetMuzzlePoint()
    {
        if (!_weaponViewCtrl)
        {
            return null;
        }

        return _cameraCtrl.IsThirdPerson
            ? _weaponViewCtrl.ThirdPersonMuzzlePoint
            : _weaponViewCtrl.MuzzlePoint;
    }

    private async Task LoadProjectilePrefabAsync(
        WeaponDefinitionSO weaponData,
        int loadVersion)
    {
        string resourceId = weaponData ? weaponData.Effects.TracerResourceId : string.Empty;
        if (_projectilePrefab &&
            string.Equals(resourceId, _projectileResourceId, StringComparison.Ordinal))
        {
            return;
        }

        ReleaseProjectilePrefab();
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            return;
        }

        _resourceMgr = ResourceMgr.instance;
        try
        {
            GameObject prefab = await GameplaySimulation.AwaitAsync(this, _resourceMgr.LoadAsync<GameObject>(resourceId), "WeaponCombatCtrl.await.1", abandonedAsset => { if (abandonedAsset && _resourceMgr) _resourceMgr.Release<GameObject>(resourceId); });
            if (loadVersion != _projectileLoadVersion || !this)
            {
                _resourceMgr.Release<GameObject>(resourceId);
                return;
            }

            if (!prefab || !prefab.GetComponent<WeaponProjectileCtrl>())
            {
                _resourceMgr.Release<GameObject>(resourceId);
                Debug.LogError($"子弹拖尾资源无效或缺少 WeaponProjectileCtrl：{resourceId}", this);
                return;
            }

            _projectilePrefab = prefab;
            _projectileResourceId = resourceId;
            _projectilePool = ObjectPool.instance;
            _projectilePool.Warmup(_projectilePrefab, 32);
        }
        catch (Exception exception)
        {
            if (!Application.isPlaying || !this || loadVersion != _projectileLoadVersion)
            {
                return;
            }
            Debug.LogError($"加载子弹拖尾资源失败：{resourceId}，{exception.Message}", this);
        }
    }

    private void ReleaseProjectilePrefab()
    {
        if (_projectilePrefab && _projectilePool)
        {
            _projectilePool.ClearPool(_projectilePrefab);
        }
        if (_resourceMgr != null && !string.IsNullOrWhiteSpace(_projectileResourceId))
        {
            _resourceMgr.Release<GameObject>(_projectileResourceId);
        }

        _projectilePrefab = null;
        _projectileResourceId = string.Empty;
    }

    private void CommitMagazineReload()
    {
        if (!_weaponData || _ammoState == null)
        {
            return;
        }

        int neededAmmo = Mathf.Max(
            0,
            _weaponData.Ammo.MagazineCapacity - _ammoState.MagazineAmmo);
        int loadedAmmo = Mathf.Min(neededAmmo, _ammoState.ReserveAmmo);
        _ammoState.MagazineAmmo += loadedAmmo;
        _ammoState.ReserveAmmo -= loadedAmmo;
        NotifyAmmoChanged();
    }

    private void InsertOneRound()
    {
        if (!CanInsertRound())
        {
            return;
        }

        _ammoState.MagazineAmmo++;
        _ammoState.ReserveAmmo--;
        NotifyAmmoChanged();

        if (!CanInsertRound())
        {
            _actionCtrl.TrySkipReloadToClosing();
        }
    }

    private void ContinuePerRoundReload()
    {
        if (CanInsertRound())
        {
            _actionCtrl.ContinuePerRoundReload();
        }
        else
        {
            _actionCtrl.FinishPerRoundReload();
        }
    }

    private bool CanInsertRound()
    {
        return _weaponData &&
            _ammoState != null &&
            _ammoState.ReserveAmmo > 0 &&
            _ammoState.MagazineAmmo < _weaponData.Ammo.MagazineCapacity;
    }

    private bool CanFireFromMovement()
    {
        if (!_moveCtrl || !_weaponData)
        {
            return true;
        }
        if (_moveCtrl.IsSprinting && !_weaponData.Handling.CanFireWhileSprinting)
        {
            return false;
        }

        return _moveCtrl.IsGrounded || _weaponData.Handling.CanFireWhileAirborne;
    }

    private float CalculateCurrentSpread()
    {
        WeaponAccuracyData accuracy = _weaponData.Accuracy;
        float aimProgress = _aimCtrl ? _aimCtrl.AimProgress : 0f;
        float spread = Mathf.Lerp(accuracy.HipSpread, accuracy.AimSpread, aimProgress);
        spread += _spreadFromShots;

        if (_moveCtrl)
        {
            if (_moveCtrl.IsSprinting)
            {
                spread *= accuracy.SprintingSpreadMultiplier;
            }
            else if (_moveCtrl.IsMoving)
            {
                spread *= accuracy.MovingSpreadMultiplier;
            }
            if (!_moveCtrl.IsGrounded)
            {
                spread *= accuracy.AirborneSpreadMultiplier;
            }
        }

        if (accuracy.FirstShotAccurate &&
            _spreadFromShots <= 0f &&
            GameplaySimulation.Time(this) - _lastShotTime >= accuracy.SpreadRecoveryDelay)
        {
            spread = Mathf.Lerp(spread, 0f, aimProgress);
        }

        return Mathf.Clamp(spread, 0f, accuracy.MaximumSpread);
    }

    private Ray CreateSpreadRay(Ray centerRay, float spread, bool isPellet)
    {
        float usedSpread = isPellet
            ? Mathf.Max(spread, _weaponData.Accuracy.PelletSpread)
            : spread;
        Vector2 offset = GameplaySimulation.InsideUnitCircle(this) * usedSpread;
        Quaternion lookRotation = Quaternion.LookRotation(centerRay.direction, Vector3.up);
        Vector3 direction = lookRotation * Quaternion.Euler(-offset.y, offset.x, 0f) * Vector3.forward;
        return new Ray(centerRay.origin, direction.normalized);
    }

    private void RecoverSpread()
    {
        if (!_weaponData || _spreadFromShots <= 0f ||
            GameplaySimulation.Time(this) - _lastShotTime < _weaponData.Accuracy.SpreadRecoveryDelay)
        {
            return;
        }

        _spreadFromShots = Mathf.MoveTowards(
            _spreadFromShots,
            0f,
            _weaponData.Accuracy.SpreadRecoverySpeed * GameplaySimulation.DeltaTime(this));
    }

    private void AddShotRecoil()
    {
        WeaponGameplayRecoilData recoil = _weaponData.GameplayRecoil;
        if (GameplaySimulation.Time(this) - _lastRecoilShotTime > recoil.PatternResetTime)
        {
            _recoilShotIndex = 0;
            _lastPatternPoint = Vector2.zero;
        }

        _recoilShotIndex++;
        _lastRecoilShotTime = GameplaySimulation.Time(this);
        Vector2 step;
        if (recoil.Pattern.Count >= 2)
        {
            float progress = Mathf.Clamp01(
                (float)_recoilShotIndex / Mathf.Max(1, _weaponData.Ammo.MagazineCapacity));
            float position = progress * (recoil.Pattern.Count - 1);
            int index = Mathf.Min(Mathf.FloorToInt(position), recoil.Pattern.Count - 2);
            Vector2 point = Vector2.Lerp(
                recoil.Pattern[index], recoil.Pattern[index + 1], position - index);
            step = point - _lastPatternPoint;
            _lastPatternPoint = point;
            step += new Vector2(
                GameplaySimulation.Range(this, recoil.HorizontalRecoil.x, recoil.HorizontalRecoil.y),
                GameplaySimulation.Range(this, -recoil.VerticalRecoil.y, recoil.VerticalRecoil.y)) *
                recoil.Randomness;
        }
        else
        {
            step = new Vector2(
                GameplaySimulation.Range(this, recoil.HorizontalRecoil.x, recoil.HorizontalRecoil.y),
                GameplaySimulation.Range(this, recoil.VerticalRecoil.x, recoil.VerticalRecoil.y));
        }

        if (_recoilShotIndex == 1)
        {
            step *= recoil.FirstShotMultiplier;
        }
        if (_aimCtrl)
        {
            step *= Mathf.Lerp(1f, recoil.AimMultiplier, _aimCtrl.AimProgress);
        }
        _recoilTarget = step;
        _recoilApplied = Vector2.zero;
    }

    private void UpdateRecoil()
    {
        if (!_weaponData || !_cameraCtrl)
        {
            return;
        }

        WeaponGameplayRecoilData recoil = _weaponData.GameplayRecoil;
        if (GameplaySimulation.Time(this) - _lastRecoilShotTime >= recoil.RecoveryDelay &&
            (_fireMode == WeaponFireMode.SemiAutomatic || !_isFireHeld ||
             _ammoState == null || _ammoState.MagazineAmmo <= 0))
        {
            _recoilTarget = Vector2.MoveTowards(
                _recoilTarget, Vector2.zero, recoil.RecoverySpeed * GameplaySimulation.DeltaTime(this));
        }

        Vector2 next = Vector2.MoveTowards(
            _recoilApplied, _recoilTarget, recoil.KickSpeed * GameplaySimulation.DeltaTime(this));
        _cameraCtrl.ApplyRecoilAngles(next - _recoilApplied);
        _recoilApplied = next;
    }

    private float GetRoundsPerMinute()
    {
        switch (_fireMode)
        {
            case WeaponFireMode.Automatic:
                return _weaponData.Fire.AutomaticRpm;
            case WeaponFireMode.Burst:
                return _weaponData.Fire.BurstRpm;
            default:
                return _weaponData.Fire.SemiAutomaticRpm;
        }
    }

    private WeaponAmmoState GetOrCreateAmmoState(WeaponDefinitionSO weaponData)
    {
        if (!weaponData)
        {
            return null;
        }
        if (_ammoStates.TryGetValue(weaponData, out WeaponAmmoState state))
        {
            return state;
        }
        if (!string.IsNullOrEmpty(weaponData.Basic.WeaponId) &&
            _restoredAmmoStates.TryGetValue(weaponData.Basic.WeaponId,
            out WeaponAmmoSimulationState restored))
        {
            state = new WeaponAmmoState(restored.MagazineAmmo, restored.ReserveAmmo);
            _restoredAmmoStates.Remove(weaponData.Basic.WeaponId);
            _ammoStates.Add(weaponData, state);
            return state;
        }

        state = new WeaponAmmoState(
            weaponData.Ammo.MagazineCapacity,
            weaponData.Ammo.StartingReserveAmmo);
        _ammoStates.Add(weaponData, state);
        return state;
    }

    private WeaponFireMode GetValidDefaultFireMode(WeaponFireData fireData)
    {
        if (IsFireModeAllowed(fireData.AllowedModes, fireData.DefaultMode))
        {
            return fireData.DefaultMode;
        }
        if (IsFireModeAllowed(fireData.AllowedModes, WeaponFireMode.SemiAutomatic))
        {
            return WeaponFireMode.SemiAutomatic;
        }
        if (IsFireModeAllowed(fireData.AllowedModes, WeaponFireMode.Automatic))
        {
            return WeaponFireMode.Automatic;
        }

        return WeaponFireMode.Burst;
    }

    private bool IsFireModeAllowed(WeaponFireModeMask mask, WeaponFireMode fireMode)
    {
        WeaponFireModeMask modeMask = (WeaponFireModeMask)(1 << (int)fireMode);
        return (mask & modeMask) != 0;
    }

    private bool IsPerRoundAction(WeaponActionType actionType)
    {
        return actionType == WeaponActionType.PerRoundStart ||
            actionType == WeaponActionType.PerRoundInsert ||
            actionType == WeaponActionType.PerRoundEnd;
    }

    private void NotifyAmmoChanged()
    {
        if (_weaponData && _ammoState != null)
        {
            WeaponAmmoChanged?.Invoke(CaptureAmmo(_weaponData, _ammoState));
        }
        AmmoChanged?.Invoke(MagazineAmmo, ReserveAmmo);
    }

    private sealed class WeaponAmmoState
    {
        public int MagazineAmmo;
        public int ReserveAmmo;

        public WeaponAmmoState(int magazineAmmo, int reserveAmmo)
        {
            MagazineAmmo = Mathf.Max(0, magazineAmmo);
            ReserveAmmo = Mathf.Max(0, reserveAmmo);
        }
    }
}



