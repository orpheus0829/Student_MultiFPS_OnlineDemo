using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class AccountCareerStatistics
{
    [SerializeField] private bool _initialized;
    [SerializeField] private bool _includesLegacyMatches;
    [SerializeField] private List<string> _recordedMatchIds = new List<string>();
    [SerializeField] private int _totalMatches;
    [SerializeField] private int _wins;
    [SerializeField] private int _losses;
    [SerializeField] private int _draws;
    [SerializeField] private int _kills;
    [SerializeField] private int _deaths;
    [SerializeField] private int _assists;
    [SerializeField] private int _headshotKills;
    [SerializeField] private int _headshotEligibleKills;
    [SerializeField] private int _detailedMatches;
    [SerializeField] private int _highlightCount;
    [SerializeField] private int _bestKillStreak;
    [SerializeField] private int _currentWinStreak;
    [SerializeField] private int _longestWinStreak;
    [SerializeField] private int _bestMatchKills;
    [SerializeField] private int _bestMatchScore;
    [SerializeField] private long _totalScore;
    [SerializeField] private List<AccountModeMatchCount> _modeMatchCounts =
        new List<AccountModeMatchCount>();

    public bool IsInitialized { get { return _initialized; } }
    public bool IncludesLegacyMatches { get { return _includesLegacyMatches; } }
    public bool HasDetailedStatistics { get { return _detailedMatches > 0; } }
    public int TotalMatches { get { return _totalMatches; } }
    public int Wins { get { return _wins; } }
    public int Losses { get { return _losses; } }
    public int Draws { get { return _draws; } }
    public int Kills { get { return _kills; } }
    public int Deaths { get { return _deaths; } }
    public int Assists { get { return _assists; } }
    public int HeadshotKills { get { return _headshotKills; } }
    public int HighlightCount { get { return _highlightCount; } }
    public int BestKillStreak { get { return _bestKillStreak; } }
    public int LongestWinStreak { get { return _longestWinStreak; } }
    public int BestMatchKills { get { return _bestMatchKills; } }
    public int BestMatchScore { get { return _bestMatchScore; } }
    public long TotalScore { get { return _totalScore; } }
    public IReadOnlyList<AccountModeMatchCount> ModeMatchCounts
    {
        get { return _modeMatchCounts == null ? Array.Empty<AccountModeMatchCount>() : _modeMatchCounts; }
    }
    public float WinRate { get { return _totalMatches > 0 ? (float)_wins / _totalMatches : 0f; } }
    public float KillDeathRatio { get { return (float)_kills / Math.Max(1, _deaths); } }
    public float KillDeathAssistRatio { get { return (float)(_kills + _assists) / Math.Max(1, _deaths); } }
    public float HeadshotRate { get { return _headshotEligibleKills > 0 ? (float)_headshotKills / _headshotEligibleKills : 0f; } }
    public float AverageKills { get { return _totalMatches > 0 ? (float)_kills / _totalMatches : 0f; } }

    public static AccountCareerStatistics FromRecords(IReadOnlyList<MatchHistoryRecord> records)
    {
        AccountCareerStatistics statistics = new AccountCareerStatistics();
        if (records != null)
        {
            statistics._initialized = true;
            for (int i = records.Count - 1; i >= 0; i--)
            {
                statistics.Record(records[i]);
            }
        }
        return statistics;
    }

    internal bool Record(MatchHistoryRecord record)
    {
        if (record == null || string.IsNullOrWhiteSpace(record.MatchId))
        {
            return false;
        }
        if (_recordedMatchIds == null)
        {
            _recordedMatchIds = new List<string>();
        }
        if (_recordedMatchIds.Contains(record.MatchId))
        {
            return false;
        }
        _initialized = true;
        _recordedMatchIds.Add(record.MatchId);
        _totalMatches++;
        RecordMode(record.ModeId, record.ModeName);
        if (record.Outcome == MatchHistoryOutcome.Win)
        {
            _wins++;
            _currentWinStreak++;
            _longestWinStreak = Math.Max(_longestWinStreak, _currentWinStreak);
        }
        else
        {
            if (record.Outcome == MatchHistoryOutcome.Loss) _losses++;
            else _draws++;
            _currentWinStreak = 0;
        }
        _includesLegacyMatches |= !record.HasCareerDetails;
        if (record.Players == null) return true;
        for (int i = 0; i < record.Players.Count; i++)
        {
            MatchHistoryPlayerRecord player = record.Players[i];
            if (player == null || player.Slot != record.LocalSlot) continue;
            int kills = Math.Max(0, player.Kills);
            _kills += kills;
            _deaths += Math.Max(0, player.Deaths);
            _assists += Math.Max(0, player.Assists);
            _totalScore += player.Score;
            _bestMatchKills = Math.Max(_bestMatchKills, kills);
            _bestMatchScore = Math.Max(_bestMatchScore, player.Score);
            if (record.HasCareerDetails)
            {
                _detailedMatches++;
                _headshotKills += Math.Max(0, Math.Min(kills, player.HeadshotKills));
                _headshotEligibleKills += kills;
                _bestKillStreak = Math.Max(_bestKillStreak, player.BestKillStreak);
                if (record.HighlightSlot == record.LocalSlot) _highlightCount++;
            }
            break;
        }
        return true;
    }

    public void InitializeModeMatchCounts(IReadOnlyList<MatchHistoryRecord> records)
    {
        if (_modeMatchCounts != null && _modeMatchCounts.Count > 0) return;
        _modeMatchCounts = new List<AccountModeMatchCount>();
        if (records == null) return;
        for (int i = records.Count - 1; i >= 0; i--)
        {
            MatchHistoryRecord record = records[i];
            if (record != null) RecordMode(record.ModeId, record.ModeName);
        }
    }

    private void RecordMode(string modeId, string modeName)
    {
        string key = string.IsNullOrWhiteSpace(modeId) ? "mode.unknown" : modeId;
        if (_modeMatchCounts == null) _modeMatchCounts = new List<AccountModeMatchCount>();
        for (int i = 0; i < _modeMatchCounts.Count; i++)
        {
            AccountModeMatchCount current = _modeMatchCounts[i];
            if (current != null && string.Equals(current.ModeId, key, StringComparison.Ordinal))
            {
                current.Matches++;
                if (string.IsNullOrWhiteSpace(current.ModeName)) current.ModeName = modeName ?? string.Empty;
                return;
            }
        }
        _modeMatchCounts.Add(new AccountModeMatchCount
        {
            ModeId = key,
            ModeName = modeName ?? string.Empty,
            Matches = 1
        });
    }
}
