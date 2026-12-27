using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class NetworkMatchLauncher : MonoBehaviour
{
    private const float ReadyTimeout = 8f;
    private const float LocalPlayerWaitTimeout = 6f;

    private NetworkMgr _manager;
    private NetMatchStartMessage _pending;
    private MatchConfig _config;
    private readonly HashSet<string> _ready = new HashSet<string>(StringComparer.Ordinal);
    private bool _launching;
    private bool _started;
    private bool _startedReceived;
    private bool _sceneLoaded;
    private float _readyDeadline;

    public bool IsLaunching { get { return _launching; } }
    public MatchConfig PendingConfig { get { return _config; } }

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        _manager.ClientPacketReceived += HandleClientPacketReceived;
        _manager.HostPacketReceived += HandleHostPacketReceived;
        _manager.StateChanged += HandleStateChanged;
    }

    private void OnDisable()
    {
        if (_manager == null)
        {
            return;
        }
        _manager.ClientPacketReceived -= HandleClientPacketReceived;
        _manager.HostPacketReceived -= HandleHostPacketReceived;
        _manager.StateChanged -= HandleStateChanged;
        _manager = null;
    }

    private void Update()
    {
        if (!_launching || _started || _manager == null || !_manager.IsHost)
        {
            return;
        }
        if (Time.unscaledTime >= _readyDeadline)
        {
            BroadcastStarted();
        }
    }

    public bool BeginHostLaunch(MatchConfig config)
    {
        if (_manager == null || !_manager.IsHost || _launching ||
            config == null || !config.Mode || !config.Map)
        {
            return false;
        }
        NetMatchStartMessage message = BuildMessage(config, _manager.LocalParticipantId);
        _manager.BroadcastToParticipants(NetMessageId.MatchStart,
            NetProtocol.EncodeMatchStart(message));
        _manager.NotifyMatchLoading();
        BeginLoad(message, config);
        return true;
    }

    public static NetMatchStartMessage BuildMessage(MatchConfig config, string localParticipantId)
    {
        List<NetMatchSlot> slots = new List<NetMatchSlot>();
        for (int i = 0; i < config.Slots.Count; i++)
        {
            MatchSlotConfig source = config.Slots[i];
            slots.Add(new NetMatchSlot(
                source.Slot,
                source.Team,
                source.DisplayName,
                source.ModelId,
                source.ParticipantId,
                source.AvatarId,
                source.IsAI,
                source.IsLocalPlayer,
                (byte)source.Difficulty,
                SerializeLoadout(source.Loadout)));
        }
        return new NetMatchStartMessage(
            config.Mode ? config.Mode.ModeId : string.Empty,
            config.Map ? config.Map.MapId : string.Empty,
            config.Map ? config.Map.SceneName : string.Empty,
            slots);
    }

    public MatchConfig BuildConfig(NetMatchStartMessage message, string localParticipantId)
    {
        if (message == null)
        {
            return null;
        }
        MatchSetupInteraction setup = FindFirstObjectByType<MatchSetupInteraction>();
        ModeDefinitionSO mode = null;
        MapDefinitionSO map = null;
        if (setup)
        {
            setup.TryResolveMode(message.ModeId, out mode);
            setup.TryResolveMap(message.MapId, out map);
        }
        if (!mode)
        {
            return null;
        }
        List<MatchSlotConfig> slots = new List<MatchSlotConfig>();
        string localId = localParticipantId ?? string.Empty;
        for (int i = 0; i < message.Slots.Count; i++)
        {
            NetMatchSlot source = message.Slots[i];
            bool isLocal = !source.IsAI && localId.Length > 0 &&
                string.Equals(source.ParticipantId, localId, StringComparison.Ordinal);
            string avatarId = isLocal ? AccountDataService.Current.AvatarId : source.AvatarId;
            PlayerLoadoutSnapshot loadout = isLocal
                ? PlayerLoadoutProfileService.Instance.CreateSnapshot()
                : DeserializeLoadout(source.LoadoutJson) ??
                  PlayerLoadoutProfile.CreateDefault().CreateSnapshot();
            MatchSlotConfig slot = new MatchSlotConfig(
                source.Slot,
                source.Team,
                source.DisplayName,
                source.IsAI,
                isLocal,
                source.ModelId,
                (AIDifficulty)source.Difficulty,
                source.ParticipantId,
                loadout);
            slot.SetAvatarId(avatarId);
            slots.Add(slot);
        }
        return new MatchConfig(mode, slots, map);
    }

    private static string SerializeLoadout(PlayerLoadoutSnapshot loadout)
    {
        if (loadout == null)
        {
            return string.Empty;
        }
        try
        {
            return JsonUtility.ToJson(loadout);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("开局战备快照序列化失败：" + exception.Message);
            return string.Empty;
        }
    }

    private static PlayerLoadoutSnapshot DeserializeLoadout(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }
        try
        {
            return JsonUtility.FromJson<PlayerLoadoutSnapshot>(json);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("开局战备快照反序列化失败：" + exception.Message);
            return null;
        }
    }

    private void BeginLoad(NetMatchStartMessage message, MatchConfig config = null)
    {
        _pending = message;
        _config = config != null ? config : BuildConfig(message,
            _manager != null ? _manager.LocalParticipantId : string.Empty);
        if (_config == null || !_config.Map)
        {
            WordNote.ShowTransient("对局配置无效，无法进入地图。", 4f);
            ResetLaunch();
            return;
        }
        _launching = true;
        _started = false;
        _startedReceived = false;
        _sceneLoaded = false;
        _ready.Clear();
        _readyDeadline = Time.unscaledTime + ReadyTimeout;
        WordNote.ShowTransient("正在进入地图…", 3f);
        string sceneId = "scene." + _config.Map.SceneName.ToLowerInvariant();
        if (!SceneTransitionService.LoadScene(sceneId, HandleSceneLoaded))
        {
            WordNote.ShowTransient("地图加载失败。", 4f);
            ResetLaunch();
        }
    }

    private void HandleSceneLoaded(Scene scene)
    {
        _sceneLoaded = true;
        StartCoroutine(WaitForLocalPlayer());
    }

    private IEnumerator WaitForLocalPlayer()
    {
        yield return null;
        float deadline = Time.realtimeSinceStartup + LocalPlayerWaitTimeout;
        while (!LocalPlayerLocator.TryGet(out _) &&
            Time.realtimeSinceStartup < deadline)
        {
            yield return null;
        }
        if (_manager == null || !_launching)
        {
            yield break;
        }
        if (_manager.IsHost)
        {
            _ready.Add(_manager.LocalParticipantId);
            TryBroadcastStarted();
        }
        else
        {
            _manager.SendToHost(NetMessageId.MatchSceneReady, Array.Empty<byte>());
            if (_startedReceived)
            {
                StartLocalMatch();
            }
        }
    }

    private void TryBroadcastStarted()
    {
        if (!_launching || _started || _manager == null || !_manager.IsHost || !_sceneLoaded)
        {
            return;
        }
        if (_ready.Count < _manager.Roster.Count)
        {
            return;
        }
        BroadcastStarted();
    }

    private void BroadcastStarted()
    {
        if (_started || _manager == null)
        {
            return;
        }
        _started = true;
        _manager.BroadcastToParticipants(NetMessageId.MatchStarted, Array.Empty<byte>());
        StartLocalMatch();
    }

    private void StartLocalMatch()
    {
        if (_config == null || _manager == null)
        {
            return;
        }
        if (_manager.IsHost)
        {
            MatchManager.Instance.StartMatch(_config);
        }
        else
        {
            MatchManager.Instance.StartNetworkMirror(_config);
        }
        _manager.NotifyMatchStarted();
    }

    private void HandleClientPacketReceived(NetPacket packet)
    {
        if (packet == null)
        {
            return;
        }
        if (packet.Type == NetMessageId.MatchStart && !_launching)
        {
            if (!NetProtocol.TryDecodeMatchStart(packet.Payload, 0,
                packet.Payload.Length, out NetMatchStartMessage message))
            {
                return;
            }
            if (_manager != null)
            {
                _manager.NotifyMatchLoading();
            }
            BeginLoad(message);
            return;
        }
        if (packet.Type == NetMessageId.MatchStarted)
        {
            _startedReceived = true;
            if (_sceneLoaded)
            {
                StartLocalMatch();
            }
        }
    }

    private void HandleHostPacketReceived(NetworkParticipant participant, NetPacket packet)
    {
        if (participant == null || packet == null ||
            packet.Type != NetMessageId.MatchSceneReady || !_launching)
        {
            return;
        }
        _ready.Add(participant.ParticipantId);
        TryBroadcastStarted();
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current == NetworkState.Offline || current == NetworkState.Disconnected)
        {
            ResetLaunch();
        }
    }

    private void ResetLaunch()
    {
        _launching = false;
        _started = false;
        _startedReceived = false;
        _sceneLoaded = false;
        _pending = null;
        _config = null;
        _ready.Clear();
    }
}

public sealed class NetworkMirrorRules : IModeRules
{
    public float RemainingTime { get { return 0f; } }
    public bool HasTimeLimit { get { return false; } }

    public void OnMatchStart()
    {
    }

    public void OnRoundStart()
    {
    }

    public void OnRoundEnd(bool attackerWin)
    {
    }

    public bool IsRoundFinished(out int winningTeam)
    {
        winningTeam = -1;
        return false;
    }

    public void Tick(float deltaTime)
    {
    }
}
