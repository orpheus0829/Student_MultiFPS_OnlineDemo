public sealed class MatchHighlightPeak
{
    public int ParticipantSlot { get; private set; }
    public int ActorSlot { get; private set; }
    public string PlayerName { get; private set; }
    public float Score { get; private set; }
    public double PeakTime { get; private set; }
    public double FirstEventTime { get; private set; }
    public double LastEventTime { get; private set; }
    public int ComboCount { get; private set; }
    public int RoundIndex { get; private set; }
    public string WeaponId { get; private set; }
    public bool WasHeadshot { get; private set; }

    public MatchHighlightPeak(
        MatchParticipant participant,
        float score,
        double peakTime,
        double firstEventTime,
        int comboCount,
        int roundIndex,
        string weaponId,
        bool wasHeadshot,
        MatchParticipant actor = null)
    {
        ParticipantSlot = participant != null ? participant.Slot : -1;
        ActorSlot = actor != null ? actor.Slot : ParticipantSlot;
        PlayerName = participant != null && participant.Info
            ? participant.Info.PlayerName
            : participant != null ? participant.ConfiguredName : string.Empty;
        Score = score;
        PeakTime = peakTime;
        FirstEventTime = firstEventTime;
        LastEventTime = peakTime;
        ComboCount = comboCount;
        RoundIndex = roundIndex;
        WeaponId = weaponId ?? string.Empty;
        WasHeadshot = wasHeadshot;
    }
}

