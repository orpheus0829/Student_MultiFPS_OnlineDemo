using UnityEngine;

[CreateAssetMenu(fileName = "FlashDevice", menuName = "Gun Demo/武器/投掷物/闪光弹")]
public sealed class FlashDeviceDefinitionSO : ThrowableWeaponDefinitionSO
{
    [Header("闪白")]
    [SerializeField, Min(0f)] private float _whiteHoldDuration = 0.12f;
    public float WhiteHoldDuration { get { return _whiteHoldDuration; } }
}
