public sealed class HeadshotKillReason : IKillReasonRule
{
    public DamageKillReason Reason { get { return DamageKillReason.Headshot; } }
    public int KillFeedOrder { get { return 100; } }
    public string SpriteToken { get { return "skull_red"; } }
    public float SpriteScale { get { return 1.15f; } }
    public string ScoreRegistryKey { get { return "score.headshotBonus"; } }
    public int DefaultScoreBonus { get { return 25; } }
    public int ExperienceBonus { get { return 35; } }
    public bool IsTriggeredAtShot(KillReasonShotContext context) { return false; }
    public bool IsTriggeredByImpact(BodyPart bodyPart) { return bodyPart == BodyPart.Head; }
}
