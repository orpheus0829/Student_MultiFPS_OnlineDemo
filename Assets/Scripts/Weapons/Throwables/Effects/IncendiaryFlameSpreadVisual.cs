using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Profiling;

[DisallowMultipleComponent]
public sealed class IncendiaryFlameSpreadVisual : MonoBehaviour
{
    private static readonly ProfilerMarker UpdateMarker =
        new ProfilerMarker("GunDemo.IncendiaryFlame.Update");
    private static readonly ProfilerMarker SpawnMarker =
        new ProfilerMarker("GunDemo.IncendiaryFlame.Spawn");
    private static readonly ProfilerMarker GroundCheckMarker =
        new ProfilerMarker("GunDemo.IncendiaryFlame.GroundCheck");
    private const int FlameSpawnBudgetPerFrame = 12;

    private struct SpreadCandidate
    {
        public Vector3 Offset;
        public float SpawnDelay;
        public bool Spawned;
    }

    private struct FlameInstance
    {
        public GameObject Object;
        public Transform Transform;
        public Vector3 TargetScale;
        public float Age;
        public float Lifetime;
        public float RotationSpeed;
    }

    private readonly List<FlameInstance> _flames = new List<FlameInstance>(128);
    private readonly RaycastHit[] _groundHits = new RaycastHit[16];
    private readonly RaycastHit[] _blockerHits = new RaycastHit[16];
    private readonly List<SpreadCandidate> _spreadCandidates =
        new List<SpreadCandidate>(256);
    private ResourceScope _resources;
    private GameObject _flamePrefab;
    private ObjectPool _pool;
    private IncendiaryBottleDefinitionSO _definition;
    private float _startedAt;
    private System.Random _random;
    private float _spreadDistance;
    private float _elapsed;
    private bool _centerSpawned;
    private bool _initialized;
    private bool _airburst;
    private int _spawnBudgetFrame = -1;
    private int _flamesSpawnedThisFrame;

    public void Initialize(IncendiaryBottleDefinitionSO definition, Component owner)
    {
        _definition = definition;
        _startedAt = GameplaySimulation.Time(owner);
        _random = new System.Random(definition ? definition.FlameRandomSeed : 1729);
        _initialized = definition;
        _spreadDistance = 0f;
        _centerSpawned = false;
        _spreadCandidates.Clear();
        if (_initialized)
        {
            BuildSpreadCandidates();
            _resources = new ResourceScope(ResourceMgr.instance);
            _ = LoadFlamePrefabAsync();
        }
    }

    public void InitializeAirburst(IncendiaryBottleDefinitionSO definition, Component owner)
    {
        _airburst = true;
        Initialize(definition, owner);
    }

    private async Task LoadFlamePrefabAsync()
    {
        try
        {
            if (!_definition || string.IsNullOrWhiteSpace(_definition.FlameVisualResourceId))
            {
                return;
            }
            _flamePrefab = await _resources.LoadAsync<GameObject>(
                _definition.FlameVisualResourceId);
            if (!this || !_flamePrefab)
            {
                return;
            }
            _pool = ObjectPool.instance;
        }
        catch (Exception exception)
        {
            if (this)
            {
                Debug.LogWarning($"{name} 无法加载火焰特效：{exception.Message}", this);
            }
        }
    }

    private void Update()
    {
        using (UpdateMarker.Auto())
        {
            if (!_initialized || !_definition)
            {
                return;
            }

            float delta = Mathf.Max(0f, GameplaySimulation.Time(this) - _startedAt - _elapsed);
            _elapsed += delta;
            TrySpawnFlames();
            UpdateFlames(delta);
        }
    }

    public void SetSpreadRadius(float radius)
    {
        if (!_definition)
        {
            return;
        }

        _spreadDistance = Mathf.Clamp(radius, 0f, _definition.EffectRadius);
    }

    private void TrySpawnFlames()
    {
        using (SpawnMarker.Auto())
        {
            if (!_flamePrefab || !_pool || _flames.Count >= _definition.TargetFlameCount)
            {
                return;
            }

            if (_spawnBudgetFrame != Time.frameCount)
            {
                _spawnBudgetFrame = Time.frameCount;
                _flamesSpawnedThisFrame = 0;
            }

            if (_airburst)
            {
                if (!_centerSpawned && _elapsed < 1f)
                {
                    _centerSpawned = true;
                    SpawnFlame(transform.position, 1f - _elapsed);
                }
                return;
            }
            if (_elapsed >= _definition.BurnDuration) return;

            if (!_centerSpawned &&
                TryFindGround(Vector3.zero, 0f, out Vector3 centerPoint))
            {
                _centerSpawned = true;
                SpawnFlame(centerPoint);
            }

            for (int i = 0; i < _spreadCandidates.Count &&
                _flames.Count < _definition.TargetFlameCount; i++)
            {
                if (_flamesSpawnedThisFrame >= FlameSpawnBudgetPerFrame)
                {
                    break;
                }

                SpreadCandidate candidate = _spreadCandidates[i];
                float distance = candidate.Offset.magnitude;
                if (candidate.Spawned || distance > _spreadDistance ||
                    _elapsed < candidate.SpawnDelay)
                {
                    continue;
                }

                candidate.Spawned = true;
                _spreadCandidates[i] = candidate;
                Vector3 direction = candidate.Offset / Mathf.Max(distance, 0.0001f);
                if (TryFindGround(direction, distance, out Vector3 point))
                {
                    SpawnFlame(point);
                }
            }
        }
    }

