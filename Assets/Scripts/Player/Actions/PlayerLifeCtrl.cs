using System;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerLifeCtrl : MonoBehaviour
{
    [Header("复活")]
    [SerializeField, InspectorName("玩家数据")] private PlayerDataSO _playerData;
    [SerializeField, InspectorName("自动复活")] private bool _autoRespawn = true;
    [SerializeField, InspectorName("绑定复活区域（可暂留空）")]
    private PlayerSpawnZone _spawnZone;

    [Header("死亡镜头")]
    [SerializeField, Min(0.1f), InspectorName("镜头后退距离")] private float _cameraBackDistance = 2.7f;
    [SerializeField, Min(0f), InspectorName("镜头抬高距离")] private float _cameraRise = 1.2f;
    [SerializeField, Min(0.1f), InspectorName("镜头跟随速度")] private float _cameraFollowSpeed = 5f;
    [SerializeField, Min(0f), InspectorName("死亡镜头碰撞半径")]
    private float _deathCameraCollisionRadius = 0.2f;
    [SerializeField, Min(0f), InspectorName("死亡镜头离墙余量")]
    private float _deathCameraCollisionPadding = 0.08f;
    [SerializeField, Min(0.1f), InspectorName("追踪击杀者转向速度")]
    private float _killerLookSpeed = 4.5f;
    [SerializeField, Min(0f), InspectorName("击杀者注视高度")]
    private float _killerLookHeight = 1.25f;

    [Header("死亡表现")]
    [SerializeField, InspectorName("布娃娃")] private PlayerRagdollCtrl _ragdoll;
    [SerializeField, InspectorName("双视角动画")] private PlayerAnimationCtrl _animationCtrl;
    [SerializeField, InspectorName("枪械表现")] private PlayerWeaponViewCtrl _weaponViewCtrl;

    private CharacterHealth _health;
    private CharacterController _characterController;
    private PlayerInputCtrl _inputCtrl;
    private PlayerActionCtrl _actionCtrl;
    private PlayerMoveCtrl _moveCtrl;
    private PlayerAimCtrl _aimCtrl;
    private WeaponCombatCtrl _combatCtrl;
    private WeaponActionCtrl _weaponActionCtrl;
    private PlayerWeaponWorldInteractionCtrl _weaponWorldInteraction;
    private PlayerWeaponInventoryCtrl _weaponInventory;
    private PlayerThrowableCtrl _throwableCtrl;
    private FirstPersonCameraCtrl _cameraCtrl;
    private FirstPersonCameraMotionCtrl _cameraMotionCtrl;
    private Camera _camera;
    private Transform _cameraParent;
    private Vector3 _cameraLocalPosition;
    private Quaternion _cameraLocalRotation;
    private int _cameraMask;
    private bool _hasCameraPose;
    private bool _isDead;
    private bool _inputCtrlWasEnabled;
    private bool _actionCtrlWasEnabled;
    private bool _moveCtrlWasEnabled;
    private bool _aimCtrlWasEnabled;
    private bool _combatCtrlWasEnabled;
    private bool _weaponActionCtrlWasEnabled;
    private bool _weaponViewCtrlWasEnabled;
    private bool _animationCtrlWasEnabled;
    private bool _cameraCtrlWasEnabled;
    private bool _cameraMotionCtrlWasEnabled;
    private Vector3 _initialPosition;
    private Quaternion _initialRotation;
    private Collider[] _hitboxColliders;
    private bool[] _hitboxEnabled;
    private bool _isClosing;
    private float _respawnDelayOverride = -1f;
    private Transform _killerLookTarget;
    private DeathKillerOutline _killerOutline;
    private readonly RaycastHit[] _deathCameraHits = new RaycastHit[24];

    public event Action Respawned;
    public event Action RespawnScheduleChanged;

    public float RespawnDelay
    {
        get
        {
            return _respawnDelayOverride >= 0f
                ? _respawnDelayOverride
                : _playerData ? _playerData.RespawnDelay : 5f;
        }
    }

    public bool IsDead
    {
        get { return _isDead; }
    }

    public bool AutoRespawnEnabled
    {
        get { return _autoRespawn; }
    }

    public PlayerSpawnZone SpawnZone
    {
        get { return _spawnZone; }
    }

    public bool HasScheduledRespawn
    {
        get { return _spawnZone && _spawnZone.HasRespawnRequest(this); }
    }

    public float RespawnRemaining
    {
        get { return _spawnZone ? _spawnZone.GetRespawnRemaining(this) : -1f; }
    }

    public void SetAutoRespawn(bool enabled)
    {
        if (_autoRespawn == enabled) return;
        _autoRespawn = enabled;
        if (!enabled && HasScheduledRespawn)
        {
            CancelScheduledRespawn();
            return;
        }
        NotifyRespawnScheduleChanged();
    }

    internal void NotifyRespawnScheduleChanged()
    {
        RespawnScheduleChanged?.Invoke();
    }

    public void RestoreSimulationState()
    {
        CancelScheduledRespawn();
        _isDead = _health && _health.IsDead;
        if (_isDead)
        {
            ApplyDeathPresentation();
            _ragdoll?.FallWithoutImpulse();
        }
    }

    public void SetRespawnDelayOverride(float delay)
    {
        float previousDelay = RespawnDelay;
        _respawnDelayOverride = delay >= 0f ? delay : -1f;
        if (RespawnDelay != previousDelay) NotifyRespawnScheduleChanged();
    }

    public void SuspendAutomaticRespawnUntilRoundReset()
    {
        CancelScheduledRespawn();
    }

    public void CancelScheduledRespawn()
    {
        _spawnZone?.CancelRespawn(this);
    }

    public bool RestartAutomaticRespawnCountdown(float delay = -1f)
    {
        if (_isClosing || !_isDead || !_health || !_autoRespawn)
        {
            return false;
        }

        return _spawnZone && _spawnZone.EnqueueRespawn(
            this, delay >= 0f ? delay : RespawnDelay);
    }

    public PlayerDataSO PlayerData
    {
        get { return _playerData; }
    }

    private void Awake()
    {
        _initialPosition = transform.position;
        _initialRotation = transform.rotation;
        TryGetComponent(out _health);
        TryGetComponent(out _characterController);
        TryGetComponent(out _inputCtrl);
        TryGetComponent(out _actionCtrl);
        TryGetComponent(out _moveCtrl);
        TryGetComponent(out _aimCtrl);
        TryGetComponent(out _combatCtrl);
        TryGetComponent(out _weaponActionCtrl);
        TryGetComponent(out _weaponWorldInteraction);
        TryGetComponent(out _weaponInventory);
        TryGetComponent(out _throwableCtrl);
        if (!_ragdoll)
        {
            TryGetComponent(out _ragdoll);
        }
        if (!_animationCtrl)
        {
            TryGetComponent(out _animationCtrl);
        }
        if (!_weaponViewCtrl)
        {
            TryGetComponent(out _weaponViewCtrl);
        }
        _cameraCtrl = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        _cameraMotionCtrl = GetComponentInChildren<FirstPersonCameraMotionCtrl>(true);
        _camera = _cameraCtrl ? _cameraCtrl.GetComponentInChildren<Camera>(true) : null;
        BodyHitbox[] hitboxes = GetComponentsInChildren<BodyHitbox>(true);
        _hitboxColliders = new Collider[hitboxes.Length];
        _hitboxEnabled = new bool[hitboxes.Length];
        for (int i = 0; i < hitboxes.Length; i++)
        {
            _hitboxColliders[i] = hitboxes[i].GetComponent<Collider>();
        }
    }

    private void OnEnable()
    {
        _isClosing = false;
        GameplaySimulation.SubscribeDamage(this, HandleDamageResolved);
    }

    private void LateUpdate()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(LateUpdate)))
        {
            return;
        }
        if (!_isDead || !_hasCameraPose || !_camera)
        {
            return;
        }

        Vector3 focus = _ragdoll ? _ragdoll.FocusPoint :
            transform.position + Vector3.up * 0.95f;
        Vector3 desired = focus - transform.forward * _cameraBackDistance +
            Vector3.up * _cameraRise;
        desired = ResolveDeathCameraPosition(focus, desired);
        float blend = 1f - Mathf.Exp(-_cameraFollowSpeed * GameplaySimulation.DeltaTime(this));
        _camera.transform.position = Vector3.Lerp(_camera.transform.position, desired, blend);
        Vector3 lookPoint = _killerLookTarget
            ? _killerLookTarget.position + Vector3.up * _killerLookHeight
            : focus;
        Vector3 lookDirection = lookPoint - _camera.transform.position;
        if (lookDirection.sqrMagnitude > 0.0001f)
        {
            Quaternion look = Quaternion.LookRotation(lookDirection, Vector3.up);
            float lookBlend = 1f - Mathf.Exp(-_killerLookSpeed * GameplaySimulation.DeltaTime(this));
            _camera.transform.rotation = Quaternion.Slerp(
                _camera.transform.rotation, look, lookBlend);
        }
    }

    private Vector3 ResolveDeathCameraPosition(Vector3 focus, Vector3 desired)
    {
        Vector3 offset = desired - focus;
        float distance = offset.magnitude;
        if (distance <= 0.001f || _deathCameraCollisionRadius <= 0f)
        {
            return desired;
        }

        int hitCount = GameplaySimulationPhysics.SphereCastNonAlloc(this,
            focus,
            _deathCameraCollisionRadius,
            offset / distance,
            _deathCameraHits,
            distance,
            ~0,
            QueryTriggerInteraction.Ignore);
        float allowedDistance = distance;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = _deathCameraHits[i];
            if (!hit.collider || hit.transform.IsChildOf(transform))
            {
                continue;
            }
            allowedDistance = Mathf.Min(allowedDistance,
                Mathf.Max(0f, hit.distance - _deathCameraCollisionPadding));
        }
        return focus + offset.normalized * allowedDistance;
    }

    private void OnDisable()
    {
        _isClosing = true;
        GameplaySimulation.UnsubscribeDamage(this, HandleDamageResolved);
        CancelScheduledRespawn();
        ClearKillerTracking();
    }

    private void OnDestroy()
    {
        RestoreCamera();
        ClearKillerTracking();
    }

    public void BindSpawnZone(PlayerSpawnZone zone)
    {
        if (_spawnZone == zone)
        {
            return;
        }

        float remainingTime = _spawnZone
            ? _spawnZone.GetRespawnRemaining(this)
            : -1f;
        _spawnZone?.CancelRespawn(this);
        _spawnZone = zone;
        if (remainingTime >= 0f && _spawnZone &&
            _spawnZone.EnqueueRespawn(this, remainingTime))
        {
            return;
        }
        NotifyRespawnScheduleChanged();
    }

    public void Respawn()
    {
        TryRespawn();
    }

    private bool _hasRecordedSpawn;
    private Vector3 _recordedSpawnPosition;
    private Quaternion _recordedSpawnRotation;

    internal void ApplyNetworkDeath()
    {
        if (_isClosing || _isDead || !_health)
        {
            return;
        }

        _isDead = true;
        ApplyDeathPresentation();
        _ragdoll?.FallWithoutImpulse();
    }

    private bool IsNetworkMirrorClient()
    {
        if (GameplaySimulation.IsReplay(this))
        {
            return false;
        }
        MatchManager match = MatchManager.Current;
        return match && match.IsNetworkMirror;
    }

    internal void ApplyNetworkRespawn()
    {
        if (_isClosing || !_health || !_isDead)
        {
            return;
        }

        _ragdoll?.StandUp();
        RestoreCamera();
        ClearKillerTracking();
        SetHitboxesEnabled(true);
        RestoreControls();
        if (_characterController)
        {
            _characterController.enabled = true;
        }
        _isDead = false;
        _weaponViewCtrl?.SetWeaponModelsVisible(true);
        if (_animationCtrl && _animationCtrl.FirstPersonView)
        {
            _animationCtrl.FirstPersonView.gameObject.SetActive(true);
        }
        Respawned?.Invoke();
    }


    public bool ApplyRespawnOperation(Vector3 position, Quaternion rotation, bool roundReset)
    {
        if (!GameplaySimulation.IsReplay(this))
        {
            return false;
        }
        _hasRecordedSpawn = true;
        _recordedSpawnPosition = position;
        _recordedSpawnRotation = rotation;
        return roundReset ? ResetForRound() : TryRespawn();
    }

    public bool TryRespawn()
    {
        if (_isClosing || !_isDead || !_health)
        {
            return false;
        }

        CancelScheduledRespawn();
        if (_characterController)
        {
            _characterController.enabled = false;
        }
        _ragdoll?.StandUp();
        MoveToSpawnPoint(false);
        _weaponActionCtrl?.CancelCurrentAction(
            WeaponActionCancelReason.Disabled, true);

        RestoreCamera();
        ClearKillerTracking();
        SetHitboxesEnabled(true);
        _health.ResetHealth();
        _combatCtrl?.ResetAllAmmoToFull();
        RefillRegularThrowables();
        _ = RestoreSpawnLoadoutAsync();
        if (_characterController)
        {
            _characterController.enabled = true;
        }
        RestoreControls();
        _weaponViewCtrl?.SetWeaponModelsVisible(true);
        if (_animationCtrl && _animationCtrl.FirstPersonView)
        {
            _animationCtrl.FirstPersonView.gameObject.SetActive(true);
        }
        _isDead = false;
        Respawned?.Invoke();
        return true;
    }

    internal bool TryRespawnFromSpawnZone(PlayerSpawnZone zone)
    {
        return zone && _spawnZone == zone && _autoRespawn && TryRespawn();
    }

    public bool ResetForRound()
    {
        if (_isClosing || !_health)
        {
            return false;
        }

        CancelScheduledRespawn();
        if (_isDead)
        {
            return TryRespawn();
        }

        if (_characterController)
        {
            _characterController.enabled = false;
        }
        MoveToSpawnPoint(true);
        _weaponActionCtrl?.CancelCurrentAction(WeaponActionCancelReason.Disabled, true);
        _health.ResetHealth();
        _combatCtrl?.ResetAllAmmoToFull();
        RefillRegularThrowables();
        _ = RestoreSpawnLoadoutAsync();
        if (_characterController)
        {
            _characterController.enabled = true;
        }
        return true;
    }

    private void HandleDamageResolved(DamageResult result)
    {
        if (IsNetworkMirrorClient() || _isDead || result == null || !result.WasKill ||
            result.Target != _health)
        {
            return;
        }

        _isDead = true;
        BeginKillerTracking(result.Instigator);
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        bool clearsEquipmentOnDeath = simulation != null
            ? simulation.Mode == ModeKind.Bomb
            : TryGetComponent(out BombEconomyPlayerCtrl economyPlayer) && economyPlayer.IsActive;
        if (clearsEquipmentOnDeath && TryGetComponent(out PlayerArmorCtrl armor))
        {
            armor.ClearEquipment();
        }
        _weaponWorldInteraction?.DropPrimaryOnDeath(clearsEquipmentOnDeath);
        ApplyDeathPresentation();
        _ragdoll?.Fall(result.HitPoint, result.HitDirection, result.RagdollImpulse);
        if (_autoRespawn)
        {
            _spawnZone?.EnqueueRespawn(this, RespawnDelay);
        }
    }

    private void ApplyDeathPresentation()
    {
        _weaponViewCtrl?.SetWeaponModelsVisible(false);
        PrepareDeathCamera();
        CaptureAndDisableControls();
        if (_hasCameraPose && _camera)
        {
            _camera.cullingMask = (_camera.cullingMask | (1 << 8)) & ~(1 << 9);
        }
        SetHitboxesEnabled(false);
        if (_characterController)
        {
            _characterController.enabled = false;
        }
        if (_animationCtrl && _animationCtrl.FirstPersonView)
        {
            _animationCtrl.FirstPersonView.gameObject.SetActive(false);
        }
    }

    private async Task RestoreSpawnLoadoutAsync()
    {
        if (!_weaponInventory)
        {
            return;
        }

        try
        {
            bool restored = await _weaponInventory.RestoreConfiguredLoadoutAsync();
            if (this && restored)
            {
                _combatCtrl?.ResetAllAmmoToFull();
            }
        }
        catch (Exception exception)
        {
            if (this)
            {
                Debug.LogWarning($"{name} 复活战备恢复失败：{exception.Message}", this);
            }
        }
    }

    private void RefillRegularThrowables()
    {
        if (!_throwableCtrl)
        {
            return;
        }

        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        bool isBombMode = simulation != null
            ? simulation.Mode == ModeKind.Bomb
            : TryGetComponent(out BombEconomyPlayerCtrl economy) && economy.IsActive;
        if (!isBombMode)
        {
            _throwableCtrl.RefillToCapacity();
        }
    }

    private void CaptureAndDisableControls()
    {
        _inputCtrlWasEnabled = _inputCtrl && _inputCtrl.enabled;
        _actionCtrlWasEnabled = _actionCtrl && _actionCtrl.enabled;
        _moveCtrlWasEnabled = _moveCtrl && _moveCtrl.enabled;
        _aimCtrlWasEnabled = _aimCtrl && _aimCtrl.enabled;
        _combatCtrlWasEnabled = _combatCtrl && _combatCtrl.enabled;
        _weaponActionCtrlWasEnabled = _weaponActionCtrl && _weaponActionCtrl.enabled;
        _weaponViewCtrlWasEnabled = _weaponViewCtrl && _weaponViewCtrl.enabled;
        _animationCtrlWasEnabled = _animationCtrl && _animationCtrl.enabled;
        _cameraCtrlWasEnabled = _cameraCtrl && _cameraCtrl.enabled;
        _cameraMotionCtrlWasEnabled = _cameraMotionCtrl && _cameraMotionCtrl.enabled;

        if (_actionCtrl) _actionCtrl.enabled = false;
        if (_moveCtrl) _moveCtrl.enabled = false;
        if (_aimCtrl) _aimCtrl.enabled = false;
        if (_combatCtrl) _combatCtrl.enabled = false;
        if (_weaponActionCtrl) _weaponActionCtrl.enabled = false;
        if (_weaponViewCtrl) _weaponViewCtrl.enabled = false;
        if (_animationCtrl) _animationCtrl.enabled = false;
        if (_cameraCtrl) _cameraCtrl.enabled = false;
        if (_cameraMotionCtrl) _cameraMotionCtrl.enabled = false;
    }

    private void RestoreControls()
    {
        if (_inputCtrl) _inputCtrl.enabled = !GameplaySimulation.IsReplay(this) && _inputCtrlWasEnabled;
        if (_actionCtrl) _actionCtrl.enabled = _actionCtrlWasEnabled;
        if (_moveCtrl) _moveCtrl.enabled = _moveCtrlWasEnabled;
        if (_aimCtrl) _aimCtrl.enabled = _aimCtrlWasEnabled;
        if (_combatCtrl) _combatCtrl.enabled = _combatCtrlWasEnabled;
        if (_weaponActionCtrl) _weaponActionCtrl.enabled = _weaponActionCtrlWasEnabled;
        if (_weaponViewCtrl) _weaponViewCtrl.enabled = _weaponViewCtrlWasEnabled;
        if (_animationCtrl) _animationCtrl.enabled = _animationCtrlWasEnabled;
        if (_cameraCtrl) _cameraCtrl.enabled = _cameraCtrlWasEnabled;
        if (_cameraMotionCtrl) _cameraMotionCtrl.enabled = _cameraMotionCtrlWasEnabled;
    }

    private void MoveToSpawnPoint(bool roundReset)
    {
        if (_hasRecordedSpawn)
        {
            _hasRecordedSpawn = false;
            transform.SetPositionAndRotation(_recordedSpawnPosition, _recordedSpawnRotation);
            return;
        }
        if (_spawnZone && _spawnZone.TryGetRandomPosition(out Vector3 position))
        {
            transform.position = position;
            transform.rotation = _spawnZone.transform.rotation;
        }
        else
        {
            transform.position = _initialPosition;
            transform.rotation = _initialRotation;
        }
        if (roundReset)
        {
            GameplaySimulation.RecordOperation(this, new GameplayOperation
            {
                Kind = GameplayOperationKind.Respawn,
                Origin = transform.position,
                Direction = transform.rotation.eulerAngles,
                IntValue = 1
            });
        }
    }

    private void SetHitboxesEnabled(bool isEnabled)
    {
        for (int i = 0; i < _hitboxColliders.Length; i++)
        {
            if (!_hitboxColliders[i])
            {
                continue;
            }
            if (!isEnabled)
            {
                _hitboxEnabled[i] = _hitboxColliders[i].enabled;
            }
            _hitboxColliders[i].enabled = isEnabled && _hitboxEnabled[i];
        }
    }

    private void PrepareDeathCamera()
    {
        if (!_camera || !_cameraCtrl || !_cameraCtrl.enabled)
        {
            return;
        }

        _cameraParent = _camera.transform.parent;
        _cameraLocalPosition = _camera.transform.localPosition;
        _cameraLocalRotation = _camera.transform.localRotation;
        _cameraMask = _camera.cullingMask;
        _camera.transform.SetParent(null, true);
        _hasCameraPose = true;
    }

    private void RestoreCamera()
    {
        if (!_hasCameraPose || !_camera)
        {
            return;
        }

        _camera.transform.SetParent(_cameraParent, false);
        _camera.transform.localPosition = _cameraLocalPosition;
        _camera.transform.localRotation = _cameraLocalRotation;
        _camera.cullingMask = _cameraMask;
        _hasCameraPose = false;
    }

    private void BeginKillerTracking(PlayerInfo instigator)
    {
        ClearKillerTracking();
        if (!instigator || instigator == _health.PlayerInfo)
        {
            return;
        }

        _killerLookTarget = instigator.transform;
        if (_inputCtrl && _inputCtrl.enabled)
        {
            _killerOutline = DeathKillerOutline.Show(instigator.gameObject, _camera);
        }
    }

    private void ClearKillerTracking()
    {
        _killerLookTarget = null;
        if (_killerOutline)
        {
            _killerOutline.Hide();
            _killerOutline = null;
        }
    }

}
