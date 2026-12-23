using UnityEngine;

[CreateAssetMenu(fileName = "MatchHighlightHeat", menuName = "GunDemo/对局/全场最佳热度")]
public sealed class MatchHighlightHeatData : ScriptableObject
{
    public const string ResourceId = "match.highlight.heat.data";
    public const string AssetPath = "Assets/SO/Match/MatchHighlightHeat.asset";
    [SerializeField, Min(0f), InspectorName("突击步枪击杀：热度值")]
    private float _assaultRifleKill = 100f;
    [SerializeField, Min(0f), InspectorName("战斗步枪击杀：热度值")]
    private float _battleRifleKill = 110f;
    [SerializeField, Min(0f), InspectorName("冲锋枪击杀：热度值")]
    private float _submachineGunKill = 105f;
    [SerializeField, Min(0f), InspectorName("轻机枪击杀：热度值")]
    private float _lightMachineGunKill = 95f;
    [SerializeField, Min(0f), InspectorName("霰弹枪击杀：热度值")]
    private float _shotgunKill = 120f;
    [SerializeField, Min(0f), InspectorName("精确射手步枪击杀：热度值")]
    private float _marksmanRifleKill = 125f;
    [SerializeField, Min(0f), InspectorName("狙击步枪击杀：热度值")]
    private float _sniperRifleKill = 130f;
    [SerializeField, Min(0f), InspectorName("手枪击杀：热度值")]
    private float _pistolKill = 145f;
    [SerializeField, Min(0f), InspectorName("左轮手枪击杀：热度值")]
    private float _revolverKill = 160f;
    [SerializeField, Min(0f), InspectorName("近战击杀：热度值")]
    private float _meleeKill = 200f;
    [SerializeField, Min(0f), InspectorName("投掷物击杀：热度值")]
    private float _throwableKill = 155f;
    [SerializeField, Min(0f), InspectorName("无法识别来源击杀：热度值")]
    private float _unknownKill = 100f;
    [SerializeField, Min(0f), InspectorName("每点伤害：热度值")]
    private float _damagePerPoint = 0.2f;
    [SerializeField, Min(0f), InspectorName("投掷物成功影响：热度值")]
    private float _throwableEffect = 35f;
    [SerializeField, Min(0f), InspectorName("爆头：额外热度值")]
    private float _headshotBonus = 50f;
    [SerializeField, Min(0f), InspectorName("上半身命中致死  额外热度")]
    private float _upperBodyKillBonus;
    [SerializeField, Min(0f), InspectorName("下半身命中致死  额外热度")]
    private float _lowerBodyKillBonus;
    [SerializeField, Min(0f), InspectorName("腾空时击杀  额外热度")]
    private float _airborneKillBonus = 25f;
    [SerializeField, Min(0f), InspectorName("滑铲时击杀  额外热度")]
    private float _slidingKillBonus = 25f;
    [SerializeField, Min(0f), InspectorName("狙击腰射击杀  额外热度")]
    private float _hipFirePrecisionKillBonus = 25f;
    [SerializeField, Min(0f), InspectorName("双杀：额外热度值")]
    private float _doubleKillBonus = 50f;
    [SerializeField, Min(0f), InspectorName("三杀：额外热度值")]
    private float _tripleKillBonus = 120f;
    [SerializeField, Min(0f), InspectorName("四杀：额外热度值")]
    private float _quadKillBonus = 220f;
    [SerializeField, Min(0f), InspectorName("五杀及以上：额外热度值")]
    private float _multiKillBonus = 350f;

    public float AssaultRifleKill { get { return Mathf.Max(0f, _assaultRifleKill); } }
    public float BattleRifleKill { get { return Mathf.Max(0f, _battleRifleKill); } }
    public float SubmachineGunKill { get { return Mathf.Max(0f, _submachineGunKill); } }
    public float LightMachineGunKill { get { return Mathf.Max(0f, _lightMachineGunKill); } }
    public float ShotgunKill { get { return Mathf.Max(0f, _shotgunKill); } }
    public float MarksmanRifleKill { get { return Mathf.Max(0f, _marksmanRifleKill); } }
    public float SniperRifleKill { get { return Mathf.Max(0f, _sniperRifleKill); } }
    public float PistolKill { get { return Mathf.Max(0f, _pistolKill); } }
    public float RevolverKill { get { return Mathf.Max(0f, _revolverKill); } }
    public float MeleeKill { get { return Mathf.Max(0f, _meleeKill); } }
    public float ThrowableKill { get { return Mathf.Max(0f, _throwableKill); } }
    public float UnknownKill { get { return Mathf.Max(0f, _unknownKill); } }
    public float DamagePerPoint { get { return Mathf.Max(0f, _damagePerPoint); } }
    public float ThrowableEffect { get { return Mathf.Max(0f, _throwableEffect); } }
    public float HeadshotBonus { get { return Mathf.Max(0f, _headshotBonus); } }
    public float GetKillReasonBonus(DamageKillReason reasons, BodyPart bodyPart)
    {
        float heat = 0f;
        if ((reasons & DamageKillReason.Airborne) != 0) heat += Mathf.Max(0f, _airborneKillBonus);
        if ((reasons & DamageKillReason.Sliding) != 0) heat += Mathf.Max(0f, _slidingKillBonus);
        if ((reasons & DamageKillReason.HipFirePrecision) != 0) heat += Mathf.Max(0f, _hipFirePrecisionKillBonus);
        if (bodyPart == BodyPart.UpperBody) heat += Mathf.Max(0f, _upperBodyKillBonus);
        if (bodyPart == BodyPart.LowerBody) heat += Mathf.Max(0f, _lowerBodyKillBonus);
        return heat;
    }
    public float DoubleKillBonus { get { return Mathf.Max(0f, _doubleKillBonus); } }
    public float TripleKillBonus { get { return Mathf.Max(0f, _tripleKillBonus); } }
    public float QuadKillBonus { get { return Mathf.Max(0f, _quadKillBonus); } }
    public float MultiKillBonus { get { return Mathf.Max(0f, _multiKillBonus); } }
}
