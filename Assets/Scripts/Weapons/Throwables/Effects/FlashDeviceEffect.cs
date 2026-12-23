using UnityEngine;

public sealed class FlashDeviceEffect : ThrowableEffectBase
{
    protected override void Detonate()
    {
        FlashDeviceDefinitionSO data = Definition as FlashDeviceDefinitionSO;
        SpawnDetonationBurstFlash();
        ApplyExposure(data ? data.WhiteHoldDuration : 0.12f, requireCameraVisibility: true);
        Destroy(gameObject);
    }
}
