using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

public sealed class NetPacket
{
    private readonly NetMessageId _type;
    private readonly byte[] _payload;

    public NetMessageId Type { get { return _type; } }
    public byte[] Payload { get { return _payload; } }

    public NetPacket(NetMessageId type, byte[] payload)
    {
        _type = type;
        _payload = payload ?? Array.Empty<byte>();
    }
}

public sealed class NetConnection
{
    private const int ReceiveBufferCapacity = NetConstants.MaxTcpFrameLength + 4;
    private const int SendBacklogLimit = 512;
    private static readonly byte[] HeartbeatFrame = { 1, 0, (byte)NetMessageId.Heartbeat };

    private static int _nextId;

    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly ConcurrentQueue<byte[]> _sendQueue = new ConcurrentQueue<byte[]>();
    private readonly ConcurrentQueue<NetPacket> _receiveQueue = new ConcurrentQueue<NetPacket>();
    private readonly AutoResetEvent _sendSignal = new AutoResetEvent(false);
    private readonly byte[] _receiveBuffer = new byte[ReceiveBufferCapacity];
    private readonly Thread _receiveThread;
    private readonly Thread _sendThread;
    private readonly int _id;
    private readonly IPEndPoint _remoteEndPoint;
    private int _receiveCount;
    private volatile bool _closed;
    private volatile bool _closeAfterFlush;
    private long _lastReceiveMs;
    private long _lastHeartbeatMs;
    private volatile bool _heartbeatEnabled;
    private long _bytesSent;
    private long _bytesReceived;
    private string _participantId = string.Empty;

    public int Id { get { return _id; } }

    public bool IsClosed { get { return _closed; } }

    public IPEndPoint RemoteEndPoint { get { return _remoteEndPoint; } }

    public long LastReceiveMs { get { return Interlocked.Read(ref _lastReceiveMs); } }

    public long BytesSent { get { return Interlocked.Read(ref _bytesSent); } }

    public long BytesReceived { get { return Interlocked.Read(ref _bytesReceived); } }

    public string ParticipantId
    {
        get { return _participantId; }
        set { _participantId = value ?? string.Empty; }
    }

    public NetConnection(TcpClient client)
    {
        _client = client;
        _client.NoDelay = true;
        _stream = client.GetStream();
        _id = Interlocked.Increment(ref _nextId);
        _remoteEndPoint = client.Client.RemoteEndPoint as IPEndPoint;
        _lastReceiveMs = NetTime.NowMs;
        _receiveThread = new Thread(ReceiveLoop);
        _receiveThread.IsBackground = true;
        _receiveThread.Name = "FZ-Net-Recv-" + _id;
        _sendThread = new Thread(SendLoop);
        _sendThread.IsBackground = true;
        _sendThread.Name = "FZ-Net-Send-" + _id;
        _receiveThread.Start();
        _sendThread.Start();
    }

    public bool Send(NetMessageId type, byte[] payload)
    {
        int payloadLength = payload != null ? payload.Length : 0;
        return Send(type, payload, payloadLength);
    }

    public bool Send(NetMessageId type, byte[] payload, int payloadLength)
    {
        if (_closed || _closeAfterFlush)
        {
            return false;
        }
        if (payloadLength < 0)
        {
            payloadLength = 0;
        }
        int length = 1 + payloadLength;
        if (length > NetConstants.MaxTcpFrameLength)
        {
            return false;
        }
        if (_sendQueue.Count > SendBacklogLimit)
        {
            Close();
            return false;
        }

        byte[] frame = new byte[2 + length];
        frame[0] = (byte)(length & 0xFF);
        frame[1] = (byte)((length >> 8) & 0xFF);
        frame[2] = (byte)type;
        if (payloadLength > 0 && payload != null)
        {
            Buffer.BlockCopy(payload, 0, frame, 3, payloadLength);
        }
        _sendQueue.Enqueue(frame);
        _sendSignal.Set();
        return true;
    }

