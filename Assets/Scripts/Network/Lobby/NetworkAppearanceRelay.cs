using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkAppearanceRelay : MonoBehaviour
{
    private const int AvatarChunksPerFrame = 8;

    private sealed class AvatarOutgoing
    {
        public NetMessageId Type;
        public byte[] Payload;
        public string TargetParticipantId;
    }

    private sealed class AvatarIncoming
    {
        public uint TotalLength;
        public byte[] Data;
    }

    private readonly Queue<AvatarOutgoing> _avatarOutgoing = new Queue<AvatarOutgoing>();
    private readonly Dictionary<string, AvatarIncoming> _avatarIncoming =
        new Dictionary<string, AvatarIncoming>(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _hostAvatarBytes =
        new Dictionary<string, byte[]>(StringComparer.Ordinal);
    private NetworkMgr _manager;
    private float _nextReport;
    private string _avatarSignature = string.Empty;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager != null)
        {
            _manager.ClientPacketReceived += HandlePacket;
            _manager.HostPacketReceived += HandleHostPacket;
            _manager.StateChanged += HandleStateChanged;
            _manager.ParticipantJoined += HandleParticipantJoined;
            _manager.ParticipantRemoved += HandleParticipantRemoved;
        }
    }

    private void OnDisable()
    {
        if (_manager != null)
        {
            _manager.ClientPacketReceived -= HandlePacket;
            _manager.HostPacketReceived -= HandleHostPacket;
            _manager.StateChanged -= HandleStateChanged;
            _manager.ParticipantJoined -= HandleParticipantJoined;
            _manager.ParticipantRemoved -= HandleParticipantRemoved;
            _manager = null;
        }
        _avatarOutgoing.Clear();
        _avatarIncoming.Clear();
        _hostAvatarBytes.Clear();
    }

    private void Update()
    {
        FlushAvatarOutgoing();
        if (_manager == null || _manager.Role == NetworkRole.Offline ||
            !_manager.IsInRoomLobby ||
            Time.unscaledTime < _nextReport)
        {
            return;
        }
        _nextReport = Time.unscaledTime + NetConstants.AppearanceReportInterval;
        NetworkAppearanceSync.TryReportDisplayName();
        NetworkAppearanceSync.TryReportDetail();
        QueueLocalAvatar();
    }

    private void FlushAvatarOutgoing()
    {
        int budget = AvatarChunksPerFrame;
        while (budget-- > 0 && _avatarOutgoing.Count > 0)
        {
            AvatarOutgoing item = _avatarOutgoing.Dequeue();
            if (_manager == null || _manager.Role == NetworkRole.Offline)
            {
                _avatarOutgoing.Clear();
                return;
            }
            if (!string.IsNullOrEmpty(item.TargetParticipantId))
            {
                _manager.SendToParticipantId(item.TargetParticipantId, item.Type, item.Payload);
            }
            else if (_manager.IsHost)
            {
                _manager.BroadcastToParticipants(item.Type, item.Payload);
            }
            else
            {
                _manager.SendToHost(item.Type, item.Payload);
            }
        }
    }

    private void QueueLocalAvatar()
    {
        if (_manager == null || _manager.Role == NetworkRole.Offline || !_manager.IsInRoomLobby)
        {
            return;
        }
        AccountDataService account = AccountDataService.Current;
        string avatarId = account != null ? account.AvatarId : string.Empty;
        if (!PlayerAvatarLocalImage.IsImportedAvatar(avatarId))
        {
            _avatarSignature = string.Empty;
            return;
        }
        byte[] data = PlayerAvatarLocalImage.ReadImportedAvatarBytes(account.AccountId);
        if (data == null || data.Length <= 0)
        {
            return;
        }
        string signature = ComputeSignature(data);
        if (string.Equals(signature, _avatarSignature, StringComparison.Ordinal))
        {
            return;
        }
        _avatarSignature = signature;
        string participantId = _manager.LocalParticipantId;
        if (_manager.IsHost)
        {
            _hostAvatarBytes[participantId] = data;
        }
        EnqueueAvatar(participantId, data, string.Empty);
    }

    private void EnqueueAvatar(string participantId, byte[] data, string targetParticipantId)
    {
        if (string.IsNullOrEmpty(participantId) || data == null || data.Length <= 0)
        {
            return;
        }
        int chunkSize = NetConstants.MaxAvatarChunkSize;
        uint total = (uint)data.Length;
        uint offset = 0;
        while (offset < total)
        {
            int count = (int)Math.Min(chunkSize, total - offset);
            _avatarOutgoing.Enqueue(new AvatarOutgoing
            {
                Type = NetMessageId.AvatarImageChunk,
                Payload = NetProtocol.EncodeAvatarImageChunk(participantId, offset,
                    total, data, (int)offset, count),
                TargetParticipantId = targetParticipantId
            });
            offset += (uint)count;
        }
        _avatarOutgoing.Enqueue(new AvatarOutgoing
        {
            Type = NetMessageId.AvatarImageComplete,
            Payload = NetProtocol.EncodeAvatarImageComplete(participantId),
            TargetParticipantId = targetParticipantId
        });
    }

    private void HandleHostPacket(NetworkParticipant participant, NetPacket packet)
    {
        if (_manager == null || !_manager.IsHost || participant == null || packet == null)
        {
            return;
        }
        string participantId = participant.ParticipantId;
        if (string.IsNullOrEmpty(participantId))
        {
            return;
        }
        if (packet.Type == NetMessageId.AvatarImageChunk)
        {
            if (!NetProtocol.TryDecodeAvatarImageChunk(packet.Payload, 0,
                packet.Payload.Length, out string ignored, out uint offset,
                out uint totalLength, out byte[] chunk))
            {
                return;
            }
            if (!ApplyIncomingChunk(participantId, offset, totalLength, chunk))
            {
                return;
            }
            _manager.BroadcastToParticipants(NetMessageId.AvatarImageChunk,
                NetProtocol.EncodeAvatarImageChunk(participantId, offset,
                    totalLength, chunk, 0, chunk.Length));
            return;
        }
        if (packet.Type == NetMessageId.AvatarImageComplete)
        {
            if (!NetProtocol.TryDecodeAvatarImageComplete(packet.Payload, 0,
                packet.Payload.Length, out string completedParticipantId))
            {
                return;
            }
            if (!string.Equals(completedParticipantId, participantId, StringComparison.Ordinal))
            {
                return;
            }
            if (!CompleteIncoming(participantId))
            {
                return;
            }
            _manager.BroadcastToParticipants(NetMessageId.AvatarImageComplete,
                NetProtocol.EncodeAvatarImageComplete(participantId));
        }
    }

    private void HandlePacket(NetPacket packet)
    {
        if (packet == null || _manager == null)
        {
            return;
        }
        if (packet.Type == NetMessageId.AppearanceDetail)
        {
            if (!NetProtocol.TryDecodeAppearanceDetail(packet.Payload, 0,
                packet.Payload.Length, out NetAppearanceDetailMessage detail))
            {
                return;
            }
            ApplyLocal(detail);
            return;
        }
        if (packet.Type == NetMessageId.AvatarImageChunk)
        {
            if (!NetProtocol.TryDecodeAvatarImageChunk(packet.Payload, 0,
                packet.Payload.Length, out string participantId, out uint offset,
                out uint totalLength, out byte[] chunk))
            {
                return;
            }
            if (IsLocalParticipant(participantId))
            {
                return;
            }
            ApplyIncomingChunk(participantId, offset, totalLength, chunk);
            return;
        }
        if (packet.Type == NetMessageId.AvatarImageComplete)
        {
            if (!NetProtocol.TryDecodeAvatarImageComplete(packet.Payload, 0,
                packet.Payload.Length, out string participantId))
            {
                return;
            }
            if (IsLocalParticipant(participantId))
            {
                return;
            }
            CompleteIncoming(participantId);
        }
    }

    private bool IsLocalParticipant(string participantId)
    {
        return _manager != null && string.Equals(participantId,
            _manager.LocalParticipantId, StringComparison.Ordinal);
    }

    private bool ApplyIncomingChunk(string participantId, uint offset,
        uint totalLength, byte[] chunk)
    {
        if (string.IsNullOrEmpty(participantId) || chunk == null ||
            totalLength == 0 || totalLength > NetConstants.MaxAvatarImageBytes ||
            offset + (uint)chunk.Length > totalLength)
        {
            return false;
        }
        if (!_avatarIncoming.TryGetValue(participantId, out AvatarIncoming incoming) ||
            incoming.TotalLength != totalLength)
        {
            incoming = new AvatarIncoming
            {
                TotalLength = totalLength,
                Data = new byte[totalLength]
            };
            _avatarIncoming[participantId] = incoming;
        }
        if (chunk.Length > 0)
        {
            Buffer.BlockCopy(chunk, 0, incoming.Data, (int)offset, chunk.Length);
        }
        return true;
    }

    private bool CompleteIncoming(string participantId)
    {
        if (string.IsNullOrEmpty(participantId) ||
            !_avatarIncoming.TryGetValue(participantId, out AvatarIncoming incoming))
        {
            return false;
        }
        _avatarIncoming.Remove(participantId);
        byte[] data = incoming.Data;
        if (data == null || data.Length == 0)
        {
            return false;
        }
        if (_manager != null && _manager.IsHost)
        {
            _hostAvatarBytes[participantId] = data;
        }
        PlayerAvatarLocalImage.SetRemoteImportedAvatar(participantId, data);
        return true;
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current == NetworkState.Hosting || current == NetworkState.Offline ||
            current == NetworkState.Disconnected || current == NetworkState.SelectingMode ||
            current == NetworkState.BrowsingRooms)
        {
            NetworkAppearanceStore.Clear();
            PlayerAvatarLocalImage.ClearRemoteImportedAvatars();
            _avatarOutgoing.Clear();
            _avatarIncoming.Clear();
            _hostAvatarBytes.Clear();
            _avatarSignature = string.Empty;
        }
        if (current == NetworkState.Hosting || current == NetworkState.Lobby ||
            current == NetworkState.Offline || current == NetworkState.Disconnected)
        {
            NetworkAppearanceSync.Reset();
        }
    }

    private void HandleParticipantJoined(NetworkParticipant participant)
    {
        if (_manager == null || !_manager.IsHost || participant == null ||
            string.IsNullOrWhiteSpace(participant.ParticipantId))
        {
            return;
        }
        foreach (KeyValuePair<string, NetAppearanceDetailMessage> pair in NetworkAppearanceStore.Entries)
        {
            NetAppearanceDetailMessage detail = pair.Value;
            if (detail == null || string.Equals(detail.ParticipantId,
                participant.ParticipantId, StringComparison.Ordinal))
            {
                continue;
            }
            _manager.SendToParticipantId(participant.ParticipantId,
                NetMessageId.AppearanceDetail, NetProtocol.EncodeAppearanceDetail(detail));
        }
        foreach (KeyValuePair<string, byte[]> pair in _hostAvatarBytes)
        {
            EnqueueAvatar(pair.Key, pair.Value, participant.ParticipantId);
        }
    }

    private void HandleParticipantRemoved(NetworkParticipant participant, NetDisconnectReason reason)
    {
        if (participant == null || string.IsNullOrEmpty(participant.ParticipantId))
        {
            return;
        }
        string participantId = participant.ParticipantId;
        _avatarIncoming.Remove(participantId);
        _hostAvatarBytes.Remove(participantId);
        PlayerAvatarLocalImage.RemoveRemoteImportedAvatar(participantId);
    }

    public static void ApplyLocal(NetAppearanceDetailMessage detail)
    {
        if (detail == null)
        {
            return;
        }
        NetworkAppearanceStore.Set(detail);
        NetworkRoomSync sync = FindFirstObjectByType<NetworkRoomSync>();
        if (sync)
        {
            sync.ApplyAppearanceDetail(detail);
        }
    }

    private static string ComputeSignature(byte[] data)
    {
        unchecked
        {
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < data.Length; i++)
            {
                hash ^= data[i];
                hash *= 1099511628211UL;
            }
            return data.Length.ToString() + ":" + hash.ToString("X16");
        }
    }
}
