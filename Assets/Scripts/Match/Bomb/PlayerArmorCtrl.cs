using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerArmorCtrl : MonoBehaviour
{
    [SerializeField, Min(0f)] private float _armor;
    [SerializeField, Min(1f)] private float _maximumArmor = 100f;
    [SerializeField, Range(0f, 1f)] private float _bodyDamageAbsorption = 0.5f;
    [SerializeField, Range(0f, 1f)] private float _headDamageAbsorption = 0.5f;
    [SerializeField] private bool _hasHelmet;
    [SerializeField, Min(0f)] private float _helmetDurability;
    [SerializeField, Min(1f)] private float _maximumHelmetDurability = 100f;

    public event Action<float, float> ArmorChanged;

    public float Armor { get { return _armor; } }
    public float MaximumArmor { get { return _maximumArmor; } }
    public bool HasHelmet { get { return _hasHelmet && _helmetDurability > 0f; } }
    public float HelmetDurability { get { return _helmetDurability; } }
    public float MaximumHelmetDurability { get { return _maximumHelmetDurability; } }

    public void Refill(float amount)
    {
        _armor = Mathf.Clamp(Mathf.Max(_armor, amount), 0f, _maximumArmor);
        ArmorChanged?.Invoke(_armor, _maximumArmor);
    }

    public void EquipHelmet()
    {
        _maximumHelmetDurability = Mathf.Max(1f, _maximumHelmetDurability);
        _helmetDurability = _maximumHelmetDurability;
        _hasHelmet = true;
        ArmorChanged?.Invoke(_armor, _maximumArmor);
    }

    public void EquipArmor(float capacity, float bodyAbsorption)
    {
        _maximumArmor = Mathf.Max(1f, capacity);
        _bodyDamageAbsorption = Mathf.Clamp01(bodyAbsorption);
        _armor = _maximumArmor;
        ArmorChanged?.Invoke(_armor, _maximumArmor);
    }

    public void EquipHelmet(float headAbsorption, float durability = 100f)
    {
        _headDamageAbsorption = Mathf.Clamp01(headAbsorption);
        _maximumHelmetDurability = Mathf.Max(1f, durability);
        _helmetDurability = _maximumHelmetDurability;
        _hasHelmet = true;
        ArmorChanged?.Invoke(_armor, _maximumArmor);
    }

    public void ClearEquipment()
    {
        _armor = 0f;
        _hasHelmet = false;
        _helmetDurability = 0f;
        ArmorChanged?.Invoke(_armor, _maximumArmor);
    }

    public float Mitigate(float incomingDamage, BodyPart bodyPart)
    {
        incomingDamage = Mathf.Max(0f, incomingDamage);
        bool isHead = bodyPart == BodyPart.Head;
        if (isHead)
        {
            if (!HasHelmet || incomingDamage <= 0f)
            {
                return incomingDamage;
            }
            float headAbsorbed = Mathf.Min(
                _helmetDurability, incomingDamage * _headDamageAbsorption);
            _helmetDurability -= headAbsorbed;
            if (_helmetDurability <= 0f)
            {
                _helmetDurability = 0f;
                _hasHelmet = false;
            }
            ArmorChanged?.Invoke(_armor, _maximumArmor);
            return incomingDamage - headAbsorbed;
        }
        if (_armor <= 0f || incomingDamage <= 0f)
        {
            return incomingDamage;
        }
        float absorbed = Mathf.Min(_armor, incomingDamage * _bodyDamageAbsorption);
        _armor -= absorbed;
        ArmorChanged?.Invoke(_armor, _maximumArmor);
        return incomingDamage - absorbed;
    }

    public void RestoreSimulationState(float armor, bool hasHelmet, float helmetDurability = -1f)
    {
        float restoredHelmet = helmetDurability >= 0f
            ? Mathf.Clamp(helmetDurability, 0f, _maximumHelmetDurability)
            : (hasHelmet ? _maximumHelmetDurability : 0f);
        float restoredArmor = Mathf.Clamp(armor, 0f, _maximumArmor);
        bool helmetPresent = hasHelmet && restoredHelmet > 0f;
        if (Mathf.Approximately(_armor, restoredArmor) &&
            Mathf.Approximately(_helmetDurability, restoredHelmet) &&
            HasHelmet == helmetPresent)
        {
            return;
        }
        _armor = restoredArmor;
        _helmetDurability = restoredHelmet;
        _hasHelmet = helmetPresent;
        ArmorChanged?.Invoke(_armor, _maximumArmor);
    }
}
