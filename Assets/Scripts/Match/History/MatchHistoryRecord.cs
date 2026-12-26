using System;
using System.Collections.Generic;
using UnityEngine;

public enum MatchHistoryOutcome
{
    Loss = 0,
    Win = 1,
    Draw = 2
}

[Serializable]
public sealed class MatchHistoryPlayerRecord
{
    [SerializeField] private int _slot;
    [SerializeField] private int _team;
    [SerializeField] private bool _isAI;
    [SerializeField] private string _playerName;
    [SerializeField] private string _modelId;
    [SerializeField] private string _avatarId;
    [SerializeField] private string _selectedPrimaryWeaponResourceId;
    [SerializeField] private int _kills;
    [SerializeField] private int _headshotKills;
    [SerializeField] private int _bestKillStreak;
    [SerializeField] private int _deaths;
    [SerializeField] private int _assists;
    [SerializeField] private int _score;
    [SerializeField] private bool _leftEarly;
    [SerializeField] private int _rank;
    [SerializeField] private List<WeaponMatchStatistics> _weaponStatistics =
        new List<WeaponMatchStatistics>();

    public int Slot { get { return _slot; } }
    public int Team { get { return _team; } }
    public bool IsAI { get { return _isAI; } }
    public string PlayerName { get { return _playerName; } }
    public string ModelId { get { return _modelId; } }
    public string AvatarId { get { return _isAI ? string.Empty : _avatarId ?? string.Empty; } }
    public string SelectedPrimaryWeaponResourceId
    {
        get { return _selectedPrimaryWeaponResourceId ?? string.Empty; }
    }
    public int Kills { get { return _kills; } }
    public int HeadshotKills { get { return _headshotKills; } }
    public int BestKillStreak { get { return _bestKillStreak; } }
    public int Deaths { get { return _deaths; } }
    public int Assists { get { return _assists; } }
    public int Score { get { return _score; } }
    public bool LeftEarly { get { return _leftEarly; } }
    public int Rank { get { return _rank; } }
    public IReadOnlyList<WeaponMatchStatistics> WeaponStatistics
    {
        get { return _weaponStatistics ?? (IReadOnlyList<WeaponMatchStatistics>)Array.Empty<WeaponMatchStatistics>(); }
    }

    private MatchHistoryPlayerRecord()
    {
    }

    public MatchHistoryPlayerRecord(MatchParticipant participant)
    {
        _slot = participant.Slot;
        _team = participant.Team;
        _isAI = participant.IsAI;
        _playerName = participant.Info ? participant.Info.PlayerName : participant.ConfiguredName;
        PlayerCharacterModelCtrl models = participant.Info
            ? participant.Info.GetComponent<PlayerCharacterModelCtrl>() : null;
        _modelId = models && !string.IsNullOrWhiteSpace(models.CurrentModelId)
            ? models.CurrentModelId : participant.ConfiguredModelId;
        _avatarId = participant.IsAI ? string.Empty : participant.AvatarId;
        _selectedPrimaryWeaponResourceId = participant.SelectedPrimaryWeaponResourceId;
        _kills = participant.Kills;
        _headshotKills = participant.HeadshotKills;
        _bestKillStreak = participant.BestKillStreak;
        _deaths = participant.Deaths;
        _assists = participant.Assists;
        _score = participant.Score;
    }

    public MatchHistoryPlayerRecord(NetParticipantResult source)
    {
        if (source == null) return;
        _slot = source.Slot;
        _team = source.Team;
        _isAI = false;
        _playerName = source.PlayerName ?? string.Empty;
        _modelId = source.ModelId ?? string.Empty;
        _avatarId = source.AvatarId ?? string.Empty;
        _selectedPrimaryWeaponResourceId = source.PrimaryWeaponResourceId ?? string.Empty;
        _kills = source.Kills;
        _headshotKills = source.HeadshotKills;
        _bestKillStreak = source.BestKillStreak;
        _deaths = source.Deaths;
        _assists = source.Assists;
        _score = source.Score;
        _leftEarly = source.LeftEarly;
        _rank = source.Rank;
        SetWeaponStatistics(NetworkMatchResult.ConvertWeapons(source.Weapons));
    }

    internal void SetWeaponStatistics(IReadOnlyList<WeaponMatchStatistics> statistics)
    {
        _weaponStatistics = new List<WeaponMatchStatistics>();
        if (statistics == null) return;
        for (int i = 0; i < statistics.Count; i++)
            if (statistics[i] != null) _weaponStatistics.Add(statistics[i].Clone());
    }

