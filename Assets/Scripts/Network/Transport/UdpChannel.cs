using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading;

public readonly struct UdpDatagram
{
    public IPEndPoint Sender { get; }
    public byte[] Data { get; }
    public int Length { get; }

    public UdpDatagram(IPEndPoint sender, byte[] data, int length)
    {
        Sender = sender;
        Data = data;
        Length = length;
    }
}

public sealed class UdpChannel : IDisposable
{
    private const int ReceiveBufferSize = 2048;
    private const int SioUdpConnReset = -1744830452;

    private readonly ConcurrentQueue<UdpDatagram> _received = new ConcurrentQueue<UdpDatagram>();
    private Socket _socket;
    private Thread _receiveThread;
    private volatile bool _running;
    private int _port;

    public bool IsRunning { get { return _running; } }

    public int Port { get { return _port; } }

    public bool Bind(int port, bool reuseAddress)
    {
        Close();
        try
        {
            Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.EnableBroadcast = true;
            socket.ReceiveBufferSize = 64 * 1024;
            if (reuseAddress)
            {
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            }
            try
            {
                socket.IOControl(SioUdpConnReset, new byte[] { 0 }, null);
            }
            catch (Exception)
            {
            }
            socket.Bind(new IPEndPoint(IPAddress.Any, port));
            _socket = socket;
            _port = ((IPEndPoint)socket.LocalEndPoint).Port;
            _running = true;
            _receiveThread = new Thread(ReceiveLoop);
            _receiveThread.IsBackground = true;
            _receiveThread.Name = "FZ-Udp-Recv-" + _port;
            _receiveThread.Start();
            return true;
        }
        catch (Exception)
        {
            Close();
            return false;
        }
    }

    public bool BindEphemeral()
    {
        return Bind(0, false);
    }

    public bool Send(byte[] data, int length, IPEndPoint target)
    {
        if (!_running || _socket == null || data == null || target == null || length <= 0)
        {
            return false;
        }
        try
        {
            _socket.SendTo(data, 0, length, SocketFlags.None, target);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public bool Send(byte[] data, IPEndPoint target)
    {
        return data != null && Send(data, data.Length, target);
    }

    public bool TryReceive(out UdpDatagram datagram)
    {
        return _received.TryDequeue(out datagram);
    }

    public void Close()
    {
        _running = false;
        Socket socket = _socket;
        _socket = null;
        if (socket != null)
        {
            try
            {
                socket.Close();
            }
            catch (Exception)
            {
            }
        }
        _receiveThread = null;
        while (_received.TryDequeue(out UdpDatagram _))
        {
        }
    }

    public void Dispose()
    {
        Close();
    }

    private void ReceiveLoop()
    {
        byte[] buffer = new byte[ReceiveBufferSize];
        try
        {
            while (_running)
            {
                Socket socket = _socket;
                if (socket == null)
                {
                    break;
                }
                EndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                int received;
                try
                {
                    received = socket.ReceiveFrom(buffer, ref remote);
                }
                catch (SocketException exception)
                {
                    if (!_running)
                    {
                        break;
                    }
                    if (exception.SocketErrorCode == SocketError.ConnectionReset ||
                        exception.SocketErrorCode == SocketError.TimedOut ||
                        exception.SocketErrorCode == SocketError.WouldBlock)
                    {
                        continue;
                    }
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }

                if (received <= 0 || remote == null)
                {
                    continue;
                }

                byte[] data = new byte[received];
                Buffer.BlockCopy(buffer, 0, data, 0, received);
                _received.Enqueue(new UdpDatagram((IPEndPoint)remote, data, received));
                if (_received.Count > 512)
                {
                    _received.TryDequeue(out UdpDatagram _);
                }
            }
        }
        catch (Exception)
        {
        }
    }
}
