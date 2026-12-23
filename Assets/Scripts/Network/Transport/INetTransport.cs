using System.Net;
using System.Threading.Tasks;

public interface INetTransport
{
    bool IsListening { get; }

    UdpChannel Udp { get; }

    void StartServer(int port);

    void StopServer();

    bool TryAcceptConnection(out NetConnection connection);

    Task<NetConnection> ConnectAsync(IPAddress address, int port, float timeoutSeconds);

    void Shutdown();
}
