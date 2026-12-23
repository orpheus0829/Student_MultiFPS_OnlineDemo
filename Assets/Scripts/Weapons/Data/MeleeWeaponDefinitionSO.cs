using UnityEngine;

[CreateAssetMenu(fileName = "MeleeWeapon", menuName = "Gun Demo/武器/近战武器数据")]
public sealed class MeleeWeaponDefinitionSO : WeaponDataSO
{
    [SerializeField] private WeaponMeleeData _melee = new WeaponMeleeData();

    public WeaponMeleeData Melee
    {
        get
        {
            return _melee;
        }
    }
}
