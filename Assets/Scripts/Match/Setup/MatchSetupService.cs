using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class MatchSetupService
{
    private static readonly string[] ModelIds =
    {
        "character.anbi",
        "character.ellen",
        "character.zhuyuan",
        "character.belle"
    };

    private readonly RoomSessionCtrl _session;
    private readonly System.Random _random = new System.Random();
    private int _nextAiId = 1;

    public MatchSetupDraft Draft { get; private set; }
    public event Action Changed;

    public MatchSetupService(RoomSessionCtrl session)
    {
        _session = session;
        Draft = new MatchSetupDraft();
    }

    public bool Begin(ModeDefinitionSO mode)
    {
        if (!CanMutate() || !mode)
        {
            return false;
        }

        Draft = new MatchSetupDraft { Mode = mode };
        Draft.AllowThirdPerson = new ModeConfigRegistry(mode)
            .GetBool("camera.allowThirdPerson", true);
        List<RoomParticipantState> humans = new List<RoomParticipantState>();
        IReadOnlyList<RoomParticipantState> participants = _session.Participants;
        for (int i = 0; i < participants.Count; i++)
        {
            humans.Add(participants[i]);
        }
        Shuffle(humans);
        int teamCount = mode.Kind == ModeKind.Solo ? humans.Count : Mathf.Max(1, mode.TeamCount);
        for (int i = 0; i < humans.Count; i++)
        {
            RoomParticipantState participant = humans[i];
            Draft.MutableSlots.Add(new MatchSetupDraft.Slot
            {
                ParticipantId = participant.ParticipantId,
                DisplayName = participant.DisplayName,
                Team = mode.Kind == ModeKind.Solo ? i : i % teamCount,
                IsAI = false,
                IsLocalPlayer = participant.IsLocalPlayer,
                ModelId = participant.ModelId,
                AvatarId = participant.AvatarId,
                Difficulty = AIDifficulty.Normal,
                Loadout = participant.Loadout
            });
        }
        Changed?.Invoke();
        return true;
    }

    public bool SelectMap(MapDefinitionSO map)
    {
        if (!CanMutate() || !Draft.Mode || !map || !map.SupportsMode(Draft.Mode.Kind) ||
            !map.IsLobbySelectable)
        {
            return false;
        }
        Draft.Map = map;
        Changed?.Invoke();
        return true;
    }

    public bool JoinTeam(string participantId, int team)
    {
        if (!CanMutate() || !Draft.Mode || Draft.Mode.Kind == ModeKind.Solo ||
            team < 0 || team >= Draft.Mode.TeamCount || TeamCount(team) >= Draft.Mode.TeamSize)
        {
            return false;
        }
        MatchSetupDraft.Slot slot = Draft.Find(participantId);
        if (slot == null || slot.IsAI)
        {
            return false;
        }
        if (slot.Team != team && LeavesTeamEmpty(slot.Team))
        {
            return false;
        }
        slot.Team = team;
        Changed?.Invoke();
        return true;
    }

    public MatchSetupDraft.Slot AddAI(
        int team,
        AICharacterModel model,
        AIDifficulty difficulty)
    {
        if (!CanMutate() || !Draft.Mode || !HasCapacity(team))
        {
            return null;
        }
        int unique = _nextAiId++;
        string modelId = ResolveModelId(model, unique);
        MatchSetupDraft.Slot slot = new MatchSetupDraft.Slot
        {
            ParticipantId = "ai." + unique.ToString("D3"),
            DisplayName = "AI玩家" + unique,
            Team = Draft.Mode.Kind == ModeKind.Solo
                ? NextSoloTeam()
                : team,
            IsAI = true,
            IsLocalPlayer = false,
            ModelId = modelId,
            Difficulty = difficulty
        };
        Draft.MutableSlots.Add(slot);
        Changed?.Invoke();
        return slot;
    }

    public int FillAI(AICharacterModel model, AIDifficulty difficulty)
    {
        if (!CanMutate() || !Draft.Mode)
        {
            return 0;
        }
        int added = 0;
        if (Draft.Mode.Kind == ModeKind.Solo)
        {
            while (Draft.MutableSlots.Count < Draft.Mode.TeamCount * Draft.Mode.TeamSize)
            {
                if (AddAI(0, model, difficulty) == null)
                {
                    break;
                }
                added++;
            }
            return added;
        }
        for (int team = 0; team < Draft.Mode.TeamCount; team++)
        {
            while (TeamCount(team) < Draft.Mode.TeamSize)
            {
                if (AddAI(team, model, difficulty) == null)
                {
                    break;
                }
                added++;
            }
        }
        return added;
    }

    public bool RemoveAI(string participantId)
    {
        if (!CanMutate())
        {
            return false;
        }
        MatchSetupDraft.Slot slot = Draft.Find(participantId);
        if (slot == null || !slot.IsAI)
        {
            return false;
        }
        if (LeavesTeamEmpty(slot.Team))
        {
            return false;
        }
        Draft.MutableSlots.Remove(slot);
        NormalizeSoloTeams();
        Changed?.Invoke();
        return true;
    }

    public void RemoveAllAI()
    {
        if (!CanMutate() || !Draft.Mode)
        {
            return;
        }
        if (Draft.Mode.Kind != ModeKind.Solo && Draft.Mode.TeamCount > 1)
        {
            for (int team = 0; team < Draft.Mode.TeamCount; team++)
            {
                int total = TeamCount(team);
                if (total <= 0)
                {
                    continue;
                }
                int aiCount = TeamAICount(team);
                if (total - aiCount <= 0)
                {
                    return;
                }
            }
        }
        Draft.MutableSlots.RemoveAll(slot => slot.IsAI);
        NormalizeSoloTeams();
        Changed?.Invoke();
    }

    public bool SwapWithLocalPlayer(string participantId)
    {
        MatchSetupDraft.Slot localPlayer = FindLocalPlayer();
        if (localPlayer == null)
        {
            return false;
        }
        return SwapParticipants(localPlayer.ParticipantId, participantId);
    }

    public bool SwapParticipants(string firstId, string secondId)
    {
        if (!CanMutate() || !Draft.Mode)
        {
            return false;
        }
        MatchSetupDraft.Slot first = Draft.Find(firstId);
        MatchSetupDraft.Slot second = Draft.Find(secondId);
        if (first == null || second == null || first == second)
        {
            return false;
        }
        int firstIndex = Draft.MutableSlots.IndexOf(first);
        int secondIndex = Draft.MutableSlots.IndexOf(second);
        int firstTeam = first.Team;
        first.Team = second.Team;
        second.Team = firstTeam;
        Draft.MutableSlots[firstIndex] = second;
        Draft.MutableSlots[secondIndex] = first;
        Changed?.Invoke();
        return true;
    }

    public bool MoveToTeam(string participantId, int team)
    {
        if (!CanMutate() || !Draft.Mode || Draft.Mode.Kind == ModeKind.Solo ||
            team < 0 || team >= Draft.Mode.TeamCount)
        {
            return false;
        }
        MatchSetupDraft.Slot slot = Draft.Find(participantId);
        if (slot == null)
        {
            return false;
        }
        if (slot.Team != team && TeamCount(team) >= Draft.Mode.TeamSize)
        {
            return false;
        }
        if (slot.Team != team && LeavesTeamEmpty(slot.Team))
        {
            return false;
        }
        slot.Team = team;
        Draft.MutableSlots.Remove(slot);
        Draft.MutableSlots.Add(slot);
        Changed?.Invoke();
        return true;
    }

    public MatchConfig BuildConfig()
    {
        if (!CanMutate() || !Draft.Mode || !Draft.Map || Draft.MutableSlots.Count == 0)
        {
            return null;
        }
        if (Draft.Mode.Kind != ModeKind.Solo && Draft.Mode.TeamCount > 1)
        {
            for (int team = 0; team < Draft.Mode.TeamCount; team++)
            {
                if (TeamCount(team) <= 0)
                {
                    return null;
                }
            }
        }
        List<MatchSlotConfig> slots = new List<MatchSlotConfig>();
        for (int i = 0; i < Draft.MutableSlots.Count; i++)
        {
            MatchSetupDraft.Slot source = Draft.MutableSlots[i];
            MatchSlotConfig slot = new MatchSlotConfig(
                i,
                Draft.Mode.Kind == ModeKind.Solo ? i : source.Team,
                source.IsLocalPlayer && LocalPlayerNameService.HasName
                    ? LocalPlayerNameService.CurrentName : source.DisplayName,
                source.IsAI,
                source.IsLocalPlayer,
                source.ModelId,
                source.Difficulty,
                source.ParticipantId,
                source.Loadout);
            string avatarId = source.IsLocalPlayer && !source.IsAI
                ? AccountDataService.Current.AvatarId : source.AvatarId;
            if (!string.IsNullOrWhiteSpace(avatarId))
                slot.SetAvatarId(avatarId);
            slots.Add(slot);
        }
        MatchConfig config = new MatchConfig(Draft.Mode, slots, Draft.Map);
        config.Registry.Set("camera.allowThirdPerson", Draft.AllowThirdPerson);
        return config;
    }

    public void SetAllowThirdPerson(bool allowed)
    {
        if (!CanMutate() || Draft == null || Draft.AllowThirdPerson == allowed)
        {
            return;
        }
        Draft.AllowThirdPerson = allowed;
        Changed?.Invoke();
    }

    public bool MatchesCurrentHumanRoster()
    {
        if (_session == null)
        {
            return false;
        }
        int humanSlots = 0;
        for (int i = 0; i < Draft.MutableSlots.Count; i++)
        {
            if (!Draft.MutableSlots[i].IsAI)
            {
                humanSlots++;
            }
        }
        if (humanSlots != _session.Participants.Count)
        {
            return false;
        }
        for (int i = 0; i < _session.Participants.Count; i++)
        {
            if (Draft.Find(_session.Participants[i].ParticipantId) == null)
            {
                return false;
            }
        }
        return true;
    }

    public bool CanEdit
    {
        get { return CanMutate(); }
    }

    private bool CanMutate()
    {
        return _session && _session.IsLocalHost;
    }

    private bool HasCapacity(int team)
    {
        if (Draft.Mode.Kind == ModeKind.Solo)
        {
            return Draft.MutableSlots.Count < Draft.Mode.TeamCount * Draft.Mode.TeamSize;
        }
        return team >= 0 && team < Draft.Mode.TeamCount &&
            TeamCount(team) < Draft.Mode.TeamSize;
    }

    private int TeamCount(int team)
    {
        int count = 0;
        for (int i = 0; i < Draft.MutableSlots.Count; i++)
        {
            if (Draft.MutableSlots[i].Team == team)
            {
                count++;
            }
        }
        return count;
    }

    private int TeamAICount(int team)
    {
        int count = 0;
        for (int i = 0; i < Draft.MutableSlots.Count; i++)
        {
            if (Draft.MutableSlots[i].Team == team && Draft.MutableSlots[i].IsAI)
            {
                count++;
            }
        }
        return count;
    }

    private bool LeavesTeamEmpty(int team)
    {
        if (!Draft.Mode || Draft.Mode.Kind == ModeKind.Solo ||
            Draft.Mode.TeamCount <= 1)
        {
            return false;
        }
        return TeamCount(team) <= 1;
    }

    private MatchSetupDraft.Slot FindLocalPlayer()
    {
        for (int i = 0; i < Draft.MutableSlots.Count; i++)
        {
            if (Draft.MutableSlots[i].IsLocalPlayer)
            {
                return Draft.MutableSlots[i];
            }
        }
        return null;
    }

    private int NextSoloTeam()
    {
        int next = 0;
        for (int i = 0; i < Draft.MutableSlots.Count; i++)
        {
            next = Mathf.Max(next, Draft.MutableSlots[i].Team + 1);
        }
        return next;
    }

    private void NormalizeSoloTeams()
    {
        if (!Draft.Mode || Draft.Mode.Kind != ModeKind.Solo)
        {
            return;
        }
        for (int i = 0; i < Draft.MutableSlots.Count; i++)
        {
            Draft.MutableSlots[i].Team = i;
        }
    }

    private static string ResolveModelId(AICharacterModel model, int seed)
    {
        if (model == AICharacterModel.Random)
        {
            return ModelIds[Mathf.Abs(seed) % ModelIds.Length];
        }
        int index = Mathf.Clamp((int)model - 1, 0, ModelIds.Length - 1);
        return ModelIds[index];
    }

    private void Shuffle<T>(IList<T> values)
    {
        for (int i = values.Count - 1; i > 0; i--)
        {
            int index = _random.Next(i + 1);
            T value = values[i];
            values[i] = values[index];
            values[index] = value;
        }
    }
}
