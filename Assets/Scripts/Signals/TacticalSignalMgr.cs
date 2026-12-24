using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

public sealed class SignalMessage
{
    public long Sequence { get; internal set; }
    public PlayerInfo Sender { get; internal set; }
    public int SenderTeam { get; internal set; }
    public int RoundIndex { get; internal set; }
    public string SignalId { get; internal set; }
    public Vector3 Position { get; internal set; }
    public Color Color { get; internal set; }
    public float CreatedAt { get; internal set; }
    public double MatchCreatedAt { get; internal set; }
    public float Duration { get; internal set; }
    public string IconResourceId { get; internal set; }
    public string WeaponResourceId { get; internal set; }
    public string EnemyModelId { get; internal set; }
    public string Notice { get; internal set; }
    public SignalCharacterLine Voice { get; internal set; }
    internal Transform FollowTarget { get; set; }
    internal Vector3 FollowLocalPosition { get; set; }
    internal SignalTargetKind TargetKind { get; set; }
    internal CharacterHealth TargetHealth { get; set; }
    internal BombEntity TargetBomb { get; set; }
    internal DroppedEquipmentEntity TargetWeapon { get; set; }
}

public sealed class TacticalSignalMgr : BaseMgr<TacticalSignalMgr>
{
    private const float MaxNetworkSignalDistance = 200f;
    private const int MaxMessagesPerScene = 16;
    private const int MaxPendingRequests = 8;

    private readonly struct PendingSignalRequest
    {
        public readonly NetworkParticipant Participant;
        public readonly NetPacket Packet;

        public PendingSignalRequest(NetworkParticipant participant, NetPacket packet)
        {
            Participant = participant;
            Packet = packet;
        }
    }

    private readonly List<SignalMessage> _messages = new List<SignalMessage>();
    private readonly Dictionary<PlayerInfo, float> _nextSendTimes = new Dictionary<PlayerInfo, float>();
    private readonly List<PlayerInfo> _expiredSenders = new List<PlayerInfo>();
    private readonly List<PendingSignalRequest> _pendingRequests = new List<PendingSignalRequest>();
    private NetworkMgr _manager;
    private SignalCatalogSO _networkCatalog;
    private long _sequence;
    private ResourceScope _resources;
    private bool _subscribed;
    private bool _catalogLoading;

    protected override bool Ddol
    {
        get
        {
            return true;
        }
    }

    public IReadOnlyList<SignalMessage> Messages { get { return _messages; } }
    public Task PendingPublication { get; private set; } = Task.CompletedTask;
    public event Action<SignalMessage> Published;

    protected override void Awake()
    {
        base.Awake();
        _resources = new ResourceScope(ResourceMgr.instance);
        ResolveManager();
    }

    private void OnEnable()
    {
        ResolveManager();
        if (_manager == null)
        {
            return;
        }
        if (!_subscribed)
        {
            _manager.HostPacketReceived += HandleHostPacketReceived;
            _manager.ClientPacketReceived += HandleClientPacketReceived;
            _manager.StateChanged += HandleStateChanged;
            _subscribed = true;
        }
        EnsureNetworkCatalog();
    }

    private void OnDisable()
    {
        if (_manager == null)
        {
            return;
        }
        if (_subscribed)
        {
            _manager.HostPacketReceived -= HandleHostPacketReceived;
            _manager.ClientPacketReceived -= HandleClientPacketReceived;
            _manager.StateChanged -= HandleStateChanged;
            _subscribed = false;
        }
    }

    private void ResolveManager()
    {
        if (_manager == null)
        {
            _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        }
    }

    private void EnsureNetworkCatalog()
    {
        if (_manager != null && _manager.IsHost && !_networkCatalog && !_catalogLoading)
        {
            _ = LoadNetworkCatalogAsync();
        }
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (_manager == null || !_manager.IsHost)
        {
            _pendingRequests.Clear();
            return;
        }
        EnsureNetworkCatalog();
    }

    private void OnDestroy()
    {
        _resources?.Dispose();
        Published = null;
    }

    private void Update()
    {
        RefreshSimulation(null);
    }

