public sealed class TdmRules : ModeRulesBase
{
    public TdmRules(MatchManager match, MatchConfig config) : base(match, config)
    {
    }

    public override void OnRoundStart()
    {
        float duration = Config.Registry.GetFloat(
            "tdm.roundTimeLimit",
            Config.Mode ? Config.Mode.RoundTimeLimit : 300f);
        Match.SimulationLifecycle.ConfigureRoundTimer(duration);
    }

    public override bool IsRoundFinished(out int winningTeam)
    {
        winningTeam = -1;
        int scoreToWin = Config.Registry.GetInt(
            "tdm.scoreToWin",
            Config.Mode ? Config.Mode.ScoreToWin : 30);
        if (Match.TryGetLeadingTeamAtScore(scoreToWin, out winningTeam))
        {
            return true;
        }

        return HasTimeLimit && RemainingTime <= 0f &&
            Match.TryGetLeadingTeam(out winningTeam);
    }
}
