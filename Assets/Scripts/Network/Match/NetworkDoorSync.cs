using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class NetworkDoorSync : MonoBehaviour
{
    private const float HeartbeatInterval = 1f;
    private const float RotatingInterval = 0.05f;
    private const float MaximumRequestDistance = 10f;

    private readonly List<DoorRotationInteraction> _doors = new List<DoorRotationInteraction>();
    private readonly Dictionary<DoorRotationInteraction, string> _doorPaths =
        new Dictionary<DoorRotationInteraction, string>();
    private readonly Dictionary<string, DoorRotationInteraction> _lookup =
        new Dictionary<string, DoorRotationInteraction>(StringComparer.Ordinal);
    private NetworkMgr _manager;
    private bool _doorsDirty = true;
    private int _sceneHandle = -1;
    private float _nextHeartbeat;
    private float _nextRotatingBroadcast;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager == null)
        {
            return;
        }
        _manager.HostPacketReceived += HandleHostPacket;
        _manager.ClientPacketReceived += HandleClientPacket;
        _manager.StateChanged += HandleStateChanged;
        DoorRotationInteraction.StateChanged += HandleDoorStateChanged;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        SceneManager.sceneUnloaded += HandleSceneUnloaded;
        _doorsDirty = true;
    }

    private void OnDisable()
    {
        SceneManager.sceneUnloaded -= HandleSceneUnloaded;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        DoorRotationInteraction.StateChanged -= HandleDoorStateChanged;
        if (_manager != null)
        {
            _manager.HostPacketReceived -= HandleHostPacket;
            _manager.ClientPacketReceived -= HandleClientPacket;
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
        _doors.Clear();
        _doorPaths.Clear();
        _lookup.Clear();
        _doorsDirty = true;
        _sceneHandle = -1;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _doorsDirty = true;
    }

    private void HandleSceneUnloaded(Scene scene)
    {
        _doorsDirty = true;
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        _nextHeartbeat = 0f;
        _nextRotatingBroadcast = 0f;
        _doorsDirty = true;
    }

    private void Update()
    {
        if (_manager == null || !_manager.IsHost ||
            !IsDoorSyncState(_manager))
        {
            return;
        }
        if (Time.unscaledTime >= _nextHeartbeat)
        {
            _nextHeartbeat = Time.unscaledTime + HeartbeatInterval;
            BroadcastDoors(false);
            return;
        }
        if (Time.unscaledTime >= _nextRotatingBroadcast)
        {
            _nextRotatingBroadcast = Time.unscaledTime + RotatingInterval;
            if (HasRotatingDoor())
            {
                BroadcastDoors(true);
            }
        }
    }

    public static bool TryRequestDoor(DoorRotationInteraction door, GameObject interactor)
    {
        if (!door || GameplaySimulation.IsReplay(door))
        {
            return false;
        }
        NetworkMgr manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (manager == null || !IsDoorSyncState(manager))
        {
            return false;
        }
        if (manager.IsHost)
        {
            PlayerControlAuthorityCtrl authority = null;
            if (interactor)
            {
                interactor.TryGetComponent(out authority);
            }
            return authority && authority.Authority == PlayerControlAuthority.RemotePlayer;
        }
        if (!manager.IsClient)
        {
            return false;
        }
        PlayerControlAuthorityCtrl localAuthority = null;
        if (interactor)
        {
            interactor.TryGetComponent(out localAuthority);
        }
        if (localAuthority && !localAuthority.IsLocallyControlled)
        {
            return true;
        }
        string path = MatchReplayWorldPath.Create(door.transform);
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }
        manager.SendToHost(NetMessageId.DoorRequest,
            NetProtocol.EncodeDoorRequest(path));
        return true;
    }

    private void HandleDoorStateChanged(DoorRotationInteraction door)
    {
        if (_manager == null || !_manager.IsHost ||
            !IsDoorSyncState(_manager) || !door)
        {
            return;
        }
        BroadcastDoors(false);
    }

    private bool HasRotatingDoor()
    {
        EnsureDoors();
        for (int i = 0; i < _doors.Count; i++)
        {
            DoorRotationInteraction door = _doors[i];
            if (door && door.IsRotating)
            {
                return true;
            }
        }
        return false;
    }

    private void BroadcastDoors(bool rotatingOnly)
    {
        EnsureDoors();
        List<NetDoorState> states = new List<NetDoorState>(_doors.Count);
        for (int i = 0; i < _doors.Count; i++)
        {
            DoorRotationInteraction door = _doors[i];
            if (!door || (rotatingOnly && !door.IsRotating))
            {
                continue;
            }
            if (!_doorPaths.TryGetValue(door, out string path) ||
                string.IsNullOrEmpty(path))
            {
                continue;
            }
            DoorSimulationState state = door.CaptureSimulationState();
            states.Add(new NetDoorState(path, state.IsOpen,
                state.StartRotation, state.RotationProgress));
        }
        if (states.Count == 0)
        {
            return;
        }
        _manager.BroadcastToParticipants(NetMessageId.DoorState,
            NetProtocol.EncodeDoorState(new NetDoorStateMessage(states.ToArray())));
    }

    private void HandleHostPacket(NetworkParticipant participant, NetPacket packet)
    {
        if (participant == null || packet == null || _manager == null ||
            !_manager.IsHost || packet.Type != NetMessageId.DoorRequest ||
            !IsDoorSyncState(_manager))
        {
            return;
        }
        if (!NetProtocol.TryDecodeDoorRequest(packet.Payload, 0,
                packet.Payload.Length, out string path))
        {
            return;
        }
        DoorRotationInteraction door = ResolveDoor(path);
        if (!door || !CanParticipantUseDoor(participant.ParticipantId, door))
        {
            return;
        }
        door.Interact(null);
    }

    private void HandleClientPacket(NetPacket packet)
    {
        if (packet == null || _manager == null || !_manager.IsClient ||
            packet.Type != NetMessageId.DoorState)
        {
            return;
        }
        if (!NetProtocol.TryDecodeDoorState(packet.Payload, 0,
                packet.Payload.Length, out NetDoorStateMessage message))
        {
            return;
        }
        ApplyDoorStates(message);
    }

    private void ApplyDoorStates(NetDoorStateMessage message)
    {
        if (message == null || message.States == null)
        {
            return;
        }
        EnsureDoors();
        for (int i = 0; i < message.States.Length; i++)
        {
            NetDoorState state = message.States[i];
            if (state == null ||
                !_lookup.TryGetValue(state.Path, out DoorRotationInteraction door) ||
                !door)
            {
                continue;
            }
            door.ApplyNetworkState(state.IsOpen, state.StartRotation,
                state.RotationProgress);
        }
    }

    private DoorRotationInteraction ResolveDoor(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }
        EnsureDoors();
        return _lookup.TryGetValue(path, out DoorRotationInteraction door)
            ? door
            : null;
    }

    private bool CanParticipantUseDoor(string participantId,
        DoorRotationInteraction door)
    {
        if (string.IsNullOrEmpty(participantId) || !door)
        {
            return false;
        }
        float maximumSqrDistance = MaximumRequestDistance * MaximumRequestDistance;
        MatchManager match = MatchManager.Instance;
        if (match)
        {
            IReadOnlyList<MatchParticipant> roster = match.Roster;
            for (int i = 0; i < roster.Count; i++)
            {
                MatchParticipant participant = roster[i];
                if (participant == null || !participant.Info ||
                    !string.Equals(participant.ParticipantId, participantId,
                        StringComparison.Ordinal))
                {
                    continue;
                }
                if (participant.Health && participant.Health.IsDead)
                {
                    return false;
                }
                return (participant.Info.transform.position -
                    door.transform.position).sqrMagnitude <= maximumSqrDistance;
            }
        }
        RoomPlayerIdentity[] identities = FindObjectsByType<RoomPlayerIdentity>(
            FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < identities.Length; i++)
        {
            RoomPlayerIdentity identity = identities[i];
            if (!identity || !string.Equals(identity.ParticipantId, participantId,
                    StringComparison.Ordinal))
            {
                continue;
            }
            if (identity.TryGetComponent(out CharacterHealth health) && health.IsDead)
            {
                return false;
            }
            return (identity.transform.position -
                door.transform.position).sqrMagnitude <= maximumSqrDistance;
        }
        return true;
    }

    private static bool IsDoorSyncState(NetworkMgr manager)
    {
        if (manager == null)
        {
            return false;
        }
        return manager.State == NetworkState.InMatch || manager.IsInRoomLobby;
    }

    private void EnsureDoors()
    {
        int sceneHandle = SceneManager.GetActiveScene().handle;
        if (!_doorsDirty && _sceneHandle == sceneHandle && AllDoorsAlive())
        {
            return;
        }
        RefreshDoors(sceneHandle);
    }

    private bool AllDoorsAlive()
    {
        for (int i = 0; i < _doors.Count; i++)
        {
            if (!_doors[i])
            {
                return false;
            }
        }
        return true;
    }

    private void RefreshDoors(int sceneHandle)
    {
        _doorsDirty = false;
        _sceneHandle = sceneHandle;
        _doors.Clear();
        _doorPaths.Clear();
        _lookup.Clear();
        DoorRotationInteraction[] doors = FindObjectsByType<DoorRotationInteraction>(
            FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < doors.Length; i++)
        {
            DoorRotationInteraction door = doors[i];
            if (!door)
            {
                continue;
            }
            _doors.Add(door);
            string path = MatchReplayWorldPath.Create(door.transform);
            _doorPaths[door] = path;
            if (!string.IsNullOrEmpty(path))
            {
                _lookup[path] = door;
            }
        }
    }
}
