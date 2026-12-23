using System;
using System.Collections.Generic;
using System.Net;

public sealed class LanRoomBroadcaster : IDisposable
{
    private UdpChannel _channel;
    private Func<LanRoomBroadcastInfo> _provider;
    private readonly List<IPAddress> _targets = new List<IPAddress>();
    private float _timer;
    private bool _started;

    public bool IsRunning { get { return _started; } }

    public bool Start(Func<LanRoomBroadcastInfo> provider)
    {
        Stop();
        _provider = provider;
        _channel = new UdpChannel();
        if (!_channel.BindEphemeral())
        {
            _channel = null;
            return false;
        }
        _targets.Clear();
        List<IPAddress> broadcasts = LocalAddressCollector.CollectBroadcastAddresses();
        for (int i = 0; i < broadcasts.Count; i++)
        {
            _targets.Add(broadcasts[i]);
        }
        if (_targets.Count == 0)
        {
            _targets.Add(IPAddress.Broadcast);
        }
        _timer = 0f;
        _started = true;
        BroadcastOnce();
        return true;
    }

    public void Stop()
    {
        _started = false;
        _provider = null;
        if (_channel != null)
        {
            _channel.Close();
            _channel = null;
        }
        _targets.Clear();
    }

    public void Update(float deltaTime)
    {
        if (!_started)
        {
            return;
        }
        _timer -= deltaTime;
        if (_timer > 0f)
        {
            return;
        }
        _timer = NetConstants.DiscoveryBroadcastInterval;
        BroadcastOnce();
    }

    public void Dispose()
    {
        Stop();
    }

    private void BroadcastOnce()
    {
        if (_channel == null || _provider == null)
        {
            return;
        }
        LanRoomBroadcastInfo info = _provider();
        if (info == null)
        {
            return;
        }
        byte[] data = LanRoomBroadcastCodec.Encode(info);
        if (data == null)
        {
            return;
        }
        for (int i = 0; i < _targets.Count; i++)
        {
            _channel.Send(data, new IPEndPoint(_targets[i], NetConstants.DiscoveryPort));
        }
    }
}
