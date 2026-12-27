using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class WeaponProjectileCtrl : MonoBehaviour
{
    private const int HitBufferSize = 32;
    private const float MinimumDirectionMagnitude = 0.0001f;
    private const float BodyHitboxPreferenceTolerance = 0.75f;
    private static readonly List<WeaponProjectileCtrl> ActiveProjectiles =
        new List<WeaponProjectileCtrl>();

    [Header("弹丸曳光")]
    [SerializeField, Min(0.1f)] private float _tracerLength = 3f;
    [SerializeField, Min(0.001f)] private float _tracerWidth = 0.085f;
    [SerializeField, Min(0f)] private float _tracerFadeDuration = 0.06f;

    private readonly RaycastHit[] _hitBuffer = new RaycastHit[HitBufferSize];
    private readonly Collider[] _overlapBuffer = new Collider[HitBufferSize];

    private ParticleSystem[] _particleSystems;
    private LineRenderer _tracer;
    private float _tracerFadeRemaining;
    private Transform _ownerRoot;
    private PlayerInfo _instigator;
    private BulletImpactCtrl _impactCtrl;
    private LayerMask _hitMask;
    private Vector3 _direction;
    private float _speed;
    private float _radius;
    private float _maximumDistance;
    private float _travelledDistance;
    private float _closeDamage;
    private float _farDamage;
    private float _closeDamageRange;
    private float _farDamageRange;
    private float _headMultiplier;
    private float _upperBodyMultiplier;
    private float _lowerBodyMultiplier;
    private float _baseHitScore;
    private float _ragdollImpulse = 21f;
    private float _damageScorePerHealth;
    private float _weaponScoreFactor;
    private float _closeDistanceScoreFactor;
    private float _farDistanceScoreFactor;
    private float _killBonus;
    private string _sourceId;
    private string _sourceName;
    private string _sourceIconId;
    private WeaponCategory _sourceWeaponCategory;
    private DamageKillReason _launchKillReasons;
    private string _prefabResourceId;
    private bool _isFlying;
    private bool _visualOnly;

    public event Action<WeaponProjectileCtrl, Vector3> FlightFinished;

    private void Awake()
    {
        _particleSystems = GetComponentsInChildren<ParticleSystem>(true);
        PrepareTracer();
    }

    private void OnEnable()
    {
        if (!ActiveProjectiles.Contains(this)) ActiveProjectiles.Add(this);
        _tracerFadeRemaining = 0f;
        if (_tracer)
        {
            _tracer.enabled = false;
            _tracer.widthMultiplier = _tracerWidth;
        }
        RestartParticles();
    }

    private void Update()
    {
        if (!_isFlying)
        {
            UpdateTracerFade();
            return;
        }
        if (!GameplaySimulation.BeginStep(this, nameof(Update)))
        {
            return;
        }
        if (TryFindInitialOverlap(out Collider overlappingCollider))
        {
            ResolveHit(overlappingCollider.ClosestPoint(transform.position), overlappingCollider);
            FinishFlight();
            return;
        }

        float remainingDistance = _maximumDistance - _travelledDistance;
        float stepDistance = Mathf.Min(_speed * GameplaySimulation.DeltaTime(this), remainingDistance);
        if (stepDistance <= 0f)
        {
            FinishFlight();
            return;
        }

        if (TryFindNearestHit(stepDistance, out RaycastHit hit))
        {
            _travelledDistance += hit.distance;
            transform.position += _direction * hit.distance;
            RefreshTracer();
            ResolveHit(hit);
            FinishFlight();
            return;
        }

        transform.position += _direction * stepDistance;
        _travelledDistance += stepDistance;
        RefreshTracer();
        if (_travelledDistance >= _maximumDistance)
        {
            FinishFlight();
        }
    }

    private void OnDisable()
    {
        ActiveProjectiles.Remove(this);
        NotifyFlightFinished();
        _tracerFadeRemaining = 0f;
        if (_tracer)
        {
            _tracer.enabled = false;
        }
        StopParticles();
    }

    public static void SimulatePresentation(GameplaySimulationContext simulation)
    {
        if (simulation == null || !simulation.IsReplay || !simulation.AuthoritativeActorStates) return;
        for (int i = ActiveProjectiles.Count - 1; i >= 0; i--)
        {
            WeaponProjectileCtrl projectile = ActiveProjectiles[i];
            if (!projectile || !projectile._isFlying || GameplaySimulation.GetContext(projectile) != simulation) continue;
            simulation.ExecuteStep(simulation.GetObjectId(projectile.gameObject) + "|WeaponProjectileCtrl", nameof(Update));
        }
    }

    public void Initialize(
        WeaponDefinitionSO weaponData,
        PlayerInfo instigator,
        Transform ownerRoot,
        BulletImpactCtrl impactCtrl,
        LayerMask hitMask,
        Vector3 direction)
    {
        InitializeWithKillReasons(weaponData, instigator, ownerRoot, impactCtrl, hitMask, direction,
            DamageKillReason.None);
    }

    public void InitializeWithKillReasons(
        WeaponDefinitionSO weaponData,
        PlayerInfo instigator,
        Transform ownerRoot,
        BulletImpactCtrl impactCtrl,
        LayerMask hitMask,
        Vector3 direction,
        DamageKillReason launchKillReasons)
    {
        if (!weaponData || direction.sqrMagnitude <= MinimumDirectionMagnitude)
        {
            FinishFlight();
            return;
        }

        WeaponDamageData damage = weaponData.Damage;
        if (ownerRoot)
        {
            transform.SetParent(null, true);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(gameObject, ownerRoot.gameObject.scene);
            GameplaySimulation.GetContext(ownerRoot)?.RegisterSpawn(gameObject, ownerRoot, "projectile");
        }
        _ownerRoot = ownerRoot;
        _instigator = instigator;
        _impactCtrl = impactCtrl;
        _hitMask = hitMask;
        _direction = direction.normalized;
        _speed = Mathf.Max(0.01f, damage.ProjectileSpeed);
        _radius = Mathf.Max(0f, damage.ProjectileRadius);
        _maximumDistance = Mathf.Max(0f, damage.MaximumHitRange);
        _travelledDistance = 0f;
        _closeDamage = damage.CloseDamage;
        _farDamage = damage.FarDamage;
        _closeDamageRange = damage.CloseDamageRange;
        _farDamageRange = damage.FarDamageRange;
        _headMultiplier = damage.HeadMultiplier;
        _upperBodyMultiplier = damage.UpperBodyMultiplier;
        _lowerBodyMultiplier = damage.LowerBodyMultiplier;
        _baseHitScore = damage.BaseHitScore;
        _ragdollImpulse = weaponData.Basic.RagdollImpulse;
        _damageScorePerHealth = damage.DamageScorePerHealth;
        _weaponScoreFactor = damage.WeaponScoreFactor;
        _closeDistanceScoreFactor = damage.CloseDistanceScoreFactor;
        _farDistanceScoreFactor = damage.FarDistanceScoreFactor;
        _killBonus = damage.KillBonus;
        _sourceId = weaponData.Basic.WeaponId;
        _sourceName = weaponData.Basic.WeaponName;
        _sourceIconId = weaponData.Basic.SilhouetteResourceId;
        _sourceWeaponCategory = weaponData.Basic.Category;
        _launchKillReasons = launchKillReasons;
        _prefabResourceId = weaponData.Effects.TracerResourceId;
        transform.rotation = Quaternion.LookRotation(_direction, Vector3.up);
        _isFlying = _maximumDistance > 0f;

        if (!_isFlying)
        {
            FinishFlight();
        }
    }

    public static void ApplyRemoteFlight(
        Vector3 position,
        Vector3 direction,
        string resourceId,
        float speed,
        float maximumDistance)
    {
        ResourceMgr resources = ResourceMgr.instance;
        if (!resources || string.IsNullOrWhiteSpace(resourceId) ||
            direction.sqrMagnitude <= MinimumDirectionMagnitude ||
            speed <= 0f || maximumDistance <= 0f)
        {
            return;
        }
        _ = InstantiateRemoteFlightAsync(
            resources, position, direction.normalized, resourceId, speed, maximumDistance);
    }

    private static async Task InstantiateRemoteFlightAsync(
        ResourceMgr resources,
        Vector3 position,
        Vector3 direction,
        string resourceId,
        float speed,
        float maximumDistance)
    {
        GameObject instance;
        try
        {
            instance = await resources.InstantiateAsync(
                resourceId, position, Quaternion.LookRotation(direction, Vector3.up));
        }
        catch (Exception)
        {
            return;
        }
        if (!instance)
        {
            return;
        }
        if (!instance.TryGetComponent(out WeaponProjectileCtrl projectile))
        {
            resources.ReleaseInstance(instance);
            return;
        }
        projectile._visualOnly = true;
        projectile._prefabResourceId = resourceId;
        projectile._direction = direction;
        projectile._speed = speed;
        projectile._radius = 0f;
        projectile._maximumDistance = maximumDistance;
        projectile._travelledDistance = 0f;
        projectile._isFlying = true;
        projectile.RefreshTracer();
        projectile.StartCoroutine(
            projectile.ReleaseRemoteFlight(instance, Mathf.Min(4f, maximumDistance / speed + 0.3f)));
    }

    private IEnumerator ReleaseRemoteFlight(GameObject instance, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        if (!instance) yield break;
        if (ResourceMgr.instance) ResourceMgr.instance.ReleaseInstance(instance);
        else Destroy(instance);
    }

    public static bool HasActiveProjectiles(GameplaySimulationContext simulation)
    {
        for (int i = 0; i < ActiveProjectiles.Count; i++)
        {
            WeaponProjectileCtrl projectile = ActiveProjectiles[i];
            if (projectile && projectile.isActiveAndEnabled && projectile._isFlying && GameplaySimulation.GetContext(projectile) == simulation)
                return true;
        }
        return false;
    }

    public static List<WeaponProjectileSimulationState> CaptureSimulationStates(
        GameplaySimulationContext simulation)
    {
        List<WeaponProjectileSimulationState> result = new List<WeaponProjectileSimulationState>();
        for (int i = 0; i < ActiveProjectiles.Count; i++)
        {
            WeaponProjectileCtrl projectile = ActiveProjectiles[i];
            if (!projectile || !projectile.isActiveAndEnabled || !projectile._isFlying ||
                GameplaySimulation.GetContext(projectile) != simulation) continue;
            result.Add(new WeaponProjectileSimulationState
            {
                ObjectId = simulation.GetObjectId(projectile.gameObject),
                OwnerId = projectile._ownerRoot ? simulation.GetObjectId(projectile._ownerRoot.gameObject) : null,
                ImpactObjectId = projectile._impactCtrl ? simulation.GetObjectId(projectile._impactCtrl.gameObject) : null,
                PrefabResourceId = projectile._prefabResourceId,
                Position = projectile.transform.position,
                Direction = projectile._direction,
                HitMask = projectile._hitMask,
                Speed = projectile._speed,
                Radius = projectile._radius,
                MaximumDistance = projectile._maximumDistance,
                TravelledDistance = projectile._travelledDistance,
                CloseDamage = projectile._closeDamage,
                FarDamage = projectile._farDamage,
                CloseDamageRange = projectile._closeDamageRange,
                FarDamageRange = projectile._farDamageRange,
                HeadMultiplier = projectile._headMultiplier,
                UpperBodyMultiplier = projectile._upperBodyMultiplier,
                LowerBodyMultiplier = projectile._lowerBodyMultiplier,
                BaseHitScore = projectile._baseHitScore,
                RagdollImpulse = projectile._ragdollImpulse,
                HasRagdollImpulse = true,
                DamageScorePerHealth = projectile._damageScorePerHealth,
                WeaponScoreFactor = projectile._weaponScoreFactor,
                CloseDistanceScoreFactor = projectile._closeDistanceScoreFactor,
                FarDistanceScoreFactor = projectile._farDistanceScoreFactor,
                KillBonus = projectile._killBonus,
                SourceId = projectile._sourceId,
                SourceName = projectile._sourceName,
                SourceIconId = projectile._sourceIconId,
                SourceWeaponCategory = projectile._sourceWeaponCategory,
                KillReasons = projectile._launchKillReasons
            });
        }
        return result;
    }

    public static WeaponProjectileCtrl RestoreSimulationState(
        WeaponProjectileSimulationState state, GameplaySimulationContext simulation, GameObject prefab)
    {
        if (state == null || simulation == null || string.IsNullOrWhiteSpace(state.ObjectId) ||
            string.IsNullOrWhiteSpace(state.PrefabResourceId) ||
            state.Direction.sqrMagnitude <= MinimumDirectionMagnitude ||
            state.MaximumDistance <= state.TravelledDistance || state.Speed <= 0f)
            throw new ArgumentException("飞行弹丸快照无效。");
        GameObject owner = simulation.ResolveObject(state.OwnerId);
        if (!owner) throw new InvalidOperationException("找不到飞行弹丸所属角色：" + state.OwnerId);
        if (!prefab || !prefab.GetComponent<WeaponProjectileCtrl>())
            throw new InvalidOperationException("找不到飞行弹丸资源：" + state.PrefabResourceId);
        GameObject impactObject = simulation.ResolveObject(state.ImpactObjectId);
        if (!string.IsNullOrWhiteSpace(state.ImpactObjectId) &&
            (!impactObject || !impactObject.GetComponent<BulletImpactCtrl>()))
            throw new InvalidOperationException("找不到飞行弹丸命中呈现器：" + state.ImpactObjectId);
        GameObject instance = Instantiate(prefab, state.Position,
            Quaternion.LookRotation(state.Direction, Vector3.up), owner.transform);
        instance.transform.SetParent(null, true);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(instance, simulation.Scene);
        WeaponProjectileCtrl projectile = instance.GetComponent<WeaponProjectileCtrl>();
        projectile._ownerRoot = owner.transform;
        projectile._instigator = owner.GetComponent<PlayerInfo>();
        projectile._impactCtrl = impactObject ? impactObject.GetComponent<BulletImpactCtrl>() : null;
        projectile._prefabResourceId = state.PrefabResourceId;
        projectile._direction = state.Direction.normalized;
        projectile._hitMask = state.HitMask;
        projectile._speed = state.Speed;
        projectile._radius = state.Radius;
        projectile._maximumDistance = state.MaximumDistance;
        projectile._travelledDistance = state.TravelledDistance;
        projectile._closeDamage = state.CloseDamage;
        projectile._farDamage = state.FarDamage;
        projectile._closeDamageRange = state.CloseDamageRange;
        projectile._farDamageRange = state.FarDamageRange;
        projectile._headMultiplier = state.HeadMultiplier;
        projectile._upperBodyMultiplier = state.UpperBodyMultiplier;
        projectile._lowerBodyMultiplier = state.LowerBodyMultiplier;
        projectile._baseHitScore = state.BaseHitScore;
        projectile._ragdollImpulse = state.HasRagdollImpulse
            ? state.RagdollImpulse
            : 21f;
        projectile._damageScorePerHealth = state.DamageScorePerHealth;
        projectile._weaponScoreFactor = state.WeaponScoreFactor;
        projectile._closeDistanceScoreFactor = state.CloseDistanceScoreFactor;
        projectile._farDistanceScoreFactor = state.FarDistanceScoreFactor;
        projectile._killBonus = state.KillBonus;
        projectile._sourceId = state.SourceId;
        projectile._sourceName = state.SourceName;
        projectile._sourceIconId = state.SourceIconId;
        projectile._sourceWeaponCategory = state.SourceWeaponCategory;
        projectile._launchKillReasons = state.KillReasons;
        projectile._isFlying = true;
        simulation.RegisterObject(state.ObjectId, instance);
        instance.SetActive(true);
        projectile.RefreshTracer();
        simulation.RegisterPresentation(instance);
        return projectile;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        ActiveProjectiles.Clear();
    }

    private bool TryFindNearestHit(float distance, out RaycastHit nearestHit)
    {
        int hitCount = _radius > 0f
            ? GameplaySimulationPhysics.SphereCastNonAlloc(this,
                transform.position, _radius, _direction, _hitBuffer, distance,
                _hitMask, QueryTriggerInteraction.Collide)
            : GameplaySimulationPhysics.RaycastNonAlloc(this,
                transform.position, _direction, _hitBuffer, distance,
                _hitMask, QueryTriggerInteraction.Collide);
        int bodyIndex = -1;
        int targetIndex = -1;
        int worldIndex = -1;
        float bodyDistance = float.PositiveInfinity;
        float targetDistance = float.PositiveInfinity;
        float worldDistance = float.PositiveInfinity;
        nearestHit = default;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = _hitBuffer[i];
            if (!CanHitCollider(hit.collider, _ownerRoot))
            {
                continue;
            }

            if (hit.collider.TryGetComponent(out BodyHitbox _))
            {
                if (hit.distance < bodyDistance)
                {
                    bodyIndex = i;
                    bodyDistance = hit.distance;
                }
                continue;
            }

            if (hit.collider.GetComponentInParent<CharacterHealth>())
            {
                if (hit.distance < targetDistance)
                {
                    targetIndex = i;
                    targetDistance = hit.distance;
                }
                continue;
            }

            if (hit.distance < worldDistance)
            {
                worldIndex = i;
                worldDistance = hit.distance;
            }
        }

        if (bodyIndex >= 0 &&
            bodyDistance <= worldDistance &&
            bodyDistance <= targetDistance + BodyHitboxPreferenceTolerance)
        {
            nearestHit = _hitBuffer[bodyIndex];
        }
        else if (targetIndex >= 0 && targetDistance <= worldDistance)
        {
            nearestHit = _hitBuffer[targetIndex];
        }
        else if (worldIndex >= 0)
        {
            nearestHit = _hitBuffer[worldIndex];
        }

        return nearestHit.collider;
    }

    public static bool CanHitCollider(Collider hitCollider, Transform ownerRoot)
    {
        if (!hitCollider || (ownerRoot && hitCollider.transform.IsChildOf(ownerRoot)))
        {
            return false;
        }

        return !hitCollider.isTrigger || hitCollider.GetComponent<BodyHitbox>() ||
            hitCollider.GetComponentInParent<CharacterHealth>() ||
            hitCollider.GetComponentInParent<DroppedEquipmentEntity>() ||
            hitCollider.GetComponentInParent<ThrowableEffectBase>();
    }

    private bool TryFindInitialOverlap(out Collider overlappingCollider)
    {
        int count = GameplaySimulationPhysics.OverlapSphereNonAlloc(this,
            transform.position, Mathf.Max(0.001f, _radius), _overlapBuffer,
            _hitMask, QueryTriggerInteraction.Collide);
        Collider body = null;
        Collider character = null;
        overlappingCollider = null;
        for (int i = 0; i < count; i++)
        {
            Collider candidate = _overlapBuffer[i];
            if (!CanHitCollider(candidate, _ownerRoot))
            {
                continue;
            }
            if (candidate.TryGetComponent(out BodyHitbox _))
            {
                body = candidate;
            }
            else if (candidate.GetComponentInParent<CharacterHealth>())
            {
                character = candidate;
            }
            else
            {
                overlappingCollider = candidate;
                return true;
            }
        }

        overlappingCollider = body ? body : character;
        return overlappingCollider;
    }

    private void ResolveHit(RaycastHit hit)
    {
        ResolveHit(hit.point, hit.normal, hit.collider);
    }

    private void ResolveHit(Vector3 hitPoint, Collider hitCollider)
    {
        ResolveHit(hitPoint, -_direction, hitCollider);
    }

    private void ResolveHit(Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider)
    {
        if (!hitCollider || _visualOnly) return;
        DroppedEquipmentEntity droppedEquipment = hitCollider.GetComponentInParent<DroppedEquipmentEntity>();
        if (droppedEquipment)
        {
            droppedEquipment.ReceiveImpact(_direction, _ragdollImpulse, hitPoint, _instigator);
            return;
        }

        ThrowableEffectBase throwableEffect = hitCollider.GetComponentInParent<ThrowableEffectBase>();
        if (throwableEffect)
        {
            throwableEffect.DetonateFromImpact();
            return;
        }

        if (ResolveCharacterHit(hitCollider, hitPoint))
        {
            return;
        }

        if (_impactCtrl && !_visualOnly)
        {
            _impactCtrl.ShowImpact(hitCollider, hitPoint, hitNormal);
        }
    }

    private bool ResolveCharacterHit(Collider hitCollider, Vector3 hitPoint)
    {
        if (_visualOnly)
        {
            return true;
        }
        DamageRequest request = CreateDamageRequest(hitPoint);
        if (hitCollider.TryGetComponent(out BodyHitbox bodyHitbox))
        {
            bodyHitbox.ReceiveHit(request, GetBodyDamageMultiplier(bodyHitbox.BodyPart));
            return true;
        }

        CharacterHealth target = hitCollider.GetComponentInParent<CharacterHealth>();
        if (target)
        {
            request.Target = target;
            request.BodyPart = BodyPart.UpperBody;
            request.BodyDamageFactor = _upperBodyMultiplier;
            CombatDamage.Apply(request);
            return true;
        }

        return false;
    }

    private float GetBodyDamageMultiplier(BodyPart bodyPart)
    {
        switch (bodyPart)
        {
            case BodyPart.Head:
                return _headMultiplier;
            case BodyPart.LowerBody:
                return _lowerBodyMultiplier;
            default:
                return _upperBodyMultiplier;
        }
    }

    private DamageRequest CreateDamageRequest(Vector3 hitPoint)
    {
        float damage = GetDistanceValue(
            _travelledDistance,
            _closeDamageRange,
            _farDamageRange,
            _closeDamage,
            _farDamage);
        DamageRequest request = new DamageRequest(null, damage);
        request.Instigator = _instigator;
        request.SourceId = _sourceId;
        request.SourceName = _sourceName;
        request.SourceIconId = _sourceIconId;
        request.SourceWeaponCategory = _sourceWeaponCategory;
        request.RagdollImpulse = _ragdollImpulse;
        request.KillReasons = _launchKillReasons;
        request.HitDistance = _travelledDistance;
        request.BaseHitScore = _baseHitScore;
        request.DamageScorePerHealth = _damageScorePerHealth;
        request.WeaponScoreFactor = _weaponScoreFactor;
        request.DistanceScoreFactor = GetDistanceValue(
            _travelledDistance,
            _closeDamageRange,
            _farDamageRange,
            _closeDistanceScoreFactor,
            _farDistanceScoreFactor);
        request.KillBonus = _killBonus;
        request.HitPoint = hitPoint;
        request.HitDirection = _direction;
        return request;
    }

    private static float GetDistanceValue(
        float distance,
        float closeRange,
        float farRange,
        float closeValue,
        float farValue)
    {
        if (farRange <= closeRange)
        {
            return distance <= closeRange ? closeValue : farValue;
        }

        float progress = Mathf.InverseLerp(closeRange, farRange, distance);
        return Mathf.Lerp(closeValue, farValue, progress);
    }

    private void RestartParticles()
    {
        if (_particleSystems == null)
        {
            return;
        }

        for (int i = 0; i < _particleSystems.Length; i++)
        {
            _particleSystems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _particleSystems[i].Play(true);
        }
    }

    private void StopParticles()
    {
        if (_particleSystems == null)
        {
            return;
        }

        for (int i = 0; i < _particleSystems.Length; i++)
        {
            _particleSystems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    private void FinishFlight()
    {
        NotifyFlightFinished();
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (_tracer && _tracer.enabled && _tracerFadeDuration > 0f &&
            (simulation == null || !simulation.PresentationSuppressed))
        {
            _tracerFadeRemaining = _tracerFadeDuration;
            for (int i = 0; i < _particleSystems.Length; i++)
            {
                _particleSystems[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            return;
        }

        gameObject.SetActive(false);
    }

    private void NotifyFlightFinished()
    {
        if (!_isFlying)
        {
            return;
        }

        _isFlying = false;
        FlightFinished?.Invoke(this, transform.position);
    }

    private void PrepareTracer()
    {
        ParticleSystemRenderer particleRenderer = GetComponentInChildren<ParticleSystemRenderer>(true);
        if (!particleRenderer || !particleRenderer.sharedMaterial)
        {
            return;
        }

        _tracer = gameObject.AddComponent<LineRenderer>();
        _tracer.sharedMaterial = particleRenderer.sharedMaterial;
        _tracer.useWorldSpace = false;
        _tracer.positionCount = 3;
        _tracer.textureMode = LineTextureMode.Stretch;
        _tracer.widthMultiplier = _tracerWidth;
        _tracer.widthCurve = AnimationCurve.Linear(0f, 0.15f, 1f, 1f);
        _tracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _tracer.receiveShadows = false;
        _tracer.allowOcclusionWhenDynamic = false;
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.68f, 0.12f), 0f),
                new GradientColorKey(new Color(1f, 0.92f, 0.58f), 0.55f),
                new GradientColorKey(Color.white, 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(1f, 0.35f),
                new GradientAlphaKey(1f, 1f)
            });
        _tracer.colorGradient = gradient;
        _tracer.enabled = false;
    }

    private void RefreshTracer()
    {
        if (!_tracer)
        {
            return;
        }

        float length = Mathf.Min(_tracerLength, _travelledDistance);
        _tracer.SetPosition(0, Vector3.back * length);
        _tracer.SetPosition(1, Vector3.back * length * 0.45f);
        _tracer.SetPosition(2, Vector3.zero);
        _tracer.enabled = length > 0.001f;
    }

    private void UpdateTracerFade()
    {
        if (_tracerFadeRemaining <= 0f)
        {
            return;
        }

        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (simulation != null && simulation.PresentationSuppressed)
        {
            gameObject.SetActive(false);
            return;
        }
        _tracerFadeRemaining = Mathf.Max(0f, _tracerFadeRemaining - Time.unscaledDeltaTime);
        float alpha = _tracerFadeRemaining / _tracerFadeDuration;
        _tracer.widthMultiplier = _tracerWidth * alpha;
        if (_tracerFadeRemaining <= 0f)
        {
            gameObject.SetActive(false);
        }
    }
}
