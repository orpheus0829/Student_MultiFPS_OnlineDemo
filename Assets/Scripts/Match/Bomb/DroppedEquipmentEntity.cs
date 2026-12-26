using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public sealed class DroppedWeaponSimulationState
{
    public string ObjectId;
    public bool IsThrowable;
    public string WeaponResourceId;
    public int MagazineAmmo;
    public int ReserveAmmo;
    public string ThrowableResourceId;
    public ThrowableCategory ThrowableCategory;
    public int ThrowableCapacity;
    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 Scale;
    public Vector3 Velocity;
    public Vector3 AngularVelocity;
    public float RemainingLifetime;
    public bool IsKinematic;
    public bool IsSleeping;
}

[DisallowMultipleComponent]
public sealed class DroppedEquipmentEntity : MonoBehaviour, IWorldInteraction
{
    public const float DefaultLifetimeSeconds = 15f;

    private static readonly List<DroppedEquipmentEntity> All =
        new List<DroppedEquipmentEntity>();
    private static readonly Dictionary<int, DroppedEquipmentEntity> NetworkEntities =
        new Dictionary<int, DroppedEquipmentEntity>();
    private static readonly HashSet<int> PendingRemovals = new HashSet<int>();
    private static int _nextNetworkId;
    private static int _remoteGeneration;
    [SerializeField] private string _weaponResourceId;
    [SerializeField] private int _magazineAmmo;
    [SerializeField] private int _reserveAmmo;
    [SerializeField] private bool _isThrowable;
    [SerializeField] private string _throwableResourceId;
    [SerializeField] private ThrowableCategory _throwableCategory;
    [SerializeField, Min(0)] private int _throwableCapacity;
    [SerializeField, Min(1f), InspectorName("自动清理秒数")]
    private float _lifetimeSeconds = DefaultLifetimeSeconds;
    private bool _isBeingPickedUp;
    private bool _isBeingDetonated;
    private bool _networkMirror;
    private int _networkId;
    private Vector3 _launchVelocity;
    private WeaponCategory? _category;
    private Vector3 _pendingVelocity;
    private Vector3 _lastNetworkPosition;
    private Quaternion _lastNetworkRotation;
    private Vector3 _lastNetworkScale;
    private bool _networkPoseTracking;
    private float _nextNetworkPoseTime;
    private Vector3 _remotePosePosition;
    private Quaternion _remotePoseRotation;
    private Vector3 _remotePoseScale;
    private bool _hasRemotePose;
    private float _expiresAt;
    private ResourceMgr _resources;
    private bool _resourceInstance;

    public static event Action<DroppedEquipmentEntity> NetworkSpawned;
    public static event Action<int> NetworkRemoved;
    public static event Action<DroppedEquipmentEntity, Vector3, float, Vector3> NetworkImpacted;
    public static event Action<int, Vector3, float, Vector3> NetworkImpactRequested;
    public static event Action<NetDroppedEquipmentMessage> NetworkSpawnRequested;
    public static event Action<int> NetworkRemoveRequested;
    public static event Action<DroppedEquipmentEntity> NetworkPoseUpdated;

    public string WeaponResourceId { get { return _weaponResourceId; } }
    public int MagazineAmmo { get { return _magazineAmmo; } }
    public int ReserveAmmo { get { return _reserveAmmo; } }
    public bool IsWeapon { get { return !_isThrowable; } }
    public bool IsThrowable { get { return _isThrowable; } }
    public string ThrowableResourceId { get { return _throwableResourceId; } }
    public ThrowableCategory Category { get { return _throwableCategory; } }
    public int ThrowableCapacity { get { return _throwableCapacity; } }
    public int NetworkId { get { return _networkId; } }
    public Vector3 LaunchVelocity { get { return _launchVelocity; } }
    public float LifetimeSeconds { get { return _lifetimeSeconds; } }
    public bool IsNetworkMirror { get { return _networkMirror; } }

    public static bool HasPendingDetonations(Scene scene)
    {
        for (int i = 0; i < All.Count; i++)
        {
            DroppedEquipmentEntity entity = All[i];
            if (entity && entity._isBeingDetonated && GameplaySimulation.GetScene(entity) == scene) return true;
        }
        return false;
    }

    public bool ReceiveImpact(Vector3 direction, float impulse, Vector3 hitPoint)
    {
        if (!isActiveAndEnabled) return false;
        if (!IsFiniteVector(direction) || !IsFiniteVector(hitPoint) || !IsFinite(impulse) ||
            impulse <= 0f)
        {
            return false;
        }
        if (_networkMirror)
        {
            if (_isThrowable && _networkId <= 0)
            {
                return false;
            }
            if (_networkId > 0 && IsClientSessionActive())
            {
                NetworkImpactRequested?.Invoke(_networkId, direction, impulse, hitPoint);
                return true;
            }
            return false;
        }
        if (_isThrowable)
        {
            BeginPickupDetonation();
            return true;
        }
        if (!TryGetComponent(out Rigidbody body)) return false;
        ApplyImpactForce(body, direction, impulse, hitPoint);
        if (_networkId > 0)
        {
            NetworkImpacted?.Invoke(this, direction, impulse, hitPoint);
        }
        return true;
    }

    private static void ApplyImpactForce(Rigidbody body, Vector3 direction, float impulse, Vector3 hitPoint)
    {
        impulse = Mathf.Clamp(impulse, 0f, MaxDroppedImpulse);
        if (direction.sqrMagnitude < 0.0001f) direction = Vector3.up;
        body.isKinematic = false;
        body.AddForceAtPosition(direction.normalized * impulse, hitPoint, ForceMode.Impulse);
        body.AddTorque(Vector3.Cross(hitPoint - body.transform.position, direction.normalized) * impulse,
            ForceMode.Impulse);
        body.WakeUp();
    }

