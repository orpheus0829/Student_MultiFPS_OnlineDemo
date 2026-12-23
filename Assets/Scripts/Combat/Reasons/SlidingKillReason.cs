public sealed class SlidingKillReason : IKillReasonRule
{
    public DamageKillReason Reason { get { return DamageKillReason.Sliding; } }
    public int KillFeedOrder { get { return 20; } }
    public string SpriteToken { get { return "kill_slide"; } }
    public float SpriteScale { get { return 1f; } }
    public string ScoreRegistryKey { get { return "score.killReasonBonus"; } }
    public int DefaultScoreBonus { get { return 25; } }
    public int ExperienceBonus { get { return 20; } }
    public bool IsTriggeredAtShot(KillReasonShotContext context) { return context.IsSliding; }
    public bool IsTriggeredByImpact(BodyPart bodyPart) { return false; }
}
