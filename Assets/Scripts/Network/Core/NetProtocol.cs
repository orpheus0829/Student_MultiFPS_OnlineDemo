using System;
using System.Collections.Generic;
using System.Text;

public sealed class NetParticipantEntry
{
    private readonly string _participantId;
    private readonly string _displayName;
    private readonly string _modelId;
    private readonly bool _isHost;
    private readonly ushort _latencyMs;

    public string ParticipantId { get { return _participantId; } }
    public string DisplayName { get { return _displayName; } }
    public string ModelId { get { return _modelId; } }
    public bool IsHost { get { return _isHost; } }
    public ushort LatencyMs { get { return _latencyMs; } }

    public NetParticipantEntry(
        string participantId,
        string displayName,
        string modelId,
        bool isHost,
        ushort latencyMs = 0)
    {
        _participantId = participantId ?? string.Empty;
        _displayName = displayName ?? string.Empty;
        _modelId = modelId ?? string.Empty;
        _isHost = isHost;
        _latencyMs = latencyMs;
    }
}

public sealed class NetHelloMessage
{
    private readonly ushort _protocolVersion;
    private readonly string _appVersion;
    private readonly string _playerName;
    private readonly string _modelId;
    private readonly ulong _clientNonce;

    public ushort ProtocolVersion { get { return _protocolVersion; } }
    public string AppVersion { get { return _appVersion; } }
    public string PlayerName { get { return _playerName; } }
    public string ModelId { get { return _modelId; } }
    public ulong ClientNonce { get { return _clientNonce; } }

    public NetHelloMessage(
        ushort protocolVersion,
        string appVersion,
        string playerName,
        string modelId,
        ulong clientNonce)
    {
        _protocolVersion = protocolVersion;
        _appVersion = appVersion ?? string.Empty;
        _playerName = playerName ?? string.Empty;
        _modelId = modelId ?? string.Empty;
        _clientNonce = clientNonce;
    }
}

public sealed class NetWelcomeMessage
{
    private readonly string _yourParticipantId;
    private readonly string _hostParticipantId;
    private readonly string _roomName;
    private readonly NetRoomPhase _phase;
    private readonly ushort _yourKey;
    private readonly List<NetParticipantEntry> _roster;

    public string YourParticipantId { get { return _yourParticipantId; } }
    public string HostParticipantId { get { return _hostParticipantId; } }
    public string RoomName { get { return _roomName; } }
    public NetRoomPhase Phase { get { return _phase; } }
    public ushort YourKey { get { return _yourKey; } }
    public IReadOnlyList<NetParticipantEntry> Roster { get { return _roster; } }

    public NetWelcomeMessage(
        string yourParticipantId,
        string hostParticipantId,
        string roomName,
        NetRoomPhase phase,
        ushort yourKey,
        IEnumerable<NetParticipantEntry> roster)
    {
        _yourParticipantId = yourParticipantId ?? string.Empty;
        _hostParticipantId = hostParticipantId ?? string.Empty;
        _roomName = roomName ?? string.Empty;
        _phase = phase;
        _yourKey = yourKey;
        _roster = roster != null ? new List<NetParticipantEntry>(roster) : new List<NetParticipantEntry>();
    }
}

public sealed class NetRoomInfoMessage
{
    private readonly string _roomName;
    private readonly NetRoomPhase _phase;
    private readonly byte _playerCount;
    private readonly byte _maxPlayers;

    public string RoomName { get { return _roomName; } }
    public NetRoomPhase Phase { get { return _phase; } }
    public byte PlayerCount { get { return _playerCount; } }
    public byte MaxPlayers { get { return _maxPlayers; } }

    public NetRoomInfoMessage(string roomName, NetRoomPhase phase, byte playerCount, byte maxPlayers)
    {
        _roomName = roomName ?? string.Empty;
        _phase = phase;
        _playerCount = playerCount;
        _maxPlayers = maxPlayers;
    }
}

public readonly struct NetUdpPacket
{
    public NetMessageId Type { get; }
    public byte Flags { get; }
    public ushort ParticipantKey { get; }
    public byte[] Payload { get; }

    public NetUdpPacket(NetMessageId type, byte flags, ushort participantKey, byte[] payload)
    {
        Type = type;
        Flags = flags;
        ParticipantKey = participantKey;
        Payload = payload ?? Array.Empty<byte>();
    }
}

public static class NetProtocol
{
    private const int TcpHeaderLength = 2;

    public static byte[] BuildTcpFrame(NetMessageId type, byte[] payload)
    {
        int payloadLength = payload != null ? payload.Length : 0;
        return BuildTcpFrame(type, payload, payloadLength);
    }

    public static byte[] BuildTcpFrame(NetMessageId type, byte[] payload, int payloadLength)
    {
        int length = 1 + payloadLength;
        byte[] frame = new byte[TcpHeaderLength + length];
        frame[0] = (byte)(length & 0xFF);
        frame[1] = (byte)((length >> 8) & 0xFF);
        frame[2] = (byte)type;
        if (payloadLength > 0 && payload != null)
        {
            Buffer.BlockCopy(payload, 0, frame, 3, payloadLength);
        }
        return frame;
    }

