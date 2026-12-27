using System;
using System.Collections.Generic;
using System.Net;
using UnityEngine;

public sealed class NetworkRoomHost : IDisposable
{
    private static readonly string[] AllowedModelIds =
    {
        "character.anbi",
        "character.ellen",
        "character.zhuyuan",
        "character.belle"
    };

    private readonly TcpUdpTransport _transport = new TcpUdpTransport();
    private readonly List<NetworkParticipant> _participants = new List<NetworkParticipant>();
    private readonly Dictionary<int, NetConnection> _pendingConnections = new Dictionary<int, NetConnection>();
    private readonly Dictionary<int, NetworkParticipant> _participantsByConnection = new Dictionary<int, NetworkParticipant>();
    private readonly List<int> _staleConnectionIds = new List<int>();
    private readonly List<NetworkParticipant> _removedParticipants = new List<NetworkParticipant>();
    private readonly string _hostParticipantId = "host";
    private readonly string _hostDisplayName;
    private readonly string _hostModelId;
    private readonly string _hostAvatarId;
    private readonly string _appVersion;
    private string _roomName = string.Empty;
    private ushort _nextKey = 1;
    private int _nextParticipantNumber = 1;
    private bool _started;
    private NetRoomPhase _phase = NetRoomPhase.Lobby;

    public bool IsStarted { get { return _started; } }

    public string HostParticipantId { get { return _hostParticipantId; } }

    public string RoomName { get { return _roomName; } }

    public int Port { get { return NetConstants.DefaultPort; } }

    public IReadOnlyList<NetworkParticipant> Participants { get { return _participants; } }

    public UdpChannel Udp { get { return _transport.Udp; } }

    public NetRoomPhase Phase
    {
        get { return _phase; }
        set { _phase = value; }
    }

    public event Action RosterChanged;
    public event Action<NetworkParticipant> ParticipantJoined;
    public event Action<NetworkParticipant, NetDisconnectReason> ParticipantRemoved;
    public event Action<NetworkParticipant, NetPacket> PacketReceived;
    public event Action<NetworkParticipant, NetUdpPacket> UdpPacketReceived;

