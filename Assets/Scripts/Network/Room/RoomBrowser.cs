using System;
using System.Collections.Generic;
using System.Net;

public enum RoomBrowserMode
{
    Lan = 0,
    Public = 1
}

public enum RoomAvailability
{
    Joinable = 0,
    MatchInProgress = 1,
    Full = 2
}

public enum PublicCodeState
{
    Empty = 0,
    Incomplete = 1,
    Invalid = 2,
    Ready = 3
}

public sealed class RoomListEntry
{
    private readonly string _roomCode;
    private string _roomName;
    private readonly IPAddress _address;
    private readonly ushort _port;
    private byte _playerCount;
    private byte _maxPlayers;
    private NetRoomPhase _phase;
    private int _latencyMs;
    private long _lastSeenMs;

    public string RoomCode { get { return _roomCode; } }

    public string RoomCodeDisplay { get { return RoomCodeCodec.FormatCompact(_roomCode); } }

    public string RoomName { get { return _roomName; } }

    public IPAddress Address { get { return _address; } }

    public ushort Port { get { return _port; } }

    public byte PlayerCount { get { return _playerCount; } }

    public byte MaxPlayers { get { return _maxPlayers; } }

    public NetRoomPhase Phase { get { return _phase; } }

    public int LatencyMs { get { return _latencyMs; } }

    public long LastSeenMs { get { return _lastSeenMs; } }

    public bool IsFull { get { return _playerCount >= _maxPlayers; } }

    public RoomAvailability Availability
    {
        get
        {
            if (_phase != NetRoomPhase.Lobby)
            {
                return RoomAvailability.MatchInProgress;
            }
            if (IsFull)
            {
                return RoomAvailability.Full;
            }
            return RoomAvailability.Joinable;
        }
    }

    public string StatusText
    {
        get
        {
            RoomAvailability availability = Availability;
            if (availability == RoomAvailability.MatchInProgress)
            {
                return "对局中";
            }
            if (availability == RoomAvailability.Full)
            {
                return "已满";
            }
            return "等待中";
        }
    }

    public bool IsJoinable { get { return Availability == RoomAvailability.Joinable; } }

    public RoomListEntry(
        string roomCode,
        string roomName,
        IPAddress address,
        ushort port,
        byte playerCount,
        byte maxPlayers,
        NetRoomPhase phase,
        int latencyMs)
    {
        _roomCode = roomCode ?? string.Empty;
        _roomName = string.IsNullOrWhiteSpace(roomName) ? "未命名房间" : roomName.Trim();
        _address = address;
        _port = port;
        _playerCount = playerCount;
        _maxPlayers = maxPlayers > 0 ? maxPlayers : (byte)NetConstants.MaxPlayers;
        _phase = phase;
        _latencyMs = latencyMs;
    }

    public void ApplyInfo(string roomName, byte playerCount, byte maxPlayers, NetRoomPhase phase, int latencyMs)
    {
        if (!string.IsNullOrWhiteSpace(roomName))
        {
            _roomName = roomName.Trim();
        }
        _playerCount = playerCount;
        if (maxPlayers > 0)
        {
            _maxPlayers = maxPlayers;
        }
        _phase = phase;
        if (latencyMs >= 0)
        {
            _latencyMs = latencyMs;
        }
    }

    public void SetLatency(int latencyMs)
    {
        _latencyMs = latencyMs;
    }

    public void Touch(long nowMs)
    {
        _lastSeenMs = nowMs;
    }
}

public sealed class RoomBrowser
{
    private readonly Dictionary<string, RoomListEntry> _lanEntries =
        new Dictionary<string, RoomListEntry>(StringComparer.Ordinal);
    private readonly List<RoomListEntry> _visible = new List<RoomListEntry>();
    private readonly List<string> _expired = new List<string>();
    private RoomBrowserMode _mode;
    private RoomListEntry _publicEntry;
    private string _filterText = string.Empty;
    private string _requestedPublicCode = string.Empty;

    public RoomBrowserMode Mode { get { return _mode; } }

    public string FilterText { get { return _filterText; } }

    public IReadOnlyList<RoomListEntry> VisibleEntries { get { return _visible; } }

    public RoomListEntry PublicEntry { get { return _publicEntry; } }

    public int LanEntryCount { get { return _lanEntries.Count; } }

    public event Action Changed;

    public RoomBrowser(RoomBrowserMode mode = RoomBrowserMode.Lan)
    {
        _mode = mode;
    }

    public void SetMode(RoomBrowserMode mode)
    {
        if (_mode == mode)
        {
            return;
        }
        _mode = mode;
        if (mode == RoomBrowserMode.Public)
        {
            _lanEntries.Clear();
            _publicEntry = null;
            _requestedPublicCode = string.Empty;
        }
        else
        {
            _publicEntry = null;
            _requestedPublicCode = string.Empty;
        }
        RebuildVisible();
        RaiseChanged();
    }

