public enum NetMessageId : byte
{
    Hello = 1,
    Welcome = 2,
    Rejected = 3,
    Heartbeat = 4,
    RoomInfoQuery = 5,
    RoomInfo = 6,
    RosterUpdate = 7,
    PreparationState = 8,
    AppearanceUpdate = 9,
    Kicked = 10,
    Dismiss = 11,
    LeaveRoom = 12,

    MatchStart = 20,
    MatchSceneReady = 21,
    MatchStarted = 22,
    InteractRequest = 23,
    ShopPurchase = 24,
    SwitchWeapon = 25,
    DropRequest = 26,
    SignalRequest = 27,
    ThrowRequest = 28,
    ShotFired = 29,
    DamageApplied = 30,
    PlayerDied = 31,
    PlayerRespawned = 32,
    KillEvent = 33,
    AssistEvent = 34,
    ScoreEvent = 35,
    TeamScore = 36,
    RoundState = 37,
    BombState = 38,
    BombEvent = 39,
    EconomyUpdate = 40,
    MatchEnd = 41,
    ReplayChunk = 42,
    ReplayComplete = 43,
    ChatSend = 44,
    ChatMessage = 45,
    SignalEvent = 46,
    PossessRequest = 47,
    PossessionResult = 48,
    PossessionEnd = 49,
    AppearanceDetail = 50,
    LobbyDamageRequest = 51,
    LobbyTargetHealth = 52,
    DroppedEquipment = 53,
    AvatarImageChunk = 54,
    AvatarImageComplete = 55,
    ParticipantThrowables = 56,
    RangeLayoutRequest = 57,
    RangeLayoutUpdate = 58,
    LobbyActorHealth = 59,
    RangeTargetState = 90,
    DoorState = 91,
    DoorRequest = 92,

    UdpBind = 80,
    UdpBindAck = 81,
    InputState = 82,
    Snapshot = 83,
    LobbyPos = 84,
    Ping = 85,
    Pong = 86,
    LanRoomBroadcast = 87,
    RoomFx = 88,
    DisplayNameUpdate = 89
}

public enum NetRejectReason : byte
{
    VersionMismatch = 0,
    RoomFull = 1,
    MatchInProgress = 2,
    ProtocolError = 3,
    Kicked = 4
}

public enum NetRoomPhase : byte
{
    Lobby = 0,
    MatchInProgress = 1
}

public enum NetDisconnectReason : byte
{
    HostLeft = 0,
    Kicked = 1,
    Timeout = 2,
    ProtocolError = 3,
    Left = 4
}
