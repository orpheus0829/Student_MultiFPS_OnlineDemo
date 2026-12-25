using System;
using System.Collections.Generic;

public sealed class MatchSetupDraft
{
    public sealed class Slot
    {
        public string ParticipantId;
        public string DisplayName;
        public int Team;
        public bool IsAI;
        public bool IsLocalPlayer;
        public string ModelId;
        public string AvatarId;
        public AIDifficulty Difficulty;
        public PlayerLoadoutSnapshot Loadout;
    }

    private readonly List<Slot> _slots = new List<Slot>();

    public ModeDefinitionSO Mode { get; internal set; }
    public MapDefinitionSO Map { get; internal set; }
    public bool AllowThirdPerson { get; internal set; } = true;
    public IReadOnlyList<Slot> Slots { get { return _slots; } }

    internal List<Slot> MutableSlots { get { return _slots; } }

    public Slot Find(string participantId)
    {
        for (int i = 0; i < _slots.Count; i++)
        {
            if (string.Equals(
                _slots[i].ParticipantId,
                participantId,
                StringComparison.Ordinal))
            {
                return _slots[i];
            }
        }
        return null;
    }
}
