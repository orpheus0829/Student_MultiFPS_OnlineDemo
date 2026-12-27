using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum MatchState
{
    Idle = 0,
    Preparing = 1,
    InRound = 2,
    RoundOver = 3,
    MatchOver = 4,
    Countdown = 5
}

public readonly struct MatchRespawnPolicy
{
    public bool AllowsMidRoundRespawn { get; }
    public bool ShowCountdown { get; }
    public bool UsesEliminationRounds { get; }
    public float Delay { get; }

    public MatchRespawnPolicy(
        bool allowsMidRoundRespawn,
        bool showCountdown,
        bool usesEliminationRounds,
        float delay)
    {
        AllowsMidRoundRespawn = allowsMidRoundRespawn;
        ShowCountdown = showCountdown;
        UsesEliminationRounds = usesEliminationRounds;
        Delay = Mathf.Max(0f, delay);
    }
}

public sealed class MatchManager : BaseMgr<MatchManager>
{
    private static readonly IReadOnlyList<MatchParticipant> EmptyParticipants =
        new List<MatchParticipant>();

    private readonly List<MatchParticipant> _roster = new List<MatchParticipant>();
    private readonly Dictionary<int, MatchParticipant> _participantsBySlot =
        new Dictionary<int, MatchParticipant>();
    private readonly Dictionary<PlayerInfo, MatchParticipant> _participantsByInfo =
        new Dictionary<PlayerInfo, MatchParticipant>();
    private readonly Dictionary<int, List<MatchParticipant>> _participantsByTeam =
        new Dictionary<int, List<MatchParticipant>>();
    private readonly Dictionary<MatchParticipant, MatchParticipantStateBinding> _stateBindings =
        new Dictionary<MatchParticipant, MatchParticipantStateBinding>();
    private readonly Dictionary<int, bool> _loadoutReadyBySlot =
        new Dictionary<int, bool>();
    private readonly Dictionary<int, int> _teamScores = new Dictionary<int, int>();
    private readonly Dictionary<int, int> _teamRoundWins = new Dictionary<int, int>();
    private readonly AssistTracker _assistTracker = new AssistTracker();
    private readonly MatchPossessionRegistry _possessionRegistry =
        new MatchPossessionRegistry();
    private readonly List<PlayerSpawnZone> _spawnZones = new List<PlayerSpawnZone>();
    private readonly List<PlayerSpawnZone> _fallbackSpawnZones = new List<PlayerSpawnZone>();
    private readonly List<Behaviour> _postMatchSuspendedBehaviours =
        new List<Behaviour>();

    private MatchConfig _config;
    private NetworkMgr _networkRosterSource;
    private string _historyAccountId = AccountDataService.OfflineAccountId;
    private Task _matchHistorySaveTask;
    private MatchState _state = MatchState.Idle;
    private IModeRules _rules;
    private bool _isEndingRound;
    private BombRules _bombRuntime;
    private GameplayMatchLifecycle _simulationLifecycle;
    private MatchPrewarmSystem _matchPrewarm;
    private BombEconomyService _bombEconomy;
    private float _nextRoundStartTime = -1f;
    private float _countdownEndTime = -1f;
    private bool _roundStartRequested;
    private int _roundIndex;
    private long _nextKillSequence;
    private int _initialBombAttackerTeam = BombRules.DefaultAttackerTeam;
    private int _initialBombDefenderTeam = BombRules.DefaultDefenderTeam;
    private int _bombAttackerTeam = BombRules.DefaultAttackerTeam;
    private int _bombDefenderTeam = BombRules.DefaultDefenderTeam;
    private int _totalRoundCount = 1;
    private int _bombRegulationRoundCount = BombSeriesFormat.DefaultRegulationRounds;
    private int _bombOvertimeHalfRounds = BombSeriesFormat.DefaultOvertimeHalfRounds;
    private int _lastBombSideSwapRoundCount = -1;
    private MatchHighlightTracker _highlightTracker;
    private MatchReplayRecorder _replayRecorder;
    private bool _replayModeAllowsHighlight = true;
    private IMatchReplayTransport _replayTransport;
    private MatchReplayClip _bestReplayClip;
    private bool _bestReplayResolved;
    private readonly Dictionary<int, MatchReplayClip> _personalReplayClips =
        new Dictionary<int, MatchReplayClip>();
    private AccountReplayService _accountReplayService;
    private double _matchTimelineTime;
    private int _matchSceneHandle = -1;
    private bool _postMatchGameplaySuspended;
    private bool _postMatchReplayPublished;
    private bool _localMatchSettled;
    private bool _networkMirror;
    private bool _networkResultApplied;
    private float _networkRoundTimeRemaining;
    private float _networkPreparationProgress;
    private MatchHistoryRecord _networkResultRecord;
    private readonly List<MatchHistoryPlayerRecord> _departedPlayers =
        new List<MatchHistoryPlayerRecord>();
    private Dictionary<int, int> _finalPlayerRanks;
    private byte _networkBombState = 255;
    private byte _networkBombCarrierSlot = 255;

    public static MatchManager Instance
    {
        get { return instance; }
    }
    public static MatchManager Current { get; private set; }

