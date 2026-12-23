using System.Collections.Generic;

public sealed class SoloRules : ModeRulesBase
{
    public SoloRules(MatchManager match, MatchConfig config) : base(match, config)
    {
    }

    public override void OnRoundStart()
    {
        float duration = Config.Registry.GetFloat(
            "solo.roundTimeLimit",
            Config.Mode ? Config.Mode.RoundTimeLimit : 300f);
        Match.SimulationLifecycle.ConfigureRoundTimer(duration);
    }

    public override bool IsRoundFinished(out int winningTeam)
    {
        winningTeam = -1;
        int scoreToWin = Config.Registry.GetInt(
            "solo.scoreToWin",
            Config.Mode ? Config.Mode.ScoreToWin : 30);
        IReadOnlyList<MatchParticipant> roster = Match.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            MatchParticipant participant = roster[i];
            if (participant.Kills < scoreToWin)
            {
                continue;
            }

            winningTeam = participant.Team;
            return true;
        }

        if (HasTimeLimit && RemainingTime <= 0f)
        {
            return Match.TryGetLeadingSoloPlayer(out winningTeam);
        }

        return false;
    }
}