    public static void ApplyAreaImpact(
        Vector3 origin, float radius, float impulse, bool affectWeapons, Transform source = null)
    {
        if (radius <= 0f) return;
        DroppedEquipmentEntity[] snapshot = All.ToArray();
        for (int index = snapshot.Length - 1; index >= 0; index--)
        {
            DroppedEquipmentEntity entity = snapshot[index];
            if (!entity || !entity.isActiveAndEnabled || !entity._isThrowable && !affectWeapons) continue;
            if (source ? !GameplaySimulation.SameWorld(entity, source) : GameplaySimulation.IsReplay(entity)) continue;
            Collider collider = entity.GetComponent<Collider>();
            Vector3 hitPoint = collider ? collider.ClosestPoint(origin) : entity.transform.position;
            Vector3 offset = hitPoint - origin;
            float distance = offset.magnitude;
            if (distance > radius || !ThrowableEffectBase.HasClearImpactPath(
                origin, hitPoint, entity.transform, source)) continue;
            float falloff = 1f - Mathf.Clamp01(distance / radius);
            entity.ReceiveImpact(offset.sqrMagnitude > 0.0001f ? offset : Vector3.up,
                Mathf.Max(0.01f, impulse * falloff), hitPoint);
        }
        ThrowableEffectBase.ApplyAreaImpact(origin, radius, source);
    }

    private void BeginPickupDetonation()
    {
        if (_isBeingDetonated || _isBeingPickedUp || !isActiveAndEnabled) return;
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (simulation != null && !simulation.UsesLegacyTiming &&
            !GameplaySimulation.BeginStep(this, nameof(BeginPickupDetonation))) return;
        _isBeingDetonated = true;
        _ = DetonatePickupAsync(simulation);
    }

    private async Task DetonatePickupAsync(GameplaySimulationContext simulation)
    {
        ResourceMgr resources = ResourceMgr.instance;
        ThrowableWeaponDefinitionSO definition = null;
        GameObject projectile = null;
        string resourceId = _throwableResourceId;
        bool timed = simulation != null && !simulation.UsesLegacyTiming;
        try
        {
            Task<ThrowableWeaponDefinitionSO> load = resources.LoadAsync<ThrowableWeaponDefinitionSO>(resourceId);
            definition = timed ? await GameplaySimulation.AwaitAsync(this, load, "pickup.detonate.definition",
                abandoned =>
                {
                    if (resources && abandoned) resources.Release<ThrowableWeaponDefinitionSO>(resourceId);
                }) : await load;
            if (!this || !isActiveAndEnabled || !definition || string.IsNullOrWhiteSpace(definition.ProjectilePrefabResourceId)) return;
            Task<GameObject> spawn = resources.InstantiateAsync(definition.ProjectilePrefabResourceId,
                GameplaySimulation.GetPreparationRoot(this));
            projectile = timed ? await GameplaySimulation.AwaitAsync(this, spawn, "pickup.detonate.projectile",
                abandoned =>
                {
                    if (resources && abandoned) resources.ReleaseInstance(abandoned);
                }) : await spawn;
            if (!this || !isActiveAndEnabled || !projectile || GameplaySimulation.GetContext(this) != simulation ||
                !projectile.TryGetComponent(out ThrowableEffectBase effect)) return;

            projectile.SetActive(false);
            projectile.transform.SetParent(null, false);
            projectile.transform.SetPositionAndRotation(transform.position, transform.rotation);
            GameplaySimulation.RegisterSpawn(this, projectile, "pickup.throwable");
            projectile.SetActive(true);
            effect.Launch(definition, null, Vector3.zero);
            Remove();
            effect.DetonateFromImpact();
            projectile = null;
        }
        catch (Exception exception)
        {
            if (!(exception is OperationCanceledException))
                Debug.LogWarning("可拾取投掷物受击引爆失败：" + exception.Message, this);
        }
        finally
        {
            if (projectile && resources) resources.ReleaseInstance(projectile);
            if (definition && resources) resources.Release<ThrowableWeaponDefinitionSO>(resourceId);
            if (this) _isBeingDetonated = false;
        }
    }

    public void SetLifetimeSeconds(float lifetimeSeconds)
    {
        _lifetimeSeconds = Mathf.Max(1f, lifetimeSeconds);
        _expiresAt = GameplaySimulation.UnscaledTime(this) + _lifetimeSeconds;
    }

    public static List<DroppedWeaponSimulationState> CaptureSimulationStates(
        GameplaySimulationContext simulation)
    {
        List<DroppedWeaponSimulationState> result = new List<DroppedWeaponSimulationState>();
        for (int i = 0; i < All.Count; i++)
        {
            DroppedEquipmentEntity entity = All[i];
            if (!entity || !entity.isActiveAndEnabled ||
                GameplaySimulation.GetContext(entity) != simulation) continue;
            Rigidbody body = entity.GetComponent<Rigidbody>();
            result.Add(new DroppedWeaponSimulationState
            {
                ObjectId = simulation.GetObjectId(entity.gameObject),
                IsThrowable = entity._isThrowable,
                WeaponResourceId = entity._weaponResourceId,
                MagazineAmmo = entity._magazineAmmo,
                ReserveAmmo = entity._reserveAmmo,
                ThrowableResourceId = entity._throwableResourceId,
                ThrowableCategory = entity._throwableCategory,
                ThrowableCapacity = entity._throwableCapacity,
                Position = entity.transform.position,
                Rotation = entity.transform.rotation,
                Scale = entity.transform.localScale,
                Velocity = body ? body.linearVelocity : Vector3.zero,
                AngularVelocity = body ? body.angularVelocity : Vector3.zero,
                IsKinematic = body && body.isKinematic,
                IsSleeping = body && body.IsSleeping(),
                RemainingLifetime = Mathf.Max(0f, entity._expiresAt - simulation.UnscaledTime)
            });
        }
        return result;
    }

    public static DroppedEquipmentEntity RestoreSimulationState(
        DroppedWeaponSimulationState state, GameplaySimulationContext simulation, GameObject modelPrefab)
    {
        if (state == null || simulation == null || string.IsNullOrWhiteSpace(state.ObjectId))
            throw new ArgumentException("掉落武器快照缺少身份。");
        DroppedEquipmentEntity entity;
        if (state.IsThrowable)
        {
            entity = ConfigureExistingModel(
                modelPrefab, "掉落投掷物", state.Position, state.Rotation, Vector3.zero,
                0.35f, true, state.ThrowableResourceId, state.ThrowableCategory,
                state.ThrowableCapacity, 1f, null, false, false,
                null, simulation, state.ObjectId);
            if (entity) entity._throwableResourceId = state.ThrowableResourceId;
        }
        else
        {
            entity = CreateFromModel(modelPrefab, state.WeaponResourceId,
                state.MagazineAmmo, state.ReserveAmmo, state.Position, state.Rotation,
                Vector3.zero, false, null, simulation, state.ObjectId);
        }
        if (!entity) throw new InvalidOperationException("无法恢复掉落装备：" +
            (state.IsThrowable ? state.ThrowableResourceId : state.WeaponResourceId));
        entity.transform.localScale = state.Scale;
        entity.Publish();
        entity._expiresAt = simulation.UnscaledTime + state.RemainingLifetime;
        Rigidbody body = entity.GetComponent<Rigidbody>();
        body.isKinematic = state.IsKinematic;
        if (!body.isKinematic)
        {
            body.linearVelocity = state.Velocity;
            body.angularVelocity = state.AngularVelocity;
            if (state.IsSleeping) body.Sleep();
            else body.WakeUp();
        }
        return entity;
    }