    public void EnableHeartbeat()
    {
        Interlocked.Exchange(ref _lastHeartbeatMs, NetTime.NowMs);
        _heartbeatEnabled = true;
    }

    public void CloseAfterFlush()
    {
        if (_closed)
        {
            return;
        }
        _closeAfterFlush = true;
        _sendSignal.Set();
    }

    public void FlushClose(int timeoutMs)
    {
        if (_closed)
        {
            return;
        }
        _closeAfterFlush = true;
        _sendSignal.Set();
        long deadline = NetTime.NowMs + Math.Max(0, timeoutMs);
        while (!_closed && NetTime.NowMs < deadline)
        {
            Thread.Sleep(1);
        }
        Close();
    }

    public bool TryReceive(out NetPacket packet)
    {
        return _receiveQueue.TryDequeue(out packet);
    }

    public void Close()
    {
        if (_closed)
        {
            return;
        }
        _closed = true;
        _sendSignal.Set();
        try
        {
            _client.Close();
        }
        catch (Exception)
        {
        }
        try
        {
            _stream.Dispose();
        }
        catch (Exception)
        {
        }
    }

    private void ReceiveLoop()
    {
        try
        {
            while (!_closed)
            {
                int read = _stream.Read(_receiveBuffer, _receiveCount, _receiveBuffer.Length - _receiveCount);
                if (read <= 0)
                {
                    break;
                }
                _receiveCount += read;
                Interlocked.Add(ref _bytesReceived, read);
                Interlocked.Exchange(ref _lastReceiveMs, NetTime.NowMs);
                if (!ParseFrames())
                {
                    break;
                }
            }
        }
        catch (Exception)
        {
        }
        finally
        {
            Close();
        }
    }

    private bool ParseFrames()
    {
        int offset = 0;
        while (_receiveCount - offset >= 3)
        {
            int length = _receiveBuffer[offset] | (_receiveBuffer[offset + 1] << 8);
            if (length < 1 || length > NetConstants.MaxTcpFrameLength)
            {
                return false;
            }
            int total = 2 + length;
            if (_receiveCount - offset < total)
            {
                break;
            }

            NetMessageId type = (NetMessageId)_receiveBuffer[offset + 2];
            int payloadLength = length - 1;
            byte[] payload = payloadLength > 0 ? new byte[payloadLength] : Array.Empty<byte>();
            if (payloadLength > 0)
            {
                Buffer.BlockCopy(_receiveBuffer, offset + 3, payload, 0, payloadLength);
            }
            _receiveQueue.Enqueue(new NetPacket(type, payload));
            offset += total;
        }

        if (offset > 0)
        {
            int remaining = _receiveCount - offset;
            if (remaining > 0)
            {
                Buffer.BlockCopy(_receiveBuffer, offset, _receiveBuffer, 0, remaining);
            }
            _receiveCount = remaining;
        }
        return true;
    }

    private void SendLoop()
    {
        try
        {
            long heartbeatIntervalMs = (long)(NetConstants.HeartbeatInterval * 1000f);
            while (!_closed)
            {
                _sendSignal.WaitOne(100);
                byte[] frame;
                while (!_closed && _sendQueue.TryDequeue(out frame))
                {
                    _stream.Write(frame, 0, frame.Length);
                    Interlocked.Add(ref _bytesSent, frame.Length);
                }
                if (_closeAfterFlush && _sendQueue.IsEmpty)
                {
                    break;
                }
                if (_closed)
                {
                    break;
                }
                if (_heartbeatEnabled)
                {
                    long now = NetTime.NowMs;
                    long lastHeartbeatMs = Interlocked.Read(ref _lastHeartbeatMs);
                    if (now - lastHeartbeatMs >= heartbeatIntervalMs)
                    {
                        Interlocked.Exchange(ref _lastHeartbeatMs, now);
                        _stream.Write(HeartbeatFrame, 0, HeartbeatFrame.Length);
                        Interlocked.Add(ref _bytesSent, HeartbeatFrame.Length);
                    }
                }
            }
        }
        catch (Exception)
        {
        }
        finally
        {
            Close();
        }
    }
}
