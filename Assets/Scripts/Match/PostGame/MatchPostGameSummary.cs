using System;
using System.Collections.Generic;

public sealed class MatchWeaponProficiencyReward
{
    public string WeaponId { get; }
    public string WeaponName { get; }
    public string SilhouetteResourceId { get; }
    public long PreviousExperience { get; }
    public long CurrentExperience { get; }
    public long GainedExperience { get { return Math.Max(0L, CurrentExperience - PreviousExperience); } }

    public MatchWeaponProficiencyReward(WeaponMatchStatistics weapon, long previous, long current)
    {
        WeaponId = weapon.WeaponId;
        WeaponName = weapon.WeaponName;
        SilhouetteResourceId = weapon.SilhouetteResourceId;
        PreviousExperience = AccountWeaponProficiency.ClampExperience(previous);
        CurrentExperience = AccountWeaponProficiency.ClampExperience(current);
    }
}

public sealed class MatchPostGameSummary
{
    public string AccountId { get; }
    public string PlayerName { get; }
    public string AvatarId { get; }
    public string ModelId { get; }
    public string ModeName { get; }
    public MatchHistoryOutcome Outcome { get; }
    public int Kills { get; }
    public int Deaths { get; }
    public int Assists { get; }
    public bool RewardsSaved { get; }
    public IReadOnlyList<MatchWeaponProficiencyReward> Weapons { get; }

    public MatchPostGameSummary(string accountId, MatchHistoryRecord record,
        IReadOnlyList<AccountWeaponProficiency> before,
        IReadOnlyList<AccountWeaponProficiency> after, bool saved)
    {
        AccountId = accountId;
        ModeName = record.ModeName;
        Outcome = record.Outcome;
        RewardsSaved = saved;
        MatchHistoryPlayerRecord local = null;
        for (int i = 0; i < record.Players.Count; i++)
            if (record.Players[i].Slot == record.LocalSlot) { local = record.Players[i]; break; }
        PlayerName = local != null ? local.PlayerName : string.Empty;
        AvatarId = local != null ? local.AvatarId : string.Empty;
        ModelId = local != null ? local.ModelId : string.Empty;
        Kills = local != null ? local.Kills : 0;
        Deaths = local != null ? local.Deaths : 0;
        Assists = local != null ? local.Assists : 0;
        List<MatchWeaponProficiencyReward> rewards = new List<MatchWeaponProficiencyReward>();
        if (local != null)
        {
            for (int i = 0; i < local.WeaponStatistics.Count; i++)
            {
                WeaponMatchStatistics weapon = local.WeaponStatistics[i];
                if (weapon == null || string.IsNullOrWhiteSpace(weapon.WeaponId) ||
                    AccountWeaponProficiencyData.IsExcludedWeapon(weapon.WeaponId) ||
                    AccountWeaponProficiency.CalculateExperience(weapon) <= 0L) continue;
                long previous = FindExperience(before, weapon.WeaponId);
                rewards.Add(new MatchWeaponProficiencyReward(weapon, previous,
                    saved ? FindExperience(after, weapon.WeaponId) : previous));
            }
        }
        Weapons = rewards.AsReadOnly();
    }

    private static long FindExperience(IReadOnlyList<AccountWeaponProficiency> weapons, string id)
    {
        if (weapons != null)
            for (int i = 0; i < weapons.Count; i++)
                if (weapons[i] != null && string.Equals(weapons[i].WeaponId, id, StringComparison.Ordinal))
                    return weapons[i].Experience;
        return 0L;
    }
}
