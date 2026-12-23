using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RoomSessionCtrl : MonoBehaviour
{
    private readonly List<RoomParticipantState> _participants =
        new List<RoomParticipantState>();
    [Header("离线房间后备")]
    [SerializeField, InspectorName("离线时本地玩家为房主")]
    private bool _localPlayerHostsOfflineRoom = true;

    private string _hostParticipantId = string.Empty;
    private string _localParticipantId = string.Empty;
    private bool _usesExternalSnapshot;

    public IReadOnlyList<RoomParticipantState> Participants { get { return _participants; } }
    public string HostParticipantId { get { return _hostParticipantId; } }
    public string LocalParticipantId { get { return _localParticipantId; } }
    public bool IsLocalHost
    {
        get
        {
            return !string.IsNullOrWhiteSpace(_localParticipantId) &&
                string.Equals(
                    _localParticipantId,
                    _hostParticipantId,
                    StringComparison.Ordinal);
        }
    }

    public event Action RosterChanged;
    public event Action AuthorityChanged;

    private void OnEnable()
    {
        RoomPlayerIdentity.RosterChanged += HandleSceneRosterChanged;
        LocalPlayerNameService.Changed += HandleLocalNameChanged;
        RefreshOfflineRoster();
    }

    private void OnDisable()
    {
        RoomPlayerIdentity.RosterChanged -= HandleSceneRosterChanged;
        LocalPlayerNameService.Changed -= HandleLocalNameChanged;
    }

    public void RefreshOfflineRoster()
    {
        if (_usesExternalSnapshot)
        {
            return;
        }

        RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity localIdentity);
        IReadOnlyList<RoomPlayerIdentity> identities = RoomPlayerIdentity.Active;
        List<RoomParticipantState> refreshed = new List<RoomParticipantState>();
        HashSet<string> participantIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < identities.Count; i++)
        {
            RoomPlayerIdentity identity = identities[i];
            if (!identity)
            {
                continue;
            }

            string participantId = identity.ParticipantId;
            if (string.IsNullOrWhiteSpace(participantId) ||
                !participantIds.Add(participantId))
            {
                continue;
            }

            string displayName = identity.PlayerInfo
                ? identity.PlayerInfo.PlayerName
                : identity.name;
            refreshed.Add(new RoomParticipantState(
                participantId,
                displayName,
                identity == localIdentity,
                identity,
                ResolveModelId(identity),
                identity == localIdentity
                    ? PlayerLoadoutProfileService.Instance.CreateSnapshot()
                    : PlayerLoadoutProfile.CreateDefault().CreateSnapshot(),
                ResolveAccessories(identity, identity == localIdentity)));
        }

        string previousHost = _hostParticipantId;
        string previousLocal = _localParticipantId;
        _localParticipantId = FindLocalId(refreshed);
        if (_localPlayerHostsOfflineRoom || string.IsNullOrWhiteSpace(_hostParticipantId))
        {
            _hostParticipantId = _localParticipantId;
        }

        bool rosterChanged = !HasSameRoster(_participants, refreshed);
        _participants.Clear();
        _participants.AddRange(refreshed);
        if (rosterChanged)
        {
            RosterChanged?.Invoke();
        }
        if (!string.Equals(previousHost, _hostParticipantId, StringComparison.Ordinal) ||
            !string.Equals(previousLocal, _localParticipantId, StringComparison.Ordinal))
        {
            AuthorityChanged?.Invoke();
        }
    }

    public void ApplyExternalSnapshot(
        IEnumerable<RoomParticipantState> participants,
        string hostParticipantId,
        string localParticipantId)
    {
        string previousHost = _hostParticipantId;
        string previousLocal = _localParticipantId;
        _usesExternalSnapshot = true;
        _participants.Clear();
        if (participants != null)
        {
            _participants.AddRange(participants);
        }
        _hostParticipantId = hostParticipantId ?? string.Empty;
        _localParticipantId = localParticipantId ?? string.Empty;
        RosterChanged?.Invoke();
        if (!string.Equals(previousHost, _hostParticipantId, StringComparison.Ordinal) ||
            !string.Equals(previousLocal, _localParticipantId, StringComparison.Ordinal))
        {
            AuthorityChanged?.Invoke();
        }
    }

    public void ReturnToOfflineAuthority()
    {
        _usesExternalSnapshot = false;
        _hostParticipantId = string.Empty;
        _localParticipantId = string.Empty;
        RefreshOfflineRoster();
    }

    public RoomParticipantState FindParticipant(RoomPlayerIdentity identity)
    {
        for (int i = 0; i < _participants.Count; i++)
        {
            if (_participants[i].Identity == identity)
            {
                return _participants[i];
            }
        }
        return null;
    }

    public RoomParticipantState FindParticipant(string participantId)
    {
        if (string.IsNullOrWhiteSpace(participantId))
        {
            return null;
        }
        for (int i = 0; i < _participants.Count; i++)
        {
            if (string.Equals(_participants[i].ParticipantId, participantId, StringComparison.Ordinal))
            {
                return _participants[i];
            }
        }
        return null;
    }

    private void HandleSceneRosterChanged()
    {
        RefreshOfflineRoster();
    }

    private void HandleLocalNameChanged(string playerName)
    {
        RefreshOfflineRoster();
    }

    private static string FindLocalId(IReadOnlyList<RoomParticipantState> participants)
    {
        for (int i = 0; i < participants.Count; i++)
        {
            if (participants[i].IsLocalPlayer)
            {
                return participants[i].ParticipantId;
            }
        }
        return string.Empty;
    }

    private static bool HasSameRoster(
        IReadOnlyList<RoomParticipantState> current,
        IReadOnlyList<RoomParticipantState> refreshed)
    {
        if (current.Count != refreshed.Count)
        {
            return false;
        }
        for (int i = 0; i < current.Count; i++)
        {
            RoomParticipantState left = current[i];
            RoomParticipantState right = refreshed[i];
            if (!string.Equals(left.ParticipantId, right.ParticipantId, StringComparison.Ordinal) ||
                !string.Equals(left.DisplayName, right.DisplayName, StringComparison.Ordinal) ||
                !string.Equals(left.ModelId, right.ModelId, StringComparison.Ordinal) ||
                !string.Equals(JsonUtility.ToJson(left.Accessories), JsonUtility.ToJson(right.Accessories), StringComparison.Ordinal) ||
                left.IsLocalPlayer != right.IsLocalPlayer)
            {
                return false;
            }
        }
        return true;
    }

    private static string ResolveModelId(RoomPlayerIdentity identity)
    {
        if (!identity)
        {
            return string.Empty;
        }

        if (identity.TryGetComponent(out LobbyCharacterModelCtrl lobby) &&
            !string.IsNullOrWhiteSpace(lobby.CurrentModelId))
        {
            return lobby.CurrentModelId;
        }
        if (identity.TryGetComponent(out PlayerCharacterModelCtrl combat) &&
            !string.IsNullOrWhiteSpace(combat.CurrentModelId))
        {
            return combat.CurrentModelId;
        }
        return string.Empty;
    }

    private static AccountAccessoryData ResolveAccessories(RoomPlayerIdentity identity, bool isLocalPlayer)
    {
        if (isLocalPlayer)
        {
            return AccountDataService.Current.Accessories;
        }
        if (identity && identity.TryGetComponent(out WeaponAccessoryCtrl accessories))
        {
            return accessories.CaptureEquipment();
        }
        return new AccountAccessoryData();
    }
}