    private void OnEnable()
    {
        if (!_networkMirror && !All.Contains(this)) All.Add(this);
        IgnorePlayerCollisions(gameObject);
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        float lifetime = simulation != null && simulation.IsReplay
            ? simulation.DroppedWeaponLifetimeSeconds : _lifetimeSeconds;
        _expiresAt = GameplaySimulation.UnscaledTime(this) + lifetime;
    }

    private void Update()
    {
        if (_networkMirror) return;
        if (_isBeingDetonated || GameplaySimulation.UnscaledTime(this) < _expiresAt) return;
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (simulation != null && simulation.UsesLegacyTiming &&
            !GameplaySimulation.BeginStep(this, nameof(Update))) return;
        RemoveExpired();
    }

    private void LateUpdate()
    {
        if (_networkMirror)
        {
            UpdateRemotePose();
            return;
        }
        if (_networkId <= 0 || !_networkPoseTracking || !IsHostSessionActive() ||
            GameplaySimulation.IsReplay(this))
        {
            return;
        }
        float now = GameplaySimulation.UnscaledTime(this);
        if (now < _nextNetworkPoseTime)
        {
            return;
        }
        Vector3 position = transform.position;
        Quaternion rotation = transform.rotation;
        Vector3 scale = transform.localScale;
        if (!IsFiniteVector(position) || !IsFiniteVector(scale))
        {
            return;
        }
        bool changed = (position - _lastNetworkPosition).sqrMagnitude >
                NetworkPosePositionThreshold * NetworkPosePositionThreshold ||
            Quaternion.Angle(rotation, _lastNetworkRotation) > NetworkPoseRotationThreshold ||
            (scale - _lastNetworkScale).sqrMagnitude >
                NetworkPoseScaleThreshold * NetworkPoseScaleThreshold;
        if (!changed)
        {
            return;
        }
        MarkNetworkPoseSynced();
        _nextNetworkPoseTime = now + NetworkPoseInterval;
        NetworkPoseUpdated?.Invoke(this);
    }

    private void MarkNetworkPoseSynced()
    {
        _lastNetworkPosition = transform.position;
        _lastNetworkRotation = transform.rotation;
        _lastNetworkScale = transform.localScale;
        _networkPoseTracking = true;
        _nextNetworkPoseTime = 0f;
    }

    private void UpdateRemotePose()
    {
        if (!_hasRemotePose || Time.deltaTime <= 0f)
        {
            return;
        }
        float blend = 1f - Mathf.Exp(-NetworkPoseLerpSpeed * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, _remotePosePosition, blend);
        transform.rotation = Quaternion.Slerp(transform.rotation, _remotePoseRotation, blend);
    }

