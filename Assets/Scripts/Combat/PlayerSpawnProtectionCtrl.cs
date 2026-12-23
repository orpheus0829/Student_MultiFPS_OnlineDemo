using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerSpawnProtectionCtrl : MonoBehaviour
{
    private static readonly int RippleHitsId = Shader.PropertyToID("_RippleHits");
    private static readonly int RippleHitCountId = Shader.PropertyToID("_RippleHitCount");
    private const int MaxConcurrentRipples = 32;
    private const float HitRippleDuration = 1f;

    [Header("视觉挂点")]
    [SerializeField, InspectorName("泡泡挂点")] private Transform _visualAnchor;

    private CharacterHealth _health;
    private PlayerSpawnZone _sourceZone;
    private SpawnProtectionPolicy _policy;
    private GameObject _visualInstance;
    private Renderer _bubbleRenderer;
    private MaterialPropertyBlock _properties;
    private readonly Vector3[] _rippleDirections = new Vector3[MaxConcurrentRipples];
    private readonly float[] _rippleStartedAt = new float[MaxConcurrentRipples];
    private readonly Vector4[] _shaderRippleHits = new Vector4[MaxConcurrentRipples];
    private bool _isProtected;
    private bool _wasInsideZone;
    private float _expiresAt;

    public bool IsProtected
    {
        get { return _isProtected && _health && !_health.IsDead; }
    }

    public GameObject VisualInstance { get { return _visualInstance; } }
    public PlayerSpawnZone SourceZone { get { return _sourceZone; } }

    public MatchReplaySpawnProtection CaptureSimulationState()
    {
        return new MatchReplaySpawnProtection
        {
            Enabled = IsProtected,
            ZoneId = _sourceZone ? GameplaySimulation.GetObjectId(_sourceZone.gameObject) : string.Empty,
            HoldWhileInside = _policy.HoldWhileInsideSpawnZone,
            Duration = _policy.Duration,
            ExitGraceDuration = _policy.ExitGraceDuration,
            RemainingTime = float.IsPositiveInfinity(_expiresAt) ? -1f :
                Mathf.Max(0f, _expiresAt - GameplaySimulation.Time(this))
        };
    }

    public void RestoreSimulationState(MatchReplaySpawnProtection state)
    {
        if (state == null || !state.Enabled)
        {
            Revoke();
            return;
        }
        GameObject zoneObject = GameplaySimulation.ResolveObject(this, state.ZoneId);
        PlayerSpawnZone zone = zoneObject ? zoneObject.GetComponent<PlayerSpawnZone>() : null;
        if (!zone)
        {
            throw new System.InvalidOperationException("回放缺少出生保护区域：" + state.ZoneId);
        }
        if (!zone.SpawnProtectionVisualPrefab)
        {
            throw new System.InvalidOperationException("回放出生保护区域缺少视觉资源：" + state.ZoneId);
        }
        if (!_health || _health.IsDead)
        {
            throw new System.InvalidOperationException("回放出生保护要求角色已复活：" +
                GameplaySimulation.GetObjectId(gameObject));
        }
        if (!Grant(zone, new SpawnProtectionPolicy(true, state.HoldWhileInside,
            state.Duration, state.ExitGraceDuration), zone.SpawnProtectionVisualPrefab))
        {
            throw new System.InvalidOperationException("回放出生保护恢复失败：" + state.ZoneId);
        }
        _expiresAt = state.RemainingTime < 0f ? float.PositiveInfinity :
            GameplaySimulation.Time(this) + state.RemainingTime;
    }

    private void Awake()
    {
        TryGetComponent(out _health);
        if (!_visualAnchor)
        {
            Transform existing = transform.Find("SpawnProtectionAnchor");
            _visualAnchor = existing ? existing : transform;
        }
        _properties = new MaterialPropertyBlock();
    }

    private void OnEnable()
    {
        if (!_health) TryGetComponent(out _health);
        if (_health) _health.Died += HandleDied;
    }

    private void OnDisable()
    {
        if (_health) _health.Died -= HandleDied;
        Revoke();
    }

    private void Update()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(Update)))
        {
            return;
        }
        if (!_isProtected)
        {
            return;
        }
        if (!_health || _health.IsDead)
        {
            Revoke();
            return;
        }

        if (_policy.HoldWhileInsideSpawnZone && _sourceZone)
        {
            bool inside = _sourceZone.Contains(transform.position);
            if (inside)
            {
                _wasInsideZone = true;
                _expiresAt = float.PositiveInfinity;
            }
            else if (_wasInsideZone)
            {
                _wasInsideZone = false;
                _expiresAt = GameplaySimulation.Time(this) + _policy.ExitGraceDuration;
            }
        }

        if (GameplaySimulation.Time(this) >= _expiresAt)
        {
            Revoke();
            return;
        }

        UpdateHitRipple();
    }

    public bool Grant(
        PlayerSpawnZone sourceZone,
        SpawnProtectionPolicy policy,
        GameObject visualPrefab)
    {
        Revoke();
        if (!policy.Enabled || !sourceZone || !visualPrefab || !_health || _health.IsDead)
        {
            return false;
        }

        _sourceZone = sourceZone;
        _policy = policy;
        _isProtected = true;
        _wasInsideZone = policy.HoldWhileInsideSpawnZone &&
            sourceZone.Contains(transform.position);
        _expiresAt = _wasInsideZone
            ? float.PositiveInfinity
            : GameplaySimulation.Time(this) + (policy.HoldWhileInsideSpawnZone
                ? policy.ExitGraceDuration
                : policy.Duration);

        Transform parent = _visualAnchor ? _visualAnchor : transform;
        _visualInstance = Instantiate(visualPrefab, parent, false);
        _visualInstance.name = visualPrefab.name;
        _bubbleRenderer = _visualInstance.GetComponentInChildren<Renderer>(true);
        ClearHitRipples();
        GameplaySimulation.RecordOperation(this, new GameplayOperation
        {
            Kind = GameplayOperationKind.SpawnProtection,
            Protection = CaptureSimulationState()
        });
        return true;
    }

    public void Revoke()
    {
        _isProtected = false;
        _wasInsideZone = false;
        _expiresAt = 0f;
        ClearHitRipples(false);
        _sourceZone = null;
        _bubbleRenderer = null;
        if (_visualInstance)
        {
            Destroy(_visualInstance);
            _visualInstance = null;
        }
    }

    public void NotifyProtectedHit(DamageRequest request)
    {
        if (!IsProtected || !_bubbleRenderer || request == null)
        {
            return;
        }

        Vector3 localDirection;
        if (!TryCalculateBubbleImpactDirection(request, out localDirection))
        {
            Vector3 fallbackDirection = request.HitPoint - _bubbleRenderer.bounds.center;
            if (fallbackDirection.sqrMagnitude < 0.0001f)
            {
                fallbackDirection = request.HitDirection.sqrMagnitude > 0.0001f
                    ? -request.HitDirection
                    : transform.forward;
            }
            localDirection = _bubbleRenderer.transform
                .InverseTransformDirection(fallbackDirection.normalized).normalized;
        }

        int slot = FindRippleSlot();
        _rippleDirections[slot] = localDirection;
        _rippleStartedAt[slot] = GameplaySimulation.Time(this);
        UploadHitRipples();
    }

    private bool TryCalculateBubbleImpactDirection(
        DamageRequest request,
        out Vector3 localDirection)
    {
        localDirection = Vector3.forward;
        if (request.HitDirection.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        Transform bubbleTransform = _bubbleRenderer.transform;
        MeshFilter meshFilter = _bubbleRenderer.GetComponent<MeshFilter>();
        if (!meshFilter || !meshFilter.sharedMesh)
        {
            return false;
        }

        Vector3 rayOrigin = bubbleTransform.InverseTransformPoint(request.HitPoint);
        Vector3 rayDirection = bubbleTransform
            .InverseTransformVector(-request.HitDirection.normalized).normalized;
        if (rayDirection.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        Bounds meshBounds = meshFilter.sharedMesh.bounds;
        float radius = Mathf.Max(
            meshBounds.extents.x,
            Mathf.Max(meshBounds.extents.y, meshBounds.extents.z));
        if (radius <= 0.0001f)
        {
            return false;
        }

        float originProjection = Vector3.Dot(rayOrigin, rayDirection);
        float discriminant = originProjection * originProjection -
            (Vector3.Dot(rayOrigin, rayOrigin) - radius * radius);
        if (discriminant < 0f)
        {
            return false;
        }

        float root = Mathf.Sqrt(discriminant);
        float nearDistance = -originProjection - root;
        float farDistance = -originProjection + root;
        float surfaceDistance = nearDistance >= 0f ? nearDistance : farDistance;
        if (surfaceDistance < 0f)
        {
            return false;
        }

        Vector3 surfacePoint = rayOrigin + rayDirection * surfaceDistance;
        if (surfacePoint.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        localDirection = surfacePoint.normalized;
        return true;
    }

    private void UpdateHitRipple()
    {
        if (!_bubbleRenderer)
        {
            return;
        }
        UploadHitRipples();
    }

    private int FindRippleSlot()
    {
        int oldestSlot = 0;
        float oldestStart = float.PositiveInfinity;
        for (int i = 0; i < MaxConcurrentRipples; i++)
        {
            float startedAt = _rippleStartedAt[i];
            if (float.IsNegativeInfinity(startedAt) ||
                GameplaySimulation.Time(this) - startedAt >= HitRippleDuration)
            {
                return i;
            }
            if (startedAt < oldestStart)
            {
                oldestStart = startedAt;
                oldestSlot = i;
            }
        }

        return oldestSlot;
    }

    private void UploadHitRipples()
    {
        if (!_bubbleRenderer)
        {
            return;
        }

        int activeCount = 0;
        float now = GameplaySimulation.Time(this);
        for (int i = 0; i < MaxConcurrentRipples; i++)
        {
            float startedAt = _rippleStartedAt[i];
            if (float.IsNegativeInfinity(startedAt))
            {
                continue;
            }

            float progress = (now - startedAt) / HitRippleDuration;
            if (progress >= 1f)
            {
                _rippleStartedAt[i] = float.NegativeInfinity;
                continue;
            }

            Vector3 direction = _rippleDirections[i];
            _shaderRippleHits[activeCount++] = new Vector4(
                direction.x,
                direction.y,
                direction.z,
                Mathf.Clamp01(progress));
        }

        _bubbleRenderer.GetPropertyBlock(_properties);
        _properties.SetVectorArray(RippleHitsId, _shaderRippleHits);
        _properties.SetFloat(RippleHitCountId, activeCount);
        _bubbleRenderer.SetPropertyBlock(_properties);
    }

    private void ClearHitRipples(bool upload = true)
    {
        for (int i = 0; i < MaxConcurrentRipples; i++)
        {
            _rippleDirections[i] = Vector3.forward;
            _rippleStartedAt[i] = float.NegativeInfinity;
            _shaderRippleHits[i] = new Vector4(0f, 0f, 1f, -1f);
        }

        if (upload && _bubbleRenderer)
        {
            _bubbleRenderer.GetPropertyBlock(_properties);
            _properties.SetVectorArray(RippleHitsId, _shaderRippleHits);
            _properties.SetFloat(RippleHitCountId, 0f);
            _bubbleRenderer.SetPropertyBlock(_properties);
        }
    }

    private void HandleDied()
    {
        Revoke();
    }
}
