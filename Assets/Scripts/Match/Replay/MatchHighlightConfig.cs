using UnityEngine;

public sealed class MatchHighlightConfig
{
    public const float FixedReplayDuration = 12f;
    public bool Enabled { get; private set; }
    public int SampleRate { get; private set; }
    public float PreRollDuration { get; private set; }
    public float PostRollDuration { get; private set; }
    public float MaximumClipDuration { get; private set; }
    public float ComboWindow { get; private set; }
    public float ScoreHoldDuration { get; private set; }
    public float ScoreHalfLife { get; private set; }
    public float HeadshotBonus { get { return _heatData ? _heatData.HeadshotBonus : 0f; } }
    public float DoubleKillBonus { get { return _heatData ? _heatData.DoubleKillBonus : 0f; } }
    public float TripleKillBonus { get { return _heatData ? _heatData.TripleKillBonus : 0f; } }
    public float QuadKillBonus { get { return _heatData ? _heatData.QuadKillBonus : 0f; } }
    public float MultiKillBonus { get { return _heatData ? _heatData.MultiKillBonus : 0f; } }
    public float UnknownWeaponScore { get { return _heatData ? _heatData.UnknownKill : 0f; } }
    public float ThrowableEffectScore { get { return _heatData ? _heatData.ThrowableEffect : 0f; } }
    public float DamageHeatPerPoint { get { return _heatData ? _heatData.DamagePerPoint : 0f; } }

    private MatchHighlightHeatData _heatData;

    public bool HasHeatData { get { return _heatData; } }

    public MatchHighlightConfig(ModeConfigRegistry registry)
        : this(registry, null)
    {
    }

    public MatchHighlightConfig(ModeConfigRegistry registry, MatchHighlightHeatData heatData)
    {
        Enabled = GetBool(registry, "highlight.enabled", true);
        SampleRate = Mathf.Clamp(GetInt(registry, "highlight.sampleRate", 20), 5, 60);
        PreRollDuration = FixedReplayDuration * 0.5f;
        PostRollDuration = FixedReplayDuration * 0.5f;
        MaximumClipDuration = FixedReplayDuration;
        ComboWindow = Mathf.Max(0.1f,
            GetFloat(registry, "highlight.comboWindow", 5f));
        ScoreHoldDuration = Mathf.Max(0f,
            GetFloat(registry, "highlight.scoreHoldDuration", 2f));
        ScoreHalfLife = Mathf.Max(0.1f,
            GetFloat(registry, "highlight.scoreHalfLife", 3f));
#if UNITY_EDITOR
        if (!heatData && !Application.isPlaying)
        {
            heatData = UnityEditor.AssetDatabase.LoadAssetAtPath<MatchHighlightHeatData>(
                MatchHighlightHeatData.AssetPath);
        }
#endif
        SetHeatData(heatData);
    }

    public void SetEnabled(bool enabled)
    {
        Enabled = enabled;
    }

    public void SetHeatData(MatchHighlightHeatData heatData)
    {
        _heatData = heatData;
    }

    public float GetKillReasonBonus(DamageKillReason reasons, BodyPart bodyPart)
    {
        return _heatData ? _heatData.GetKillReasonBonus(reasons, bodyPart) : 0f;
    }

    public float GetWeaponScore(WeaponCategory? category)
    {
        if (!_heatData)
        {
            return 0f;
        }
        switch (category)
        {
            case WeaponCategory.AssaultRifle: return _heatData.AssaultRifleKill;
            case WeaponCategory.BattleRifle: return _heatData.BattleRifleKill;
            case WeaponCategory.SubmachineGun: return _heatData.SubmachineGunKill;
            case WeaponCategory.LightMachineGun: return _heatData.LightMachineGunKill;
            case WeaponCategory.Shotgun: return _heatData.ShotgunKill;
            case WeaponCategory.MarksmanRifle: return _heatData.MarksmanRifleKill;
            case WeaponCategory.SniperRifle: return _heatData.SniperRifleKill;
            case WeaponCategory.Pistol: return _heatData.PistolKill;
            case WeaponCategory.Revolver: return _heatData.RevolverKill;
            case WeaponCategory.Melee: return _heatData.MeleeKill;
            case WeaponCategory.Throwable: return _heatData.ThrowableKill;
            default: return _heatData.UnknownKill;
        }
    }

    public float GetComboBonus(int comboCount)
    {
        if (comboCount >= 5)
        {
            return MultiKillBonus;
        }
        if (comboCount == 4)
        {
            return QuadKillBonus;
        }
        if (comboCount == 3)
        {
            return TripleKillBonus;
        }
        if (comboCount == 2)
        {
            return DoubleKillBonus;
        }
        return 0f;
    }

    private static float GetFloat(ModeConfigRegistry registry, string key, float fallback)
    {
        return registry != null ? registry.GetFloat(key, fallback) : fallback;
    }

    private static int GetInt(ModeConfigRegistry registry, string key, int fallback)
    {
        return registry != null ? registry.GetInt(key, fallback) : fallback;
    }

    private static bool GetBool(ModeConfigRegistry registry, string key, bool fallback)
    {
        return registry != null ? registry.GetBool(key, fallback) : fallback;
    }
}

