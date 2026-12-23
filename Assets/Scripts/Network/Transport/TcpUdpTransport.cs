using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

public sealed class TcpUdpTransport : INetTransport
{
    private readonly ConcurrentQueue<NetConnection> _accepted = new ConcurrentQueue<NetConnection>();
    private TcpListener _listener;
    private Thread _acceptThread;
    private volatile bool _listening;
    private UdpChannel _udp;
    private int _port;

    public bool IsListening { get { return _listening; } }

    public int Port { get { return _port; } }

    public UdpChannel Udp { get { return _udp; } }

    public void StartServer(int port)
    {
        StopServer();
        _port = port;
        try
        {
            _listener = new TcpListener(IPAddress.Any, port);
            _listener.Start(16);
            _udp = new UdpChannel();
            _udp.Bind(port, true);
            _listening = true;
            _acceptThread = new Thread(AcceptLoop);
            _acceptThread.IsBackground = true;
            _acceptThread.Name = "FZ-Tcp-Accept-" + port;
            _acceptThread.Start();
        }
        catch (Exception)
        {
            StopServer();
            throw;
        }
    }

    public void StopServer()
    {
        _listening = false;
        TcpListener listener = _listener;
        _listener = null;
        if (listener != null)
        {
            try
            {
                listener.Stop();
            }
            catch (Exception)
            {
            }
        }
        _acceptThread = null;
        if (_udp != null)
        {
            _udp.Close();
            _udp = null;
        }
        while (_accepted.TryDequeue(out NetConnection connection))
        {
            if (connection != null)
            {
                connection.Close();
            }
        }
    }

    public bool TryAcceptConnection(out NetConnection connection)
    {
        return _accepted.TryDequeue(out connection);
    }

    public async Task<NetConnection> ConnectAsync(IPAddress address, int port, float timeoutSeconds)
    {
        if (address == null)
        {
            throw new ArgumentNullException(nameof(address));
        }

        TcpClient client = new TcpClient();
        client.NoDelay = true;
        IPEndPoint target = new IPEndPoint(address, port);
        Task connectTask = Task.Run(() =>
        {
            client.Connect(target);
        });
        Task timeoutTask = Task.Delay(TimeSpan.FromSeconds(Math.Max(0.1f, timeoutSeconds)));
        Task completed = await Task.WhenAny(connectTask, timeoutTask);
        if (completed != connectTask)
        {
            try
            {
                client.Close();
            }
            catch (Exception)
            {
            }
            throw new TimeoutException("连接服务器超时。");
        }

        await connectTask;
        return new NetConnection(client);
    }

    public void Shutdown()
    {
        StopServer();
    }

    private void AcceptLoop()
    {
        while (_listening)
        {
            TcpListener listener = _listener;
            if (listener == null)
            {
                break;
            }
            try
            {
                TcpClient client = listener.AcceptTcpClient();
                client.NoDelay = true;
                _accepted.Enqueue(new NetConnection(client));
            }
            catch (Exception)
            {
                if (!_listening)
                {
                    break;
                }
            }
        }
    }
}
