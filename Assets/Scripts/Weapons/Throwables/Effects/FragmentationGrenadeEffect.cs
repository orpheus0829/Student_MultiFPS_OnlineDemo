using UnityEngine;

public sealed class FragmentationGrenadeEffect : ThrowableEffectBase
{
    protected override void Detonate()
    {
        FragmentationGrenadeDefinitionSO data = Definition as FragmentationGrenadeDefinitionSO;
        float radius = Definition.EffectRadius * (data ? data.VisualRadiusMultiplier : 1f);
        BombExplosionEffect.Spawn(transform.position, radius / 24f, this);
        ApplyRadiusDamage();
        Destroy(gameObject);
    }
}

