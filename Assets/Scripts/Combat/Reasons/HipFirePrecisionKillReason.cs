public sealed class HipFirePrecisionKillReason : IKillReasonRule
{
    public DamageKillReason Reason { get { return DamageKillReason.HipFirePrecision; } }
    public int KillFeedOrder { get { return 30; } }
    public string SpriteToken { get { return "kill_noscope"; } }
    public float SpriteScale { get { return 1f; } }
    public string ScoreRegistryKey { get { return "score.killReasonBonus"; } }
    public int DefaultScoreBonus { get { return 25; } }
    public int ExperienceBonus { get { return 20; } }
    public bool IsTriggeredAtShot(KillReasonShotContext context)
    {
        bool precisionRifle = context.Category == WeaponCategory.MarksmanRifle ||
            context.Category == WeaponCategory.SniperRifle;
        return precisionRifle && !context.IsAiming;
    }
    public bool IsTriggeredByImpact(BodyPart bodyPart) { return false; }
}
