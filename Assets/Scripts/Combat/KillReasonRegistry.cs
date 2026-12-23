using System;
using System.Collections.Generic;

public static class KillReasonRegistry
{
    private static readonly IKillReasonRule[] RegisteredRules =
    {
        new HeadshotKillReason(),
        new AirborneKillReason(),
        new SlidingKillReason(),
        new HipFirePrecisionKillReason()
    };
    private static readonly IKillReasonRule[] KillFeedRules = BuildKillFeedRules();

    public static IReadOnlyList<IKillReasonRule> Rules { get { return RegisteredRules; } }
    public static IReadOnlyList<IKillReasonRule> FeedRules { get { return KillFeedRules; } }

    private static IKillReasonRule[] BuildKillFeedRules()
    {
        IKillReasonRule[] rules = (IKillReasonRule[])RegisteredRules.Clone();
        Array.Sort(rules, (first, second) => first.KillFeedOrder.CompareTo(second.KillFeedOrder));
        return rules;
    }

    public static DamageKillReason EvaluateShot(KillReasonShotContext context)
    {
        DamageKillReason reasons = DamageKillReason.None;
        for (int i = 0; i < RegisteredRules.Length; i++)
        {
            if (RegisteredRules[i].IsTriggeredAtShot(context))
                reasons |= RegisteredRules[i].Reason;
        }
        return reasons;
    }

    public static DamageKillReason EvaluateImpact(BodyPart bodyPart)
    {
        DamageKillReason reasons = DamageKillReason.None;
        for (int i = 0; i < RegisteredRules.Length; i++)
        {
            if (RegisteredRules[i].IsTriggeredByImpact(bodyPart))
                reasons |= RegisteredRules[i].Reason;
        }
        return reasons;
    }

    public static int GetScoreBonus(
        DamageKillReason reasons,
        Func<string, int, int> scoreResolver = null)
    {
        int score = 0;
        for (int i = 0; i < RegisteredRules.Length; i++)
        {
            IKillReasonRule rule = RegisteredRules[i];
            if ((reasons & rule.Reason) == 0) continue;
            score += !string.IsNullOrWhiteSpace(rule.ScoreRegistryKey) && scoreResolver != null
                ? scoreResolver(rule.ScoreRegistryKey, rule.DefaultScoreBonus)
                : rule.DefaultScoreBonus;
        }
        return score;
    }

    public static int Count(DamageKillReason reasons)
    {
        int count = 0;
        for (int i = 0; i < RegisteredRules.Length; i++)
        {
            if ((reasons & RegisteredRules[i].Reason) != 0) count++;
        }
        return count;
    }
}
