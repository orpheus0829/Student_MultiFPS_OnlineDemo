using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public sealed class NetParticipantEntry
{
    private readonly string _participantId;
    private readonly string _displayName;
    private readonly string _modelId;
    private readonly bool _isHost;
    private readonly ushort _latencyMs;
    private readonly string _avatarId;

    public string ParticipantId { get { return _participantId; } }
    public string DisplayName { get { return _displayName; } }
    public string ModelId { get { return _modelId; } }
    public bool IsHost { get { return _isHost; } }
    public ushort LatencyMs { get { return _latencyMs; } }
    public string AvatarId { get { return _avatarId; } }

    public NetParticipantEntry(
        string participantId,
        string displayName,
        string modelId,
        bool isHost,
        ushort latencyMs = 0,
        string avatarId = "")
    {
        _participantId = participantId ?? string.Empty;
        _displayName = displayName ?? string.Empty;
        _modelId = modelId ?? string.Empty;
        _isHost = isHost;
        _latencyMs = latencyMs;
        _avatarId = avatarId ?? string.Empty;
    }
}

public sealed class NetAppearanceDetailMessage
{
    public string ParticipantId { get; }
    public string ModelId { get; }
    public string GloveSkinResourceId { get; }
    public string AccessoriesJson { get; }
    public string LoadoutJson { get; }
    public string AvatarId { get; }

    public NetAppearanceDetailMessage(string participantId, string modelId,
        string gloveSkinResourceId, string accessoriesJson, string loadoutJson,
        string avatarId = "")
    {
        ParticipantId = participantId ?? string.Empty;
        ModelId = modelId ?? string.Empty;
        GloveSkinResourceId = gloveSkinResourceId ?? string.Empty;
        AccessoriesJson = accessoriesJson ?? string.Empty;
        LoadoutJson = loadoutJson ?? string.Empty;
        AvatarId = avatarId ?? string.Empty;
    }
}

public sealed class NetHelloMessage
{
    private readonly ushort _protocolVersion;
    private readonly string _appVersion;
    private readonly string _playerName;
    private readonly string _modelId;
    private readonly ulong _clientNonce;
    private readonly string _avatarId;

    public ushort ProtocolVersion { get { return _protocolVersion; } }
    public string AppVersion { get { return _appVersion; } }
    public string PlayerName { get { return _playerName; } }
    public string ModelId { get { return _modelId; } }
    public ulong ClientNonce { get { return _clientNonce; } }
    public string AvatarId { get { return _avatarId; } }

