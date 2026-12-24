using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(RoomSessionCtrl))]
public sealed class NetworkRoomSync : MonoBehaviour
{
    private RoomSessionCtrl _session;
    private NetworkMgr _manager;

    private void Awake()
    {
        _session = GetComponent<RoomSessionCtrl>();
    }

    private void OnEnable()
    {
        if (_session == null)
        {
            _session = GetComponent<RoomSessionCtrl>();
        }
        if (_session == null)
        {
            return;
        }

        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        _manager.StateChanged += HandleStateChanged;
        _manager.RosterChanged += HandleRosterChanged;
        _manager.Disconnected += HandleDisconnected;
        SyncNow();
    }

    private void OnDisable()
    {
        if (_manager == null)
        {
            return;
        }
        _manager.StateChanged -= HandleStateChanged;
        _manager.RosterChanged -= HandleRosterChanged;
        _manager.Disconnected -= HandleDisconnected;
        _manager = null;
    }

    public void SyncNow()
    {
        if (_session == null || _manager == null)
        {
            return;
        }
        if (_manager.Role == NetworkRole.Offline)
        {
            _session.ReturnToOfflineAuthority();
            return;
        }

        SyncLocalIdentity();
        _session.ApplyExternalSnapshot(
            BuildParticipants(_manager.Roster, _manager.LocalParticipantId),
            _manager.HostParticipantId,
            _manager.LocalParticipantId);
    }

    private void SyncLocalIdentity()
    {
        if (_manager.Role == NetworkRole.Offline ||
            string.IsNullOrWhiteSpace(_manager.LocalParticipantId))
        {
            return;
        }
        if (RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity local))
        {
            local.SetParticipantId(_manager.LocalParticipantId);
        }
    }

    public static List<RoomParticipantState> BuildParticipants(
        IReadOnlyList<NetParticipantEntry> roster,
        string localParticipantId)
    {
        List<RoomParticipantState> participants = new List<RoomParticipantState>();
        if (roster == null)
        {
            return participants;
        }

        string localId = localParticipantId ?? string.Empty;
        for (int i = 0; i < roster.Count; i++)
        {
            NetParticipantEntry entry = roster[i];
            if (entry == null)
            {
                continue;
            }

            string participantId = entry.ParticipantId ?? string.Empty;
            if (participantId.Length == 0)
            {
                continue;
            }

            bool isLocal = localId.Length > 0 &&
                string.Equals(participantId, localId, StringComparison.Ordinal);
            participants.Add(new RoomParticipantState(
                participantId,
                entry.DisplayName,
                isLocal,
                null,
                entry.ModelId ?? string.Empty,
                null,
                null));
        }
        return participants;
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        SyncNow();
    }

    private void HandleRosterChanged()
    {
        SyncNow();
    }

    private void HandleDisconnected(NetDisconnectReason reason)
    {
        SyncNow();
    }
}
