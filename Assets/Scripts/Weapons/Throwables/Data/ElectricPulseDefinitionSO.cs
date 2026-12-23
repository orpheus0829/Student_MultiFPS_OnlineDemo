using UnityEngine;

[CreateAssetMenu(fileName = "ElectricPulse", menuName = "Gun Demo/武器/投掷物/电能弹")]
public sealed class ElectricPulseDefinitionSO : ThrowableWeaponDefinitionSO
{
    [Header("电能脉冲")]
    [SerializeField, Min(0.1f)] private float _pulseRadius = 6f;
    [SerializeField, Min(0.1f), InspectorName("闪电特效保持时间（秒）")]
    private float _visualDuration = 0.8f;

    [Header("闪电表现")]
    [SerializeField, ResourceId(typeof(GameObject)), InspectorName("球状闪电预制体资源 ID")]
    private string _visualPrefabResourceId;
    [SerializeField, Min(0.01f), InspectorName("闪电初始放大速度")]
    private float _visualExpandSpeed = 60f;
    [SerializeField, Min(1f), InspectorName("闪电视觉半径倍数")]
    private float _visualRadiusMultiplier = 1.08f;
    [SerializeField, Min(0.01f), InspectorName("闪电收缩时间（秒）")]
    private float _visualShrinkDuration = 1f;
    [SerializeField, Min(0f), InspectorName("闪电收缩加速度")]
    private float _visualShrinkAcceleration = 30f;

    public float PulseRadius { get { return _pulseRadius; } }
    public float VisualDuration { get { return _visualDuration; } }
    public string VisualPrefabResourceId { get { return _visualPrefabResourceId; } }
    public float VisualExpandSpeed { get { return _visualExpandSpeed; } }
    public float VisualRadiusMultiplier { get { return _visualRadiusMultiplier; } }
    public float VisualShrinkDuration { get { return _visualShrinkDuration; } }
    public float VisualShrinkAcceleration { get { return _visualShrinkAcceleration; } }
}
