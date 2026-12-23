using System;
using System.Net;

public sealed class LanRoomBroadcastInfo
{
    private readonly byte[] _payload;
    private readonly string _roomCode;
    private readonly string _roomName;
    private readonly NetRoomPhase _phase;
    private readonly byte _playerCount;
    private readonly byte _maxPlayers;
    private IPAddress _sourceAddress;
    private long _receivedAtMs;

    public byte[] Payload { get { return _payload; } }
    public string RoomCode { get { return _roomCode; } }
    public string RoomName { get { return _roomName; } }
    public NetRoomPhase Phase { get { return _phase; } }
    public byte PlayerCount { get { return _playerCount; } }
    public byte MaxPlayers { get { return _maxPlayers; } }

    public IPAddress SourceAddress
    {
        get { return _sourceAddress; }
        set { _sourceAddress = value; }
    }

    public long ReceivedAtMs
    {
        get { return _receivedAtMs; }
        set { _receivedAtMs = value; }
    }

    public LanRoomBroadcastInfo(
        byte[] payload,
        string roomCode,
        string roomName,
        NetRoomPhase phase,
        byte playerCount,
        byte maxPlayers)
    {
        _payload = payload ?? Array.Empty<byte>();
        _roomCode = roomCode ?? string.Empty;
        _roomName = roomName ?? string.Empty;
        _phase = phase;
        _playerCount = playerCount;
        _maxPlayers = maxPlayers;
    }
}

public static class LanRoomBroadcastCodec
{
    public static byte[] Encode(LanRoomBroadcastInfo info)
    {
        if (info == null || info.Payload == null || info.Payload.Length != NetConstants.RoomCodePayloadLength)
        {
            return null;
        }

        NetWriter writer = new NetWriter(64);
        writer.WriteByte(NetConstants.UdpMagic0);
        writer.WriteByte(NetConstants.UdpMagic1);
        writer.WriteUInt16(NetConstants.ProtocolVersion);
        writer.WriteByte((byte)NetMessageId.LanRoomBroadcast);
        writer.WriteBytes(info.Payload, 0, NetConstants.RoomCodePayloadLength);
        writer.WriteString(NetProtocol.Limit(info.RoomName, NetConstants.MaxNameLength));
        writer.WriteByte((byte)info.Phase);
        writer.WriteByte(info.PlayerCount);
        writer.WriteByte(info.MaxPlayers);
        return writer.ToArray();
    }

    public static bool TryDecode(byte[] data, int length, out LanRoomBroadcastInfo info)
    {
        info = null;
        if (data == null || length < NetConstants.BroadcastHeaderLength + NetConstants.RoomCodePayloadLength + 1 + 3)
        {
            return false;
        }
        if (data[0] != NetConstants.UdpMagic0 || data[1] != NetConstants.UdpMagic1)
        {
            return false;
        }

        ushort version = (ushort)(data[2] | (data[3] << 8));
        if (version != NetConstants.ProtocolVersion || data[4] != (byte)NetMessageId.LanRoomBroadcast)
        {
            return false;
        }

        NetReader reader = new NetReader(data, 5, length - 5);
        byte[] payload = reader.ReadBytes(NetConstants.RoomCodePayloadLength);
        string roomName = reader.ReadString(NetConstants.MaxNameLength);
        NetRoomPhase phase = (NetRoomPhase)reader.ReadByte();
        byte playerCount = reader.ReadByte();
        byte maxPlayers = reader.ReadByte();
        if (reader.Failed)
        {
            return false;
        }

        if (!RoomCodeCodec.TryDecodePayload(payload, 0, out IPAddress _, out ushort _))
        {
            return false;
        }

        string roomCode = RoomCodeCodec.EncodeCompactFromPayload(payload, 0);
        info = new LanRoomBroadcastInfo(payload, roomCode, roomName, phase, playerCount, maxPlayers);
        return true;
    }
}
