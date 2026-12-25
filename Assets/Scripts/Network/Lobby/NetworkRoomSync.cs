using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(RoomSessionCtrl))]
public sealed class NetworkRoomSync : MonoBehaviour
{
    private readonly Dictionary<string, NetAppearanceDetailMessage> _details =
        new Dictionary<string, NetAppearanceDetailMessage>(StringComparer.Ordinal);
    private RoomSessionCtrl _session;
    private NetworkMgr _manager;
    private LobbyAvatarSpawner _spawner;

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
        _spawner = _manager.GetComponent<LobbyAvatarSpawner>();
        if (_spawner)
        {
            _spawner.AvatarSpawned += HandleAvatarSpawned;
        }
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
        if (_spawner)
        {
            _spawner.AvatarSpawned -= HandleAvatarSpawned;
        }
        _spawner = null;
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
            _details.Clear();
            return;
        }

        SyncLocalIdentity();
        _session.ApplyExternalSnapshot(
            BuildParticipants(_manager.Roster, _manager.LocalParticipantId, _details),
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
        return BuildParticipants(roster, localParticipantId, null);
    }

    public static List<RoomParticipantState> BuildParticipants(
        IReadOnlyList<NetParticipantEntry> roster,
        string localParticipantId,
        IReadOnlyDictionary<string, NetAppearanceDetailMessage> details)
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

            NetAppearanceDetailMessage detail = null;
            if (details != null)
            {
                details.TryGetValue(participantId, out detail);
            }
            bool isLocal = localId.Length > 0 &&
                string.Equals(participantId, localId, StringComparison.Ordinal);
            participants.Add(new RoomParticipantState(
                participantId,
                entry.DisplayName,
                isLocal,
                null,
                entry.ModelId ?? string.Empty,
                TryDeserialize<PlayerLoadoutSnapshot>(detail != null
                    ? detail.LoadoutJson : string.Empty),
                TryDeserialize<AccountAccessoryData>(detail != null
                    ? detail.AccessoriesJson : string.Empty),
                entry.AvatarId));
        }
        return participants;
    }

    private static T TryDeserialize<T>(string json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }
        try
        {
            return JsonUtility.FromJson<T>(json);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("联机外观快照解析失败：" + exception.Message);
            return null;
        }
    }

    public void ApplyAppearanceDetail(NetAppearanceDetailMessage detail)
    {
        if (detail == null || string.IsNullOrWhiteSpace(detail.ParticipantId))
        {
            return;
        }
        _details[detail.ParticipantId] = detail;
        SyncNow();
        ApplyToAvatar(detail.ParticipantId);
    }

    private void ApplyToAvatar(string participantId)
    {
        if (!_details.TryGetValue(participantId,
            out NetAppearanceDetailMessage detail))
        {
            return;
        }
        if (!_spawner)
        {
            _spawner = _manager ? _manager.GetComponent<LobbyAvatarSpawner>() : null;
        }
        if (!_spawner ||
            !_spawner.TryGetAvatar(participantId, out GameObject avatar) || !avatar)
        {
            return;
        }
        if (!string.IsNullOrWhiteSpace(detail.AccessoriesJson) &&
            avatar.TryGetComponent(out WeaponAccessoryCtrl accessories))
        {
            AccountAccessoryData data =
                TryDeserialize<AccountAccessoryData>(detail.AccessoriesJson);
            if (data != null)
            {
                accessories.ApplyEquipmentSnapshot(data);
            }
        }
        if (avatar.TryGetComponent(out PlayerGloveSkinCtrl gloves))
        {
            gloves.ApplySkinSnapshot(detail.GloveSkinResourceId ?? string.Empty);
        }
        if (!string.IsNullOrWhiteSpace(detail.ModelId) &&
            avatar.TryGetComponent(out LobbyCharacterModelCtrl model))
        {
            _ = model.SwitchModelAsync(detail.ModelId);
        }
    }

    private void HandleAvatarSpawned(string participantId, GameObject avatar)
    {
        ApplyToAvatar(participantId);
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
