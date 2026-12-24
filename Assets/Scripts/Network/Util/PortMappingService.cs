using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

public static class PortMappingService
{
    private const string SsdpAddress = "239.255.255.250";
    private const int SsdpPort = 1900;
    private const int DiscoveryTimeoutMs = 1800;
    private const string WanIpService = "urn:schemas-upnp-org:service:WANIPConnection:1";
    private const string WanPppService = "urn:schemas-upnp-org:service:WANPPPConnection:1";

    public static bool TryCheckPorts(out string error)
    {
        error = string.Empty;
        Socket udp = null;
        TcpListener tcp = null;
        try
        {
            udp = new Socket(AddressFamily.InterNetwork,
                SocketType.Dgram, ProtocolType.Udp);
            udp.SetSocketOption(SocketOptionLevel.Socket,
                SocketOptionName.ReuseAddress, true);
            udp.Bind(new IPEndPoint(IPAddress.Any, NetConstants.DiscoveryPort));
            udp.Close();
            udp = null;
            tcp = new TcpListener(IPAddress.Any, NetConstants.DefaultPort);
            tcp.Start();
            tcp.Stop();
            tcp = null;
            return true;
        }
        catch (SocketException exception)
        {
            error = exception.SocketErrorCode == SocketError.AddressAlreadyInUse
                ? "端口自检失败：27777 端口已被其他程序占用。"
                : "端口自检失败：" + exception.Message;
            return false;
        }
        catch (Exception exception)
        {
            error = "端口自检失败：" + exception.Message;
            return false;
        }
        finally
        {
            if (udp != null)
            {
                udp.Close();
            }
            if (tcp != null)
            {
                tcp.Stop();
            }
        }
    }

    public static async Task<bool> TryMapPortAsync(int port)
    {
        List<string> locations = await DiscoverAsync();
        using (HttpClient client = new HttpClient())
        {
            client.Timeout = TimeSpan.FromSeconds(4);
            for (int i = 0; i < locations.Count; i++)
            {
                if (await TryMapThroughAsync(client, locations[i], port, "TCP"))
                {
                    await TryMapThroughAsync(client, locations[i], port, "UDP");
                    return true;
                }
            }
        }
        return false;
    }

    private static async Task<List<string>> DiscoverAsync()
    {
        List<string> locations = new List<string>();
        UdpClient udp = null;
        try
        {
            udp = new UdpClient();
            udp.Client.ReceiveTimeout = DiscoveryTimeoutMs;
            string request = string.Join("\r\n", new string[]
            {
                "M-SEARCH * HTTP/1.1",
                "HOST: " + SsdpAddress + ":" + SsdpPort,
                "MAN: \"ssdp:discover\"",
                "MX: 2",
                "ST: " + WanIpService,
                string.Empty,
                string.Empty
            });
            byte[] payload = Encoding.ASCII.GetBytes(request);
            await udp.SendAsync(payload, payload.Length, SsdpAddress, SsdpPort);
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(DiscoveryTimeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                UdpReceiveResult result;
                try
                {
                    result = await udp.ReceiveAsync();
                }
                catch (SocketException)
                {
                    break;
                }
                string text = Encoding.ASCII.GetString(result.Buffer);
                string location = ExtractLocation(text);
                if (!string.IsNullOrEmpty(location) && !locations.Contains(location))
                {
                    locations.Add(location);
                }
            }
        }
        catch (Exception)
        {
            return locations;
        }
        finally
        {
            if (udp != null)
            {
                udp.Close();
            }
        }
        return locations;
    }

    private static string ExtractLocation(string response)
    {
        string[] lines = response.Replace("\r", string.Empty).Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            int colon = line.IndexOf(':');
            if (colon < 0)
            {
                continue;
            }
            if (!string.Equals(line.Substring(0, colon).Trim(), "LOCATION",
                StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            return line.Substring(colon + 1).Trim();
        }
        return string.Empty;
    }

    private static async Task<bool> TryMapThroughAsync(HttpClient client,
        string location, int port, string protocol)
    {
        try
        {
            string description = await client.GetStringAsync(location);
            string controlPath = ExtractControlUrl(description);
            if (string.IsNullOrEmpty(controlPath))
            {
                return false;
            }
            Uri baseUri = new Uri(location);
            Uri controlUri = new Uri(baseUri,
                controlPath.StartsWith("/", StringComparison.Ordinal)
                    ? controlPath : "/" + controlPath);
            IPAddress local = ResolveLanAddress();
            if (local == null)
            {
                return false;
            }
            string body = "<?xml version=\"1.0\"?>" +
                "<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" " +
                "s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\">" +
                "<s:Body><u:AddPortMapping xmlns:u=\"" + WanIpService + "\">" +
                "<NewRemoteHost></NewRemoteHost>" +
                "<NewExternalPort>" + port + "</NewExternalPort>" +
                "<NewProtocol>" + protocol + "</NewProtocol>" +
                "<NewInternalPort>" + port + "</NewInternalPort>" +
                "<NewInternalClient>" + local + "</NewInternalClient>" +
                "<NewEnabled>1</NewEnabled>" +
                "<NewPortMappingDescription>Fading_Zone</NewPortMappingDescription>" +
                "<NewLeaseDuration>0</NewLeaseDuration>" +
                "</u:AddPortMapping></s:Body></s:Envelope>";
            using (HttpRequestMessage request = new HttpRequestMessage(
                HttpMethod.Post, controlUri))
            {
                request.Content = new StringContent(body, Encoding.UTF8, "text/xml");
                request.Content.Headers.Remove("Content-Type");
                request.Content.Headers.TryAddWithoutValidation("Content-Type",
                    "text/xml; charset=\"utf-8\"");
                request.Headers.TryAddWithoutValidation("SOAPACTION",
                    "\"" + WanIpService + "#AddPortMapping\"");
                using (HttpResponseMessage response = await client.SendAsync(request))
                {
                    return response.IsSuccessStatusCode;
                }
            }
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static IPAddress ResolveLanAddress()
    {
        return NetworkMgr.TrySelectLanAddress(out IPAddress address) ? address : null;
    }

    private static string ExtractControlUrl(string description)
    {
        string[] services = description.Split(new string[] { "<service>" },
            StringSplitOptions.RemoveEmptyEntries);
        for (int i = 1; i < services.Length; i++)
        {
            string service = services[i];
            if (service.IndexOf(WanIpService, StringComparison.Ordinal) < 0 &&
                service.IndexOf(WanPppService, StringComparison.Ordinal) < 0)
            {
                continue;
            }
            string control = ExtractTag(service, "controlURL");
            if (!string.IsNullOrEmpty(control))
            {
                return control;
            }
        }
        return string.Empty;
    }

    private static string ExtractTag(string text, string tag)
    {
        string open = "<" + tag + ">";
        string close = "</" + tag + ">";
        int start = text.IndexOf(open, StringComparison.Ordinal);
        if (start < 0)
        {
            return string.Empty;
        }
        start += open.Length;
        int end = text.IndexOf(close, start, StringComparison.Ordinal);
        return end < 0 ? string.Empty : text.Substring(start, end - start).Trim();
    }
}
