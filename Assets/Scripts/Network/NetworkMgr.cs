using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using UnityEngine;

public enum NetworkRole
{
    Offline = 0,
    Host = 1,
    Client = 2
}

public enum NetworkState
{
    Offline = 0,
    SelectingMode = 1,
    BrowsingRooms = 2,
    Hosting = 3,
    Connecting = 4,
    Handshaking = 5,
    Lobby = 6,
    LoadingMatch = 7,
    InMatch = 8,
    PostGame = 9,
    Disconnected = 10
}

public sealed class NetworkMgr : BaseMgr<NetworkMgr>
{
    private const string DefaultModelId = "character.anbi";
    private const string FallbackHostName = "房主";

    private readonly List<NetParticipantEntry> _roster = new List<NetParticipantEntry>();
    private readonly RoomBrowser _browser = new RoomBrowser();
    private readonly LanRoomDiscovery _discovery = new LanRoomDiscovery();
    private readonly LanRoomBroadcaster _broadcaster = new LanRoomBroadcaster();
    private readonly RoomInfoQueryClient _query = new RoomInfoQueryClient();
    private readonly PublicIpProbe _publicIpProbe = new PublicIpProbe();
    private Task<bool> _portMappingTask;

    private NetworkRole _role = NetworkRole.Offline;
    private NetworkState _state = NetworkState.Offline;
    private NetworkRoomHost _host;
    private NetworkRoomClient _client;
    private string _roomName = string.Empty;
    private string _roomCodeCompact = string.Empty;
    private string _roomCodeDisplay = string.Empty;
    private IPAddress _roomAddress;
    private int _roomPort;
    private string _localParticipantId = string.Empty;
    private string _hostParticipantId = string.Empty;
    private string _localModelId = string.Empty;
    private string _lastError = string.Empty;
    private string _pendingQueryCode = string.Empty;

    protected override bool Ddol { get { return true; } }

    public NetworkRole Role { get { return _role; } }

    public NetworkState State { get { return _state; } }

    public bool IsOnline { get { return _role != NetworkRole.Offline; } }

    public bool IsHost { get { return _role == NetworkRole.Host; } }

    public bool IsClient { get { return _role == NetworkRole.Client; } }

    public bool IsInRoomLobby
    {
        get { return _state == NetworkState.Hosting || _state == NetworkState.Lobby; }
    }

    public bool PreparationActive { get; private set; }

    public bool IsWorldEntryLocked
    {
        get
        {
            if (_role == NetworkRole.Offline) return false;
            if (PreparationActive || _state == NetworkState.LoadingMatch ||
                _state == NetworkState.InMatch || _state == NetworkState.PostGame)
            {
                return true;
            }
            MatchPreparationCtrl zone = FindFirstObjectByType<MatchPreparationCtrl>();
            return zone && zone.IsPreparing;
        }
    }

    public string RoomName { get { return _roomName; } }

    public string RoomCodeCompact { get { return _roomCodeCompact; } }

    public string RoomCodeDisplay { get { return _roomCodeDisplay; } }

    public IPAddress RoomAddress { get { return _roomAddress; } }

    public int RoomPort { get { return _roomPort; } }

    public string LocalParticipantId { get { return _localParticipantId; } }

    public string HostParticipantId { get { return _hostParticipantId; } }

    public string LocalModelId { get { return _localModelId; } }

    public string LastError { get { return _lastError; } }

    public bool DebugLogging
    {
        get { return NetDebug.Enabled; }
        set { NetDebug.Enabled = value; }
    }

    public IReadOnlyList<NetParticipantEntry> Roster { get { return _roster; } }

    public RoomBrowser Browser { get { return _browser; } }

    public LanRoomDiscovery Discovery { get { return _discovery; } }

    public NetworkRoomHost Host { get { return _host; } }

    public NetworkRoomClient Client { get { return _client; } }

    public PublicIpProbe PublicIp { get { return _publicIpProbe; } }

    public bool IsDiscoveryListening { get { return _discovery.IsListening; } }

