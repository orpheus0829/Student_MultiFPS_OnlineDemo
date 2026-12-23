using UnityEngine;

public sealed class ImpactGrenadeEffect : ThrowableEffectBase
{
    protected override float GetFuseDuration()
    {
        ImpactGrenadeDefinitionSO data = Definition as ImpactGrenadeDefinitionSO;
        return data ? data.MaximumAirFuse : base.GetFuseDuration();
    }

    protected override void OnCollisionEnter(Collision collision)
    {
        DetonateNow();
    }

    protected override void Detonate()
    {
        ImpactGrenadeDefinitionSO data = Definition as ImpactGrenadeDefinitionSO;
        float radius = Definition.EffectRadius * (data ? data.VisualRadiusMultiplier : 1f);
        BombExplosionEffect.Spawn(transform.position, radius / 24f, this);
        ApplyRadiusDamage();
        Destroy(gameObject);
    }
}

