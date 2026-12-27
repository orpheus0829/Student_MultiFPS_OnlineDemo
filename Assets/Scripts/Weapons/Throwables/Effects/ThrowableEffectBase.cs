using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public abstract class ThrowableEffectBase : MonoBehaviour, IThrowableEffect
{
    private const string WarningArrowResourceId = "ui.throwable.direction.arrow";
    private const float WarningIconRefreshInterval = 0.033f;
    private static readonly List<ThrowableEffectBase> ActiveEffects =
        new List<ThrowableEffectBase>();
    public static IReadOnlyList<ThrowableEffectBase> ActiveWarnings { get { return ActiveEffects; } }
    [SerializeField] private Rigidbody _rigidbody;
    [SerializeField] private Collider[] _colliders;
    private PhysicsMaterial[] _runtimeElasticMaterials;
    [SerializeField, Min(0f), InspectorName("投掷者警示图标显示距离（米）")]
    private float _ownerWarningIconMinimumDistance = 2f;

    protected ThrowableWeaponDefinitionSO Definition { get { return _definition; } }
    protected PlayerInfo Instigator { get { return _instigator; } }
    public Sprite WarningIconSprite { get { return _warningIconRenderer ? _warningIconRenderer.sprite : null; } }
    public Sprite WarningArrowSprite { get { return _warningArrowRenderer ? _warningArrowRenderer.sprite : null; } }
    public Vector3 WarningIconPosition { get { return _warningIconObject ? _warningIconObject.transform.position : transform.position; } }

    public bool IsWarningVisibleFrom(Camera camera)
    {
        if (!camera || !isActiveAndEnabled || _hasDetonated || !_warningIconRenderer ||
            !_warningIconRenderer.sprite) return false;
        Vector3 offset = _warningIconObject.transform.position - camera.transform.position;
        float distance = offset.magnitude;
        return distance > 0.01f && !IsWarningIconOccluded(camera, offset / distance, distance);
    }
    private ThrowableWeaponDefinitionSO _definition;
    private PlayerInfo _instigator;
    private bool _hasDetonated;
    private float _detonateAt;
    private GameObject _warningIconObject;
    private SpriteRenderer _warningIconRenderer;
    private GameObject _warningArrowObject;
    private SpriteRenderer _warningArrowRenderer;
    private ResourceScope _warningResources;
    private readonly RaycastHit[] _warningVisibilityHits = new RaycastHit[16];
    private Collider[] _effectOverlapColliders = new Collider[256];
    private readonly List<CharacterHealth> _effectTargets = new List<CharacterHealth>(16);
    private readonly HashSet<CharacterHealth> _effectTargetSet = new HashSet<CharacterHealth>();
    private bool _warningPositionInitialized;
    private float _nextWarningIconRefreshTime;
    private float _nextThrowableObservationTime;
    public const float BounceFriction = 0.6f;

    private const float TrackInterval = 0.05f;
    private const float RemoteFuseGrace = 0.5f;
    private const float RemoteSmoothRate = 20f;
    private const float RemoteSnapDistance = 5f;
    private const string LobbySceneName = "Lobby";
    private static readonly Dictionary<string, ThrowableEffectBase> RemoteEffects =
        new Dictionary<string, ThrowableEffectBase>();
    private static readonly HashSet<string> PendingRemoteIds = new HashSet<string>();
    private static readonly Dictionary<string, RemoteThrowableState> PendingRemoteStates =
        new Dictionary<string, RemoteThrowableState>();
    private static readonly HashSet<string> FinishedRemoteIds = new HashSet<string>();
    private static int _nextNetworkId;

    private struct RemoteThrowableState
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public Quaternion Rotation;
        public Vector3 AngularVelocity;
        public string WeaponId;
        public float Fuse;
        public float Scale;
        public bool Detonated;

        public RemoteThrowableState(
            Vector3 position, Vector3 velocity, Quaternion rotation,
            Vector3 angularVelocity, string weaponId, float fuse, float scale, bool detonated)
        {
            Position = position;
            Velocity = velocity;
            Rotation = rotation;
            AngularVelocity = angularVelocity;
            WeaponId = weaponId;
            Fuse = fuse;
            Scale = scale;
            Detonated = detonated;
        }
    }

    private bool _visualOnly;
    private bool _remoteDriven;
    private int _networkId;
    private string _remoteOwnerId = string.Empty;
    private float _nextTrackTime;
    private Vector3 _remoteTargetPosition;
    private Vector3 _remoteVelocity;
    private Quaternion _remoteTargetRotation = Quaternion.identity;
    private Vector3 _remoteAngularVelocity;
    private float _remoteTargetTime;

    public bool IsRemoteDriven { get { return _remoteDriven; } }
    public bool IsVisualOnly { get { return _visualOnly; } }
    public int NetworkId { get { return _networkId; } }

    private void Awake()
    {
        if (!_rigidbody)
        {
            TryGetComponent(out _rigidbody);
        }
        if (_colliders == null || _colliders.Length == 0)
        {
            _colliders = GetComponentsInChildren<Collider>(true);
        }
    }

    protected virtual void OnEnable()
    {
        if (!ActiveEffects.Contains(this)) ActiveEffects.Add(this);
    }

    protected virtual void OnDisable()
    {
        ActiveEffects.Remove(this);
        SetWarningIconVisible(false);
    }

    public static bool HasActiveEffects(Scene scene)
    {
        for (int i = 0; i < ActiveEffects.Count; i++)
        {
            ThrowableEffectBase effect = ActiveEffects[i];
            if (effect && effect._definition && GameplaySimulation.GetScene(effect) == scene) return true;
        }
        return false;
    }

    public void DetonateFromImpact()
    {
        DetonateNow();
    }

    public static void ApplyAreaImpact(Vector3 origin, float radius, Transform source)
    {
        ThrowableEffectBase[] snapshot = ActiveEffects.ToArray();
        for (int index = snapshot.Length - 1; index >= 0; index--)
        {
            ThrowableEffectBase effect = snapshot[index];
            if (!effect || !effect.isActiveAndEnabled || effect._hasDetonated ||
                !effect._definition || effect._remoteDriven) continue;
            if (source ? !GameplaySimulation.SameWorld(effect, source) : GameplaySimulation.IsReplay(effect)) continue;
            Vector3 offset = effect.transform.position - origin;
            float distance = offset.magnitude;
            if (distance > radius || !HasClearImpactPath(
                origin, effect.transform.position, effect.transform, source))
                continue;
            effect.DetonateFromImpact();
        }
    }

    protected virtual void Update()
    {
        if (_remoteDriven)
        {
            if (_definition && !_hasDetonated && GameplaySimulation.Time(this) >= _detonateAt) DetonateNow();
            return;
        }
        if (_definition && !_hasDetonated && GameplaySimulation.Time(this) >= _detonateAt) DetonateNow();
        if (!_hasDetonated && _networkId > 0 && IsNetworkPublisher() && Time.time >= _nextTrackTime)
        {
            _nextTrackTime = Time.time + TrackInterval;
            PublishThrowableState(0);
        }
    }

    protected virtual void LateUpdate()
    {
        if (_remoteDriven)
        {
            UpdateRemotePosition();
        }
        if (Time.unscaledTime >= _nextWarningIconRefreshTime)
        {
            _nextWarningIconRefreshTime = Time.unscaledTime + WarningIconRefreshInterval;
            RefreshWarningIcon();
        }
        if (!_remoteDriven && !_hasDetonated && Definition && _rigidbody && !_rigidbody.isKinematic && !GameplaySimulation.IsReplay(this) &&
            _rigidbody.linearVelocity.sqrMagnitude > 0.01f && Time.time >= _nextThrowableObservationTime)
        {
            AIThrowableBus.Emit(transform.position, Definition.EffectType, transform);
            _nextThrowableObservationTime = Time.time + 0.08f;
        }
    }

    protected virtual void OnDestroy()
    {
        if (_networkId > 0)
        {
            string remoteKey = MakeRemoteKey(_remoteOwnerId, _networkId);
            if (RemoteEffects.TryGetValue(remoteKey, out ThrowableEffectBase remote) && remote == this)
            {
                RemoteEffects.Remove(remoteKey);
            }
            if (PendingRemoteStates.ContainsKey(remoteKey) && _remoteDriven)
            {
                PendingRemoteStates.Remove(remoteKey);
            }
        }
        SetWarningIconVisible(false);
        _warningResources?.Dispose();
        _warningResources = null;
        if (_runtimeElasticMaterials != null)
        {
            for (int index = 0; index < _runtimeElasticMaterials.Length; index++)
            {
                if (_runtimeElasticMaterials[index])
                {
                    Destroy(_runtimeElasticMaterials[index]);
                    _runtimeElasticMaterials[index] = null;
                }
            }
        }
        DestroyWarningIcon();
    }

    private async void LoadWarningIconAsync(string resourceId)
    {
        ResourceMgr manager = ResourceMgr.instance;
        if (!manager || string.IsNullOrWhiteSpace(resourceId))
        {
            return;
        }

        _warningResources?.Dispose();
        _warningResources = new ResourceScope(manager);
        ResourceScope scope = _warningResources;
        try
        {
            Sprite sprite = await scope.LoadAsync<Sprite>(resourceId);
            if (!this || scope.IsDisposed || !sprite || _hasDetonated || !isActiveAndEnabled)
            {
                return;
            }

            if (!_warningIconObject)
            {
                _warningIconObject = new GameObject("投掷物警示图标");
                _warningIconObject.transform.localScale = Vector3.one * 0.1f;
                _warningIconRenderer = _warningIconObject.AddComponent<SpriteRenderer>();
                _warningIconRenderer.sortingOrder = 20;
                ThrowableEffectLifetime.Attach(_warningIconObject,
                    _definition ? Mathf.Max(1f, _definition.FuseDuration + 0.5f) : 5f,
                    this, "throwable_warning_icon");
            }
            _warningIconRenderer.sprite = sprite;
            Sprite arrow = await scope.LoadAsync<Sprite>(WarningArrowResourceId);
            if (this && !scope.IsDisposed && arrow && _warningIconObject)
            {
                if (!_warningArrowObject)
                {
                    _warningArrowObject = new GameObject("投掷物方向箭头");
                    _warningArrowObject.transform.SetParent(_warningIconObject.transform, false);
                    _warningArrowObject.transform.localPosition = Vector3.down * 0.32f;
                    _warningArrowObject.transform.localScale = Vector3.one * 0.55f;
                    _warningArrowRenderer = _warningArrowObject.AddComponent<SpriteRenderer>();
                    _warningArrowRenderer.sortingOrder = 21;
                }
                _warningArrowRenderer.sprite = arrow;
            }
            SetWarningIconVisible(!_hasDetonated && isActiveAndEnabled);
        }
        catch (System.Exception exception)
        {
            if (this)
            {
                Debug.LogWarning($"{name} 无法加载投掷物警示图标 {resourceId}：{exception.Message}", this);
            }
        }
    }

    private void RefreshWarningIcon()
    {
        if (_hasDetonated || !isActiveAndEnabled)
        {
            SetWarningIconVisible(false);
            return;
        }
        if (!_warningIconRenderer || !_warningIconRenderer.sprite)
        {
            return;
        }

        UpdateWarningIconPosition();
        Camera viewCamera = PlayerViewEndpoint.ActiveViewCamera;
        if (!viewCamera)
        {
            viewCamera = Camera.main;
        }
        if (!viewCamera || !viewCamera.isActiveAndEnabled || !GameplaySimulation.SameWorld(this, viewCamera))
        {
            SetWarningIconVisible(false);
            return;
        }

        Vector3 toIcon = _warningIconObject.transform.position - viewCamera.transform.position;
        float distance = toIcon.magnitude;
        if (distance <= 0.01f || _instigator &&
            Vector3.Distance(_instigator.transform.position, transform.position) <
            _ownerWarningIconMinimumDistance || IsWarningIconOccluded(viewCamera, toIcon / distance, distance))
        {
            SetWarningIconVisible(false);
            return;
        }

        SetWarningIconVisible(true);
        _warningIconObject.transform.rotation = Quaternion.LookRotation(
            viewCamera.transform.forward, viewCamera.transform.up);
        if (_warningArrowObject)
        {
            Vector3 iconScreen = viewCamera.WorldToScreenPoint(_warningIconObject.transform.position);
            Vector3 targetScreen = viewCamera.WorldToScreenPoint(transform.position);
            Vector2 towardThrowable = new Vector2(
                targetScreen.x - iconScreen.x, targetScreen.y - iconScreen.y);
            float angle = Mathf.Atan2(towardThrowable.y, towardThrowable.x) * Mathf.Rad2Deg;
            _warningArrowObject.transform.localRotation = Quaternion.Euler(0f, 0f, angle - 90f);
        }
    }

    private void DestroyWarningIcon()
    {
        if (!_warningIconObject)
        {
            return;
        }

        ThrowableEffectLifetime lifetime = _warningIconObject.GetComponent<ThrowableEffectLifetime>();
        if (lifetime)
        {
            lifetime.Expire();
        }
        else
        {
            Destroy(_warningIconObject);
        }
        _warningIconObject = null;
        _warningIconRenderer = null;
    }

    private void SetWarningIconVisible(bool visible)
    {
        if (_warningIconRenderer) _warningIconRenderer.enabled = visible;
        if (_warningArrowRenderer) _warningArrowRenderer.enabled = visible;
    }
    private void UpdateWarningIconPosition()
    {
        float projectileTop = transform.position.y;
        for (int index = 0; index < _colliders.Length; index++)
        {
            Collider collider = _colliders[index];
            if (collider && collider.enabled)
            {
                projectileTop = Mathf.Max(projectileTop, collider.bounds.max.y);
            }
        }

        float iconHalfHeight = _warningIconRenderer.bounds.extents.y;
        float targetHeight = projectileTop + iconHalfHeight + 0.04f;
        Vector3 current = _warningIconObject.transform.position;
        if (!_warningPositionInitialized)
        {
            current.y = targetHeight;
            _warningPositionInitialized = true;
        }
        else
        {
            float heightDifference = targetHeight - current.y;
            if (Mathf.Abs(heightDifference) > 0.045f)
            {
                float followSpeed = heightDifference > 0f ? 18f : 10f;
                float blend = 1f - Mathf.Exp(-followSpeed * GameplaySimulation.DeltaTime(this));
                current.y = Mathf.Lerp(current.y, targetHeight, blend);
            }
        }

        Vector3 position = transform.position;
        position.y = current.y;
        _warningIconObject.transform.position = position;
    }

    private bool IsWarningIconOccluded(Camera viewCamera, Vector3 direction, float distance)
    {
        int hitCount = GameplaySimulationPhysics.RaycastNonAlloc(this, viewCamera.transform.position, direction,
            _warningVisibilityHits, distance, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
        Transform cameraRoot = viewCamera.transform.root;
        for (int index = 0; index < hitCount; index++)
        {
            RaycastHit hit = _warningVisibilityHits[index];
            if (!hit.collider || hit.transform.IsChildOf(transform) ||
                hit.transform == cameraRoot || hit.transform.IsChildOf(cameraRoot) ||
                hit.distance >= distance - 0.05f)
            {
                continue;
            }
            return true;
        }
        return false;
    }

    public void Launch(
        ThrowableWeaponDefinitionSO definition,
        PlayerInfo instigator,
        Vector3 velocity)
    {
        if (!definition || !_rigidbody)
        {
            Debug.LogError($"{name} 缺少投掷物数据或 Rigidbody。", this);
            return;
        }

        _definition = definition;
        _instigator = instigator;
        _hasDetonated = false;
        ApplyElasticityToColliders();
        SetWarningIconVisible(false);
        _warningPositionInitialized = false;
        if (!string.IsNullOrWhiteSpace(definition.WarningIconResourceId))
        {
            LoadWarningIconAsync(definition.WarningIconResourceId);
        }
        if (!IsFiniteVector(velocity))
        {
            Debug.LogWarning($"{name} 投掷速度无效，已重置为零。", this);
            velocity = Vector3.zero;
        }
        else if (velocity.sqrMagnitude > MaxThrowVelocity * MaxThrowVelocity)
        {
            velocity = velocity.normalized * MaxThrowVelocity;
        }
        _rigidbody.isKinematic = false;
        _rigidbody.maxAngularVelocity = MaxAngularSpeed;
        _rigidbody.linearVelocity = velocity;
        _rigidbody.angularVelocity = Vector3.zero;
        IgnoreInstigatorCollisions();
        _detonateAt = GameplaySimulation.Time(this) + Mathf.Max(0f, GetFuseDuration());
        if (IsNetworkPublisher())
        {
            _networkId = ++_nextNetworkId;
            _nextTrackTime = Time.time + TrackInterval;
            PublishThrowableState(0);
        }
    }

    protected void ApplyRadiusDamage(float damageScale = 1f)
    {
        if (!_definition)
        {
            return;
        }

        ApplyRadiusDamageInternal(_definition.EffectRadius, damageScale, true);
    }

    protected void ApplyUniformRadiusDamage(float radius, float damageScale = 1f)
    {
        if (!_definition || radius <= 0f)
        {
            return;
        }

        ApplyRadiusDamageInternal(radius, damageScale, false);
    }

    private void ApplyRadiusDamageInternal(float radius, float damageScale, bool useDistanceFalloff)
    {
        if (_visualOnly)
        {
            return;
        }
        List<CharacterHealth> targets = CollectVisibleEffectTargets(radius);
        bool allowFriendlyFire = ShouldAffectTeammates(targets);
        for (int index = 0; index < targets.Count; index++)
        {
            CharacterHealth target = targets[index];
            if (!CanAffectTarget(target, allowFriendlyFire))
            {
                continue;
            }

            float distance = Vector3.Distance(transform.position, target.transform.position);
            float falloff = useDistanceFalloff
                ? 1f - Mathf.Clamp01(distance / Mathf.Max(radius, 0.001f))
                : 1f;
            float requestedDamage = _definition.Damage * falloff * damageScale;
            if (target.PreventLethalThrowableDamage)
            {
                requestedDamage = Mathf.Min(
                    requestedDamage,
                    Mathf.Max(0f, target.CurrentHealth - 1f));
            }
            DamageRequest request = new DamageRequest(target, requestedDamage)
            {
                Instigator = _instigator,
                RagdollImpulse = _definition.Basic.RagdollImpulse * falloff,
                AllowFriendlyFire = allowFriendlyFire,
                SourceId = _definition.Basic.WeaponId,
                SourceName = _definition.Basic.WeaponName,
                SourceIconId = _definition.Basic.SilhouetteResourceId,
                SourceWeaponCategory = WeaponCategory.Throwable,
                HitDistance = distance,
                HitPoint = target.transform.position,
                HitDirection = (target.transform.position - transform.position).normalized,
                BaseHitScore = 10f,
                KillBonus = 100f
            };
            CombatDamage.Apply(request);
        }
    }

    protected void ApplyExposure(float holdDuration, float moveMultiplier = 1f, float lookMultiplier = 1f, float initialOpacity = 1f, bool requireCameraVisibility = false)
    {
        if (!_definition)
        {
            return;
        }

        ApplyEffectToVisibleTargets(_definition.EffectRadius, target =>
        {
            if (!target.TryGetComponent(out PlayerThrowableStatusCtrl status))
            {
                return false;
            }

            status.Apply(_definition.StatusDuration, holdDuration, moveMultiplier, lookMultiplier,
                initialOpacity, _definition.EffectType, transform.position);
            return true;
        }, requireCameraVisibility, holdDuration, moveMultiplier, lookMultiplier, initialOpacity);
    }

    protected void ApplyEffectToVisibleTargets(float radius, System.Func<CharacterHealth, bool> applyEffect,
        bool requireCameraVisibility = false, float holdDuration = 0f,
        float moveMultiplier = 1f, float lookMultiplier = 1f, float initialOpacity = 1f)
    {
        if (!_definition || applyEffect == null)
        {
            return;
        }

        List<CharacterHealth> targets = CollectVisibleEffectTargets(radius);
        bool allowFriendlyFire = ShouldAffectTeammates(targets);
        for (int index = 0; index < targets.Count; index++)
        {
            CharacterHealth target = targets[index];
            if (!CanAffectTarget(target, allowFriendlyFire) ||
                requireCameraVisibility && !CanSeeEffectFromCamera(target))
            {
                continue;
            }

            if (applyEffect(target) && !_visualOnly && !GameplaySimulation.IsReplay(this))
            {
                PublishThrowableExposure(target, holdDuration, moveMultiplier,
                    lookMultiplier, initialOpacity);
                NotifyEffectAppliedToTeammate(target);
                CombatDamage.RaiseThrowableEffectApplied(
                    _instigator, target.PlayerInfo, _definition.Basic.WeaponId);
                if (_instigator && target.PlayerInfo &&
                    CombatDamage.CanCreditKill(_instigator, target.PlayerInfo) &&
                    _instigator.TryGetComponent(out CombatScore score))
                {
                    score.RecordThrowableEffect(_definition);
                }
            }
        }
    }

    protected void ApplyElectrocution(CharacterHealth target, float pickupLockDuration)
    {
        if (!target)
        {
            return;
        }
        PlayerWeaponWorldInteractionCtrl weapons = target.GetComponent<PlayerWeaponWorldInteractionCtrl>();
        if (!weapons)
        {
            return;
        }
        if (!IsRemoteLobbyTarget(target))
        {
            _ = weapons.TryDropPrimaryForElectrocutionAsync(pickupLockDuration);
            return;
        }
        int targetIndex = ResolveLobbyRosterIndex(target.PlayerInfo);
        if (targetIndex < 0)
        {
            return;
        }
        NetRoomFxTransport.Publish(NetRoomFxKind.PlayerElectrocute, this,
            transform.position, Vector3.zero,
            _definition ? _definition.Basic.WeaponId : string.Empty,
            pickupLockDuration, targetIndex);
    }

    private static bool IsRemoteLobbyTarget(CharacterHealth target)
    {
        NetworkMgr manager = NetworkMgr.Existing;
        if (manager == null || !manager.IsInRoomLobby ||
            SceneManager.GetActiveScene().name != LobbySceneName)
        {
            return false;
        }
        PlayerControlAuthorityCtrl authority = target.GetComponent<PlayerControlAuthorityCtrl>();
        return authority && authority.Authority == PlayerControlAuthority.RemotePlayer;
    }

    private void PublishThrowableExposure(CharacterHealth target, float holdDuration,
        float moveMultiplier, float lookMultiplier, float initialOpacity)
    {
        if (!IsNetworkPublisher() || !_definition || !target || !target.PlayerInfo)
        {
            return;
        }
        int targetIndex = -1;
        MatchManager match = MatchManager.Current;
        if (match != null && match.State != MatchState.Idle)
        {
            MatchParticipant participant = match.GetParticipant(target.PlayerInfo);
            if (participant == null || participant.IsAI)
            {
                return;
            }
            targetIndex = participant.Slot;
        }
        else
        {
            targetIndex = ResolveLobbyRosterIndex(target.PlayerInfo);
            if (targetIndex < 0)
            {
                return;
            }
        }
        Vector3 exposure = new Vector3(moveMultiplier, lookMultiplier, initialOpacity);
        NetRoomFxTransport.Publish(NetRoomFxKind.ThrowableExposure, this,
            transform.position, exposure, _definition.Basic.WeaponId,
            _definition.StatusDuration, targetIndex, holdDuration,
            (int)_definition.EffectType);
    }

    private static int ResolveLobbyRosterIndex(PlayerInfo target)
    {
        if (!target)
        {
            return -1;
        }
        NetworkMgr manager = NetworkMgr.Existing;
        if (manager == null)
        {
            return -1;
        }
        string participantId = string.Empty;
        IReadOnlyList<RoomPlayerIdentity> identities = RoomPlayerIdentity.Active;
        for (int i = 0; i < identities.Count; i++)
        {
            RoomPlayerIdentity identity = identities[i];
            if (identity && identity.PlayerInfo == target)
            {
                participantId = identity.ParticipantId ?? string.Empty;
                break;
            }
        }
        if (string.IsNullOrEmpty(participantId))
        {
            return -1;
        }
        IReadOnlyList<NetParticipantEntry> roster = manager.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            NetParticipantEntry entry = roster[i];
            if (entry != null && string.Equals(entry.ParticipantId,
                    participantId, StringComparison.Ordinal))
            {
                return i;
            }
        }
        return -1;
    }

    private void NotifyEffectAppliedToTeammate(CharacterHealth target)
    {
        PlayerInfo victim = target ? target.PlayerInfo : null;
        if (!_instigator || !victim || victim == _instigator ||
            CombatDamage.CanCreditKill(_instigator, victim))
        {
            return;
        }

        CombatVoiceEvents.RaiseEffectApplied(_instigator, victim);
    }
    protected bool CanSeeEffectFromCamera(CharacterHealth target)
    {
        if (!target)
        {
            return false;
        }

        PlayerViewEndpoint endpoint = target.GetComponent<PlayerViewEndpoint>();
        Camera viewCamera = endpoint ? endpoint.ViewCamera : null;
        if (!viewCamera)
        {
            FirstPersonCameraCtrl cameraController = target.GetComponentInChildren<FirstPersonCameraCtrl>(true);
            viewCamera = cameraController ? cameraController.ViewCamera : null;
        }
        if (!viewCamera)
        {
            return false;
        }

        Vector3 viewportPosition = viewCamera.WorldToViewportPoint(transform.position);
        if (viewportPosition.z <= 0f || viewportPosition.x < 0f || viewportPosition.x > 1f ||
            viewportPosition.y < 0f || viewportPosition.y > 1f)
        {
            return false;
        }

        Vector3 toEffect = transform.position - viewCamera.transform.position;
        float distance = toEffect.magnitude;
        if (distance <= 0.001f)
        {
            return true;
        }

        RaycastHit[] hits = GameplaySimulationPhysics.RaycastAll(this, viewCamera.transform.position, toEffect / distance,
            distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        Transform cameraRoot = viewCamera.transform.root;
        for (int index = 0; index < hits.Length; index++)
        {
            RaycastHit hit = hits[index];
            if (!hit.collider || hit.transform.IsChildOf(transform) || hit.transform == cameraRoot ||
                hit.transform.IsChildOf(cameraRoot) ||
                hit.collider.GetComponentInParent<DroppedEquipmentEntity>() ||
                hit.collider.GetComponentInParent<ThrowableEffectBase>() ||
                hit.distance >= distance - 0.05f)
            {
                continue;
            }
            return false;
        }

        return true;
    }

    protected List<CharacterHealth> CollectVisibleEffectTargets(float radius)
    {
        _effectTargets.Clear();
        _effectTargetSet.Clear();
        int overlapCount;
        GameplaySimulationPhysics.BeginBatch();
        try
        {
            while (true)
            {
                overlapCount = GameplaySimulationPhysics.OverlapSphereNonAlloc(this, transform.position, radius,
                    _effectOverlapColliders, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                if (overlapCount < _effectOverlapColliders.Length || _effectOverlapColliders.Length >= 8192)
                {
                    break;
                }

                _effectOverlapColliders = new Collider[Mathf.Min(_effectOverlapColliders.Length * 2, 8192)];
            }
        }
        finally
        {
            GameplaySimulationPhysics.EndBatch();
        }
        for (int index = 0; index < overlapCount; index++)
        {
            Collider collider = _effectOverlapColliders[index];
            if (!collider || collider.transform == transform || collider.transform.IsChildOf(transform))
            {
                continue;
            }

            CharacterHealth target = collider.GetComponentInParent<CharacterHealth>();
            bool withinRadius = target &&
                Vector3.Distance(transform.position, target.transform.position) <= radius;
            if (withinRadius && !_effectTargetSet.Contains(target) && HasClearEffectRay(target, collider))
            {
                _effectTargetSet.Add(target);
                _effectTargets.Add(target);
            }
        }
        return _effectTargets;
    }

    private bool HasClearEffectRay(CharacterHealth target, Collider targetCollider)
    {
        Vector3 origin = transform.position;
        Vector3 destination = targetCollider.bounds.center;
        Vector3 direction = destination - origin;
        float distance = direction.magnitude;
        if (distance <= 0.001f)
        {
            return true;
        }

        RaycastHit[] hits = GameplaySimulationPhysics.RaycastAll(this, origin, direction / distance,
            distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
        float nearestDistance = float.PositiveInfinity;
        Transform nearestTransform = null;
        for (int index = 0; index < hits.Length; index++)
        {
            RaycastHit hit = hits[index];
            if (!hit.collider || hit.transform == transform || hit.transform.IsChildOf(transform) ||
                hit.collider.GetComponentInParent<DroppedEquipmentEntity>() ||
                hit.collider.GetComponentInParent<ThrowableEffectBase>() ||
                hit.distance >= nearestDistance)
            {
                continue;
            }

            nearestDistance = hit.distance;
            nearestTransform = hit.transform;
        }

        return !nearestTransform || nearestTransform == target.transform ||
            nearestTransform.IsChildOf(target.transform);
    }
    protected bool CanAffectTarget(CharacterHealth target, bool allowFriendlyFire)
    {
        return allowFriendlyFire
            ? CombatDamage.CanDamageAllowingFriendlyFire(target, _instigator)
            : CombatDamage.CanDamage(target, _instigator);
    }

    protected bool ShouldAffectTeammates(IReadOnlyList<CharacterHealth> affectedTargets)
    {
        if (!_instigator || !_instigator.TryGetComponent(out CharacterHealth owner))
        {
            return true;
        }

        for (int index = 0; index < affectedTargets.Count; index++)
        {
            if (affectedTargets[index] == owner)
            {
                return CombatDamage.CanDamage(owner, _instigator);
            }
        }
        return false;
    }
    protected void HideProjectile()
    {
        _rigidbody.linearVelocity = Vector3.zero;
        _rigidbody.isKinematic = true;
        foreach (Collider collider in _colliders)
        {
            if (collider)
            {
                collider.enabled = false;
            }
        }
        SetWarningIconVisible(false);
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>())
        {
            renderer.enabled = false;
        }
    }
    protected void DestroyAfter(float duration)
    {
        Destroy(gameObject, Mathf.Max(0.1f, duration));
    }

    protected void DetonateNow()
    {
        if (_hasDetonated || !_definition)
        {
            return;
        }
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (simulation != null && !simulation.UsesLegacyTiming &&
            !GameplaySimulation.BeginStep(this, nameof(DetonateNow))) return;
        _hasDetonated = true;
        if (!_remoteDriven && _networkId > 0 && IsNetworkPublisher())
        {
            PublishThrowableState(1);
        }
        if (!_visualOnly)
        {
            DroppedEquipmentEntity.ApplyAreaImpact(
                transform.position, _definition.EffectRadius,
                _definition.Basic.RagdollImpulse, _definition.Damage > 0f, transform);
        }
        DestroyWarningIcon();
        ThrowableEffectAudio.Play(Definition, transform.position, this,
            _instigator ? _instigator.transform : transform);
        Detonate();
    }

    public static void ApplyRemoteState(
        string ownerId, Vector3 position, Vector3 velocity, string weaponId,
        float fuse, int networkId, int state,
        Quaternion rotation = default(Quaternion), Vector3 angularVelocity = default(Vector3),
        float scale = 1f)
    {
        if (networkId <= 0)
        {
            return;
        }
        rotation = NormalizeRemoteRotation(rotation);
        string remoteKey = MakeRemoteKey(ownerId, networkId);
        if (state == 1)
        {
            FinishedRemoteIds.Add(remoteKey);
            if (RemoteEffects.TryGetValue(remoteKey, out ThrowableEffectBase existing) && existing)
            {
                existing.DetonateNow();
            }
            else if (PendingRemoteStates.TryGetValue(remoteKey, out RemoteThrowableState pending))
            {
                pending.Detonated = true;
                PendingRemoteStates[remoteKey] = pending;
            }
            return;
        }
        if (state != 0 || FinishedRemoteIds.Contains(remoteKey) || string.IsNullOrWhiteSpace(weaponId))
        {
            return;
        }
        if (scale <= 0.0001f)
        {
            scale = 1f;
        }
        if (RemoteEffects.TryGetValue(remoteKey, out ThrowableEffectBase remote) && remote)
        {
            remote.ApplyRemoteTrack(position, velocity, fuse, rotation, angularVelocity, scale);
            return;
        }
        RemoteThrowableState stateValue;
        if (PendingRemoteStates.TryGetValue(remoteKey, out stateValue))
        {
            stateValue.Position = position;
            stateValue.Velocity = velocity;
            stateValue.Rotation = rotation;
            stateValue.AngularVelocity = angularVelocity;
            stateValue.WeaponId = weaponId;
            stateValue.Fuse = fuse;
            stateValue.Scale = scale;
            PendingRemoteStates[remoteKey] = stateValue;
            return;
        }
        PendingRemoteStates[remoteKey] = new RemoteThrowableState(
            position, velocity, rotation, angularVelocity, weaponId, fuse, scale, false);
        if (PendingRemoteIds.Add(remoteKey))
        {
            _ = CreateRemoteAsync(remoteKey, ownerId, networkId, position, velocity,
                rotation, angularVelocity, weaponId, fuse, scale);
        }
    }

    private static Quaternion NormalizeRemoteRotation(Quaternion rotation)
    {
        float magnitudeSquared = rotation.x * rotation.x + rotation.y * rotation.y +
            rotation.z * rotation.z + rotation.w * rotation.w;
        return magnitudeSquared > 0.0001f ? rotation : Quaternion.identity;
    }

    private static string MakeRemoteKey(string ownerId, int networkId)
    {
        return (ownerId ?? string.Empty) + "#" + networkId;
    }

    private static async Task CreateRemoteAsync(
        string remoteKey, string ownerId, int networkId,
        Vector3 position, Vector3 velocity, Quaternion rotation,
        Vector3 angularVelocity, string weaponId, float fuse, float scale)
    {
        try
        {
            ResourceMgr resources = ResourceMgr.instance;
            if (!resources)
            {
                return;
            }
            ThrowableWeaponDefinitionSO definition = await WeaponCatalogSO.FindThrowableDefinitionAsync(weaponId);
            if (!definition || string.IsNullOrWhiteSpace(definition.ProjectilePrefabResourceId))
            {
                return;
            }
            GameObject instance;
            try
            {
                instance = await resources.InstantiateAsync(
                    definition.ProjectilePrefabResourceId, position, rotation);
            }
            catch (Exception)
            {
                return;
            }
            if (!instance)
            {
                return;
            }
            if (!instance.TryGetComponent(out ThrowableEffectBase effect))
            {
                resources.ReleaseInstance(instance);
                return;
            }
            RemoteThrowableState state;
            if (!PendingRemoteStates.TryGetValue(remoteKey, out state))
            {
                state = new RemoteThrowableState(position, velocity, rotation,
                    angularVelocity, weaponId, fuse, scale, false);
            }
            effect.InitializeRemote(remoteKey, ownerId, networkId, definition,
                state.Position, state.Velocity, state.Rotation,
                state.AngularVelocity, state.Fuse, state.Scale);
            if (state.Detonated)
            {
                effect.DetonateNow();
            }
        }
        catch (Exception)
        {
            return;
        }
        finally
        {
            PendingRemoteIds.Remove(remoteKey);
            PendingRemoteStates.Remove(remoteKey);
        }
    }

    private void InitializeRemote(
        string remoteKey, string ownerId, int networkId,
        ThrowableWeaponDefinitionSO definition, Vector3 position, Vector3 velocity,
        Quaternion rotation, Vector3 angularVelocity, float fuse, float scale)
    {
        _networkId = networkId;
        _remoteOwnerId = ownerId ?? string.Empty;
        _remoteDriven = true;
        _visualOnly = true;
        _definition = definition;
        _instigator = null;
        _hasDetonated = false;
        _remoteTargetPosition = position;
        _remoteVelocity = velocity;
        _remoteTargetRotation = NormalizeRemoteRotation(rotation);
        _remoteAngularVelocity = angularVelocity;
        _remoteTargetTime = Time.time;
        transform.position = position;
        transform.rotation = _remoteTargetRotation;
        ApplyRemoteScale(scale);
        if (_rigidbody)
        {
            _rigidbody.isKinematic = true;
            _rigidbody.detectCollisions = false;
            _rigidbody.linearVelocity = Vector3.zero;
            _rigidbody.angularVelocity = Vector3.zero;
        }
        if (_colliders != null)
        {
            for (int index = 0; index < _colliders.Length; index++)
            {
                if (_colliders[index])
                {
                    _colliders[index].enabled = false;
                }
            }
        }
        ApplyElasticityToColliders();
        SetWarningIconVisible(false);
        _warningPositionInitialized = false;
        if (!string.IsNullOrWhiteSpace(definition.WarningIconResourceId))
        {
            LoadWarningIconAsync(definition.WarningIconResourceId);
        }
        _detonateAt = GameplaySimulation.Time(this) + Mathf.Max(0f, fuse) + RemoteFuseGrace;
        RemoteEffects[remoteKey] = this;
    }

    private void ApplyRemoteScale(float scale)
    {
        if (scale <= 0.0001f)
        {
            scale = _definition ? _definition.ModelScale : 1f;
        }
        if (scale <= 0.0001f)
        {
            scale = 1f;
        }
        transform.localScale = Vector3.one * scale;
    }

    private void ApplyRemoteTrack(
        Vector3 position, Vector3 velocity, float fuse,
        Quaternion rotation, Vector3 angularVelocity, float scale)
    {
        ApplyRemoteScale(scale);
        _remoteTargetPosition = position;
        _remoteVelocity = velocity;
        _remoteTargetRotation = NormalizeRemoteRotation(rotation);
        _remoteAngularVelocity = angularVelocity;
        _remoteTargetTime = Time.time;
        _detonateAt = GameplaySimulation.Time(this) + Mathf.Max(0f, fuse) + RemoteFuseGrace;
    }

    private void UpdateRemotePosition()
    {
        float elapsed = Mathf.Max(0f, Time.time - _remoteTargetTime);
        Vector3 target = _remoteTargetPosition + _remoteVelocity * elapsed;
        Quaternion targetRotation = _remoteTargetRotation;
        float angularSpeed = _remoteAngularVelocity.magnitude;
        if (angularSpeed > 0.01f)
        {
            targetRotation = _remoteTargetRotation * Quaternion.AngleAxis(
                angularSpeed * Mathf.Rad2Deg * elapsed, _remoteAngularVelocity / angularSpeed);
        }
        if ((transform.position - target).sqrMagnitude > RemoteSnapDistance * RemoteSnapDistance)
        {
            transform.position = target;
            transform.rotation = targetRotation;
            return;
        }
        float blend = 1f - Mathf.Exp(-RemoteSmoothRate * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, target, blend);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, blend);
    }

    private void PublishThrowableState(int state)
    {
        if (!_definition || _networkId <= 0)
        {
            return;
        }
        Vector3 velocity = _rigidbody && !_rigidbody.isKinematic ? _rigidbody.linearVelocity : Vector3.zero;
        Vector3 angularVelocity = _rigidbody && !_rigidbody.isKinematic ? _rigidbody.angularVelocity : Vector3.zero;
        float remaining = Mathf.Max(0f, _detonateAt - GameplaySimulation.Time(this));
        float scale = transform.localScale.x;
        if (scale <= 0.0001f)
        {
            scale = _definition.ModelScale;
        }
        NetRoomFxTransport.PublishThrowableState(ResolveNetworkOwnerId(),
            transform.position, velocity, transform.rotation, angularVelocity,
            _definition.Basic.WeaponId, remaining, _networkId, state, scale);
    }

    private string ResolveNetworkOwnerId()
    {
        MatchManager match = MatchManager.Current;
        if (match != null && _instigator)
        {
            MatchParticipant participant = match.GetParticipant(_instigator);
            if (participant != null)
            {
                return participant.ParticipantId;
            }
        }
        NetworkMgr manager = NetworkMgr.Existing;
        return manager != null ? manager.LocalParticipantId : string.Empty;
    }

    private bool IsNetworkPublisher()
    {
        if (GameplaySimulation.IsReplay(this))
        {
            return false;
        }
        NetworkMgr manager = NetworkMgr.Existing;
        if (manager == null || manager.Role == NetworkRole.Offline)
        {
            return false;
        }
        if (manager.IsHost && manager.State == NetworkState.InMatch)
        {
            return true;
        }
        return (manager.State == NetworkState.Hosting || manager.State == NetworkState.Lobby) &&
            SceneManager.GetActiveScene().name == LobbySceneName;
    }

    internal static bool HasClearImpactPath(
        Vector3 origin, Vector3 target, Transform targetRoot, Transform sourceRoot)
    {
        Vector3 offset = target - origin;
        float distance = offset.magnitude;
        if (distance <= 0.001f) return true;
        RaycastHit[] hits = GameplaySimulationPhysics.RaycastAll(targetRoot, origin, offset / distance, distance + 0.02f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float nearestDistance = float.PositiveInfinity;
        Transform nearestTransform = null;
        for (int index = 0; index < hits.Length; index++)
        {
            RaycastHit hit = hits[index];
            if (!hit.collider || sourceRoot &&
                (hit.transform == sourceRoot || hit.transform.IsChildOf(sourceRoot)) ||
                hit.collider.GetComponentInParent<DroppedEquipmentEntity>() ||
                hit.collider.GetComponentInParent<ThrowableEffectBase>() &&
                hit.transform != targetRoot && !hit.transform.IsChildOf(targetRoot) ||
                hit.distance >= nearestDistance) continue;
            nearestDistance = hit.distance;
            nearestTransform = hit.transform;
        }
        return !nearestTransform || nearestTransform == targetRoot || nearestTransform.IsChildOf(targetRoot);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetActiveEffects()
    {
        ActiveEffects.Clear();
        RemoteEffects.Clear();
        PendingRemoteIds.Clear();
        PendingRemoteStates.Clear();
        FinishedRemoteIds.Clear();
        _nextNetworkId = 0;
    }

    protected virtual void OnCollisionEnter(Collision collision)
    {
        ApplyCustomBounce(collision);
    }

    private void ApplyCustomBounce(Collision collision)
    {
        if (!_definition || !_rigidbody || collision.contactCount == 0)
        {
            return;
        }

        ContactPoint contact = collision.GetContact(0);
        Vector3 normal = contact.normal;
        Vector3 incomingRelativeVelocity = collision.relativeVelocity;
        if (Vector3.Dot(incomingRelativeVelocity, normal) > 0f)
        {
            incomingRelativeVelocity = -incomingRelativeVelocity;
        }

        Rigidbody surfaceBody = collision.collider ? collision.collider.attachedRigidbody : null;
        Vector3 surfaceVelocity = surfaceBody && !surfaceBody.isKinematic
            ? surfaceBody.GetPointVelocity(contact.point)
            : Vector3.zero;
        float radius = GetColliderRadius(contact.thisCollider);
        CalculateBounceResponse(incomingRelativeVelocity, _rigidbody.angularVelocity, normal,
            contact.point - _rigidbody.worldCenterOfMass, _rigidbody.mass, radius,
            _definition.Elasticity, BounceFriction, Physics.bounceThreshold,
            out Vector3 outgoingRelativeVelocity, out Vector3 outgoingAngularVelocity);

        Vector3 nextLinearVelocity = surfaceVelocity + outgoingRelativeVelocity;
        float maxSpeed = MaxThrowVelocity;
        if (!IsFiniteVector(nextLinearVelocity) || !IsFiniteVector(outgoingAngularVelocity))
        {
            return;
        }
        if (nextLinearVelocity.sqrMagnitude > maxSpeed * maxSpeed)
        {
            nextLinearVelocity = nextLinearVelocity.normalized * maxSpeed;
        }
        float angularSpeed = outgoingAngularVelocity.magnitude;
        if (angularSpeed > MaxAngularSpeed)
        {
            outgoingAngularVelocity = outgoingAngularVelocity * (MaxAngularSpeed / angularSpeed);
        }
        _rigidbody.linearVelocity = nextLinearVelocity;
        _rigidbody.angularVelocity = outgoingAngularVelocity;
    }

    private const float MaxThrowVelocity = 60f;
    private const float MaxAngularSpeed = 12f;

    private static bool IsFiniteVector(Vector3 value)
    {
        return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
            !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
            !float.IsNaN(value.z) && !float.IsInfinity(value.z);
    }

    private static float GetColliderRadius(Collider collider)
    {
        if (collider is SphereCollider sphere)
        {
            Vector3 scale = sphere.transform.lossyScale;
            float maximumScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            return sphere.radius * maximumScale;
        }

        return collider ? collider.bounds.extents.magnitude : 0f;
    }

    public static void CalculateBounceResponse(
        Vector3 incomingVelocity,
        Vector3 incomingAngularVelocity,
        Vector3 normal,
        Vector3 contactOffset,
        float mass,
        float radius,
        float elasticity,
        float friction,
        float bounceThreshold,
        out Vector3 outgoingVelocity,
        out Vector3 outgoingAngularVelocity)
    {
        normal = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
        mass = Mathf.Max(0.001f, mass);
        float normalSpeed = Vector3.Dot(incomingVelocity, normal);
        if (normalSpeed > 0f)
        {
            normal = -normal;
            normalSpeed = -normalSpeed;
        }

        float restitution = Mathf.Abs(normalSpeed) < bounceThreshold
            ? 0f
            : Mathf.Clamp01(elasticity);
        outgoingVelocity = incomingVelocity - normal * ((1f + restitution) * normalSpeed);
        outgoingAngularVelocity = incomingAngularVelocity;
        if (radius <= 0.0001f)
        {
            return;
        }

        Vector3 contactVelocity = incomingVelocity + Vector3.Cross(incomingAngularVelocity, contactOffset);
        Vector3 tangentVelocity = Vector3.ProjectOnPlane(contactVelocity, normal);
        float tangentSpeed = tangentVelocity.magnitude;
        if (tangentSpeed <= 0.0001f)
        {
            return;
        }

        float normalImpulse = (1f + restitution) * Mathf.Abs(normalSpeed) * mass;
        float sphereInertia = 0.4f * mass * radius * radius;
        float inverseEffectiveMass = 1f / mass + radius * radius / sphereInertia;
        float tangentImpulse = Mathf.Min(tangentSpeed / inverseEffectiveMass,
            Mathf.Max(0f, friction) * normalImpulse);
        Vector3 frictionImpulse = -tangentVelocity / tangentSpeed * tangentImpulse;
        outgoingVelocity += frictionImpulse / mass;
        outgoingAngularVelocity += Vector3.Cross(contactOffset, frictionImpulse) / sphereInertia;
    }

    protected void SpawnDetonationBurstFlash()
    {
        if (!Definition || Definition.BurstLightIntensity <= 0f || Definition.BurstLightRange <= 0f)
        {
            return;
        }

        GameObject flashObject = new GameObject("投掷物爆闪光源");
        flashObject.transform.position = transform.position;
        Light light = flashObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = Definition.BurstLightColor;
        light.intensity = Definition.BurstLightIntensity;
        light.range = Definition.BurstLightRange;
        light.shadows = LightShadows.None;
        light.renderMode = LightRenderMode.ForcePixel;
        ThrowableEffectLifetime.Attach(flashObject, Definition.BurstLightDuration, this, "throwable_burst_flash");
    }
    protected virtual float GetFuseDuration()
    {
        return _definition ? _definition.FuseDuration : 0f;
    }

    protected abstract void Detonate();

    private void ApplyElasticityToColliders()
    {
        if (!_definition || _colliders == null || _colliders.Length == 0)
        {
            return;
        }

        if (_runtimeElasticMaterials == null || _runtimeElasticMaterials.Length != _colliders.Length)
        {
            _runtimeElasticMaterials = new PhysicsMaterial[_colliders.Length];
        }

        for (int index = 0; index < _colliders.Length; index++)
        {
            Collider collider = _colliders[index];
            if (!collider)
            {
                continue;
            }

            PhysicsMaterial material = _runtimeElasticMaterials[index];
            if (!material)
            {
                PhysicsMaterial source = collider.sharedMaterial;
                material = source
                    ? Instantiate(source)
                    : new PhysicsMaterial($"{name} 投掷物弹性");
                material.name = $"{name} 投掷物弹性";
                _runtimeElasticMaterials[index] = material;
            }

            material.bounciness = 0f;
            material.bounceCombine = PhysicsMaterialCombine.Minimum;
            material.staticFriction = 0f;
            material.dynamicFriction = 0f;
            material.frictionCombine = PhysicsMaterialCombine.Minimum;
            collider.sharedMaterial = material;
        }
    }

    private void IgnoreInstigatorCollisions()
    {
        if (!_instigator)
        {
            return;
        }

        Collider[] instigatorColliders = _instigator.GetComponentsInChildren<Collider>(true);
        for (int throwableIndex = 0; throwableIndex < _colliders.Length; throwableIndex++)
        {
            Collider throwableCollider = _colliders[throwableIndex];
            if (!throwableCollider)
            {
                continue;
            }

            for (int playerIndex = 0; playerIndex < instigatorColliders.Length; playerIndex++)
            {
                Collider playerCollider = instigatorColliders[playerIndex];
                if (playerCollider)
                {
                    Physics.IgnoreCollision(throwableCollider, playerCollider);
                }
            }
        }
    }

}