    public event Action<NetworkState, NetworkState> StateChanged;
    public event Action RoomListChanged;
    public event Action RosterChanged;
    public event Action JoinedRoom;
    public event Action<string> ConnectFailed;
    public event Action<NetRejectReason> JoinRejected;
    public event Action<NetDisconnectReason> Disconnected;
    public event Action<string> PublicQueryFailed;
    public event Action<string> PublicIpProbeCompleted;
    public event Action<bool> PortMappingCompleted;
    public event Action<NetworkParticipant> ParticipantJoined;
    public event Action<NetworkParticipant, NetDisconnectReason> ParticipantRemoved;
    public event Action<NetworkParticipant, NetPacket> HostPacketReceived;
    public event Action<NetPacket> ClientPacketReceived;
    public event Action<NetworkParticipant, NetUdpPacket> HostUdpPacketReceived;
    public event Action<NetUdpPacket> ClientUdpPacketReceived;

    protected override void Awake()
    {
        base.Awake();
        if (Existing != this)
        {
            return;
        }
        _browser.Changed += HandleBrowserChanged;
        _publicIpProbe.Completed += HandlePublicIpProbeCompleted;
        gameObject.AddComponent<LobbyAvatarSpawner>();
        gameObject.AddComponent<LobbyMovementRelay>();
        gameObject.AddComponent<NetRoomFxTransport>();
        gameObject.AddComponent<NetworkLobbyDamageSync>();
        gameObject.AddComponent<NetworkChatRelay>();
        gameObject.AddComponent<NetworkRoomLifecycle>();
        gameObject.AddComponent<NetworkRoomHud>();
        gameObject.AddComponent<NetworkKickController>();
        gameObject.AddComponent<NetworkPreparationSync>();
        gameObject.AddComponent<NetworkMatchLauncher>();
        gameObject.AddComponent<NetEntityRegistry>();
        gameObject.AddComponent<NetworkInterpolator>();
        gameObject.AddComponent<NetworkClientPrediction>();
        gameObject.AddComponent<NetworkAvatarFactory>();
        gameObject.AddComponent<NetworkMatchHost>();
        gameObject.AddComponent<NetworkMatchClient>();
        gameObject.AddComponent<NetworkInputFeeder>();
        gameObject.AddComponent<NetworkReplayTransfer>();
        gameObject.AddComponent<NetworkMatchEvents>();
        gameObject.AddComponent<NetworkPossessionAuthority>();
        gameObject.AddComponent<NetworkClientSimulationGate>();
        gameObject.AddComponent<NetworkDiagnostics>();
        gameObject.AddComponent<NetworkDiagnosticsUI>();
        gameObject.AddComponent<NetworkBombSync>();
        gameObject.AddComponent<NetworkDoorSync>();
        gameObject.AddComponent<NetworkDroppedEquipmentSync>();
        gameObject.AddComponent<NetworkBombShopCtrl>();
        gameObject.AddComponent<NetworkAppearanceRelay>();
        gameObject.AddComponent<NetworkReconnectService>();
    }

    private void OnApplicationQuit()
    {
        if (_role == NetworkRole.Host)
        {
            if (_host != null)
            {
                _host.DismissAll();
            }
            ShutdownHost();
            StopBrowsing();
        }
        else if (_role == NetworkRole.Client)
        {
            if (_client != null)
            {
                _client.Disconnect();
            }
            DetachClient();
        }
        _role = NetworkRole.Offline;
    }

    private void OnDestroy()
    {
        if (Existing != this)
        {
            return;
        }
        _browser.Changed -= HandleBrowserChanged;
        _publicIpProbe.Completed -= HandlePublicIpProbeCompleted;
        _publicIpProbe.Cancel();
        ShutdownRoom();
        _discovery.Dispose();
        _broadcaster.Dispose();
        _query.Dispose();
    }

    private void Update()
    {
        float deltaTime = Time.unscaledDeltaTime;
        if (deltaTime > 0.25f)
        {
            deltaTime = 0.25f;
        }

        if (_host != null)
        {
            _host.Poll(deltaTime);
        }
        if (_broadcaster.IsRunning)
        {
            _broadcaster.Update(deltaTime);
        }
        if (_client != null && _role == NetworkRole.Client)
        {
            _client.Poll(deltaTime);
        }

        PollRoomBrowser();
        PollRoomInfoQuery(deltaTime);
        _publicIpProbe.Poll();
    }

