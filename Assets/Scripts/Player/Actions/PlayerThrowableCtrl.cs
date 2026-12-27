using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

[Serializable]
public sealed class ThrowableInventoryState
{
    public string[] TacticalIds;
    public int[] TacticalCounts;
    public string[] DamageIds;
    public int[] DamageCounts;
}

[DisallowMultipleComponent]
public sealed class PlayerThrowableCtrl : MonoBehaviour
{
    private const int PreviewSegmentCount = 192;
    private const float PreviewStopSpeed = 0.12f;
    private const float PreviewSurfaceClearance = 0.006f;
    private const float PreviewStepDuration = 0.03f;
    private const int ThirdPersonLayer = 8;
    private const int FirstPersonLayer = 9;
    private const float DefaultThrowableHoldTime = 0.315f;
    public const string TrajectoryMaterialResourceId = "material.throwable.trajectory_preview";
    public const string PreviewPreferenceKey = "GunDemo.Game.ThrowPreview";
    public const bool PreviewDefaultEnabled = true;

    [Header("投掷物数据")]
    [SerializeField, ResourceId(typeof(ThrowableWeaponDefinitionSO)), InspectorName("战术道具数据 ID")]
    private string _tacticalThrowableResourceId;
    [SerializeField, ResourceId(typeof(ThrowableWeaponDefinitionSO)), InspectorName("伤害道具数据 ID")]
    private string _damageThrowableResourceId;
    [SerializeField, ResourceId(typeof(ThrowableWeaponDefinitionSO)), InspectorName("可携带的战术道具数据 ID（爆破最多两种）")]
    private System.Collections.Generic.List<string> _tacticalThrowableResourceIds = new System.Collections.Generic.List<string>();
    [SerializeField, ResourceId(typeof(ThrowableWeaponDefinitionSO)), InspectorName("可携带的伤害道具数据 ID（爆破最多两种）")]
    private System.Collections.Generic.List<string> _damageThrowableResourceIds = new System.Collections.Generic.List<string>();
    [SerializeField, ResourceId(typeof(ThrowableAnimationSO)), InspectorName("投掷动作配置 ID")]
    private string _animationResourceId = "weapon.throwable.animation.data";

    private readonly Vector3[] _trajectoryPoints = new Vector3[PreviewSegmentCount + 1];
    private readonly RaycastHit[] _trajectoryHits = new RaycastHit[16];
    private ResourceScope _resources;
    private ResourceMgr _resourceMgr;
    private PlayerActionCtrl _action;
    private PlayerInfo _playerInfo;
    private PlayerLifeCtrl _life;
    private WeaponActionCtrl _weaponAction;
    private PlayerMoveCtrl _moveCtrl;
    private PlayerWeaponInventoryCtrl _inventory;
    private PlayerThrowableAnimationCtrl _presentation;
    private PlayerControlAuthorityCtrl _controlAuthority;
    private Camera _aimCamera;
    private PlayerViewEndpoint _viewEndpoint;
    private FirstPersonCameraCtrl _cameraCtrl;
    private ThrowableWeaponDefinitionSO _tacticalThrowable;
    private ThrowableWeaponDefinitionSO _damageThrowable;
    private readonly System.Collections.Generic.List<ThrowableWeaponDefinitionSO> _tacticalThrowables = new System.Collections.Generic.List<ThrowableWeaponDefinitionSO>();
    private readonly System.Collections.Generic.List<ThrowableWeaponDefinitionSO> _damageThrowables = new System.Collections.Generic.List<ThrowableWeaponDefinitionSO>();
    private readonly System.Collections.Generic.List<int> _tacticalCounts = new System.Collections.Generic.List<int>();
    private readonly System.Collections.Generic.List<int> _damageCounts = new System.Collections.Generic.List<int>();
    private ThrowableAnimationSO _animation;
    private AnimationClip _clip;
    private GameObject _rigPrefab;
    private GameObject _projectile;
    private LineRenderer _trajectoryPreview;
    private Material _trajectoryMaterial;
    private ThrowableWeaponDefinitionSO _activeDefinition;
    private GJInputAction _activeAction;
    private float _elapsed;
    private int _version;
    private bool _isPrepared;
    private bool _isThrowing;
    private bool _remoteDriven;
    private bool _throwInputHeld;
    private bool _started;
    private GJInputAction _pendingThrow;
    private int _activeThrowableIndex = -1;
    private Task _preparationTask = Task.CompletedTask;
    private bool _previewEnabled;
    private float _nextPreviewPreferenceRefresh;
    private float _remoteHoldLimit;
    private int[] _pendingNetworkTacticalCounts;
    private int[] _pendingNetworkDamageCounts;

    public event Action InventoryChanged;
    public event Action<ThrowableWeaponDefinitionSO, Vector3, Vector3> ProjectileLaunched;
    public int TacticalCount { get { return SumCounts(_tacticalCounts); } }
    public int DamageCount { get { return SumCounts(_damageCounts); } }
    public bool IsThrowing { get { return _isThrowing; } }
    public bool IsPrepared { get { return _isPrepared; } }
    public bool RemoteDriven { get { return _remoteDriven; } }
    public bool CanPredictHeldThrow
    {
        get { return _activeDefinition && _projectile && _presentation && _presentation.IsActive && _throwInputHeld; }
    }
    public ThrowableWeaponDefinitionSO TacticalThrowable { get { return _tacticalThrowable; } }
    public ThrowableWeaponDefinitionSO DamageThrowable { get { return _damageThrowable; } }
    public System.Collections.Generic.IReadOnlyList<string> TacticalThrowableResourceIds { get { return _tacticalThrowableResourceIds; } }
    public System.Collections.Generic.IReadOnlyList<string> DamageThrowableResourceIds { get { return _damageThrowableResourceIds; } }
    public WeaponDataSO ActiveThrowableWeapon { get { return _isThrowing ? _activeDefinition : null; } }
    private bool IsThirdPersonView
    {
        get
        {
            if (_viewEndpoint)
            {
                return _viewEndpoint.IsThirdPerson;
            }
            return _cameraCtrl && _cameraCtrl.IsThirdPerson;
        }
    }
    private bool UsesFirstPersonView
    {
        get { return !IsThirdPersonView && (!_controlAuthority || _controlAuthority.IsLocallyControlled); }
    }

    public void SetRemoteDriven(bool remoteDriven)
    {
        _remoteDriven = remoteDriven;
    }

    private void Awake()
    {
        TryGetComponent(out _action);
        TryGetComponent(out _playerInfo);
        TryGetComponent(out _life);
        TryGetComponent(out _weaponAction);
        TryGetComponent(out _moveCtrl);
        TryGetComponent(out _inventory);
        TryGetComponent(out _presentation);
        TryGetComponent(out _controlAuthority);
        FirstPersonCameraCtrl cameraCtrl = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        TryGetComponent(out _viewEndpoint);
        _cameraCtrl = cameraCtrl;
        _aimCamera = cameraCtrl ? cameraCtrl.ViewCamera :
            _viewEndpoint ? _viewEndpoint.ViewCamera : null;
        if (!GameplaySimulation.IsReplay(this)) CreateTrajectoryPreview();
    }

