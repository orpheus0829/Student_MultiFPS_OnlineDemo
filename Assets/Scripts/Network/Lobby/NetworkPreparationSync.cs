using System;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class NetworkPreparationSync : MonoBehaviour
{
    private const float BroadcastInterval = 0.1f;
    private const string LobbySceneName = "Lobby";

    private NetworkMgr _manager;
    private MatchPreparationCtrl _zone;
    private MatchPreparationCtrl _veilZone;
    private float _nextBroadcast;
    private bool _lastActive;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        _manager.ClientPacketReceived += HandleClientPacketReceived;
        _manager.StateChanged += HandleStateChanged;
    }

    private void OnDisable()
    {
        ReleaseZone();
        if (_manager == null)
        {
            return;
        }
        _manager.ClientPacketReceived -= HandleClientPacketReceived;
        _manager.StateChanged -= HandleStateChanged;
        _manager = null;
    }

    private void Update()
    {
        if (_manager == null || !_manager.IsHost)
        {
            return;
        }
        if (!_manager.IsInRoomLobby ||
            SceneManager.GetActiveScene().name != LobbySceneName)
        {
            _manager.SetPreparationActive(false);
            ReleaseZone();
            return;
        }
        if (!_zone)
        {
            _zone = FindFirstObjectByType<MatchPreparationCtrl>();
        }
        if (!_zone)
        {
            _manager.SetPreparationActive(false);
            return;
        }
        _manager.SetPreparationActive(_zone.IsPreparing);
        if (_zone.LaunchOnComplete)
        {
            _zone.LaunchOnComplete = false;
            _zone.Completed += HandleZoneCompleted;
            _zone.NetworkLaunchRequested += HandleNetworkLaunchRequested;
        }
        if (_lastActive && !_zone.IsPreparing)
        {
            BroadcastState(false, 0f, 0, 0, false, string.Empty);
            _lastActive = false;
        }
        if (Time.unscaledTime < _nextBroadcast)
        {
            return;
        }
        _nextBroadcast = Time.unscaledTime + BroadcastInterval;
        if (!_zone.IsPreparing)
        {
            return;
        }
        _lastActive = true;
        BroadcastState(true, _zone.RemainingSeconds,
            (byte)Math.Min(_zone.InsideCount, byte.MaxValue),
            (byte)Math.Min(_zone.RequiredHumanCount, byte.MaxValue),
            _zone.HasMajority, _zone.DestinationName);
    }

    private void BroadcastState(bool active, float remaining, byte inside,
        byte total, bool majority, string destination)
    {
        if (_manager == null)
        {
            return;
        }
        NetPreparationStateMessage message = new NetPreparationStateMessage(
            active, remaining, inside, total, majority, destination);
        _manager.BroadcastToParticipants(NetMessageId.PreparationState,
            NetProtocol.EncodePreparationState(message));
    }

    private void HandleZoneCompleted()
    {
        _lastActive = false;
        BroadcastState(false, 0f, 0, 0, false, string.Empty);
    }

    private void HandleNetworkLaunchRequested(MatchConfig config)
    {
        NetworkMatchLauncher launcher = GetComponent<NetworkMatchLauncher>();
        if (launcher)
        {
            launcher.BeginHostLaunch(config);
        }
    }

    private void ReleaseZone()
    {
        _lastActive = false;
        if (_manager) _manager.SetPreparationActive(false);
        if (!_zone)
        {
            return;
        }
        _zone.Completed -= HandleZoneCompleted;
        _zone.NetworkLaunchRequested -= HandleNetworkLaunchRequested;
        _zone.LaunchOnComplete = true;
        _zone = null;
    }

    private void HandleClientPacketReceived(NetPacket packet)
    {
        if (packet == null)
        {
            return;
        }
        if (packet.Type == NetMessageId.PreparationState)
        {
            if (NetProtocol.TryDecodePreparationState(packet.Payload, 0,
                packet.Payload.Length, out NetPreparationStateMessage message))
            {
                ApplyHud(message);
            }
            return;
        }
        if (packet.Type == NetMessageId.MatchStart)
        {
            ApplyHud(new NetPreparationStateMessage(false, 0f, 0, 0, false, string.Empty));
        }
    }

    private void ApplyHud(NetPreparationStateMessage message)
    {
        if (_manager) _manager.SetPreparationActive(message.Active);
        ApplyZoneVeil(message.Active);
        MatchPreparationHud hud = FindFirstObjectByType<MatchPreparationHud>(
            FindObjectsInactive.Include);
        if (!hud)
        {
            return;
        }
        if (hud.gameObject.activeSelf != message.Active)
        {
            hud.gameObject.SetActive(message.Active);
        }
        if (!message.Active)
        {
            return;
        }
        hud.SetDestination(message.Destination);
        hud.SetOccupancy(message.Inside, message.Total);
        hud.SetCountdown(message.Remaining, message.Majority);
    }

    private void ApplyZoneVeil(bool visible)
    {
        if (_manager == null || _manager.IsHost)
        {
            return;
        }
        if (!_veilZone)
        {
            _veilZone = FindFirstObjectByType<MatchPreparationCtrl>(
                FindObjectsInactive.Include);
        }
        if (_veilZone)
        {
            _veilZone.ApplyNetworkVeil(visible);
        }
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current == NetworkState.Offline || current == NetworkState.Disconnected)
        {
            ReleaseZone();
            ApplyHud(new NetPreparationStateMessage(false, 0f, 0, 0, false, string.Empty));
        }
    }
}