    public void EnterWorldSelect()
    {
        if (_role != NetworkRole.Offline)
        {
            return;
        }
        if (_state == NetworkState.Offline || _state == NetworkState.Disconnected)
        {
            _lastError = string.Empty;
            SetState(NetworkState.SelectingMode);
        }
    }

    public void LeaveWorldSelect()
    {
        if (_role != NetworkRole.Offline)
        {
            return;
        }
        StopBrowsing();
        _lastError = string.Empty;
        SetState(NetworkState.Offline);
    }

    public RoomBrowser OpenRoomBrowser(RoomBrowserMode mode)
    {
        if (_role != NetworkRole.Offline)
        {
            return _browser;
        }
        _lastError = string.Empty;
        _query.Cancel();
        _pendingQueryCode = string.Empty;
        _browser.SetMode(mode);
        if (mode == RoomBrowserMode.Lan)
        {
            StartLanDiscovery();
        }
        else
        {
            _discovery.StopListening();
        }
        SetState(NetworkState.BrowsingRooms);
        return _browser;
    }

    public void CloseRoomBrowser()
    {
        if (_role != NetworkRole.Offline)
        {
            return;
        }
        StopBrowsing();
        if (_state == NetworkState.BrowsingRooms)
        {
            SetState(NetworkState.SelectingMode);
        }
    }

    public void SetRoomBrowserFilter(string text)
    {
        if (_role != NetworkRole.Offline)
        {
            return;
        }
        if (_query.IsActive)
        {
            _query.Cancel();
            _pendingQueryCode = string.Empty;
        }
        _browser.SetFilter(text);
    }

    public void RetryRoomBrowserQuery()
    {
        if (_role != NetworkRole.Offline || _browser.Mode != RoomBrowserMode.Public)
        {
            return;
        }
        _query.Cancel();
        _pendingQueryCode = string.Empty;
        _lastError = string.Empty;
        _browser.RetryPublicQuery();
    }

    public bool BeginPublicIpProbe()
    {
        return _publicIpProbe.Begin();
    }

    public bool BeginPortMapping()
    {
        if (_role != NetworkRole.Host)
        {
            return false;
        }
        if (_portMappingTask != null && !_portMappingTask.IsCompleted)
        {
            return true;
        }
        _portMappingTask = PortMappingService.TryMapPortAsync(NetConstants.DefaultPort);
        _ = NotifyPortMappingAsync(_portMappingTask);
        return true;
    }

    private async Task NotifyPortMappingAsync(Task<bool> task)
    {
        bool mapped = await task;
        PortMappingCompleted?.Invoke(mapped);
    }

    public bool CreateRoom(string roomName, IPAddress advertiseAddress, bool lanBroadcast, out string error)
    {
        error = string.Empty;
        if (_role != NetworkRole.Offline)
        {
            error = "当前已在房间中。";
            return false;
        }
        if (!RoomCodeCodec.IsValidAddress(advertiseAddress))
        {
            error = "房间地址无效，请检查局域网连接或公网 IP。";
            return false;
        }
        StopBrowsing();
        if (!PortMappingService.TryCheckPorts(out error))
        {
            return false;
        }

        _lastError = string.Empty;

        string hostName = LocalPlayerNameService.CurrentName;
        if (string.IsNullOrWhiteSpace(hostName))
        {
            hostName = FallbackHostName;
        }
        string trimmedName = string.IsNullOrWhiteSpace(roomName)
            ? NetProtocol.Limit(hostName + NetConstants.DefaultRoomNameSuffix, NetConstants.MaxNameLength)
            : NetProtocol.Limit(roomName, NetConstants.MaxNameLength);
        string modelId = ResolveLocalModelId();

        NetworkRoomHost host = new NetworkRoomHost(hostName, modelId,
            AccountDataService.Current.AvatarId);
        if (!host.Start(trimmedName, NetConstants.DefaultPort))
        {
            host.Dispose();
            error = "无法在端口 27777 启动房间，端口可能已被占用。";
            return false;
        }

        _host = host;
        _host.RosterChanged += HandleHostRosterChanged;
        _host.ParticipantJoined += HandleHostParticipantJoined;
        _host.ParticipantRemoved += HandleHostParticipantRemoved;
        _host.PacketReceived += HandleHostPacketReceived;
        _host.UdpPacketReceived += HandleHostUdpPacketReceived;

        _roomName = trimmedName;
        _roomAddress = advertiseAddress;
        _roomPort = NetConstants.DefaultPort;
        _roomCodeCompact = RoomCodeCodec.EncodeCompact(advertiseAddress, (ushort)NetConstants.DefaultPort);
        _roomCodeDisplay = RoomCodeCodec.FormatCompact(_roomCodeCompact);
        _localParticipantId = _host.HostParticipantId;
        _hostParticipantId = _host.HostParticipantId;
        _localModelId = modelId;
        _role = NetworkRole.Host;

        RefreshHostRoster();
        RosterChanged?.Invoke();

        if (lanBroadcast)
        {
            _broadcaster.Start(BuildBroadcastInfo);
        }
        SetState(NetworkState.Hosting);
        if (!lanBroadcast)
        {
            BeginPortMapping();
        }
        return true;
    }