    private void OnEnable()
    {
        RefreshPreviewPreference(true);
        if (_started)
        {
            Prepare();
        }
    }

    private void RefreshPreviewPreference(bool force = false)
    {
        if (!force && Time.unscaledTime < _nextPreviewPreferenceRefresh)
        {
            return;
        }
        _nextPreviewPreferenceRefresh = Time.unscaledTime + 0.5f;
        _previewEnabled = PlayerPrefs.GetInt(PreviewPreferenceKey,
            PreviewDefaultEnabled ? 1 : 0) != 0;
    }

    private void Start()
    {
        _started = true;
        if (_resources == null) Prepare();
    }

    private void Update()
    {
        if (!_isThrowing)
        {
            if (_life && _life.IsDead)
            {
                _throwInputHeld = false;
                _pendingThrow = default;
            }
            return;
        }
        bool dead = _life && _life.IsDead;
        if (_remoteDriven)
        {
            UpdateRemoteThrowPresentation(dead);
            return;
        }
        bool firstPersonView = UsesFirstPersonView;
        if (!dead && (!_presentation.IsActive ||
            _throwInputHeld && _elapsed == GetHoldElapsedLimit(firstPersonView))) return;
        if (!UsesAutomaticUpdates && !GameplaySimulation.BeginStep(this, nameof(Update))) return;
        if (dead)
        {
            DropThrowableOnDeath();
            return;
        }

        float delta = GameplaySimulation.DeltaTime(this);
        if (_throwInputHeld)
        {
            _elapsed = Mathf.Min(GetHoldElapsedLimit(firstPersonView),
                _elapsed + delta);
            _presentation.SetElapsed(_elapsed);
            return;
        }

        HideTrajectoryPreview();
        _elapsed += delta;
        float releaseAt = _animation.HolsterDuration + _animation.ReleaseTime;
        if (!_presentation.HasReleased && _elapsed >= releaseAt)
        {
            _presentation.SetElapsed(releaseAt);
            ReleaseProjectile();
        }
        _presentation.SetElapsed(_elapsed);
        if (_elapsed >= _animation.HolsterDuration + _animation.Duration)
        {
            FinishThrow(true);
        }
    }

    private void LateUpdate()
    {
        RefreshPreviewPreference();
        if (!_previewEnabled)
        {
            if (_trajectoryPreview && _trajectoryPreview.enabled) HideTrajectoryPreview();
            return;
        }

        if (_trajectoryPreview && _isThrowing && _throwInputHeld && _presentation &&
            _presentation.IsActive && _elapsed >= _animation.HolsterDuration)
        {
            UpdateTrajectoryPreview();
        }
    }

    private void OnDestroy()
    {
        if (_trajectoryPreview)
        {
            Destroy(_trajectoryPreview.gameObject);
            _trajectoryPreview = null;
        }
    }

    private void OnDisable()
    {
        _version++;
        CancelThrow();
        if (_trajectoryPreview)
        {
            _trajectoryPreview.sharedMaterial = null;
        }
        _trajectoryMaterial = null;
        _resources?.Dispose();
        _resources = null;
        _isPrepared = false;
        _pendingThrow = default;
        _pendingNetworkTacticalCounts = null;
        _pendingNetworkDamageCounts = null;
    }

    public bool TryThrow(GJInputAction action)
    {
        if (_remoteDriven || !IsThrowAction(action) ||
            _isThrowing || !_presentation || _life && _life.IsDead ||
            _action && (_action.IsOperationLocked || _action.IsPunching) ||
            _inventory && _inventory.IsSwitching)
        {
            return false;
        }
        if (!_isPrepared && !HasCategoryCount(action))
        {
            return false;
        }

        _throwInputHeld = true;
        if (!_isPrepared)
        {
            _pendingThrow = action;
            return true;
        }
        return BeginThrow(action);
    }

    public bool ReleaseThrow()
    {
        if (_remoteDriven || !_throwInputHeld)
        {
            return false;
        }
        _throwInputHeld = false;
        HideTrajectoryPreview();
        if (_isThrowing && !GameplaySimulation.IsReplay(this))
        {
            NetRoomFxTransport.Publish(NetRoomFxKind.ThrowRelease, this,
                transform.position, transform.forward);
        }
        return true;
    }

    public void ApplyRemoteThrowStart(string weaponId, float holdLimit)
    {
        if (!_remoteDriven || _isThrowing || _life && _life.IsDead)
        {
            return;
        }
        if (!_isPrepared || !_presentation || !_animation || !_resourceMgr)
        {
            return;
        }
        ThrowableWeaponDefinitionSO definition = FindThrowableByWeaponId(weaponId);
        if (!definition)
        {
            definition = _tacticalThrowable ? _tacticalThrowable : _damageThrowable;
        }
        if (!definition)
        {
            return;
        }
        _activeDefinition = definition;
        _activeThrowableIndex = -1;
        _elapsed = 0f;
        _remoteHoldLimit = holdLimit > 0f
            ? holdLimit
            : _animation.HolsterDuration + Mathf.Clamp(DefaultThrowableHoldTime, 0f, _animation.Duration);
        _isThrowing = true;
        _throwInputHeld = true;
        _ = BeginRemoteThrowAsync(_version);
    }

    public void ApplyRemoteThrowRelease()
    {
        if (!_remoteDriven || !_isThrowing)
        {
            return;
        }
        _throwInputHeld = false;
    }

    public void ApplyRemoteThrowEnd()
    {
        if (!_remoteDriven || !_isThrowing)
        {
            return;
        }
        FinishThrow();
    }

    private ThrowableWeaponDefinitionSO FindThrowableByWeaponId(string weaponId)
    {
        if (string.IsNullOrWhiteSpace(weaponId))
        {
            return null;
        }
        for (int index = 0; index < _tacticalThrowables.Count; index++)
        {
            ThrowableWeaponDefinitionSO definition = _tacticalThrowables[index];
            if (definition && string.Equals(definition.Basic.WeaponId, weaponId, StringComparison.Ordinal))
            {
                return definition;
            }
        }
        for (int index = 0; index < _damageThrowables.Count; index++)
        {
            ThrowableWeaponDefinitionSO definition = _damageThrowables[index];
            if (definition && string.Equals(definition.Basic.WeaponId, weaponId, StringComparison.Ordinal))
            {
                return definition;
            }
        }
        return null;
    }

