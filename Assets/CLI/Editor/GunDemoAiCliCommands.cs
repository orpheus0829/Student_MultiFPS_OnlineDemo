using System;
using System.Collections.Generic;
using Unity.Pipeline.Commands;
using UnityEditor;

public static class GunDemoAiCliCommands
{
    [CliGroupCommand(
        "gundemo",
        "检查三档 AI 的近距战斗配置、难度梯度和内置模式补丁关联",
        Name = "inspect_ai",
        Tags = new[] { "gundemo/ai" })]
    public static GunDemoAiCliReport InspectAi()
    {
        GunDemoAiCliReport report = new GunDemoAiCliReport();
        AIDifficultyProfile easy = AIDifficultyProfile.Create(AIDifficulty.Easy);
        AIDifficultyProfile normal = AIDifficultyProfile.Create(AIDifficulty.Normal);
        AIDifficultyProfile hard = AIDifficultyProfile.Create(AIDifficulty.Hard);

        AddProfile(report, easy);
        AddProfile(report, normal);
        AddProfile(report, hard);
        CheckAscending(report, "视距", easy.SightRange, normal.SightRange, hard.SightRange);
        CheckAscending(report, "听距", easy.HearingRadius, normal.HearingRadius, hard.HearingRadius);
        CheckDescending(report, "反应时间", easy.ReactionTime, normal.ReactionTime, hard.ReactionTime);
        CheckDescending(report, "近距反应时间", easy.GetReactionTime(3f),
            normal.GetReactionTime(3f), hard.GetReactionTime(3f));
        CheckAscending(report, "跟枪速度", easy.TrackingTurnRate,
            normal.TrackingTurnRate, hard.TrackingTurnRate);
        CheckDescending(report, "跟枪响应时间", easy.TrackingResponseTime,
            normal.TrackingResponseTime, hard.TrackingResponseTime);
        CheckDescending(report, "稳定瞄准误差", easy.AimErrorSettled,
            normal.AimErrorSettled, hard.AimErrorSettled);
        CheckAscending(report, "爆头概率", easy.HeadshotChance,
            normal.HeadshotChance, hard.HeadshotChance);

        AddMode(report, MatchContentConfigurator.SoloModePath, ModeKind.Solo,
            new SoloSelfPreservationPatch().PatchId, false);
        AddMode(report, MatchContentConfigurator.TdmModePath, ModeKind.TeamDeathmatch,
            new TeamworkPatch().PatchId, false);
        AddMode(report, MatchContentConfigurator.BombModePath, ModeKind.Bomb,
            "bomb.", true);

        string attackerId = new BombAttackPatch().PatchId;
        string defenderId = new BombDefensePatch().PatchId;
        if (!attackerId.StartsWith("bomb.", StringComparison.Ordinal) ||
            !defenderId.StartsWith("bomb.", StringComparison.Ordinal) ||
            attackerId == defenderId)
        {
            report.Problems.Add("爆破攻守补丁 ID 不属于两个独立的 bomb.* 实现");
        }

        report.Passed = report.Problems.Count == 0;
        return report;
    }

    private static void AddProfile(GunDemoAiCliReport report, AIDifficultyProfile profile)
    {
        report.Profiles.Add(new GunDemoAiProfileSummary
        {
            Difficulty = profile.Difficulty.ToString(),
            SightRange = profile.SightRange,
            HearingRadius = profile.HearingRadius,
            ReactionTime = profile.ReactionTime,
            CloseReactionTime = profile.GetReactionTime(3f),
            TurnRate = profile.TurnRate,
            TrackingTurnRate = profile.TrackingTurnRate,
            TrackingResponseTime = profile.TrackingResponseTime,
            AimErrorSettled = profile.AimErrorSettled,
            FireSpreadGate = profile.FireSpreadGate,
            CanSwitchWeapon = profile.CanSwitchWeapon,
            CanMelee = profile.CanMelee
        });

        if (profile.SightRange <= 6f || profile.HearingRadius <= 6f ||
            profile.SenseInterval <= 0f || profile.ReactionTime < 0f ||
            profile.ReactionTime >= profile.CombatHoldMin ||
            profile.TurnRate <= 0f || profile.TrackingTurnRate <= 0f ||
            profile.TrackingResponseTime <= 0f ||
            profile.GetReactionTime(0f) < profile.ReactionTime * 0.75f ||
            profile.CombatHoldMax < profile.CombatHoldMin ||
            profile.FireSpreadGate <= profile.AimErrorSettled ||
            !profile.CanSwitchWeapon || !profile.CanMelee)
        {
            report.Problems.Add(profile.Difficulty + " 档近距感知或战斗配置失效");
        }
    }

    private static void AddMode(
        GunDemoAiCliReport report,
        string assetPath,
        ModeKind expectedKind,
        string expectedPatchId,
        bool usePrefix)
    {
        ModeDefinitionSO mode = AssetDatabase.LoadAssetAtPath<ModeDefinitionSO>(assetPath);
        if (!mode)
        {
            report.Problems.Add(assetPath + " 模式数据缺失");
            return;
        }

        string configuredId = mode.AIPatchId ?? string.Empty;
        bool patchMatches = usePrefix
            ? configuredId.StartsWith(expectedPatchId, StringComparison.Ordinal)
            : configuredId == expectedPatchId;
        report.Modes.Add(new GunDemoAiModeSummary
        {
            AssetPath = assetPath,
            ModeId = mode.ModeId,
            PatchId = configuredId,
            Kind = mode.Kind.ToString(),
            Passed = mode.Kind == expectedKind && patchMatches
        });
        if (mode.Kind != expectedKind || !patchMatches)
        {
            report.Problems.Add(assetPath + " 的模式类型或 AI 补丁 ID 不匹配");
        }
    }

    private static void CheckAscending(
        GunDemoAiCliReport report,
        string name,
        float easy,
        float normal,
        float hard)
    {
        if (easy >= normal || normal >= hard)
        {
            report.Problems.Add(name + " 未保持简单 < 普通 < 困难");
        }
    }

    private static void CheckDescending(
        GunDemoAiCliReport report,
        string name,
        float easy,
        float normal,
        float hard)
    {
        if (easy <= normal || normal <= hard)
        {
            report.Problems.Add(name + " 未保持简单 > 普通 > 困难");
        }
    }
}

[Serializable]
public sealed class GunDemoAiCliReport
{
    public bool Passed { get; set; }
    public List<GunDemoAiProfileSummary> Profiles { get; set; } =
        new List<GunDemoAiProfileSummary>();
    public List<GunDemoAiModeSummary> Modes { get; set; } =
        new List<GunDemoAiModeSummary>();
    public List<string> Problems { get; set; } = new List<string>();
}

[Serializable]
public sealed class GunDemoAiProfileSummary
{
    public string Difficulty { get; set; }
    public float SightRange { get; set; }
    public float HearingRadius { get; set; }
    public float ReactionTime { get; set; }
    public float CloseReactionTime { get; set; }
    public float TurnRate { get; set; }
    public float TrackingTurnRate { get; set; }
    public float TrackingResponseTime { get; set; }
    public float AimErrorSettled { get; set; }
    public float FireSpreadGate { get; set; }
    public bool CanSwitchWeapon { get; set; }
    public bool CanMelee { get; set; }
}

[Serializable]
public sealed class GunDemoAiModeSummary
{
    public string AssetPath { get; set; }
    public string ModeId { get; set; }
    public string PatchId { get; set; }
    public string Kind { get; set; }
    public bool Passed { get; set; }
}
