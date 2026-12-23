using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class WeaponKillReasonCount
{
    public DamageKillReason Reason;
    public int Count;
}

[Serializable]
public sealed class WeaponMatchStatistics
{
    public string WeaponId;
    public string WeaponName;
    public string SilhouetteResourceId;
    public WeaponCategory Category;
    public int Kills;
    public int Score;
    public int StreakKills;
    public int ThrowableEffectApplications;
    public List<WeaponKillReasonCount> KillReasons = new List<WeaponKillReasonCount>();

    public int GetKillReasonCount(DamageKillReason reason)
    {
        if (KillReasons == null) return 0;
        for (int i = 0; i < KillReasons.Count; i++)
            if (KillReasons[i] != null && KillReasons[i].Reason == reason)
                return KillReasons[i].Count;
        return 0;
    }

    public void RecordKill(DamageKillReason reasons)
    {
        Kills++;
        IReadOnlyList<IKillReasonRule> rules = KillReasonRegistry.Rules;
        for (int i = 0; i < rules.Count; i++)
        {
            if ((reasons & rules[i].Reason) == 0) continue;
            if (KillReasons == null) KillReasons = new List<WeaponKillReasonCount>();
            WeaponKillReasonCount count = null;
            for (int j = 0; j < KillReasons.Count; j++)
                if (KillReasons[j] != null && KillReasons[j].Reason == rules[i].Reason)
                {
                    count = KillReasons[j];
                    break;
                }
            if (count == null)
            {
                count = new WeaponKillReasonCount { Reason = rules[i].Reason };
                KillReasons.Add(count);
            }
            count.Count++;
        }
    }

    public WeaponMatchStatistics Clone()
    {
        return new WeaponMatchStatistics
        {
            WeaponId = WeaponId,
            WeaponName = WeaponName,
            SilhouetteResourceId = SilhouetteResourceId,
            Category = Category,
            Kills = Kills,
            Score = Score,
            StreakKills = StreakKills,
            ThrowableEffectApplications = ThrowableEffectApplications,
            KillReasons = CloneReasons(KillReasons)
        };
    }

    private static List<WeaponKillReasonCount> CloneReasons(List<WeaponKillReasonCount> source)
    {
        List<WeaponKillReasonCount> result = new List<WeaponKillReasonCount>();
        if (source == null) return result;
        for (int i = 0; i < source.Count; i++)
            if (source[i] != null)
                result.Add(new WeaponKillReasonCount { Reason = source[i].Reason, Count = source[i].Count });
        return result;
    }
}

[Serializable]
public sealed class AccountWeaponProficiency
{
    public const int MaximumLevel = 100;
    public const int ExperienceCurveEndLevel = MaximumLevel;
    public const int MinimumExperiencePerLevel = 80;
    public const int MaximumExperiencePerLevel = 600;

    public string WeaponId;
    public string WeaponName;
    public string SilhouetteResourceId;
    public WeaponCategory Category;
    public long Experience;
    public int Kills;
    public long Score;
    public int StreakKills;
    public int ThrowableEffectApplications;
    public List<WeaponKillReasonCount> KillReasons = new List<WeaponKillReasonCount>();

    public int Level
    {
        get { return GetLevel(Experience, out _); }
    }

    public long ExperienceIntoLevel
    {
        get
        {
            GetLevel(Experience, out long previousThreshold);
            if (Level >= MaximumLevel) return ExperienceForNextLevel;
            return Math.Max(0L, Experience - previousThreshold);
        }
    }

    public long ExperienceForNextLevel
    {
        get
        {
            int level = Level;
            if (level >= MaximumLevel)
                return Math.Max(1L, GetLevelThreshold(level) - GetLevelThreshold(level - 1));
            return Math.Max(1L, GetLevelThreshold(level + 1) - GetLevelThreshold(level));
        }
    }

    public static float ExperienceRequiredForLevel(int level)
    {
        int normalizedLevel = Mathf.Clamp(level, 1, ExperienceCurveEndLevel);
        float logarithmicProgress = Mathf.Log(normalizedLevel) / Mathf.Log(ExperienceCurveEndLevel);
        return MinimumExperiencePerLevel +
            (MaximumExperiencePerLevel - MinimumExperiencePerLevel) * logarithmicProgress;
    }

    public static int GetLevel(long experience, out long previousThreshold)
    {
        long remaining = Math.Max(0L, experience);
        previousThreshold = 0L;
        int level = 1;
        while (level < MaximumLevel)
        {
            long required = Math.Max(1L, Mathf.RoundToInt(ExperienceRequiredForLevel(level)));
            if (remaining < required) break;
            remaining -= required;
            previousThreshold += required;
            level++;
        }
        return level;
    }

    public static long GetLevelThreshold(int level)
    {
        long total = 0L;
        int targetLevel = Mathf.Clamp(level, 1, MaximumLevel);
        for (int currentLevel = 1; currentLevel < targetLevel; currentLevel++)
        {
            total += Math.Max(1L, Mathf.RoundToInt(ExperienceRequiredForLevel(currentLevel)));
        }
        return total;
    }

    public static long ClampExperience(long experience)
    {
        return Math.Min(Math.Max(0L, experience), GetLevelThreshold(MaximumLevel));
    }

