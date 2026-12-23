using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class MatchHighlightTracker
{
    private sealed class ParticipantHeat
    {
        public float Score;
        public double LastUpdatedAt;
        public double LastEventAt = double.NegativeInfinity;
        public double LastKillAt = double.NegativeInfinity;
        public double ComboStartedAt;
        public int ComboCount;
    }

    private readonly Dictionary<MatchParticipant, ParticipantHeat> _heatByParticipant =
        new Dictionary<MatchParticipant, ParticipantHeat>();
    private readonly Dictionary<int, MatchHighlightPeak> _personalBestPeaks =
        new Dictionary<int, MatchHighlightPeak>();
    private readonly MatchHighlightConfig _config;
    private MatchHighlightPeak _bestPeak;

    public MatchHighlightConfig Config
    {
        get { return _config; }
    }

    public MatchHighlightPeak BestPeak
    {
        get { return _bestPeak; }
    }

    public IReadOnlyDictionary<int, MatchHighlightPeak> PersonalBestPeaks
    {
        get { return _personalBestPeaks; }
    }

    public event Action<MatchHighlightPeak> PeakChanged;
    public event Action<MatchHighlightPeak> PersonalPeakChanged;

    public MatchHighlightTracker(MatchHighlightConfig config)
    {
        _config = config ?? new MatchHighlightConfig(null);
    }

    public void Tick(double matchTime)
    {
        if (!_config.Enabled)
        {
            return;
        }

        foreach (KeyValuePair<MatchParticipant, ParticipantHeat> entry in _heatByParticipant)
        {
            Decay(entry.Value, matchTime);
        }
    }

    public bool RecordKill(KillAwardedEvent data)
    {
        return RecordResolvedKill(data, BodyPart.None);
    }

    public bool RecordResolvedKill(KillAwardedEvent data, BodyPart bodyPart)
    {
        if (!_config.Enabled || !_config.HasHeatData || data == null || data.Killer == null)
        {
            return false;
        }

        ParticipantHeat heat = GetOrCreateHeat(data.Killer, data.OccurredAt);
        Decay(heat, data.OccurredAt);
        bool continuesCombo = data.OccurredAt >= heat.LastKillAt &&
            data.OccurredAt - heat.LastKillAt <= _config.ComboWindow;
        if (continuesCombo)
        {
            heat.ComboCount++;
        }
        else
        {
            heat.ComboCount = 1;
            heat.ComboStartedAt = data.OccurredAt;
        }

        float score = _config.GetWeaponScore(data.WeaponCategory);
        if (data.WasHeadshot)
        {
            score += _config.HeadshotBonus;
        }
        score += _config.GetComboBonus(heat.ComboCount);
        score += _config.GetKillReasonBonus(data.KillReasons, bodyPart);

        heat.Score += score;
        heat.LastKillAt = data.OccurredAt;
        heat.LastEventAt = data.OccurredAt;
        heat.LastUpdatedAt = data.OccurredAt;
        TryUpdatePeak(data, heat);
        return true;
    }

    public bool RecordDamage(MatchParticipant participant, string weaponId,
        double matchTime, float appliedDamage, int roundIndex, MatchParticipant actor = null)
    {
        return RecordContribution(participant, weaponId, matchTime,
            Mathf.Max(0f, appliedDamage) * _config.DamageHeatPerPoint, roundIndex, actor);
    }

    public bool RecordThrowableEffect(MatchParticipant participant, string weaponId,
        double matchTime, int roundIndex, MatchParticipant actor = null)
    {
        return RecordContribution(participant, weaponId, matchTime,
            _config.ThrowableEffectScore, roundIndex, actor);
    }

    private bool RecordContribution(MatchParticipant participant, string weaponId,
        double matchTime, float score, int roundIndex, MatchParticipant actor = null)
    {
        if (!_config.Enabled || !_config.HasHeatData || participant == null || score <= 0)
        {
            return false;
        }

        ParticipantHeat heat = GetOrCreateHeat(participant, matchTime);
        Decay(heat, matchTime);
        if (matchTime - heat.LastEventAt > _config.ComboWindow)
        {
            heat.ComboStartedAt = matchTime;
            heat.ComboCount = 0;
        }
        heat.Score += score;
        heat.LastEventAt = matchTime;
        heat.LastUpdatedAt = matchTime;
        TryUpdatePeak(participant, actor ?? participant, heat, matchTime, roundIndex,
            weaponId, false);
        return true;
    }

    public float GetCurrentScore(MatchParticipant participant, double matchTime)
    {
        if (participant == null || !_heatByParticipant.TryGetValue(
            participant, out ParticipantHeat heat))
        {
            return 0f;
        }

        Decay(heat, matchTime);
        return heat.Score;
    }

    public void Reset()
    {
        _heatByParticipant.Clear();
        _personalBestPeaks.Clear();
        _bestPeak = null;
    }

    private ParticipantHeat GetOrCreateHeat(MatchParticipant participant, double matchTime)
    {
        if (_heatByParticipant.TryGetValue(participant, out ParticipantHeat heat))
        {
            return heat;
        }

        heat = new ParticipantHeat
        {
            LastUpdatedAt = matchTime,
            ComboStartedAt = matchTime
        };
        _heatByParticipant.Add(participant, heat);
        return heat;
    }

    private void Decay(ParticipantHeat heat, double matchTime)
    {
        if (matchTime <= heat.LastUpdatedAt || heat.Score <= 0f)
        {
            heat.LastUpdatedAt = Math.Max(heat.LastUpdatedAt, matchTime);
            return;
        }

        double decayStartsAt = heat.LastEventAt + _config.ScoreHoldDuration;
        double elapsed = matchTime - Math.Max(heat.LastUpdatedAt, decayStartsAt);
        if (elapsed > 0d)
        {
            heat.Score *= Mathf.Pow(0.5f, (float)(elapsed / _config.ScoreHalfLife));
            if (heat.Score < 0.001f)
            {
                heat.Score = 0f;
            }
        }
        heat.LastUpdatedAt = matchTime;
    }

    private void TryUpdatePeak(KillAwardedEvent data, ParticipantHeat heat)
    {
        TryUpdatePeak(data.Killer, data.KillerActor, heat, data.OccurredAt,
            data.RoundIndex, data.WeaponId, data.WasHeadshot);
    }

    private void TryUpdatePeak(MatchParticipant participant, MatchParticipant actor,
        ParticipantHeat heat, double matchTime, int roundIndex, string weaponId,
        bool wasHeadshot)
    {
        if (_personalBestPeaks.TryGetValue(participant.Slot, out MatchHighlightPeak previous) &&
            heat.Score <= previous.Score)
        {
            return;
        }

        MatchHighlightPeak peak = new MatchHighlightPeak(
            participant,
            heat.Score,
            matchTime,
            heat.ComboStartedAt,
            heat.ComboCount,
            roundIndex,
            weaponId,
            wasHeadshot,
            actor);
        _personalBestPeaks[participant.Slot] = peak;
        PersonalPeakChanged?.Invoke(peak);
        if (_bestPeak != null && peak.Score <= _bestPeak.Score)
        {
            return;
        }

        _bestPeak = peak;
        PeakChanged?.Invoke(_bestPeak);
    }
}