    private void SnapToNetworkPose(Vector3 position, Quaternion rotation, Vector3 scale)
    {
        _remotePosePosition = position;
        _remotePoseRotation = rotation;
        _remotePoseScale = scale;
        _hasRemotePose = true;
        transform.position = position;
        transform.rotation = rotation;
        transform.localScale = scale;
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    private void OnDestroy()
    {
        if (_networkId > 0 &&
            NetworkEntities.TryGetValue(_networkId, out DroppedEquipmentEntity existing) &&
            existing == this)
        {
            NetworkEntities.Remove(_networkId);
        }
    }

    private void RemoveExpired()
    {
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (simulation != null && !simulation.UsesLegacyTiming &&
            !GameplaySimulation.BeginStep(this, nameof(RemoveExpired))) return;
        Remove();
    }

    private void Remove()
    {
        if (!this) return;
        if (_networkId != 0 && !GameplaySimulation.IsReplay(this))
        {
            int removedId = _networkId;
            if (_networkMirror)
            {
                NetworkEntities.Remove(removedId);
            }
            _networkId = 0;
            if (_networkMirror)
            {
                if (IsClientSessionActive())
                {
                    NetworkRemoveRequested?.Invoke(removedId);
                }
            }
            else
            {
                NetworkRemoved?.Invoke(removedId);
            }
        }
        DiscardLocalInstance();
    }

    private void DiscardLocalInstance()
    {
        gameObject.SetActive(false);
        if (_resourceInstance && _resources) _resources.ReleaseInstance(gameObject);
        else Destroy(gameObject);
    }

    public static void ClearAll()
    {
        for (int i = All.Count - 1; i >= 0; i--)
        {
            if (All[i] && !GameplaySimulation.IsReplay(All[i]))
            {
                DroppedEquipmentEntity entity = All[i];
                All.RemoveAt(i);
                entity.Remove();
            }
        }
    }

    public static void ClearInScene(UnityEngine.SceneManagement.Scene scene)
    {
        if (!scene.IsValid())
        {
            return;
        }
        for (int i = All.Count - 1; i >= 0; i--)
        {
            DroppedEquipmentEntity entity = All[i];
            if (!entity || GameplaySimulation.GetScene(entity) != scene)
            {
                continue;
            }
            All.RemoveAt(i);
            entity.Remove();
        }
    }

    public bool CanInteract(GameObject interactor)
    {
        if (_isBeingPickedUp || _isBeingDetonated || !interactor || interactor.scene != gameObject.scene) return false;
        if (_isThrowable)
        {
            return interactor.TryGetComponent(out PlayerThrowableCtrl throwable) &&
                throwable.CanPickUpThrowable(
                    _throwableResourceId, _throwableCategory, _throwableCapacity);
        }
        if (!interactor.TryGetComponent(out PlayerWeaponWorldInteractionCtrl interactionCtrl)) return false;
        ResourceMgr resources = ResourceMgr.instance;
        if (!_category.HasValue && resources &&
            resources.TryGetLoaded(_weaponResourceId, out WeaponDefinitionSO definition) && definition)
            _category = definition.Basic.Category;
        return _category.HasValue ? interactionCtrl.CanPickUpWeapon(_category.Value) :
            !interactionCtrl.IsBusy && !interactionCtrl.IsWeaponPickupLocked;
    }

    public async void Interact(GameObject interactor)
    {
        if (_networkMirror && !IsClientLobbySessionActive())
        {
            return;
        }
        if (!CanInteract(interactor))
        {
            return;
        }

        _isBeingPickedUp = true;
        bool acquired;
        try
        {
            PlayerEquipmentGrantCtrl grant =
                PlayerEquipmentGrantCtrl.GetOrAdd(interactor);
            acquired = await GameplaySimulation.AwaitAsync(
                this,
                !_isThrowable
                    ? grant ? grant.GrantWeaponPickupAsync(
                        _weaponResourceId, _magazineAmmo, _reserveAmmo) : Task.FromResult(false)
                    : grant ? grant.GrantThrowablePickupAsync(_throwableResourceId) : Task.FromResult(false),
                "dropped_equipment.pickup");
        }
        catch (OperationCanceledException)
        {
            if (this) _isBeingPickedUp = false;
            return;
        }
        if (!this)
        {
            return;
        }

        if (acquired)
        {
            Remove();
            return;
        }

        _isBeingPickedUp = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        All.Clear();
        NetworkEntities.Clear();
        PendingRemovals.Clear();
        NetworkSpawned = null;
        NetworkRemoved = null;
        NetworkImpacted = null;
        NetworkImpactRequested = null;
        NetworkSpawnRequested = null;
        NetworkRemoveRequested = null;
        NetworkPoseUpdated = null;
        _nextNetworkId = 0;
        _remoteGeneration = 0;
    }

    public static DroppedEquipmentEntity Create(
        PlayerWeaponViewCtrl sourceView,
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        Vector3 position,
        Vector3 impulse)
    {
        if (!sourceView || !sourceView.ThirdPersonWeapon ||
            string.IsNullOrWhiteSpace(weaponResourceId))
        {
            return null;
        }

        return CreateFromModel(sourceView.ThirdPersonWeapon, weaponResourceId,
            magazineAmmo, reserveAmmo, position,
            sourceView.ThirdPersonWeapon.transform.rotation, impulse);
    }

    public static DroppedEquipmentEntity CreateFromModel(
        GameObject sourceModel,
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        Vector3 position,
        Quaternion rotation,
        Vector3 impulse,
        WeaponCategory? category = null,
        float lifetimeSeconds = DefaultLifetimeSeconds)
    {
        DroppedEquipmentEntity entity = CreateFromModel(sourceModel, weaponResourceId, magazineAmmo,
            reserveAmmo, position, rotation, impulse, true,
            lifetimeSeconds: lifetimeSeconds);
        if (entity) entity._category = category;
        return entity;
    }

    private static DroppedEquipmentEntity CreateFromModel(
        GameObject sourceModel,
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        Vector3 position,
        Quaternion rotation,
        Vector3 impulse,
        bool publishImmediately,
        Component owner = null,
        GameplaySimulationContext restoringContext = null,
        string restoredId = null,
        bool snapToGround = false,
        float lifetimeSeconds = DefaultLifetimeSeconds)
    {
        if (!sourceModel || string.IsNullOrWhiteSpace(weaponResourceId)) return null;
        GameObject dropped = Instantiate(sourceModel, position, rotation);
        dropped.SetActive(false);
        DroppedEquipmentEntity entity = ConfigureExistingModel(
            dropped, "掉落武器", position, rotation, impulse, 2f,
            false, string.Empty, default, 0, 1f, null, false,
            snapToGround, owner ? owner : sourceModel.transform, restoringContext, restoredId,
            lifetimeSeconds);
        if (entity)
        {
            entity._weaponResourceId = weaponResourceId;
            entity._magazineAmmo = Mathf.Max(0, magazineAmmo);
            entity._reserveAmmo = Mathf.Max(0, reserveAmmo);
            if (publishImmediately) entity.Publish();
        }
        return entity;
    }

    public static async Task<DroppedEquipmentEntity> CreateThrowableFromResourceAsync(
        string resourceId,
        ThrowableWeaponDefinitionSO definition,
        Component owner,
        Vector3 position,
        Quaternion rotation,
        bool publishImmediately = true,
        float lifetimeSeconds = DefaultLifetimeSeconds)
    {
        ResourceMgr resources = ResourceMgr.instance;
        if (!resources || !owner || !definition || string.IsNullOrWhiteSpace(resourceId) ||
            string.IsNullOrWhiteSpace(definition.ModelResourceId)) return null;

        GameObject dropped = null;
        try
        {
            dropped = await resources.InstantiateAsync(
                definition.ModelResourceId, position, rotation);
            if (!dropped || !owner || !owner.gameObject.activeInHierarchy)
            {
                if (dropped) resources.ReleaseInstance(dropped);
                return null;
            }
            dropped.SetActive(false);
            SceneManager.MoveGameObjectToScene(dropped, owner.gameObject.scene);
            DroppedEquipmentEntity entity = ConfigureExistingModel(
                dropped, "掉落投掷物", position, rotation, Vector3.zero, 0.35f,
                true, resourceId, definition.Category, definition.CarryCount,
                definition.ModelScale, resources, true, true, owner,
                lifetimeSeconds: lifetimeSeconds);
            if (!entity)
            {
                return null;
            }
            return !publishImmediately || entity.Publish() ? entity : null;
        }
        catch (Exception exception)
        {
            if (dropped) resources.ReleaseInstance(dropped);
            Debug.LogWarning("创建投掷物拾取实体失败：" + exception.Message, owner);
            return null;
        }
    }

    private static DroppedEquipmentEntity ConfigureExistingModel(
        GameObject dropped,
        string displayName,
        Vector3 position,
        Quaternion rotation,
        Vector3 impulse,
        float mass,
        bool isThrowable,
        string throwableResourceId,
        ThrowableCategory throwableCategory,
        int throwableCapacity,
        float modelScale,
        ResourceMgr resources,
        bool resourceInstance,
        bool snapToGround,
        Component owner = null,
        GameplaySimulationContext restoringContext = null,
        string restoredId = null,
        float lifetimeSeconds = DefaultLifetimeSeconds)
    {
        if (!dropped) return null;
        dropped.SetActive(false);
        dropped.name = displayName;
        dropped.transform.SetParent(null, true);
        dropped.transform.localScale *= Mathf.Max(0.01f, modelScale);
        dropped.transform.SetPositionAndRotation(position, rotation);
        if (restoringContext != null)
        {
            SceneManager.MoveGameObjectToScene(dropped, restoringContext.Scene);
            restoringContext.RegisterObject(restoredId, dropped);
        }
        else if (owner)
        {
            GameplaySimulation.RegisterSpawn(owner, dropped, "dropped_equipment");
        }

        WeaponBoneVisibilityCtrl[] visibilityControls =
            dropped.GetComponentsInChildren<WeaponBoneVisibilityCtrl>(true);
        for (int i = 0; i < visibilityControls.Length; i++)
            visibilityControls[i].HideConfiguredBonesNow();
        MonoBehaviour[] behaviours = dropped.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
            if (behaviours[i]) behaviours[i].enabled = false;
        Collider[] existingColliders = dropped.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < existingColliders.Length; i++)
            if (existingColliders[i]) existingColliders[i].enabled = false;

        Renderer[] renderers = dropped.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = default;
        bool hasModelBounds = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (!renderer || !renderer.enabled) continue;
            EncapsulateRendererBounds(dropped.transform, renderer, ref bounds, ref hasModelBounds);
        }
        if (!hasModelBounds)
        {
            if (resourceInstance && resources) resources.ReleaseInstance(dropped);
            else Destroy(dropped);
            return null;
        }

