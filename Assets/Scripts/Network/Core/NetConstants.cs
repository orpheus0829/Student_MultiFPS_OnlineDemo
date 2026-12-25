public static class NetConstants
{
    public const ushort ProtocolVersion = 1;
    public const int DefaultPort = 27777;
    public const int DiscoveryPort = 27778;
    public const int MaxPacketSize = 1200;
    public const int MaxTcpFrameLength = 64 * 1024;
    public const int MaxPlayers = 10;
    public const int RoomCodeCompactLength = 12;
    public const int RoomCodePayloadLength = 7;
    public const int MaxNameLength = 24;
    public const int MaxModelIdLength = 64;
    public const int MaxParticipantIdLength = 64;
    public const int MaxResourceIdLength = 96;
    public const int MaxAppearanceJsonLength = 4096;
    public const int MaxAppVersionLength = 32;
    public const int MaxChatLength = 200;
    public const int MaxReplayChunkSize = 8 * 1024;
    public const int MaxAvatarChunkSize = 8 * 1024;
    public const int MaxAvatarImageBytes = 4 * 1024 * 1024;
    public const int MaxTcpQueuedPackets = 256;

    public const float HeartbeatInterval = 2f;
    public const float HeartbeatTimeout = 8f;
    public const float ConnectTimeout = 5f;
    public const float HandshakeTimeout = 5f;
    public const float RoomInfoQueryTimeout = 3f;
    public const float SceneLoadTimeout = 15f;
    public const float UdpBindTimeout = 3f;
    public const int UdpBindMaxAttempts = 3;
    public const float InputSendInterval = 1f / 30f;
    public const float SnapshotInterval = 0.05f;
    public const float LobbyPositionSendInterval = 1f / 20f;
    public const float DiscoveryBroadcastInterval = 1f;
    public const float DiscoveryEntryTimeout = 3f;
    public const float RoomListRefreshInterval = 2f;
    public const float AppearanceReportInterval = 2f;
    public const float InterpolationDelay = 0.1f;
    public const float ExtrapolationLimit = 0.25f;
    public const int InputRedundancyCommands = 12;
    public const int SnapshotBufferSize = 16;
    public const float LoadingMinimumDuration = 1.2f;

    public const byte UdpMagic0 = 0x46;
    public const byte UdpMagic1 = 0x5A;
    public const int UdpHeaderLength = 8;
    public const int BroadcastHeaderLength = 5;

    public const string DefaultRoomNameSuffix = " 的房间";
    public const string DefaultPlayerNamePrefix = "玩家";
}
