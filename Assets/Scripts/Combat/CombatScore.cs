using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerInfo))]
public sealed class CombatScore : MonoBehaviour
{
    private PlayerInfo _playerInfo;
    private EventMgr.Subscription _damageSubscription;
    private int _totalScore;
    private readonly Dictionary<string, int> _scoreByWeapon =
        new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<string, WeaponMatchStatistics> _weaponStatistics =
        new Dictionary<string, WeaponMatchStatistics>(StringComparer.Ordinal);
    private int _currentKillStreak;

    public int TotalScore
    {
        get
        {
            return _totalScore;
        }
    }

    public event Action<int, int> ScoreChanged;
    public IReadOnlyDictionary<string, int> ScoreByWeapon { get { return _scoreByWeapon; } }

    private void Awake()
    {
        if (!TryGetComponent(out _playerInfo))
        {
            Debug.LogError($"{name} 缺少玩家身份组件。", this);
            enabled = false;
            return;
        }

    }

    private void OnEnable()
    {
        _damageSubscription = EventMgr.Bind(this, StartListening, StopListening);
    }

    private void OnDisable()
    {
        if (_damageSubscription != null)
        {
            _damageSubscription.Dispose();
            _damageSubscription = null;
        }
    }

    public void AddScore(int score)
    {
        AddScore(score, string.Empty);
    }

    public void AddScore(int score, string weaponId)
    {
        AddScore(score, weaponId, string.Empty, string.Empty, null);
    }

    public void AddScore(int score, DamageResult source)
    {
        if (source == null) return;
        AddScore(score, source.SourceId, source.SourceName, source.SourceIconId,
            source.SourceWeaponCategory);
    }

    private void AddScore(int score, string weaponId, string weaponName,
        string silhouetteResourceId, WeaponCategory? category)
    {
        if (score <= 0 || !CanRecordMatchStatistics())
        {
            return;
        }

        _totalScore += score;
        if (!string.IsNullOrWhiteSpace(weaponId) &&
            !AccountWeaponProficiencyData.IsExcludedWeapon(weaponId))
        {
            string key = weaponId.Trim();
            _scoreByWeapon.TryGetValue(key, out int currentScore);
            _scoreByWeapon[key] = currentScore + score;
            WeaponMatchStatistics statistics = GetOrCreateWeaponStatistics(
                key, weaponName, silhouetteResourceId, category);
            statistics.Score += score;
        }
        ScoreChanged?.Invoke(score, _totalScore);
    }

    public void RecordWeaponKill(DamageResult result)
    {
        if (result == null || string.IsNullOrWhiteSpace(result.SourceId) ||
            AccountWeaponProficiencyData.IsExcludedWeapon(result.SourceId) ||
            !CanRecordMatchStatistics()) return;
        _currentKillStreak++;
        WeaponMatchStatistics statistics = GetOrCreateWeaponStatistics(
            result.SourceId, result.SourceName, result.SourceIconId,
            result.SourceWeaponCategory);
        statistics.RecordKill(result.KillReasons);
        if (_currentKillStreak > 1) statistics.StreakKills++;
    }

    public void RecordThrowableEffect(ThrowableWeaponDefinitionSO definition)
    {
        if (!definition || definition.Basic.Category != WeaponCategory.Throwable ||
            AccountWeaponProficiencyData.IsExcludedWeapon(definition.Basic.WeaponId) ||
            !CanRecordMatchStatistics())
        {
            return;
        }

        WeaponMatchStatistics statistics = GetOrCreateWeaponStatistics(
            definition.Basic.WeaponId,
            definition.Basic.WeaponName,
            definition.Basic.SilhouetteResourceId,
            definition.Basic.Category);
        statistics.ThrowableEffectApplications++;
    }

    public List<WeaponMatchStatistics> CaptureWeaponStatistics()
    {
        List<WeaponMatchStatistics> result = new List<WeaponMatchStatistics>(_weaponStatistics.Count);
        foreach (KeyValuePair<string, WeaponMatchStatistics> entry in _weaponStatistics)
            result.Add(entry.Value.Clone());
        return result;
    }

    public void ResetScore()
    {
        _totalScore = 0;
        _scoreByWeapon.Clear();
        _weaponStatistics.Clear();
        _currentKillStreak = 0;
        ScoreChanged?.Invoke(0, _totalScore);
    }

    public void ResetWeaponKillStreak()
    {
        _currentKillStreak = 0;
    }

    private void ReceiveDamageResult(DamageResult result)
    {
        if (result == null || !_playerInfo) return;
        if (result.WasKill && result.Victim == _playerInfo) _currentKillStreak = 0;
        if (result.Instigator == _playerInfo) AddScore(result.AwardedScore, result);
    }

    private static bool CanRecordMatchStatistics()
    {
        MatchManager manager = MatchManager.Instance;
        MatchState state = manager ? manager.State : MatchState.Idle;
        return state == MatchState.Idle || state == MatchState.InRound;
    }

    private WeaponMatchStatistics GetOrCreateWeaponStatistics(string weaponId,
        string weaponName, string silhouetteResourceId, WeaponCategory? category)
    {
        if (!_weaponStatistics.TryGetValue(weaponId, out WeaponMatchStatistics statistics))
        {
            statistics = new WeaponMatchStatistics
            {
                WeaponId = weaponId,
                WeaponName = weaponName ?? string.Empty,
                SilhouetteResourceId = silhouetteResourceId ?? string.Empty,
                Category = category.GetValueOrDefault()
            };
            _weaponStatistics.Add(weaponId, statistics);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(weaponName)) statistics.WeaponName = weaponName;
            if (!string.IsNullOrWhiteSpace(silhouetteResourceId))
                statistics.SilhouetteResourceId = silhouetteResourceId;
            if (category.HasValue) statistics.Category = category.Value;
        }
        return statistics;
    }

    private void StopListening()
    {
        GameplaySimulation.UnsubscribeDamage(this, ReceiveDamageResult);
    }

    private void StartListening()
    {
        GameplaySimulation.SubscribeDamage(this, ReceiveDamageResult);
    }
}
