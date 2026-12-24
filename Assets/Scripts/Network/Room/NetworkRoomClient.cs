using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using UnityEngine;

public enum NetClientState
{
    Idle = 0,
    Connecting = 1,
    Handshaking = 2,
    Joined = 3,
    Closed = 4
}

public sealed class NetworkRoomClient : IDisposable
{
    private readonly TcpUdpTransport _transport = new TcpUdpTransport();
    private readonly List<NetParticipantEntry> _roster = new List<NetParticipantEntry>();
    private NetConnection _connection;
    private NetConnection _pendingConnection;
    private string _pendingConnectError = string.Empty;
    private NetClientState _state = NetClientState.Idle;
    private string _localParticipantId = string.Empty;
    private string _hostParticipantId = string.Empty;
    private string _roomName = string.Empty;
    private NetRoomPhase _phase;
    private ushort _udpKey;
    private float _handshakeTimer;
    private float _heartbeatTimer;
    private string _playerName = string.Empty;
    private string _modelId = string.Empty;
    private string _appVersion = string.Empty;
    private ulong _clientNonce;
    private bool _disconnectRaised;
    private UdpChannel _udpChannel;
    private IPEndPoint _hostUdpEndPoint;
    private IPAddress _hostAddress;
    private int _hostPort;
    private bool _udpBound;
    private float _udpBindTimer;
    private int _udpBindAttempts;

    public NetClientState State { get { return _state; } }

    public string LocalParticipantId { get { return _localParticipantId; } }

    public string HostParticipantId { get { return _hostParticipantId; } }

    public string RoomName { get { return _roomName; } }

    public NetRoomPhase Phase { get { return _phase; } }

    public ushort UdpKey { get { return _udpKey; } }

    public IReadOnlyList<NetParticipantEntry> Roster { get { return _roster; } }

    public bool IsUdpBound { get { return _udpBound; } }

    public NetConnection Connection { get { return _connection; } }

    public event Action Joined;
    public event Action<string> ConnectFailed;
    public event Action<NetRejectReason> JoinRejected;
    public event Action<NetDisconnectReason> Disconnected;
    public event Action RosterUpdated;
    public event Action<NetPacket> PacketReceived;
    public event Action<NetUdpPacket> UdpPacketReceived;

    public bool BeginConnect(
        IPAddress address,
        int port,
        string playerName,
        string modelId,
        string appVersion,
        ulong clientNonce)
    {
        if (_state == NetClientState.Connecting || _state == NetClientState.Handshaking ||
            _state == NetClientState.Joined)
        {
            return false;
        }

        ResetRuntime();
        _playerName = playerName ?? string.Empty;
        _modelId = modelId ?? string.Empty;
        _appVersion = appVersion ?? string.Empty;
        _clientNonce = clientNonce;
        _hostAddress = address;
        _hostPort = port;
        _state = NetClientState.Connecting;
        _ = ConnectRoutineAsync(address, port);
        return true;
    }

    public void Poll(float deltaTime)
    {
        if (_state == NetClientState.Connecting)
        {
            if (!string.IsNullOrEmpty(_pendingConnectError))
            {
                string error = _pendingConnectError;
                _pendingConnectError = string.Empty;
                _state = NetClientState.Closed;
                ConnectFailed?.Invoke(error);
                return;
            }
            if (_pendingConnection != null)
            {
                _connection = _pendingConnection;
                _pendingConnection = null;
                _state = NetClientState.Handshaking;
                _handshakeTimer = NetConstants.HandshakeTimeout;
                SendHello();
            }
            return;
        }

        if (_state == NetClientState.Handshaking)
        {
            _handshakeTimer -= deltaTime;
            bool joined = DrainHandshakePackets();
            if (joined || _state != NetClientState.Handshaking)
            {
                return;
            }
            if (_handshakeTimer <= 0f || _connection == null || _connection.IsClosed)
            {
                _connection?.Close();
                _state = NetClientState.Closed;
                ConnectFailed?.Invoke("握手超时，房主没有响应。");
            }
            return;
        }

        if (_state == NetClientState.Joined)
        {
            DrainJoinedPackets();
            if (_state != NetClientState.Joined)
            {
                return;
            }
            PollUdp(deltaTime);
            if (_connection == null || _connection.IsClosed ||
                NetTime.NowMs - _connection.LastReceiveMs > (long)(NetConstants.HeartbeatTimeout * 1000f))
            {
                CloseInternal();
                RaiseDisconnectedOnce(NetDisconnectReason.Timeout);
                return;
            }
            SendHeartbeat(deltaTime);
        }
    }

