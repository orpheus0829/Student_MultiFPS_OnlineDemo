using System;
using System.Net;
using System.Threading.Tasks;

public enum RoomInfoQueryState
{
    Idle = 0,
    Connecting = 1,
    Waiting = 2,
    Succeeded = 3,
    Failed = 4
}

public sealed class RoomInfoQueryClient : IDisposable
{
    private readonly TcpUdpTransport _transport = new TcpUdpTransport();
    private NetConnection _connection;
    private NetConnection _pendingConnection;
    private string _pendingError = string.Empty;
    private RoomInfoQueryState _state = RoomInfoQueryState.Idle;
    private float _timer;
    private long _sentAtMs;
    private int _latencyMs;
    private string _failReason = string.Empty;
    private NetRoomInfoMessage _result;
    private IPAddress _address;
    private ushort _port;

    public RoomInfoQueryState State { get { return _state; } }

    public bool IsActive
    {
        get
        {
            return _state == RoomInfoQueryState.Connecting ||
                _state == RoomInfoQueryState.Waiting;
        }
    }

    public string FailReason { get { return _failReason; } }

    public int LatencyMs { get { return _latencyMs; } }

    public NetRoomInfoMessage Result { get { return _result; } }

    public IPAddress TargetAddress { get { return _address; } }

    public ushort TargetPort { get { return _port; } }

    public bool Begin(IPAddress address, ushort port)
    {
        if (IsActive)
        {
            return false;
        }
        ResetRuntime();
        _address = address;
        _port = port;
        _state = RoomInfoQueryState.Connecting;
        _ = ConnectRoutineAsync(address, port);
        return true;
    }

    public void Poll(float deltaTime)
    {
        if (_state == RoomInfoQueryState.Connecting)
        {
            if (!string.IsNullOrEmpty(_pendingError))
            {
                Fail(_pendingError);
                return;
            }
            if (_pendingConnection != null)
            {
                _connection = _pendingConnection;
                _pendingConnection = null;
                _timer = NetConstants.RoomInfoQueryTimeout;
                _sentAtMs = NetTime.NowMs;
                byte[] payload = NetProtocol.EncodeRoomInfoQuery(NetConstants.ProtocolVersion);
                if (_connection.Send(NetMessageId.RoomInfoQuery, payload))
                {
                    _state = RoomInfoQueryState.Waiting;
                }
                else
                {
                    Fail(ConnectFailureMessage);
                }
            }
            return;
        }

        if (_state != RoomInfoQueryState.Waiting)
        {
            return;
        }

        _timer -= deltaTime;
        while (_connection != null && _connection.TryReceive(out NetPacket packet))
        {
            if (packet.Type == NetMessageId.RoomInfo)
            {
                if (NetProtocol.TryDecodeRoomInfo(packet.Payload, 0, packet.Payload.Length, out NetRoomInfoMessage info))
                {
                    _result = info;
                    _latencyMs = (int)Math.Max(0L, NetTime.NowMs - _sentAtMs);
                    _state = RoomInfoQueryState.Succeeded;
                    CloseConnection();
                    return;
                }
                Fail("房间返回了无法解析的信息。");
                return;
            }
            if (packet.Type == NetMessageId.Rejected)
            {
                if (NetProtocol.TryDecodeRejected(packet.Payload, 0, packet.Payload.Length, out NetRejectReason reason))
                {
                    Fail(DescribeReject(reason));
                }
                else
                {
                    Fail("房间拒绝了查询请求。");
                }
                return;
            }
        }

        if (_timer <= 0f || _connection == null || _connection.IsClosed)
        {
            Fail(ConnectFailureMessage);
        }
    }

    public void Cancel()
    {
        CloseConnection();
        _state = RoomInfoQueryState.Idle;
        _failReason = string.Empty;
        _result = null;
        _address = null;
        _port = 0;
        _latencyMs = 0;
    }

    public void Dispose()
    {
        Cancel();
    }

    private const string ConnectFailureMessage =
        "房间不存在或连接超时，请检查房间码、端口映射、防火墙或是否在同一网络。";

    private async Task ConnectRoutineAsync(IPAddress address, ushort port)
    {
        try
        {
            NetConnection connection = await _transport.ConnectAsync(
                address,
                port,
                NetConstants.ConnectTimeout);
            if (_state != RoomInfoQueryState.Connecting)
            {
                connection.Close();
                return;
            }
            _pendingConnection = connection;
        }
        catch (TimeoutException)
        {
            _pendingError = ConnectFailureMessage;
        }
        catch (Exception)
        {
            _pendingError = "无法连接到房间，请检查房间码、端口映射、防火墙或是否在同一网络。";
        }
    }

    private void Fail(string reason)
    {
        _failReason = string.IsNullOrEmpty(reason) ? ConnectFailureMessage : reason;
        _result = null;
        _state = RoomInfoQueryState.Failed;
        CloseConnection();
    }

    private void CloseConnection()
    {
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
        CloseConnection();
        _pendingError = string.Empty;
        _failReason = string.Empty;
        _result = null;
        _latencyMs = 0;
        _timer = 0f;
        _state = RoomInfoQueryState.Idle;
    }

    private static string DescribeReject(NetRejectReason reason)
    {
        if (reason == NetRejectReason.VersionMismatch)
        {
            return "版本不一致，无法查询该房间。";
        }
        if (reason == NetRejectReason.ProtocolError)
        {
            return "房间返回了协议错误。";
        }
        return "房间拒绝了查询请求。";
    }
}
