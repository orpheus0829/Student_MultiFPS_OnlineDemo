using System.Collections.Generic;
using UnityEngine;

public abstract class WeaponDataSO : ScriptableObject
{
    [SerializeField] protected WeaponBasicData _basic = new WeaponBasicData();

    public WeaponBasicData Basic
    {
        get
        {
            return _basic;
        }
    }
}