    public static byte[] EncodeHello(NetHelloMessage message)
    {
        NetWriter writer = new NetWriter();
        writer.WriteUInt16(message.ProtocolVersion);
        writer.WriteString(Limit(message.AppVersion, NetConstants.MaxAppVersionLength));
        writer.WriteString(Limit(message.PlayerName, NetConstants.MaxNameLength));
        writer.WriteString(Limit(message.ModelId, NetConstants.MaxModelIdLength));
        writer.WriteUInt64(message.ClientNonce);
        return writer.ToArray();
    }

    public static bool TryDecodeHello(byte[] data, int offset, int length, out NetHelloMessage message)
    {
        message = null;
        NetReader reader = new NetReader(data, offset, length);
        ushort protocolVersion = reader.ReadUInt16();
        string appVersion = reader.ReadString(NetConstants.MaxAppVersionLength);
        string playerName = reader.ReadString(NetConstants.MaxNameLength);
        string modelId = reader.ReadString(NetConstants.MaxModelIdLength);
        ulong clientNonce = reader.ReadUInt64();
        if (reader.Failed)
        {
            return false;
        }
        message = new NetHelloMessage(protocolVersion, appVersion, playerName, modelId, clientNonce);
        return true;
    }

    public static byte[] EncodeWelcome(NetWelcomeMessage message)
    {
        NetWriter writer = new NetWriter();
        writer.WriteString(message.YourParticipantId);
        writer.WriteString(message.HostParticipantId);
        writer.WriteString(message.RoomName);
        writer.WriteByte((byte)message.Phase);
        writer.WriteUInt16(message.YourKey);
        WriteRoster(writer, message.Roster);
        return writer.ToArray();
    }

    public static bool TryDecodeWelcome(byte[] data, int offset, int length, out NetWelcomeMessage message)
    {
        message = null;
        NetReader reader = new NetReader(data, offset, length);
        string yourId = reader.ReadString();
        string hostId = reader.ReadString();
        string roomName = reader.ReadString();
        NetRoomPhase phase = (NetRoomPhase)reader.ReadByte();
        ushort yourKey = reader.ReadUInt16();
        List<NetParticipantEntry> roster = ReadRoster(reader);
        if (reader.Failed)
        {
            return false;
        }
        message = new NetWelcomeMessage(yourId, hostId, roomName, phase, yourKey, roster);
        return true;
    }

    public static byte[] EncodeRejected(NetRejectReason reason)
    {
        NetWriter writer = new NetWriter(2);
        writer.WriteByte((byte)reason);
        return writer.ToArray();
    }

    public static bool TryDecodeRejected(byte[] data, int offset, int length, out NetRejectReason reason)
    {
        reason = NetRejectReason.ProtocolError;
        if (data == null || length < 1)
        {
            return false;
        }
        reason = (NetRejectReason)data[offset];
        return true;
    }

    public static byte[] EncodeRoomInfoQuery(ushort protocolVersion)
    {
        NetWriter writer = new NetWriter(4);
        writer.WriteUInt16(protocolVersion);
        return writer.ToArray();
    }

    public static bool TryDecodeRoomInfoQuery(byte[] data, int offset, int length, out ushort protocolVersion)
    {
        protocolVersion = 0;
        if (data == null || length < 2)
        {
            return false;
        }
        protocolVersion = (ushort)(data[offset] | (data[offset + 1] << 8));
        return true;
    }

    public static byte[] EncodeRoomInfo(NetRoomInfoMessage message)
    {
        NetWriter writer = new NetWriter();
        writer.WriteString(Limit(message.RoomName, NetConstants.MaxNameLength));
        writer.WriteByte((byte)message.Phase);
        writer.WriteByte(message.PlayerCount);
        writer.WriteByte(message.MaxPlayers);
        return writer.ToArray();
    }

    public static bool TryDecodeRoomInfo(byte[] data, int offset, int length, out NetRoomInfoMessage message)
    {
        message = null;
        NetReader reader = new NetReader(data, offset, length);
        string roomName = reader.ReadString(NetConstants.MaxNameLength);
        NetRoomPhase phase = (NetRoomPhase)reader.ReadByte();
        byte playerCount = reader.ReadByte();
        byte maxPlayers = reader.ReadByte();
        if (reader.Failed)
        {
            return false;
        }
        message = new NetRoomInfoMessage(roomName, phase, playerCount, maxPlayers);
        return true;
    }

    public static byte[] EncodeRosterUpdate(IReadOnlyList<NetParticipantEntry> roster)
    {
        NetWriter writer = new NetWriter();
        WriteRoster(writer, roster);
        return writer.ToArray();
    }

    public static bool TryDecodeRosterUpdate(byte[] data, int offset, int length, out List<NetParticipantEntry> roster)
    {
        roster = null;
        NetReader reader = new NetReader(data, offset, length);
        List<NetParticipantEntry> parsed = ReadRoster(reader);
        if (reader.Failed)
        {
            return false;
        }
        roster = parsed;
        return true;
    }