        BoxCollider collider = dropped.AddComponent<BoxCollider>();
        if (!IsFiniteVector(bounds.center) || !IsFiniteVector(bounds.size) ||
            bounds.size.x < 0f || bounds.size.y < 0f || bounds.size.z < 0f)
        {
            Debug.LogWarning("掉落物模型包围盒无效，已改用默认碰撞盒：" + displayName);
            bounds = new Bounds(Vector3.zero, new Vector3(0.5f, 0.2f, 0.25f));
        }
        else if (bounds.size.x > MaxDroppedBoundsSize || bounds.size.y > MaxDroppedBoundsSize ||
            bounds.size.z > MaxDroppedBoundsSize)
        {
            Debug.LogWarning("掉落物模型包围盒异常过大(" + bounds.size.x.ToString("F2") + "," +
                bounds.size.y.ToString("F2") + "," + bounds.size.z.ToString("F2") + ")，已裁剪：" + displayName);
            bounds.size = new Vector3(
                Mathf.Min(bounds.size.x, MaxDroppedBoundsSize),
                Mathf.Min(bounds.size.y, MaxDroppedBoundsSize),
                Mathf.Min(bounds.size.z, MaxDroppedBoundsSize));
        }
        collider.center = bounds.center;
        Vector3 lossyScale = dropped.transform.lossyScale;
        collider.size = new Vector3(
            Mathf.Max(0.08f / Mathf.Max(0.0001f, Mathf.Abs(lossyScale.x)), bounds.size.x),
            Mathf.Max(0.08f / Mathf.Max(0.0001f, Mathf.Abs(lossyScale.y)), bounds.size.y),
            Mathf.Max(0.08f / Mathf.Max(0.0001f, Mathf.Abs(lossyScale.z)), bounds.size.z));
        Rigidbody body = dropped.AddComponent<Rigidbody>();
        body.mass = IsFinite(mass) ? Mathf.Clamp(mass, 0.05f, 20f) : 1f;
        body.useGravity = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.maxAngularVelocity = 30f;
        if (!IsFiniteVector(impulse))
        {
            impulse = Vector3.zero;
        }
        else if (impulse.sqrMagnitude > MaxDroppedImpulse * MaxDroppedImpulse)
        {
            impulse = impulse.normalized * MaxDroppedImpulse;
        }

