public sealed class AirborneKillReason : IKillReasonRule
{
    public DamageKillReason Reason { get { return DamageKillReason.Airborne; } }
    public int KillFeedOrder { get { return 10; } }
    public string SpriteToken { get { return "kill_airborne"; } }
    public float SpriteScale { get { return 1f; } }
    public string ScoreRegistryKey { get { return "score.killReasonBonus"; } }
    public int DefaultScoreBonus { get { return 25; } }
    public int ExperienceBonus { get { return 20; } }
    public bool IsTriggeredAtShot(KillReasonShotContext context)
    {
        return !context.IsGrounded && !context.IsVaulting;
    }
    public bool IsTriggeredByImpact(BodyPart bodyPart) { return false; }
}