    public static bool IsAllowedModelId(string modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return false;
        }
        for (int i = 0; i < AllowedModelIds.Length; i++)
        {
            if (string.Equals(AllowedModelIds[i], modelId, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    public static string ResolveAllowedModelId(string preferred)
    {
        return IsAllowedModelId(preferred) ? preferred : AllowedModelIds[0];
    }

    public NetworkRoomHost(string hostDisplayName, string hostModelId, string hostAvatarId = "")
    {
        _hostDisplayName = string.IsNullOrWhiteSpace(hostDisplayName) ? "房主" : hostDisplayName.Trim();
        _hostModelId = hostModelId ?? string.Empty;
        _hostAvatarId = hostAvatarId ?? string.Empty;
        _appVersion = Application.version ?? string.Empty;
    }

    public bool Start(string roomName, int port)
    {
        if (_started)
        {
            return true;
        }

        _roomName = string.IsNullOrWhiteSpace(roomName) ? "未命名房间" : roomName.Trim();
        try
        {
            _transport.StartServer(port);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[Net] 主机监听启动失败：" + exception.Message);
            return false;
        }

        _participants.Clear();
        _participants.Add(new NetworkParticipant(
            _hostParticipantId,
            _hostDisplayName,
            _hostModelId,
            true,
            0,
            null,
            _hostAvatarId));
        _nextKey = 1;
        _nextParticipantNumber = 1;
        _phase = NetRoomPhase.Lobby;
        _started = true;
        return true;
    }

    public void Poll(float deltaTime)
    {
        if (!_started)
        {
            return;
        }

        AcceptNewConnections();
        PollPendingConnections();
        PollParticipants();
        PollUdp();
        RemoveDisconnectedParticipants();
    }

    public NetRoomInfoMessage BuildRoomInfo()
    {
        return new NetRoomInfoMessage(
            _roomName,
            _phase,
            (byte)Mathf.Min(byte.MaxValue, _participants.Count),
            (byte)NetConstants.MaxPlayers);
    }

    public void Broadcast(NetMessageId type, byte[] payload)
    {
        for (int i = 0; i < _participants.Count; i++)
        {
            NetworkParticipant participant = _participants[i];
            if (participant.Connection != null && !participant.Connection.IsClosed)
            {
                participant.Connection.Send(type, payload);
            }
        }
    }

    public void SendTo(NetworkParticipant participant, NetMessageId type, byte[] payload)
    {
        if (participant == null || participant.Connection == null || participant.Connection.IsClosed)
        {
            return;
        }
        participant.Connection.Send(type, payload);
    }

    public bool SendUdpTo(NetworkParticipant participant, NetMessageId type, byte[] payload)
    {
        if (participant == null || participant.IsHost || participant.UdpEndPoint == null)
        {
            return false;
        }
        UdpChannel udp = _transport.Udp;
        if (udp == null)
        {
            return false;
        }
        byte[] packet = NetProtocol.BuildUdpPacket(type, participant.Key, 0, payload);
        return udp.Send(packet, participant.UdpEndPoint);
    }

    public void BroadcastUdp(NetMessageId type, byte[] payload)
    {
        UdpChannel udp = _transport.Udp;
        if (udp == null)
        {
            return;
        }
        for (int i = 0; i < _participants.Count; i++)
        {
            NetworkParticipant participant = _participants[i];
            if (participant.IsHost || participant.UdpEndPoint == null)
            {
                continue;
            }
            byte[] packet = NetProtocol.BuildUdpPacket(type, participant.Key, 0, payload);
            udp.Send(packet, participant.UdpEndPoint);
        }
    }

    public void BroadcastRoster()
    {
        byte[] payload = NetProtocol.EncodeRosterUpdate(BuildRosterEntries());
        Broadcast(NetMessageId.RosterUpdate, payload);
        RosterChanged?.Invoke();
    }

    public List<NetParticipantEntry> BuildRosterEntries()
    {
        List<NetParticipantEntry> entries = new List<NetParticipantEntry>(_participants.Count);
        for (int i = 0; i < _participants.Count; i++)
        {
            entries.Add(_participants[i].ToEntry());
        }
        return entries;
    }

    public NetworkParticipant FindParticipant(string participantId)
    {
        for (int i = 0; i < _participants.Count; i++)
        {
            if (string.Equals(_participants[i].ParticipantId, participantId, StringComparison.Ordinal))
            {
                return _participants[i];
            }
        }
        return null;
    }

    public NetworkParticipant FindParticipantByConnection(int connectionId)
    {
        return _participantsByConnection.TryGetValue(connectionId, out NetworkParticipant participant)
            ? participant : null;
    }

    public NetworkParticipant FindParticipantByKey(ushort key)
    {
        if (key == 0)
        {
            return null;
        }
        for (int i = 0; i < _participants.Count; i++)
        {
            if (_participants[i].Key == key)
            {
                return _participants[i];
            }
        }
        return null;
    }

    public bool Kick(string participantId, NetRejectReason reason = NetRejectReason.Kicked)
    {
        NetworkParticipant participant = FindParticipant(participantId);
        if (participant == null || participant.IsHost)
        {
            return false;
        }

        if (participant.Connection != null && !participant.Connection.IsClosed)
        {
            participant.Connection.Send(NetMessageId.Kicked, NetProtocol.EncodeRejected(reason));
            participant.Connection.CloseAfterFlush();
        }
        RemoveParticipant(participant, NetDisconnectReason.Kicked);
        return true;
    }

    public void DismissAll()
    {
        if (!_started)
        {
            return;
        }
        for (int i = 0; i < _participants.Count; i++)
        {
            NetworkParticipant participant = _participants[i];
            if (participant.Connection == null || participant.Connection.IsClosed)
            {
                continue;
            }
            participant.Connection.Send(NetMessageId.Dismiss, Array.Empty<byte>());
            participant.Connection.FlushClose(120);
        }
        ShutdownTransport();
    }

    public void Close()
    {
        if (!_started)
        {
            return;
        }
        ShutdownTransport();
    }

    public void Dispose()
    {
        Close();
    }

    private void ShutdownTransport()
    {
        _started = false;
        foreach (KeyValuePair<int, NetConnection> pair in _pendingConnections)
        {
            if (pair.Value != null)
            {
                pair.Value.Close();
            }
        }
        _pendingConnections.Clear();
        for (int i = 0; i < _participants.Count; i++)
        {
            if (_participants[i].Connection != null)
            {
                _participants[i].Connection.Close();
            }
        }
        _participants.Clear();
        _participantsByConnection.Clear();
        _transport.Shutdown();
    }

    private void AcceptNewConnections()
    {
        while (_transport.TryAcceptConnection(out NetConnection connection))
        {
            if (connection == null || connection.IsClosed)
            {
                continue;
            }
            _pendingConnections[connection.Id] = connection;
        }
    }

    private void PollPendingConnections()
    {
        if (_pendingConnections.Count == 0)
        {
            return;
        }

        long now = NetTime.NowMs;
        _staleConnectionIds.Clear();
        foreach (KeyValuePair<int, NetConnection> pair in _pendingConnections)
        {
            NetConnection connection = pair.Value;
            bool keep = true;
            while (connection.TryReceive(out NetPacket packet))
            {
                keep = HandlePendingPacket(connection, packet);
                if (!keep)
                {
                    break;
                }
            }
            if (!keep || connection.IsClosed)
            {
                _staleConnectionIds.Add(pair.Key);
                continue;
            }
            if (now - connection.LastReceiveMs > (long)(NetConstants.HandshakeTimeout * 1000f))
            {
                connection.Close();
                _staleConnectionIds.Add(pair.Key);
            }
        }
        for (int i = 0; i < _staleConnectionIds.Count; i++)
        {
            _pendingConnections.Remove(_staleConnectionIds[i]);
        }
    }

    private bool HandlePendingPacket(NetConnection connection, NetPacket packet)
    {
        switch (packet.Type)
        {
            case NetMessageId.RoomInfoQuery:
                HandleRoomInfoQuery(connection, packet);
                return false;
            case NetMessageId.Hello:
                HandleHello(connection, packet);
                return false;
            default:
                RejectConnection(connection, NetRejectReason.ProtocolError);
                return false;
        }
    }

    private void HandleRoomInfoQuery(NetConnection connection, NetPacket packet)
    {
        if (!NetProtocol.TryDecodeRoomInfoQuery(packet.Payload, 0, packet.Payload.Length, out ushort version))
        {
            connection.Send(NetMessageId.Rejected, NetProtocol.EncodeRejected(NetRejectReason.ProtocolError));
            connection.CloseAfterFlush();
            return;
        }
        if (version != NetConstants.ProtocolVersion)
        {
            connection.Send(NetMessageId.Rejected, NetProtocol.EncodeRejected(NetRejectReason.VersionMismatch));
            connection.CloseAfterFlush();
            return;
        }

        byte[] payload = NetProtocol.EncodeRoomInfo(BuildRoomInfo());
        connection.Send(NetMessageId.RoomInfo, payload);
        connection.CloseAfterFlush();
    }

    private void HandleHello(NetConnection connection, NetPacket packet)
    {
        if (!NetProtocol.TryDecodeHello(packet.Payload, 0, packet.Payload.Length, out NetHelloMessage hello))
        {
            RejectConnection(connection, NetRejectReason.ProtocolError);
            return;
        }
        if (hello.ProtocolVersion != NetConstants.ProtocolVersion ||
            !string.Equals(hello.AppVersion, _appVersion, StringComparison.Ordinal))
        {
            RejectConnection(connection, NetRejectReason.VersionMismatch);
            return;
        }
        if (_phase != NetRoomPhase.Lobby)
        {
            RejectConnection(connection, NetRejectReason.MatchInProgress);
            return;
        }
        if (_participants.Count >= NetConstants.MaxPlayers)
        {
            RejectConnection(connection, NetRejectReason.RoomFull);
            return;
        }

        string displayName = string.IsNullOrWhiteSpace(hello.PlayerName)
            ? NetConstants.DefaultPlayerNamePrefix
            : NetProtocol.Limit(hello.PlayerName, NetConstants.MaxNameLength);
        string participantId = "p" + _nextParticipantNumber.ToString("00");
        _nextParticipantNumber++;
        ushort key = _nextKey;
        _nextKey++;
        if (_nextKey == 0)
        {
            _nextKey = 1;
        }

        NetworkParticipant participant = new NetworkParticipant(
            participantId,
            displayName,
            hello.ModelId,
            false,
            key,
            connection,
            hello.AvatarId);
        connection.ParticipantId = participantId;
        connection.EnableHeartbeat();
        _participants.Add(participant);
        _participantsByConnection[connection.Id] = participant;

        NetWelcomeMessage welcome = new NetWelcomeMessage(
            participantId,
            _hostParticipantId,
            _roomName,
            _phase,
            key,
            BuildRosterEntries());
        connection.Send(NetMessageId.Welcome, NetProtocol.EncodeWelcome(welcome));
        BroadcastRoster();
        ParticipantJoined?.Invoke(participant);
    }

    private void HandleAppearanceUpdate(NetworkParticipant participant, NetPacket packet)
    {
        if (!NetProtocol.TryDecodeAppearanceUpdate(packet.Payload, 0, packet.Payload.Length, out string modelId))
        {
            return;
        }
        if (!IsAllowedModelId(modelId))
        {
            return;
        }
        if (string.Equals(participant.ModelId, modelId, StringComparison.Ordinal))
        {
            return;
        }
        participant.SetModelId(modelId);
        BroadcastRoster();
    }

    private void HandleAppearanceDetail(NetworkParticipant participant, NetPacket packet)
    {
        if (participant == null || packet == null ||
            !NetProtocol.TryDecodeAppearanceDetail(packet.Payload, 0,
                packet.Payload.Length, out NetAppearanceDetailMessage detail))
        {
            return;
        }
        if (!IsAllowedModelId(detail.ModelId))
        {
            return;
        }
        participant.SetAvatarId(detail.AvatarId);
        NetAppearanceDetailMessage authorized = new NetAppearanceDetailMessage(
            participant.ParticipantId,
            detail.ModelId,
            detail.GloveSkinResourceId,
            detail.AccessoriesJson,
            detail.LoadoutJson,
            detail.AvatarId);
        byte[] payload = NetProtocol.EncodeAppearanceDetail(authorized);
        Broadcast(NetMessageId.AppearanceDetail, payload);
        BroadcastRoster();
        NetworkAppearanceRelay.ApplyLocal(authorized);
    }

    private void HandleDisplayNameUpdate(NetworkParticipant participant, NetPacket packet)
    {
        if (participant == null || packet == null ||
            !NetProtocol.TryDecodeDisplayNameUpdate(packet.Payload, 0,
                packet.Payload.Length, out string displayName))
        {
            return;
        }
        if (string.Equals(participant.DisplayName, displayName, StringComparison.Ordinal))
        {
            return;
        }
        participant.SetDisplayName(displayName);
        BroadcastRoster();
    }

    private void PollUdp()
    {
        UdpChannel udp = _transport.Udp;
        if (udp == null)
        {
            return;
        }
        while (udp.TryReceive(out UdpDatagram datagram))
        {
            if (!NetProtocol.TryParseUdpPacket(datagram.Data, datagram.Length, out NetUdpPacket packet))
            {
                continue;
            }
            if (packet.Type == NetMessageId.UdpBind)
            {
                HandleUdpBind(datagram.Sender, packet);
                continue;
            }
            NetworkParticipant participant = FindParticipantByKey(packet.ParticipantKey);
            if (participant == null || participant.IsHost || participant.UdpEndPoint == null)
            {
                continue;
            }
            if (!participant.UdpEndPoint.Equals(datagram.Sender))
            {
                continue;
            }
            UdpPacketReceived?.Invoke(participant, packet);
        }
    }

    private void HandleUdpBind(IPEndPoint sender, NetUdpPacket packet)
    {
        if (!NetProtocol.TryDecodeUdpBind(packet.Payload, 0, packet.Payload.Length,
                out ushort key, out string participantId))
        {
            return;
        }
        if (key != packet.ParticipantKey)
        {
            return;
        }
        NetworkParticipant participant = FindParticipantByKey(key);
        if (participant == null || participant.IsHost ||
            !string.Equals(participant.ParticipantId, participantId, StringComparison.Ordinal))
        {
            return;
        }
        participant.UdpEndPoint = sender;
        UdpChannel udp = _transport.Udp;
        if (udp == null)
        {
            return;
        }
        byte[] ack = NetProtocol.BuildUdpPacket(
            NetMessageId.UdpBindAck, key, 0, NetProtocol.EncodeUdpBindAck(key));
        udp.Send(ack, sender);
    }

    private void RejectConnection(NetConnection connection, NetRejectReason reason)
    {
        connection.Send(NetMessageId.Rejected, NetProtocol.EncodeRejected(reason));
        connection.CloseAfterFlush();
    }

    private void PollParticipants()
    {
        _removedParticipants.Clear();
        for (int i = 0; i < _participants.Count; i++)
        {
            NetworkParticipant participant = _participants[i];
            NetConnection connection = participant.Connection;
            if (connection == null)
            {
                continue;
            }
            bool left = false;
            while (connection.TryReceive(out NetPacket packet))
            {
                if (packet.Type == NetMessageId.Heartbeat)
                {
                    continue;
                }
                if (packet.Type == NetMessageId.LeaveRoom)
                {
                    left = true;
                    break;
                }
                if (packet.Type == NetMessageId.AppearanceUpdate)
                {
                    HandleAppearanceUpdate(participant, packet);
                    continue;
                }
                if (packet.Type == NetMessageId.AppearanceDetail)
                {
                    HandleAppearanceDetail(participant, packet);
                    continue;
                }
                if (packet.Type == NetMessageId.DisplayNameUpdate)
                {
                    HandleDisplayNameUpdate(participant, packet);
                    continue;
                }
                PacketReceived?.Invoke(participant, packet);
            }
            if (left)
            {
                _removedParticipants.Add(participant);
            }
        }
        if (_removedParticipants.Count == 0)
        {
            return;
        }
        for (int i = 0; i < _removedParticipants.Count; i++)
        {
            NetworkParticipant participant = _removedParticipants[i];
            if (participant.Connection != null)
            {
                participant.Connection.Close();
            }
            RemoveParticipant(participant, NetDisconnectReason.Left);
        }
        _removedParticipants.Clear();
    }

    private void RemoveDisconnectedParticipants()
    {
        long now = NetTime.NowMs;
        _removedParticipants.Clear();
        for (int i = 0; i < _participants.Count; i++)
        {
            NetworkParticipant participant = _participants[i];
            if (participant.Connection == null)
            {
                continue;
            }
            bool timedOut = now - participant.Connection.LastReceiveMs > (long)(NetConstants.HeartbeatTimeout * 1000f);
            if (participant.Connection.IsClosed || timedOut)
            {
                _removedParticipants.Add(participant);
            }
        }
        for (int i = 0; i < _removedParticipants.Count; i++)
        {
            NetworkParticipant participant = _removedParticipants[i];
            bool timedOut = participant.Connection != null && !participant.Connection.IsClosed;
            if (participant.Connection != null)
            {
                participant.Connection.Close();
            }
            RemoveParticipant(participant, timedOut ? NetDisconnectReason.Timeout : NetDisconnectReason.Left);
        }
    }

    private void RemoveParticipant(NetworkParticipant participant, NetDisconnectReason reason)
    {
        if (participant == null)
        {
            return;
        }
        if (!_participants.Remove(participant))
        {
            return;
        }
        if (participant.Connection != null)
        {
            _participantsByConnection.Remove(participant.Connection.Id);
        }
        BroadcastRoster();
        ParticipantRemoved?.Invoke(participant, reason);
    }

}