    public bool Send(NetMessageId type, byte[] payload)
    {
        if (_connection == null || _connection.IsClosed)
        {
            return false;
        }
        return _connection.Send(type, payload);
    }

    public bool SendUdp(NetMessageId type, byte[] payload)
    {
        if (_udpChannel == null || _hostUdpEndPoint == null)
        {
            return false;
        }
        byte[] packet = NetProtocol.BuildUdpPacket(type, _udpKey, 0, payload);
        return _udpChannel.Send(packet, _hostUdpEndPoint);
    }

    public void Disconnect()
    {
        if (_state == NetClientState.Joined && _connection != null && !_connection.IsClosed)
        {
            _connection.Send(NetMessageId.LeaveRoom, Array.Empty<byte>());
        }
        CloseInternal();
        _state = NetClientState.Closed;
        _disconnectRaised = true;
    }

    public void Dispose()
    {
        CloseInternal();
        _state = NetClientState.Closed;
    }

    private async Task ConnectRoutineAsync(IPAddress address, int port)
    {
        try
        {
            NetConnection connection = await _transport.ConnectAsync(
                address,
                port,
                NetConstants.ConnectTimeout);
            if (_state != NetClientState.Connecting)
            {
                connection.Close();
                return;
            }
            _pendingConnection = connection;
        }
        catch (TimeoutException)
        {
            _pendingConnectError = "连接超时，请检查房间码、端口映射、防火墙或是否在同一网络。";
        }
        catch (Exception)
        {
            _pendingConnectError = "无法连接到房间，请检查房间码、端口映射、防火墙或是否在同一网络。";
        }
    }

    private void SendHello()
    {
        NetHelloMessage hello = new NetHelloMessage(
            NetConstants.ProtocolVersion,
            _appVersion,
            _playerName,
            _modelId,
            _clientNonce);
        Send(NetMessageId.Hello, NetProtocol.EncodeHello(hello));
    }

    private bool DrainHandshakePackets()
    {
        if (_connection == null)
        {
            return false;
        }
        while (_connection.TryReceive(out NetPacket packet))
        {
            switch (packet.Type)
            {
                case NetMessageId.Welcome:
                    if (!NetProtocol.TryDecodeWelcome(packet.Payload, 0, packet.Payload.Length, out NetWelcomeMessage welcome))
                    {
                        FailHandshake("房主返回了无法解析的握手数据。");
                        return false;
                    }
                    _localParticipantId = welcome.YourParticipantId;
                    _hostParticipantId = welcome.HostParticipantId;
                    _roomName = welcome.RoomName;
                    _phase = welcome.Phase;
                    _udpKey = welcome.YourKey;
                    _roster.Clear();
                    for (int i = 0; i < welcome.Roster.Count; i++)
                    {
                        _roster.Add(welcome.Roster[i]);
                    }
                    _state = NetClientState.Joined;
                    _heartbeatTimer = 0f;
                    _disconnectRaised = false;
                    BeginUdp();
                    Joined?.Invoke();
                    return true;
                case NetMessageId.Rejected:
                    if (NetProtocol.TryDecodeRejected(packet.Payload, 0, packet.Payload.Length, out NetRejectReason reason))
                    {
                        _state = NetClientState.Closed;
                        _connection.Close();
                        JoinRejected?.Invoke(reason);
                        return false;
                    }
                    FailHandshake("房主拒绝了连接。");
                    return false;
                case NetMessageId.Heartbeat:
                    break;
            }
        }
        return false;
    }