    public NetHelloMessage(
        ushort protocolVersion,
        string appVersion,
        string playerName,
        string modelId,
        ulong clientNonce,
        string avatarId = "")
    {
        _protocolVersion = protocolVersion;
        _appVersion = appVersion ?? string.Empty;
        _playerName = playerName ?? string.Empty;
        _modelId = modelId ?? string.Empty;
        _clientNonce = clientNonce;
        _avatarId = avatarId ?? string.Empty;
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

public readonly struct NetLobbyPoseState
{
    public bool Grounded { get; }
    public float VerticalSpeed { get; }
    public float AimPitch { get; }
    public float AimProgress { get; }
    public bool Crouching { get; }
    public bool Sliding { get; }
    public bool Vaulting { get; }

    public static NetLobbyPoseState Default
    {
        get
        {
            return new NetLobbyPoseState(true, 0f, 0f, 0f, false, false, false);
        }
    }

    public NetLobbyPoseState(
        bool grounded,
        float verticalSpeed,
        float aimPitch,
        float aimProgress,
        bool crouching,
        bool sliding,
        bool vaulting)
    {
        Grounded = grounded;
        VerticalSpeed = verticalSpeed;
        AimPitch = aimPitch;
        AimProgress = aimProgress;
        Crouching = crouching;
        Sliding = sliding;
        Vaulting = vaulting;
    }
}

public readonly struct NetLobbyPosition
{
    public string ParticipantId { get; }
    public Vector3 Position { get; }
    public ushort Yaw { get; }
    public byte Mode { get; }
    public float MoveX { get; }
    public float MoveY { get; }
    public float Speed { get; }
    public bool Sprinting { get; }
    public bool Teleport { get; }
    public NetLobbyPoseState State { get; }

    public NetLobbyPosition(string participantId, Vector3 position, ushort yaw)
        : this(participantId, position, yaw, 0, 0f, 0f, 0f, false, false, NetLobbyPoseState.Default)
    {
    }

    public NetLobbyPosition(
        string participantId,
        Vector3 position,
        ushort yaw,
        byte mode = 0,
        float moveX = 0f,
        float moveY = 0f,
        float speed = 0f,
        bool sprinting = false,
        bool teleport = false,
        NetLobbyPoseState state = default(NetLobbyPoseState))
    {
        ParticipantId = participantId ?? string.Empty;
        Position = position;
        Yaw = yaw;
        Mode = mode;
        MoveX = moveX;
        MoveY = moveY;
        Speed = speed;
        Sprinting = sprinting;
        Teleport = teleport;
        State = state;
    }
}

public enum NetRoomFxKind : byte
{
    Shot = 1,
    Throw = 2,
    Impact = 4,
    BloodMist = 5,
    Melee = 6,
    Projectile = 7,
    Explosion = 8,
    TargetPose = 10,
    WeaponAction = 11,
    WeaponChanged = 12,
    PunchStart = 13,
    PunchEnd = 14,
    ThrowStart = 15,
    ThrowCancel = 16,
    ThrowableState = 17,
    MuzzleFlash = 18,
    ThrowableExposure = 19,
    ThrowRelease = 20,
    PlayerElectrocute = 21
}

public sealed class NetRoomFxMessage
{
    public NetRoomFxKind Kind { get; }
    public string ParticipantId { get; }
    public Vector3 Position { get; }
    public Vector3 Direction { get; }
    public string ResourceId { get; }
    public float Fuse { get; }
    public int TargetIndex { get; }
    public float Scale { get; }
    public int Surface { get; }
    public Quaternion Rotation { get; }
    public Vector3 AngularVelocity { get; }

    public NetRoomFxMessage(
        NetRoomFxKind kind,
        string participantId,
        Vector3 position,
        Vector3 direction,
        string resourceId,
        float fuse,
        int targetIndex,
        float scale = 1f,
        int surface = 0)
        : this(kind, participantId, position, direction, resourceId, fuse,
            targetIndex, scale, surface, Quaternion.identity, Vector3.zero)
    {
    }

    public NetRoomFxMessage(
        NetRoomFxKind kind,
        string participantId,
        Vector3 position,
        Vector3 direction,
        string resourceId,
        float fuse,
        int targetIndex,
        float scale,
        int surface,
        Quaternion rotation,
        Vector3 angularVelocity)
    {
        Kind = kind;
        ParticipantId = participantId ?? string.Empty;
        Position = position;
        Direction = direction;
        ResourceId = resourceId ?? string.Empty;
        Fuse = fuse;
        TargetIndex = targetIndex;
        Scale = scale;
        Surface = surface;
        Rotation = rotation;
        AngularVelocity = angularVelocity;
    }
}

public sealed class NetLobbyDamageRequest
{
    public int TargetIndex { get; }
    public string TargetParticipantId { get; }
    public float Damage { get; }
    public float BaseDamage { get; }
    public float BodyDamageFactor { get; }
    public byte BodyPart { get; }
    public Vector3 HitPoint { get; }
    public Vector3 HitDirection { get; }
    public string SourceId { get; }
    public string SourceName { get; }
    public string SourceIconId { get; }
    public int SourceWeaponCategory { get; }
    public int KillReasons { get; }
    public float RagdollImpulse { get; }
    public float HitDistance { get; }
    public float BaseHitScore { get; }
    public float DamageScorePerHealth { get; }
    public float WeaponScoreFactor { get; }
    public float DistanceScoreFactor { get; }
    public float BodyScoreFactor { get; }
    public float KillBonus { get; }
    public bool BypassArmor { get; }
    public bool AllowFriendlyFire { get; }

    public NetLobbyDamageRequest(
        int targetIndex,
        float damage,
        byte bodyPart,
        Vector3 hitPoint,
        Vector3 hitDirection)
        : this(targetIndex, damage, bodyPart, hitPoint, hitDirection,
            damage, 1f, string.Empty, string.Empty, string.Empty, -1, 0,
            0f, 0f, 0f, 1f, 1f, 1f, 1f, 0f, false, false, string.Empty)
    {
    }

    public NetLobbyDamageRequest(
        int targetIndex,
        float damage,
        byte bodyPart,
        Vector3 hitPoint,
        Vector3 hitDirection,
        float baseDamage,
        float bodyDamageFactor,
        string sourceId,
        string sourceName,
        string sourceIconId,
        int sourceWeaponCategory,
        int killReasons,
        float ragdollImpulse,
        float hitDistance,
        float baseHitScore,
        float damageScorePerHealth,
        float weaponScoreFactor,
        float distanceScoreFactor,
        float bodyScoreFactor,
        float killBonus,
        bool bypassArmor,
        bool allowFriendlyFire,
        string targetParticipantId)
    {
        TargetIndex = targetIndex;
        TargetParticipantId = targetParticipantId ?? string.Empty;
        Damage = damage;
        BaseDamage = baseDamage;
        BodyDamageFactor = bodyDamageFactor;
        BodyPart = bodyPart;
        HitPoint = hitPoint;
        HitDirection = hitDirection;
        SourceId = sourceId ?? string.Empty;
        SourceName = sourceName ?? string.Empty;
        SourceIconId = sourceIconId ?? string.Empty;
        SourceWeaponCategory = sourceWeaponCategory;
        KillReasons = killReasons;
        RagdollImpulse = ragdollImpulse;
        HitDistance = hitDistance;
        BaseHitScore = baseHitScore;
        DamageScorePerHealth = damageScorePerHealth;
        WeaponScoreFactor = weaponScoreFactor;
        DistanceScoreFactor = distanceScoreFactor;
        BodyScoreFactor = bodyScoreFactor;
        KillBonus = killBonus;
        BypassArmor = bypassArmor;
        AllowFriendlyFire = allowFriendlyFire;
    }
}

public sealed class NetLobbyTargetHealth
{
    public int TargetIndex { get; }
    public string TargetParticipantId { get; }
    public ushort Health { get; }
    public string InstigatorParticipantId { get; }
    public BodyPart BodyPart { get; }
    public DamageKillReason KillReasons { get; }
    public float AppliedDamage { get; }
    public int AwardedScore { get; }
    public bool WasKill { get; }
    public string SourceId { get; }
    public string SourceName { get; }
    public string SourceIconId { get; }
    public Vector3 HitPoint { get; }
    public Vector3 HitDirection { get; }

    public NetLobbyTargetHealth(int targetIndex, ushort health)
        : this(targetIndex, health, string.Empty, BodyPart.None,
            DamageKillReason.None, 0f, 0, false, string.Empty, string.Empty,
            string.Empty, Vector3.zero, Vector3.zero, string.Empty)
    {
    }

    public NetLobbyTargetHealth(
        int targetIndex,
        ushort health,
        string instigatorParticipantId,
        BodyPart bodyPart,
        DamageKillReason killReasons,
        float appliedDamage,
        int awardedScore,
        bool wasKill,
        string sourceId,
        string sourceName,
        string sourceIconId,
        Vector3 hitPoint,
        Vector3 hitDirection,
        string targetParticipantId)
    {
        TargetIndex = targetIndex;
        TargetParticipantId = targetParticipantId ?? string.Empty;
        Health = health;
        InstigatorParticipantId = instigatorParticipantId ?? string.Empty;
        BodyPart = bodyPart;
        KillReasons = killReasons;
        AppliedDamage = appliedDamage;
        AwardedScore = awardedScore;
        WasKill = wasKill;
        SourceId = sourceId ?? string.Empty;
        SourceName = sourceName ?? string.Empty;
        SourceIconId = sourceIconId ?? string.Empty;
        HitPoint = hitPoint;
        HitDirection = hitDirection;
    }
}

public sealed class NetLobbyActorHealthEntry
{
    public string ParticipantId { get; }
    public ushort Health { get; }

    public NetLobbyActorHealthEntry(string participantId, ushort health)
    {
        ParticipantId = participantId ?? string.Empty;
        Health = health;
    }
}

public sealed class NetLobbyActorHealthMessage
{
    public NetLobbyActorHealthEntry[] Entries { get; }

    public NetLobbyActorHealthMessage(NetLobbyActorHealthEntry[] entries)
    {
        Entries = entries ?? new NetLobbyActorHealthEntry[0];
    }
}

public sealed class NetRangeTargetLayout
{
    public string Name { get; }
    public float Health { get; }
    public RangeTargetMoveAxis MoveAxis { get; }
    public float MoveDistance { get; }
    public float MoveSpeed { get; }
    public bool AutoWander { get; }
    public bool ReverseOnObstacle { get; }
    public float PlacementDistance { get; }
    public float FallAngle { get; }
    public float FallDuration { get; }
    public float DeathDuration { get; }
    public float StandUpDuration { get; }

    public NetRangeTargetLayout(
        string name,
        float health,
        RangeTargetMoveAxis moveAxis,
        float moveDistance,
        float moveSpeed,
        bool autoWander,
        bool reverseOnObstacle,
        float placementDistance,
        float fallAngle,
        float fallDuration,
        float deathDuration,
        float standUpDuration)
    {
        Name = name ?? string.Empty;
        Health = health;
        MoveAxis = moveAxis;
        MoveDistance = moveDistance;
        MoveSpeed = moveSpeed;
        AutoWander = autoWander;
        ReverseOnObstacle = reverseOnObstacle;
        PlacementDistance = placementDistance;
        FallAngle = fallAngle;
        FallDuration = fallDuration;
        DeathDuration = deathDuration;
        StandUpDuration = standUpDuration;
    }
}

public sealed class NetRangeLayoutMessage
{
    public NetRangeTargetLayout[] Targets { get; }

    public NetRangeLayoutMessage(NetRangeTargetLayout[] targets)
    {
        Targets = targets ?? new NetRangeTargetLayout[0];
    }
}

public sealed class NetRangeTargetState
{
    public int TargetIndex { get; }
    public Vector3 Position { get; }
    public Quaternion Rotation { get; }
    public ushort Health { get; }

    public NetRangeTargetState(int targetIndex, Vector3 position, Quaternion rotation, ushort health)
    {
        TargetIndex = targetIndex;
        Position = position;
        Rotation = rotation;
        Health = health;
    }
}

public sealed class NetRangeTargetStateMessage
{
    public NetRangeTargetState[] States { get; }

    public NetRangeTargetStateMessage(NetRangeTargetState[] states)
    {
        States = states ?? new NetRangeTargetState[0];
    }
}

public sealed class NetDoorState
{
    public string Path { get; }
    public bool IsOpen { get; }
    public Quaternion StartRotation { get; }
    public float RotationProgress { get; }

    public NetDoorState(string path, bool isOpen, Quaternion startRotation,
        float rotationProgress)
    {
        Path = path ?? string.Empty;
        IsOpen = isOpen;
        StartRotation = startRotation;
        RotationProgress = rotationProgress;
    }
}

public sealed class NetDoorStateMessage
{
    public NetDoorState[] States { get; }

    public NetDoorStateMessage(NetDoorState[] states)
    {
        States = states ?? new NetDoorState[0];
    }
}

public sealed class NetTacticalSignalRequest
{
    public string SignalId { get; }
    public Vector3 RayOrigin { get; }
    public Vector3 RayDirection { get; }
    public Vector3 Position { get; }
    public byte TargetKind { get; }
    public byte TargetSlot { get; }
    public string EnemyModelId { get; }
    public string WeaponResourceId { get; }
    public bool Recognized { get; }

    public NetTacticalSignalRequest(string signalId, Vector3 rayOrigin, Vector3 rayDirection,
        Vector3 position, byte targetKind, byte targetSlot, string enemyModelId,
        string weaponResourceId, bool recognized)
    {
        SignalId = signalId ?? string.Empty;
        RayOrigin = rayOrigin;
        RayDirection = rayDirection;
        Position = position;
        TargetKind = targetKind;
        TargetSlot = targetSlot;
        EnemyModelId = enemyModelId ?? string.Empty;
        WeaponResourceId = weaponResourceId ?? string.Empty;
        Recognized = recognized;
    }
}

public sealed class NetTacticalSignalMessage
{
    public long Sequence { get; }
    public byte SenderSlot { get; }
    public string SenderId { get; }
    public string SenderName { get; }
    public int SenderTeam { get; }
    public byte RoundIndex { get; }
    public string SignalId { get; }
    public Vector3 Position { get; }
    public Color Color { get; }
    public float Duration { get; }
    public string IconResourceId { get; }
    public string EnemyModelId { get; }
    public string WeaponResourceId { get; }
    public string Notice { get; }
    public string VoiceText { get; }
    public string VoiceAudioResourceId { get; }
    public byte TargetKind { get; }
    public byte TargetSlot { get; }
    public Vector3 FollowLocalPosition { get; }
    public bool Recognized { get; }

    public NetTacticalSignalMessage(long sequence, byte senderSlot, string senderId,
        string senderName, int senderTeam, byte roundIndex, string signalId,
        Vector3 position, Color color, float duration, string iconResourceId,
        string enemyModelId, string weaponResourceId, string notice,
        string voiceText, string voiceAudioResourceId, byte targetKind,
        byte targetSlot, Vector3 followLocalPosition, bool recognized)
    {
        Sequence = sequence;
        SenderSlot = senderSlot;
        SenderId = senderId ?? string.Empty;
        SenderName = senderName ?? string.Empty;
        SenderTeam = senderTeam;
        RoundIndex = roundIndex;
        SignalId = signalId ?? string.Empty;
        Position = position;
        Color = color;
        Duration = duration;
        IconResourceId = iconResourceId ?? string.Empty;
        EnemyModelId = enemyModelId ?? string.Empty;
        WeaponResourceId = weaponResourceId ?? string.Empty;
        Notice = notice ?? string.Empty;
        VoiceText = voiceText ?? string.Empty;
        VoiceAudioResourceId = voiceAudioResourceId ?? string.Empty;
        TargetKind = targetKind;
        TargetSlot = targetSlot;
        FollowLocalPosition = followLocalPosition;
        Recognized = recognized;
    }
}

public sealed class NetPreparationStateMessage
{
    public bool Active { get; }
    public float Remaining { get; }
    public byte Inside { get; }
    public byte Total { get; }
    public bool Majority { get; }
    public string Destination { get; }

    public NetPreparationStateMessage(
        bool active,
        float remaining,
        byte inside,
        byte total,
        bool majority,
        string destination)
    {
        Active = active;
        Remaining = remaining;
        Inside = inside;
        Total = total;
        Majority = majority;
        Destination = destination ?? string.Empty;
    }
}

public readonly struct NetTeamSnapshot
{
    public byte Team { get; }
    public int Score { get; }
    public int RoundWins { get; }

    public NetTeamSnapshot(byte team, int score, int roundWins)
    {
        Team = team;
        Score = score;
        RoundWins = roundWins;
    }
}

public readonly struct NetEntitySnapshot
{
    public byte Slot { get; }
    public Vector3 Position { get; }
    public ushort Yaw { get; }
    public ushort Health { get; }
    public byte Flags { get; }
    public int Kills { get; }
    public int Deaths { get; }
    public int Assists { get; }
    public int Score { get; }
    public NetLobbyPoseState Pose { get; }

    public NetEntitySnapshot(byte slot, Vector3 position, ushort yaw, ushort health,
        byte flags, int kills, int deaths, int assists, int score)
        : this(slot, position, yaw, health, flags, kills, deaths, assists, score,
            NetLobbyPoseState.Default)
    {
    }

    public NetEntitySnapshot(byte slot, Vector3 position, ushort yaw, ushort health,
        byte flags, int kills, int deaths, int assists, int score, NetLobbyPoseState pose)
    {
        Slot = slot;
        Position = position;
        Yaw = yaw;
        Health = health;
        Flags = flags;
        Kills = kills;
        Deaths = deaths;
        Assists = assists;
        Score = score;
        Pose = pose;
    }
}

public readonly struct NetInputCommand
{
    public byte Action { get; }
    public byte Phase { get; }
    public Vector2 Value { get; }

    public NetInputCommand(byte action, byte phase, Vector2 value)
    {
        Action = action;
        Phase = phase;
        Value = value;
    }
}

public sealed class NetInputBatchMessage
{
    public uint Sequence { get; }
    public uint BaseSequence { get; }
    public byte Slot { get; }
    public IReadOnlyList<NetInputCommand> Commands { get; }

    public NetInputBatchMessage(uint sequence, byte slot, IEnumerable<NetInputCommand> commands)
    {
        Sequence = sequence;
        BaseSequence = sequence;
        Slot = slot;
        Commands = commands != null
            ? new List<NetInputCommand>(commands)
            : new List<NetInputCommand>();
    }

    public NetInputBatchMessage(uint sequence, byte slot,
        IEnumerable<NetInputCommand> commands, uint baseSequence)
    {
        Sequence = sequence;
        BaseSequence = baseSequence;
        Slot = slot;
        Commands = commands != null
            ? new List<NetInputCommand>(commands)
            : new List<NetInputCommand>();
    }
}

public sealed class NetSnapshotMessage
{
    public uint Sequence { get; }
    public byte State { get; }
    public byte RoundIndex { get; }
    public float RoundTimeRemaining { get; }
    public float PreparationProgress { get; }
    public IReadOnlyList<NetTeamSnapshot> Teams { get; }
    public IReadOnlyList<NetEntitySnapshot> Entities { get; }
    public bool Full { get; }

    public NetSnapshotMessage(uint sequence, byte state, byte roundIndex,
        float roundTimeRemaining, IEnumerable<NetTeamSnapshot> teams,
        IEnumerable<NetEntitySnapshot> entities)
        : this(sequence, state, roundIndex, roundTimeRemaining, teams,
            entities, true, 0f)
    {
    }

    public NetSnapshotMessage(uint sequence, byte state, byte roundIndex,
        float roundTimeRemaining, IEnumerable<NetTeamSnapshot> teams,
        IEnumerable<NetEntitySnapshot> entities, bool full)
        : this(sequence, state, roundIndex, roundTimeRemaining, teams,
            entities, full, 0f)
    {
    }

    public NetSnapshotMessage(uint sequence, byte state, byte roundIndex,
        float roundTimeRemaining, IEnumerable<NetTeamSnapshot> teams,
        IEnumerable<NetEntitySnapshot> entities, bool full,
        float preparationProgress)
    {
        Sequence = sequence;
        State = state;
        RoundIndex = roundIndex;
        RoundTimeRemaining = roundTimeRemaining;
        PreparationProgress = preparationProgress;
        Teams = teams != null ? new List<NetTeamSnapshot>(teams) : new List<NetTeamSnapshot>();
        Entities = entities != null ? new List<NetEntitySnapshot>(entities) : new List<NetEntitySnapshot>();
        Full = full;
    }
}

public readonly struct NetMatchSlot
{
    public int Slot { get; }
    public int Team { get; }
    public string DisplayName { get; }
    public string ModelId { get; }
    public string ParticipantId { get; }
    public string AvatarId { get; }
    public bool IsAI { get; }
    public bool IsLocalPlayer { get; }
    public byte Difficulty { get; }
    public string LoadoutJson { get; }

    public NetMatchSlot(int slot, int team, string displayName, string modelId,
        string participantId, string avatarId, bool isAI, bool isLocalPlayer,
        byte difficulty, string loadoutJson = "")
    {
        Slot = slot;
        Team = team;
        DisplayName = displayName ?? string.Empty;
        ModelId = modelId ?? string.Empty;
        ParticipantId = participantId ?? string.Empty;
        AvatarId = avatarId ?? string.Empty;
        IsAI = isAI;
        IsLocalPlayer = isLocalPlayer;
        Difficulty = difficulty;
        LoadoutJson = loadoutJson ?? string.Empty;
    }
}

public sealed class NetMatchStartMessage
{
    public string ModeId { get; }
    public string MapId { get; }
    public string SceneName { get; }
    public IReadOnlyList<NetMatchSlot> Slots { get; }

    public NetMatchStartMessage(string modeId, string mapId, string sceneName,
        IEnumerable<NetMatchSlot> slots)
    {
        ModeId = modeId ?? string.Empty;
        MapId = mapId ?? string.Empty;
        SceneName = sceneName ?? string.Empty;
        Slots = slots != null ? new List<NetMatchSlot>(slots) : new List<NetMatchSlot>();
    }
}

public readonly struct NetWeaponKillReasonCount
{
    public int Reason { get; }
    public int Count { get; }

    public NetWeaponKillReasonCount(int reason, int count)
    {
        Reason = reason;
        Count = count;
    }
}

public sealed class NetWeaponStat
{
    public string WeaponId { get; }
    public string WeaponName { get; }
    public string SilhouetteResourceId { get; }
    public byte Category { get; }
    public int Kills { get; }
    public int Score { get; }
    public int StreakKills { get; }
    public int ThrowableEffectApplications { get; }
    public IReadOnlyList<NetWeaponKillReasonCount> KillReasons { get; }

    public NetWeaponStat(string weaponId, string weaponName, string silhouetteResourceId,
        byte category, int kills, int score, int streakKills,
        int throwableEffectApplications,
        IEnumerable<NetWeaponKillReasonCount> killReasons)
    {
        WeaponId = weaponId ?? string.Empty;
        WeaponName = weaponName ?? string.Empty;
        SilhouetteResourceId = silhouetteResourceId ?? string.Empty;
        Category = category;
        Kills = kills;
        Score = score;
        StreakKills = streakKills;
        ThrowableEffectApplications = throwableEffectApplications;
        KillReasons = killReasons != null
            ? new List<NetWeaponKillReasonCount>(killReasons)
            : new List<NetWeaponKillReasonCount>();
    }
}

public sealed class NetParticipantResult
{
    public byte Slot { get; }
    public string ParticipantId { get; }
    public string PlayerName { get; }
    public string ModelId { get; }
    public string AvatarId { get; }
    public int Kills { get; }
    public int HeadshotKills { get; }
    public int BestKillStreak { get; }
    public int Deaths { get; }
    public int Assists { get; }
    public int Score { get; }
    public int Team { get; }
    public string PrimaryWeaponResourceId { get; }
    public bool LeftEarly { get; }
    public int Rank { get; }
    public IReadOnlyList<NetWeaponStat> Weapons { get; }

    public NetParticipantResult(byte slot, string participantId, string playerName,
        string modelId, string avatarId, int kills, int headshotKills,
        int bestKillStreak, int deaths, int assists, int score,
        IEnumerable<NetWeaponStat> weapons)
        : this(slot, participantId, playerName, modelId, avatarId, kills,
            headshotKills, bestKillStreak, deaths, assists, score, 0,
            string.Empty, false, 0, weapons)
    {
    }

    public NetParticipantResult(byte slot, string participantId, string playerName,
        string modelId, string avatarId, int kills, int headshotKills,
        int bestKillStreak, int deaths, int assists, int score, int team,
        string primaryWeaponResourceId, bool leftEarly, int rank,
        IEnumerable<NetWeaponStat> weapons)
    {
        Slot = slot;
        ParticipantId = participantId ?? string.Empty;
        PlayerName = playerName ?? string.Empty;
        ModelId = modelId ?? string.Empty;
        AvatarId = avatarId ?? string.Empty;
        Kills = kills;
        HeadshotKills = headshotKills;
        BestKillStreak = bestKillStreak;
        Deaths = deaths;
        Assists = assists;
        Score = score;
        Team = team;
        PrimaryWeaponResourceId = primaryWeaponResourceId ?? string.Empty;
        LeftEarly = leftEarly;
        Rank = rank;
        Weapons = weapons != null
            ? new List<NetWeaponStat>(weapons)
            : new List<NetWeaponStat>();
    }
}

public sealed class NetMatchResultMessage
{
    public int WinningTeam { get; }
    public byte RoundIndex { get; }
    public int HighlightSlot { get; }
    public int FriendlyScore { get; }
    public int HostileScore { get; }
    public IReadOnlyList<NetTeamSnapshot> Teams { get; }
    public IReadOnlyList<NetParticipantResult> Results { get; }

    public NetMatchResultMessage(int winningTeam, byte roundIndex, int highlightSlot,
        int friendlyScore, int hostileScore, IEnumerable<NetTeamSnapshot> teams,
        IEnumerable<NetParticipantResult> results)
    {
        WinningTeam = winningTeam;
        RoundIndex = roundIndex;
        HighlightSlot = highlightSlot;
        FriendlyScore = friendlyScore;
        HostileScore = hostileScore;
        Teams = teams != null ? new List<NetTeamSnapshot>(teams) : new List<NetTeamSnapshot>();
        Results = results != null
            ? new List<NetParticipantResult>(results)
            : new List<NetParticipantResult>();
    }
}

public readonly struct NetBombMoney
{
    public byte Slot { get; }
    public int Money { get; }

    public NetBombMoney(byte slot, int money)
    {
        Slot = slot;
        Money = money;
    }
}

public sealed class NetBombStateMessage
{
    public byte State { get; }
    public byte CarrierSlot { get; }
    public byte SiteIndex { get; }
    public Vector3 Position { get; }
    public Quaternion Rotation { get; }
    public float FuseRemaining { get; }
    public float InteractionProgress { get; }
    public byte Interaction { get; }
    public byte InteractionSlot { get; }
    public int AttackerTeam { get; }
    public int DefenderTeam { get; }
    public float BuyWindowRemaining { get; }
    public bool BuyWindowOpen { get; }
    public byte RoundIndex { get; }
    public bool CarrierSelected { get; }
    public IReadOnlyList<NetBombMoney> Money { get; }

    public NetBombStateMessage(byte state, byte carrierSlot, byte siteIndex,
        Vector3 position, float fuseRemaining, float interactionProgress,
        byte interaction, byte interactionSlot, int attackerTeam, int defenderTeam,
        float buyWindowRemaining, bool buyWindowOpen, byte roundIndex,
        IEnumerable<NetBombMoney> money)
        : this(state, carrierSlot, siteIndex, position, Quaternion.identity,
            fuseRemaining, interactionProgress, interaction, interactionSlot,
            attackerTeam, defenderTeam, buyWindowRemaining, buyWindowOpen,
            roundIndex, money)
    {
    }

    public NetBombStateMessage(byte state, byte carrierSlot, byte siteIndex,
        Vector3 position, Quaternion rotation, float fuseRemaining,
        float interactionProgress, byte interaction, byte interactionSlot,
        int attackerTeam, int defenderTeam, float buyWindowRemaining,
        bool buyWindowOpen, byte roundIndex, IEnumerable<NetBombMoney> money,
        bool carrierSelected = false)
    {
        State = state;
        CarrierSlot = carrierSlot;
        SiteIndex = siteIndex;
        Position = position;
        Rotation = rotation;
        FuseRemaining = fuseRemaining;
        InteractionProgress = interactionProgress;
        Interaction = interaction;
        InteractionSlot = interactionSlot;
        AttackerTeam = attackerTeam;
        DefenderTeam = defenderTeam;
        BuyWindowRemaining = buyWindowRemaining;
        BuyWindowOpen = buyWindowOpen;
        RoundIndex = roundIndex;
        CarrierSelected = carrierSelected;
        Money = money != null
            ? new List<NetBombMoney>(money)
            : new List<NetBombMoney>();
    }
}

public enum NetDroppedEquipmentKind : byte
{
    Spawn = 0,
    Remove = 1,
    Impact = 2,
    SpawnRequest = 3,
    RemoveRequest = 4,
    SyncRequest = 5,
    Pose = 6,
    ImpactRequest = 7
}

public sealed class NetDroppedEquipmentMessage
{
    public byte Kind { get; }
    public int NetworkId { get; }
    public bool IsThrowable { get; }
    public string WeaponResourceId { get; }
    public int MagazineAmmo { get; }
    public int ReserveAmmo { get; }
    public string ThrowableResourceId { get; }
    public byte ThrowableCategory { get; }
    public int ThrowableCapacity { get; }
    public Vector3 Position { get; }
    public Quaternion Rotation { get; }
    public Vector3 Scale { get; }
    public Vector3 Velocity { get; }
    public float LifetimeSeconds { get; }
    public Vector3 Direction { get; }
    public float Impulse { get; }
    public Vector3 HitPoint { get; }

    public NetDroppedEquipmentMessage(int networkId)
    {
        Kind = (byte)NetDroppedEquipmentKind.Remove;
        NetworkId = networkId;
        WeaponResourceId = string.Empty;
        ThrowableResourceId = string.Empty;
        Rotation = Quaternion.identity;
        Scale = Vector3.one;
    }

    public NetDroppedEquipmentMessage(NetDroppedEquipmentKind kind)
    {
        Kind = (byte)kind;
        NetworkId = 0;
        WeaponResourceId = string.Empty;
        ThrowableResourceId = string.Empty;
        Rotation = Quaternion.identity;
        Scale = Vector3.one;
    }

    public NetDroppedEquipmentMessage(int networkId, NetDroppedEquipmentKind kind)
    {
        Kind = (byte)kind;
        NetworkId = networkId;
        WeaponResourceId = string.Empty;
        ThrowableResourceId = string.Empty;
        Rotation = Quaternion.identity;
        Scale = Vector3.one;
    }

    public NetDroppedEquipmentMessage(
        int networkId,
        bool isThrowable,
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        string throwableResourceId,
        byte throwableCategory,
        int throwableCapacity,
        Vector3 position,
        Quaternion rotation,
        Vector3 scale,
        Vector3 velocity,
        float lifetimeSeconds,
        NetDroppedEquipmentKind kind)
    {
        Kind = (byte)kind;
        NetworkId = networkId;
        IsThrowable = isThrowable;
        WeaponResourceId = weaponResourceId ?? string.Empty;
        MagazineAmmo = magazineAmmo;
        ReserveAmmo = reserveAmmo;
        ThrowableResourceId = throwableResourceId ?? string.Empty;
        ThrowableCategory = throwableCategory;
        ThrowableCapacity = throwableCapacity;
        Position = position;
        Rotation = rotation;
        Scale = scale;
        Velocity = velocity;
        LifetimeSeconds = lifetimeSeconds;
    }

    public NetDroppedEquipmentMessage(
        int networkId,
        bool isThrowable,
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        string throwableResourceId,
        byte throwableCategory,
        int throwableCapacity,
        Vector3 position,
        Quaternion rotation,
        Vector3 scale,
        Vector3 velocity,
        float lifetimeSeconds)
    {
        Kind = (byte)NetDroppedEquipmentKind.Spawn;
        NetworkId = networkId;
        IsThrowable = isThrowable;
        WeaponResourceId = weaponResourceId ?? string.Empty;
        MagazineAmmo = magazineAmmo;
        ReserveAmmo = reserveAmmo;
        ThrowableResourceId = throwableResourceId ?? string.Empty;
        ThrowableCategory = throwableCategory;
        ThrowableCapacity = throwableCapacity;
        Position = position;
        Rotation = rotation;
        Scale = scale;
        Velocity = velocity;
        LifetimeSeconds = lifetimeSeconds;
    }

    public NetDroppedEquipmentMessage(int networkId, Vector3 position, Quaternion rotation, Vector3 scale)
    {
        Kind = (byte)NetDroppedEquipmentKind.Pose;
        NetworkId = networkId;
        Position = position;
        Rotation = rotation;
        Scale = scale;
        WeaponResourceId = string.Empty;
        ThrowableResourceId = string.Empty;
    }

    public NetDroppedEquipmentMessage(int networkId, Vector3 direction, float impulse, Vector3 hitPoint)
        : this(networkId, direction, impulse, hitPoint, NetDroppedEquipmentKind.Impact)
    {
    }

    public NetDroppedEquipmentMessage(int networkId, Vector3 direction, float impulse,
        Vector3 hitPoint, NetDroppedEquipmentKind kind)
    {
        Kind = (byte)kind;
        NetworkId = networkId;
        Direction = direction;
        Impulse = impulse;
        HitPoint = hitPoint;
        WeaponResourceId = string.Empty;
        ThrowableResourceId = string.Empty;
        Rotation = Quaternion.identity;
        Scale = Vector3.one;
    }
}

public enum NetBombEventKind : byte
{
    Spawned = 0,
    Planted = 1,
    Defused = 2,
    Exploded = 3,
    RoundWon = 4
}

public sealed class NetBombEventMessage
{
    public byte Kind { get; }
    public byte Slot { get; }
    public byte SiteIndex { get; }
    public int WinningTeam { get; }

    public NetBombEventMessage(byte kind, byte slot, byte siteIndex, int winningTeam)
    {
        Kind = kind;
        Slot = slot;
        SiteIndex = siteIndex;
        WinningTeam = winningTeam;
    }
}

public sealed class NetEconomyUpdateMessage
{
    public byte Slot { get; }
    public int Money { get; }
    public float Armor { get; }
    public bool Helmet { get; }
    public float HelmetDurability { get; }

    public NetEconomyUpdateMessage(byte slot, int money, float armor, bool helmet)
        : this(slot, money, armor, helmet, -1f)
    {
    }

    public NetEconomyUpdateMessage(byte slot, int money, float armor, bool helmet,
        float helmetDurability)
    {
        Slot = slot;
        Money = money;
        Armor = armor;
        Helmet = helmet;
        HelmetDurability = helmetDurability;
    }
}

public sealed class NetKillEventMessage
{
    public byte KillerSlot { get; }
    public byte VictimSlot { get; }
    public string WeaponId { get; }
    public string WeaponName { get; }
    public bool WasHeadshot { get; }
    public byte WeaponCategory { get; }
    public int RoundIndex { get; }

    public NetKillEventMessage(byte killerSlot, byte victimSlot, string weaponId,
        string weaponName, bool wasHeadshot, byte weaponCategory, int roundIndex)
    {
        KillerSlot = killerSlot;
        VictimSlot = victimSlot;
        WeaponId = weaponId ?? string.Empty;
        WeaponName = weaponName ?? string.Empty;
        WasHeadshot = wasHeadshot;
        WeaponCategory = weaponCategory;
        RoundIndex = roundIndex;
    }
}

public sealed class NetDamageAppliedMessage
{
    public byte InstigatorSlot { get; }
    public byte TargetSlot { get; }
    public byte BodyPart { get; }
    public byte KillReasons { get; }
    public int AwardedScore { get; }
    public float AppliedDamage { get; }
    public string SourceId { get; }
    public string SourceName { get; }
    public string SourceIconId { get; }
    public bool WasKill { get; }

    public NetDamageAppliedMessage(byte instigatorSlot, byte targetSlot, byte bodyPart,
        byte killReasons, int awardedScore, float appliedDamage, string sourceId,
        string sourceName, string sourceIconId, bool wasKill)
    {
        InstigatorSlot = instigatorSlot;
        TargetSlot = targetSlot;
        BodyPart = bodyPart;
        KillReasons = killReasons;
        AwardedScore = awardedScore;
        AppliedDamage = appliedDamage;
        SourceId = sourceId ?? string.Empty;
        SourceName = sourceName ?? string.Empty;
        SourceIconId = sourceIconId ?? string.Empty;
        WasKill = wasKill;
    }
}

public sealed class NetChatMessage
{
    public string SenderId { get; }
    public string SenderName { get; }
    public string Text { get; }
    public byte Channel { get; }
    public int Team { get; }
    public float Time { get; }

    public NetChatMessage(
        string senderId,
        string senderName,
        string text,
        byte channel,
        int team,
        float time)
    {
        SenderId = senderId ?? string.Empty;
        SenderName = senderName ?? string.Empty;
        Text = text ?? string.Empty;
        Channel = channel;
        Team = team;
        Time = time;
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
        writer.WriteString(Limit(message.AvatarId, NetConstants.MaxResourceIdLength));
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
        string avatarId = string.Empty;
        if (!reader.Failed && reader.Remaining >= 2)
        {
            avatarId = reader.ReadString(NetConstants.MaxResourceIdLength);
        }
        if (reader.Failed)
        {
            return false;
        }
        message = new NetHelloMessage(protocolVersion, appVersion, playerName, modelId,
            clientNonce, avatarId);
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

    public static ushort QuantizeYaw(float degrees)
    {
        float wrapped = degrees % 360f;
        if (wrapped < 0f)
        {
            wrapped += 360f;
        }
        int scaled = (int)(wrapped / 360f * 65535f + 0.5f);
        if (scaled >= 65536)
        {
            scaled = 65535;
        }
        return (ushort)scaled;
    }

    public static float DequantizeYaw(ushort value)
    {
        return value / 65535f * 360f;
    }

    private static sbyte QuantizeAxis(float value)
    {
        return (sbyte)Mathf.RoundToInt(Mathf.Clamp(value, -1f, 1f) * 127f);
    }

    private static float DequantizeAxis(byte value)
    {
        return unchecked((sbyte)value) / 127f;
    }

    private static byte QuantizeLobbySpeed(float value)
    {
        return (byte)Mathf.RoundToInt(Mathf.Clamp(value, 0f, 12.75f) / 12.75f * 255f);
    }

    private static float DequantizeLobbySpeed(byte value)
    {
        return value / 255f * 12.75f;
    }

    private static byte QuantizeLobbyRange(float value, float range)
    {
        float normalized = Mathf.Clamp01((Mathf.Clamp(value, -range, range) + range) / (range * 2f));
        return (byte)Mathf.RoundToInt(normalized * 255f);
    }

    private static float DequantizeLobbyRange(byte value, float range)
    {
        return value / 255f * range * 2f - range;
    }

    private static byte QuantizeLobbyUnit(float value)
    {
        return (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);
    }

    private static float DequantizeLobbyUnit(byte value)
    {
        return value / 255f;
    }

    private const byte LobbyPoseExtendedFlag = 0x80;
    private const byte LobbyPoseGroundedFlag = 4;
    private const byte LobbyPoseCrouchingFlag = 8;
    private const byte LobbyPoseSlidingFlag = 16;
    private const byte LobbyPoseVaultingFlag = 32;
    private const float LobbyVerticalSpeedRange = 24f;
    private const float LobbyAimPitchRange = 90f;
    private const int MaxThrowableCountEntries = 8;

    private static void WriteLobbyPoseExtension(
        NetWriter writer,
        byte mode,
        float moveX,
        float moveY,
        float speed,
        bool sprinting,
        bool teleport,
        NetLobbyPoseState state)
    {
        writer.WriteByte(mode);
        writer.WriteByte(unchecked((byte)QuantizeAxis(moveX)));
        writer.WriteByte(unchecked((byte)QuantizeAxis(moveY)));
        writer.WriteByte(QuantizeLobbySpeed(speed));
        byte flags = LobbyPoseExtendedFlag;
        if (sprinting) flags |= 1;
        if (teleport) flags |= 2;
        if (state.Grounded) flags |= LobbyPoseGroundedFlag;
        if (state.Crouching) flags |= LobbyPoseCrouchingFlag;
        if (state.Sliding) flags |= LobbyPoseSlidingFlag;
        if (state.Vaulting) flags |= LobbyPoseVaultingFlag;
        writer.WriteByte(flags);
        writer.WriteByte(QuantizeLobbyRange(state.VerticalSpeed, LobbyVerticalSpeedRange));
        writer.WriteByte(QuantizeLobbyRange(state.AimPitch, LobbyAimPitchRange));
        writer.WriteByte(QuantizeLobbyUnit(state.AimProgress));
    }

    private static void ReadLobbyPoseExtension(
        NetReader reader,
        out byte mode,
        out float moveX,
        out float moveY,
        out float speed,
        out bool sprinting,
        out bool teleport,
        out NetLobbyPoseState state)
    {
        state = NetLobbyPoseState.Default;
        if (reader.Remaining >= 5)
        {
            mode = reader.ReadByte();
            moveX = DequantizeAxis(reader.ReadByte());
            moveY = DequantizeAxis(reader.ReadByte());
            speed = DequantizeLobbySpeed(reader.ReadByte());
            byte flags = reader.ReadByte();
            sprinting = (flags & 1) != 0;
            teleport = (flags & 2) != 0;
            if ((flags & LobbyPoseExtendedFlag) != 0 && reader.Remaining >= 3)
            {
                byte verticalSpeed = reader.ReadByte();
                byte aimPitch = reader.ReadByte();
                byte aimProgress = reader.ReadByte();
                state = new NetLobbyPoseState(
                    (flags & LobbyPoseGroundedFlag) != 0,
                    DequantizeLobbyRange(verticalSpeed, LobbyVerticalSpeedRange),
                    DequantizeLobbyRange(aimPitch, LobbyAimPitchRange),
                    DequantizeLobbyUnit(aimProgress),
                    (flags & LobbyPoseCrouchingFlag) != 0,
                    (flags & LobbyPoseSlidingFlag) != 0,
                    (flags & LobbyPoseVaultingFlag) != 0);
            }
            return;
        }
        mode = 0;
        moveX = 0f;
        moveY = 0f;
        speed = 0f;
        sprinting = false;
        teleport = false;
    }

    public static byte[] EncodeLobbyPosition(Vector3 position, ushort yaw)
    {
        return EncodeLobbyPosition(position, yaw, 0, 0f, 0f, 0f, false, false, NetLobbyPoseState.Default);
    }

    public static byte[] EncodeLobbyPosition(
        Vector3 position,
        ushort yaw,
        byte mode = 0,
        float moveX = 0f,
        float moveY = 0f,
        float speed = 0f,
        bool sprinting = false,
        bool teleport = false)
    {
        return EncodeLobbyPosition(position, yaw, mode, moveX, moveY, speed, sprinting, teleport,
            NetLobbyPoseState.Default);
    }

    public static byte[] EncodeLobbyPosition(
        Vector3 position,
        ushort yaw,
        byte mode,
        float moveX,
        float moveY,
        float speed,
        bool sprinting,
        bool teleport,
        NetLobbyPoseState state)
    {
        NetWriter writer = new NetWriter(24);
        writer.WriteVector3(position);
        writer.WriteUInt16(yaw);
        WriteLobbyPoseExtension(writer, mode, moveX, moveY, speed, sprinting, teleport, state);
        return writer.ToArray();
    }

    public static bool TryDecodeLobbyPosition(
        byte[] data,
        int offset,
        int length,
        out Vector3 position,
        out ushort yaw)
    {
        byte mode;
        float moveX;
        float moveY;
        float speed;
        bool sprinting;
        bool teleport;
        NetLobbyPoseState state;
        return TryDecodeLobbyPosition(data, offset, length, out position, out yaw,
            out mode, out moveX, out moveY, out speed, out sprinting, out teleport, out state);
    }

    public static bool TryDecodeLobbyPosition(
        byte[] data,
        int offset,
        int length,
        out Vector3 position,
        out ushort yaw,
        out byte mode,
        out float moveX,
        out float moveY,
        out float speed,
        out bool sprinting,
        out bool teleport)
    {
        NetLobbyPoseState state;
        return TryDecodeLobbyPosition(data, offset, length, out position, out yaw,
            out mode, out moveX, out moveY, out speed, out sprinting, out teleport, out state);
    }

    public static bool TryDecodeLobbyPosition(
        byte[] data,
        int offset,
        int length,
        out Vector3 position,
        out ushort yaw,
        out byte mode,
        out float moveX,
        out float moveY,
        out float speed,
        out bool sprinting,
        out bool teleport,
        out NetLobbyPoseState state)
    {
        position = Vector3.zero;
        yaw = 0;
        mode = 0;
        moveX = 0f;
        moveY = 0f;
        speed = 0f;
        sprinting = false;
        teleport = false;
        state = NetLobbyPoseState.Default;
        if (data == null || length < 14)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        position = reader.ReadVector3();
        yaw = reader.ReadUInt16();
        if (!reader.Failed)
        {
            ReadLobbyPoseExtension(reader, out mode, out moveX, out moveY,
                out speed, out sprinting, out teleport, out state);
        }
        return !reader.Failed;
    }

    public static byte[] EncodeLobbyPosBatch(IReadOnlyList<NetLobbyPosition> entries)
    {
        NetWriter writer = new NetWriter();
        int count = entries != null ? entries.Count : 0;
        if (count > byte.MaxValue)
        {
            count = byte.MaxValue;
        }
        writer.WriteByte((byte)count);
        for (int i = 0; i < count; i++)
        {
            NetLobbyPosition entry = entries[i];
            writer.WriteString(Limit(entry.ParticipantId, NetConstants.MaxNameLength + 8));
            writer.WriteVector3(entry.Position);
            writer.WriteUInt16(entry.Yaw);
            WriteLobbyPoseExtension(writer, entry.Mode, entry.MoveX, entry.MoveY,
                entry.Speed, entry.Sprinting, entry.Teleport, entry.State);
        }
        return writer.ToArray();
    }

    public static bool TryDecodeLobbyPosBatch(
        byte[] data,
        int offset,
        int length,
        out List<NetLobbyPosition> entries)
    {
        entries = null;
        if (data == null || length < 1)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        int count = reader.ReadByte();
        List<NetLobbyPosition> parsed = new List<NetLobbyPosition>(count);
        for (int i = 0; i < count; i++)
        {
            string participantId = reader.ReadString(NetConstants.MaxNameLength + 8);
            Vector3 position = reader.ReadVector3();
            ushort yaw = reader.ReadUInt16();
            if (reader.Failed)
            {
                return false;
            }
            byte mode;
            float moveX;
            float moveY;
            float speed;
            bool sprinting;
            bool teleport;
            NetLobbyPoseState state;
            ReadLobbyPoseExtension(reader, out mode, out moveX, out moveY,
                out speed, out sprinting, out teleport, out state);
            if (reader.Failed)
            {
                return false;
            }
            parsed.Add(new NetLobbyPosition(participantId, position, yaw,
                mode, moveX, moveY, speed, sprinting, teleport, state));
        }
        entries = parsed;
        return !reader.Failed;
    }

    public static byte[] EncodeRoomFx(NetRoomFxMessage message)
    {
        NetWriter writer = new NetWriter(64);
        writer.WriteByte((byte)message.Kind);
        writer.WriteString(Limit(message.ParticipantId, NetConstants.MaxNameLength + 8));
        writer.WriteVector3(message.Position);
        writer.WriteVector3(message.Direction);
        writer.WriteString(Limit(message.ResourceId, 160));
        writer.WriteFloat(message.Fuse);
        writer.WriteInt32(message.TargetIndex);
        writer.WriteFloat(message.Scale);
        writer.WriteInt32(message.Surface);
        writer.WriteFloat(message.Rotation.x);
        writer.WriteFloat(message.Rotation.y);
        writer.WriteFloat(message.Rotation.z);
        writer.WriteFloat(message.Rotation.w);
        writer.WriteVector3(message.AngularVelocity);
        return writer.ToArray();
    }

    public static bool TryDecodeRoomFx(
        byte[] data,
        int offset,
        int length,
        out NetRoomFxMessage message)
    {
        message = null;
        if (data == null || length < 4)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        NetRoomFxKind kind = (NetRoomFxKind)reader.ReadByte();
        string participantId = reader.ReadString(NetConstants.MaxNameLength + 8);
        Vector3 position = reader.ReadVector3();
        Vector3 direction = reader.ReadVector3();
        string resourceId = reader.ReadString(160);
        float fuse = reader.ReadFloat();
        int targetIndex = reader.ReadInt32();
        float scale = reader.Failed ? 1f : reader.ReadFloat();
        int surface = reader.Failed ? 0 : reader.ReadInt32();
        if (reader.Failed)
        {
            return false;
        }
        Quaternion rotation = Quaternion.identity;
        Vector3 angularVelocity = Vector3.zero;
        if (reader.Remaining >= 28)
        {
            float rx = reader.ReadFloat();
            float ry = reader.ReadFloat();
            float rz = reader.ReadFloat();
            float rw = reader.ReadFloat();
            angularVelocity = reader.ReadVector3();
            if (reader.Failed)
            {
                return false;
            }
            rotation = new Quaternion(rx, ry, rz, rw);
        }
        message = new NetRoomFxMessage(kind, participantId, position, direction,
            resourceId, fuse, targetIndex, scale, surface, rotation, angularVelocity);
        return true;
    }

    public static byte[] EncodeRangeLayoutRequest()
    {
        NetWriter writer = new NetWriter(4);
        writer.WriteByte(1);
        return writer.ToArray();
    }

    public static bool TryDecodeRangeLayoutRequest(byte[] data, int offset, int length)
    {
        return data != null && offset >= 0 && length >= 1 &&
            offset + length <= data.Length && data[offset] == 1;
    }

    public static byte[] EncodeRangeLayout(NetRangeLayoutMessage message)
    {
        NetRangeTargetLayout[] targets = message != null && message.Targets != null
            ? message.Targets : new NetRangeTargetLayout[0];
        int count = Mathf.Min(targets.Length, 128);
        NetWriter writer = new NetWriter(256);
        writer.WriteInt32(count);
        for (int i = 0; i < count; i++)
        {
            NetRangeTargetLayout target = targets[i];
            if (target == null)
            {
                target = new NetRangeTargetLayout(string.Empty, 100f,
                    RangeTargetMoveAxis.Stationary, 0f, 0f, false, false, 0f, 0f, 0f, 0f, 0f);
            }
            writer.WriteString(Limit(target.Name ?? string.Empty, 64));
            writer.WriteFloat(target.Health);
            writer.WriteInt32((int)target.MoveAxis);
            writer.WriteFloat(target.MoveDistance);
            writer.WriteFloat(target.MoveSpeed);
            writer.WriteBool(target.AutoWander);
            writer.WriteBool(target.ReverseOnObstacle);
            writer.WriteFloat(target.PlacementDistance);
            writer.WriteFloat(target.FallAngle);
            writer.WriteFloat(target.FallDuration);
            writer.WriteFloat(target.DeathDuration);
            writer.WriteFloat(target.StandUpDuration);
        }
        return writer.ToArray();
    }

    public static bool TryDecodeRangeLayout(
        byte[] data,
        int offset,
        int length,
        out NetRangeLayoutMessage message)
    {
        message = null;
        if (data == null || length < 4)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        int count = reader.ReadInt32();
        if (reader.Failed || count < 0 || count > 128 || count * 8 > reader.Remaining)
        {
            return false;
        }
        NetRangeTargetLayout[] targets = new NetRangeTargetLayout[count];
        for (int i = 0; i < count; i++)
        {
            string name = reader.ReadString(64);
            float health = reader.ReadFloat();
            int moveAxis = reader.ReadInt32();
            float moveDistance = reader.ReadFloat();
            float moveSpeed = reader.ReadFloat();
            bool autoWander = reader.ReadBool();
            bool reverseOnObstacle = reader.ReadBool();
            float placementDistance = reader.ReadFloat();
            float fallAngle = reader.ReadFloat();
            float fallDuration = reader.ReadFloat();
            float deathDuration = reader.ReadFloat();
            float standUpDuration = reader.ReadFloat();
            if (reader.Failed || moveAxis < 0 || moveAxis > 2 || !IsFinite(health) ||
                !IsFinite(moveDistance) || !IsFinite(moveSpeed) ||
                !IsFinite(placementDistance) || !IsFinite(fallAngle) ||
                !IsFinite(fallDuration) || !IsFinite(deathDuration) ||
                !IsFinite(standUpDuration) || health < 0f || health > 100000f)
            {
                return false;
            }
            targets[i] = new NetRangeTargetLayout(name, health,
                (RangeTargetMoveAxis)moveAxis, moveDistance, moveSpeed,
                autoWander, reverseOnObstacle, placementDistance, fallAngle,
                fallDuration, deathDuration, standUpDuration);
        }
        message = new NetRangeLayoutMessage(targets);
        return true;
    }

    public static byte[] EncodeRangeTargetState(NetRangeTargetStateMessage message)
    {
        NetRangeTargetState[] states = message != null && message.States != null
            ? message.States : new NetRangeTargetState[0];
        int count = Mathf.Min(states.Length, 128);
        NetWriter writer = new NetWriter(256);
        writer.WriteInt32(count);
        for (int i = 0; i < count; i++)
        {
            NetRangeTargetState state = states[i];
            if (state == null)
            {
                state = new NetRangeTargetState(0, Vector3.zero, Quaternion.identity, 0);
            }
            writer.WriteInt32(state.TargetIndex);
            writer.WriteVector3(state.Position);
            writer.WriteFloat(state.Rotation.x);
            writer.WriteFloat(state.Rotation.y);
            writer.WriteFloat(state.Rotation.z);
            writer.WriteFloat(state.Rotation.w);
            writer.WriteUInt16(state.Health);
        }
        return writer.ToArray();
    }

    public static bool TryDecodeRangeTargetState(
        byte[] data,
        int offset,
        int length,
        out NetRangeTargetStateMessage message)
    {
        message = null;
        if (data == null || length < 4)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        int count = reader.ReadInt32();
        if (reader.Failed || count < 0 || count > 128 || count * 26 > reader.Remaining)
        {
            return false;
        }
        NetRangeTargetState[] states = new NetRangeTargetState[count];
        for (int i = 0; i < count; i++)
        {
            int index = reader.ReadInt32();
            Vector3 position = reader.ReadVector3();
            float rx = reader.ReadFloat();
            float ry = reader.ReadFloat();
            float rz = reader.ReadFloat();
            float rw = reader.ReadFloat();
            ushort health = reader.ReadUInt16();
            if (reader.Failed || index < 0 || !IsFinite(position.x) ||
                !IsFinite(position.y) || !IsFinite(position.z) ||
                !IsFinite(rx) || !IsFinite(ry) || !IsFinite(rz) || !IsFinite(rw))
            {
                return false;
            }
            states[i] = new NetRangeTargetState(index, position,
                new Quaternion(rx, ry, rz, rw), health);
        }
        message = new NetRangeTargetStateMessage(states);
        return true;
    }

    public static byte[] EncodeDoorState(NetDoorStateMessage message)
    {
        NetDoorState[] states = message != null && message.States != null
            ? message.States : new NetDoorState[0];
        int count = Mathf.Min(states.Length, 128);
        NetWriter writer = new NetWriter(256);
        writer.WriteInt32(count);
        for (int i = 0; i < count; i++)
        {
            NetDoorState state = states[i];
            if (state == null)
            {
                state = new NetDoorState(string.Empty, false, Quaternion.identity, 0f);
            }
            writer.WriteString(state.Path);
            writer.WriteBool(state.IsOpen);
            writer.WriteFloat(state.StartRotation.x);
            writer.WriteFloat(state.StartRotation.y);
            writer.WriteFloat(state.StartRotation.z);
            writer.WriteFloat(state.StartRotation.w);
            writer.WriteFloat(state.RotationProgress);
        }
        return writer.ToArray();
    }

    public static bool TryDecodeDoorState(
        byte[] data,
        int offset,
        int length,
        out NetDoorStateMessage message)
    {
        message = null;
        if (data == null || length < 4)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        int count = reader.ReadInt32();
        if (reader.Failed || count < 0 || count > 128)
        {
            return false;
        }
        NetDoorState[] states = new NetDoorState[count];
        for (int i = 0; i < count; i++)
        {
            string path = reader.ReadString(1024);
            bool isOpen = reader.ReadBool();
            float rx = reader.ReadFloat();
            float ry = reader.ReadFloat();
            float rz = reader.ReadFloat();
            float rw = reader.ReadFloat();
            float progress = reader.ReadFloat();
            if (reader.Failed || string.IsNullOrEmpty(path) ||
                !IsFinite(rx) || !IsFinite(ry) || !IsFinite(rz) || !IsFinite(rw) ||
                !IsFinite(progress))
            {
                return false;
            }
            states[i] = new NetDoorState(path, isOpen,
                new Quaternion(rx, ry, rz, rw), Mathf.Clamp01(progress));
        }
        message = new NetDoorStateMessage(states);
        return true;
    }

    public static byte[] EncodeDoorRequest(string path)
    {
        NetWriter writer = new NetWriter(128);
        writer.WriteString(path ?? string.Empty);
        return writer.ToArray();
    }

    public static bool TryDecodeDoorRequest(
        byte[] data,
        int offset,
        int length,
        out string path)
    {
        path = string.Empty;
        if (data == null || length < 2)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        path = reader.ReadString(1024);
        return !reader.Failed && !string.IsNullOrEmpty(path);
    }

    public static byte[] EncodeLobbyDamageRequest(NetLobbyDamageRequest message)
    {
        NetWriter writer = new NetWriter(160);
        writer.WriteInt32(message.TargetIndex);
        writer.WriteFloat(message.Damage);
        writer.WriteByte(message.BodyPart);
        writer.WriteVector3(message.HitPoint);
        writer.WriteVector3(message.HitDirection);
        writer.WriteFloat(message.BaseDamage);
        writer.WriteFloat(message.BodyDamageFactor);
        writer.WriteString(Limit(message.SourceId, 160));
        writer.WriteString(Limit(message.SourceName, 160));
        writer.WriteString(Limit(message.SourceIconId, 160));
        writer.WriteInt32(message.SourceWeaponCategory);
        writer.WriteInt32(message.KillReasons);
        writer.WriteFloat(message.RagdollImpulse);
        writer.WriteFloat(message.HitDistance);
        writer.WriteFloat(message.BaseHitScore);
        writer.WriteFloat(message.DamageScorePerHealth);
        writer.WriteFloat(message.WeaponScoreFactor);
        writer.WriteFloat(message.DistanceScoreFactor);
        writer.WriteFloat(message.BodyScoreFactor);
        writer.WriteFloat(message.KillBonus);
        writer.WriteBool(message.BypassArmor);
        writer.WriteBool(message.AllowFriendlyFire);
        writer.WriteString(Limit(message.TargetParticipantId, 64));
        return writer.ToArray();
    }

    public static bool TryDecodeLobbyDamageRequest(
        byte[] data,
        int offset,
        int length,
        out NetLobbyDamageRequest message)
    {
        message = null;
        if (data == null || length < 29)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        int targetIndex = reader.ReadInt32();
        float damage = reader.ReadFloat();
        byte bodyPart = reader.ReadByte();
        Vector3 hitPoint = reader.ReadVector3();
        Vector3 hitDirection = reader.ReadVector3();
        if (reader.Failed || damage < 0f || damage > 100000f || bodyPart > 3)
        {
            return false;
        }
        if (reader.Remaining >= 8)
        {
            float baseDamage = reader.ReadFloat();
            float bodyDamageFactor = reader.ReadFloat();
            string sourceId = reader.ReadString(160);
            string sourceName = reader.ReadString(160);
            string sourceIconId = reader.ReadString(160);
            int sourceWeaponCategory = reader.ReadInt32();
            int killReasons = reader.ReadInt32();
            float ragdollImpulse = reader.ReadFloat();
            float hitDistance = reader.ReadFloat();
            float baseHitScore = reader.ReadFloat();
            float damageScorePerHealth = reader.ReadFloat();
            float weaponScoreFactor = reader.ReadFloat();
            float distanceScoreFactor = reader.ReadFloat();
            float bodyScoreFactor = reader.ReadFloat();
            float killBonus = reader.ReadFloat();
            bool bypassArmor = reader.ReadBool();
            bool allowFriendlyFire = reader.ReadBool();
            string targetParticipantId = reader.Remaining >= 2
                ? reader.ReadString(64) : string.Empty;
            if (reader.Failed || (targetIndex < 0 && string.IsNullOrEmpty(targetParticipantId)))
            {
                return false;
            }
            message = new NetLobbyDamageRequest(targetIndex, damage, bodyPart, hitPoint,
                hitDirection, baseDamage, bodyDamageFactor, sourceId, sourceName,
                sourceIconId, sourceWeaponCategory, killReasons, ragdollImpulse,
                hitDistance, baseHitScore, damageScorePerHealth, weaponScoreFactor,
                distanceScoreFactor, bodyScoreFactor, killBonus, bypassArmor,
                allowFriendlyFire, targetParticipantId);
            return true;
        }
        if (targetIndex < 0)
        {
            return false;
        }
        message = new NetLobbyDamageRequest(targetIndex, damage, bodyPart, hitPoint, hitDirection);
        return true;
    }

    public static byte[] EncodeLobbyTargetHealth(NetLobbyTargetHealth message)
    {
        NetWriter writer = new NetWriter(128);
        writer.WriteInt32(message.TargetIndex);
        writer.WriteUInt16(message.Health);
        writer.WriteString(Limit(message.InstigatorParticipantId, 64));
        writer.WriteByte((byte)message.BodyPart);
        writer.WriteInt32((int)message.KillReasons);
        writer.WriteFloat(message.AppliedDamage);
        writer.WriteInt32(message.AwardedScore);
        writer.WriteBool(message.WasKill);
        writer.WriteString(Limit(message.SourceId, 160));
        writer.WriteString(Limit(message.SourceName, 160));
        writer.WriteString(Limit(message.SourceIconId, 160));
        writer.WriteVector3(message.HitPoint);
        writer.WriteVector3(message.HitDirection);
        writer.WriteString(Limit(message.TargetParticipantId, 64));
        return writer.ToArray();
    }

    public static bool TryDecodeLobbyTargetHealth(
        byte[] data,
        int offset,
        int length,
        out NetLobbyTargetHealth message)
    {
        message = null;
        if (data == null || length < 8)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        int targetIndex = reader.ReadInt32();
        ushort health = reader.ReadUInt16();
        string instigatorParticipantId = reader.ReadString(64);
        byte bodyPart = reader.ReadByte();
        int killReasons = reader.ReadInt32();
        float appliedDamage = reader.ReadFloat();
        int awardedScore = reader.ReadInt32();
        bool wasKill = reader.ReadBool();
        string sourceId = reader.ReadString(160);
        string sourceName = reader.ReadString(160);
        string sourceIconId = reader.ReadString(160);
        Vector3 hitPoint = reader.ReadVector3();
        Vector3 hitDirection = reader.ReadVector3();
        string targetParticipantId = reader.Remaining >= 2
            ? reader.ReadString(64) : string.Empty;
        if (reader.Failed || bodyPart > (byte)BodyPart.LowerBody ||
            (targetIndex < 0 && string.IsNullOrEmpty(targetParticipantId)))
        {
            return false;
        }
        message = new NetLobbyTargetHealth(
            targetIndex,
            health,
            instigatorParticipantId,
            (BodyPart)bodyPart,
            (DamageKillReason)killReasons,
            appliedDamage,
            awardedScore,
            wasKill,
            sourceId,
            sourceName,
            sourceIconId,
            hitPoint,
            hitDirection,
            targetParticipantId);
        return true;
    }

    public static byte[] EncodeLobbyActorHealth(NetLobbyActorHealthMessage message)
    {
        NetLobbyActorHealthEntry[] entries = message != null && message.Entries != null
            ? message.Entries : new NetLobbyActorHealthEntry[0];
        int count = Mathf.Min(entries.Length, 32);
        NetWriter writer = new NetWriter(128);
        writer.WriteInt32(count);
        for (int i = 0; i < count; i++)
        {
            NetLobbyActorHealthEntry entry = entries[i];
            writer.WriteString(Limit(entry != null ? entry.ParticipantId : string.Empty, 64));
            writer.WriteUInt16(entry != null ? entry.Health : (ushort)0);
        }
        return writer.ToArray();
    }

    public static bool TryDecodeLobbyActorHealth(
        byte[] data,
        int offset,
        int length,
        out NetLobbyActorHealthMessage message)
    {
        message = null;
        if (data == null || length < 4)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        int count = reader.ReadInt32();
        if (reader.Failed || count < 0 || count > 32)
        {
            return false;
        }
        NetLobbyActorHealthEntry[] entries = new NetLobbyActorHealthEntry[count];
        for (int i = 0; i < count; i++)
        {
            string participantId = reader.ReadString(64);
            ushort health = reader.ReadUInt16();
            if (reader.Failed || string.IsNullOrEmpty(participantId))
            {
                return false;
            }
            entries[i] = new NetLobbyActorHealthEntry(participantId, health);
        }
        message = new NetLobbyActorHealthMessage(entries);
        return true;
    }

    public static byte[] EncodeAppearanceUpdate(string modelId)
    {
        NetWriter writer = new NetWriter();
        writer.WriteString(Limit(modelId, NetConstants.MaxModelIdLength));
        return writer.ToArray();
    }

    public static bool TryDecodeAppearanceUpdate(
        byte[] data,
        int offset,
        int length,
        out string modelId)
    {
        modelId = string.Empty;
        if (data == null || length < 2)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        modelId = reader.ReadString(NetConstants.MaxModelIdLength);
        return !reader.Failed;
    }

    public static byte[] EncodeDisplayNameUpdate(string displayName)
    {
        NetWriter writer = new NetWriter();
        writer.WriteString(Limit(displayName, NetConstants.MaxNameLength));
        return writer.ToArray();
    }

    public static bool TryDecodeDisplayNameUpdate(
        byte[] data,
        int offset,
        int length,
        out string displayName)
    {
        displayName = string.Empty;
        if (data == null || length < 2)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        displayName = reader.ReadString(NetConstants.MaxNameLength);
        return !reader.Failed && !string.IsNullOrWhiteSpace(displayName);
    }

    public static byte[] EncodeAppearanceDetail(NetAppearanceDetailMessage message)
    {
        NetWriter writer = new NetWriter(256);
        writer.WriteString(Limit(message.ParticipantId,
            NetConstants.MaxParticipantIdLength));
        writer.WriteString(Limit(message.ModelId, NetConstants.MaxModelIdLength));
        writer.WriteString(Limit(message.GloveSkinResourceId,
            NetConstants.MaxResourceIdLength));
        writer.WriteString(Limit(message.AccessoriesJson,
            NetConstants.MaxAppearanceJsonLength));
        writer.WriteString(Limit(message.LoadoutJson,
            NetConstants.MaxAppearanceJsonLength));
        writer.WriteString(Limit(message.AvatarId, NetConstants.MaxResourceIdLength));
        return writer.ToArray();
    }

    public static bool TryDecodeAppearanceDetail(
        byte[] data,
        int offset,
        int length,
        out NetAppearanceDetailMessage message)
    {
        message = null;
        if (data == null || length < 10)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        string participantId = reader.ReadString(NetConstants.MaxParticipantIdLength);
        string modelId = reader.ReadString(NetConstants.MaxModelIdLength);
        string gloveSkin = reader.ReadString(NetConstants.MaxResourceIdLength);
        string accessories = reader.ReadString(NetConstants.MaxAppearanceJsonLength);
        string loadout = reader.ReadString(NetConstants.MaxAppearanceJsonLength);
        string avatarId = string.Empty;
        if (!reader.Failed && reader.Remaining >= 2)
        {
            avatarId = reader.ReadString(NetConstants.MaxResourceIdLength);
        }
        if (reader.Failed)
        {
            return false;
        }
        message = new NetAppearanceDetailMessage(
            participantId, modelId, gloveSkin, accessories, loadout, avatarId);
        return true;
    }

    public static byte[] EncodePreparationState(NetPreparationStateMessage message)
    {
        NetWriter writer = new NetWriter();
        writer.WriteBool(message.Active);
        writer.WriteFloat(message.Remaining);
        writer.WriteByte(message.Inside);
        writer.WriteByte(message.Total);
        writer.WriteBool(message.Majority);
        writer.WriteString(Limit(message.Destination, NetConstants.MaxNameLength));
        return writer.ToArray();
    }

    public static bool TryDecodePreparationState(
        byte[] data,
        int offset,
        int length,
        out NetPreparationStateMessage message)
    {
        message = null;
        if (data == null || length < 10)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        bool active = reader.ReadBool();
        float remaining = reader.ReadFloat();
        byte inside = reader.ReadByte();
        byte total = reader.ReadByte();
        bool majority = reader.ReadBool();
        string destination = reader.ReadString(NetConstants.MaxNameLength);
        if (reader.Failed)
        {
            return false;
        }
        message = new NetPreparationStateMessage(active, remaining, inside, total, majority, destination);
        return true;
    }

    public static byte[] EncodeChatSend(string text)
    {
        NetWriter writer = new NetWriter();
        writer.WriteString(Limit(text, NetConstants.MaxChatLength));
        return writer.ToArray();
    }

    public static bool TryDecodeChatSend(byte[] data, int offset, int length, out string text)
    {
        text = string.Empty;
        if (data == null || length < 2)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        text = reader.ReadString(NetConstants.MaxChatLength);
        return !reader.Failed && !string.IsNullOrWhiteSpace(text);
    }

    public static byte[] EncodeChatMessage(NetChatMessage message)
    {
        NetWriter writer = new NetWriter();
        writer.WriteString(Limit(message.SenderId, NetConstants.MaxNameLength));
        writer.WriteString(Limit(message.SenderName, NetConstants.MaxNameLength));
        writer.WriteString(Limit(message.Text, NetConstants.MaxChatLength));
        writer.WriteByte(message.Channel);
        writer.WriteInt32(message.Team);
        writer.WriteFloat(message.Time);
        return writer.ToArray();
    }

    public static bool TryDecodeChatMessage(
        byte[] data,
        int offset,
        int length,
        out NetChatMessage message)
    {
        message = null;
        if (data == null || length < 14)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        string senderId = reader.ReadString(NetConstants.MaxNameLength);
        string senderName = reader.ReadString(NetConstants.MaxNameLength);
        string text = reader.ReadString(NetConstants.MaxChatLength);
        byte channel = reader.ReadByte();
        int team = reader.ReadInt32();
        float time = reader.ReadFloat();
        if (reader.Failed)
        {
            return false;
        }
        message = new NetChatMessage(senderId, senderName, text, channel, team, time);
        return true;
    }

    public static byte[] EncodeSignal(byte signalKind, Vector3 position)
    {
        NetWriter writer = new NetWriter(16);
        writer.WriteByte(signalKind);
        writer.WriteVector3(position);
        return writer.ToArray();
    }

    public static bool TryDecodeSignal(
        byte[] data,
        int offset,
        int length,
        out byte signalKind,
        out Vector3 position)
    {
        signalKind = 0;
        position = Vector3.zero;
        if (data == null || length < 13)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        signalKind = reader.ReadByte();
        position = reader.ReadVector3();
        return !reader.Failed;
    }

    public static byte[] EncodeTacticalSignalRequest(NetTacticalSignalRequest message)
    {
        NetWriter writer = new NetWriter(128);
        writer.WriteString(Limit(message.SignalId, 64));
        writer.WriteVector3(message.RayOrigin);
        writer.WriteVector3(message.RayDirection);
        writer.WriteVector3(message.Position);
        writer.WriteByte(message.TargetKind);
        writer.WriteByte(message.TargetSlot);
        writer.WriteString(Limit(message.EnemyModelId, NetConstants.MaxModelIdLength));
        writer.WriteString(Limit(message.WeaponResourceId, NetConstants.MaxResourceIdLength));
        writer.WriteBool(message.Recognized);
        return writer.ToArray();
    }

    public static bool TryDecodeTacticalSignalRequest(
        byte[] data,
        int offset,
        int length,
        out NetTacticalSignalRequest message)
    {
        message = null;
        if (data == null || length < 42)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        string signalId = reader.ReadString(64);
        Vector3 rayOrigin = reader.ReadVector3();
        Vector3 rayDirection = reader.ReadVector3();
        Vector3 position = reader.ReadVector3();
        byte targetKind = reader.ReadByte();
        byte targetSlot = reader.ReadByte();
        string enemyModelId = reader.ReadString(NetConstants.MaxModelIdLength);
        string weaponResourceId = reader.ReadString(NetConstants.MaxResourceIdLength);
        bool recognized = reader.ReadBool();
        if (reader.Failed || targetKind > 3)
        {
            return false;
        }
        message = new NetTacticalSignalRequest(signalId, rayOrigin, rayDirection,
            position, targetKind, targetSlot, enemyModelId, weaponResourceId, recognized);
        return true;
    }

    public static byte[] EncodeTacticalSignal(NetTacticalSignalMessage message)
    {
        NetWriter writer = new NetWriter(512);
        writer.WriteUInt64(unchecked((ulong)message.Sequence));
        writer.WriteByte(message.SenderSlot);
        writer.WriteString(Limit(message.SenderId, NetConstants.MaxParticipantIdLength));
        writer.WriteString(Limit(message.SenderName, NetConstants.MaxNameLength));
        writer.WriteInt32(message.SenderTeam);
        writer.WriteByte(message.RoundIndex);
        writer.WriteString(Limit(message.SignalId, 64));
        writer.WriteVector3(message.Position);
        writer.WriteFloat(message.Color.r);
        writer.WriteFloat(message.Color.g);
        writer.WriteFloat(message.Color.b);
        writer.WriteFloat(message.Color.a);
        writer.WriteFloat(message.Duration);
        writer.WriteString(Limit(message.IconResourceId, NetConstants.MaxResourceIdLength));
        writer.WriteString(Limit(message.EnemyModelId, NetConstants.MaxModelIdLength));
        writer.WriteString(Limit(message.WeaponResourceId, NetConstants.MaxResourceIdLength));
        writer.WriteString(Limit(message.Notice, NetConstants.MaxChatLength));
        writer.WriteString(Limit(message.VoiceText, NetConstants.MaxChatLength));
        writer.WriteString(Limit(message.VoiceAudioResourceId, NetConstants.MaxResourceIdLength));
        writer.WriteByte(message.TargetKind);
        writer.WriteByte(message.TargetSlot);
        writer.WriteVector3(message.FollowLocalPosition);
        writer.WriteBool(message.Recognized);
        return writer.ToArray();
    }

    public static bool TryDecodeTacticalSignal(
        byte[] data,
        int offset,
        int length,
        out NetTacticalSignalMessage message)
    {
        message = null;
        if (data == null || length < 40)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        long sequence = unchecked((long)reader.ReadUInt64());
        byte senderSlot = reader.ReadByte();
        string senderId = reader.ReadString(NetConstants.MaxParticipantIdLength);
        string senderName = reader.ReadString(NetConstants.MaxNameLength);
        int senderTeam = reader.ReadInt32();
        byte roundIndex = reader.ReadByte();
        string signalId = reader.ReadString(64);
        Vector3 position = reader.ReadVector3();
        float colorR = reader.ReadFloat();
        float colorG = reader.ReadFloat();
        float colorB = reader.ReadFloat();
        float colorA = reader.ReadFloat();
        float duration = reader.ReadFloat();
        string iconResourceId = reader.ReadString(NetConstants.MaxResourceIdLength);
        string enemyModelId = reader.ReadString(NetConstants.MaxModelIdLength);
        string weaponResourceId = reader.ReadString(NetConstants.MaxResourceIdLength);
        string notice = reader.ReadString(NetConstants.MaxChatLength);
        string voiceText = reader.ReadString(NetConstants.MaxChatLength);
        string voiceAudioResourceId = reader.ReadString(NetConstants.MaxResourceIdLength);
        byte targetKind = reader.ReadByte();
        byte targetSlot = reader.ReadByte();
        Vector3 followLocalPosition = reader.ReadVector3();
        bool recognized = reader.ReadBool();
        if (reader.Failed || targetKind > 3 || duration < 0f || duration > 120f)
        {
            return false;
        }
        message = new NetTacticalSignalMessage(sequence, senderSlot, senderId, senderName,
            senderTeam, roundIndex, signalId, position,
            new Color(colorR, colorG, colorB, colorA), duration, iconResourceId,
            enemyModelId, weaponResourceId, notice, voiceText, voiceAudioResourceId,
            targetKind, targetSlot, followLocalPosition, recognized);
        return true;
    }

    public static byte[] EncodeInputBatch(NetInputBatchMessage message)
    {
        NetWriter writer = new NetWriter(128);
        writer.WriteUInt32(message.Sequence);
        writer.WriteByte(message.Slot);
        int count = Math.Min(message.Commands.Count, 64);
        writer.WriteByte((byte)count);
        for (int i = 0; i < count; i++)
        {
            NetInputCommand command = message.Commands[i];
            writer.WriteByte(command.Action);
            writer.WriteByte(command.Phase);
            writer.WriteVector2(command.Value);
        }
        writer.WriteUInt32(message.BaseSequence);
        return writer.ToArray();
    }

    public static bool TryDecodeInputBatch(
        byte[] data,
        int offset,
        int length,
        out NetInputBatchMessage message)
    {
        message = null;
        if (data == null || length < 6)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        uint sequence = reader.ReadUInt32();
        byte slot = reader.ReadByte();
        int count = reader.ReadByte();
        if (reader.Failed || count > 64)
        {
            return false;
        }
        List<NetInputCommand> commands = new List<NetInputCommand>(count);
        for (int i = 0; i < count; i++)
        {
            byte action = reader.ReadByte();
            byte phase = reader.ReadByte();
            Vector2 value = reader.ReadVector2();
            if (reader.Failed || phase > 2)
            {
                return false;
            }
            commands.Add(new NetInputCommand(action, phase, value));
        }
        uint baseSequence = sequence;
        if (!reader.Failed && reader.Remaining >= 4)
        {
            baseSequence = reader.ReadUInt32();
        }
        if (reader.Failed)
        {
            return false;
        }
        message = new NetInputBatchMessage(sequence, slot, commands, baseSequence);
        return true;
    }

    public static byte[] EncodeBombState(NetBombStateMessage message)
    {
        NetWriter writer = new NetWriter(96);
        writer.WriteByte(message.State);
        writer.WriteByte(message.CarrierSlot);
        writer.WriteByte(message.SiteIndex);
        writer.WriteVector3(message.Position);
        writer.WriteFloat(message.Rotation.x);
        writer.WriteFloat(message.Rotation.y);
        writer.WriteFloat(message.Rotation.z);
        writer.WriteFloat(message.Rotation.w);
        writer.WriteFloat(message.FuseRemaining);
        writer.WriteFloat(message.InteractionProgress);
        writer.WriteByte(message.Interaction);
        writer.WriteByte(message.InteractionSlot);
        writer.WriteInt32(message.AttackerTeam);
        writer.WriteInt32(message.DefenderTeam);
        writer.WriteFloat(message.BuyWindowRemaining);
        writer.WriteBool(message.BuyWindowOpen);
        writer.WriteByte(message.RoundIndex);
        writer.WriteBool(message.CarrierSelected);
        int count = Math.Min(message.Money.Count, byte.MaxValue);
        writer.WriteByte((byte)count);
        for (int i = 0; i < count; i++)
        {
            NetBombMoney entry = message.Money[i];
            writer.WriteByte(entry.Slot);
            writer.WriteInt32(entry.Money);
        }
        return writer.ToArray();
    }

    public static bool TryDecodeBombState(
        byte[] data,
        int offset,
        int length,
        out NetBombStateMessage message)
    {
        message = null;
        if (data == null || length < 56)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        byte state = reader.ReadByte();
        byte carrierSlot = reader.ReadByte();
        byte siteIndex = reader.ReadByte();
        Vector3 position = reader.ReadVector3();
        Quaternion rotation = new Quaternion(
            reader.ReadFloat(), reader.ReadFloat(),
            reader.ReadFloat(), reader.ReadFloat());
        float fuseRemaining = reader.ReadFloat();
        float interactionProgress = reader.ReadFloat();
        byte interaction = reader.ReadByte();
        byte interactionSlot = reader.ReadByte();
        int attackerTeam = reader.ReadInt32();
        int defenderTeam = reader.ReadInt32();
        float buyWindowRemaining = reader.ReadFloat();
        bool buyWindowOpen = reader.ReadBool();
        byte roundIndex = reader.ReadByte();
        bool carrierSelected = reader.ReadBool();
        int count = reader.ReadByte();
        if (reader.Failed || count > 16 || interaction > 2)
        {
            return false;
        }
        List<NetBombMoney> money = new List<NetBombMoney>(count);
        for (int i = 0; i < count; i++)
        {
            byte slot = reader.ReadByte();
            int amount = reader.ReadInt32();
            if (reader.Failed)
            {
                return false;
            }
            money.Add(new NetBombMoney(slot, amount));
        }
        if (reader.Failed)
        {
            return false;
        }
        message = new NetBombStateMessage(state, carrierSlot, siteIndex,
            position, rotation, fuseRemaining, interactionProgress, interaction,
            interactionSlot, attackerTeam, defenderTeam,
            buyWindowRemaining, buyWindowOpen,
            roundIndex, money, carrierSelected);
        return true;
    }

    public static byte[] EncodeBombEvent(NetBombEventMessage message)
    {
        NetWriter writer = new NetWriter(8);
        writer.WriteByte(message.Kind);
        writer.WriteByte(message.Slot);
        writer.WriteByte(message.SiteIndex);
        writer.WriteInt32(message.WinningTeam);
        return writer.ToArray();
    }

    public static bool TryDecodeBombEvent(
        byte[] data,
        int offset,
        int length,
        out NetBombEventMessage message)
    {
        message = null;
        if (data == null || length < 7)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        byte kind = reader.ReadByte();
        byte slot = reader.ReadByte();
        byte siteIndex = reader.ReadByte();
        int winningTeam = reader.ReadInt32();
        if (reader.Failed || kind > (byte)NetBombEventKind.RoundWon)
        {
            return false;
        }
        message = new NetBombEventMessage(kind, slot, siteIndex, winningTeam);
        return true;
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static bool IsFiniteVector(Vector3 value)
    {
        return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }

    public static byte[] EncodeDroppedEquipment(NetDroppedEquipmentMessage message)
    {
        NetWriter writer = new NetWriter(96);
        writer.WriteByte(message.Kind);
        writer.WriteInt32(message.NetworkId);
        if (message.Kind == (byte)NetDroppedEquipmentKind.Spawn ||
            message.Kind == (byte)NetDroppedEquipmentKind.SpawnRequest)
        {
            writer.WriteBool(message.IsThrowable);
            writer.WriteString(message.WeaponResourceId);
            writer.WriteInt32(message.MagazineAmmo);
            writer.WriteInt32(message.ReserveAmmo);
            writer.WriteString(message.ThrowableResourceId);
            writer.WriteByte(message.ThrowableCategory);
            writer.WriteInt32(message.ThrowableCapacity);
            writer.WriteVector3(message.Position);
            writer.WriteFloat(message.Rotation.x);
            writer.WriteFloat(message.Rotation.y);
            writer.WriteFloat(message.Rotation.z);
            writer.WriteFloat(message.Rotation.w);
            writer.WriteVector3(message.Scale);
            writer.WriteVector3(message.Velocity);
            writer.WriteFloat(message.LifetimeSeconds);
        }
        else if (message.Kind == (byte)NetDroppedEquipmentKind.Impact ||
            message.Kind == (byte)NetDroppedEquipmentKind.ImpactRequest)
        {
            writer.WriteVector3(message.Direction);
            writer.WriteFloat(message.Impulse);
            writer.WriteVector3(message.HitPoint);
        }
        else if (message.Kind == (byte)NetDroppedEquipmentKind.Pose)
        {
            writer.WriteVector3(message.Position);
            writer.WriteFloat(message.Rotation.x);
            writer.WriteFloat(message.Rotation.y);
            writer.WriteFloat(message.Rotation.z);
            writer.WriteFloat(message.Rotation.w);
            writer.WriteVector3(message.Scale);
        }
        return writer.ToArray();
    }

    public static bool TryDecodeDroppedEquipment(
        byte[] data,
        int offset,
        int length,
        out NetDroppedEquipmentMessage message)
    {
        message = null;
        if (data == null || length < 5)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        byte kind = reader.ReadByte();
        int networkId = reader.ReadInt32();
        if (reader.Failed || kind > (byte)NetDroppedEquipmentKind.ImpactRequest)
        {
            return false;
        }
        if (kind == (byte)NetDroppedEquipmentKind.SyncRequest)
        {
            message = new NetDroppedEquipmentMessage(NetDroppedEquipmentKind.SyncRequest);
            return true;
        }
        if (kind == (byte)NetDroppedEquipmentKind.SpawnRequest && networkId < 0)
        {
            return false;
        }
        if (networkId <= 0 &&
            kind != (byte)NetDroppedEquipmentKind.SpawnRequest)
        {
            return false;
        }
        if (kind == (byte)NetDroppedEquipmentKind.Remove ||
            kind == (byte)NetDroppedEquipmentKind.RemoveRequest)
        {
            message = new NetDroppedEquipmentMessage(networkId,
                (NetDroppedEquipmentKind)kind);
            return true;
        }
        if (kind == (byte)NetDroppedEquipmentKind.Impact ||
            kind == (byte)NetDroppedEquipmentKind.ImpactRequest)
        {
            Vector3 direction = reader.ReadVector3();
            float impulse = reader.ReadFloat();
            Vector3 hitPoint = reader.ReadVector3();
            if (reader.Failed || !IsFiniteVector(direction) || !IsFinite(impulse) ||
                impulse <= 0f || impulse > 1000f || !IsFiniteVector(hitPoint))
            {
                return false;
            }
            message = new NetDroppedEquipmentMessage(networkId, direction, impulse,
                hitPoint, (NetDroppedEquipmentKind)kind);
            return true;
        }
        if (kind == (byte)NetDroppedEquipmentKind.Pose)
        {
            Vector3 posePosition = reader.ReadVector3();
            float poseRotationX = reader.ReadFloat();
            float poseRotationY = reader.ReadFloat();
            float poseRotationZ = reader.ReadFloat();
            float poseRotationW = reader.ReadFloat();
            Vector3 poseScale = reader.ReadVector3();
            if (reader.Failed || !IsFiniteVector(posePosition) || !IsFiniteVector(poseScale) ||
                !IsFinite(poseRotationX) || !IsFinite(poseRotationY) ||
                !IsFinite(poseRotationZ) || !IsFinite(poseRotationW) ||
                poseScale.x <= 0f || poseScale.y <= 0f || poseScale.z <= 0f)
            {
                return false;
            }
            message = new NetDroppedEquipmentMessage(networkId, posePosition,
                new Quaternion(poseRotationX, poseRotationY, poseRotationZ, poseRotationW), poseScale);
            return true;
        }
        bool isThrowable = reader.ReadBool();
        string weaponResourceId = reader.ReadString(128);
        int magazineAmmo = reader.ReadInt32();
        int reserveAmmo = reader.ReadInt32();
        string throwableResourceId = reader.ReadString(128);
        byte throwableCategory = reader.ReadByte();
        int throwableCapacity = reader.ReadInt32();
        Vector3 position = reader.ReadVector3();
        float rotationX = reader.ReadFloat();
        float rotationY = reader.ReadFloat();
        float rotationZ = reader.ReadFloat();
        float rotationW = reader.ReadFloat();
        Vector3 scale = reader.ReadVector3();
        Vector3 velocity = reader.ReadVector3();
        float lifetimeSeconds = reader.ReadFloat();
        if (reader.Failed)
        {
            return false;
        }
        message = new NetDroppedEquipmentMessage(networkId, isThrowable,
            weaponResourceId, magazineAmmo, reserveAmmo, throwableResourceId,
            throwableCategory, throwableCapacity, position,
            new Quaternion(rotationX, rotationY, rotationZ, rotationW),
            scale, velocity, lifetimeSeconds,
            (NetDroppedEquipmentKind)kind);
        return true;
    }

    public static byte[] EncodeEconomyUpdate(NetEconomyUpdateMessage message)
    {
        NetWriter writer = new NetWriter(12);
        writer.WriteByte(message.Slot);
        writer.WriteInt32(message.Money);
        writer.WriteFloat(message.Armor);
        writer.WriteBool(message.Helmet);
        bool hasHelmetDurability = message.HelmetDurability >= 0f;
        writer.WriteBool(hasHelmetDurability);
        if (hasHelmetDurability)
        {
            writer.WriteFloat(message.HelmetDurability);
        }
        return writer.ToArray();
    }

    public static bool TryDecodeEconomyUpdate(
        byte[] data,
        int offset,
        int length,
        out NetEconomyUpdateMessage message)
    {
        message = null;
        if (data == null || length < 10)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        byte slot = reader.ReadByte();
        int money = reader.ReadInt32();
        float armor = reader.ReadFloat();
        bool helmet = reader.ReadBool();
        float helmetDurability = -1f;
        if (reader.Remaining >= 1)
        {
            bool hasHelmetDurability = reader.ReadBool();
            if (hasHelmetDurability && reader.Remaining >= 4)
            {
                helmetDurability = reader.ReadFloat();
            }
        }
        if (reader.Failed)
        {
            return false;
        }
        message = new NetEconomyUpdateMessage(slot, money, armor, helmet, helmetDurability);
        return true;
    }

    public static byte[] EncodeShopPurchase(string itemId)
    {
        return EncodeChatSend(itemId);
    }

    public static bool TryDecodeShopPurchase(
        byte[] data,
        int offset,
        int length,
        out string itemId)
    {
        return TryDecodeChatSend(data, offset, length, out itemId);
    }

    public static byte[] EncodeInteractRequest(bool active)
    {
        NetWriter writer = new NetWriter(2);
        writer.WriteBool(active);
        return writer.ToArray();
    }

    public static bool TryDecodeInteractRequest(
        byte[] data,
        int offset,
        int length,
        out bool active)
    {
        active = false;
        if (data == null || offset < 0 || length < 1 || offset + length > data.Length)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        active = reader.ReadBool();
        return !reader.Failed;
    }

    public static byte[] EncodePing(uint timestampMs)
    {
        NetWriter writer = new NetWriter(4);
        writer.WriteUInt32(timestampMs);
        return writer.ToArray();
    }

    public static bool TryDecodePing(byte[] data, int offset, int length,
        out uint timestampMs)
    {
        timestampMs = 0;
        if (data == null || length < 4)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        timestampMs = reader.ReadUInt32();
        return !reader.Failed;
    }

    public static byte[] EncodePossessRequest(byte slot)
    {
        return new byte[] { slot };
    }

    public static bool TryDecodePossessRequest(
        byte[] data,
        int offset,
        int length,
        out byte slot)
    {
        slot = 0;
        if (data == null || length < 1)
        {
            return false;
        }
        slot = data[offset];
        return true;
    }

    public static byte[] EncodePossessionResult(bool ok, byte slot)
    {
        return new byte[] { (byte)(ok ? 1 : 0), slot };
    }

    public static bool TryDecodePossessionResult(
        byte[] data,
        int offset,
        int length,
        out bool ok,
        out byte slot)
    {
        ok = false;
        slot = 0;
        if (data == null || length < 2)
        {
            return false;
        }
        ok = data[offset] != 0;
        slot = data[offset + 1];
        return true;
    }

    public static byte[] EncodeAvatarImageChunk(string participantId,
        uint offset, uint totalLength, byte[] data, int dataOffset, int count)
    {
        NetWriter writer = new NetWriter(count + 96);
        writer.WriteString(Limit(participantId, NetConstants.MaxParticipantIdLength));
        writer.WriteUInt32(offset);
        writer.WriteUInt32(totalLength);
        writer.WriteUInt16((ushort)count);
        if (count > 0)
        {
            writer.WriteBytes(data, dataOffset, count);
        }
        return writer.ToArray();
    }

    public static bool TryDecodeAvatarImageChunk(byte[] data, int offset,
        int length, out string participantId, out uint chunkOffset,
        out uint totalLength, out byte[] chunkData)
    {
        participantId = string.Empty;
        chunkOffset = 0;
        totalLength = 0;
        chunkData = Array.Empty<byte>();
        if (data == null || length < 8)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        participantId = reader.ReadString(NetConstants.MaxParticipantIdLength);
        chunkOffset = reader.ReadUInt32();
        totalLength = reader.ReadUInt32();
        int count = reader.ReadUInt16();
        if (reader.Failed || string.IsNullOrEmpty(participantId) ||
            totalLength == 0 || totalLength > NetConstants.MaxAvatarImageBytes ||
            count > NetConstants.MaxAvatarChunkSize ||
            chunkOffset + count > totalLength)
        {
            return false;
        }
        chunkData = reader.ReadBytes(count);
        return !reader.Failed && chunkData.Length == count;
    }

    public static byte[] EncodeAvatarImageComplete(string participantId)
    {
        NetWriter writer = new NetWriter(64);
        writer.WriteString(Limit(participantId, NetConstants.MaxParticipantIdLength));
        return writer.ToArray();
    }

    public static bool TryDecodeAvatarImageComplete(byte[] data, int offset,
        int length, out string participantId)
    {
        participantId = string.Empty;
        if (data == null || length < 1)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        participantId = reader.ReadString(NetConstants.MaxParticipantIdLength);
        return !reader.Failed && !string.IsNullOrEmpty(participantId);
    }

    public static byte[] EncodeReplayChunk(byte channel, uint offset,
        uint totalLength, byte[] data, int offsetInData, int count)
    {
        NetWriter writer = new NetWriter(count + 16);
        writer.WriteByte(channel);
        writer.WriteUInt32(offset);
        writer.WriteUInt32(totalLength);
        writer.WriteUInt16((ushort)count);
        if (count > 0)
        {
            writer.WriteBytes(data, offsetInData, count);
        }
        return writer.ToArray();
    }

    public static bool TryDecodeReplayChunk(
        byte[] data,
        int offset,
        int length,
        out byte channel,
        out uint chunkOffset,
        out uint totalLength,
        out byte[] chunkData)
    {
        channel = 0;
        chunkOffset = 0;
        totalLength = 0;
        chunkData = Array.Empty<byte>();
        if (data == null || length < 11)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        channel = reader.ReadByte();
        chunkOffset = reader.ReadUInt32();
        totalLength = reader.ReadUInt32();
        int count = reader.ReadUInt16();
        if (reader.Failed || count > NetConstants.MaxReplayChunkSize ||
            chunkOffset + count > totalLength)
        {
            return false;
        }
        chunkData = reader.ReadBytes(count);
        return !reader.Failed && chunkData.Length == count;
    }

    public static byte[] EncodeReplayComplete(byte channel)
    {
        return new byte[] { channel };
    }

    public static bool TryDecodeReplayComplete(
        byte[] data,
        int offset,
        int length,
        out byte channel)
    {
        channel = 0;
        if (data == null || length < 1)
        {
            return false;
        }
        channel = data[offset];
        return true;
    }

    public static byte[] EncodeKillEvent(NetKillEventMessage message)
    {
        NetWriter writer = new NetWriter(96);
        writer.WriteByte(message.KillerSlot);
        writer.WriteByte(message.VictimSlot);
        writer.WriteString(Limit(message.WeaponId, 64));
        writer.WriteString(Limit(message.WeaponName, 64));
        writer.WriteBool(message.WasHeadshot);
        writer.WriteByte(message.WeaponCategory);
        writer.WriteInt32(message.RoundIndex);
        return writer.ToArray();
    }

    public static bool TryDecodeKillEvent(
        byte[] data,
        int offset,
        int length,
        out NetKillEventMessage message)
    {
        message = null;
        if (data == null || length < 8)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        byte killerSlot = reader.ReadByte();
        byte victimSlot = reader.ReadByte();
        string weaponId = reader.ReadString(64);
        string weaponName = reader.ReadString(64);
        bool wasHeadshot = reader.ReadBool();
        byte weaponCategory = reader.ReadByte();
        int roundIndex = reader.ReadInt32();
        if (reader.Failed)
        {
            return false;
        }
        message = new NetKillEventMessage(killerSlot, victimSlot, weaponId,
            weaponName, wasHeadshot, weaponCategory, roundIndex);
        return true;
    }

    public static byte[] EncodeDamageApplied(NetDamageAppliedMessage message)
    {
        NetWriter writer = new NetWriter(128);
        writer.WriteByte(message.InstigatorSlot);
        writer.WriteByte(message.TargetSlot);
        writer.WriteByte(message.BodyPart);
        writer.WriteByte(message.KillReasons);
        writer.WriteBool(message.WasKill);
        writer.WriteInt32(message.AwardedScore);
        writer.WriteFloat(message.AppliedDamage);
        writer.WriteString(Limit(message.SourceId, 64));
        writer.WriteString(Limit(message.SourceName, NetConstants.MaxNameLength));
        writer.WriteString(Limit(message.SourceIconId, 128));
        return writer.ToArray();
    }

    public static bool TryDecodeDamageApplied(
        byte[] data,
        int offset,
        int length,
        out NetDamageAppliedMessage message)
    {
        message = null;
        if (data == null || length < 4)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        byte instigatorSlot = reader.ReadByte();
        byte targetSlot = reader.ReadByte();
        byte bodyPart = reader.ReadByte();
        byte killReasons = reader.ReadByte();
        bool wasKill = reader.ReadBool();
        int awardedScore = reader.ReadInt32();
        float appliedDamage = reader.ReadFloat();
        string sourceId = reader.ReadString(64);
        string sourceName = reader.ReadString(NetConstants.MaxNameLength);
        string sourceIconId = reader.ReadString(128);
        if (reader.Failed || awardedScore < 0 || appliedDamage < 0f || appliedDamage > 10000f)
        {
            return false;
        }
        message = new NetDamageAppliedMessage(instigatorSlot, targetSlot, bodyPart,
            killReasons, awardedScore, appliedDamage, sourceId, sourceName, sourceIconId, wasKill);
        return true;
    }

    public static byte[] EncodeParticipantThrowables(byte slot, int[] tacticalCounts, int[] damageCounts)
    {
        NetWriter writer = new NetWriter(64);
        writer.WriteByte(slot);
        WriteThrowableCounts(writer, tacticalCounts);
        WriteThrowableCounts(writer, damageCounts);
        return writer.ToArray();
    }

    public static bool TryDecodeParticipantThrowables(byte[] data, int offset, int length,
        out byte slot, out int[] tacticalCounts, out int[] damageCounts)
    {
        slot = 0;
        tacticalCounts = null;
        damageCounts = null;
        if (data == null || length < 3)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        slot = reader.ReadByte();
        if (!ReadThrowableCounts(reader, out tacticalCounts) ||
            !ReadThrowableCounts(reader, out damageCounts))
        {
            return false;
        }
        return !reader.Failed;
    }

    private static void WriteThrowableCounts(NetWriter writer, int[] counts)
    {
        int length = counts != null ? Mathf.Min(counts.Length, MaxThrowableCountEntries) : 0;
        writer.WriteByte((byte)length);
        for (int i = 0; i < length; i++)
        {
            writer.WriteInt32(counts[i]);
        }
    }

    private static bool ReadThrowableCounts(NetReader reader, out int[] counts)
    {
        counts = null;
        byte length = reader.ReadByte();
        if (reader.Failed || length > MaxThrowableCountEntries)
        {
            return false;
        }
        counts = new int[length];
        for (int i = 0; i < length; i++)
        {
            int value = reader.ReadInt32();
            if (reader.Failed || value < 0 || value > 99)
            {
                return false;
            }
            counts[i] = value;
        }
        return true;
    }

    public static byte[] EncodeMatchResult(NetMatchResultMessage message)
    {
        NetWriter writer = new NetWriter(1024);
        writer.WriteInt32(message.WinningTeam);
        writer.WriteByte(message.RoundIndex);
        writer.WriteInt32(message.HighlightSlot);
        writer.WriteInt32(message.FriendlyScore);
        writer.WriteInt32(message.HostileScore);
        int teamCount = Math.Min(message.Teams.Count, byte.MaxValue);
        writer.WriteByte((byte)teamCount);
        for (int i = 0; i < teamCount; i++)
        {
            NetTeamSnapshot team = message.Teams[i];
            writer.WriteByte(team.Team);
            writer.WriteInt32(team.Score);
            writer.WriteInt32(team.RoundWins);
        }
        int resultCount = Math.Min(message.Results.Count, byte.MaxValue);
        writer.WriteByte((byte)resultCount);
        for (int i = 0; i < resultCount; i++)
        {
            NetParticipantResult result = message.Results[i];
            writer.WriteByte(result.Slot);
            writer.WriteString(Limit(result.ParticipantId, 64));
            writer.WriteString(Limit(result.PlayerName, NetConstants.MaxNameLength));
            writer.WriteString(Limit(result.ModelId, 64));
            writer.WriteString(Limit(result.AvatarId, 64));
            writer.WriteInt32(result.Kills);
            writer.WriteInt32(result.HeadshotKills);
            writer.WriteInt32(result.BestKillStreak);
            writer.WriteInt32(result.Deaths);
            writer.WriteInt32(result.Assists);
            writer.WriteInt32(result.Score);
            writer.WriteInt32(result.Team);
            writer.WriteString(Limit(result.PrimaryWeaponResourceId, 160));
            writer.WriteBool(result.LeftEarly);
            writer.WriteByte((byte)Mathf.Clamp(result.Rank, 0, byte.MaxValue));
            int weaponCount = Math.Min(result.Weapons.Count, byte.MaxValue);
            writer.WriteByte((byte)weaponCount);
            for (int j = 0; j < weaponCount; j++)
            {
                NetWeaponStat weapon = result.Weapons[j];
                writer.WriteString(Limit(weapon.WeaponId, 64));
                writer.WriteString(Limit(weapon.WeaponName, 64));
                writer.WriteString(Limit(weapon.SilhouetteResourceId, 64));
                writer.WriteByte(weapon.Category);
                writer.WriteInt32(weapon.Kills);
                writer.WriteInt32(weapon.Score);
                writer.WriteInt32(weapon.StreakKills);
                writer.WriteInt32(weapon.ThrowableEffectApplications);
                int reasonCount = Math.Min(weapon.KillReasons.Count, byte.MaxValue);
                writer.WriteByte((byte)reasonCount);
                for (int k = 0; k < reasonCount; k++)
                {
                    NetWeaponKillReasonCount reason = weapon.KillReasons[k];
                    writer.WriteInt32(reason.Reason);
                    writer.WriteInt32(reason.Count);
                }
            }
        }
        return writer.ToArray();
    }

    public static bool TryDecodeMatchResult(
        byte[] data,
        int offset,
        int length,
        out NetMatchResultMessage message)
    {
        message = null;
        if (data == null || length < 19)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        int winningTeam = reader.ReadInt32();
        byte roundIndex = reader.ReadByte();
        int highlightSlot = reader.ReadInt32();
        int friendlyScore = reader.ReadInt32();
        int hostileScore = reader.ReadInt32();
        int teamCount = reader.ReadByte();
        if (reader.Failed || teamCount > 16)
        {
            return false;
        }
        List<NetTeamSnapshot> teams = new List<NetTeamSnapshot>(teamCount);
        for (int i = 0; i < teamCount; i++)
        {
            byte team = reader.ReadByte();
            int score = reader.ReadInt32();
            int wins = reader.ReadInt32();
            if (reader.Failed)
            {
                return false;
            }
            teams.Add(new NetTeamSnapshot(team, score, wins));
        }
        int resultCount = reader.ReadByte();
        if (reader.Failed || resultCount > 32)
        {
            return false;
        }
        List<NetParticipantResult> results = new List<NetParticipantResult>(resultCount);
        for (int i = 0; i < resultCount; i++)
        {
            byte slot = reader.ReadByte();
            string participantId = reader.ReadString(64);
            string playerName = reader.ReadString(NetConstants.MaxNameLength);
            string modelId = reader.ReadString(64);
            string avatarId = reader.ReadString(64);
            int kills = reader.ReadInt32();
            int headshotKills = reader.ReadInt32();
            int bestKillStreak = reader.ReadInt32();
            int deaths = reader.ReadInt32();
            int assists = reader.ReadInt32();
            int score = reader.ReadInt32();
            int weaponCount = reader.ReadByte();
            if (reader.Failed || weaponCount > 32)
            {
                return false;
            }
            List<NetWeaponStat> weapons = new List<NetWeaponStat>(weaponCount);
            for (int j = 0; j < weaponCount; j++)
            {
                string weaponId = reader.ReadString(64);
                string weaponName = reader.ReadString(64);
                string silhouette = reader.ReadString(64);
                byte category = reader.ReadByte();
                int weaponKills = reader.ReadInt32();
                int weaponScore = reader.ReadInt32();
                int streakKills = reader.ReadInt32();
                int throwableApplications = reader.ReadInt32();
                int reasonCount = reader.ReadByte();
                if (reader.Failed || reasonCount > 32)
                {
                    return false;
                }
                List<NetWeaponKillReasonCount> reasons =
                    new List<NetWeaponKillReasonCount>(reasonCount);
                for (int k = 0; k < reasonCount; k++)
                {
                    int reason = reader.ReadInt32();
                    int count = reader.ReadInt32();
                    if (reader.Failed)
                    {
                        return false;
                    }
                    reasons.Add(new NetWeaponKillReasonCount(reason, count));
                }
                if (reader.Failed)
                {
                    return false;
                }
                weapons.Add(new NetWeaponStat(weaponId, weaponName, silhouette,
                    category, weaponKills, weaponScore, streakKills,
                    throwableApplications, reasons));
            }
            int team = reader.ReadInt32();
            string primaryWeaponResourceId = reader.ReadString(160);
            bool leftEarly = reader.ReadBool();
            byte rank = reader.ReadByte();
            if (reader.Failed)
            {
                return false;
            }
            results.Add(new NetParticipantResult(slot, participantId, playerName,
                modelId, avatarId, kills, headshotKills, bestKillStreak,
                deaths, assists, score, team, primaryWeaponResourceId,
                leftEarly, rank, weapons));
        }
        message = new NetMatchResultMessage(winningTeam, roundIndex, highlightSlot,
            friendlyScore, hostileScore, teams, results);
        return true;
    }

    private static void WriteEntityPose(NetWriter writer, NetLobbyPoseState pose)
    {
        byte flags = 0;
        if (pose.Grounded) flags |= LobbyPoseGroundedFlag;
        if (pose.Crouching) flags |= LobbyPoseCrouchingFlag;
        if (pose.Sliding) flags |= LobbyPoseSlidingFlag;
        if (pose.Vaulting) flags |= LobbyPoseVaultingFlag;
        writer.WriteByte(flags);
        writer.WriteByte(QuantizeLobbyRange(pose.VerticalSpeed, LobbyVerticalSpeedRange));
        writer.WriteByte(QuantizeLobbyRange(pose.AimPitch, LobbyAimPitchRange));
        writer.WriteByte(QuantizeLobbyUnit(pose.AimProgress));
    }

    private static NetLobbyPoseState ReadEntityPose(NetReader reader)
    {
        byte flags = reader.ReadByte();
        byte verticalSpeed = reader.ReadByte();
        byte aimPitch = reader.ReadByte();
        byte aimProgress = reader.ReadByte();
        return new NetLobbyPoseState(
            (flags & LobbyPoseGroundedFlag) != 0,
            DequantizeLobbyRange(verticalSpeed, LobbyVerticalSpeedRange),
            DequantizeLobbyRange(aimPitch, LobbyAimPitchRange),
            DequantizeLobbyUnit(aimProgress),
            (flags & LobbyPoseCrouchingFlag) != 0,
            (flags & LobbyPoseSlidingFlag) != 0,
            (flags & LobbyPoseVaultingFlag) != 0);
    }

    public static byte[] EncodeSnapshot(NetSnapshotMessage message)
    {
        NetWriter writer = new NetWriter(512);
        writer.WriteUInt32(message.Sequence);
        writer.WriteByte(message.State);
        writer.WriteByte(message.RoundIndex);
        writer.WriteFloat(message.RoundTimeRemaining);
        int teamCount = Math.Min(message.Teams.Count, byte.MaxValue);
        writer.WriteByte((byte)teamCount);
        for (int i = 0; i < teamCount; i++)
        {
            NetTeamSnapshot team = message.Teams[i];
            writer.WriteByte(team.Team);
            writer.WriteInt32(team.Score);
            writer.WriteInt32(team.RoundWins);
        }
        int entityCount = Math.Min(message.Entities.Count, byte.MaxValue);
        writer.WriteByte((byte)entityCount);
        for (int i = 0; i < entityCount; i++)
        {
            NetEntitySnapshot entity = message.Entities[i];
            writer.WriteByte(entity.Slot);
            writer.WriteVector3(entity.Position);
            writer.WriteUInt16(entity.Yaw);
            writer.WriteUInt16(entity.Health);
            writer.WriteByte(entity.Flags);
            writer.WriteInt32(entity.Kills);
            writer.WriteInt32(entity.Deaths);
            writer.WriteInt32(entity.Assists);
            writer.WriteInt32(entity.Score);
            WriteEntityPose(writer, entity.Pose);
        }
        writer.WriteBool(message.Full);
        writer.WriteFloat(message.PreparationProgress);
        return writer.ToArray();
    }

    public static bool TryDecodeSnapshot(
        byte[] data,
        int offset,
        int length,
        out NetSnapshotMessage message)
    {
        message = null;
        if (data == null || length < 12)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        uint sequence = reader.ReadUInt32();
        byte state = reader.ReadByte();
        byte roundIndex = reader.ReadByte();
        float roundTime = reader.ReadFloat();
        int teamCount = reader.ReadByte();
        if (reader.Failed || teamCount > 16)
        {
            return false;
        }
        List<NetTeamSnapshot> teams = new List<NetTeamSnapshot>(teamCount);
        for (int i = 0; i < teamCount; i++)
        {
            byte team = reader.ReadByte();
            int score = reader.ReadInt32();
            int wins = reader.ReadInt32();
            if (reader.Failed)
            {
                return false;
            }
            teams.Add(new NetTeamSnapshot(team, score, wins));
        }
        int entityCount = reader.ReadByte();
        if (reader.Failed || entityCount > 32)
        {
            return false;
        }
        List<NetEntitySnapshot> entities = new List<NetEntitySnapshot>(entityCount);
        for (int i = 0; i < entityCount; i++)
        {
            byte slot = reader.ReadByte();
            Vector3 position = reader.ReadVector3();
            ushort yaw = reader.ReadUInt16();
            ushort health = reader.ReadUInt16();
            byte flags = reader.ReadByte();
            int kills = reader.ReadInt32();
            int deaths = reader.ReadInt32();
            int assists = reader.ReadInt32();
            int score = reader.ReadInt32();
            NetLobbyPoseState pose = ReadEntityPose(reader);
            if (reader.Failed)
            {
                return false;
            }
            entities.Add(new NetEntitySnapshot(slot, position, yaw, health,
                flags, kills, deaths, assists, score, pose));
        }
        bool full = true;
        if (!reader.Failed && reader.Remaining >= 1)
        {
            full = reader.ReadBool();
        }
        float preparationProgress = 0f;
        if (!reader.Failed && reader.Remaining >= 4)
        {
            preparationProgress = reader.ReadFloat();
        }
        if (reader.Failed)
        {
            return false;
        }
        message = new NetSnapshotMessage(sequence, state, roundIndex,
            roundTime, teams, entities, full, preparationProgress);
        return true;
    }

    public static byte[] EncodeMatchStart(NetMatchStartMessage message)
    {
        NetWriter writer = new NetWriter(256);
        writer.WriteString(Limit(message.ModeId, 64));
        writer.WriteString(Limit(message.MapId, 64));
        writer.WriteString(Limit(message.SceneName, 64));
        int count = Math.Min(message.Slots.Count, byte.MaxValue);
        writer.WriteByte((byte)count);
        for (int i = 0; i < count; i++)
        {
            NetMatchSlot slot = message.Slots[i];
            writer.WriteByte((byte)Math.Min(Math.Max(slot.Slot, 0), byte.MaxValue));
            writer.WriteByte((byte)Math.Min(Math.Max(slot.Team, 0), byte.MaxValue));
            writer.WriteString(Limit(slot.DisplayName, NetConstants.MaxNameLength));
            writer.WriteString(Limit(slot.ModelId, 64));
            writer.WriteString(Limit(slot.ParticipantId, 64));
            writer.WriteString(Limit(slot.AvatarId, 64));
            writer.WriteBool(slot.IsAI);
            writer.WriteBool(slot.IsLocalPlayer);
            writer.WriteByte(slot.Difficulty);
            writer.WriteString(Limit(slot.LoadoutJson,
                NetConstants.MaxAppearanceJsonLength));
        }
        return writer.ToArray();
    }

    public static bool TryDecodeMatchStart(
        byte[] data,
        int offset,
        int length,
        out NetMatchStartMessage message)
    {
        message = null;
        if (data == null || length < 8)
        {
            return false;
        }
        NetReader reader = new NetReader(data, offset, length);
        string modeId = reader.ReadString(64);
        string mapId = reader.ReadString(64);
        string sceneName = reader.ReadString(64);
        int count = reader.ReadByte();
        if (reader.Failed || count > 32)
        {
            return false;
        }
        List<NetMatchSlot> slots = new List<NetMatchSlot>(count);
        for (int i = 0; i < count; i++)
        {
            int slot = reader.ReadByte();
            int team = reader.ReadByte();
            string displayName = reader.ReadString(NetConstants.MaxNameLength);
            string modelId = reader.ReadString(64);
            string participantId = reader.ReadString(64);
            string avatarId = reader.ReadString(64);
            bool isAI = reader.ReadBool();
            bool isLocal = reader.ReadBool();
            byte difficulty = reader.ReadByte();
            string loadoutJson = reader.ReadString(
                NetConstants.MaxAppearanceJsonLength);
            if (reader.Failed)
            {
                return false;
            }
            slots.Add(new NetMatchSlot(slot, team, displayName, modelId,
                participantId, avatarId, isAI, isLocal, difficulty, loadoutJson));
        }
        if (reader.Failed)
        {
            return false;
        }
        message = new NetMatchStartMessage(modeId, mapId, sceneName, slots);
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
                writer.WriteString(string.Empty);
                continue;
            }
            writer.WriteString(entry.ParticipantId);
            writer.WriteString(Limit(entry.DisplayName, NetConstants.MaxNameLength));
            writer.WriteString(Limit(entry.ModelId, NetConstants.MaxModelIdLength));
            writer.WriteBool(entry.IsHost);
            writer.WriteUInt16(entry.LatencyMs);
            writer.WriteString(Limit(entry.AvatarId, NetConstants.MaxResourceIdLength));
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
            string avatarId = string.Empty;
            if (!reader.Failed && reader.Remaining >= 2)
            {
                avatarId = reader.ReadString(NetConstants.MaxResourceIdLength);
            }
            if (reader.Failed)
            {
                break;
            }
            roster.Add(new NetParticipantEntry(id, displayName, modelId, isHost,
                latencyMs, avatarId));
        }
        return roster;
    }
}