    private void UpdateRemoteThrowPresentation(bool dead)
    {
        if (dead)
        {
            FinishThrow(false, true);
            return;
        }
        if (!_presentation || !_presentation.IsActive || !_animation)
        {
            return;
        }
        float delta = GameplaySimulation.DeltaTime(this);
        if (_throwInputHeld)
        {
            _elapsed = Mathf.Min(_remoteHoldLimit, _elapsed + delta);
            _presentation.SetElapsed(_elapsed);
            return;
        }
        _elapsed += delta;
        float releaseAt = _animation.HolsterDuration + _animation.ReleaseTime;
        if (!_presentation.HasReleased && _elapsed >= releaseAt)
        {
            _presentation.SetElapsed(releaseAt);
            _presentation.MarkReleased();
            HideTrajectoryPreview();
        }
        _presentation.SetElapsed(_elapsed);
        if (_elapsed >= _animation.HolsterDuration + _animation.Duration)
        {
            FinishThrow();
        }
    }

    private async Task BeginRemoteThrowAsync(int version)
    {
        GameObject projectile = null;
        try
        {
            ResourceMgr manager = _resourceMgr;
            if (!manager || !_activeDefinition)
            {
                FinishThrow();
                return;
            }
            projectile = await PrepareProjectileAsync(manager, _activeDefinition);
            if (!this || version != _version || !isActiveAndEnabled || !_isThrowing || !_remoteDriven)
            {
                if (projectile && manager)
                {
                    manager.ReleaseInstance(projectile);
                }
                return;
            }
            _projectile = projectile;
            _elapsed = 0f;
            if (!_presentation.Begin(_animation, _clip, _rigPrefab, _activeDefinition, projectile))
            {
                CancelThrow();
            }
        }
        catch (OperationCanceledException)
        {
            if (this && version == _version)
            {
                CancelThrow();
            }
        }
        catch (Exception exception)
        {
            if (this && version == _version)
            {
                Debug.LogException(exception, this);
                CancelThrow();
            }
            else if (projectile && _resourceMgr)
            {
                _resourceMgr.ReleaseInstance(projectile);
            }
        }
    }

    private bool BeginThrow(GJInputAction action)
    {
        if (_remoteDriven || _life && _life.IsDead)
        {
            _throwInputHeld = false;
            return false;
        }
        if (!TrySelectThrowable(action, out _activeDefinition))
        {
            _throwInputHeld = false;
            return false;
        }
        _activeAction = action;
        _elapsed = 0f;
        _isThrowing = true;
        if (!GameplaySimulation.IsReplay(this))
        {
            NetRoomFxTransport.Publish(NetRoomFxKind.ThrowStart, this,
                transform.position, transform.forward,
                _activeDefinition ? _activeDefinition.Basic.WeaponId : string.Empty,
                GetHoldElapsedLimit(UsesFirstPersonView));
        }
        _action.BeginThrowableAction();
        _ = BeginThrowAsync(_version);
        return true;
    }

    public bool CarriesDefinition(ThrowableWeaponDefinitionSO definition)
    {
        return definition && (_tacticalThrowables.Contains(definition) || _damageThrowables.Contains(definition));
    }

    public void RefillToCapacity()
    {
        if (_isPrepared) ApplyCounts(null);
    }

    public ThrowableInventoryState CaptureInventory()
    {
        if (!_isPrepared) return null;
        return new ThrowableInventoryState
        {
            TacticalIds = _tacticalThrowableResourceIds.ToArray(),
            TacticalCounts = _tacticalCounts.ToArray(),
            DamageIds = _damageThrowableResourceIds.ToArray(),
            DamageCounts = _damageCounts.ToArray()
        };
    }

    public async Task RestoreInventoryAsync(ThrowableInventoryState state)
    {
        if (state == null) return;
        if (!_isPrepared) await _preparationTask;
        if (!this) return;
        if (!_isPrepared || !HasIds(_tacticalThrowableResourceIds, state.TacticalIds) ||
            !HasIds(_damageThrowableResourceIds, state.DamageIds))
        {
            await ConfigureLoadoutAsync(state.TacticalIds, state.DamageIds, state);
            return;
        }

        ApplyCounts(state);
    }

    private void ApplyCounts(ThrowableInventoryState state)
    {
        ApplyCountArrays(state?.TacticalCounts, state?.DamageCounts);
    }

    public void ApplyNetworkCounts(int[] tacticalCounts, int[] damageCounts)
    {
        if (!_isPrepared)
        {
            _pendingNetworkTacticalCounts = tacticalCounts;
            _pendingNetworkDamageCounts = damageCounts;
            return;
        }
        _pendingNetworkTacticalCounts = null;
        _pendingNetworkDamageCounts = null;
        ApplyCountArrays(tacticalCounts, damageCounts);
    }

    private void ApplyCountArrays(int[] tacticalCounts, int[] damageCounts)
    {
        bool tacticalChanged = SetCounts(_tacticalThrowables, _tacticalCounts, tacticalCounts);
        bool damageChanged = SetCounts(_damageThrowables, _damageCounts, damageCounts);
        if (tacticalChanged || damageChanged) InventoryChanged?.Invoke();
    }

    private static bool HasIds(List<string> ids, string[] expected)
    {
        if (ids.Count != (expected?.Length ?? 0)) return false;
        for (int i = 0; i < ids.Count; i++)
        {
            if (!string.Equals(ids[i], expected[i], StringComparison.Ordinal)) return false;
        }
        return true;
    }

    private static bool SetCounts(List<ThrowableWeaponDefinitionSO> definitions, List<int> counts, int[] values)
    {
        bool changed = false;
        for (int i = 0; i < counts.Count; i++)
        {
            int count = GetInitialCount(definitions[i], values, i);
            if (counts[i] == count) continue;
            counts[i] = count;
            changed = true;
        }
        return changed;
    }

    private static int GetInitialCount(ThrowableWeaponDefinitionSO definition, int[] counts, int index)
    {
        int capacity = GetCarryCount(definition);
        return counts != null && index < counts.Length ? Mathf.Clamp(counts[index], 0, capacity) : capacity;
    }

    public void CollectThrowableSilhouetteResourceIds(System.Collections.Generic.List<string> ids)
    {
        CollectSilhouettes(_tacticalThrowables, _tacticalCounts, ids);
        CollectSilhouettes(_damageThrowables, _damageCounts, ids);
    }

    private static void CollectSilhouettes(
        System.Collections.Generic.List<ThrowableWeaponDefinitionSO> definitions,
        System.Collections.Generic.List<int> counts, System.Collections.Generic.List<string> ids)
    {
        for (int i = 0; i < definitions.Count; i++)
        {
            string icon = definitions[i].Basic.SilhouetteResourceId;
            if (string.IsNullOrWhiteSpace(icon)) continue;
            for (int unit = 0; unit < counts[i]; unit++) ids.Add(icon);
        }
    }