    private void DrainJoinedPackets()
    {
        while (_connection != null && _connection.TryReceive(out NetPacket packet))
        {
            switch (packet.Type)
            {
                case NetMessageId.Heartbeat:
                    break;
                case NetMessageId.RosterUpdate:
                    if (NetProtocol.TryDecodeRosterUpdate(packet.Payload, 0, packet.Payload.Length, out List<NetParticipantEntry> roster))
                    {
                        _roster.Clear();
                        _roster.AddRange(roster);
                        RosterUpdated?.Invoke();
                    }
                    break;
                case NetMessageId.Kicked:
                    CloseInternal();
                    RaiseDisconnectedOnce(NetDisconnectReason.Kicked);
                    return;
                case NetMessageId.Dismiss:
                    CloseInternal();
                    RaiseDisconnectedOnce(NetDisconnectReason.HostLeft);
                    return;
                default:
                    PacketReceived?.Invoke(packet);
                    break;
            }
        }
    }

    private void FailHandshake(string message)
    {
        _connection?.Close();
        _state = NetClientState.Closed;
        ConnectFailed?.Invoke(message);
    }

    private void BeginUdp()
    {
        CloseUdp();
        if (_hostAddress == null || _hostPort <= 0)
        {
            return;
        }
        _udpChannel = new UdpChannel();
        if (!_udpChannel.BindEphemeral())
        {
            _udpChannel = null;
            return;
        }
        _hostUdpEndPoint = new IPEndPoint(_hostAddress, _hostPort);
        _udpBound = false;
        _udpBindTimer = 0f;
        _udpBindAttempts = 0;
        SendUdpBind();
    }

    private void SendUdpBind()
    {
        if (_udpChannel == null || _hostUdpEndPoint == null)
        {
            return;
        }
        byte[] payload = NetProtocol.EncodeUdpBind(_udpKey, _localParticipantId);
        byte[] packet = NetProtocol.BuildUdpPacket(NetMessageId.UdpBind, _udpKey, 0, payload);
        _udpChannel.Send(packet, _hostUdpEndPoint);
        _udpBindAttempts++;
        _udpBindTimer = 0.5f;
    }

    private void PollUdp(float deltaTime)
    {
        if (_udpChannel == null)
        {
            return;
        }
        while (_udpChannel.TryReceive(out UdpDatagram datagram))
        {
            if (!NetProtocol.TryParseUdpPacket(datagram.Data, datagram.Length, out NetUdpPacket packet))
            {
                continue;
            }
            if (packet.ParticipantKey != _udpKey)
            {
                continue;
            }
            if (packet.Type == NetMessageId.UdpBindAck)
            {
                _udpBound = true;
                continue;
            }
            UdpPacketReceived?.Invoke(packet);
        }
        if (!_udpBound && _udpBindAttempts < 8)
        {
            _udpBindTimer -= deltaTime;
            if (_udpBindTimer <= 0f)
            {
                SendUdpBind();
            }
        }
    }

    private void CloseUdp()
    {
        _udpBound = false;
        _hostUdpEndPoint = null;
        if (_udpChannel != null)
        {
            _udpChannel.Close();
            _udpChannel = null;
        }
    }

    private void SendHeartbeat(float deltaTime)
    {
        _heartbeatTimer -= deltaTime;
        if (_heartbeatTimer > 0f)
        {
            return;
        }
        _heartbeatTimer = NetConstants.HeartbeatInterval;
        Send(NetMessageId.Heartbeat, Array.Empty<byte>());
    }

    private void RaiseDisconnectedOnce(NetDisconnectReason reason)
    {
        if (_disconnectRaised)
        {
            return;
        }
        _disconnectRaised = true;
        _state = NetClientState.Closed;
        Disconnected?.Invoke(reason);
    }

    private void CloseInternal()
    {
        CloseUdp();
        if (_pendingConnection != null)
        {
            _pendingConnection.Close();
            _pendingConnection = null;
        }
        if (_connection != null)
        {
            _connection.Close();
            _connection = null;
        }
    }

    private void ResetRuntime()
    {
        CloseInternal();
        _pendingConnectError = string.Empty;
        _localParticipantId = string.Empty;
        _hostParticipantId = string.Empty;
        _roomName = string.Empty;
        _phase = NetRoomPhase.Lobby;
        _udpKey = 0;
        _hostAddress = null;
        _hostPort = 0;
        _roster.Clear();
        _disconnectRaised = false;
    }
}
