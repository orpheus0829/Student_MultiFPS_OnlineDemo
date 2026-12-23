using UnityEngine;

public static class BombSeriesFormat
{
    public const int DefaultRegulationHalfRounds = 6;
    public const int DefaultOvertimeHalfRounds = 3;
    public const int DefaultRegulationRounds = 12;

    public static int NormalizeRegulationRounds(int requested)
    {
        int bounded = Mathf.Max(2, requested);
        return bounded % 2 == 0 ? bounded : bounded + 1;
    }

    public static int NormalizeOvertimeHalfRounds(int requested)
    {
        return Mathf.Max(1, requested);
    }

    public static int RegulationWinsToWin(int regulationRounds)
    {
        return NormalizeRegulationRounds(regulationRounds) / 2 + 1;
    }

    public static int OvertimeWinsToWin(int regulationRounds, int overtimeHalfRounds)
    {
        return NormalizeRegulationRounds(regulationRounds) / 2 +
            NormalizeOvertimeHalfRounds(overtimeHalfRounds);
    }

    public static bool IsMatchWon(int wins, int completedRounds,
        int regulationRounds, int overtimeHalfRounds)
    {
        int regulation = NormalizeRegulationRounds(regulationRounds);
        int target = completedRounds <= regulation
            ? RegulationWinsToWin(regulation)
            : OvertimeWinsToWin(regulation, overtimeHalfRounds);
        return wins >= target;
    }

    public static bool ShouldSwapSides(int completedRounds,
        int regulationRounds, int overtimeHalfRounds)
    {
        int regulation = NormalizeRegulationRounds(regulationRounds);
        return completedRounds == regulation / 2 ||
            completedRounds == regulation ||
            completedRounds == regulation +
                NormalizeOvertimeHalfRounds(overtimeHalfRounds);
    }
}
