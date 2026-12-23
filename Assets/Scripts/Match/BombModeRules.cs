public sealed class BombModeRules : ModeRulesBase
{
    private int _objectiveWinner = -1;

    public BombModeRules(MatchManager match, MatchConfig config) : base(match, config)
    {
    }

    public override void OnRoundStart()
    {
        _objectiveWinner = -1;
        float duration = Config.Registry.GetFloat(
            "bomb.roundTimeLimit",
            Config.Mode ? Config.Mode.RoundTimeLimit : 120f);
        Match.SimulationLifecycle.ConfigureRoundTimer(duration);
    }

    public override bool IsRoundFinished(out int winningTeam)
    {
        if (_objectiveWinner >= 0)
        {
            winningTeam = _objectiveWinner;
            return true;
        }

        if (Match.TryGetOnlyLivingTeam(out winningTeam))
        {
            int defenderTeam = Match.BombDefenderTeam;
            if (Match.IsBombPlanted && winningTeam == defenderTeam)
            {
                winningTeam = -1;
                return false;
            }
            return true;
        }

        if (Match.IsBombPlanted)
        {
            winningTeam = -1;
            return false;
        }

        if (HasTimeLimit && RemainingTime <= 0f)
        {
            winningTeam = Match.BombDefenderTeam;
            return true;
        }

        winningTeam = -1;
        return false;
    }

    public void ReportObjectiveWinner(int team)
    {
        _objectiveWinner = team;
    }
}
