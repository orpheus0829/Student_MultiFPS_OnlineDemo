using UnityEngine;

[CreateAssetMenu(fileName = "ImpactGrenade", menuName = "Gun Demo/武器/投掷物/冲击手雷")]
public sealed class ImpactGrenadeDefinitionSO : ThrowableWeaponDefinitionSO
{
    [Header("冲击引爆")]
    [SerializeField, Min(0.1f)] private float _maximumAirFuse = 2.5f;
    [SerializeField, Min(0.1f)] private float _visualRadiusMultiplier = 1f;
    public float MaximumAirFuse { get { return _maximumAirFuse; } }
    public float VisualRadiusMultiplier { get { return _visualRadiusMultiplier; } }
}