    internal void SetLeftEarly(bool leftEarly)
    {
        _leftEarly = leftEarly;
    }

    internal void SetRank(int rank)
    {
        _rank = rank;
    }

    internal MatchHistoryPlayerRecord Clone()
    {
        MatchHistoryPlayerRecord copy = new MatchHistoryPlayerRecord
        {
            _slot = _slot,
            _team = _team,
            _isAI = _isAI,
            _playerName = _playerName,
            _modelId = _modelId,
            _avatarId = _avatarId,
            _selectedPrimaryWeaponResourceId = _selectedPrimaryWeaponResourceId,
            _kills = _kills,
            _headshotKills = _headshotKills,
            _bestKillStreak = _bestKillStreak,
            _deaths = _deaths,
            _assists = _assists,
            _score = _score,
            _leftEarly = _leftEarly,
            _rank = _rank
        };
        copy.SetWeaponStatistics(_weaponStatistics);
        return copy;
    }
}

[Serializable]
public sealed class MatchHistoryRecord
{
    [SerializeField] private string _matchId;
    [SerializeField] private string _finishedAtUtc;
    [SerializeField] private string _modeId;
    [SerializeField] private string _modeName;
    [SerializeField] private string _mapId;
    [SerializeField] private string _mapName;
    [SerializeField] private string _mapPreviewResourceId;
    [SerializeField] private string _rulesType;
    [SerializeField] private int _localSlot;
    [SerializeField] private int _localTeam;
    [SerializeField] private bool _hasLocalTeam;
    [SerializeField] private int _friendlyScore;
    [SerializeField] private int _hostileScore;
    [SerializeField] private bool _hasScoreSnapshot;
    [SerializeField] private bool _hasCareerDetails;
    [SerializeField] private int _highlightSlot = -1;
    [SerializeField] private bool _leftEarly;
    [SerializeField] private int _winningTeam;
    [SerializeField] private MatchHistoryOutcome _outcome;
    [SerializeField] private List<MatchHistoryPlayerRecord> _players =
        new List<MatchHistoryPlayerRecord>();