    public bool CanReceiveThrowable(string resourceId, ThrowableCategory category, int capacity)
    {
        if (!_isPrepared || (_life && _life.IsDead) || capacity <= 0) return false;
        bool tactical = category == ThrowableCategory.Tactical;
        var ids = tactical ? _tacticalThrowableResourceIds : _damageThrowableResourceIds;
        var counts = tactical ? _tacticalCounts : _damageCounts;
        var definitions = tactical ? _tacticalThrowables : _damageThrowables;
        int index = ids.IndexOf(resourceId);
        if (index >= 0) return counts[index] < capacity;
        int typeLimit = GetThrowableTypeLimit();
        if (ids.Count >= typeLimit) return false;
        for (int i = 0; i < counts.Count && i < definitions.Count; i++)
        {
            if (counts[i] >= GetCarryCount(definitions[i])) return false;
        }
        return true;
    }

    public bool CanPickUpThrowable(string resourceId, ThrowableCategory category, int capacity)
    {
        return _isPrepared && !_isThrowing && !(_life && _life.IsDead) &&
            !string.IsNullOrWhiteSpace(resourceId) && capacity > 0;
    }

    public bool TryGetThrowableToReplace(
        string incomingResourceId,
        ThrowableCategory category,
        int capacity,
        out string replacedResourceId,
        out ThrowableWeaponDefinitionSO replacedDefinition,
        out int replacedCount)
    {
        replacedResourceId = string.Empty;
        replacedDefinition = null;
        replacedCount = 0;
        if (!_isPrepared || capacity <= 0) return false;

        bool tactical = category == ThrowableCategory.Tactical;
        var ids = tactical ? _tacticalThrowableResourceIds : _damageThrowableResourceIds;
        var definitions = tactical ? _tacticalThrowables : _damageThrowables;
        var counts = tactical ? _tacticalCounts : _damageCounts;
        int incomingIndex = ids.IndexOf(incomingResourceId);
        int replacementIndex = incomingIndex;
        if (incomingIndex < 0)
        {
            replacementIndex = -1;
            for (int i = 0; i < counts.Count && i < definitions.Count; i++)
            {
                if (counts[i] >= GetCarryCount(definitions[i]))
                {
                    replacementIndex = i;
                    break;
                }
            }
            if (replacementIndex < 0)
            {
                if (ids.Count < GetThrowableTypeLimit() || ids.Count == 0) return false;
                replacementIndex = 0;
            }
        }
        if (replacementIndex < 0 || replacementIndex >= definitions.Count ||
            replacementIndex >= counts.Count) return false;

        replacedResourceId = ids[replacementIndex];
        replacedDefinition = definitions[replacementIndex];
        replacedCount = Mathf.Max(0, counts[replacementIndex]);
        return replacedDefinition && !string.IsNullOrWhiteSpace(replacedResourceId);
    }

    public async Task<bool> TryReceiveThrowableAsync(string resourceId, ThrowableWeaponDefinitionSO definition)
    {
        if (!definition || !CanReceiveThrowable(resourceId, definition.Category, GetCarryCount(definition))) return false;
        ResourceScope scope = _resources;
        if (scope == null || scope.IsDisposed) return false;
        ThrowableWeaponDefinitionSO retained = await scope.LoadAsync<ThrowableWeaponDefinitionSO>(resourceId);
        if (!this || !retained || scope != _resources) return false;
        if (!CanReceiveThrowable(resourceId, retained.Category, GetCarryCount(retained)))
        {
            scope.Release<ThrowableWeaponDefinitionSO>(resourceId);
            return false;
        }

        bool tactical = retained.Category == ThrowableCategory.Tactical;
        var ids = tactical ? _tacticalThrowableResourceIds : _damageThrowableResourceIds;
        var definitions = tactical ? _tacticalThrowables : _damageThrowables;
        var counts = tactical ? _tacticalCounts : _damageCounts;
        int index = ids.IndexOf(resourceId);
        if (index >= 0)
        {
            scope.Release<ThrowableWeaponDefinitionSO>(resourceId);
            counts[index]++;
            InventoryChanged?.Invoke();
            return true;
        }
        ids.Add(resourceId);
        definitions.Add(retained);
        counts.Add(1);
        if (tactical) _tacticalThrowable = definitions[0];
        else _damageThrowable = definitions[0];
        InventoryChanged?.Invoke();
        return true;
    }

    public async Task<bool> ReplaceThrowableAsync(
        string incomingResourceId,
        ThrowableWeaponDefinitionSO definition,
        string replacedResourceId)
    {
        if (!_isPrepared || !definition || definition.CarryCount <= 0 ||
            string.IsNullOrWhiteSpace(incomingResourceId) ||
            string.IsNullOrWhiteSpace(replacedResourceId)) return false;
        ResourceScope scope = _resources;
        if (scope == null || scope.IsDisposed) return false;
        ThrowableWeaponDefinitionSO retained = await scope.LoadAsync<ThrowableWeaponDefinitionSO>(incomingResourceId);
        if (!this || !retained || scope != _resources || retained.Category != definition.Category)
        {
            if (retained && scope == _resources) scope.Release<ThrowableWeaponDefinitionSO>(incomingResourceId);
            return false;
        }

        bool tactical = retained.Category == ThrowableCategory.Tactical;
        var ids = tactical ? _tacticalThrowableResourceIds : _damageThrowableResourceIds;
        var definitions = tactical ? _tacticalThrowables : _damageThrowables;
        var counts = tactical ? _tacticalCounts : _damageCounts;
        int replacedIndex = ids.IndexOf(replacedResourceId);
        if (replacedIndex < 0 || replacedIndex >= definitions.Count || replacedIndex >= counts.Count)
        {
            scope.Release<ThrowableWeaponDefinitionSO>(incomingResourceId);
            return false;
        }

        ids.RemoveAt(replacedIndex);
        definitions.RemoveAt(replacedIndex);
        counts.RemoveAt(replacedIndex);
        if (!string.Equals(replacedResourceId, incomingResourceId, StringComparison.Ordinal))
            scope.Release<ThrowableWeaponDefinitionSO>(replacedResourceId);
        int incomingIndex = ids.IndexOf(incomingResourceId);
        if (incomingIndex >= 0)
        {
            counts[incomingIndex] = 1;
        }
        else
        {
            ids.Add(incomingResourceId);
            definitions.Add(retained);
            counts.Add(1);
        }
        if (string.Equals(replacedResourceId, incomingResourceId, StringComparison.Ordinal))
            scope.Release<ThrowableWeaponDefinitionSO>(incomingResourceId);
        if (tactical)
        {
            _tacticalThrowable = _tacticalThrowables.Count > 0 ? _tacticalThrowables[0] : null;
            _tacticalThrowableResourceId = _tacticalThrowableResourceIds.Count > 0
                ? _tacticalThrowableResourceIds[0] : string.Empty;
        }
        else
        {
            _damageThrowable = _damageThrowables.Count > 0 ? _damageThrowables[0] : null;
            _damageThrowableResourceId = _damageThrowableResourceIds.Count > 0
                ? _damageThrowableResourceIds[0] : string.Empty;
        }
        InventoryChanged?.Invoke();
        return true;
    }