    public void AddMatch(WeaponMatchStatistics match)
    {
        if (match == null) return;
        WeaponName = string.IsNullOrWhiteSpace(match.WeaponName) ? WeaponName : match.WeaponName;
        SilhouetteResourceId = string.IsNullOrWhiteSpace(match.SilhouetteResourceId)
            ? SilhouetteResourceId : match.SilhouetteResourceId;
        Category = match.Category;
        Kills += Math.Max(0, match.Kills);
        Score += Math.Max(0, match.Score);
        StreakKills += Math.Max(0, match.StreakKills);
        ThrowableEffectApplications += Math.Max(0, match.ThrowableEffectApplications);
        if (KillReasons == null) KillReasons = new List<WeaponKillReasonCount>();
        if (match.KillReasons != null)
        {
            for (int i = 0; i < match.KillReasons.Count; i++)
            {
                WeaponKillReasonCount matchReason = match.KillReasons[i];
                if (matchReason == null || matchReason.Count <= 0) continue;
                WeaponKillReasonCount totalReason = null;
                for (int j = 0; j < KillReasons.Count; j++)
                    if (KillReasons[j] != null && KillReasons[j].Reason == matchReason.Reason)
                    {
                        totalReason = KillReasons[j];
                        break;
                    }
                if (totalReason == null)
                {
                    totalReason = new WeaponKillReasonCount { Reason = matchReason.Reason };
                    KillReasons.Add(totalReason);
                }
                totalReason.Count += matchReason.Count;
            }
        }
        long currentExperience = ClampExperience(Experience);
        long gainedExperience = CalculateExperience(match);
        long maximumExperience = GetLevelThreshold(MaximumLevel);
        Experience = gainedExperience >= maximumExperience - currentExperience
            ? maximumExperience : currentExperience + gainedExperience;
    }

    public static long CalculateExperience(WeaponMatchStatistics match)
    {
        if (match == null) return 0L;
        long experience = Math.Max(0, match.Kills) * 100L;
        experience += Math.Max(0, match.Score) / 20L;
        experience += Math.Max(0, match.StreakKills) * 20L;
        experience += Math.Max(0, match.ThrowableEffectApplications) * 20L;
        IReadOnlyList<IKillReasonRule> rules = KillReasonRegistry.Rules;
        for (int i = 0; i < rules.Count; i++)
            experience += Math.Max(0, match.GetKillReasonCount(rules[i].Reason)) *
                (long)Math.Max(0, rules[i].ExperienceBonus);
        return experience;
    }
}

[Serializable]
public sealed class AccountWeaponProficiencyData
{
    public const string ExcludedWeaponResourceId = "weapon.kolibri.data";
    public List<AccountWeaponProficiency> Weapons = new List<AccountWeaponProficiency>();

    public static bool IsExcludedWeapon(string weaponId)
    {
        return !string.IsNullOrWhiteSpace(weaponId) &&
            weaponId.IndexOf("kolibri", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public AccountWeaponProficiencyData Clone()
    {
        AccountWeaponProficiencyData clone = new AccountWeaponProficiencyData();
        if (Weapons == null) return clone;
        for (int i = 0; i < Weapons.Count; i++)
        {
            AccountWeaponProficiency item = Weapons[i];
            if (item == null || IsExcludedWeapon(item.WeaponId)) continue;
            clone.Weapons.Add(new AccountWeaponProficiency
            {
                WeaponId = item.WeaponId,
                WeaponName = item.WeaponName,
                SilhouetteResourceId = item.SilhouetteResourceId,
                Category = item.Category,
                Experience = AccountWeaponProficiency.ClampExperience(item.Experience),
                Kills = item.Kills,
                Score = item.Score,
                StreakKills = item.StreakKills,
                ThrowableEffectApplications = item.ThrowableEffectApplications,
                KillReasons = CloneReasonCounts(item.KillReasons)
            });
        }
        return clone;
    }

    private static List<WeaponKillReasonCount> CloneReasonCounts(
        List<WeaponKillReasonCount> source)
    {
        List<WeaponKillReasonCount> result = new List<WeaponKillReasonCount>();
        if (source == null) return result;
        for (int i = 0; i < source.Count; i++)
            if (source[i] != null)
                result.Add(new WeaponKillReasonCount
                {
                    Reason = source[i].Reason,
                    Count = source[i].Count
                });
        return result;
    }

    public void AddMatch(IReadOnlyList<WeaponMatchStatistics> matches)
    {
        if (matches == null) return;
        if (Weapons == null) Weapons = new List<AccountWeaponProficiency>();
        for (int i = 0; i < matches.Count; i++)
        {
            WeaponMatchStatistics match = matches[i];
            if (match == null || string.IsNullOrWhiteSpace(match.WeaponId) ||
                IsExcludedWeapon(match.WeaponId)) continue;
            AccountWeaponProficiency proficiency = null;
            for (int j = 0; j < Weapons.Count; j++)
            {
                if (Weapons[j] != null && string.Equals(Weapons[j].WeaponId, match.WeaponId,
                    StringComparison.Ordinal))
                {
                    proficiency = Weapons[j];
                    break;
                }
            }
            if (proficiency == null)
            {
                proficiency = new AccountWeaponProficiency { WeaponId = match.WeaponId };
                Weapons.Add(proficiency);
            }
            proficiency.AddMatch(match);
        }
    }
}

[Serializable]
public sealed class AccountModeMatchCount
{
    public string ModeId;
    public string ModeName;
    public int Matches;
}