    public void SetFilter(string text)
    {
        string next = text ?? string.Empty;
        if (string.Equals(_filterText, next, StringComparison.Ordinal))
        {
            return;
        }
        _filterText = next;
        if (_mode == RoomBrowserMode.Public)
        {
            string code = NormalizeCodeFilter(_filterText);
            if (!string.Equals(code, _requestedPublicCode, StringComparison.Ordinal))
            {
                _requestedPublicCode = string.Empty;
            }
            if (_publicEntry != null && !string.Equals(_publicEntry.RoomCode, code, StringComparison.Ordinal))
            {
                _publicEntry = null;
            }
        }
        RebuildVisible();
        RaiseChanged();
    }

    public void ApplyLanBroadcast(LanRoomBroadcastInfo info, long nowMs)
    {
        if (info == null || _mode != RoomBrowserMode.Lan)
        {
            return;
        }
        if (!RoomCodeCodec.TryDecodePayload(info.Payload, 0, out IPAddress address, out ushort port))
        {
            return;
        }

        bool changed = false;
        if (_lanEntries.TryGetValue(info.RoomCode, out RoomListEntry entry))
        {
            if (!string.Equals(entry.RoomName, info.RoomName, StringComparison.Ordinal) ||
                entry.PlayerCount != info.PlayerCount || entry.MaxPlayers != info.MaxPlayers ||
                entry.Phase != info.Phase)
            {
                entry.ApplyInfo(info.RoomName, info.PlayerCount, info.MaxPlayers, info.Phase, -1);
                changed = true;
            }
        }
        else
        {
            entry = new RoomListEntry(
                info.RoomCode,
                info.RoomName,
                address,
                port,
                info.PlayerCount,
                info.MaxPlayers,
                info.Phase,
                -1);
            _lanEntries.Add(info.RoomCode, entry);
            changed = true;
        }
        entry.Touch(nowMs);
        if (changed)
        {
            RebuildVisible();
            RaiseChanged();
        }
    }

    public void ApplyLanRoomInfo(string roomCode, NetRoomInfoMessage info, int latencyMs)
    {
        if (info == null || _mode != RoomBrowserMode.Lan || string.IsNullOrEmpty(roomCode))
        {
            return;
        }
        if (!_lanEntries.TryGetValue(roomCode, out RoomListEntry entry))
        {
            return;
        }
        entry.ApplyInfo(info.RoomName, info.PlayerCount, info.MaxPlayers, info.Phase, latencyMs);
        RebuildVisible();
        RaiseChanged();
    }

    public void PruneLan(long nowMs)
    {
        if (_mode != RoomBrowserMode.Lan || _lanEntries.Count == 0)
        {
            return;
        }

        _expired.Clear();
        long timeoutMs = (long)(NetConstants.DiscoveryEntryTimeout * 1000f);
        foreach (KeyValuePair<string, RoomListEntry> pair in _lanEntries)
        {
            if (nowMs - pair.Value.LastSeenMs > timeoutMs)
            {
                _expired.Add(pair.Key);
            }
        }
        if (_expired.Count == 0)
        {
            return;
        }
        for (int i = 0; i < _expired.Count; i++)
        {
            _lanEntries.Remove(_expired[i]);
        }
        RebuildVisible();
        RaiseChanged();
    }

    public PublicCodeState GetPublicCodeState()
    {
        string compact = CollectCompactFilter(_filterText, out bool hasInvalidCharacter);
        if (compact.Length == 0)
        {
            return hasInvalidCharacter ? PublicCodeState.Invalid : PublicCodeState.Empty;
        }
        if (hasInvalidCharacter)
        {
            return PublicCodeState.Invalid;
        }
        if (compact.Length < NetConstants.RoomCodeCompactLength)
        {
            return PublicCodeState.Incomplete;
        }
        if (compact.Length > NetConstants.RoomCodeCompactLength)
        {
            return PublicCodeState.Invalid;
        }
        return RoomCodeCodec.TryDecode(compact, out IPAddress _, out ushort _, out RoomCodeError _)
            ? PublicCodeState.Ready
            : PublicCodeState.Invalid;
    }

    public bool TryGetPublicTarget(out IPAddress address, out ushort port)
    {
        address = null;
        port = 0;
        if (GetPublicCodeState() != PublicCodeState.Ready)
        {
            return false;
        }
        return RoomCodeCodec.TryDecode(_filterText, out address, out port);
    }

