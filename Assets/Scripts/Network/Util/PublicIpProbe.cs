using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using UnityEngine;

public sealed class PublicIpProbe
{
    private const string PrefsKey = "gundemo.network.public_ip.v1";
    private static readonly string[] Endpoints =
    {
        "http://api.ipify.org",
        "http://ipv4.icanhazip.com",
        "http://ifconfig.me/ip"
    };

    private readonly ConcurrentQueue<string> _completed = new ConcurrentQueue<string>();
    private volatile bool _running;
    private int _generation;

    public bool IsRunning { get { return _running; } }

    public string LastKnownIp
    {
        get { return PlayerPrefs.GetString(PrefsKey, string.Empty); }
    }

    public event Action<string> Completed;

    public bool Begin()
    {
        if (_running)
        {
            return false;
        }
        _running = true;
        int generation = ++_generation;
        _ = ProbeAsync(generation);
        return true;
    }

    public void Cancel()
    {
        _generation++;
        _running = false;
        while (_completed.TryDequeue(out string _))
        {
        }
    }

    public void Poll()
    {
        while (_completed.TryDequeue(out string ip))
        {
            _running = false;
            string value = ip ?? string.Empty;
            if (!string.IsNullOrEmpty(value))
            {
                PlayerPrefs.SetString(PrefsKey, value);
            }
            Completed?.Invoke(value);
        }
    }

    private async Task ProbeAsync(int generation)
    {
        string result = string.Empty;
        using (HttpClient client = new HttpClient())
        {
            client.Timeout = TimeSpan.FromSeconds(3.5);
            for (int i = 0; i < Endpoints.Length && string.IsNullOrEmpty(result); i++)
            {
                try
                {
                    string text = await client.GetStringAsync(Endpoints[i]).ConfigureAwait(false);
                    string candidate = text != null ? text.Trim() : string.Empty;
                    if (RoomCodeCodec.TryParseAddress(candidate, out IPAddress address) &&
                        !IPAddress.IsLoopback(address))
                    {
                        result = address.ToString();
                    }
                }
                catch (Exception)
                {
                }
            }
        }
        if (generation != _generation)
        {
            return;
        }
        _completed.Enqueue(result);
    }
}