        DroppedEquipmentEntity entity = dropped.AddComponent<DroppedEquipmentEntity>();
        entity._isThrowable = isThrowable;
        entity._throwableResourceId = throwableResourceId;
        entity._throwableCategory = throwableCategory;
        entity._throwableCapacity = throwableCapacity;
        entity._pendingVelocity = impulse;
        entity._resources = resources;
        entity._resourceInstance = resourceInstance;
        entity._lifetimeSeconds = Mathf.Max(1f, lifetimeSeconds);
        WorldInteractable interactable = dropped.AddComponent<WorldInteractable>();
        interactable.Configure("拾取", GJInputAction.Interact, entity, 3.2f);
        IgnorePlayerCollisions(dropped);
        if (snapToGround && owner) PlaceOnGround(dropped.transform, collider, owner);
        return entity;
    }

    private static void PlaceOnGround(Transform dropped, Collider droppedCollider, Component owner)
    {
        CharacterController characterController = owner.GetComponent<CharacterController>();
        float feetHeight = characterController
            ? characterController.bounds.min.y + characterController.skinWidth
            : owner.transform.position.y;
        Vector3 origin = new Vector3(dropped.position.x, feetHeight + 0.25f, dropped.position.z);
        RaycastHit[] hits = Physics.RaycastAll(
            origin, Vector3.down, 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        RaycastHit nearest = default;
        float nearestDistance = float.PositiveInfinity;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider hitCollider = hits[i].collider;
            if (!hitCollider || hitCollider.transform == dropped ||
                hitCollider.transform.IsChildOf(dropped) ||
                hitCollider.transform == owner.transform ||
                hitCollider.transform.IsChildOf(owner.transform) ||
                hits[i].distance >= nearestDistance) continue;
            nearest = hits[i];
            nearestDistance = hits[i].distance;
        }
        if (!nearest.collider) return;
        BoxCollider boxCollider = droppedCollider as BoxCollider;
        if (!boxCollider) return;
        Vector3 scaledHalfSize = Vector3.Scale(
            boxCollider.size,
            new Vector3(
                Mathf.Abs(dropped.lossyScale.x),
                Mathf.Abs(dropped.lossyScale.y),
                Mathf.Abs(dropped.lossyScale.z))) * 0.5f;
        Vector3 centerOffset = dropped.TransformPoint(boxCollider.center) - dropped.position;
        float worldHalfHeight =
            Mathf.Abs(dropped.right.y) * scaledHalfSize.x +
            Mathf.Abs(dropped.up.y) * scaledHalfSize.y +
            Mathf.Abs(dropped.forward.y) * scaledHalfSize.z;
        float colliderBottomOffset = centerOffset.y - worldHalfHeight;
        Vector3 position = dropped.position;
        position.y = nearest.point.y - colliderBottomOffset + 0.025f;
        dropped.position = position;
    }

    public bool Publish()
    {
        if (!this) return false;
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (simulation != null && !simulation.IsPlayable && !simulation.IsBootstrapping)
        {
            return false;
        }
        bool replay = GameplaySimulation.IsReplay(this);
        if (!_networkMirror && _networkId == 0 && !replay && IsClientSessionActive())
        {
            RequestHostSpawn();
            DiscardLocalInstance();
            return true;
        }
        bool activated = false;
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
            activated = true;
            if (TryGetComponent(out Rigidbody body))
            {
                if (!IsFiniteVector(_pendingVelocity))
                {
                    _pendingVelocity = Vector3.zero;
                }
                else if (_pendingVelocity.sqrMagnitude > MaxDroppedImpulse * MaxDroppedImpulse)
                {
                    _pendingVelocity = _pendingVelocity.normalized * MaxDroppedImpulse;
                }
                _launchVelocity = _pendingVelocity;
                body.AddForce(_pendingVelocity, ForceMode.VelocityChange);
            }
            _pendingVelocity = Vector3.zero;
        }
        if (activated && !_networkMirror && _networkId == 0 && !replay && IsHostSessionActive())
        {
            _networkId = ++_nextNetworkId;
            NetworkSpawned?.Invoke(this);
            MarkNetworkPoseSynced();
        }
        return true;
    }

    private void RequestHostSpawn()
    {
        Vector3 velocity = _pendingVelocity;
        if (!IsFiniteVector(velocity))
        {
            velocity = Vector3.zero;
        }
        else if (velocity.sqrMagnitude > MaxDroppedImpulse * MaxDroppedImpulse)
        {
            velocity = velocity.normalized * MaxDroppedImpulse;
        }
        NetDroppedEquipmentMessage message = new NetDroppedEquipmentMessage(
            0, _isThrowable, _weaponResourceId, _magazineAmmo, _reserveAmmo,
            _throwableResourceId, (byte)_throwableCategory, _throwableCapacity,
            transform.position, transform.rotation, transform.localScale,
            velocity, _lifetimeSeconds, NetDroppedEquipmentKind.SpawnRequest);
        NetworkSpawnRequested?.Invoke(message);
    }

    private const string LobbySceneName = "Lobby";

    public static bool IsHostSessionActive()
    {
        NetworkMgr manager = NetworkMgr.Existing;
        if (manager == null || !manager.IsHost) return false;
        if (manager.State == NetworkState.InMatch) return true;
        return manager.IsInRoomLobby && IsLobbyScene();
    }

    public static bool IsClientSessionActive()
    {
        NetworkMgr manager = NetworkMgr.Existing;
        if (manager == null || !manager.IsClient) return false;
        if (manager.State == NetworkState.InMatch) return true;
        return manager.State == NetworkState.Lobby && IsLobbyScene();
    }

    public static bool IsClientLobbySessionActive()
    {
        NetworkMgr manager = NetworkMgr.Existing;
        return manager != null && manager.IsClient &&
            manager.State == NetworkState.Lobby && IsLobbyScene();
    }

    private static bool IsLobbyScene()
    {
        return SceneManager.GetActiveScene().name == LobbySceneName;
    }

    public static Task ApplyNetworkSpawnAsync(NetDroppedEquipmentMessage message)
    {
        return SpawnFromMessageAsync(message, true);
    }

    public static Task HostAcceptSpawnRequestAsync(NetDroppedEquipmentMessage message)
    {
        return SpawnFromMessageAsync(message, false);
    }

    private static async Task SpawnFromMessageAsync(NetDroppedEquipmentMessage message, bool mirror)
    {
        if (message == null)
        {
            return;
        }
        if (mirror)
        {
            if (message.NetworkId <= 0 || NetworkEntities.ContainsKey(message.NetworkId))
            {
                return;
            }
        }
        else if (!IsHostSessionActive())
        {
            return;
        }
        int generation = _remoteGeneration;
        if (mirror)
        {
            PendingRemovals.Remove(message.NetworkId);
        }
        ResourceMgr resources = ResourceMgr.instance;
        if (!resources)
        {
            return;
        }
        string modelResourceId = string.Empty;
        WeaponCategory? category = null;
        if (message.IsThrowable)
        {
            ThrowableWeaponDefinitionSO definition = null;
            try
            {
                definition = await resources.LoadAsync<ThrowableWeaponDefinitionSO>(
                    message.ThrowableResourceId);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("掉落投掷物定义加载失败：" + exception.Message);
            }
            if (definition)
            {
                modelResourceId = definition.ModelResourceId;
                resources.Release<ThrowableWeaponDefinitionSO>(message.ThrowableResourceId);
            }
        }
        else
        {
            WeaponDefinitionSO weaponData = null;
            try
            {
                weaponData = await resources.LoadAsync<WeaponDefinitionSO>(
                    message.WeaponResourceId);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("掉落武器定义加载失败：" + exception.Message);
            }
            if (weaponData)
            {
                modelResourceId = weaponData.Resources.WorldModelPrefabResourceId;
                category = weaponData.Basic.Category;
                resources.Release<WeaponDefinitionSO>(message.WeaponResourceId);
            }
        }
        if (string.IsNullOrWhiteSpace(modelResourceId))
        {
            return;
        }
        if (mirror)
        {
            if (generation != _remoteGeneration || !IsClientSessionActive() ||
                PendingRemovals.Remove(message.NetworkId))
            {
                return;
            }
        }
        else if (!IsHostSessionActive())
        {
            return;
        }
        GameObject dropped = null;
        try
        {
            dropped = await resources.InstantiateAsync(
                modelResourceId, message.Position, message.Rotation);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("掉落装备创建失败：" + exception.Message);
        }
        if (!dropped)
        {
            return;
        }
        if (mirror)
        {
            if (generation != _remoteGeneration || !IsClientSessionActive() ||
                PendingRemovals.Remove(message.NetworkId) ||
                NetworkEntities.ContainsKey(message.NetworkId))
            {
                resources.ReleaseInstance(dropped);
                return;
            }
        }
        else if (!IsHostSessionActive())
        {
            resources.ReleaseInstance(dropped);
            return;
        }
        dropped.SetActive(false);
        DroppedEquipmentEntity entity = ConfigureExistingModel(
            dropped, message.IsThrowable ? "掉落投掷物" : "掉落武器",
            message.Position, message.Rotation, Vector3.zero,
            message.IsThrowable ? 0.35f : 2f, message.IsThrowable,
            message.ThrowableResourceId, (ThrowableCategory)message.ThrowableCategory,
            message.ThrowableCapacity, 1f, resources, true, false,
            null, null, null, message.LifetimeSeconds);
        if (!entity)
        {
            return;
        }
        entity.transform.localScale = message.Scale;
        entity._weaponResourceId = message.WeaponResourceId;
        entity._magazineAmmo = Mathf.Max(0, message.MagazineAmmo);
        entity._reserveAmmo = Mathf.Max(0, message.ReserveAmmo);
        entity._category = category;
        entity._networkMirror = mirror;
        entity._launchVelocity = message.Velocity;
        if (mirror)
        {
            entity._networkId = message.NetworkId;
            NetworkEntities[message.NetworkId] = entity;
            entity.SnapToNetworkPose(message.Position, message.Rotation, message.Scale);
        }
        else
        {
            entity._networkId = ++_nextNetworkId;
        }
        entity.gameObject.SetActive(true);
        if (entity.TryGetComponent(out Rigidbody body))
        {
            if (mirror)
            {
                body.isKinematic = true;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            else
            {
                body.isKinematic = false;
                body.linearVelocity = message.Velocity;
                body.angularVelocity = Vector3.zero;
                body.WakeUp();
            }
        }
        if (!mirror)
        {
            NetworkSpawned?.Invoke(entity);
            entity.MarkNetworkPoseSynced();
        }
    }

    public static void ApplyNetworkRemoveRequest(int networkId)
    {
        if (networkId <= 0)
        {
            return;
        }
        for (int i = All.Count - 1; i >= 0; i--)
        {
            DroppedEquipmentEntity entity = All[i];
            if (entity && !entity._networkMirror && entity._networkId == networkId)
            {
                entity.Remove();
                return;
            }
        }
    }

    public static void HostSyncAll()
    {
        if (!IsHostSessionActive())
        {
            return;
        }
        DroppedEquipmentEntity[] snapshot = All.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
        {
            DroppedEquipmentEntity entity = snapshot[i];
            if (!entity || entity._networkMirror || !entity.isActiveAndEnabled ||
                GameplaySimulation.IsReplay(entity))
            {
                continue;
            }
            if (entity._networkId == 0)
            {
                entity._networkId = ++_nextNetworkId;
            }
            NetworkSpawned?.Invoke(entity);
            entity.MarkNetworkPoseSynced();
        }
    }

    public static void ClearLocalForClientSession()
    {
        DroppedEquipmentEntity[] snapshot = All.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
        {
            DroppedEquipmentEntity entity = snapshot[i];
            if (!entity || entity._networkMirror || GameplaySimulation.IsReplay(entity))
            {
                continue;
            }
            entity._networkId = 0;
            entity.Remove();
        }
    }

    public static void ApplyNetworkPose(int networkId, Vector3 position,
        Quaternion rotation, Vector3 scale)
    {
        if (networkId <= 0 || !IsFiniteVector(position) ||
            !IsFiniteVector(new Vector3(rotation.x, rotation.y, rotation.z)) ||
            !IsFinite(rotation.w) || !IsFiniteVector(scale) ||
            scale.x <= 0f || scale.y <= 0f || scale.z <= 0f)
        {
            return;
        }
        if (!NetworkEntities.TryGetValue(networkId, out DroppedEquipmentEntity entity) ||
            !entity || !entity._networkMirror)
        {
            return;
        }
        if (!entity._hasRemotePose)
        {
            entity.SnapToNetworkPose(position, rotation, scale);
            return;
        }
        entity._remotePosePosition = position;
        entity._remotePoseRotation = rotation;
        entity._remotePoseScale = scale;
        entity.transform.localScale = scale;
    }

    public static void ApplyNetworkRemove(int networkId)
    {
        if (networkId <= 0)
        {
            return;
        }
        if (NetworkEntities.TryGetValue(networkId, out DroppedEquipmentEntity entity))
        {
            NetworkEntities.Remove(networkId);
            if (entity)
            {
                entity._networkId = 0;
                entity.Remove();
            }
            return;
        }
        if (PendingRemovals.Count > 128)
        {
            PendingRemovals.Clear();
        }
        PendingRemovals.Add(networkId);
    }

    public static void ApplyNetworkImpact(int networkId, Vector3 direction, float impulse, Vector3 hitPoint)
    {
        if (networkId <= 0)
        {
            return;
        }
        if (!NetworkEntities.TryGetValue(networkId, out DroppedEquipmentEntity entity) ||
            !entity || !entity.isActiveAndEnabled || entity._isThrowable)
        {
            return;
        }
        if (!IsFiniteVector(direction) || !IsFiniteVector(hitPoint) || !IsFinite(impulse) ||
            impulse <= 0f)
        {
            return;
        }
    }

    public static void ApplyNetworkImpactRequest(int networkId, Vector3 direction,
        float impulse, Vector3 hitPoint)
    {
        if (networkId <= 0 || !IsHostSessionActive() ||
            !IsFiniteVector(direction) || !IsFiniteVector(hitPoint) || !IsFinite(impulse) ||
            impulse <= 0f)
        {
            return;
        }
        DroppedEquipmentEntity[] snapshot = All.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
        {
            DroppedEquipmentEntity entity = snapshot[i];
            if (!entity || entity._networkMirror || entity._networkId != networkId)
            {
                continue;
            }
            entity.ReceiveImpact(direction, impulse, hitPoint);
            return;
        }
    }

    public static void ClearRemote()
    {
        _remoteGeneration++;
        PendingRemovals.Clear();
        if (NetworkEntities.Count == 0)
        {
            return;
        }
        DroppedEquipmentEntity[] snapshot = new DroppedEquipmentEntity[NetworkEntities.Count];
        NetworkEntities.Values.CopyTo(snapshot, 0);
        NetworkEntities.Clear();
        for (int i = 0; i < snapshot.Length; i++)
        {
            DroppedEquipmentEntity entity = snapshot[i];
            if (!entity)
            {
                continue;
            }
            entity._networkId = 0;
            entity.Remove();
        }
    }

    private const float MaxDroppedBoundsSize = 2f;
    private const float MaxDroppedImpulse = 60f;
    private const float NetworkPoseInterval = 0.08f;
    private const float NetworkPosePositionThreshold = 0.02f;
    private const float NetworkPoseRotationThreshold = 1.5f;
    private const float NetworkPoseScaleThreshold = 0.005f;
    private const float NetworkPoseLerpSpeed = 30f;

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static bool IsFiniteVector(Vector3 value)
    {
        return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }

    public void DiscardPrepared()
    {
        if (gameObject.activeSelf) gameObject.SetActive(false);
        Remove();
    }

    private static void EncapsulateRendererBounds(
        Transform root,
        Renderer renderer,
        ref Bounds combined,
        ref bool hasBounds)
    {
        Bounds worldBounds = renderer.bounds;
        Vector3 center = worldBounds.center;
        Vector3 extents = worldBounds.extents;
        for (int x = -1; x <= 1; x += 2)
        {
            for (int y = -1; y <= 1; y += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 worldPoint = center + Vector3.Scale(
                        extents, new Vector3(x, y, z));
                    Vector3 rootPoint = root.InverseTransformPoint(worldPoint);
                    if (!hasBounds)
                    {
                        combined = new Bounds(rootPoint, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(rootPoint);
                    }
                }
            }
        }
    }

    public static void IgnorePlayerCollisions(GameObject droppedWeapon)
    {
        if (!droppedWeapon)
        {
            return;
        }

        Collider[] weaponColliders = droppedWeapon.GetComponentsInChildren<Collider>(true);
        IReadOnlyList<CharacterHealth> actors = CharacterHealth.Actors;
        for (int actorIndex = 0; actorIndex < actors.Count; actorIndex++)
        {
            CharacterHealth health = actors[actorIndex];
            if (!health || health.gameObject.scene != droppedWeapon.scene)
            {
                continue;
            }

            Collider[] characterColliders = health.GetComponentsInChildren<Collider>(true);
            for (int weaponIndex = 0; weaponIndex < weaponColliders.Length; weaponIndex++)
            {
                Collider weaponCollider = weaponColliders[weaponIndex];
                if (!weaponCollider)
                {
                    continue;
                }

                for (int characterIndex = 0;
                    characterIndex < characterColliders.Length;
                    characterIndex++)
                {
                    Collider characterCollider = characterColliders[characterIndex];
                    if (characterCollider)
                    {
                        Physics.IgnoreCollision(weaponCollider, characterCollider, true);
                    }
                }
            }
        }
    }

    private static bool IsWeaponModelRenderer(Renderer renderer, Transform root)
    {
        if (!renderer || !renderer.enabled)
        {
            return false;
        }
        for (Transform current = renderer.transform; current && current != root; current = current.parent)
        {
            if (!current.gameObject.activeSelf) return false;
        }

        return renderer is MeshRenderer || renderer is SkinnedMeshRenderer;
    }

    public static Task<DroppedEquipmentEntity> CreateFromResourceAsync(
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        WorldDropPlacement placement,
        bool publishImmediately = true,
        float lifetimeSeconds = DefaultLifetimeSeconds)
    {
        return CreateFromResourceAsync(weaponResourceId, magazineAmmo, reserveAmmo,
            placement, publishImmediately, null, lifetimeSeconds);
    }

    public static async Task<DroppedEquipmentEntity> CreateFromResourceAsync(
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        Vector3 position,
        Quaternion rotation,
        Vector3 impulse,
        float lifetimeSeconds = DefaultLifetimeSeconds)
    {
        return await CreateFromResourceAsync(weaponResourceId, magazineAmmo,
            reserveAmmo, WorldDropPlacement.Throw(position, rotation,
                Vector3.zero, impulse), true, lifetimeSeconds);
    }

    public static async Task<DroppedEquipmentEntity> CreateFromResourceAsync(
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        WorldDropPlacement placement,
        bool publishImmediately,
        Component owner,
        float lifetimeSeconds = DefaultLifetimeSeconds)
    {
        if (string.IsNullOrWhiteSpace(weaponResourceId))
        {
            return null;
        }

        ResourceMgr resources = ResourceMgr.instance;
        WeaponDefinitionSO weaponData = null;
        GameObject modelPrefab = null;
        string modelResourceId = string.Empty;
        try
        {
            weaponData = await GameplaySimulation.AwaitAsync(owner,
                resources.LoadAsync<WeaponDefinitionSO>(weaponResourceId), "dropped_weapon.data",
                abandoned =>
                {
                    if (abandoned) resources.Release<WeaponDefinitionSO>(weaponResourceId);
                });
            if (!weaponData)
            {
                return null;
            }

            modelResourceId = weaponData.Resources.WorldModelPrefabResourceId;
            modelPrefab = await GameplaySimulation.AwaitAsync(owner,
                resources.LoadAsync<GameObject>(modelResourceId), "dropped_weapon.model",
                abandoned =>
                {
                    if (abandoned) resources.Release<GameObject>(modelResourceId);
                });
            if (!modelPrefab)
            {
                return null;
            }

            Quaternion modelRotation = placement.Rotation * weaponData.Ik.WeaponRotationOffset;
            DroppedEquipmentEntity entity = CreateFromModel(
                modelPrefab,
                weaponResourceId,
                magazineAmmo,
                reserveAmmo,
                placement.Position,
                modelRotation,
                placement.Velocity,
                publishImmediately,
                owner,
                snapToGround: placement.Mode == WorldDropMode.Place,
                lifetimeSeconds: lifetimeSeconds);
            if (entity) entity._category = weaponData.Basic.Category;
            return entity;
        }
        finally
        {
            if (modelPrefab && !string.IsNullOrWhiteSpace(modelResourceId))
            {
                resources.Release<GameObject>(modelResourceId);
            }
            if (weaponData)
            {
                resources.Release<WeaponDefinitionSO>(weaponResourceId);
            }
        }
    }
}


