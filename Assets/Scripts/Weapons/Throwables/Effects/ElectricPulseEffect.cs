using UnityEngine;

public sealed class ElectricPulseEffect : ThrowableEffectBase
{
    protected override void Detonate()
    {
        ElectricPulseDefinitionSO data = Definition as ElectricPulseDefinitionSO;
        float radius = data ? data.PulseRadius : Definition.EffectRadius;
        if (!IsVisualOnly)
        {
            ApplyEffectToVisibleTargets(radius, TryElectrocuteTarget);
        }
        CreatePulseVisual(data, radius);
        Destroy(gameObject);
    }

    private bool TryElectrocuteTarget(CharacterHealth target)
    {
        PlayerWeaponWorldInteractionCtrl weapons = target.GetComponent<PlayerWeaponWorldInteractionCtrl>();
        if (!weapons)
        {
            return false;
        }

        _ = weapons.TryDropPrimaryForElectrocutionAsync(3f);
        return true;
    }

    private void CreatePulseVisual(ElectricPulseDefinitionSO data, float radius)
    {
        GameObject visualRoot = new GameObject("电能闪电特效");
        visualRoot.transform.SetPositionAndRotation(transform.position, Quaternion.identity);
        ElectricPulseVisual visual = visualRoot.AddComponent<ElectricPulseVisual>();
        if (data)
        {
            visual.Initialize(data, this);
        }
        else
        {
            Destroy(visualRoot, 0.8f);
        }
    }
}