    public void RefreshSimulation(GameplaySimulationContext context)
    {
        for (int i = _messages.Count - 1; i >= 0; i--)
        {
            SignalMessage message = _messages[i];
            if (context != null && (!message.Sender || message.Sender.gameObject.scene != context.Scene))
            {
                continue;
            }
            RefreshTarget(message);
            if (GameplaySimulation.UnscaledTime(message.Sender) > message.CreatedAt + message.Duration + 0.6f ||
                !IsCurrent(message))
            {
                _messages.RemoveAt(i);
            }
        }
        CleanExpiredSenders(default(UnityEngine.SceneManagement.Scene));
    }

    public void ClearSimulation(GameplaySimulationContext context)
    {
        if (context == null)
        {
            return;
        }
        for (int i = _messages.Count - 1; i >= 0; i--)
        {
            SignalMessage message = _messages[i];
            if (!message.Sender || message.Sender.gameObject.scene == context.Scene)
            {
                _messages.RemoveAt(i);
            }
        }
        CleanExpiredSenders(context.Scene);
    }

    public bool TrySend(SignalCatalogSO catalog, PlayerInfo sender, Ray ray, string selectedId = null)
    {
        if (!catalog || !sender || !sender.isActiveAndEnabled ||
            !sender.TryGetComponent(out CharacterHealth health) || health.IsDead ||
            _nextSendTimes.TryGetValue(sender, out float next) && GameplaySimulation.UnscaledTime(sender) < next ||
            !IsPlayable(sender))
        {
            return false;
        }
        SignalTarget target;
        SignalDefinition definition;
        if (string.IsNullOrEmpty(selectedId))
        {
            definition = SignalTargetResolver.ResolveQuick(catalog, sender, ray, out target);
        }
        else
        {
            definition = catalog.Find(selectedId);
            if (definition == null || !definition.ShowInWheel)
            {
                return false;
            }
            target = SignalTargetResolver.Resolve(sender, ray, definition);
        }
        if (definition == null)
        {
            return false;
        }
        MatchManager match = MatchManager.Current;
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(sender);
        bool replay = simulation != null && simulation.IsReplay;
        MatchParticipant participant = !replay && match ? match.GetParticipant(sender) : null;
        SignalMessage message = new SignalMessage
        {
            Sequence = ++_sequence,
            Sender = sender,
            SenderTeam = replay ? simulation.GetTeam(sender) : participant != null ? participant.Team : -1,
            RoundIndex = replay ? simulation.RoundIndex : match ? match.RoundIndex : 0,
            SignalId = definition.Id,
            Position = target.Position,
            Color = definition.Color,
            CreatedAt = GameplaySimulation.UnscaledTime(sender),
            Duration = definition.Duration,
            IconResourceId = target.Recognized || string.IsNullOrWhiteSpace(definition.FallbackIconResourceId)
                ? definition.IconResourceId : definition.FallbackIconResourceId,
            EnemyModelId = SignalTargetResolver.GetModelId(target.Enemy),
            WeaponResourceId = target.WeaponResourceId,
            Notice = definition.FormatNotice(sender.PlayerName),
            Voice = definition.FindLine(SignalTargetResolver.GetModelId(sender)),
            FollowTarget = target.FollowTarget,
            FollowLocalPosition = target.FollowTarget ? target.FollowTarget.InverseTransformPoint(target.Position) : Vector3.zero,
            TargetKind = definition.TargetKind
        };
        BindTargetComponents(message);
        _nextSendTimes[sender] = GameplaySimulation.UnscaledTime(sender) + catalog.Cooldown;
        if (_manager != null && _manager.IsClient)
        {
            byte targetSlot = ResolveTargetSlot(target.Enemy);
            NetTacticalSignalRequest request = new NetTacticalSignalRequest(definition.Id,
                ray.origin, ray.direction, target.Position, (byte)definition.TargetKind,
                targetSlot, message.EnemyModelId, target.WeaponResourceId, target.Recognized);
            _manager.SendToHost(NetMessageId.SignalRequest,
                NetProtocol.EncodeTacticalSignalRequest(request));
            return true;
        }
        PendingPublication = PublishAsync(message, definition);
        return true;
    }

