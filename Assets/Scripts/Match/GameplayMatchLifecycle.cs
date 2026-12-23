using System;
using UnityEngine;

[Serializable]
public sealed class GameplayMatchLifecycleState
{
    public MatchState State;
    public int RoundIndex;
    public int FriendlyTeam = -1;
    public int FriendlyScore;
    public int HostileScore;
    public int CompletedRoundCount;
    public int TotalRoundCount = 1;
    public int WinningTeam = -1;
    public float RuleTimeRemaining;
    public bool HasTimeLimit;
}

[DisallowMultipleComponent]
public sealed class GameplayMatchLifecycle : MonoBehaviour
{
    public const string SimulationObjectId = "service.match";

    private ModeKind _mode;
    private BombRules _bombRules;
    private GameplayMatchLifecycleState _state = new GameplayMatchLifecycleState();

    public MatchState State { get { return _state.State; } }
    public int RoundIndex { get { return _state.RoundIndex; } }
    public int FriendlyTeam { get { return _state.FriendlyTeam; } }
    public int FriendlyScore { get { return _state.FriendlyScore; } }
    public int HostileScore { get { return _state.HostileScore; } }
    public int CompletedRoundCount { get { return _state.CompletedRoundCount; } }
    public int TotalRoundCount { get { return _state.TotalRoundCount; } }
    public int WinningTeam { get { return _state.WinningTeam; } }
    public float RuleTimeRemaining { get { return _state.RuleTimeRemaining; } }
    public bool HasTimeLimit { get { return _state.HasTimeLimit; } }
    public float RoundTimeRemaining
    {
        get
        {
            if (_bombRules && _bombRules.Bomb &&
                _bombRules.Bomb.State == BombEntityState.Planted)
            {
                return Mathf.Max(0f, _bombRules.Bomb.FuseRemaining);
            }
            return _state.RuleTimeRemaining;
        }
    }

    public void Configure(ModeKind mode, BombRules bombRules)
    {
        _mode = mode;
        _bombRules = bombRules;
    }

    public void ConfigureRoundTimer(float duration)
    {
        _state.RuleTimeRemaining = Mathf.Max(0f, duration);
        _state.HasTimeLimit = duration > 0f;
    }

    public void Tick()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(Tick)))
        {
            return;
        }
        if (_state.State != MatchState.InRound || !_state.HasTimeLimit ||
            _mode == ModeKind.Bomb && _bombRules && _bombRules.Bomb &&
            _bombRules.Bomb.State == BombEntityState.Planted)
        {
            return;
        }
        _state.RuleTimeRemaining = Mathf.Max(0f,
            _state.RuleTimeRemaining - GameplaySimulation.DeltaTime(this));
    }

    public void RestoreBootstrap(MatchReplayBootstrap bootstrap)
    {
        if (bootstrap == null)
        {
            throw new ArgumentNullException(nameof(bootstrap));
        }
        RestoreState(new GameplayMatchLifecycleState
        {
            State = bootstrap.MatchState,
            RoundIndex = bootstrap.Stamp.RoundIndex,
            FriendlyTeam = bootstrap.FriendlyTeam,
            FriendlyScore = bootstrap.FriendlyScore,
            HostileScore = bootstrap.HostileScore,
            CompletedRoundCount = bootstrap.CompletedRoundCount,
            TotalRoundCount = bootstrap.TotalRoundCount,
            RuleTimeRemaining = bootstrap.RuleTimeRemaining,
            HasTimeLimit = bootstrap.HasTimeLimit
        });
    }

    public void RestoreState(GameplayMatchLifecycleState state)
    {
        if (state == null)
        {
            throw new ArgumentNullException(nameof(state));
        }
        _state = new GameplayMatchLifecycleState
        {
            State = state.State,
            RoundIndex = state.RoundIndex,
            FriendlyTeam = state.FriendlyTeam,
            FriendlyScore = state.FriendlyScore,
            HostileScore = state.HostileScore,
            CompletedRoundCount = state.CompletedRoundCount,
            TotalRoundCount = Mathf.Max(1, state.TotalRoundCount),
            WinningTeam = state.WinningTeam,
            RuleTimeRemaining = Mathf.Max(0f, state.RuleTimeRemaining),
            HasTimeLimit = state.HasTimeLimit
        };
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (simulation != null)
        {
            simulation.RoundIndex = _state.RoundIndex;
            simulation.IsPlayable = _state.State == MatchState.InRound;
        }
    }

    public void ApplyState(GameplayMatchLifecycleState state)
    {
        MatchState previous = _state.State;
        RestoreState(state);
        if (state.State == MatchState.RoundOver && previous != MatchState.RoundOver)
        {
            ClearWorldDrops();
            _bombRules?.OnRoundEnd();
        }
        else if (state.State == MatchState.MatchOver && previous != MatchState.MatchOver)
        {
            if (previous == MatchState.InRound)
            {
                _bombRules?.OnRoundEnd();
            }
            _bombRules?.OnMatchEnd();
            ClearWorldDrops();
        }
    }

    public void ClearWorldDrops()
    {
        DroppedEquipmentEntity.ClearInScene(GameplaySimulation.GetScene(this));
    }
}