    public bool JoinRoom(IPAddress address, ushort port, out string error)
    {
        error = string.Empty;
        if (_role != NetworkRole.Offline)
        {
            error = "当前已在房间中。";
            return false;
        }
        if (address == null || port == 0)
        {
            error = "房间地址无效。";
            return false;
        }

        StopBrowsing();
        _lastError = string.Empty;

        if (_client == null)
        {
            CreateClient();
        }
        string modelId = ResolveLocalModelId();
        string playerName = LocalPlayerNameService.CurrentName;
        ulong nonce = (ulong)DateTime.UtcNow.Ticks;
        if (!_client.BeginConnect(address, port, playerName, modelId, Application.version, nonce))
        {
            error = "连接请求正在进行中。";
            return false;
        }

        _roomName = string.Empty;
        _roomAddress = address;
        _roomPort = port;
        _roomCodeCompact = RoomCodeCodec.EncodeCompact(address, port);
        _roomCodeDisplay = RoomCodeCodec.FormatCompact(_roomCodeCompact);
        _localParticipantId = string.Empty;
        _hostParticipantId = string.Empty;
        _localModelId = modelId;
        _roster.Clear();
        _role = NetworkRole.Client;
        SetState(NetworkState.Connecting);
        return true;
    }

    public bool JoinRoomByCode(string roomCode, out string error)
    {
        error = string.Empty;
        if (!RoomCodeCodec.TryDecode(roomCode, out IPAddress address, out ushort port, out RoomCodeError codeError))
        {
            error = DescribeRoomCodeError(codeError);
            return false;
        }
        return JoinRoom(address, port, out error);
    }

    public void LeaveRoom()
    {
        if (_role == NetworkRole.Host)
        {
            if (_host != null)
            {
                _host.DismissAll();
            }
            ShutdownHost();
        }
        else if (_role == NetworkRole.Client)
        {
            if (_client != null)
            {
                _client.Disconnect();
            }
            DetachClient();
        }
        _role = NetworkRole.Offline;
        ResetRoomFields();
        SetState(NetworkState.Offline);
    }

    public void ReturnToOffline()
    {
        if (_role == NetworkRole.Host)
        {
            LeaveRoom();
            StopBrowsing();
            return;
        }
        if (_role == NetworkRole.Client)
        {
            if (_client != null)
            {
                _client.Disconnect();
            }
            DetachClient();
        }
        StopBrowsing();
        _role = NetworkRole.Offline;
        ResetRoomFields();
        SetState(NetworkState.Offline);
    }

    public bool KickParticipant(string participantId)
    {
        if (_role != NetworkRole.Host || _host == null)
        {
            return false;
        }
        return _host.Kick(participantId);
    }

    public void SetPreparationActive(bool active)
    {
        PreparationActive = active;
    }