    public static byte[] EncodeUdpBind(ushort key, string participantId)
    {
        NetWriter writer = new NetWriter();
        writer.WriteUInt16(key);
        writer.WriteString(participantId);
        return writer.ToArray();
    }

    public static bool TryDecodeUdpBind(byte[] data, int offset, int length, out ushort key, out string participantId)
    {
        key = 0;
        participantId = string.Empty;
        NetReader reader = new NetReader(data, offset, length);
        key = reader.ReadUInt16();
        participantId = reader.ReadString();
        return !reader.Failed;
    }

    public static byte[] EncodeUdpBindAck(ushort key)
    {
        NetWriter writer = new NetWriter(2);
        writer.WriteUInt16(key);
        return writer.ToArray();
    }

    public static bool TryDecodeUdpBindAck(byte[] data, int offset, int length, out ushort key)
    {
        key = 0;
        if (data == null || length < 2)
        {
            return false;
        }
        key = (ushort)(data[offset] | (data[offset + 1] << 8));
        return true;
    }

    public static byte[] BuildUdpPacket(NetMessageId type, ushort participantKey, byte flags, byte[] payload)
    {
        int payloadLength = payload != null ? payload.Length : 0;
        return BuildUdpPacket(type, participantKey, flags, payload, payloadLength);
    }

    public static byte[] BuildUdpPacket(NetMessageId type, ushort participantKey, byte flags, byte[] payload, int payloadLength)
    {
        byte[] packet = new byte[NetConstants.UdpHeaderLength + payloadLength];
        packet[0] = NetConstants.UdpMagic0;
        packet[1] = NetConstants.UdpMagic1;
        packet[2] = (byte)(NetConstants.ProtocolVersion & 0xFF);
        packet[3] = (byte)((NetConstants.ProtocolVersion >> 8) & 0xFF);
        packet[4] = (byte)type;
        packet[5] = flags;
        packet[6] = (byte)(participantKey & 0xFF);
        packet[7] = (byte)((participantKey >> 8) & 0xFF);
        if (payloadLength > 0 && payload != null)
        {
            Buffer.BlockCopy(payload, 0, packet, NetConstants.UdpHeaderLength, payloadLength);
        }
        return packet;
    }

    public static bool TryParseUdpPacket(byte[] data, int length, out NetUdpPacket packet)
    {
        packet = default;
        if (data == null || length < NetConstants.UdpHeaderLength || length > NetConstants.MaxPacketSize)
        {
            return false;
        }
        if (data[0] != NetConstants.UdpMagic0 || data[1] != NetConstants.UdpMagic1)
        {
            return false;
        }
        ushort version = (ushort)(data[2] | (data[3] << 8));
        if (version != NetConstants.ProtocolVersion)
        {
            return false;
        }

        int payloadLength = length - NetConstants.UdpHeaderLength;
        byte[] payload = payloadLength > 0 ? new byte[payloadLength] : Array.Empty<byte>();
        if (payloadLength > 0)
        {
            Buffer.BlockCopy(data, NetConstants.UdpHeaderLength, payload, 0, payloadLength);
        }
        ushort key = (ushort)(data[6] | (data[7] << 8));
        packet = new NetUdpPacket((NetMessageId)data[4], data[5], key, payload);
        return true;
    }

    public static string Limit(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }
        string trimmed = value.Trim();
        if (trimmed.Length <= maxLength)
        {
            return trimmed;
        }
        return trimmed.Substring(0, maxLength);
    }

    private static void WriteRoster(NetWriter writer, IReadOnlyList<NetParticipantEntry> roster)
    {
        int count = roster != null ? roster.Count : 0;
        if (count > byte.MaxValue)
        {
            count = byte.MaxValue;
        }
        writer.WriteByte((byte)count);
        for (int i = 0; i < count; i++)
        {
            NetParticipantEntry entry = roster[i];
            if (entry == null)
            {
                writer.WriteString(string.Empty);
                writer.WriteString(string.Empty);
                writer.WriteString(string.Empty);
                writer.WriteBool(false);
                writer.WriteUInt16(0);
                continue;
            }
            writer.WriteString(entry.ParticipantId);
            writer.WriteString(Limit(entry.DisplayName, NetConstants.MaxNameLength));
            writer.WriteString(Limit(entry.ModelId, NetConstants.MaxModelIdLength));
            writer.WriteBool(entry.IsHost);
            writer.WriteUInt16(entry.LatencyMs);
        }
    }

    private static List<NetParticipantEntry> ReadRoster(NetReader reader)
    {
        int count = reader.ReadByte();
        List<NetParticipantEntry> roster = new List<NetParticipantEntry>(count);
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            string displayName = reader.ReadString(NetConstants.MaxNameLength);
            string modelId = reader.ReadString(NetConstants.MaxModelIdLength);
            bool isHost = reader.ReadBool();
            ushort latencyMs = reader.ReadUInt16();
            if (reader.Failed)
            {
                break;
            }
            roster.Add(new NetParticipantEntry(id, displayName, modelId, isHost, latencyMs));
        }
        return roster;
    }
}