    public string MatchId { get { return _matchId; } }
    public string FinishedAtUtc { get { return _finishedAtUtc; } }
    public string ModeId { get { return _modeId; } }
    public string ModeName { get { return _modeName; } }
    public string MapId { get { return _mapId; } }
    public string MapName { get { return _mapName; } }
    public string MapPreviewResourceId { get { return _mapPreviewResourceId ?? string.Empty; } }
    public bool IsBomb
    {
        get { return string.Equals(_rulesType, "bomb", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(_rulesType) && _modeId == "mode.bomb"; }
    }
    public bool IsSolo
    {
        get { return string.Equals(_rulesType, "solo", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(_rulesType) && _modeId == "mode.solo"; }
    }
    public bool ShowsPrimaryWeaponSilhouette
    {
        get
        {
            return IsSolo || string.Equals(_rulesType, "tdm", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(_rulesType) &&
                (_modeId == "mode.tdm.short" || _modeId == "mode.tdm");
        }
    }
    public int LocalSlot { get { return _localSlot; } }
    public int LocalTeam
    {
        get
        {
            if (_hasLocalTeam) return _localTeam;
            if (_players != null)
                for (int i = 0; i < _players.Count; i++)
                    if (_players[i] != null && _players[i].Slot == _localSlot)
                        return _players[i].Team;
            return 0;
        }
    }
    public bool HasScoreSnapshot { get { return _hasScoreSnapshot; } }
    public bool HasCareerDetails { get { return _hasCareerDetails; } }
    public int HighlightSlot { get { return _highlightSlot; } }
    public bool LeftEarly { get { return _leftEarly; } }
    public int FriendlyScore
    {
        get { return IsSolo ? GetSoloComparisonScore(true) :
            _hasScoreSnapshot ? _friendlyScore : GetLegacyScore(true); }
    }
    public int HostileScore
    {
        get { return IsSolo ? GetSoloComparisonScore(false) :
            _hasScoreSnapshot ? _hostileScore : GetLegacyScore(false); }
    }
    public int WinningTeam { get { return _winningTeam; } }
    public MatchHistoryOutcome Outcome { get { return _outcome; } }
    public IReadOnlyList<MatchHistoryPlayerRecord> Players { get { return _players; } }

    public MatchHistoryRecord(
        MatchConfig config,
        IReadOnlyList<MatchParticipant> roster,
        MatchParticipant local,
        int winningTeam)
        : this(config, roster, local, winningTeam, 0, 0)
    {
        _hasScoreSnapshot = false;
    }

    public MatchHistoryRecord(
        MatchConfig config,
        IReadOnlyList<MatchParticipant> roster,
        MatchParticipant local,
        int winningTeam,
        int friendlyScore,
        int hostileScore)
    {
        _matchId = Guid.NewGuid().ToString("N");
        _finishedAtUtc = DateTime.UtcNow.ToString("O");
        _modeId = config.Mode ? config.Mode.ModeId : string.Empty;
        _modeName = config.Mode ? config.Mode.DisplayName : string.Empty;
        _mapId = config.Map ? config.Map.MapId : string.Empty;
        _mapName = config.Map ? config.Map.DisplayName : string.Empty;
        _mapPreviewResourceId = config.Map ? config.Map.PreviewResourceId : string.Empty;
        string fallback = config.Mode && config.Mode.Kind == ModeKind.Bomb ? "bomb" :
            config.Mode && config.Mode.Kind == ModeKind.Solo ? "solo" :
            config.Mode && config.Mode.Kind == ModeKind.TeamDeathmatch ? "tdm" : "custom";
        _rulesType = config.Registry.GetString("rules.type", fallback);
        _localSlot = local.Slot;
        _localTeam = local.Team;
        _hasLocalTeam = true;
        _friendlyScore = Mathf.Max(0, friendlyScore);
        _hostileScore = Mathf.Max(0, hostileScore);
        _hasScoreSnapshot = true;
        _hasCareerDetails = true;
        _winningTeam = winningTeam;
        _outcome = winningTeam < 0 ? MatchHistoryOutcome.Draw :
            winningTeam == local.Team ? MatchHistoryOutcome.Win :
            MatchHistoryOutcome.Loss;
        for (int i = 0; i < roster.Count; i++)
        {
            if (roster[i] != null)
            {
                _players.Add(new MatchHistoryPlayerRecord(roster[i]));
            }
        }
        if (IsSolo)
        {
            _friendlyScore = GetSoloComparisonScore(true);
            _hostileScore = GetSoloComparisonScore(false);
        }
    }

    public void SetHighlightSlot(int slot)
    {
        _highlightSlot = slot;
    }

    public void SetLeftEarly(bool leftEarly)
    {
        _leftEarly = leftEarly;
    }

    public void SetPlayerRank(int slot, int rank)
    {
        if (_players == null) return;
        for (int i = 0; i < _players.Count; i++)
        {
            if (_players[i] != null && _players[i].Slot == slot)
            {
                _players[i].SetRank(rank);
                return;
            }
        }
    }

    public void SetPlayerLeftEarly(int slot, bool leftEarly)
    {
        if (_players == null) return;
        for (int i = 0; i < _players.Count; i++)
        {
            if (_players[i] != null && _players[i].Slot == slot)
            {
                _players[i].SetLeftEarly(leftEarly);
                return;
            }
        }
    }

    public void AddPlayerRecord(MatchHistoryPlayerRecord player)
    {
        if (player == null) return;
        if (_players == null) _players = new List<MatchHistoryPlayerRecord>();
        _players.Add(player.Clone());
    }

    public void SetWeaponStatistics(int slot, IReadOnlyList<WeaponMatchStatistics> statistics)
    {
        if (_players == null) return;
        for (int i = 0; i < _players.Count; i++)
        {
            if (_players[i] != null && _players[i].Slot == slot)
            {
                _players[i].SetWeaponStatistics(statistics);
                return;
            }
        }
    }

    private int GetLegacyScore(bool friendly)
    {
        if (IsBomb || _players == null) return 0;
        if (IsSolo) return GetSoloComparisonScore(friendly);
        int score = 0;
        for (int i = 0; i < _players.Count; i++)
        {
            MatchHistoryPlayerRecord player = _players[i];
            if (player == null || (player.Team == LocalTeam) != friendly) continue;
            score += player.Kills;
        }
        return score;
    }

    private int GetSoloComparisonScore(bool friendly)
    {
        if (_players == null) return 0;
        int score = 0;
        for (int i = 0; i < _players.Count; i++)
        {
            MatchHistoryPlayerRecord player = _players[i];
            if (player == null) continue;
            if (player.Slot == _localSlot)
            {
                if (friendly) return player.Kills;
                continue;
            }
            if (!friendly) score = Mathf.Max(score, player.Kills);
        }
        return score;
    }
}