    private void BuildSpreadCandidates()
    {
        _spreadCandidates.Clear();
        int candidateCount = Mathf.Max(0, _definition.TargetFlameCount - 1);
        Vector2 interval = _definition.FlameSpawnIntervalRange;
        for (int i = 0; i < candidateCount; i++)
        {
            float angle = NextFloat(0f, Mathf.PI * 2f);
            float radius = Mathf.Sqrt((float)_random.NextDouble()) *
                _definition.EffectRadius;
            Vector3 offset = new Vector3(
                Mathf.Cos(angle) * radius,
                0f,
                Mathf.Sin(angle) * radius);
            float delay = NextFloat(interval.x, interval.y) /
                _definition.FlameDensity;
            _spreadCandidates.Add(new SpreadCandidate
            {
                Offset = offset,
                SpawnDelay = delay,
                Spawned = false
            });
        }
    }
    private bool TryFindGround(Vector3 direction, float distance, out Vector3 point)
    {
        using (GroundCheckMarker.Auto())
        {
            point = default;
            Vector3 start = transform.position;
            Vector3 target = start + direction * distance;
            Vector3 rayStart = new Vector3(target.x, start.y + 4f, target.z);
            int count = GameplaySimulationPhysics.RaycastNonAlloc(
                this, rayStart,
                Vector3.down,
                _groundHits,
                12f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            RaycastHit ground = default;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _groundHits[i];
                if (!hit.collider || hit.transform == transform ||
                    hit.transform.IsChildOf(transform) || hit.normal.y < 0.35f ||
                    hit.distance >= nearest ||
                    Mathf.Abs(hit.point.y - start.y) > _definition.FlameHeightTolerance)
                {
                    continue;
                }
                nearest = hit.distance;
                ground = hit;
            }
            if (!ground.collider)
            {
                return false;
            }

            Vector3 horizontalStart = start + Vector3.up * 0.12f;
            Vector3 horizontal = new Vector3(
                ground.point.x - start.x,
                0f,
                ground.point.z - start.z);
            float horizontalDistance = horizontal.magnitude;
            if (horizontalDistance > 0.05f)
            {
                int blockerCount = GameplaySimulationPhysics.RaycastNonAlloc(
                    this, horizontalStart,
                    horizontal / horizontalDistance,
                    _blockerHits,
                    horizontalDistance,
                    Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);
                for (int i = 0; i < blockerCount; i++)
                {
                    RaycastHit hit = _blockerHits[i];
                    if (hit.collider && hit.transform != transform &&
                        !hit.transform.IsChildOf(transform) && hit.normal.y < 0.55f &&
                        hit.distance < horizontalDistance - 0.08f)
                    {
                        return false;
                    }
                }
            }

            point = ground.point + Vector3.up * 0.01f;
            return true;
        }
    }

    private void SpawnFlame(Vector3 position, float lifetimeOverride = -1f)
    {
        GameObject flame = _pool.Spawn(
            _flamePrefab,
            position,
            Quaternion.Euler(0f, NextFloat(0f, 360f), 0f));
        if (!flame)
        {
            return;
        }

        flame.transform.SetParent(null, true);
        flame.transform.localScale = Vector3.zero;
        float scale = NextFloat(0.85f, 1.15f);
        Vector3 targetScale = _flamePrefab.transform.localScale * scale;
        float lifetime = lifetimeOverride > 0f
            ? lifetimeOverride
            : Mathf.Max(0.1f, _definition.BurnDuration - _elapsed);
        _flames.Add(new FlameInstance
        {
            Object = flame,
            Transform = flame.transform,
            TargetScale = targetScale,
            Age = 0f,
            Lifetime = lifetime,
            RotationSpeed = NextFloat(-25f, 25f)
        });
        _flamesSpawnedThisFrame++;
        ThrowableEffectLifetime.Attach(
            flame,
            lifetime + 1f,
            this,
            "throwable_incendiary_flame",
            true);
    }

    private void UpdateFlames(float delta)
    {
        for (int i = _flames.Count - 1; i >= 0; i--)
        {
            FlameInstance flame = _flames[i];
            if (!flame.Object)
            {
                _flames.RemoveAt(i);
                continue;
            }

            flame.Age += delta;
            float grow = Mathf.Clamp01(flame.Age * _definition.FlameGrowthSpeed);
            float remaining = flame.Lifetime - flame.Age;
            float shrink = remaining < 0.6f
                ? Mathf.Clamp01(remaining * _definition.FlameShrinkSpeed)
                : 1f;
            flame.Transform.localScale = Vector3.Scale(
                flame.TargetScale,
                Vector3.one * grow * shrink);
            flame.Transform.Rotate(
                0f,
                flame.RotationSpeed * delta,
                0f,
                Space.Self);
            _flames[i] = flame;
            if (remaining <= 0f)
            {
                ThrowableEffectLifetime lifetime =
                    flame.Object.GetComponent<ThrowableEffectLifetime>();
                if (lifetime)
                {
                    lifetime.Expire();
                }
                else
                {
                    _pool.Despawn(flame.Object);
                }
                _flames.RemoveAt(i);
            }
        }
    }

    private float NextFloat(float min, float max)
    {
        return min + (float)_random.NextDouble() * (max - min);
    }

    private void OnDisable()
    {
        for (int i = 0; i < _flames.Count; i++)
        {
            if (_flames[i].Object)
            {
                _flames[i].Object.transform.SetParent(null, true);
                _pool?.Despawn(_flames[i].Object);
            }
        }
        _flames.Clear();
        _resources?.Dispose();
        _resources = null;
    }
}


