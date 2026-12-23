using UnityEngine;

public sealed class IncendiaryBottleEffect : ThrowableEffectBase
{
    private const float GroundProbeDistance = 20f;
    private IncendiaryFlameSpreadVisual _flameVisual;
    private float _burnStartedAt;
    private float _burnDuration;
    private float _tickInterval;
    private float _nextDamageTime;
    private float _spreadSpeed;
    private float _damageMultiplier;
    private bool _burning;

    protected override void Detonate()
    {
        HideProjectile();
        if (!CreateBurnArea())
        {
            CreateAirburstFlame();
            Destroy(gameObject);
            return;
        }
        IncendiaryBottleDefinitionSO data = Definition as IncendiaryBottleDefinitionSO;
        _burnStartedAt = GameplaySimulation.Time(this);
        _burnDuration = data ? data.BurnDuration : 4f;
        _tickInterval = Mathf.Max(0.05f, data ? data.TickInterval : 0.5f);
        _nextDamageTime = _tickInterval;
        _spreadSpeed = data ? data.FlameSpreadSpeed : Definition.EffectRadius / _burnDuration;
        _damageMultiplier = data ? data.TickDamageMultiplier : 0.18f;
        _burning = true;
    }

    private void CreateAirburstFlame()
    {
        GameObject visualRoot = new GameObject("燃烧弹空爆火苗");
        visualRoot.transform.SetPositionAndRotation(transform.position, Quaternion.identity);
        IncendiaryFlameSpreadVisual visual = visualRoot.AddComponent<IncendiaryFlameSpreadVisual>();
        ThrowableEffectLifetime.Attach(visualRoot, 2f, this, "throwable_incendiary_airburst");
        visual.InitializeAirburst(Definition as IncendiaryBottleDefinitionSO, this);
    }

    protected override void OnCollisionEnter(Collision collision)
    {
        DetonateNow();
    }

    private bool CreateBurnArea()
    {
        Vector3 origin = transform.position;
        float probeDistance = Mathf.Min(GroundProbeDistance, Definition.EffectRadius);
        if (!GameplaySimulationPhysics.Raycast(this, origin + Vector3.up * 0.1f, Vector3.down,
            out RaycastHit groundHit, probeDistance, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        origin = groundHit.point;
        transform.position = origin;
        GameObject visualRoot = new GameObject("燃烧火焰特效");
        visualRoot.transform.SetPositionAndRotation(origin, Quaternion.identity);
        _flameVisual = visualRoot.AddComponent<IncendiaryFlameSpreadVisual>();
        IncendiaryBottleDefinitionSO data = Definition as IncendiaryBottleDefinitionSO;
        float lifetime = data ? data.BurnDuration + 1f : 5f;
        ThrowableEffectLifetime.Attach(visualRoot, lifetime, this, "throwable_incendiary_visual");
        _flameVisual.Initialize(data, this);
        return true;
    }

    protected override void Update()
    {
        base.Update();
        if (!_burning) return;
        float elapsed = Mathf.Clamp(GameplaySimulation.Time(this) - _burnStartedAt, 0f, _burnDuration);
        if (_flameVisual)
        {
            _flameVisual.SetSpreadRadius(Mathf.Min(Definition.EffectRadius, elapsed * _spreadSpeed));
        }

        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (simulation == null || !simulation.IsReplay || !simulation.AuthoritativeActorStates)
        {
            while (_nextDamageTime <= elapsed)
            {
                float radius = Mathf.Min(Definition.EffectRadius, _nextDamageTime * _spreadSpeed);
                ApplyUniformRadiusDamage(radius, _damageMultiplier);
                _nextDamageTime += _tickInterval;
            }
        }
        if (elapsed < _burnDuration) return;
        _burning = false;
        Destroy(gameObject);
    }
}

