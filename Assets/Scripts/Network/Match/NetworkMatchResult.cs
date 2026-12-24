using System.Collections.Generic;
using UnityEngine;

public static class NetworkMatchResult
{
    public static NetMatchResultMessage Build(MatchManager match, int winningTeam)
    {
        if (match == null || match.Config == null)
        {
            return null;
        }
        List<NetTeamSnapshot> teams = new List<NetTeamSnapshot>();
        HashSet<int> seenTeams = new HashSet<int>();
        IReadOnlyList<MatchParticipant> roster = match.Roster;
        for (int i = 0; i < roster.Count && teams.Count < 16; i++)
        {
            MatchParticipant participant = roster[i];
            if (participant == null || !seenTeams.Add(participant.Team))
            {
                continue;
            }
            teams.Add(new NetTeamSnapshot((byte)participant.Team,
                match.GetTeamScore(participant.Team),
                match.GetTeamRoundWins(participant.Team)));
        }
        List<NetParticipantResult> results = new List<NetParticipantResult>();
        for (int i = 0; i < roster.Count && results.Count < 32; i++)
        {
            MatchParticipant participant = roster[i];
            if (participant == null)
            {
                continue;
            }
            List<NetWeaponStat> weapons = new List<NetWeaponStat>();
            CombatScore combat = participant.Info
                ? participant.Info.GetComponent<CombatScore>() : null;
            if (combat)
            {
                List<WeaponMatchStatistics> captured = combat.CaptureWeaponStatistics();
                for (int j = 0; j < captured.Count && weapons.Count < 32; j++)
                {
                    weapons.Add(Convert(captured[j]));
                }
            }
            results.Add(new NetParticipantResult(
                (byte)participant.Slot,
                participant.ParticipantId,
                participant.Info ? participant.Info.PlayerName : participant.ConfiguredName,
                participant.ConfiguredModelId,
                participant.AvatarId,
                participant.Kills,
                participant.HeadshotKills,
                participant.BestKillStreak,
                participant.Deaths,
                participant.Assists,
                participant.Score,
                weapons));
        }
        return new NetMatchResultMessage(winningTeam,
            (byte)Mathf.Min(match.RoundIndex, byte.MaxValue),
            match.BestHighlight != null ? match.BestHighlight.ParticipantSlot : -1,
            match.GetFriendlyTeamScore(),
            match.GetHostileTeamScore(),
            teams, results);
    }

    private static NetWeaponStat Convert(WeaponMatchStatistics source)
    {
        if (source == null)
        {
            return null;
        }
        List<NetWeaponKillReasonCount> reasons = new List<NetWeaponKillReasonCount>();
        if (source.KillReasons != null)
        {
            for (int i = 0; i < source.KillReasons.Count && reasons.Count < 32; i++)
            {
                WeaponKillReasonCount reason = source.KillReasons[i];
                if (reason != null)
                {
                    reasons.Add(new NetWeaponKillReasonCount((int)reason.Reason, reason.Count));
                }
            }
        }
        return new NetWeaponStat(
            source.WeaponId,
            source.WeaponName,
            source.SilhouetteResourceId,
            (byte)source.Category,
            source.Kills,
            source.Score,
            source.StreakKills,
            source.ThrowableEffectApplications,
            reasons);
    }

    public static List<WeaponMatchStatistics> ConvertWeapons(
        IReadOnlyList<NetWeaponStat> source)
    {
        List<WeaponMatchStatistics> result = new List<WeaponMatchStatistics>();
        if (source == null)
        {
            return result;
        }
        for (int i = 0; i < source.Count; i++)
        {
            NetWeaponStat stat = source[i];
            if (stat == null)
            {
                continue;
            }
            WeaponMatchStatistics weapon = new WeaponMatchStatistics
            {
                WeaponId = stat.WeaponId,
                WeaponName = stat.WeaponName,
                SilhouetteResourceId = stat.SilhouetteResourceId,
                Category = (WeaponCategory)stat.Category,
                Kills = stat.Kills,
                Score = stat.Score,
                StreakKills = stat.StreakKills,
                ThrowableEffectApplications = stat.ThrowableEffectApplications
            };
            for (int j = 0; j < stat.KillReasons.Count; j++)
            {
                NetWeaponKillReasonCount reason = stat.KillReasons[j];
                weapon.KillReasons.Add(new WeaponKillReasonCount
                {
                    Reason = (DamageKillReason)reason.Reason,
                    Count = reason.Count
                });
            }
            result.Add(weapon);
        }
        return result;
    }
}
