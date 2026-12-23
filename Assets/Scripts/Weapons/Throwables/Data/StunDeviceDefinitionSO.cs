using UnityEngine;

[CreateAssetMenu(fileName = "StunDevice", menuName = "Gun Demo/武器/投掷物/震撼弹")]
public sealed class StunDeviceDefinitionSO : ThrowableWeaponDefinitionSO
{
    [Header("震撼")]
    [SerializeField, Range(0f, 1f)] private float _initialOpacity = 0.5f;
    [SerializeField, Min(0f)] private float _whiteHoldDuration = 0.1f;
    [SerializeField, Range(0.01f, 1f)] private float _moveSpeedMultiplier = 0.45f;
    [SerializeField, Range(0.01f, 1f)] private float _lookSpeedMultiplier = 0.3f;
    public float InitialOpacity { get { return _initialOpacity; } }
    public float WhiteHoldDuration { get { return _whiteHoldDuration; } }
    public float MoveSpeedMultiplier { get { return _moveSpeedMultiplier; } }
    public float LookSpeedMultiplier { get { return _lookSpeedMultiplier; } }
}