    public Task<bool> ConfigureLoadoutAsync(IEnumerable<string> tacticalResourceIds, IEnumerable<string> damageResourceIds)
    {
        return ConfigureLoadoutAsync(tacticalResourceIds, damageResourceIds, null);
    }

    private async Task<bool> ConfigureLoadoutAsync(
        IEnumerable<string> tacticalResourceIds, IEnumerable<string> damageResourceIds, ThrowableInventoryState state)
    {
        if (_isThrowing) CancelThrow();
        _tacticalThrowableResourceIds = CopyIds(tacticalResourceIds);
        _damageThrowableResourceIds = CopyIds(damageResourceIds);
        _tacticalThrowableResourceId = _tacticalThrowableResourceIds.Count > 0 ? _tacticalThrowableResourceIds[0] : string.Empty;
        _damageThrowableResourceId = _damageThrowableResourceIds.Count > 0 ? _damageThrowableResourceIds[0] : string.Empty;
        _resources?.Dispose();
        _resources = null;
        _isPrepared = false;
        Prepare(state);
        Task preparation = _preparationTask;
        await preparation;
        return this && _isPrepared && preparation == _preparationTask;
    }

    private void Prepare(ThrowableInventoryState state = null)
    {
        _resourceMgr = ResourceMgr.instance;
        if (!_resourceMgr)
        {
            Debug.LogError($"{name} 找不到资源管理器。", this);
            return;
        }
        _resources = new ResourceScope(_resourceMgr);
        _preparationTask = PrepareThrowablesAsync(_resources, ++_version, state);
    }

    private async Task PrepareThrowablesAsync(ResourceScope scope, int version, ThrowableInventoryState state)
    {
        try
        {
            _tacticalThrowables.Clear();
            _damageThrowables.Clear();
            _tacticalCounts.Clear();
            _damageCounts.Clear();
            System.Collections.Generic.List<string> tacticalIds = GetConfiguredIds(_tacticalThrowableResourceIds, _tacticalThrowableResourceId);
            System.Collections.Generic.List<string> damageIds = GetConfiguredIds(_damageThrowableResourceIds, _damageThrowableResourceId);
            var loadedTacticalIds = new System.Collections.Generic.List<string>();
            var loadedDamageIds = new System.Collections.Generic.List<string>();
            for (int index = 0; index < tacticalIds.Count; index++)
            {
                ThrowableWeaponDefinitionSO definition = await scope.LoadAsync<ThrowableWeaponDefinitionSO>(tacticalIds[index]);
                if (!this || version != _version || scope.IsDisposed) return;
                if (definition && definition.Category == ThrowableCategory.Tactical && !loadedTacticalIds.Contains(tacticalIds[index]))
                {
                    loadedTacticalIds.Add(tacticalIds[index]);
                    _tacticalThrowables.Add(definition);
                    _tacticalCounts.Add(GetInitialCount(definition, state?.TacticalCounts, index));
                }
            }
            for (int index = 0; index < damageIds.Count; index++)
            {
                ThrowableWeaponDefinitionSO definition = await scope.LoadAsync<ThrowableWeaponDefinitionSO>(damageIds[index]);
                if (!this || version != _version || scope.IsDisposed) return;
                if (definition && definition.Category == ThrowableCategory.Damage && !loadedDamageIds.Contains(damageIds[index]))
                {
                    loadedDamageIds.Add(damageIds[index]);
                    _damageThrowables.Add(definition);
                    _damageCounts.Add(GetInitialCount(definition, state?.DamageCounts, index));
                }
            }
            _tacticalThrowableResourceIds = loadedTacticalIds;
            _damageThrowableResourceIds = loadedDamageIds;
            _tacticalThrowable = _tacticalThrowables.Count > 0 ? _tacticalThrowables[0] : null;
            _damageThrowable = _damageThrowables.Count > 0 ? _damageThrowables[0] : null;
            _animation = await scope.LoadAsync<ThrowableAnimationSO>(_animationResourceId);
            if (!this || version != _version || scope.IsDisposed || !_animation)
            {
                return;
            }
            _clip = await scope.LoadAsync<AnimationClip>(_animation.FirstPersonClipResourceId);
            _rigPrefab = await scope.LoadAsync<GameObject>(_animation.FirstPersonRigResourceId);
            if (!this || version != _version || scope.IsDisposed)
            {
                return;
            }
            try
            {
                _trajectoryMaterial = await scope.LoadAsync<Material>(TrajectoryMaterialResourceId);
            }
            catch (System.Exception exception)
            {
                if (this && version == _version)
                {
                    Debug.LogWarning($"{name} 无法加载投掷轨迹材质：{exception.Message}", this);
                }
            }
            if (!this || version != _version || scope.IsDisposed)
            {
                return;
            }
            if (_trajectoryPreview && _trajectoryMaterial)
            {
                _trajectoryMaterial.color = new Color(1f, 0.02f, 0.02f, 0.72f);
                _trajectoryPreview.sharedMaterial = _trajectoryMaterial;
            }
            _isPrepared = _clip && _rigPrefab;

            if (!_isPrepared)
            {
                Debug.LogError($"{name} 的投掷物或动画配置不完整。", this);
                return;
            }
            if (_pendingNetworkTacticalCounts != null || _pendingNetworkDamageCounts != null)
            {
                int[] tacticalCounts = _pendingNetworkTacticalCounts;
                int[] damageCounts = _pendingNetworkDamageCounts;
                _pendingNetworkTacticalCounts = null;
                _pendingNetworkDamageCounts = null;
                SetCounts(_tacticalThrowables, _tacticalCounts, tacticalCounts);
                SetCounts(_damageThrowables, _damageCounts, damageCounts);
            }
            InventoryChanged?.Invoke();
            GJInputAction pending = _pendingThrow;
            _pendingThrow = default;
            if (IsThrowAction(pending))
            {
                BeginThrow(pending);
            }
        }
        catch (System.Exception exception)
        {
            if (this && version == _version)
            {
                Debug.LogException(exception, this);
            }
        }
    }

    private bool UsesAutomaticUpdates
    {
        get
        {
            GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
            return simulation == null || simulation.UsesLegacyTiming;
        }
    }