    public IReadOnlyList<MatchParticipant> Roster { get { return _roster; } }
    public MatchState State { get { return _state; } }
    public MatchConfig Config { get { return _config; } }
    public IModeRules Rules { get { return _rules; } }
    public int RoundIndex { get { return _roundIndex; } }
    public int CompletedRoundCount
    {
        get
        {
            int completed = 0;
            foreach (KeyValuePair<int, int> entry in _teamRoundWins)
            {
                completed += Mathf.Max(0, entry.Value);
            }
            return completed;
        }
    }
    public int TotalRoundCount { get { return Mathf.Max(1, _totalRoundCount); } }
    public int LastBombSideSwapRoundCount { get { return _lastBombSideSwapRoundCount; } }
    public int BombAttackerTeam { get { return _bombAttackerTeam; } }
    public int BombDefenderTeam { get { return _bombDefenderTeam; } }
    public BombRules BombRuntime { get { return _bombRuntime; } }
    public GameplayMatchLifecycle SimulationLifecycle
    {
        get
        {
            if (!_simulationLifecycle)
            {
                GameObject lifecycle = new GameObject("对局生命周期");
                Scene scene = default;
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    Scene candidate = SceneManager.GetSceneAt(i);
                    if (candidate.handle == _matchSceneHandle)
                    {
                        scene = candidate;
                        break;
                    }
                }
                if (!scene.IsValid() || !scene.isLoaded)
                {
                    scene = SceneManager.GetActiveScene();
                    for (int i = 0; i < _roster.Count; i++)
                    {
                        if (_roster[i].Info)
                        {
                            scene = _roster[i].Info.gameObject.scene;
                            break;
                        }
                    }
                }
                SceneManager.MoveGameObjectToScene(lifecycle, scene);
                _simulationLifecycle = lifecycle.AddComponent<GameplayMatchLifecycle>();
                _simulationLifecycle.Configure(
                    _config != null && _config.Mode ? _config.Mode.Kind : ModeKind.Solo,
                    _bombRuntime);
            }
            return _simulationLifecycle;
        }
    }
    public MatchRespawnPolicy RespawnPolicy { get { return GetRespawnPolicy(null); } }
    public MatchHighlightTracker HighlightTracker { get { return _highlightTracker; } }
    public MatchHighlightPeak BestHighlight
    {
        get { return _highlightTracker != null ? _highlightTracker.BestPeak : null; }
    }
    public double MatchTimelineTime { get { return _matchTimelineTime; } }
    public MatchReplayClip BestReplayClip { get { return _bestReplayClip; } }
    public bool BestReplayResolved { get { return _bestReplayResolved; } }
    public IReadOnlyDictionary<int, MatchReplayClip> PersonalReplayClips
    {
        get { return _personalReplayClips; }
    }
    public Task MatchHistorySaveTask { get { return _matchHistorySaveTask; } }
    public MatchPostGameSummary LocalMatchSummary { get; private set; }
    public bool LocalMatchLeftEarly { get; private set; }
    public MatchParticipant LocalParticipant
    {
        get
        {
            for (int i = 0; i < _roster.Count; i++)
            {
                if (_roster[i].IsLocalPlayer)
                {
                    return _roster[i];
                }
            }
            return null;
        }
    }
    public int LocalTeam
    {
        get
        {
            MatchParticipant local = LocalParticipant;
            return local != null ? local.Team : 0;
        }
    }
    public MatchParticipant LocallyControlledParticipant
    {
        get
        {
            for (int i = 0; i < _roster.Count; i++)
            {
                MatchParticipant participant = _roster[i];
                if (!participant.IsBound || !participant.Info ||
                    !participant.Info.TryGetComponent(
                        out PlayerControlAuthorityCtrl authority) ||
                    !authority.IsLocallyControlled)
                {
                    continue;
                }

                return participant;
            }

            return LocalParticipant;
        }
    }
    public float CountdownRemaining
    {
        get
        {
            return _state == MatchState.Countdown
                ? Mathf.Max(0f, _countdownEndTime - Time.unscaledTime)
                : 0f;
        }
    }
    public float RoundTimeRemaining
    {
        get
        {
            if (_networkMirror)
            {
                return _networkRoundTimeRemaining;
            }
            return _simulationLifecycle ? _simulationLifecycle.RoundTimeRemaining : 0f;
        }
    }
    public bool HasRoundTimeLimit
    {
        get { return _rules != null && _rules.HasTimeLimit; }
    }
    public bool IsObjectiveTimerActive { get { return IsBombPlanted; } }
    public PlayerInfo BombCarrier
    {
        get { return _bombRuntime ? _bombRuntime.BombCarrier : null; }
    }
    public bool IsBombPlanted
    {
        get
        {
            if (_networkMirror)
            {
                return _networkBombState == (byte)BombEntityState.Planted;
            }
            return _bombRuntime && _bombRuntime.Bomb &&
                _bombRuntime.Bomb.State == BombEntityState.Planted;
        }
    }

    public event Action RosterChanged;
    public event Action<MatchParticipant> ParticipantStatChanged;
    public event Action<MatchParticipantChange> ParticipantStateChanged;
    public event Action<AssistAwardedEvent> AssistAwarded;
    public event Action<KillAwardedEvent> KillAwarded;
    public event Action<NetDamageAppliedMessage> NetworkDamageApplied;
    public event Action<MatchState> RoundStateChanged;
    public event Action<int> MatchFinished;
    public event Action<PlayerInfo> BombCarrierChanged;
    public event Action BombPlanted;
    public event Action BombDefused;
    public event Action BombExploded;
    public event Action<MatchHighlightPeak> HighlightPeakChanged;

    protected override bool Ddol
    {
        get { return true; }
    }

    protected override void Awake()
    {
        base.Awake();
        Current = this;
        _state = MatchState.Idle;
    }

    private void OnDestroy()
    {
        if (Current == this)
        {
            Current = null;
        }
    }

    private void OnEnable()
    {
        SceneManager.activeSceneChanged -= HandleActiveSceneChanged;
        SceneManager.activeSceneChanged += HandleActiveSceneChanged;
        SceneTransitionService.SceneReplacementStarting -= HandleSceneReplacementStarting;
        SceneTransitionService.SceneReplacementStarting += HandleSceneReplacementStarting;
        CombatDamage.DamageResolved -= HandleDamageResolved;
        CombatDamage.DamageResolved += HandleDamageResolved;
        CombatDamage.ThrowableEffectApplied -= HandleThrowableEffectApplied;
        CombatDamage.ThrowableEffectApplied += HandleThrowableEffectApplied;
        foreach (MatchParticipant participant in _roster) BindParticipantState(participant);
    }

    private void Update()
    {
        TickMatchTimeline();
        if (_networkMirror)
        {
            return;
        }

        if ((_state == MatchState.Preparing || _state == MatchState.RoundOver) &&
            _roundStartRequested)
        {
            TryStartCountdown();
            return;
        }

        if (_state == MatchState.Countdown)
        {
            if (Time.unscaledTime >= _countdownEndTime)
            {
                StartRoundGameplay();
            }
            return;
        }

        if (_state == MatchState.RoundOver && _nextRoundStartTime >= 0f)
        {
            if (Time.unscaledTime >= _nextRoundStartTime)
            {
                _nextRoundStartTime = -1f;
                BeginRound();
            }
            return;
        }

        if (_state != MatchState.InRound || _rules == null)
        {
            return;
        }

        SimulationLifecycle.Tick();
        _rules.Tick(Time.deltaTime);
        TryFinishRoundFromRules();
    }

    private void OnDisable()
    {
        SceneManager.activeSceneChanged -= HandleActiveSceneChanged;
        SceneTransitionService.SceneReplacementStarting -= HandleSceneReplacementStarting;
        CombatDamage.DamageResolved -= HandleDamageResolved;
        CombatDamage.ThrowableEffectApplied -= HandleThrowableEffectApplied;
        DetachParticipantStates();
        DetachNetworkRoster();
    }

    private void HandleActiveSceneChanged(Scene previous, Scene next)
    {
        if (_matchSceneHandle != -1 && next.handle != _matchSceneHandle)
        {
            StopMatch(true);
        }
    }

    private void HandleSceneReplacementStarting()
    {
        if (_matchSceneHandle != -1)
        {
            StopMatch(true);
        }
    }

    public bool IsNetworkMirror { get { return _networkMirror; } }
    public float PreparationProgress
    {
        get
        {
            return _networkMirror ? _networkPreparationProgress :
                _matchPrewarm != null ? _matchPrewarm.Progress01 : 0f;
        }
    }

    public void ApplyNetworkSnapshot(NetSnapshotMessage snapshot)
    {
        if (!_networkMirror || snapshot == null || _config == null)
        {
            return;
        }
        _networkRoundTimeRemaining = Mathf.Max(0f, snapshot.RoundTimeRemaining);
        _networkPreparationProgress = Mathf.Clamp01(snapshot.PreparationProgress);
        _roundIndex = snapshot.RoundIndex;
        for (int i = 0; i < snapshot.Teams.Count; i++)
        {
            NetTeamSnapshot team = snapshot.Teams[i];
            if (_teamScores.ContainsKey(team.Team))
            {
                _teamScores[team.Team] = team.Score;
                _teamRoundWins[team.Team] = team.RoundWins;
            }
        }
        for (int i = 0; i < snapshot.Entities.Count; i++)
        {
            NetEntitySnapshot entity = snapshot.Entities[i];
            MatchParticipant participant = GetParticipantBySlot(entity.Slot);
            if (participant == null)
            {
                continue;
            }
            bool isAlive = (entity.Flags & 1) != 0;
            participant.ApplyNetworkStats(entity.Kills, entity.Deaths,
                entity.Assists, entity.Score);
            CharacterHealth health = participant.Health;
            if (!health && participant.Info)
            {
                participant.Info.TryGetComponent(out health);
            }
            if (health)
            {
                health.ApplyNetworkHealth(entity.Health);
            }
            participant.ApplyNetworkAliveState(isAlive);
            PlayerLifeCtrl life = null;
            if (participant.Info)
            {
                participant.Info.TryGetComponent(out life);
            }
            if (life && isAlive == life.IsDead)
            {
                if (isAlive)
                {
                    life.ApplyNetworkRespawn();
                }
                else
                {
                    life.ApplyNetworkDeath();
                }
            }
            ParticipantStatChanged?.Invoke(participant);
        }
        if (snapshot.State <= (byte)MatchState.RoundOver)
        {
            SetState((MatchState)snapshot.State);
        }
    }

    public bool StartNetworkMirror(MatchConfig config)
    {
        if (config == null || !config.Mode)
        {
            return false;
        }
        ResetRuntimeData();
        LocalChatService.Clear("Match");
        _matchSceneHandle = SceneManager.GetActiveScene().handle;
        _matchHistorySaveTask = null;
        LocalMatchSummary = null;
        _localMatchSettled = true;
        _networkMirror = true;
        _networkResultApplied = false;
        _networkResultRecord = null;
        _networkBombState = 255;
        _networkBombCarrierSlot = 255;
        _networkRoundTimeRemaining = 0f;
        _networkPreparationProgress = 0f;
        _config = config;
        AttachNetworkRoster();
        _historyAccountId = AccountDataService.ActiveAccountId;
        _replayModeAllowsHighlight = false;
        _highlightTracker = null;
        _replayRecorder = null;
        _replayTransport = null;
        _bestReplayClip = null;
        _bestReplayResolved = false;
        _personalReplayClips.Clear();
        InitializeRoundStructure();
        SetState(MatchState.Preparing);
        BuildRoster(config.Slots);
        BindSpawnZones();
        _rules = new NetworkMirrorRules();
        _rules.OnMatchStart();
        SetupModeRuntime();
        InjectSpawnData();
        BindExistingLocalPlayer();
        RosterChanged?.Invoke();
        return true;
    }

    private void AttachNetworkRoster()
    {
        DetachNetworkRoster();
        NetworkMgr network = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (network == null)
        {
            return;
        }
        _networkRosterSource = network;
        _networkRosterSource.RosterChanged += HandleNetworkRosterChanged;
    }

    private void DetachNetworkRoster()
    {
        if (_networkRosterSource == null)
        {
            return;
        }
        _networkRosterSource.RosterChanged -= HandleNetworkRosterChanged;
        _networkRosterSource = null;
    }

    private void HandleNetworkRosterChanged()
    {
        if (_networkRosterSource == null || _config == null ||
            _networkRosterSource.Role == NetworkRole.Offline)
        {
            return;
        }
        NetworkState state = _networkRosterSource.State;
        if (state != NetworkState.InMatch && state != NetworkState.PostGame)
        {
            return;
        }
        IReadOnlyList<NetParticipantEntry> networkRoster = _networkRosterSource.Roster;
        if (networkRoster == null || networkRoster.Count == 0)
        {
            return;
        }
        for (int i = _roster.Count - 1; i >= 0; i--)
        {
            MatchParticipant participant = _roster[i];
            if (participant == null || participant.IsAI || participant.IsLocalPlayer ||
                string.IsNullOrEmpty(participant.ParticipantId))
            {
                continue;
            }
            if (ContainsNetworkParticipant(networkRoster, participant.ParticipantId))
            {
                continue;
            }
            RemoveNetworkParticipant(participant);
        }
    }

    private static bool ContainsNetworkParticipant(
        IReadOnlyList<NetParticipantEntry> roster, string participantId)
    {
        for (int i = 0; i < roster.Count; i++)
        {
            NetParticipantEntry entry = roster[i];
            if (entry != null && string.Equals(entry.ParticipantId, participantId, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private void RemoveNetworkParticipant(MatchParticipant participant)
    {
        bool matchActive = _state != MatchState.Idle && _state != MatchState.MatchOver;
        if (matchActive)
        {
            CaptureDepartedParticipant(participant);
        }
        int slot = participant.Slot;
        UnbindParticipant(participant);
        _roster.Remove(participant);
        _participantsBySlot.Remove(slot);
        if (_participantsByTeam.TryGetValue(participant.Team, out List<MatchParticipant> team))
        {
            team.Remove(participant);
        }
        if (_networkRosterSource != null)
        {
            NetworkAvatarFactory avatarFactory = _networkRosterSource.GetComponent<NetworkAvatarFactory>();
            if (avatarFactory)
            {
                avatarFactory.RemoveSlot(slot);
            }
        }
        RosterChanged?.Invoke();
        if (matchActive && _networkRosterSource != null && _networkRosterSource.IsHost &&
            _state != MatchState.Idle && _state != MatchState.MatchOver &&
            HasEmptyTeam())
        {
            MatchParticipant remaining = FindRemainingParticipant();
            int winningTeam = remaining != null ? remaining.Team : GetForfeitWinningTeam();
            _finalPlayerRanks = null;
            FinishMatch(winningTeam);
        }
    }

    public bool ApplyNetworkMatchResult(NetMatchResultMessage result)
    {
        if (!_networkMirror || result == null || _networkResultApplied || _config == null)
        {
            return false;
        }
        _networkResultApplied = true;
        _localMatchSettled = true;
        _networkRoundTimeRemaining = 0f;
        _networkPreparationProgress = 0f;
        for (int i = 0; i < result.Teams.Count; i++)
        {
            NetTeamSnapshot team = result.Teams[i];
            if (_teamScores.ContainsKey(team.Team))
            {
                _teamScores[team.Team] = team.Score;
                _teamRoundWins[team.Team] = team.RoundWins;
            }
        }
        for (int i = 0; i < result.Results.Count; i++)
        {
            NetParticipantResult entry = result.Results[i];
            MatchParticipant participant = GetParticipantBySlot(entry.Slot);
            if (participant == null)
            {
                continue;
            }
            participant.ApplyNetworkDetailedStats(entry.Kills, entry.HeadshotKills,
                entry.BestKillStreak, entry.Deaths, entry.Assists, entry.Score);
            ParticipantStatChanged?.Invoke(participant);
        }
        MatchParticipant local = LocalParticipant;
        if (local != null)
        {
            MatchHistoryRecord record = new MatchHistoryRecord(_config, _roster,
                local, result.WinningTeam, result.FriendlyScore, result.HostileScore);
            for (int i = 0; i < result.Results.Count; i++)
            {
                NetParticipantResult entry = result.Results[i];
                MatchParticipant active = GetParticipantBySlot(entry.Slot);
                if (active == null)
                {
                    record.AddPlayerRecord(new MatchHistoryPlayerRecord(entry));
                }
                else
                {
                    if (entry.Rank > 0) record.SetPlayerRank(entry.Slot, entry.Rank);
                    if (entry.LeftEarly) record.SetPlayerLeftEarly(entry.Slot, true);
                }
                record.SetWeaponStatistics(entry.Slot,
                    NetworkMatchResult.ConvertWeapons(entry.Weapons));
            }
            record.SetHighlightSlot(result.HighlightSlot);
            _networkResultRecord = record;
            _matchHistorySaveTask = SettleLocalMatchAsync(_historyAccountId, record);
        }
        SetState(MatchState.MatchOver, result.WinningTeam);
        MatchFinished?.Invoke(result.WinningTeam);
        return true;
    }

    public void ApplyNetworkBombState(NetBombStateMessage state)
    {
        if (!_networkMirror || state == null)
        {
            return;
        }
        if (state.State == (byte)BombEntityState.Planted)
        {
            SimulationLifecycle.ConfigureRoundTimer(state.FuseRemaining);
        }
        _networkBombState = state.State;
        if (state.CarrierSlot == _networkBombCarrierSlot)
        {
            return;
        }
        _networkBombCarrierSlot = state.CarrierSlot;
        MatchParticipant carrier = state.CarrierSlot != 255
            ? GetParticipantBySlot(state.CarrierSlot) : null;
        BombCarrierChanged?.Invoke(carrier != null ? carrier.Info : null);
    }

    public void ApplyNetworkBombEvent(NetBombEventMessage message)
    {
        if (!_networkMirror || message == null)
        {
            return;
        }
        if (message.Kind == (byte)NetBombEventKind.Planted)
        {
            BombPlanted?.Invoke();
        }
        else if (message.Kind == (byte)NetBombEventKind.Defused)
        {
            BombDefused?.Invoke();
        }
        else if (message.Kind == (byte)NetBombEventKind.Exploded)
        {
            BombExploded?.Invoke();
        }
        if (message.Slot != 255)
        {
            MatchParticipant participant = GetParticipantBySlot(message.Slot);
            BombCarrierChanged?.Invoke(participant != null ? participant.Info : null);
        }
    }

    public void ApplyNetworkKill(NetKillEventMessage message)
    {
        if (!_networkMirror || message == null)
        {
            return;
        }
        MatchParticipant killer = GetParticipantBySlot(message.KillerSlot);
        MatchParticipant victim = GetParticipantBySlot(message.VictimSlot);
        if (killer == null || victim == null)
        {
            return;
        }
        KillAwarded?.Invoke(new KillAwardedEvent(killer, victim,
            message.WeaponId, message.WeaponName, message.WasHeadshot,
            (WeaponCategory)message.WeaponCategory, 0f, 0d, message.RoundIndex));
    }

    public void ApplyNetworkDamage(NetDamageAppliedMessage message)
    {
        if (!_networkMirror || message == null)
        {
            return;
        }
        NetworkDamageApplied?.Invoke(message);
    }

    public void ApplyNetworkThrowables(byte slot, int[] tacticalCounts, int[] damageCounts)
    {
        if (!_networkMirror)
        {
            return;
        }
        MatchParticipant participant = GetParticipantBySlot(slot);
        if (participant == null || !participant.IsLocalPlayer || !participant.Health)
        {
            return;
        }
        PlayerThrowableCtrl throwables = participant.Health.GetComponent<PlayerThrowableCtrl>();
        if (throwables)
        {
            throwables.ApplyNetworkCounts(tacticalCounts, damageCounts);
        }
    }

    public void ApplyNetworkState(byte state)
    {
        if (!_networkMirror || state > (byte)MatchState.RoundOver)
        {
            return;
        }
        SetState((MatchState)state);
    }

    public void ApplyNetworkBestReplayClip(MatchReplayClip clip)
    {
        if (!_networkMirror)
        {
            return;
        }
        _bestReplayResolved = true;
        if (clip == null || !clip.IsValid)
        {
            return;
        }
        _bestReplayClip = clip;
        PublishPostMatchReplay();
    }

    public Task ApplyNetworkPersonalReplay(MatchReplayClip clip)
    {
        if (!_networkMirror || clip == null || !clip.IsValid ||
            _networkResultRecord == null)
        {
            return Task.CompletedTask;
        }
        MatchParticipant local = LocalParticipant;
        if (local == null)
        {
            return Task.CompletedTask;
        }
        return SaveLocalReplayAsync(_historyAccountId, _networkResultRecord, local, clip);
    }

    public bool StartMatch(MatchConfig config)
    {
        if (config == null || !config.Mode)
        {
            Debug.LogError("无法开始对局：缺少有效的模式配置。", this);
            return false;
        }
        if (config.Map && !config.Map.SupportsMode(config.Mode.Kind))
        {
            Debug.LogError(
                $"地图 {config.Map.DisplayName} 不支持模式 {config.Mode.DisplayName}。",
                this);
            return false;
        }

        ResetRuntimeData();
        LocalChatService.Clear("Match");
        _matchSceneHandle = SceneManager.GetActiveScene().handle;
        _matchHistorySaveTask = null;
        LocalMatchSummary = null;
        _localMatchSettled = false;
        _config = config;
        AttachNetworkRoster();
        _historyAccountId = AccountDataService.ActiveAccountId;
        MatchHighlightConfig highlightConfig = new MatchHighlightConfig(config.Registry);
        _replayModeAllowsHighlight = highlightConfig.Enabled;
        if (!MatchReplaySwitch.Enabled)
        {
            highlightConfig.SetEnabled(false);
        }
        _highlightTracker = new MatchHighlightTracker(highlightConfig);
        _highlightTracker.PeakChanged += HandleHighlightPeakChanged;
        _highlightTracker.PersonalPeakChanged += HandlePersonalHighlightPeakChanged;
        _replayRecorder = new MatchReplayRecorder(_highlightTracker.Config);
        _replayTransport = new LocalMatchReplayTransport();
        InitializeRoundStructure();
        EnsureMatchPrewarm();
        SetState(MatchState.Preparing);
        BuildRoster(config.Slots);
        BindSpawnZones();
        _rules = CreateRules(config.Mode.Kind, config);
        _rules.OnMatchStart();
        SetupModeRuntime();
        InjectSpawnData();
        BindExistingLocalPlayer();
        _matchPrewarm?.Begin(_roster, _config);
        RosterChanged?.Invoke();
        BeginRound();
        if (_state == MatchState.Preparing)
        {
            SetMovementLocked(false);
            SetWarmupRespawnPolicy();
        }
        return true;
    }

    public void ConfigureSavedReplay(MatchConfig config)
    {
        ResetRuntimeData();
        _config = config;
        _rules = null;
        _state = MatchState.Idle;
        _localMatchSettled = true;
        _matchSceneHandle = SceneManager.GetActiveScene().handle;
        if (config != null)
        {
            BuildRoster(config.Slots);
        }
        RosterChanged?.Invoke();
    }

    public void StopMatch()
    {
        StopMatch(false);
    }

    private void StopMatch(bool leavingScene)
    {
        if (leavingScene)
        {
            if (_state != MatchState.Idle && _state != MatchState.MatchOver)
            {
                SettleLocalMatch(GetForfeitWinningTeam());
            }
            SuspendLiveGameplay();
            SuspendSceneExitInput();
        }

        ResetRuntimeData(!leavingScene);
        _networkMirror = false;
        _matchPrewarm?.Release();
        _config = null;
        _rules = null;
        DetachNetworkRoster();
        SetState(MatchState.Idle);
        RosterChanged?.Invoke();
        if (leavingScene)
        {
            KeepSceneExitGameplaySuspended();
        }
    }

    private void EnsureMatchPrewarm()
    {
        if (!_matchPrewarm)
        {
            _matchPrewarm = GetComponent<MatchPrewarmSystem>();
            if (!_matchPrewarm)
            {
                _matchPrewarm = gameObject.AddComponent<MatchPrewarmSystem>();
            }
        }
        _matchPrewarm.ResetForMatch();
    }
    public bool BeginRound()
    {
        if (_config == null || _rules == null ||
            (_state != MatchState.Preparing && _state != MatchState.RoundOver))
        {
            return false;
        }

        _roundStartRequested = true;
        SetMovementLocked(true);
        TryStartCountdown();
        return true;
    }

    public bool EndRound(int winningTeam)
    {
        if (_state != MatchState.InRound || _isEndingRound)
        {
            return false;
        }

        _isEndingRound = true;
        _assistTracker.Clear();
        AddRoundWin(winningTeam);
        _rules?.OnRoundEnd(winningTeam == _bombAttackerTeam);
        SetRoundRespawnPolicy(false);
        NotifyAiRoundEnd(winningTeam);
        _bombEconomy?.AwardRound(winningTeam);
        SetMovementLocked(true);
        SetState(MatchState.RoundOver, winningTeam);

        int roundWinScore = _config.Registry.GetInt("score.roundWin", 0);
        if (roundWinScore > 0)
        {
            AwardTeamScoreToParticipants(winningTeam, roundWinScore);
        }

        bool usesRounds = _config.Registry.GetBool(
            "match.usesRounds",
            _config.Mode.WinCondition == WinConditionType.RoundWins);
        bool fixedBombSeries = _config.Mode.Kind == ModeKind.Bomb;
        if (!usesRounds)
        {
            FinishMatch(winningTeam);
        }
        else
        {
            if (fixedBombSeries)
            {
                if (BombSeriesFormat.IsMatchWon(GetTeamRoundWins(winningTeam),
                        CompletedRoundCount, _bombRegulationRoundCount,
                        _bombOvertimeHalfRounds))
                {
                    FinishMatch(winningTeam);
                    _isEndingRound = false;
                    return true;
                }
                if (CompletedRoundCount == _bombRegulationRoundCount)
                {
                    _totalRoundCount = _bombRegulationRoundCount +
                        _bombOvertimeHalfRounds * 2;
                }
                TrySwapBombSides();
            }
            else
            {
                int roundsToWin = _config.Registry.GetInt(
                    "match.roundsToWin",
                    _config.Registry.GetInt("bomb.roundsToWin",
                        _config.Mode.ScoreToWin));
                if (GetTeamRoundWins(winningTeam) >= Mathf.Max(1, roundsToWin))
                {
                    FinishMatch(winningTeam);
                    _isEndingRound = false;
                    return true;
                }
            }
            float delay = Mathf.Max(0f,
                _config.Registry.GetFloat("match.roundRestartDelay",
                    _config.Registry.GetFloat("bomb.roundRestartDelay", 4f)));
            _nextRoundStartTime = Time.unscaledTime + delay;
        }

        _isEndingRound = false;
        return true;
    }

    public void FinishMatch(int winningTeam)
    {
        if (_state == MatchState.Idle || _state == MatchState.MatchOver)
        {
            return;
        }

        if (_state == MatchState.InRound)
        {
            _rules?.OnRoundEnd(winningTeam == _bombAttackerTeam);
            SetRoundRespawnPolicy(false);
        }

        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant participant = _roster[i];
            if (participant != null && participant.Info &&
                participant.Info.TryGetComponent(out PlayerLifeCtrl life))
            {
                life.SetAutoRespawn(false);
            }
        }

        int matchWinScore = _config != null
            ? _config.Registry.GetInt("score.matchWin", 0)
            : 0;
        if (matchWinScore > 0)
        {
            AwardTeamScoreToParticipants(winningTeam, matchWinScore);
        }

        SetMovementLocked(true);
        SetState(MatchState.MatchOver, winningTeam, BuildFinishedReplayClips);
        _nextRoundStartTime = -1f;
        SettleLocalMatch(winningTeam);
        MatchFinished?.Invoke(winningTeam);
    }

    private void BuildFinishedReplayClips()
    {
        _personalReplayClips.Clear();
        if (_replayRecorder == null)
        {
            _bestReplayClip = null;
            return;
        }

        IReadOnlyDictionary<int, MatchReplayClip> clips =
            _replayRecorder.BuildPersonalClips(_config, _roster);
        foreach (KeyValuePair<int, MatchReplayClip> entry in clips)
        {
            _personalReplayClips.Add(entry.Key, entry.Value);
        }

        _bestReplayClip = SelectAndMarkPostMatchBestReplayClip(
            BestHighlight, _personalReplayClips, _roster);
    }

    internal static MatchReplayClip SelectAndMarkPostMatchBestReplayClip(
        MatchHighlightPeak best,
        IReadOnlyDictionary<int, MatchReplayClip> personalClips,
        IReadOnlyList<MatchParticipant> roster)
    {
        MatchReplayClip bestClip = null;
        MatchParticipant bestParticipant = null;
        if (personalClips != null && best != null &&
            personalClips.TryGetValue(best.ParticipantSlot, out MatchReplayClip peakClip) &&
            peakClip != null && peakClip.IsValid)
        {
            bestClip = peakClip;
        }
        else if (personalClips != null && roster != null)
        {
            for (int i = 0; i < roster.Count; i++)
            {
                MatchParticipant participant = roster[i];
                if (participant == null ||
                    !personalClips.TryGetValue(participant.Slot, out MatchReplayClip candidate) ||
                    candidate == null || !candidate.IsValid)
                {
                    continue;
                }

                if (bestClip == null || candidate.HighlightScore > bestClip.HighlightScore ||
                    (Mathf.Approximately(candidate.HighlightScore, bestClip.HighlightScore) &&
                        IsRankedAhead(participant, bestParticipant)))
                {
                    bestClip = candidate;
                    bestParticipant = participant;
                }
            }
        }

        if (personalClips != null)
        {
            foreach (MatchReplayClip clip in personalClips.Values)
            {
                if (clip != null)
                {
                    clip.Kind = clip == bestClip
                        ? MatchReplayKind.MatchBest
                        : MatchReplayKind.PersonalBest;
                }
            }
        }

        return bestClip;
    }

    public MatchReplayClip CreateReplayPreview()
    {
        return _state == MatchState.InRound
            ? _replayRecorder?.CreatePreviewClip(_config, _roster) : null;
    }

    public void SetPostMatchTransitionMovement(bool enabled)
    {
        if (_state != MatchState.MatchOver)
        {
            return;
        }

        SetMovementLocked(!enabled);
    }

    public void SuspendLiveGameplayForPostMatch()
    {
        if (_state != MatchState.MatchOver)
        {
            return;
        }

        SuspendLiveGameplay();
    }

    private void SuspendLiveGameplay()
    {
        if (_postMatchGameplaySuspended)
        {
            return;
        }

        _postMatchGameplaySuspended = true;
        SetMovementLocked(true);
        SuspendPostMatchComponent(FindFirstObjectByType<LocalPlayerSpectatorCtrl>(
            FindObjectsInactive.Include));
        for (int i = 0; i < _roster.Count; i++)
        {
            PlayerInfo actor = _roster[i].Info;
            if (!actor) continue;
            SuspendPostMatchComponent(actor.GetComponent<PlayerLifeCtrl>());
            SuspendPostMatchComponent(actor.GetComponent<AIPlayerCtrl>());
            SuspendPostMatchComponent(actor.GetComponent<PlayerActionCtrl>());
            SuspendPostMatchComponent(actor.GetComponent<PlayerMoveCtrl>());
            SuspendPostMatchComponent(actor.GetComponent<PlayerAimCtrl>());
            SuspendPostMatchComponent(actor.GetComponent<WeaponCombatCtrl>());
            SuspendPostMatchComponent(actor.GetComponent<WeaponActionCtrl>());
            SuspendPostMatchComponent(actor.GetComponent<PlayerMeleeCombatCtrl>());
            SuspendPostMatchComponent(actor.GetComponent<BombInteractCtrl>());
            SuspendPostMatchComponent(actor.GetComponent<PlayerAnimationCtrl>());
            WeaponFeedbackCtrl feedback = actor.GetComponent<WeaponFeedbackCtrl>();
            if (feedback) feedback.StopActivePresentation();
            SuspendPostMatchComponent(feedback);
        }

        WeaponProjectileCtrl[] projectiles = FindObjectsByType<WeaponProjectileCtrl>(
            FindObjectsSortMode.None);
        for (int i = 0; i < projectiles.Length; i++)
        {
            if (projectiles[i]) projectiles[i].gameObject.SetActive(false);
        }
    }

    private void SuspendSceneExitInput()
    {
        for (int i = 0; i < _roster.Count; i++)
        {
            PlayerInfo actor = _roster[i].Info;
            if (actor) SuspendPostMatchComponent(actor.GetComponent<PlayerInputCtrl>());
        }
    }

    public void PublishPostMatchReplay()
    {
        if (_state != MatchState.MatchOver || !_postMatchGameplaySuspended ||
            _postMatchReplayPublished || _bestReplayClip == null)
        {
            return;
        }

        _postMatchReplayPublished = true;
        _replayTransport?.Publish(_bestReplayClip);
    }

    private void SuspendPostMatchComponent(Behaviour component)
    {
        if (!component || !component.enabled) return;
        component.enabled = false;
        _postMatchSuspendedBehaviours.Add(component);
    }

    private void RestorePostMatchGameplay()
    {
        if (!_postMatchGameplaySuspended) return;
        _postMatchGameplaySuspended = false;
        for (int i = 0; i < _postMatchSuspendedBehaviours.Count; i++)
        {
            Behaviour component = _postMatchSuspendedBehaviours[i];
            if (component) component.enabled = true;
        }
        _postMatchSuspendedBehaviours.Clear();
    }

    private void KeepSceneExitGameplaySuspended()
    {
        for (int i = 0; i < _postMatchSuspendedBehaviours.Count; i++)
        {
            Behaviour component = _postMatchSuspendedBehaviours[i];
            if (component) component.enabled = false;
        }
        _postMatchSuspendedBehaviours.Clear();
        _postMatchGameplaySuspended = false;
    }

    private void SettleLocalMatch(int winningTeam)
    {
        MatchParticipant local = LocalParticipant;
        if (local == null || _config == null)
        {
            return;
        }
        if (_localMatchSettled)
        {
            if (!_networkMirror || _networkResultApplied ||
                _state == MatchState.Idle || _state == MatchState.MatchOver)
            {
                return;
            }
        }
        _localMatchSettled = true;
        GameplayMatchLifecycleState result = CreateLifecycleState(_state, winningTeam);
        string rulesType = _config.Registry.GetString("rules.type",
            _config.Mode && _config.Mode.Kind == ModeKind.Solo ? "solo" : string.Empty);
        int hostileScore = result.HostileScore;
        if (string.Equals(rulesType, "solo", StringComparison.OrdinalIgnoreCase))
        {
            hostileScore = 0;
            for (int i = 0; i < _roster.Count; i++)
                if (_roster[i] != local) hostileScore = Mathf.Max(hostileScore, _roster[i].Kills);
        }
        MatchHistoryRecord record = new MatchHistoryRecord(
            _config, _roster, local, winningTeam, result.FriendlyScore, hostileScore);
        ApplyHistoryParticipants(record);
        if (local.Info && local.Info.TryGetComponent(out CombatScore combatScore))
            record.SetWeaponStatistics(local.Slot, combatScore.CaptureWeaponStatistics());
        bool leftEarly = _state != MatchState.MatchOver;
        LocalMatchLeftEarly = leftEarly;
        if (leftEarly)
        {
            record.SetLeftEarly(true);
            record.SetPlayerLeftEarly(local.Slot, true);
            record.SetHighlightSlot(-1);
        }
        else
        {
            int highlightSlot = _highlightTracker != null && _highlightTracker.BestPeak != null
                ? _highlightTracker.BestPeak.ParticipantSlot : -1;
            if (IsDepartedSlot(highlightSlot))
            {
                highlightSlot = -1;
            }
            record.SetHighlightSlot(highlightSlot);
        }
        Task historySave = SettleLocalMatchAsync(_historyAccountId, record);
        Task replaySave = _state == MatchState.MatchOver && !local.IsAI &&
            _personalReplayClips.TryGetValue(local.Slot, out MatchReplayClip clip)
            ? SaveLocalReplayAsync(_historyAccountId, record, local, clip)
            : Task.CompletedTask;
        _matchHistorySaveTask = Task.WhenAll(historySave, replaySave);
    }

    private async Task SaveLocalReplayAsync(string accountId, MatchHistoryRecord matchRecord,
        MatchParticipant participant, MatchReplayClip clip)
    {
        try
        {
            if (_accountReplayService == null)
            {
                _accountReplayService = AccountReplayService.CreateLocalService();
            }

            string modelId = participant.ConfiguredModelId;
            if (string.IsNullOrWhiteSpace(modelId) && clip.Bootstraps.Count > 0)
            {
                List<MatchReplayActorBootstrap> actors = clip.Bootstraps[0].Actors;
                for (int i = 0; i < actors.Count; i++)
                {
                    if (actors[i].Slot == participant.Slot)
                    {
                        modelId = actors[i].ModelId;
                        break;
                    }
                }
            }

            AccountReplayRecord replayRecord = new AccountReplayRecord
            {
                ReplayId = Guid.NewGuid().ToString("N"),
                MatchId = matchRecord.MatchId,
                CreatedAtUtc = matchRecord.FinishedAtUtc,
                ModeId = matchRecord.ModeId,
                ModeName = matchRecord.ModeName,
                MapId = matchRecord.MapId,
                MapName = matchRecord.MapName,
                MapPreviewResourceId = matchRecord.MapPreviewResourceId,
                ModelId = modelId,
                Kind = clip.Kind,
                Duration = clip.Duration
            };
            if (!await _accountReplayService.SaveReplayAsync(accountId, replayRecord, clip))
            {
                Debug.LogWarning("记录本人最佳回放失败：回放文件未成功写入。");
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("记录本人最佳回放失败：" + exception.Message);
        }
    }

    internal IReadOnlyList<MatchHistoryPlayerRecord> DepartedPlayers
    {
        get { return _departedPlayers; }
    }

    internal int GetHistoryRank(int slot)
    {
        EnsureHistoryRanks();
        return _finalPlayerRanks.TryGetValue(slot, out int rank) ? rank : 0;
    }

    internal bool IsDepartedSlot(int slot)
    {
        if (slot < 0) return false;
        for (int i = 0; i < _departedPlayers.Count; i++)
        {
            if (_departedPlayers[i] != null && _departedPlayers[i].Slot == slot)
            {
                return true;
            }
        }
        return false;
    }

    private void CaptureDepartedParticipant(MatchParticipant participant)
    {
        if (participant == null)
        {
            return;
        }
        bool solo = _config != null && _config.Mode != null &&
            _config.Mode.Kind == ModeKind.Solo;
        List<MatchParticipant> active = new List<MatchParticipant>(_roster);
        active.Sort(new HistoryParticipantComparer(solo));
        HashSet<int> occupied = new HashSet<int>();
        for (int i = 0; i < _departedPlayers.Count; i++)
        {
            if (_departedPlayers[i] != null) occupied.Add(_departedPlayers[i].Rank);
        }
        int total = active.Count + occupied.Count;
        int activeIndex = 0;
        int rank = 0;
        for (int position = 1; position <= total; position++)
        {
            if (occupied.Contains(position)) continue;
            if (activeIndex >= active.Count) break;
            if (active[activeIndex] == participant)
            {
                rank = position;
                break;
            }
            activeIndex++;
        }
        if (rank <= 0)
        {
            rank = Mathf.Max(1, Mathf.Min(Mathf.Max(1, total),
                _roster.IndexOf(participant) + 1));
        }
        MatchHistoryPlayerRecord record = new MatchHistoryPlayerRecord(participant);
        if (participant.Info && participant.Info.TryGetComponent(out CombatScore combatScore))
        {
            record.SetWeaponStatistics(combatScore.CaptureWeaponStatistics());
        }
        record.SetLeftEarly(true);
        record.SetRank(rank);
        _departedPlayers.Add(record);
    }

    private void ApplyHistoryParticipants(MatchHistoryRecord record)
    {
        if (record == null) return;
        EnsureHistoryRanks();
        for (int i = 0; i < record.Players.Count; i++)
        {
            MatchHistoryPlayerRecord player = record.Players[i];
            if (player != null && _finalPlayerRanks.TryGetValue(player.Slot, out int rank))
            {
                record.SetPlayerRank(player.Slot, rank);
            }
        }
        for (int i = 0; i < _departedPlayers.Count; i++)
        {
            record.AddPlayerRecord(_departedPlayers[i]);
        }
    }

    private void EnsureHistoryRanks()
    {
        if (_finalPlayerRanks != null) return;
        _finalPlayerRanks = new Dictionary<int, int>();
        bool solo = _config != null && _config.Mode != null &&
            _config.Mode.Kind == ModeKind.Solo;
        HashSet<int> occupied = new HashSet<int>();
        for (int i = 0; i < _departedPlayers.Count; i++)
        {
            if (_departedPlayers[i] != null) occupied.Add(_departedPlayers[i].Rank);
        }
        List<MatchParticipant> active = new List<MatchParticipant>(_roster);
        active.Sort(new HistoryParticipantComparer(solo));
        int total = active.Count + _departedPlayers.Count;
        int index = 0;
        for (int position = 1; position <= total; position++)
        {
            if (occupied.Contains(position)) continue;
            if (index >= active.Count) break;
            _finalPlayerRanks[active[index].Slot] = position;
            index++;
        }
        int fallback = 1;
        for (int i = 0; i < active.Count; i++)
        {
            if (_finalPlayerRanks.ContainsKey(active[i].Slot)) continue;
            while (occupied.Contains(fallback) || _finalPlayerRanks.ContainsValue(fallback))
            {
                fallback++;
            }
            _finalPlayerRanks[active[i].Slot] = fallback;
        }
    }

    private sealed class HistoryParticipantComparer : IComparer<MatchParticipant>
    {
        private readonly bool _solo;

        public HistoryParticipantComparer(bool solo)
        {
            _solo = solo;
        }

        public int Compare(MatchParticipant first, MatchParticipant second)
        {
            return CompareHistoryParticipants(first, second, _solo);
        }
    }

    private static int CompareHistoryParticipants(
        MatchParticipant first, MatchParticipant second, bool solo)
    {
        if (first == null && second == null) return 0;
        if (first == null) return 1;
        if (second == null) return -1;
        if (!solo)
        {
            int team = first.Team.CompareTo(second.Team);
            if (team != 0) return team;
        }
        int kills = second.Kills.CompareTo(first.Kills);
        if (kills != 0) return kills;
        int deaths = first.Deaths.CompareTo(second.Deaths);
        if (deaths != 0) return deaths;
        int assists = second.Assists.CompareTo(first.Assists);
        if (assists != 0) return assists;
        int score = second.Score.CompareTo(first.Score);
        return score != 0 ? score : first.Slot.CompareTo(second.Slot);
    }

    private bool HasEmptyTeam()
    {
        foreach (KeyValuePair<int, List<MatchParticipant>> entry in _participantsByTeam)
        {
            if (entry.Value != null && entry.Value.Count == 0)
            {
                return true;
            }
        }
        return false;
    }

    private MatchParticipant FindRemainingParticipant()
    {
        MatchParticipant fallback = null;
        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant participant = _roster[i];
            if (participant == null)
            {
                continue;
            }
            if (!participant.IsAI)
            {
                return participant;
            }
            if (fallback == null)
            {
                fallback = participant;
            }
        }
        return fallback;
    }

    private int GetForfeitWinningTeam()
    {
        MatchParticipant local = LocalParticipant;
        if (local == null)
        {
            return -1;
        }
        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant participant = _roster[i];
            if (participant != null && participant.Team != local.Team)
            {
                return participant.Team;
            }
        }
        return local.Team == int.MaxValue ? local.Team - 1 : local.Team + 1;
    }

    private async System.Threading.Tasks.Task SettleLocalMatchAsync(
        string accountId,
        MatchHistoryRecord record)
    {
        AccountDataService account = AccountDataService.ForAccount(accountId);
        IReadOnlyList<AccountWeaponProficiency> before = account.WeaponProficiencies;
        bool saved = false;
        try
        {
            saved = await MatchHistoryService.SettleMatchAsync(accountId, record);
            if (!saved)
                Debug.LogError("记录本场战绩失败：本地账户数据未成功写入。");
        }
        catch (Exception exception)
        {
            Debug.LogWarning("记录本场战绩失败：" + exception.Message);
        }
        LocalMatchSummary = new MatchPostGameSummary(accountId, record,
            before, account.WeaponProficiencies, saved);
    }

    public bool BindParticipant(int slot, CharacterHealth actor)
    {
        if (!actor || !actor.PlayerInfo)
        {
            return false;
        }

        return BindParticipantInternal(slot, actor.PlayerInfo, actor);
    }

    public bool BindParticipant(int slot, PlayerInfo info)
    {
        if (!info || !info.TryGetComponent(out CharacterHealth health))
        {
            return false;
        }

        return BindParticipantInternal(slot, info, health);
    }

    public bool BindLocalPlayer(PlayerInfo info)
    {
        if (!info)
        {
            return false;
        }

        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant participant = _roster[i];
            if (participant.IsLocalPlayer && !participant.IsBound)
            {
                return BindParticipant(participant.Slot, info);
            }
        }

        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant participant = _roster[i];
            if (!participant.IsAI && !participant.IsBound)
            {
                return BindParticipant(participant.Slot, info);
            }
        }

        return false;
    }

    public MatchParticipant GetParticipant(PlayerInfo info)
    {
        if (!info)
        {
            return null;
        }

        _participantsByInfo.TryGetValue(info, out MatchParticipant participant);
        return participant;
    }

    public MatchParticipant GetParticipantBySlot(int slot)
    {
        _participantsBySlot.TryGetValue(slot, out MatchParticipant participant);
        return participant;
    }

    public bool TryBeginPossession(MatchParticipant owner, MatchParticipant actor)
    {
        if (_state != MatchState.InRound || owner == null || actor == null ||
            !owner.IsBound || !actor.IsBound || !actor.IsAlive ||
            !_roster.Contains(owner) || !_roster.Contains(actor))
        {
            return false;
        }

        return _possessionRegistry.TryAcquire(owner, actor);
    }

    public void EndPossession(MatchParticipant actor)
    {
        _possessionRegistry.ReleaseByActor(actor);
    }

    public MatchParticipant GetStatOwner(MatchParticipant actor)
    {
        return _possessionRegistry.GetStatOwner(actor);
    }

    public int GetTeam(PlayerInfo info)
    {
        MatchParticipant participant = GetParticipant(info);
        return participant != null ? participant.Team : -1;
    }

    public MatchRespawnPolicy GetRespawnPolicy(MatchParticipant participant)
    {
        if (_config == null || !_config.Mode)
        {
            return new MatchRespawnPolicy(true, true, false, 10f);
        }

        float delay = _config.Registry.GetFloat(
            "match.respawnDelay",
            _config.Registry.GetFloat(
                "tdm.respawnDelay",
                _config.Mode.RespawnDelay));
        if (_state == MatchState.Preparing)
        {
            float warmupDelay = ResolveWarmupRespawnDelay(delay);
            return new MatchRespawnPolicy(true, true, false, warmupDelay);
        }
        bool elimination = _config.Registry.GetBool(
            "features.eliminationRounds",
            _config.Mode.Kind == ModeKind.Bomb);
        bool allowsRespawn = !elimination && GetModeRespawnEnabled();
        return new MatchRespawnPolicy(
            allowsRespawn,
            allowsRespawn,
            elimination,
            delay);
    }

    public SpawnProtectionPolicy GetSpawnProtectionPolicy(MatchParticipant participant)
    {
        if (_config == null)
        {
            return new SpawnProtectionPolicy(false, false, 0f, 0f);
        }

        ModeConfigRegistry registry = _config.Registry;
        return new SpawnProtectionPolicy(
            registry.GetBool("spawnProtection.enabled", false),
            registry.GetBool("spawnProtection.holdInsideSpawnZone", false),
            registry.GetFloat("spawnProtection.duration", 0f),
            registry.GetFloat("spawnProtection.exitGraceDuration", 0f));
    }

    public bool IsFriendly(PlayerInfo first, PlayerInfo second)
    {
        MatchParticipant firstParticipant = GetParticipant(first);
        MatchParticipant secondParticipant = GetParticipant(second);
        return firstParticipant != null && secondParticipant != null &&
            firstParticipant.Team == secondParticipant.Team;
    }

    public bool IsFriendlyToLocal(MatchParticipant participant)
    {
        MatchParticipant local = LocalParticipant;
        return local != null
            ? AreFriendlyParticipants(local, participant)
            : participant != null && participant.Team == 0;
    }

    public bool AreFriendlyParticipants(MatchParticipant listener, MatchParticipant speaker)
    {
        if (listener == null || speaker == null)
        {
            return false;
        }

        bool solo = _config != null && _config.Mode &&
            _config.Mode.Kind == ModeKind.Solo;
        return listener == speaker || !solo && listener.Team == speaker.Team;
    }

    public int GetFriendlyTeamScore()
    {
        return GetTeamScore(LocalTeam);
    }

    public int GetHostileTeamScore()
    {
        return GetTeamScore(GetHostileTeam());
    }

    public int GetFriendlyTeamRoundWins()
    {
        return GetTeamRoundWins(LocalTeam);
    }

    public int GetHostileTeamRoundWins()
    {
        return GetTeamRoundWins(GetHostileTeam());
    }

    private int GetHostileTeam()
    {
        int friendlyTeam = LocalTeam;
        for (int i = 0; i < _roster.Count; i++)
        {
            if (_roster[i].Team != friendlyTeam)
            {
                return _roster[i].Team;
            }
        }
        return friendlyTeam == 0 ? 1 : 0;
    }

    public bool IsEnemy(PlayerInfo first, PlayerInfo second)
    {
        MatchParticipant firstParticipant = GetParticipant(first);
        MatchParticipant secondParticipant = GetParticipant(second);
        return firstParticipant != null && secondParticipant != null &&
            !AreFriendlyParticipants(firstParticipant, secondParticipant);
    }

    public bool CanDamage(PlayerInfo instigator, PlayerInfo victim)
    {
        if (_networkMirror)
        {
            return false;
        }
        if (_state == MatchState.Idle || !instigator || !victim || instigator == victim)
        {
            return true;
        }

        MatchParticipant attacker = GetParticipant(instigator);
        MatchParticipant target = GetParticipant(victim);
        if (attacker == null || target == null)
        {
            return true;
        }

        return !AreFriendlyParticipants(attacker, target);
    }

    public IReadOnlyList<MatchParticipant> GetParticipantsByTeam(int team)
    {
        if (_participantsByTeam.TryGetValue(team, out List<MatchParticipant> participants))
        {
            return participants;
        }

        return EmptyParticipants;
    }

    public bool IsInsideAssignedSpawnZone(PlayerInfo player)
    {
        MatchParticipant participant = GetParticipant(player);
        PlayerSpawnZone zone = FindSpawnZoneForParticipant(participant);
        return zone && player && zone.Contains(player.transform.position);
    }

    public int GetTeamScore(int team)
    {
        _teamScores.TryGetValue(team, out int score);
        return score;
    }

    public int GetTeamRoundWins(int team)
    {
        _teamRoundWins.TryGetValue(team, out int wins);
        return wins;
    }

    public void AddTeamScore(int team, int amount)
    {
        _teamScores.TryGetValue(team, out int score);
        _teamScores[team] = score + amount;
    }

    public bool ReportObjectiveWinner(int team)
    {
        if (_state != MatchState.InRound || !(_rules is BombModeRules bombRules))
        {
            return false;
        }

        bombRules.ReportObjectiveWinner(team);
        TryFinishRoundFromRules();
        return true;
    }

    public bool TryGetLeadingTeamAtScore(int minimumScore, out int team)
    {
        team = -1;
        int bestScore = minimumScore - 1;
        foreach (KeyValuePair<int, int> entry in _teamScores)
        {
            if (entry.Value <= bestScore)
            {
                continue;
            }

            bestScore = entry.Value;
            team = entry.Key;
        }

        return team >= 0;
    }

    public bool TryGetLeadingTeam(out int team)
    {
        team = -1;
        int bestScore = int.MinValue;
        bool hasTie = false;
        foreach (KeyValuePair<int, int> entry in _teamScores)
        {
            if (entry.Value > bestScore)
            {
                bestScore = entry.Value;
                team = entry.Key;
                hasTie = false;
            }
            else if (entry.Value == bestScore)
            {
                hasTie = true;
            }
        }

        return team >= 0 && !hasTie;
    }

    public bool TryGetLeadingSoloPlayer(out int team)
    {
        team = -1;
        MatchParticipant leader = null;
        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant candidate = _roster[i];
            if (!candidate.IsBound)
            {
                continue;
            }
            if (leader == null || IsRankedAhead(candidate, leader))
            {
                leader = candidate;
            }
        }

        if (leader == null)
        {
            return false;
        }

        team = leader.Team;
        return true;
    }

    private static bool IsRankedAhead(
        MatchParticipant candidate,
        MatchParticipant current)
    {
        if (candidate.Kills != current.Kills)
        {
            return candidate.Kills > current.Kills;
        }
        if (candidate.Deaths != current.Deaths)
        {
            return candidate.Deaths < current.Deaths;
        }
        if (candidate.Assists != current.Assists)
        {
            return candidate.Assists > current.Assists;
        }
        if (candidate.Score != current.Score)
        {
            return candidate.Score > current.Score;
        }

        return candidate.Slot < current.Slot;
    }

    public bool TryGetOnlyLivingTeam(out int team)
    {
        team = -1;
        int boundTeamCount = 0;
        foreach (KeyValuePair<int, List<MatchParticipant>> entry in _participantsByTeam)
        {
            bool hasBoundParticipant = false;
            for (int i = 0; i < entry.Value.Count; i++)
            {
                if (entry.Value[i].IsBound)
                {
                    hasBoundParticipant = true;
                    break;
                }
            }

            if (hasBoundParticipant)
            {
                boundTeamCount++;
            }
        }

        if (boundTeamCount < 2)
        {
            return false;
        }

        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant participant = _roster[i];
            if (!participant.IsAlive)
            {
                continue;
            }

            if (team < 0)
            {
                team = participant.Team;
            }
            else if (team != participant.Team)
            {
                team = -1;
                return false;
            }
        }

        return team >= 0;
    }

    private void HandleDamageResolved(DamageResult result)
    {
        if (_networkMirror ||
            (_state != MatchState.InRound && _state != MatchState.Preparing) ||
            result == null || !result.WasApplied || !result.Victim)
        {
            return;
        }

        MatchParticipant victimActor = GetParticipant(result.Victim);
        if (victimActor == null)
        {
            return;
        }
        if (_state == MatchState.Preparing)
        {
            if (result.WasKill)
            {
                victimActor.MarkDead();
            }
            return;
        }

        MatchParticipant attackerActor = GetParticipant(result.Instigator);
        MatchParticipant attackerOwner = GetStatOwner(attackerActor);
        MatchParticipant victimOwner = GetStatOwner(victimActor);
        bool validEnemyKill = result.WasKill && attackerActor != null &&
            attackerActor != victimActor &&
            !IsFriendly(attackerActor.Info, victimActor.Info);
        bool validEnemyImpact = attackerActor != null && attackerActor != victimActor &&
            !IsFriendly(attackerActor.Info, victimActor.Info);
        if (validEnemyImpact)
        {
            _highlightTracker?.RecordDamage(attackerOwner, result.SourceId,
                _matchTimelineTime, result.AppliedDamage,
                _roundIndex, attackerActor);
        }
        int attributedKillScore = 0;
        if (validEnemyKill)
        {
            int killScore = _config.Registry.GetInt("score.kill", 100);
            int reasonBonus = KillReasonRegistry.GetScoreBonus(result.KillReasons,
                (key, fallback) => _config.Registry.GetInt(key, fallback));
            attributedKillScore = killScore + reasonBonus;
        }

        RecordPossessedWeaponProgress(attackerOwner, attackerActor, result,
            attributedKillScore, validEnemyKill);
        if (attackerActor != null && attackerActor != victimActor &&
            !IsFriendly(attackerActor.Info, victimActor.Info))
        {
            _assistTracker.RecordDamage(
                attackerOwner,
                victimActor,
                result.AppliedDamage,
                result.Target ? result.Target.MaxHealth : 0f);
        }

        if (!result.WasKill)
        {
            return;
        }

        victimActor.MarkDead();
        victimOwner.AddDeath();
        ParticipantStatChanged?.Invoke(victimOwner);
        if (victimOwner != victimActor)
        {
            if (victimOwner.Info &&
                victimOwner.Info.TryGetComponent(out CombatScore victimScore))
            {
                victimScore.ResetWeaponKillStreak();
            }
            ParticipantStatChanged?.Invoke(victimActor);
        }
        if (validEnemyKill)
        {
            attackerOwner.RecordKill(attributedKillScore, result.WasHeadshot);
            if (attackerOwner == attackerActor && attackerOwner.Info &&
                attackerOwner.Info.TryGetComponent(out CombatScore combatScore))
            {
                combatScore.AddScore(attributedKillScore, result);
                combatScore.RecordWeaponKill(result);
            }
            attackerOwner.RecordScoreReached(++_nextKillSequence);
            AddTeamScore(attackerActor.Team, 1);
            ParticipantStatChanged?.Invoke(attackerOwner);
        }

        IReadOnlyList<MatchParticipant> assisters = validEnemyKill
            ? _assistTracker.ResolveAssists(attackerOwner, victimActor)
            : System.Array.Empty<MatchParticipant>();
        if (!validEnemyKill)
        {
            _assistTracker.ClearVictim(victimActor);
        }
        int assistScore = _config.Registry.GetInt("score.assist", 25);
        for (int i = 0; i < assisters.Count; i++)
        {
            MatchParticipant assister = assisters[i];
            if (assister == null || assister.Team == victimActor.Team)
            {
                continue;
            }

            assister.AddAssist(assistScore);
            ParticipantStatChanged?.Invoke(assister);
            AssistAwarded?.Invoke(new AssistAwardedEvent(
                assister.Info,
                victimActor.Info,
                result.SourceName));
        }

        KillAwardedEvent killEvent = new KillAwardedEvent(
            validEnemyKill ? attackerOwner : null,
            victimActor,
            result.SourceId,
            result.SourceName,
            result.WasHeadshot,
            result.SourceWeaponCategory,
            result.HitDistance,
            _matchTimelineTime,
            _roundIndex,
            validEnemyKill ? attackerActor : null,
            result.KillReasons);
        _highlightTracker?.RecordResolvedKill(killEvent, result.BodyPart);
        KillAwarded?.Invoke(killEvent);
        _possessionRegistry.ReleaseByActor(victimActor);
        TryFinishRoundFromRules();
    }

    internal static void RecordPossessedWeaponProgress(
        MatchParticipant statOwner, MatchParticipant actor, DamageResult result,
        int attributedKillScore, bool validEnemyKill)
    {
        if (statOwner == null || actor == null || statOwner == actor || result == null ||
            !statOwner.Info || !statOwner.Info.TryGetComponent(out CombatScore combatScore))
        {
            return;
        }

        combatScore.AddScore(result.AwardedScore, result);
        if (validEnemyKill && result.WasKill)
        {
            combatScore.AddScore(attributedKillScore, result);
            combatScore.RecordWeaponKill(result);
        }
    }

    private void HandleThrowableEffectApplied(
        PlayerInfo instigator, PlayerInfo victim, string weaponId)
    {
        if (_state != MatchState.InRound || !instigator || !victim ||
            string.IsNullOrWhiteSpace(weaponId) ||
            instigator == victim)
        {
            return;
        }

        MatchParticipant attacker = GetParticipant(instigator);
        MatchParticipant target = GetParticipant(victim);
        if (attacker == null || target == null || attacker == target ||
            IsFriendly(instigator, victim))
        {
            return;
        }

        _highlightTracker?.RecordThrowableEffect(GetStatOwner(attacker), weaponId,
            _matchTimelineTime,
            _roundIndex, attacker);
    }

    private void TickMatchTimeline()
    {
        if (_config == null || _state == MatchState.Idle ||
            _state == MatchState.MatchOver)
        {
            return;
        }

        _matchTimelineTime += Time.unscaledDeltaTime;
        if (_highlightTracker != null)
        {
            bool replayEnabled = MatchReplaySwitch.Enabled && _replayModeAllowsHighlight;
            if (_highlightTracker.Config.Enabled != replayEnabled)
            {
                _highlightTracker.Config.SetEnabled(replayEnabled);
                if (!replayEnabled) _replayRecorder?.SuspendRound();
            }
        }
        _highlightTracker?.Tick(_matchTimelineTime);
        _replayRecorder?.Tick(_matchTimelineTime);
    }

    private void HandleHighlightPeakChanged(MatchHighlightPeak peak)
    {
        _replayRecorder?.SelectPeak(peak);
        HighlightPeakChanged?.Invoke(peak);
    }

    private void HandlePersonalHighlightPeakChanged(MatchHighlightPeak peak)
    {
        _replayRecorder?.SelectPersonalPeak(peak);
    }

    private void PublishParticipantState(MatchParticipantChange change)
    {
        change.RoundIndex = _roundIndex;
        change.MatchTime = _matchTimelineTime;
        change.SimulationTime = Time.timeAsDouble;
        ParticipantStateChanged?.Invoke(change);
    }

    private void HandleParticipantRespawned(MatchParticipant participant)
    {
        if (!participant.Health || participant.Health.IsDead || participant.IsAlive) return;

        participant.MarkAlive();
        _assistTracker.ClearVictim(participant);
        GrantSpawnProtection(participant);
        ParticipantStatChanged?.Invoke(participant);
    }

    private bool BindParticipantInternal(int slot, PlayerInfo info, CharacterHealth health)
    {
        if (_state == MatchState.Idle || GameplaySimulation.IsReplay(info) ||
            !_participantsBySlot.TryGetValue(slot, out MatchParticipant participant))
        {
            return false;
        }

        if (_participantsByInfo.TryGetValue(info, out MatchParticipant existing) &&
            existing != participant)
        {
            return false;
        }

        UnbindParticipant(participant);
        info.SetPlayerName(participant.ConfiguredName);
        participant.Bind(info, health);
        _participantsByInfo[info] = participant;
        ApplyParticipantAuthority(participant);
        if (health.TryGetComponent(out PlayerLifeCtrl life))
        {
            PlayerSpawnZone spawnZone = FindSpawnZoneForParticipant(participant);
            if (!spawnZone && _config.Mode.Kind == ModeKind.Solo)
            {
                spawnZone = CreateFallbackSpawnZone(participant);
            }
            life.BindSpawnZone(spawnZone);
        }
        _loadoutReadyBySlot[participant.Slot] = false;
        ConfigureParticipantForMode(participant);
        BindParticipantState(participant);
        _ = ApplyConfiguredModelAsync(participant);
        if (_state == MatchState.Countdown || _state == MatchState.RoundOver)
        {
            SetParticipantMovementLocked(participant, true);
        }
        if (_roundStartRequested)
        {
            TryStartCountdown();
        }

        RosterChanged?.Invoke();
        ParticipantStatChanged?.Invoke(participant);
        return true;
    }

    private static void ApplyParticipantAuthority(MatchParticipant participant)
    {
        if (participant == null || !participant.Info ||
            !participant.Info.TryGetComponent(out PlayerControlAuthorityCtrl authority))
        {
            return;
        }

        PlayerControlAuthority targetAuthority = participant.IsLocalPlayer
            ? PlayerControlAuthority.LocalPlayer
            : participant.IsAI
                ? PlayerControlAuthority.AI
                : PlayerControlAuthority.RemotePlayer;
        authority.SetAuthority(targetAuthority);
        if (participant.Info.TryGetComponent(out PlayerControlAuthorityApplier applier))
        {
            applier.ApplyAuthority();
        }
    }

    private async Task ApplyConfiguredModelAsync(MatchParticipant participant)
    {
        if (participant == null || !participant.Info ||
            string.IsNullOrWhiteSpace(participant.ConfiguredModelId) ||
            !participant.Info.TryGetComponent(out PlayerCharacterModelCtrl models))
        {
            return;
        }

        PlayerInfo boundInfo = participant.Info;
        try
        {
            await models.SwitchModelAsync(participant.ConfiguredModelId);
        }
        catch (Exception exception)
        {
            Debug.LogError(
                $"槽位 {participant.Slot} 应用大厅角色 {participant.ConfiguredModelId} 失败：" +
                exception,
                boundInfo);
        }
    }

    private void BuildRoster(IReadOnlyList<MatchSlotConfig> slots)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            MatchSlotConfig slot = slots[i];
            if (slot == null || _participantsBySlot.ContainsKey(slot.Slot))
            {
                continue;
            }

            MatchParticipant participant = new MatchParticipant(slot);
            _roster.Add(participant);
            _participantsBySlot.Add(participant.Slot, participant);
            if (!_participantsByTeam.TryGetValue(
                participant.Team,
                out List<MatchParticipant> team))
            {
                team = new List<MatchParticipant>();
                _participantsByTeam.Add(participant.Team, team);
                _teamScores[participant.Team] = 0;
                _teamRoundWins[participant.Team] = 0;
            }
            team.Add(participant);
        }
    }

    private IModeRules CreateRules(ModeKind kind, MatchConfig config)
    {
        string fallback = kind == ModeKind.Bomb ? "bomb" :
            kind == ModeKind.TeamDeathmatch ? "tdm" :
            kind == ModeKind.Solo ? "solo" : "custom";
        switch (config.Registry.GetString("rules.type", fallback).ToLowerInvariant())
        {
            case "solo":
                return new SoloRules(this, config);
            case "tdm":
                return new TdmRules(this, config);
            case "bomb":
                return new BombModeRules(this, config);
            default:
                return new CustomRules(this, config);
        }
    }

    private void TryFinishRoundFromRules()
    {
        if (_state == MatchState.InRound && _rules != null &&
            _rules.IsRoundFinished(out int winningTeam))
        {
            EndRound(winningTeam);
        }
    }

    private void AddRoundWin(int team)
    {
        _teamRoundWins.TryGetValue(team, out int wins);
        _teamRoundWins[team] = wins + 1;
    }

    private void AwardTeamScoreToParticipants(int team, int score)
    {
        IReadOnlyList<MatchParticipant> participants = GetParticipantsByTeam(team);
        for (int i = 0; i < participants.Count; i++)
        {
            participants[i].AddScore(score);
            ParticipantStatChanged?.Invoke(participants[i]);
        }
    }

    private void RefreshAliveStates()
    {
        for (int i = 0; i < _roster.Count; i++)
        {
            _roster[i].MarkAlive();
        }
    }

    public GameplayMatchLifecycleState CaptureLifecycleState()
    {
        return CreateLifecycleState(_state, -1);
    }

    private GameplayMatchLifecycleState CreateLifecycleState(MatchState state, int winningTeam)
    {
        bool usesRoundScore = _config != null && _config.Mode &&
            (_config.Mode.Kind == ModeKind.Bomb ||
                _config.Mode.WinCondition == WinConditionType.RoundWins);
        return new GameplayMatchLifecycleState
        {
            State = state,
            RoundIndex = _roundIndex,
            FriendlyTeam = LocalTeam,
            FriendlyScore = usesRoundScore ? GetFriendlyTeamRoundWins() : GetFriendlyTeamScore(),
            HostileScore = usesRoundScore ? GetHostileTeamRoundWins() : GetHostileTeamScore(),
            CompletedRoundCount = CompletedRoundCount,
            TotalRoundCount = TotalRoundCount,
            WinningTeam = winningTeam,
            RuleTimeRemaining = _simulationLifecycle ? _simulationLifecycle.RuleTimeRemaining : 0f,
            HasTimeLimit = _simulationLifecycle && _simulationLifecycle.HasTimeLimit
        };
    }

    private void SetState(MatchState state, int winningTeam = -1, Action beforePublish = null)
    {
        if (_state == state)
        {
            return;
        }

        _state = state;
        if (_networkMirror &&
            (state == MatchState.Countdown || state == MatchState.InRound))
        {
            SetRoundRespawnPolicy(false);
        }
        if (_networkMirror &&
            (state == MatchState.Preparing || state == MatchState.InRound))
        {
            SetMovementLocked(false);
        }
        if (state != MatchState.Idle || _simulationLifecycle)
        {
            GameplayMatchLifecycle lifecycle = SimulationLifecycle;
            GameplayMatchLifecycleState transition = CreateLifecycleState(state, winningTeam);
            _replayRecorder?.RecordLifecycle(transition);
            lifecycle.ApplyState(transition);
        }
        beforePublish?.Invoke();
        RoundStateChanged?.Invoke(_state);
    }

    private void ResetRuntimeData(bool restoreExistingActors = true)
    {
        AITacticalCoordinator.ClearMatchPlans();
        LocalMatchLeftEarly = false;
        if (restoreExistingActors)
        {
            RestorePostMatchGameplay();
        }
        _postMatchReplayPublished = false;
        _matchSceneHandle = -1;
        if (_highlightTracker != null)
        {
            _highlightTracker.PeakChanged -= HandleHighlightPeakChanged;
            _highlightTracker.PersonalPeakChanged -= HandlePersonalHighlightPeakChanged;
            _highlightTracker.Reset();
            _highlightTracker = null;
        }
        _replayRecorder?.Reset();
        _replayRecorder = null;
        _replayTransport = null;
        _bestReplayClip = null;
        _bestReplayResolved = false;
        _personalReplayClips.Clear();
        _departedPlayers.Clear();
        _finalPlayerRanks = null;
        _matchTimelineTime = 0d;
        if (restoreExistingActors)
        {
            SetMovementLocked(false);
            RevokeAllSpawnProtection();
            ResetParticipantsForRound();
            SetRoundRespawnPolicy(true);
        }
        UnbindSpawnZones();
        TeardownModeRuntime();
        if (_simulationLifecycle)
        {
            Destroy(_simulationLifecycle.gameObject);
            _simulationLifecycle = null;
        }
        for (int i = 0; i < _roster.Count; i++)
        {
            if (_roster[i].Info &&
                _roster[i].Info.TryGetComponent(out PlayerLifeCtrl life))
            {
                life.SetRespawnDelayOverride(-1f);
            }

            if (_roster[i].Info && _roster[i].Info.TryGetComponent(out AIPlayerCtrl ai))
            {
                ai.UninstallModePatch();
            }
        }
        _assistTracker.Clear();
        _possessionRegistry.Clear();
        DetachParticipantStates();
        _roster.Clear();
        _participantsBySlot.Clear();
        _participantsByInfo.Clear();
        _participantsByTeam.Clear();
        _teamScores.Clear();
        _teamRoundWins.Clear();
        _loadoutReadyBySlot.Clear();
        _isEndingRound = false;
        _nextRoundStartTime = -1f;
        _countdownEndTime = -1f;
        _roundStartRequested = false;
        _roundIndex = 0;
        _nextKillSequence = 0;
        _initialBombAttackerTeam = BombRules.DefaultAttackerTeam;
        _initialBombDefenderTeam = BombRules.DefaultDefenderTeam;
        _bombAttackerTeam = BombRules.DefaultAttackerTeam;
        _bombDefenderTeam = BombRules.DefaultDefenderTeam;
        _totalRoundCount = 1;
        _bombRegulationRoundCount = BombSeriesFormat.DefaultRegulationRounds;
        _bombOvertimeHalfRounds = BombSeriesFormat.DefaultOvertimeHalfRounds;
        _lastBombSideSwapRoundCount = -1;
    }

    private void InitializeRoundStructure()
    {
        _initialBombAttackerTeam = _config.Registry.GetInt(
            "bomb.attackerTeam", BombRules.DefaultAttackerTeam);
        _initialBombDefenderTeam = _config.Registry.GetInt(
            "bomb.defenderTeam", BombRules.DefaultDefenderTeam);
        _bombAttackerTeam = _initialBombAttackerTeam;
        _bombDefenderTeam = _initialBombDefenderTeam;
        _lastBombSideSwapRoundCount = -1;

        if (_config.Mode.Kind == ModeKind.Bomb)
        {
            int configuredHalf = _config.Registry.GetInt(
                "bomb.regulationHalfRounds",
                (_config.Registry.GetInt("match.totalRounds",
                    BombSeriesFormat.DefaultRegulationRounds) + 1) / 2);
            configuredHalf = Mathf.Max(1, configuredHalf);
            _bombRegulationRoundCount =
                Mathf.Max(1, configuredHalf) * 2;
            _bombOvertimeHalfRounds =
                BombSeriesFormat.NormalizeOvertimeHalfRounds(
                    _config.Registry.GetInt("bomb.overtimeHalfRounds",
                        BombSeriesFormat.DefaultOvertimeHalfRounds));
            _totalRoundCount = _bombRegulationRoundCount;
            _config.Registry.Set("bomb.regulationHalfRounds", configuredHalf);
            _config.Registry.Set("bomb.overtimeHalfRounds", _bombOvertimeHalfRounds);
            _config.Registry.Set("bomb.overtimeRoundsToWin",
                BombSeriesFormat.OvertimeWinsToWin(
                    _bombRegulationRoundCount, _bombOvertimeHalfRounds));
            _config.Registry.Set("match.totalRounds", _bombRegulationRoundCount);
            _config.Registry.Set("match.roundsToWin",
                BombSeriesFormat.RegulationWinsToWin(_bombRegulationRoundCount));
            _config.Registry.Set("bomb.roundsToWin",
                BombSeriesFormat.RegulationWinsToWin(_bombRegulationRoundCount));
            return;
        }

        _totalRoundCount = 1;
    }

    private void TrySwapBombSides()
    {
        int completed = CompletedRoundCount;
        if (!BombSeriesFormat.ShouldSwapSides(completed,
                _bombRegulationRoundCount, _bombOvertimeHalfRounds) ||
            _lastBombSideSwapRoundCount == completed)
        {
            return;
        }

        (_bombAttackerTeam, _bombDefenderTeam) =
            (_bombDefenderTeam, _bombAttackerTeam);
        _lastBombSideSwapRoundCount = completed;
        _bombEconomy?.ResetAllAccountsToStartingMoney();
        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant participant = _roster[i];
            if (participant != null && participant.Info &&
                participant.Info.TryGetComponent(out BombEconomyPlayerCtrl economy))
            {
                economy.ResetForSideSwap();
            }
        }
        _bombRuntime?.SetSides(
            _bombAttackerTeam,
            _bombDefenderTeam,
            FindSpawnForTeam(_initialBombAttackerTeam));
        RebindParticipantsToSpawnSides();
        RefreshAiModeContexts();
    }

    private void RebindParticipantsToSpawnSides()
    {
        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant participant = _roster[i];
            if (participant.Info && participant.Info.TryGetComponent(out PlayerLifeCtrl life))
            {
                life.BindSpawnZone(FindSpawnZoneForParticipant(participant));
            }
        }
    }

    private void BindSpawnZones()
    {
        UnbindSpawnZones();
        PlayerSpawnZone[] zones = FindObjectsByType<PlayerSpawnZone>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        for (int i = 0; i < zones.Length; i++)
        {
            if (!zones[i]) continue;
            zones[i].Spawned += HandleSpawned;
            _spawnZones.Add(zones[i]);
        }
    }

    private void UnbindSpawnZones()
    {
        for (int i = 0; i < _spawnZones.Count; i++)
        {
            if (!_spawnZones[i])
            {
                continue;
            }

            _spawnZones[i].Spawned -= HandleSpawned;
            _spawnZones[i].EndMatchControl();
        }
        _spawnZones.Clear();
        for (int i = 0; i < _fallbackSpawnZones.Count; i++)
        {
            if (_fallbackSpawnZones[i])
            {
                Destroy(_fallbackSpawnZones[i].gameObject);
            }
        }
        _fallbackSpawnZones.Clear();
    }

    private void HandleSpawned(CharacterHealth health, int slot)
    {
        BindParticipant(slot, health);
    }

    private void InjectSpawnData()
    {
        if (_config == null)
        {
            return;
        }

        for (int i = 0; i < _spawnZones.Count; i++)
        {
            if (!_spawnZones[i])
            {
                continue;
            }
            if (_spawnZones[i].ControlMode == PlayerSpawnControlMode.TestLocal)
            {
                _spawnZones[i].SuspendTestMode();
                continue;
            }
            if (_spawnZones[i].ControlMode == PlayerSpawnControlMode.MatchManaged)
            {
                _spawnZones[i].BeginMatchControl();
            }
        }

        IReadOnlyList<MatchSlotConfig> slots = _config.Slots;
        for (int i = 0; i < slots.Count; i++)
        {
            MatchSlotConfig slot = slots[i];
            if (slot == null || (_networkMirror && slot.IsAI))
            {
                continue;
            }

            PlayerSpawnZone zone = FindAvailableSpawnZone(slot);
            if (!zone)
            {
                Debug.LogWarning($"槽位 {slot.Slot} 没有匹配的正式复活点。", this);
                continue;
            }

            zone.InjectSpawn(slot, _config.Mode.Kind);
        }
    }

    private PlayerSpawnZone FindAvailableSpawnZone(MatchSlotConfig slot)
    {
        bool requiresTeamZone = _config.Mode.Kind != ModeKind.Solo;
        PlayerSpawnZone fallback = null;
        for (int i = 0; i < _spawnZones.Count; i++)
        {
            PlayerSpawnZone zone = _spawnZones[i];
            if (!zone || !zone.CanInject(slot, _config.Mode.Kind))
            {
                continue;
            }
            if (zone.MatchSlotOffset == slot.Slot)
            {
                return zone;
            }
            if (!fallback)
            {
                fallback = zone;
            }
        }

        if (fallback)
        {
            return fallback;
        }
        if (requiresTeamZone)
        {
            Debug.LogError(
                $"槽位 {slot.Slot}（队伍 {slot.Team}）找不到同队的正式团队复活区。" +
                "团队模式禁止退回玩家区、AI 区或其他队伍的复活区。",
                this);
        }
        return fallback;
    }

    private void BindExistingLocalPlayer()
    {
        if (!LocalPlayerLocator.TryGet(out GameObject localPlayer) ||
            !localPlayer.TryGetComponent(out CharacterHealth health))
        {
            return;
        }

        if (!BindLocalPlayer(health.PlayerInfo))
        {
            return;
        }

        MatchParticipant participant = GetParticipant(health.PlayerInfo);
        PlayerSpawnZone zone = FindSpawnZoneForParticipant(participant);
        zone?.TryPlace(health);
    }

    private void SetupModeRuntime()
    {
        if (_config == null)
        {
            return;
        }
        if (_networkMirror)
        {
            SimulationLifecycle.Configure(_config.Mode.Kind, null);
            return;
        }
        if (_config.Registry.GetBool(
            "features.bombObjective", _config.Mode.Kind == ModeKind.Bomb))
        {
            _bombRuntime = gameObject.AddComponent<BombRules>();
            _bombRuntime.Configure(
                _config.Registry,
                GetTeam,
                FindSpawnForTeam(_initialBombAttackerTeam));
            _bombRuntime.SetSides(
                _bombAttackerTeam,
                _bombDefenderTeam,
                FindSpawnForTeam(_initialBombAttackerTeam));
            _bombRuntime.RoundWon += HandleBombRoundWon;
            _bombRuntime.BombCarrierChanged += HandleBombCarrierChanged;
            _bombRuntime.BombPlanted += HandleBombPlanted;
            _bombRuntime.BombDefused += HandleBombDefused;
        }
        if (_config.Registry.GetBool(
            "features.economy", _config.Mode.Kind == ModeKind.Bomb))
        {
            _bombEconomy = gameObject.AddComponent<BombEconomyService>();
            _bombEconomy.Initialize(this, _config.Registry);
        }
        SimulationLifecycle.Configure(_config.Mode.Kind, _bombRuntime);
    }

    private void TeardownModeRuntime()
    {
        for (int i = 0; i < _roster.Count; i++)
        {
            PlayerInfo info = _roster[i].Info;
            if (!info) continue;
            if (info.TryGetComponent(out BombEconomyPlayerCtrl economyPlayer))
            {
                economyPlayer.Shutdown();
                Destroy(economyPlayer);
            }
            if (info.TryGetComponent(out PlayerArmorCtrl armor)) Destroy(armor);
        }
        if (_bombRuntime)
        {
            _bombRuntime.RoundWon -= HandleBombRoundWon;
            _bombRuntime.BombCarrierChanged -= HandleBombCarrierChanged;
            _bombRuntime.BombPlanted -= HandleBombPlanted;
            _bombRuntime.BombDefused -= HandleBombDefused;
            Destroy(_bombRuntime);
            _bombRuntime = null;
        }
        if (_bombEconomy)
        {
            Destroy(_bombEconomy);
            _bombEconomy = null;
        }
        if (_simulationLifecycle)
        {
            _simulationLifecycle.ClearWorldDrops();
        }
    }

    private Transform FindSpawnForTeam(int team)
    {
        for (int i = 0; i < _spawnZones.Count; i++)
        {
            PlayerSpawnZone zone = _spawnZones[i];
            if (zone && zone.Mode == PlayerSpawnZoneMode.Team && zone.Team == team)
            {
                return zone.transform;
            }
        }
        return transform;
    }

    private PlayerSpawnZone FindSpawnZoneForParticipant(MatchParticipant participant)
    {
        if (participant == null)
        {
            return null;
        }
        for (int i = 0; i < _fallbackSpawnZones.Count; i++)
        {
            PlayerSpawnZone fallback = _fallbackSpawnZones[i];
            if (fallback && fallback.MatchSlotOffset == participant.Slot)
            {
                return fallback;
            }
        }
        int physicalTeam = GetPhysicalSpawnTeam(participant.Team);
        for (int i = 0; i < _spawnZones.Count; i++)
        {
            PlayerSpawnZone injectedZone = _spawnZones[i];
            if (!injectedZone || !injectedZone.OwnsMatchSlot(participant.Slot))
            {
                continue;
            }
            if (_config.Mode.Kind != ModeKind.Solo &&
                (injectedZone.Mode != PlayerSpawnZoneMode.Team ||
                injectedZone.Team != physicalTeam))
            {
                continue;
            }

            return injectedZone;
        }

        if (_config.Mode.Kind != ModeKind.Solo)
        {
            for (int i = 0; i < _spawnZones.Count; i++)
            {
                PlayerSpawnZone teamZone = _spawnZones[i];
                if (teamZone && teamZone.Mode == PlayerSpawnZoneMode.Team &&
                    teamZone.Team == physicalTeam)
                {
                    return teamZone;
                }
            }

            Debug.LogError(
                $"参与者槽位 {participant.Slot}（物理出生侧 {physicalTeam}）没有复活区。",
                this);
            return null;
        }

        PlayerSpawnZoneMode expectedMode = participant.IsAI
            ? PlayerSpawnZoneMode.Ai
            : PlayerSpawnZoneMode.Player;
        for (int i = 0; i < _spawnZones.Count; i++)
        {
            PlayerSpawnZone zone = _spawnZones[i];
            if (zone && zone.Mode == expectedMode && zone.OwnsMatchSlot(participant.Slot))
            {
                return zone;
            }
        }

        return null;
    }

    private PlayerSpawnZone CreateFallbackSpawnZone(MatchParticipant participant)
    {
        if (participant == null || !participant.Info)
        {
            return null;
        }

        GameObject fallbackObject = new GameObject("单人复活点_" + participant.Slot);
        fallbackObject.transform.SetPositionAndRotation(
            participant.Info.transform.position,
            participant.Info.transform.rotation);
        if (participant.Info.gameObject.scene.IsValid() &&
            fallbackObject.scene != participant.Info.gameObject.scene)
        {
            SceneManager.MoveGameObjectToScene(fallbackObject, participant.Info.gameObject.scene);
        }

        PlayerSpawnZone fallback = fallbackObject.AddComponent<PlayerSpawnZone>();
        fallback.ConfigureFallbackPoint(participant.Slot);
        _fallbackSpawnZones.Add(fallback);
        return fallback;
    }

    private int GetPhysicalSpawnTeam(int participantTeam)
    {
        if (_config == null || _config.Mode.Kind != ModeKind.Bomb)
        {
            return participantTeam;
        }
        if (participantTeam == _bombAttackerTeam)
        {
            return _initialBombAttackerTeam;
        }
        if (participantTeam == _bombDefenderTeam)
        {
            return _initialBombDefenderTeam;
        }
        return participantTeam;
    }

    private void TryStartCountdown()
    {
        if (!_roundStartRequested ||
            (_state != MatchState.Preparing && _state != MatchState.RoundOver) ||
            !AreAllParticipantsReady() || !AreSimulationResourcesReady())
        {
            return;
        }

        if (_matchPrewarm && !_matchPrewarm.IsReady)
        {
            if (!_matchPrewarm.IsPreparing && !_matchPrewarm.HasFailed)
            {
                _matchPrewarm.Begin(_roster, _config);
            }
            return;
        }

        if (_matchPrewarm && _matchPrewarm.HighlightHeat)
        {
            _highlightTracker?.Config.SetHeatData(_matchPrewarm.HighlightHeat);
        }
        _roundStartRequested = false;
        _replayRecorder?.SuspendRound();
        _assistTracker.Clear();
        _possessionRegistry.Clear();
        _nextRoundStartTime = -1f;
        RevokeAllSpawnProtection();
        ResetParticipantsForRound();
        SetRoundRespawnPolicy(false);
        RefreshAliveStates();
        SetMovementLocked(true);
        _roundIndex++;
        float duration = Mathf.Max(1f, _config.Registry.GetFloat(
            "match.startCountdown", 5f));
        _countdownEndTime = Time.unscaledTime + duration;
        if (_bombRuntime)
        {
            _bombRuntime.OnRoundCountdownStarted();
        }
        SetState(MatchState.Countdown);
    }

    private bool AreAllParticipantsReady()
    {
        if (_roster.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant participant = _roster[i];
            if (!participant.IsBound || !participant.Info ||
                !participant.Info.TryGetComponent(out PlayerCharacterModelCtrl models) ||
                !models.IsBodyReady)
            {
                return false;
            }

            if (_config.Mode.Kind == ModeKind.Bomb)
            {
                if (!participant.Info.TryGetComponent(out BombEconomyPlayerCtrl economy) ||
                    !economy.IsLoadoutReady)
                {
                    return false;
                }
            }
            else if (!_loadoutReadyBySlot.TryGetValue(participant.Slot, out bool ready) ||
                !ready)
            {
                return false;
            }
        }

        return true;
    }

    private void StartRoundGameplay()
    {
        if (_state != MatchState.Countdown)
        {
            return;
        }

        if (!AreAllParticipantsReady() || !AreSimulationResourcesReady())
        {
            return;
        }

        if (_bombRuntime)
        {
            _bombRuntime.PrepareGameplay();
            if (!_bombRuntime.IsReadyForGameplay)
            {
                return;
            }
        }

        _countdownEndTime = -1f;
        _rules.OnRoundStart();
        if (_bombRuntime)
        {
            _bombRuntime.OnRoundStart();
        }
        ReviveDeadParticipantsForRound();
        NotifyAiRoundStart();
        SetMovementLocked(false);
        SetState(MatchState.InRound);
        GrantSpawnProtectionToAll();
        _replayRecorder?.BeginRound(this);
        _bombEconomy?.BeginRoundBuyWindow();
    }

    private void ReviveDeadParticipantsForRound()
    {
        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant participant = _roster[i];
            if (participant == null || !participant.Health)
            {
                continue;
            }
            if (participant.Info && participant.Info.TryGetComponent(out PlayerLifeCtrl life))
            {
                if (life.IsDead || participant.Health.IsDead)
                {
                    life.ResetForRound();
                }
                continue;
            }
            if (participant.Health.IsDead)
            {
                participant.Health.ResetHealth();
            }
        }
        RefreshAliveStates();
    }

    private bool AreSimulationResourcesReady()
    {
        for (int i = 0; i < _roster.Count; i++)
        {
            GameObject actor = _roster[i].Info ? _roster[i].Info.gameObject : null;
            if (!actor)
            {
                continue;
            }
            if (actor.TryGetComponent(out PlayerCharacterModelCtrl models) && models.IsSwitching ||
                actor.TryGetComponent(out PlayerWeaponInventoryCtrl inventory) &&
                    (inventory.IsConfiguringLoadout || inventory.IsSwitching) ||
                actor.TryGetComponent(out PlayerWeaponWorldInteractionCtrl worldInteraction) &&
                    worldInteraction.IsBusy ||
                actor.TryGetComponent(out PlayerOperationRouter router) &&
                    !router.PendingOperation.IsCompleted ||
                actor.TryGetComponent(out PlayerWeaponViewCtrl view) && !view.ViewPreparationTask.IsCompleted ||
                actor.TryGetComponent(out WeaponCombatCtrl combat) && !combat.ProjectilePreparationTask.IsCompleted ||
                actor.TryGetComponent(out WeaponFeedbackCtrl feedback) && !feedback.PreparationTask.IsCompleted ||
                actor.TryGetComponent(out BulletImpactCtrl impact) && !impact.PreparationTask.IsCompleted ||
                actor.TryGetComponent(out PlayerMeleeCombatCtrl melee) && !melee.PreparationTask.IsCompleted ||
                actor.TryGetComponent(out CombatVoiceCtrl voice) && !voice.VoicePreparationTask.IsCompleted ||
                actor.TryGetComponent(out PlayerThrowableCtrl throwable) && !throwable.IsPrepared)
            {
                return false;
            }
        }
        return true;
    }

    private void GrantSpawnProtectionToAll()
    {
        for (int i = 0; i < _roster.Count; i++)
        {
            GrantSpawnProtection(_roster[i]);
        }
    }

    private void GrantSpawnProtection(MatchParticipant participant)
    {
        if (participant == null || !participant.Health || participant.Health.IsDead)
        {
            return;
        }

        SpawnProtectionPolicy policy = GetSpawnProtectionPolicy(participant);
        if (!policy.Enabled)
        {
            if (participant.Health.TryGetComponent(
                out PlayerSpawnProtectionCtrl disabledProtection))
            {
                disabledProtection.Revoke();
            }
            return;
        }

        PlayerSpawnZone zone = FindSpawnZoneForParticipant(participant);
        zone?.GrantSpawnProtection(participant.Health, policy);
    }

    private void RevokeAllSpawnProtection()
    {
        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant participant = _roster[i];
            if (participant != null && participant.Health &&
                participant.Health.TryGetComponent(out PlayerSpawnProtectionCtrl protection))
            {
                protection.Revoke();
            }
        }
    }

    private void SetMovementLocked(bool locked)
    {
        for (int i = 0; i < _roster.Count; i++)
        {
            SetParticipantMovementLocked(_roster[i], locked);
        }
    }

    private static void SetParticipantMovementLocked(
        MatchParticipant participant,
        bool locked)
    {
        if (participant != null && participant.Info &&
            participant.Info.TryGetComponent(out PlayerMoveCtrl move))
        {
            move.SetExternalLock(participant, locked);
        }
    }

    private void HandleBombRoundWon(int team)
    {
        EndRound(team);
    }

    private void HandleBombPlanted(PlayerInfo planter, BombSite site)
    {
        BombPlanted?.Invoke();
    }

    private void HandleBombDefused(PlayerInfo defuser)
    {
        BombDefused?.Invoke();
    }

    private void HandleBombCarrierChanged(PlayerInfo carrier)
    {
        BombCarrierChanged?.Invoke(carrier);
        if (LocalPlayerLocator.TryGet(out GameObject localPlayer))
        {
            PlayerCombatHudUI hud = FindFirstObjectByType<PlayerCombatHudUI>(
                FindObjectsInactive.Include);
            if (hud)
            {
                hud.SetBombCarried(carrier && carrier.gameObject == localPlayer);
            }
        }
    }

    private void ConfigureParticipantForMode(MatchParticipant participant)
    {
        if (participant == null || !participant.Info)
        {
            return;
        }
        FirstPersonCameraCtrl camera = participant.Info.GetComponentInChildren<FirstPersonCameraCtrl>(true);
        if (camera)
        {
            camera.SetThirdPersonAllowed(_config == null ||
                _config.Registry.GetBool("camera.allowThirdPerson", true));
        }
        if (participant.Health)
        {
            bool recoveryEnabled = !_networkMirror &&
                _config.Mode.Kind != ModeKind.Bomb &&
                _config.Registry.GetBool("combat.healthRecoveryEnabled", true);
            participant.Health.SetRecoveryEnabled(recoveryEnabled);
        }
        if (participant.Info.TryGetComponent(out PlayerLifeCtrl life))
        {
            MatchRespawnPolicy respawnPolicy = GetRespawnPolicy(participant);
            life.SetAutoRespawn(respawnPolicy.AllowsMidRoundRespawn);
            life.SetRespawnDelayOverride(respawnPolicy.Delay);
        }
        if (!participant.Info.TryGetComponent(
            out PlayerWeaponWorldInteractionCtrl worldInteraction))
        {
            worldInteraction = participant.Info.gameObject.AddComponent<
                PlayerWeaponWorldInteractionCtrl>();
        }
        worldInteraction.Configure(
            _config.Registry.GetBool(
                "economy.preventSidearmDrop",
                _config.Mode.Kind == ModeKind.Bomb),
            _config.Registry.GetFloat("economy.pickupDistance", 3.2f),
            _config.Registry.GetFloat("economy.dropForwardSpeed", 2f),
            _config.Registry.GetFloat("economy.dropUpSpeed", 0.6f));
        if (_bombEconomy)
        {
            if (!participant.Info.TryGetComponent(out BombEconomyPlayerCtrl economyPlayer))
            {
                economyPlayer = participant.Info.gameObject.AddComponent<BombEconomyPlayerCtrl>();
            }
            economyPlayer.Initialize(
                _bombEconomy,
                participant,
                _config.Registry.GetString(
                    "economy.defaultPistol", "weapon.m1911.data"));
            if (!participant.IsAI && participant.Loadout != null)
            {
                economyPlayer.ApplyLoadoutSnapshot(participant.Loadout);
            }
        }
        else
        {
            _ = ConfigureRegularLoadoutAsync(participant);
        }
        InstallAiModeContext(participant);
    }

    private void InstallAiModeContext(MatchParticipant participant)
    {
        if (participant == null || !participant.Info ||
            !participant.Info.TryGetComponent(out AIPlayerCtrl ai))
        {
            return;
        }
        IAIModePatch patch = CreateAiPatch(participant.Team);
        AIModeContext context = new AIModeContext
        {
            Team = participant.Team,
            Slot = participant.Slot,
            TargetFilter = actor => actor && actor.PlayerInfo &&
                IsEnemy(participant.Info, actor.PlayerInfo),
            ObjectiveProvider = owner => GetAiObjective(participant),
            SearchObjectiveProvider = owner => GetAiSearchObjective(participant, owner),
            NearestAllyProvider = owner => FindNearestLivingAlly(participant),
            AllyFilter = other => other && other.Info &&
                IsFriendly(participant.Info, other.Info),
            StandingProvider = owner => GetAiStanding(participant),
            TeamEconomyProvider = team => _bombEconomy
                ? _bombEconomy.GetTeamMoneyRatio(team)
                : 1f,
            BombProvider = () => _bombRuntime ? _bombRuntime.Bomb : null,
            BombCarrierProvider = () => _bombRuntime
                ? _bombRuntime.BombCarrier
                : null,
            AttackerTeamProvider = () => _bombAttackerTeam,
            BombDefuseDurationProvider = () => _bombRuntime
                ? _bombRuntime.DefuseDuration
                : 5f
        };
        ai.InstallModePatch(patch, context);
    }

    private void RefreshAiModeContexts()
    {
        for (int i = 0; i < _roster.Count; i++)
        {
            InstallAiModeContext(_roster[i]);
        }
    }

    private async Task ConfigureRegularLoadoutAsync(MatchParticipant participant)
    {
        if (participant == null || !participant.Info ||
            !participant.Info.TryGetComponent(out PlayerWeaponInventoryCtrl inventory))
        {
            return;
        }

        PlayerInfo boundInfo = participant.Info;
        bool ready;
        if (participant.IsAI)
        {
            ready = await AIWeaponLoadoutSelector.ConfigureDeterministicAsync(
                inventory, participant.ParticipantId);
        }
        else
        {
            PlayerLoadoutSnapshot snapshot = participant.Loadout ??
                PlayerLoadoutProfileService.Instance.CreateSnapshot();
            ready = snapshot != null && await inventory.ConfigureLoadoutAsync(
                snapshot.RegularPrimaryResourceId,
                snapshot.RegularSidearmResourceId);
        }

        if (!this || participant.Info != boundInfo)
        {
            return;
        }

        PlayerThrowableCtrl throwable = participant.Info.GetComponent<PlayerThrowableCtrl>();
        bool throwableReady = participant.IsAI
            ? await AIWeaponLoadoutSelector.ConfigureDeterministicThrowableLoadoutAsync(
                throwable, participant.ParticipantId)
            : participant.Loadout != null && throwable
                ? await throwable.ConfigureLoadoutAsync(
                    new[] { participant.Loadout.RegularTacticalThrowableResourceId },
                    new[] { participant.Loadout.RegularDamageThrowableResourceId })
                : !throwable;
        ready = ready && throwableReady;

        _loadoutReadyBySlot[participant.Slot] = ready;
        if (!ready)
        {
            Debug.LogError(
                $"参与者 {participant.ConfiguredName} 的战备加载失败，比赛不会提前开始。",
                boundInfo);
            return;
        }

        participant.CaptureSelectedPrimaryWeapon(inventory.PrimaryWeaponResourceId);

        if (_roundStartRequested)
        {
            TryStartCountdown();
        }
    }

    private AICombatStanding GetAiStanding(MatchParticipant participant)
    {
        if (participant == null)
        {
            return default;
        }

        int leaderKills = 0;
        for (int i = 0; i < _roster.Count; i++)
        {
            leaderKills = Mathf.Max(leaderKills, _roster[i].Kills);
        }

        return new AICombatStanding(
            participant.Kills,
            participant.Deaths,
            participant.Assists,
            participant.Score,
            leaderKills);
    }

    private void SetRoundRespawnPolicy(bool roundEnded)
    {
        if (_config == null) return;
        bool enabled = _config.Registry.GetBool(
            "features.eliminationRounds", _config.Mode.Kind == ModeKind.Bomb)
            ? roundEnded
            : GetModeRespawnEnabled();
        for (int i = 0; i < _roster.Count; i++)
        {
            if (_roster[i].Info &&
                _roster[i].Info.TryGetComponent(out PlayerLifeCtrl life))
            {
                life.SetAutoRespawn(enabled);
            }
        }
    }

    private void SetWarmupRespawnPolicy()
    {
        float delay = ResolveWarmupRespawnDelay(0f);
        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant participant = _roster[i];
            if (participant != null && participant.Info &&
                participant.Info.TryGetComponent(out PlayerLifeCtrl life))
            {
                life.SetAutoRespawn(true);
                life.SetRespawnDelayOverride(delay);
            }
            SetParticipantMovementLocked(participant, false);
        }
    }

    private float ResolveWarmupRespawnDelay(float delay)
    {
        if (delay > 0f)
        {
            return delay;
        }
        return _config == null
            ? 3f
            : _config.Registry.GetFloat("match.warmupRespawnDelay", 3f);
    }

    private bool GetModeRespawnEnabled()
    {
        if (_config == null || !_config.Mode)
        {
            return true;
        }

        return _config.Registry.GetBool(
            "match.respawnEnabled",
            _config.Registry.GetBool("solo.respawnEnabled", _config.Mode.RespawnEnabled));
    }

    private void ResetParticipantsForRound()
    {
        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant participant = _roster[i];
            if (!participant.Health)
            {
                continue;
            }

            if (participant.Info.TryGetComponent(out PlayerLifeCtrl life))
            {
                life.ResetForRound();
                if (participant.Info.TryGetComponent(
                    out BombEconomyPlayerCtrl economyPlayer))
                {
                    economyPlayer.PrepareForRound();
                }
                continue;
            }

            participant.Health.ResetHealth();
            if (participant.Info.TryGetComponent(out WeaponCombatCtrl combat))
            {
                combat.ResetAllAmmoToFull();
            }
        }
    }

    private IAIModePatch CreateAiPatch(int team)
    {
        string patchId = _config.Mode.AIPatchId ?? string.Empty;
        if (_bombRuntime || patchId.StartsWith("bomb.", StringComparison.OrdinalIgnoreCase))
        {
            return team == _bombAttackerTeam
                ? (IAIModePatch)new BombAttackPatch()
                : new BombDefensePatch();
        }
        if (patchId.StartsWith("tdm.", StringComparison.OrdinalIgnoreCase))
        {
            return new TeamworkPatch();
        }
        return new SoloSelfPreservationPatch();
    }

    private AIObjective? GetAiObjective(MatchParticipant participant)
    {
        if (_bombRuntime)
        {
            if (_bombRuntime && _bombRuntime.Bomb &&
                _bombRuntime.Bomb.State == BombEntityState.Planted)
            {
                return new AIObjective(
                    _bombRuntime.Bomb.transform.position,
                    AIObjectiveKind.Bomb);
            }
            IReadOnlyList<BombSite> sites = BombSite.Sites;
            if (sites.Count > 0 && sites[0])
            {
                return new AIObjective(
                    sites[0].Position,
                    participant.Team == _bombAttackerTeam
                        ? AIObjectiveKind.AttackSite
                        : AIObjectiveKind.DefendSite);
            }
        }
        return null;
    }

    private CharacterHealth FindNearestLivingAlly(MatchParticipant participant)
    {
        if (participant == null || !participant.Health)
        {
            return null;
        }

        IReadOnlyList<MatchParticipant> team = GetParticipantsByTeam(participant.Team);
        CharacterHealth nearest = null;
        float nearestDistance = float.PositiveInfinity;
        for (int i = 0; i < team.Count; i++)
        {
            if (team[i] == participant || !team[i].Health || !team[i].IsAlive)
            {
                continue;
            }

            float distance = Vector3.Distance(
                participant.Health.transform.position,
                team[i].Health.transform.position);
            if (distance < nearestDistance)
            {
                nearest = team[i].Health;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    private AIObjective? GetAiSearchObjective(
        MatchParticipant participant,
        AIPlayerCtrl ai)
    {
        if (participant == null || !ai || _config == null ||
            _config.Mode.Kind != ModeKind.TeamDeathmatch)
        {
            return null;
        }

        PlayerSpawnZone enemyZone = null;
        float nearestDistance = float.PositiveInfinity;
        for (int i = 0; i < _spawnZones.Count; i++)
        {
            PlayerSpawnZone zone = _spawnZones[i];
            if (!zone || zone.Mode != PlayerSpawnZoneMode.Team ||
                zone.Team == participant.Team)
            {
                continue;
            }

            float distance = Vector3.SqrMagnitude(
                ai.transform.position - zone.transform.position);
            if (distance < nearestDistance)
            {
                enemyZone = zone;
                nearestDistance = distance;
            }
        }
        if (!enemyZone)
        {
            return null;
        }

        return new AIObjective(
            enemyZone.transform.position,
            AIObjectiveKind.Search,
            2f,
            true);
    }

    private void NotifyAiRoundStart()
    {
        int round = 0;
        foreach (KeyValuePair<int, int> entry in _teamRoundWins) round += entry.Value;
        for (int i = 0; i < _roster.Count; i++)
        {
            if (_roster[i].Info && _roster[i].Info.TryGetComponent(out AIPlayerCtrl ai))
            {
                ai.NotifyRoundStart(round);
            }
        }
    }

    private void NotifyAiRoundEnd(int winningTeam)
    {
        for (int i = 0; i < _roster.Count; i++)
        {
            MatchParticipant participant = _roster[i];
            if (participant.Info && participant.Info.TryGetComponent(out AIPlayerCtrl ai))
            {
                ai.NotifyRoundEnd(participant.Team == winningTeam);
            }
        }
    }

    private void UnbindParticipant(MatchParticipant participant)
    {
        if (participant == null)
        {
            return;
        }

        _possessionRegistry.ReleaseByActor(participant);
        _possessionRegistry.ReleaseByOwner(participant);

        if (participant.Info)
        {
            _participantsByInfo.Remove(participant.Info);
        }
        if (_stateBindings.Remove(participant, out MatchParticipantStateBinding binding))
        {
            binding.Dispose();
        }
        _loadoutReadyBySlot.Remove(participant.Slot);
        participant.Unbind();
    }

    private void BindParticipantState(MatchParticipant participant)
    {
        if (!isActiveAndEnabled || !participant.Health || _stateBindings.ContainsKey(participant)) return;
        _stateBindings.Add(participant, new MatchParticipantStateBinding(
            participant, HandleParticipantRespawned, PublishParticipantState));
    }

    private void DetachParticipantStates()
    {
        foreach (MatchParticipantStateBinding binding in _stateBindings.Values) binding.Dispose();
        _stateBindings.Clear();
    }
}