    public void NotifyMatchLoading()
    {
        if (_role != NetworkRole.Offline)
        {
            SetState(NetworkState.LoadingMatch);
        }
    }

    public void NotifyMatchStarted()
    {
        if (_role != NetworkRole.Offline)
        {
            SetState(NetworkState.InMatch);
        }
    }

    public void NotifyMatchEnded()
    {
        if (_role != NetworkRole.Offline)
        {
            SetState(NetworkState.PostGame);
        }
    }

    public bool UpdateHostModel(string modelId)
    {
        if (_role != NetworkRole.Host || _host == null ||
            !NetworkRoomHost.IsAllowedModelId(modelId))
        {
            return false;
        }
        NetworkParticipant host = _host.FindParticipant(_hostParticipantId);
        if (host == null || string.Equals(host.ModelId, modelId, StringComparison.Ordinal))
        {
            return false;
        }
        host.SetModelId(modelId);
        _localModelId = modelId;
        _host.BroadcastRoster();
        RefreshHostRoster();
        RosterChanged?.Invoke();
        return true;
    }

    public bool UpdateDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName) ||
            _role == NetworkRole.Offline || !IsInRoomLobby)
        {
            return false;
        }
        string normalized = NetProtocol.Limit(displayName.Trim(), NetConstants.MaxNameLength);
        if (_role == NetworkRole.Host && _host != null)
        {
            NetworkParticipant host = _host.FindParticipant(_hostParticipantId);
            if (host == null || string.Equals(host.DisplayName, normalized, StringComparison.Ordinal))
            {
                return false;
            }
            host.SetDisplayName(normalized);
            _host.BroadcastRoster();
            RefreshHostRoster();
            RosterChanged?.Invoke();
            return true;
        }
        if (_role == NetworkRole.Client)
        {
            return SendToHost(NetMessageId.DisplayNameUpdate,
                NetProtocol.EncodeDisplayNameUpdate(normalized));
        }
        return false;
    }

    public bool UpdateHostAvatarId(string avatarId)
    {
        if (_role != NetworkRole.Host || _host == null || !IsInRoomLobby)
        {
            return false;
        }
        NetworkParticipant host = _host.FindParticipant(_hostParticipantId);
        if (host == null || string.Equals(host.AvatarId, avatarId ?? string.Empty, StringComparison.Ordinal))
        {
            return false;
        }
        host.SetAvatarId(avatarId);
        _host.BroadcastRoster();
        RefreshHostRoster();
        RosterChanged?.Invoke();
        return true;
    }

    public bool SendToHost(NetMessageId type, byte[] payload)
    {
        if (_role != NetworkRole.Client || _client == null)
        {
            return false;
        }
        return _client.Send(type, payload);
    }

    public void BroadcastToParticipants(NetMessageId type, byte[] payload)
    {
        if (_role != NetworkRole.Host || _host == null)
        {
            return;
        }
        _host.Broadcast(type, payload);
    }

    public void SendToParticipant(NetworkParticipant participant, NetMessageId type, byte[] payload)
    {
        if (_role != NetworkRole.Host || _host == null)
        {
            return;
        }
        _host.SendTo(participant, type, payload);
    }

    public bool SendToParticipantId(string participantId, NetMessageId type, byte[] payload)
    {
        if (_role != NetworkRole.Host || _host == null ||
            string.IsNullOrEmpty(participantId))
        {
            return false;
        }
        NetworkParticipant participant = _host.FindParticipant(participantId);
        if (participant == null || participant.IsHost)
        {
            return false;
        }
        _host.SendTo(participant, type, payload);
        return true;
    }

    public bool SendUdpToHost(NetMessageId type, byte[] payload)
    {
        if (_role != NetworkRole.Client || _client == null)
        {
            return false;
        }
        return _client.SendUdp(type, payload);
    }

    public bool SendUdpToParticipant(NetworkParticipant participant, NetMessageId type, byte[] payload)
    {
        if (_role != NetworkRole.Host || _host == null)
        {
            return false;
        }
        return _host.SendUdpTo(participant, type, payload);
    }

    public void BroadcastUdp(NetMessageId type, byte[] payload)
    {
        if (_role != NetworkRole.Host || _host == null)
        {
            return;
        }
        _host.BroadcastUdp(type, payload);
    }

    public void UpdateParticipantLatency(string participantId, ushort latencyMs)
    {
        if (_role != NetworkRole.Host || _host == null)
        {
            return;
        }
        NetworkParticipant participant = _host.FindParticipant(participantId);
        if (participant != null)
        {
            participant.LatencyMs = latencyMs;
            _host.BroadcastRoster();
            RefreshHostRoster();
            RosterChanged?.Invoke();
        }
    }

    public static bool TrySelectLanAddress(out IPAddress address)
    {
        return LocalAddressCollector.TrySelectPreferred(out address);
    }

    public static string ResolveLocalModelId()
    {
        if (RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity identity) && identity)
        {
            if (identity.TryGetComponent(out LobbyCharacterModelCtrl lobby) &&
                !string.IsNullOrWhiteSpace(lobby.CurrentModelId))
            {
                return lobby.CurrentModelId;
            }
            if (identity.TryGetComponent(out PlayerCharacterModelCtrl combat) &&
                !string.IsNullOrWhiteSpace(combat.CurrentModelId))
            {
                return combat.CurrentModelId;
            }
        }
        return DefaultModelId;
    }

    private void PollRoomBrowser()
    {
        if (_discovery.IsListening)
        {
            _discovery.Poll();
            if (_browser.Mode == RoomBrowserMode.Lan && _state == NetworkState.BrowsingRooms)
            {
                long now = NetTime.NowMs;
                IReadOnlyList<LanRoomBroadcastInfo> entries = _discovery.Entries;
                for (int i = 0; i < entries.Count; i++)
                {
                    _browser.ApplyLanBroadcast(entries[i], now);
                }
                _browser.PruneLan(now);
            }
        }

        if (_state == NetworkState.BrowsingRooms && _browser.Mode == RoomBrowserMode.Public)
        {
            if (_browser.TryBeginPublicQuery(out string roomCode, out IPAddress address, out ushort port))
            {
                _pendingQueryCode = roomCode;
                _lastError = string.Empty;
                _query.Cancel();
                _query.Begin(address, port);
            }
        }
    }

    private void PollRoomInfoQuery(float deltaTime)
    {
        if (_query.IsActive)
        {
            _query.Poll(deltaTime);
        }

        if (_query.State == RoomInfoQueryState.Succeeded)
        {
            string roomCode = _pendingQueryCode;
            IPAddress address = _query.TargetAddress;
            ushort port = _query.TargetPort;
            int latencyMs = _query.LatencyMs;
            NetRoomInfoMessage info = _query.Result;
            _query.Cancel();
            _pendingQueryCode = string.Empty;
            if (info != null && address != null && port != 0 &&
                _state == NetworkState.BrowsingRooms && _browser.Mode == RoomBrowserMode.Public)
            {
                _browser.ApplyPublicQueryResult(roomCode, info, address, port, latencyMs);
            }
            return;
        }

        if (_query.State == RoomInfoQueryState.Failed)
        {
            string reason = _query.FailReason;
            _query.Cancel();
            _pendingQueryCode = string.Empty;
            _lastError = reason;
            if (_state == NetworkState.BrowsingRooms && _browser.Mode == RoomBrowserMode.Public)
            {
                _browser.ClearPublicResult();
            }
            PublicQueryFailed?.Invoke(reason);
        }
    }

    private void CreateClient()
    {
        _client = new NetworkRoomClient();
        _client.Joined += HandleClientJoined;
        _client.ConnectFailed += HandleClientConnectFailed;
        _client.JoinRejected += HandleClientJoinRejected;
        _client.Disconnected += HandleClientDisconnected;
        _client.RosterUpdated += HandleClientRosterUpdated;
        _client.PacketReceived += HandleClientPacketReceived;
        _client.UdpPacketReceived += HandleClientUdpPacketReceived;
    }

    private void DetachClient()
    {
        if (_client == null)
        {
            return;
        }
        _client.Joined -= HandleClientJoined;
        _client.ConnectFailed -= HandleClientConnectFailed;
        _client.JoinRejected -= HandleClientJoinRejected;
        _client.Disconnected -= HandleClientDisconnected;
        _client.RosterUpdated -= HandleClientRosterUpdated;
        _client.PacketReceived -= HandleClientPacketReceived;
        _client.UdpPacketReceived -= HandleClientUdpPacketReceived;
        _client.Dispose();
        _client = null;
    }

    private void ShutdownHost()
    {
        _broadcaster.Stop();
        if (_host == null)
        {
            return;
        }
        _host.RosterChanged -= HandleHostRosterChanged;
        _host.ParticipantJoined -= HandleHostParticipantJoined;
        _host.ParticipantRemoved -= HandleHostParticipantRemoved;
        _host.PacketReceived -= HandleHostPacketReceived;
        _host.UdpPacketReceived -= HandleHostUdpPacketReceived;
        _host.Dispose();
        _host = null;
    }

    private void ShutdownRoom()
    {
        ShutdownHost();
        if (_client != null)
        {
            _client.Dispose();
            _client = null;
        }
        _discovery.StopListening();
        _query.Cancel();
    }

    private void StartLanDiscovery()
    {
        if (_discovery.IsListening)
        {
            return;
        }
        if (!_discovery.StartListening())
        {
            _lastError = "局域网发现端口 27778 被占用，无法监听房间广播。";
            Debug.LogWarning("[Net] " + _lastError);
            return;
        }
        _discovery.Clear();
    }

    private void StopBrowsing()
    {
        _discovery.StopListening();
        _query.Cancel();
        _pendingQueryCode = string.Empty;
        _browser.SetFilter(string.Empty);
        _browser.ClearPublicResult();
        _browser.SetMode(RoomBrowserMode.Lan);
    }

    private void RefreshHostRoster()
    {
        _roster.Clear();
        if (_host == null)
        {
            return;
        }
        IReadOnlyList<NetworkParticipant> participants = _host.Participants;
        for (int i = 0; i < participants.Count; i++)
        {
            _roster.Add(participants[i].ToEntry());
        }
    }

    private void CopyClientRoster()
    {
        _roster.Clear();
        if (_client == null)
        {
            return;
        }
        IReadOnlyList<NetParticipantEntry> entries = _client.Roster;
        for (int i = 0; i < entries.Count; i++)
        {
            _roster.Add(entries[i]);
        }
    }

    private LanRoomBroadcastInfo BuildBroadcastInfo()
    {
        if (_host == null || !_host.IsStarted || _host.Phase != NetRoomPhase.Lobby)
        {
            return null;
        }
        byte[] payload = RoomCodeCodec.EncodePayload(_roomAddress, (ushort)_roomPort);
        if (payload == null)
        {
            return null;
        }
        int count = _host.Participants.Count;
        if (count > byte.MaxValue)
        {
            count = byte.MaxValue;
        }
        return new LanRoomBroadcastInfo(
            payload,
            _roomCodeCompact,
            _roomName,
            _host.Phase,
            (byte)count,
            (byte)NetConstants.MaxPlayers);
    }

    private void ResetRoomFields()
    {
        _roomName = string.Empty;
        _roomCodeCompact = string.Empty;
        _roomCodeDisplay = string.Empty;
        _roomAddress = null;
        _roomPort = 0;
        _localParticipantId = string.Empty;
        _hostParticipantId = string.Empty;
        _roster.Clear();
        RosterChanged?.Invoke();
    }

    private void SetState(NetworkState next)
    {
        if (_state == next)
        {
            return;
        }
        NetworkState previous = _state;
        _state = next;
        if (next == NetworkState.Offline || next == NetworkState.Disconnected)
        {
            PreparationActive = false;
        }
        StateChanged?.Invoke(previous, next);
    }

    private void HandleBrowserChanged()
    {
        RoomListChanged?.Invoke();
    }

    private void HandlePublicIpProbeCompleted(string ip)
    {
        PublicIpProbeCompleted?.Invoke(ip);
    }

    private void HandleHostRosterChanged()
    {
        RefreshHostRoster();
        RosterChanged?.Invoke();
    }

    private void HandleHostParticipantJoined(NetworkParticipant participant)
    {
        ParticipantJoined?.Invoke(participant);
    }

    private void HandleHostParticipantRemoved(NetworkParticipant participant, NetDisconnectReason reason)
    {
        ParticipantRemoved?.Invoke(participant, reason);
    }

    private void HandleHostPacketReceived(NetworkParticipant participant, NetPacket packet)
    {
        HostPacketReceived?.Invoke(participant, packet);
    }

    private void HandleClientJoined()
    {
        if (_client == null)
        {
            return;
        }
        _roomName = _client.RoomName;
        _localParticipantId = _client.LocalParticipantId;
        _hostParticipantId = _client.HostParticipantId;
        _roomCodeCompact = RoomCodeCodec.EncodeCompact(_roomAddress, (ushort)_roomPort);
        _roomCodeDisplay = RoomCodeCodec.FormatCompact(_roomCodeCompact);
        CopyClientRoster();
        SetState(NetworkState.Lobby);
        RosterChanged?.Invoke();
        JoinedRoom?.Invoke();
    }

    private void HandleClientRosterUpdated()
    {
        CopyClientRoster();
        RosterChanged?.Invoke();
    }

    private void HandleClientConnectFailed(string message)
    {
        _lastError = message ?? string.Empty;
        DetachClient();
        _role = NetworkRole.Offline;
        ResetRoomFields();
        SetState(NetworkState.Disconnected);
        ConnectFailed?.Invoke(_lastError);
    }

    private void HandleClientJoinRejected(NetRejectReason reason)
    {
        _lastError = DescribeRejectReason(reason);
        DetachClient();
        _role = NetworkRole.Offline;
        ResetRoomFields();
        SetState(NetworkState.Disconnected);
        JoinRejected?.Invoke(reason);
    }

    private void HandleClientDisconnected(NetDisconnectReason reason)
    {
        _lastError = DescribeDisconnectReason(reason);
        DetachClient();
        _role = NetworkRole.Offline;
        ResetRoomFields();
        SetState(NetworkState.Disconnected);
        Disconnected?.Invoke(reason);
    }

    private void HandleClientPacketReceived(NetPacket packet)
    {
        ClientPacketReceived?.Invoke(packet);
    }

    private void HandleHostUdpPacketReceived(NetworkParticipant participant, NetUdpPacket packet)
    {
        HostUdpPacketReceived?.Invoke(participant, packet);
    }

    private void HandleClientUdpPacketReceived(NetUdpPacket packet)
    {
        ClientUdpPacketReceived?.Invoke(packet);
    }

    private static string DescribeRoomCodeError(RoomCodeError error)
    {
        if (error == RoomCodeError.ChecksumMismatch)
        {
            return "房间码无效，请检查后重新输入。";
        }
        if (error == RoomCodeError.InvalidAddress || error == RoomCodeError.InvalidPort)
        {
            return "房间码无效，请检查后重新输入。";
        }
        return "房间码无效，请输入 12 位房间码。";
    }

    private static string DescribeRejectReason(NetRejectReason reason)
    {
        if (reason == NetRejectReason.VersionMismatch)
        {
            return "版本不一致，无法加入房间。";
        }
        if (reason == NetRejectReason.RoomFull)
        {
            return "房间已满，无法加入。";
        }
        if (reason == NetRejectReason.MatchInProgress)
        {
            return "对局进行中，暂时无法加入。";
        }
        if (reason == NetRejectReason.Kicked)
        {
            return "你已被房主踢出房间。";
        }
        return "协议错误，无法加入房间。";
    }

    private static string DescribeDisconnectReason(NetDisconnectReason reason)
    {
        if (reason == NetDisconnectReason.HostLeft)
        {
            return "房主已断开，房间已解散，已返回大厅。";
        }
        if (reason == NetDisconnectReason.Kicked)
        {
            return "你已被房主踢出房间。";
        }
        if (reason == NetDisconnectReason.Timeout)
        {
            return "与房主的连接超时，已返回大厅。";
        }
        if (reason == NetDisconnectReason.Left)
        {
            return "已离开房间。";
        }
        return "网络协议错误，连接已断开。";
    }
}
