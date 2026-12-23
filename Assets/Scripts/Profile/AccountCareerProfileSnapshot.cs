using System.Collections.Generic;

public sealed class AccountCareerProfileSnapshot
{
    public AccountCareerStatistics CareerStatistics { get; }
    public IReadOnlyList<AccountModeMatchCount> ModeMatchCounts { get; }
    public IReadOnlyList<AccountWeaponProficiency> WeaponProficiencies { get; }

    public AccountCareerProfileSnapshot(
        AccountCareerStatistics careerStatistics,
        IReadOnlyList<AccountWeaponProficiency> weaponProficiencies)
    {
        CareerStatistics = careerStatistics ?? new AccountCareerStatistics();
        ModeMatchCounts = CareerStatistics.ModeMatchCounts;
        WeaponProficiencies = weaponProficiencies ??
            (IReadOnlyList<AccountWeaponProficiency>)new List<AccountWeaponProficiency>();
    }
}
