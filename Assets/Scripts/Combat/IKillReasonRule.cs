public interface IKillReasonRule
{
    DamageKillReason Reason { get; }
    int KillFeedOrder { get; }
    string SpriteToken { get; }
    float SpriteScale { get; }
    string ScoreRegistryKey { get; }
    int DefaultScoreBonus { get; }
    int ExperienceBonus { get; }
    bool IsTriggeredAtShot(KillReasonShotContext context);
    bool IsTriggeredByImpact(BodyPart bodyPart);
}
