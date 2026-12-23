using System;
using System.Collections.Generic;

public sealed class LanRoomDiscovery : IDisposable
{
    private readonly Dictionary<string, LanRoomBroadcastInfo> _entries =
        new Dictionary<string, LanRoomBroadcastInfo>(StringComparer.Ordinal);
    private readonly List<LanRoomBroadcastInfo> _visible = new List<LanRoomBroadcastInfo>();
    private readonly List<string> _expired = new List<string>();
    private UdpChannel _channel;
    private bool _dirty;

    public bool IsListening { get { return _channel != null && _channel.IsRunning; } }

    public IReadOnlyList<LanRoomBroadcastInfo> Entries { get { return _visible; } }

    public event Action Changed;

    public bool StartListening()
    {
        if (_channel != null)
        {
            return _channel.IsRunning;
        }

        UdpChannel channel = new UdpChannel();
        if (!channel.Bind(NetConstants.DiscoveryPort, true))
        {
            channel.Dispose();
            return false;
        }
        _channel = channel;
        return true;
    }

    public void StopListening()
    {
        if (_channel != null)
        {
            _channel.Close();
            _channel = null;
        }
        _entries.Clear();
        _visible.Clear();
        _dirty = false;
    }

    public void Clear()
    {
        _entries.Clear();
        _visible.Clear();
        _dirty = false;
    }

    public void Poll()
    {
        if (_channel == null)
        {
            return;
        }

        bool changed = false;
        UdpDatagram datagram;
        int processed = 0;
        while (processed < 128 && _channel.TryReceive(out datagram))
        {
            processed++;
            if (!LanRoomBroadcastCodec.TryDecode(datagram.Data, datagram.Length, out LanRoomBroadcastInfo info))
            {
                continue;
            }
            info.SourceAddress = datagram.Sender != null ? datagram.Sender.Address : null;
            info.ReceivedAtMs = NetTime.NowMs;
            if (!_entries.TryGetValue(info.RoomCode, out LanRoomBroadcastInfo existing) || !IsSameRoom(existing, info))
            {
                changed = true;
            }
            _entries[info.RoomCode] = info;
        }

        long now = NetTime.NowMs;
        _expired.Clear();
        foreach (KeyValuePair<string, LanRoomBroadcastInfo> pair in _entries)
        {
            if (now - pair.Value.ReceivedAtMs > (long)(NetConstants.DiscoveryEntryTimeout * 1000f))
            {
                _expired.Add(pair.Key);
            }
        }
        for (int i = 0; i < _expired.Count; i++)
        {
            _entries.Remove(_expired[i]);
            changed = true;
        }

        if (!changed && !_dirty)
        {
            return;
        }
        _dirty = false;
        RebuildVisible();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        StopListening();
    }

    private void RebuildVisible()
    {
        _visible.Clear();
        foreach (KeyValuePair<string, LanRoomBroadcastInfo> pair in _entries)
        {
            _visible.Add(pair.Value);
        }
        _visible.Sort(CompareRooms);
    }

    private static int CompareRooms(LanRoomBroadcastInfo left, LanRoomBroadcastInfo right)
    {
        int byName = string.Compare(left.RoomName, right.RoomName, StringComparison.OrdinalIgnoreCase);
        if (byName != 0)
        {
            return byName;
        }
        return string.CompareOrdinal(left.RoomCode, right.RoomCode);
    }

    private static bool IsSameRoom(LanRoomBroadcastInfo left, LanRoomBroadcastInfo right)
    {
        if (!string.Equals(left.RoomName, right.RoomName, StringComparison.Ordinal))
        {
            return false;
        }
        if (left.Phase != right.Phase || left.PlayerCount != right.PlayerCount ||
            left.MaxPlayers != right.MaxPlayers)
        {
            return false;
        }
        if (left.SourceAddress == null || right.SourceAddress == null)
        {
            return left.SourceAddress == right.SourceAddress;
        }
        return left.SourceAddress.Equals(right.SourceAddress);
    }
}
