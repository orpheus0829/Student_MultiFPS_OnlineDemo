using UnityEngine;

[CreateAssetMenu(fileName = "FragmentationGrenade", menuName = "Gun Demo/武器/投掷物/破片手雷")]
public sealed class FragmentationGrenadeDefinitionSO : ThrowableWeaponDefinitionSO
{
    [Header("破片爆炸")]
    [SerializeField, Min(0.1f)] private float _visualRadiusMultiplier = 1f;
    public float VisualRadiusMultiplier { get { return _visualRadiusMultiplier; } }
}
