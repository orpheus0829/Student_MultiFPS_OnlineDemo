using UnityEngine;

public sealed class StunDeviceEffect : ThrowableEffectBase
{
    protected override void Detonate()
    {
        StunDeviceDefinitionSO data = Definition as StunDeviceDefinitionSO;
        SpawnDetonationBurstFlash();
        ApplyExposure(data ? data.WhiteHoldDuration : 0.1f,
            data ? data.MoveSpeedMultiplier : 0.45f,
            data ? data.LookSpeedMultiplier : 0.3f,
            data ? data.InitialOpacity : 0.5f);
        Destroy(gameObject);
    }
}

