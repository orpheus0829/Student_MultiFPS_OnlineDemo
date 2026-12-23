using UnityEngine;

[CreateAssetMenu(fileName = "IncendiaryBottle", menuName = "Gun Demo/武器/投掷物/燃烧瓶")]
public sealed class IncendiaryBottleDefinitionSO : ThrowableWeaponDefinitionSO
{
    [Header("燃烧区域")]
    [SerializeField, Min(0.1f)] private float _burnDuration = 4f;
    [SerializeField, Min(0.05f)] private float _tickInterval = 0.5f;
    [SerializeField, Min(0f)] private float _tickDamageMultiplier = 0.18f;

    [Header("火焰表现")]
    [SerializeField, ResourceId(typeof(GameObject)), InspectorName("单个火苗预制体资源 ID")]
    private string _flameVisualResourceId;
    [SerializeField, Min(0.01f), InspectorName("火势蔓延速度（米/秒）")]
    private float _flameSpreadSpeed = 2.5f;
    [SerializeField, Min(0.01f), InspectorName("火苗长大速度")]
    private float _flameGrowthSpeed = 4f;
    [SerializeField, Min(0.01f), InspectorName("火苗缩小速度")]
    private float _flameShrinkSpeed = 3f;
    [SerializeField, Min(0f), InspectorName("火焰蔓延高度容差")]
    private float _flameHeightTolerance = 0.45f;
    [SerializeField, Min(0.001f), InspectorName("火苗生成间隔随机范围（秒）")]
    private Vector2 _flameSpawnIntervalRange = new Vector2(0.04f, 0.14f);
    [SerializeField, Min(0.1f), InspectorName("火苗密度（1为默认，2为上限）")]
    private float _flameDensity = 1f;
    [SerializeField, InspectorName("火焰随机种子")]
    private int _flameRandomSeed = 1729;
    [SerializeField, Min(1), InspectorName("火苗数量上限")]
    private int _maximumFlames = 240;

    public float BurnDuration { get { return _burnDuration; } }
    public float TickInterval { get { return _tickInterval; } }
    public float TickDamageMultiplier { get { return _tickDamageMultiplier; } }
    public string FlameVisualResourceId { get { return _flameVisualResourceId; } }
    public float FlameSpreadSpeed { get { return _flameSpreadSpeed; } }
    public float FlameGrowthSpeed { get { return _flameGrowthSpeed; } }
    public float FlameShrinkSpeed { get { return _flameShrinkSpeed; } }
    public float FlameHeightTolerance { get { return _flameHeightTolerance; } }
    public float FlameDensity { get { return Mathf.Clamp(_flameDensity, 0.1f, 2f); } }
    public int TargetFlameCount
    {
        get
        {
            return Mathf.Clamp(
                Mathf.CeilToInt(_maximumFlames * FlameDensity * 0.5f),
                1,
                Mathf.Max(1, _maximumFlames));
        }
    }
    public Vector2 FlameSpawnIntervalRange
    {
        get
        {
            return new Vector2(
                Mathf.Min(_flameSpawnIntervalRange.x, _flameSpawnIntervalRange.y),
                Mathf.Max(_flameSpawnIntervalRange.x, _flameSpawnIntervalRange.y));
        }
    }
    public int FlameRandomSeed { get { return _flameRandomSeed; } }
    public int MaximumFlames { get { return _maximumFlames; } }
}