    private async Task PublishAsync(SignalMessage message, SignalDefinition definition)
    {
        if (!string.IsNullOrWhiteSpace(message.WeaponResourceId))
        {
            try
            {
                WeaponDefinitionSO weapon = await GameplaySimulation.AwaitAsync(message.Sender,
                    _resources.LoadAsync<WeaponDefinitionSO>(message.WeaponResourceId), "signal.weapon");
                if (weapon)
                {
                    message.Notice = definition.FormatNotice(message.Sender ? message.Sender.PlayerName : string.Empty,
                        weapon.Basic.WeaponName);
                    if (!string.IsNullOrWhiteSpace(weapon.Basic.SilhouetteResourceId))
                    {
                        message.IconResourceId = weapon.Basic.SilhouetteResourceId;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("读取标记枪械失败：" + exception.Message);
            }
            finally
            {
                _resources.Release<WeaponDefinitionSO>(message.WeaponResourceId);
            }
        }
        if (!this || !IsCurrent(message))
        {
            return;
        }
        message.CreatedAt = GameplaySimulation.UnscaledTime(message.Sender);
        RefreshTarget(message);
        PublishMessage(message);
        MatchManager match = MatchManager.Current;
        bool replay = GameplaySimulation.IsReplay(message.Sender);
        if (!replay && match && match.GetParticipant(message.Sender) != null)
        {
            SignalReactionDispatcher.React(message, definition);
        }
        if (message.Sender && message.Voice != null &&
            message.Sender.TryGetComponent(out CombatVoiceCtrl voice))
        {
            voice.SpeakSignal(message.Voice.Text, message.Voice.AudioResourceId);
        }
    }

    private void PublishMessage(SignalMessage message)
    {
        int sceneCount = 0;
        int oldestIndex = -1;
        for (int i = 0; i < _messages.Count; i++)
        {
            if (_messages[i].Sender && _messages[i].Sender.gameObject.scene == message.Sender.gameObject.scene)
            {
                sceneCount++;
                if (oldestIndex < 0)
                {
                    oldestIndex = i;
                }
            }
        }
        if (sceneCount >= MaxMessagesPerScene && oldestIndex >= 0)
        {
            _messages.RemoveAt(oldestIndex);
        }
        MatchManager match = MatchManager.Current;
        if (match && match.GetParticipant(message.Sender) != null)
        {
            message.MatchCreatedAt = match.MatchTimelineTime;
        }
        _messages.Add(message);
        if (_manager != null && _manager.IsHost)
        {
            _manager.BroadcastToParticipants(NetMessageId.SignalEvent,
                NetProtocol.EncodeTacticalSignal(BuildNetworkMessage(message)));
        }
        Published?.Invoke(message);
    }

    private NetTacticalSignalMessage BuildNetworkMessage(SignalMessage message)
    {
        byte targetSlot = 255;
        if (message.TargetKind == SignalTargetKind.Enemy && message.FollowTarget)
        {
            PlayerInfo enemy = message.FollowTarget.GetComponent<PlayerInfo>();
            if (enemy)
            {
                targetSlot = ResolveTargetSlot(enemy);
            }
        }
        return new NetTacticalSignalMessage(message.Sequence, targetSlot,
            ResolveParticipantId(message.Sender), message.Sender ? message.Sender.PlayerName : string.Empty,
            message.SenderTeam, (byte)Mathf.Clamp(message.RoundIndex, 0, byte.MaxValue),
            message.SignalId, message.Position, message.Color, message.Duration,
            message.IconResourceId, message.EnemyModelId, message.WeaponResourceId,
            message.Notice, message.Voice != null ? message.Voice.Text : string.Empty,
            message.Voice != null ? message.Voice.AudioResourceId : string.Empty,
            (byte)message.TargetKind, targetSlot, message.FollowLocalPosition,
            message.FollowTarget != null);
    }

    private void HandleHostPacketReceived(NetworkParticipant participant, NetPacket packet)
    {
        if (participant == null || packet == null || packet.Type != NetMessageId.SignalRequest ||
            _manager == null || !_manager.IsHost)
        {
            return;
        }
        if (!_networkCatalog)
        {
            DeferRequest(participant, packet);
            EnsureNetworkCatalog();
            return;
        }
        ProcessHostRequest(participant, packet);
    }

    private void DeferRequest(NetworkParticipant participant, NetPacket packet)
    {
        if (_pendingRequests.Count >= MaxPendingRequests)
        {
            _pendingRequests.RemoveAt(0);
        }
        _pendingRequests.Add(new PendingSignalRequest(participant, packet));
    }

    private void FlushPendingRequests()
    {
        while (_pendingRequests.Count > 0)
        {
            PendingSignalRequest pending = _pendingRequests[0];
            _pendingRequests.RemoveAt(0);
            if (!_networkCatalog)
            {
                continue;
            }
            ProcessHostRequest(pending.Participant, pending.Packet);
        }
    }

    private void ProcessHostRequest(NetworkParticipant participant, NetPacket packet)
    {
        if (participant == null || packet == null || _manager == null || !_manager.IsHost || !_networkCatalog)
        {
            return;
        }
        if (!NetProtocol.TryDecodeTacticalSignalRequest(packet.Payload, 0,
            packet.Payload.Length, out NetTacticalSignalRequest request))
        {
            return;
        }
        SignalDefinition definition = _networkCatalog.Find(request.SignalId);
        if (definition == null || !definition.ShowInWheel ||
            request.RayDirection.sqrMagnitude <= 0.0001f)
        {
            return;
        }
        PlayerInfo sender = ResolveSender(participant.ParticipantId);
        if (!sender || !sender.isActiveAndEnabled ||
            !sender.TryGetComponent(out CharacterHealth health) || health.IsDead ||
            _nextSendTimes.TryGetValue(sender, out float next) &&
            GameplaySimulation.UnscaledTime(sender) < next ||
            !IsPlayable(sender))
        {
            return;
        }
        Vector3 origin = sender.transform.position + Vector3.up * 1.4f;
        Ray ray = new Ray(origin, request.RayDirection.normalized);
        SignalTarget target = SignalTargetResolver.Resolve(sender, ray, definition);
        if (!target.Recognized && request.Recognized &&
            definition.TargetKind != SignalTargetKind.Location &&
            Vector3.Distance(request.Position, origin) <= MaxNetworkSignalDistance)
        {
            PlayerInfo enemy = ResolveEnemyBySlot(request.TargetSlot);
            target = new SignalTarget(request.Position, true, enemy,
                request.WeaponResourceId, enemy ? enemy.transform : null);
        }
        MatchManager match = MatchManager.Current;
        MatchParticipant senderParticipant = match ? match.GetParticipant(sender) : null;
        SignalMessage message = new SignalMessage
        {
            Sequence = ++_sequence,
            Sender = sender,
            SenderTeam = senderParticipant != null ? senderParticipant.Team : -1,
            RoundIndex = match ? match.RoundIndex : 0,
            SignalId = definition.Id,
            Position = target.Position,
            Color = definition.Color,
            CreatedAt = GameplaySimulation.UnscaledTime(sender),
            Duration = definition.Duration,
            IconResourceId = target.Recognized || string.IsNullOrWhiteSpace(definition.FallbackIconResourceId)
                ? definition.IconResourceId : definition.FallbackIconResourceId,
            EnemyModelId = SignalTargetResolver.GetModelId(target.Enemy),
            WeaponResourceId = target.WeaponResourceId,
            Notice = definition.FormatNotice(sender.PlayerName),
            Voice = definition.FindLine(SignalTargetResolver.GetModelId(sender)),
            FollowTarget = target.FollowTarget,
            FollowLocalPosition = target.FollowTarget ? target.FollowTarget.InverseTransformPoint(target.Position) : Vector3.zero,
            TargetKind = definition.TargetKind
        };
        BindTargetComponents(message);
        _nextSendTimes[sender] = GameplaySimulation.UnscaledTime(sender) + _networkCatalog.Cooldown;
        PendingPublication = PublishAsync(message, definition);
    }

    private void HandleClientPacketReceived(NetPacket packet)
    {
        if (packet == null || packet.Type != NetMessageId.SignalEvent ||
            _manager == null || !_manager.IsClient)
        {
            return;
        }
        if (!NetProtocol.TryDecodeTacticalSignal(packet.Payload, 0,
            packet.Payload.Length, out NetTacticalSignalMessage networkMessage))
        {
            return;
        }
        PlayerInfo sender = ResolveSender(networkMessage.SenderId);
        if (!sender)
        {
            return;
        }
        SignalMessage message = new SignalMessage
        {
            Sequence = networkMessage.Sequence,
            Sender = sender,
            SenderTeam = networkMessage.SenderTeam,
            RoundIndex = networkMessage.RoundIndex,
            SignalId = networkMessage.SignalId,
            Position = networkMessage.Position,
            Color = networkMessage.Color,
            CreatedAt = GameplaySimulation.UnscaledTime(sender),
            Duration = networkMessage.Duration,
            IconResourceId = networkMessage.IconResourceId,
            WeaponResourceId = networkMessage.WeaponResourceId,
            EnemyModelId = networkMessage.EnemyModelId,
            Notice = networkMessage.Notice,
            Voice = SignalCharacterLine.Create(string.Empty, networkMessage.VoiceText,
                networkMessage.VoiceAudioResourceId),
            FollowLocalPosition = networkMessage.FollowLocalPosition,
            TargetKind = (SignalTargetKind)networkMessage.TargetKind
        };
        message.FollowTarget = ResolveNetworkTarget(message, networkMessage.TargetSlot);
        BindTargetComponents(message);
        PublishMessage(message);
        if (message.Voice != null && !string.IsNullOrWhiteSpace(message.Voice.AudioResourceId) &&
            sender.TryGetComponent(out CombatVoiceCtrl voice))
        {
            voice.SpeakSignal(message.Voice.Text, message.Voice.AudioResourceId);
        }
    }

    private static Transform ResolveNetworkTarget(SignalMessage message, byte targetSlot)
    {
        if (message.TargetKind == SignalTargetKind.Enemy)
        {
            PlayerInfo enemy = ResolveEnemyBySlot(targetSlot);
            return enemy ? enemy.transform : null;
        }
        if (message.TargetKind == SignalTargetKind.Bomb)
        {
            BombEntity bomb = FindFirstObjectByType<BombEntity>();
            return bomb ? bomb.transform : null;
        }
        if (message.TargetKind == SignalTargetKind.Weapon)
        {
            DroppedEquipmentEntity[] dropped = FindObjectsByType<DroppedEquipmentEntity>(
                FindObjectsSortMode.None);
            float best = 2.5f;
            DroppedEquipmentEntity match = null;
            for (int i = 0; i < dropped.Length; i++)
            {
                if (!dropped[i] || !dropped[i].isActiveAndEnabled || !dropped[i].IsWeapon)
                {
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(message.WeaponResourceId) &&
                    dropped[i].WeaponResourceId != message.WeaponResourceId)
                {
                    continue;
                }
                float distance = Vector3.Distance(dropped[i].transform.position, message.Position);
                if (distance < best)
                {
                    best = distance;
                    match = dropped[i];
                }
            }
            return match ? match.transform : null;
        }
        return null;
    }

    private static void BindTargetComponents(SignalMessage message)
    {
        if (!message.FollowTarget)
        {
            return;
        }
        message.TargetHealth = message.FollowTarget.GetComponent<CharacterHealth>();
        message.TargetBomb = message.FollowTarget.GetComponent<BombEntity>();
        DroppedEquipmentEntity equipment = message.FollowTarget.GetComponent<DroppedEquipmentEntity>();
        message.TargetWeapon = equipment && equipment.IsWeapon ? equipment : null;
    }

    private static PlayerInfo ResolveSender(string participantId)
    {
        if (string.IsNullOrEmpty(participantId))
        {
            return null;
        }
        MatchManager match = MatchManager.Current;
        if (match && match.Config != null && match.State != MatchState.Idle)
        {
            IReadOnlyList<MatchParticipant> roster = match.Roster;
            for (int i = 0; i < roster.Count; i++)
            {
                if (roster[i] != null && roster[i].Info &&
                    string.Equals(roster[i].ParticipantId, participantId, StringComparison.Ordinal))
                {
                    return roster[i].Info;
                }
            }
        }
        IReadOnlyList<RoomPlayerIdentity> identities = RoomPlayerIdentity.Active;
        for (int i = 0; i < identities.Count; i++)
        {
            if (identities[i] && string.Equals(identities[i].ParticipantId,
                participantId, StringComparison.Ordinal))
            {
                return identities[i].GetComponent<PlayerInfo>();
            }
        }
        return null;
    }

    private static string ResolveParticipantId(PlayerInfo player)
    {
        if (!player)
        {
            return string.Empty;
        }
        MatchManager match = MatchManager.Current;
        if (match && match.Config != null && match.State != MatchState.Idle)
        {
            MatchParticipant participant = match.GetParticipant(player);
            if (participant != null && !string.IsNullOrEmpty(participant.ParticipantId))
            {
                return participant.ParticipantId;
            }
        }
        RoomPlayerIdentity identity = player.GetComponent<RoomPlayerIdentity>();
        return identity != null ? identity.ParticipantId : string.Empty;
    }

    private static byte ResolveTargetSlot(PlayerInfo enemy)
    {
        if (!enemy)
        {
            return 255;
        }
        MatchManager match = MatchManager.Current;
        MatchParticipant participant = match ? match.GetParticipant(enemy) : null;
        return participant != null ? (byte)Mathf.Clamp(participant.Slot, 0, 254) : (byte)255;
    }

    private static PlayerInfo ResolveEnemyBySlot(byte slot)
    {
        if (slot == 255)
        {
            return null;
        }
        MatchManager match = MatchManager.Current;
        MatchParticipant participant = match ? match.GetParticipantBySlot(slot) : null;
        return participant != null ? participant.Info : null;
    }

    private async Task LoadNetworkCatalogAsync()
    {
        if (_networkCatalog || _catalogLoading || _resources == null || _resources.IsDisposed)
        {
            return;
        }
        _catalogLoading = true;
        try
        {
            _networkCatalog = await _resources.LoadAsync<SignalCatalogSO>(SignalCatalogSO.ResourceId);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("读取网络信号目录失败：" + exception.Message);
        }
        finally
        {
            _catalogLoading = false;
        }
        if (!this)
        {
            return;
        }
        FlushPendingRequests();
    }

    private void CleanExpiredSenders(UnityEngine.SceneManagement.Scene scene)
    {
        _expiredSenders.Clear();
        foreach (KeyValuePair<PlayerInfo, float> pair in _nextSendTimes)
        {
            if (!pair.Key || scene.IsValid() && pair.Key.gameObject.scene == scene)
            {
                _expiredSenders.Add(pair.Key);
            }
        }
        for (int i = 0; i < _expiredSenders.Count; i++)
        {
            _nextSendTimes.Remove(_expiredSenders[i]);
        }
    }

    private static void RefreshTarget(SignalMessage message)
    {
        Transform target = message.FollowTarget;
        if (!target)
        {
            return;
        }
        bool valid = target.gameObject.activeInHierarchy && message.Sender &&
            target.gameObject.scene == message.Sender.gameObject.scene;
        if (message.TargetKind == SignalTargetKind.Enemy)
        {
            valid &= CombatDamage.CanDamage(message.TargetHealth, message.Sender);
        }
        else if (message.TargetKind == SignalTargetKind.Bomb)
        {
            BombEntity bomb = message.TargetBomb;
            valid &= bomb && bomb.isActiveAndEnabled &&
                (bomb.State == BombEntityState.OnGround || bomb.State == BombEntityState.Planted);
        }
        else if (message.TargetKind == SignalTargetKind.Weapon)
        {
            DroppedEquipmentEntity weapon = message.TargetWeapon;
            valid &= weapon && weapon.IsWeapon && weapon.isActiveAndEnabled;
        }
        if (!valid)
        {
            message.FollowTarget = null;
            return;
        }
        message.Position = target.TransformPoint(message.FollowLocalPosition);
    }

    public static bool CanObserve(SignalMessage message, PlayerInfo viewer)
    {
        if (message == null || !IsCurrent(message) ||
            !SignalTargetResolver.CanObserve(message.Sender, viewer))
        {
            return false;
        }
        MatchManager match = MatchManager.Current;
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(message.Sender);
        if (simulation != null && simulation.IsReplay)
        {
            return simulation.GetTeam(message.Sender) == message.SenderTeam;
        }
        MatchParticipant sender = match ? match.GetParticipant(message.Sender) : null;
        return sender == null ? message.SenderTeam < 0 : sender.Team == message.SenderTeam;
    }

    private static bool IsCurrent(SignalMessage message)
    {
        if (!message.Sender)
        {
            return false;
        }
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(message.Sender);
        if (simulation != null && simulation.IsReplay)
        {
            return simulation.RoundIndex == message.RoundIndex && simulation.IsPlayable;
        }
        MatchManager match = MatchManager.Current;
        return message.Sender && (!match || match.RoundIndex == message.RoundIndex) && IsPlayable();
    }

    public static bool IsPlayable()
    {
        MatchManager match = MatchManager.Current;
        return !SceneTransitionService.IsLoading && (!match || match.State != MatchState.MatchOver &&
            match.State != MatchState.RoundOver);
    }

    public static bool IsPlayable(Component owner)
    {
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(owner);
        return simulation != null && simulation.IsReplay ? simulation.IsPlayable : IsPlayable();
    }
}