    private async Task<GameObject> PrepareProjectileAsync(ResourceMgr manager, ThrowableWeaponDefinitionSO definition)
    {
        Task<GameObject> load = manager.InstantiateAsync(definition.ProjectilePrefabResourceId,
            GameplaySimulation.GetPreparationRoot(this));
        GameObject projectile = UsesAutomaticUpdates ? await load :
            await GameplaySimulation.AwaitAsync(this, load, "throwable.prepare", abandoned =>
            {
                if (manager && abandoned) manager.ReleaseInstance(abandoned);
            });
        if (projectile && this)
        {
            projectile.SetActive(false);
            projectile.transform.SetParent(null, false);
            GameplaySimulation.RegisterSpawn(this, projectile, "throwable");
        }
        return projectile;
    }

    private async Task BeginThrowAsync(int version)
    {
        GameObject projectile = null;
        try
        {
            ResourceMgr manager = _resourceMgr;
            projectile = await PrepareProjectileAsync(manager, _activeDefinition);
            if (!this || version != _version || !isActiveAndEnabled || !_isThrowing ||
                _life && _life.IsDead)
            {
                if (projectile && manager)
                {
                    manager.ReleaseInstance(projectile);
                }
                return;
            }
            _projectile = projectile;
            _elapsed = 0f;
            if (!_presentation.Begin(_animation, _clip, _rigPrefab, _activeDefinition, projectile))
            {
                CancelThrow();
            }
        }
        catch (OperationCanceledException)
        {
            if (this && version == _version) CancelThrow();
        }
        catch (System.Exception exception)
        {
            if (this && version == _version)
            {
                Debug.LogException(exception, this);
                CancelThrow();
            }
            else if (projectile && _resourceMgr)
            {
                _resourceMgr.ReleaseInstance(projectile);
            }
        }
    }

    private void ReleaseProjectile()
    {
        if (!_projectile || !_projectile.TryGetComponent(out ThrowableEffectBase effect))
        {
            CancelThrow();
            return;
        }
        Pose pose = _presentation.GetReleasePose();
        if (!IsFinite(pose.position) || !IsFinite(pose.rotation))
        {
            Debug.LogWarning("投掷物释放姿态无效，已取消本次投掷。", this);
            CancelThrow();
            return;
        }
        _projectile.transform.SetPositionAndRotation(pose.position, pose.rotation);
        float modelScale = _activeDefinition ? _activeDefinition.ModelScale : 1f;
        if (!IsFinite(modelScale) || modelScale <= 0.0001f)
        {
            modelScale = 1f;
        }
        _projectile.transform.localScale = Vector3.one * modelScale;
        _projectile.SetActive(true);
        Vector3 throwVelocity = GetThrowVelocity();
        effect.Launch(_activeDefinition, _playerInfo, throwVelocity);
        ProjectileLaunched?.Invoke(_activeDefinition, pose.position, throwVelocity);
        _projectile = null;
        _presentation.MarkReleased();
        HideTrajectoryPreview();
        ConsumeActiveThrowable();
    }

    private const float MaximumThrowSpeed = 60f;

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static bool IsFinite(Vector3 value)
    {
        return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }

    private static bool IsFinite(Quaternion value)
    {
        return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z) && IsFinite(value.w);
    }

    private Camera GetAimCamera()
    {
        if (_aimCamera)
        {
            return _aimCamera;
        }
        if (_viewEndpoint && _viewEndpoint.ViewCamera)
        {
            return _viewEndpoint.ViewCamera;
        }
        return GameplaySimulation.IsReplay(this) ? null : PlayerViewEndpoint.ActiveViewCamera;
    }
    private float GetHoldElapsedLimit(bool firstPersonView)
    {
        PlayerDataSO playerData = _moveCtrl ? _moveCtrl.PlayerData : null;
        float animationTime = DefaultThrowableHoldTime;
        if (playerData)
        {
            animationTime = firstPersonView
                ? playerData.FirstPersonThrowableHoldTime
                : playerData.ThirdPersonThrowableHoldTime;
        }
        return _animation.HolsterDuration + Mathf.Clamp(animationTime, 0f, _animation.Duration);
    }

    private Vector3 GetThrowVelocity()
    {
        Camera aimCamera = GetAimCamera();
        Transform aim = aimCamera ? aimCamera.transform : transform;
        Vector3 forward = _cameraCtrl && _controlAuthority && !_controlAuthority.IsLocallyControlled
            ? _cameraCtrl.GetLookDirection() : aim.forward;
        return GetThrowVelocity(forward);
    }

    private Vector3 GetThrowVelocity(Vector3 forward)
    {
        Vector3 up = Quaternion.LookRotation(forward, Vector3.up) * Vector3.up;
        float radians = _animation.ThrowPitch * Mathf.Deg2Rad;
        Vector3 throwDirection = forward * Mathf.Cos(radians) + up * Mathf.Sin(radians);
        float throwSpeed = _moveCtrl && _moveCtrl.PlayerData
            ? _moveCtrl.PlayerData.ThrowForce
            : _animation.ThrowSpeed;
        Vector3 inheritedVelocity = _moveCtrl ? _moveCtrl.WorldVelocity : Vector3.zero;
        Vector3 velocity = throwDirection.normalized * throwSpeed + inheritedVelocity;
        if (!IsFinite(velocity))
        {
            velocity = IsFinite(forward) ? forward * Mathf.Max(0f, throwSpeed) : Vector3.zero;
        }
        if (velocity.sqrMagnitude > MaximumThrowSpeed * MaximumThrowSpeed)
        {
            velocity = velocity.normalized * MaximumThrowSpeed;
        }
        return velocity;
    }

    private void CreateTrajectoryPreview()
    {
        GameObject trajectoryObject = new GameObject("投掷轨迹预览");
        _trajectoryPreview = trajectoryObject.AddComponent<LineRenderer>();
        _trajectoryPreview.useWorldSpace = true;
        _trajectoryPreview.alignment = LineAlignment.View;
        _trajectoryPreview.positionCount = 0;
        _trajectoryPreview.numCapVertices = 4;
        _trajectoryPreview.numCornerVertices = 2;
        _trajectoryPreview.shadowCastingMode = ShadowCastingMode.Off;
        _trajectoryPreview.receiveShadows = false;
        _trajectoryPreview.enabled = false;

        _trajectoryPreview.startColor = new Color(1f, 0f, 0f, 0.82f);
        _trajectoryPreview.endColor = new Color(1f, 0f, 0f, 0.52f);
        _trajectoryPreview.widthMultiplier = 0.035f;
    }

    private void UpdateTrajectoryPreview()
    {
        bool isLocalView = !_controlAuthority || _controlAuthority.IsLocallyControlled;
        Camera aimCamera = GetAimCamera();

        if (!isLocalView || !_trajectoryPreview || !_trajectoryMaterial || !aimCamera ||
            !_presentation.IsActive)
        {
            HideTrajectoryPreview();
            return;
        }

        int previewLayer = IsThirdPersonView ? ThirdPersonLayer : FirstPersonLayer;
        if (_trajectoryPreview.gameObject.layer != previewLayer)
        {
            _trajectoryPreview.gameObject.layer = previewLayer;
        }

        float releaseAt = _animation.HolsterDuration + _animation.ReleaseTime;
        Vector3 position = _presentation.GetReleasePoseAt(releaseAt).position;
        int pointCount = SimulateTrajectory(position, GetThrowVelocity());
        _trajectoryPreview.positionCount = pointCount;
        for (int index = 0; index < pointCount; index++)
        {
            _trajectoryPreview.SetPosition(index, _trajectoryPoints[index]);
        }
        float projectileWidth = _activeDefinition.ModelScale * 0.1f;
        _trajectoryPreview.widthMultiplier = Mathf.Clamp(projectileWidth, 0.025f, 0.09f);
        _trajectoryPreview.enabled = pointCount > 1;
    }

    public bool TryPredictHeldThrow(Vector3 aimDirection, out Vector3 endpoint, out float effectRadius)
    {
        endpoint = default;
        effectRadius = 0f;
        if (!CanPredictHeldThrow || aimDirection.sqrMagnitude < 0.001f) return false;
        float releaseAt = _animation.HolsterDuration + _animation.ReleaseTime;
        Vector3 position = _presentation.GetReleasePoseAt(releaseAt).position;
        int pointCount = SimulateTrajectory(position, GetThrowVelocity(aimDirection.normalized));
        endpoint = _trajectoryPoints[pointCount - 1];
        effectRadius = _activeDefinition.EffectRadius;
        return pointCount > 1;
    }

    private int SimulateTrajectory(Vector3 position, Vector3 velocity)
    {
        Rigidbody projectileBody = _projectile ? _projectile.GetComponent<Rigidbody>() : null;
        float damping = projectileBody ? Mathf.Max(0f, projectileBody.linearDamping) : 0f;
        float projectileMass = projectileBody ? projectileBody.mass : 0.35f;
        float angularDamping = projectileBody ? Mathf.Max(0f, projectileBody.angularDamping) : 0f;
        Vector3 angularVelocity = Vector3.zero;

        float projectileRadius = GetPreviewRadius();
        ImpactGrenadeDefinitionSO impactDefinition = _activeDefinition as ImpactGrenadeDefinitionSO;
        float fuseDuration = impactDefinition
            ? impactDefinition.MaximumAirFuse
            : _activeDefinition.FuseDuration;
        fuseDuration = Mathf.Max(0.01f, fuseDuration);
        float simulatedDuration = 0f;
        int pointCount = 1;
        _trajectoryPoints[0] = position;

        GameplaySimulationPhysics.BeginBatch();
        try
        {
            for (int index = 0; index < PreviewSegmentCount && simulatedDuration < fuseDuration; index++)
            {
            float step = Mathf.Min(PreviewStepDuration, fuseDuration - simulatedDuration);
            simulatedDuration += step;
            Vector3 nextVelocity = (velocity + Physics.gravity * step) / (1f + damping * step);
            Vector3 next = position + nextVelocity * step;
            Vector3 segment = next - position;
            float distance = segment.magnitude;
            if (distance > 0.0001f && TryFindPreviewHit(position, segment / distance, distance,
                projectileRadius, out RaycastHit hit))
            {
                float collisionFraction = Mathf.Clamp01(hit.distance / distance);
                Vector3 hitCenter = position + segment / distance * hit.distance;
                _trajectoryPoints[pointCount++] = hitCenter;
                if (StopsOnContact())
                {
                    break;
                }

                simulatedDuration -= step * (1f - collisionFraction);
                Vector3 impactVelocity = velocity + Physics.gravity * (step * collisionFraction);
                Vector3 contactOffset = hit.point - hitCenter;
                ThrowableEffectBase.CalculateBounceResponse(impactVelocity, angularVelocity, hit.normal,
                    contactOffset, projectileMass, projectileRadius, _activeDefinition.Elasticity,
                    ThrowableEffectBase.BounceFriction, Physics.bounceThreshold,
                    out velocity, out angularVelocity);
                position = hitCenter + hit.normal * PreviewSurfaceClearance;
                if (hit.normal.y > 0.35f && velocity.sqrMagnitude <= PreviewStopSpeed * PreviewStopSpeed)
                {
                    break;
                }
                continue;
            }

            _trajectoryPoints[pointCount++] = next;
            position = next;
            velocity = nextVelocity;
            angularVelocity /= 1f + angularDamping * step;
        }
        }
        finally
        {
            GameplaySimulationPhysics.EndBatch();
        }

        return pointCount;
    }

    private float GetPreviewRadius()
    {
        if (!_projectile || !_activeDefinition)
        {
            return 0f;
        }

        SphereCollider sphereCollider = _projectile.GetComponent<SphereCollider>();
        if (!sphereCollider)
        {
            return 0f;
        }

        Vector3 rootScale = _projectile.transform.lossyScale;
        Vector3 colliderScale = sphereCollider.transform.lossyScale;
        float rootScaleMaximum = Mathf.Max(Mathf.Abs(rootScale.x), Mathf.Abs(rootScale.y), Mathf.Abs(rootScale.z));
        float colliderScaleMaximum = Mathf.Max(Mathf.Abs(colliderScale.x), Mathf.Abs(colliderScale.y), Mathf.Abs(colliderScale.z));
        float relativeScale = rootScaleMaximum > 0.0001f
            ? colliderScaleMaximum / rootScaleMaximum
            : colliderScaleMaximum;
        return sphereCollider.radius * relativeScale * _activeDefinition.ModelScale;
    }

    private bool StopsOnContact()
    {
        return _activeDefinition is ImpactGrenadeDefinitionSO ||
            _activeDefinition is IncendiaryBottleDefinitionSO;
    }

    private bool TryFindPreviewHit(Vector3 origin, Vector3 direction, float distance,
        float projectileRadius, out RaycastHit nearestHit)
    {
        int hitCount = projectileRadius > 0.0001f
            ? GameplaySimulationPhysics.SphereCastNonAlloc(this, origin, projectileRadius, direction, _trajectoryHits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            : GameplaySimulationPhysics.RaycastNonAlloc(this, origin, direction, _trajectoryHits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        nearestHit = default;
        float nearestDistance = float.PositiveInfinity;
        Transform playerRoot = _playerInfo ? _playerInfo.transform : transform;
        for (int index = 0; index < hitCount; index++)
        {
            RaycastHit hit = _trajectoryHits[index];
            if (!hit.collider || hit.transform == transform || hit.transform.IsChildOf(transform) ||
                hit.transform == playerRoot || hit.transform.IsChildOf(playerRoot) ||
                hit.distance >= nearestDistance)
            {
                continue;
            }
            if (_playerInfo && hit.collider.GetComponentInParent<PlayerInfo>() == _playerInfo)
            {
                continue;
            }
            nearestHit = hit;
            nearestDistance = hit.distance;
        }
        return nearestHit.collider;
    }

    private void HideTrajectoryPreview()
    {
        if (_trajectoryPreview)
        {
            _trajectoryPreview.enabled = false;
            _trajectoryPreview.positionCount = 0;
        }
    }

    private bool HasCategoryCount(GJInputAction action)
    {
        return action == GJInputAction.ThrowTactical
            ? FindAvailableIndex(_tacticalCounts) >= 0
            : FindAvailableIndex(_damageCounts) >= 0;
    }

    private bool TrySelectThrowable(GJInputAction action,
        out ThrowableWeaponDefinitionSO definition)
    {
        bool tactical = action == GJInputAction.ThrowTactical;
        System.Collections.Generic.List<ThrowableWeaponDefinitionSO> definitions = tactical ? _tacticalThrowables : _damageThrowables;
        System.Collections.Generic.List<int> counts = tactical ? _tacticalCounts : _damageCounts;
        int index = FindAvailableIndex(counts);
        definition = index >= 0 && index < definitions.Count ? definitions[index] : null;
        _activeThrowableIndex = index;
        return definition;
    }

    private static System.Collections.Generic.List<string> CopyIds(System.Collections.Generic.IEnumerable<string> source)
    {
        System.Collections.Generic.List<string> ids = new System.Collections.Generic.List<string>();
        if (source != null) foreach (string id in source) if (!string.IsNullOrWhiteSpace(id)) ids.Add(id);
        return ids;
    }

    private static System.Collections.Generic.List<string> GetConfiguredIds(
        System.Collections.Generic.List<string> configured, string fallback)
    {
        if (configured != null && configured.Count > 0) return new System.Collections.Generic.List<string>(configured);
        return string.IsNullOrWhiteSpace(fallback)
            ? new System.Collections.Generic.List<string>()
            : new System.Collections.Generic.List<string> { fallback };
    }

    private static int FindAvailableIndex(System.Collections.Generic.List<int> counts)
    {
        for (int index = 0; index < counts.Count; index++) if (counts[index] > 0) return index;
        return -1;
    }

    private static int SumCounts(List<int> counts)
    {
        int total = 0;
        for (int index = 0; index < counts.Count; index++) total += Mathf.Max(0, counts[index]);
        return total;
    }

    private static int GetCarryCount(ThrowableWeaponDefinitionSO definition)
    {
        return definition ? Mathf.Max(0, definition.CarryCount) : 0;
    }

    private int GetThrowableTypeLimit()
    {
        return TryGetComponent<BombEconomyPlayerCtrl>(out _)
            ? PlayerLoadoutProfile.MaximumBombThrowableSelection : 1;
    }

    private static bool IsThrowAction(GJInputAction action)
    {
        return action == GJInputAction.ThrowTactical || action == GJInputAction.ThrowDamage;
    }

    private void DropThrowableOnDeath()
    {
        _throwInputHeld = false;
        _pendingThrow = default;
        HideTrajectoryPreview();
        if (_remoteDriven)
        {
            FinishThrow(false, true);
            return;
        }
        if (!_isThrowing)
        {
            return;
        }

        ThrowableWeaponDefinitionSO definition = _activeDefinition;
        if (definition && !_presentation.HasReleased)
        {
            Vector3 dropPosition = transform.position + Vector3.up * 0.8f;
            GameObject projectile = _projectile;
            _projectile = null;
            if (projectile)
            {
                LaunchDeathDroppedProjectile(projectile, definition, dropPosition, _playerInfo);
            }
            else if (_resourceMgr)
            {
                _ = SpawnDeathDroppedProjectileAsync(definition, dropPosition, _playerInfo, _resourceMgr);
            }
            ConsumeActiveThrowable();
        }

        FinishThrow();
    }

    private async Task SpawnDeathDroppedProjectileAsync(
        ThrowableWeaponDefinitionSO definition,
        Vector3 position,
        PlayerInfo instigator,
        ResourceMgr manager)
    {
        try
        {
            GameObject projectile = await PrepareProjectileAsync(manager, definition);
            if (this && projectile)
            {
                LaunchDeathDroppedProjectile(projectile, definition, position, instigator);
            }
            else if (manager && projectile)
            {
                manager.ReleaseInstance(projectile);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception, this);
        }
    }

    private void LaunchDeathDroppedProjectile(
        GameObject projectile,
        ThrowableWeaponDefinitionSO definition,
        Vector3 position,
        PlayerInfo instigator)
    {
        if (!projectile.TryGetComponent(out ThrowableEffectBase effect))
        {
            _resourceMgr?.ReleaseInstance(projectile);
            return;
        }

        projectile.transform.SetPositionAndRotation(position, Quaternion.identity);
        projectile.transform.localScale = Vector3.one * definition.ModelScale;
        projectile.SetActive(true);
        effect.Launch(definition, instigator, Vector3.zero);
    }

    private void ConsumeActiveThrowable()
    {
        var counts = _activeAction == GJInputAction.ThrowTactical ? _tacticalCounts : _damageCounts;
        if (_activeThrowableIndex < 0 || _activeThrowableIndex >= counts.Count || counts[_activeThrowableIndex] <= 0) return;
        counts[_activeThrowableIndex]--;
        InventoryChanged?.Invoke();
    }

    public bool TryCancelThrowAndRestoreWeapon()
    {
        if (!_isThrowing || !_presentation || _presentation.HasReleased)
        {
            return false;
        }

        CancelThrow(true);
        return true;
    }
    private void CancelThrow(bool restoreWeapon = false)
    {
        _throwInputHeld = false;
        HideTrajectoryPreview();
        if (_projectile && _resourceMgr)
        {
            _resourceMgr.ReleaseInstance(_projectile);
        }
        _projectile = null;
        FinishThrow(false, true);
        if (restoreWeapon && _inventory && !_inventory.IsSwitching)
        {
            _inventory.TryEquipPrimaryOrSidearm();
        }
    }

    private void FinishThrow(bool playEquip = false, bool canceled = false)
    {
        _throwInputHeld = false;
        HideTrajectoryPreview();
        if (!_isThrowing)
        {
            return;
        }
        _version++;
        _isThrowing = false;
        if (canceled && !_remoteDriven && !GameplaySimulation.IsReplay(this))
        {
            NetRoomFxTransport.Publish(NetRoomFxKind.ThrowCancel, this,
                transform.position, transform.forward);
        }
        _presentation.Finish();
        if (_remoteDriven)
        {
            if (_projectile && _resourceMgr)
            {
                _resourceMgr.ReleaseInstance(_projectile);
            }
            _projectile = null;
        }
        else
        {
            if (playEquip && _weaponAction && !_weaponAction.IsBusy)
            {
                _weaponAction.TryStartAction(WeaponActionType.Equip);
            }
            _action.EndThrowableAction();
        }
        _activeDefinition = null;
    }
}