    public bool TryBeginPublicQuery(out string roomCode, out IPAddress address, out ushort port)
    {
        roomCode = string.Empty;
        address = null;
        port = 0;
        if (_mode != RoomBrowserMode.Public)
        {
            return false;
        }
        if (GetPublicCodeState() != PublicCodeState.Ready)
        {
            return false;
        }
        string code = NormalizeCodeFilter(_filterText);
        if (string.Equals(code, _requestedPublicCode, StringComparison.Ordinal))
        {
            return false;
        }
        if (!RoomCodeCodec.TryDecode(code, out address, out port))
        {
            return false;
        }
        _requestedPublicCode = code;
        roomCode = code;
        return true;
    }

    public void RetryPublicQuery()
    {
        _requestedPublicCode = string.Empty;
        _publicEntry = null;
        RebuildVisible();
        RaiseChanged();
    }

    public void ApplyPublicQueryResult(
        string roomCode,
        NetRoomInfoMessage info,
        IPAddress address,
        ushort port,
        int latencyMs)
    {
        if (info == null || address == null || port == 0 || string.IsNullOrEmpty(roomCode))
        {
            return;
        }
        _publicEntry = new RoomListEntry(
            roomCode,
            info.RoomName,
            address,
            port,
            info.PlayerCount,
            info.MaxPlayers,
            info.Phase,
            latencyMs);
        _publicEntry.Touch(NetTime.NowMs);
        RebuildVisible();
        RaiseChanged();
    }

    public void ClearPublicResult()
    {
        _requestedPublicCode = string.Empty;
        if (_publicEntry == null)
        {
            return;
        }
        _publicEntry = null;
        RebuildVisible();
        RaiseChanged();
    }

    public void RebuildVisible()
    {
        _visible.Clear();
        if (_mode == RoomBrowserMode.Public)
        {
            if (_publicEntry != null && GetPublicCodeState() == PublicCodeState.Ready &&
                string.Equals(_publicEntry.RoomCode, NormalizeCodeFilter(_filterText), StringComparison.Ordinal))
            {
                _visible.Add(_publicEntry);
            }
            return;
        }

        string filter = _filterText != null ? _filterText.Trim() : string.Empty;
        foreach (KeyValuePair<string, RoomListEntry> pair in _lanEntries)
        {
            if (MatchesFilter(pair.Value, filter))
            {
                _visible.Add(pair.Value);
            }
        }
        _visible.Sort(CompareEntries);
    }

    public static bool MatchesFilter(RoomListEntry entry, string filter)
    {
        if (entry == null)
        {
            return false;
        }
        if (string.IsNullOrWhiteSpace(filter))
        {
            return true;
        }

        string trimmed = filter.Trim();
        if (entry.RoomName.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        string normalized = NormalizeCodeFilter(trimmed);
        if (normalized.Length == 0)
        {
            return false;
        }
        return entry.RoomCode.IndexOf(normalized, StringComparison.Ordinal) >= 0;
    }

    public static string NormalizeCodeFilter(string filter)
    {
        if (string.IsNullOrEmpty(filter))
        {
            return string.Empty;
        }
        string compact = CollectCompactFilter(filter, out bool hasInvalid);
        return hasInvalid ? string.Empty : compact;
    }

    private static string CollectCompactFilter(string filter, out bool hasInvalidCharacter)
    {
        hasInvalidCharacter = false;
        if (string.IsNullOrEmpty(filter))
        {
            return string.Empty;
        }

        char[] chars = new char[filter.Length];
        int count = 0;
        for (int i = 0; i < filter.Length; i++)
        {
            char raw = filter[i];
            if (char.IsWhiteSpace(raw) || raw == '-' || raw == '_')
            {
                continue;
            }
            char upper = char.ToUpperInvariant(raw);
            if (upper == 'I' || upper == 'L')
            {
                upper = '1';
            }
            else if (upper == 'O')
            {
                upper = '0';
            }
            if (upper >= '0' && upper <= '9')
            {
                chars[count] = upper;
                count++;
                continue;
            }
            if (upper >= 'A' && upper <= 'Z' && upper != 'U' && upper != 'I' && upper != 'L' && upper != 'O')
            {
                chars[count] = upper;
                count++;
                continue;
            }
            hasInvalidCharacter = true;
            return string.Empty;
        }
        return count > 0 ? new string(chars, 0, count) : string.Empty;
    }

    private static int CompareEntries(RoomListEntry left, RoomListEntry right)
    {
        int byName = string.Compare(left.RoomName, right.RoomName, StringComparison.OrdinalIgnoreCase);
        if (byName != 0)
        {
            return byName;
        }
        return string.CompareOrdinal(left.RoomCode, right.RoomCode);
    }

    private void RaiseChanged()
    {
        Changed?.Invoke();
    }
}
