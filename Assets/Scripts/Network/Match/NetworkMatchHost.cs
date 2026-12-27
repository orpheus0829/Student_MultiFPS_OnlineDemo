using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkMatchHost : MonoBehaviour
{
    private const int MaxTrackedTeams = 16;
    private const float MaxHealthValue = 65535f;
    private const float FullSnapshotInterval = 1f;

    private NetworkMgr _manager;
    private NetEntityRegistry _registry;
    private NetworkPossessionAuthority _possession;
    private readonly Dictionary<string, uint> _inputSequences =
        new Dictionary<string, uint>();
    private readonly Dictionary<byte, NetEntitySnapshot> _lastEntities =
        new Dictionary<byte, NetEntitySnapshot>();
    private uint _sequence;
    private float _nextSnapshot;
    private float _lastFullSnapshot = -1f;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        _registry = GetComponent<NetEntityRegistry>();
        if (_manager == null)
        {
            return;
        }
        _manager.HostUdpPacketReceived += HandleHostUdpPacket;
        _manager.StateChanged += HandleStateChanged;
    }

    private void OnDisable()
    {
        if (_manager == null)
        {
            return;
        }
        _manager.HostUdpPacketReceived -= HandleHostUdpPacket;
        _manager.StateChanged -= HandleStateChanged;
        _manager = null;
    }

    private void Update()
    {
        if (_manager == null || !_manager.IsHost || _manager.State != NetworkState.InMatch)
        {
            return;
        }
        if (Time.unscaledTime < _nextSnapshot)
        {
            return;
        }
        _nextSnapshot = Time.unscaledTime + NetConstants.SnapshotInterval;
        MatchManager match = MatchManager.Instance;
        if (!match || match.IsNetworkMirror || match.Config == null)
        {
            return;
        }
        _sequence++;
        NetSnapshotMessage snapshot = BuildOutgoing(match);
        _manager.BroadcastUdp(NetMessageId.Snapshot,
            NetProtocol.EncodeSnapshot(snapshot));
    }

    private NetSnapshotMessage BuildOutgoing(MatchManager match)
    {
        NetSnapshotMessage full = BuildSnapshot(match, _sequence, _registry);
        bool forceFull = Time.unscaledTime - _lastFullSnapshot >=
            FullSnapshotInterval;
        if (forceFull)
        {
            _lastFullSnapshot = Time.unscaledTime;
        }
        List<NetEntitySnapshot> delta = new List<NetEntitySnapshot>();
        for (int i = 0; i < full.Entities.Count; i++)
        {
            NetEntitySnapshot entity = full.Entities[i];
            bool changed = forceFull ||
                !_lastEntities.TryGetValue(entity.Slot,
                    out NetEntitySnapshot previous) ||
                HasChanged(previous, entity);
            _lastEntities[entity.Slot] = entity;
            if (changed)
            {
                delta.Add(entity);
            }
        }
        return new NetSnapshotMessage(_sequence, full.State, full.RoundIndex,
            full.RoundTimeRemaining, full.Teams, delta, forceFull,
            full.PreparationProgress);
    }

    private static bool HasChanged(NetEntitySnapshot previous, NetEntitySnapshot current)
    {
        return (previous.Position - current.Position).sqrMagnitude > 0.0001f ||
            previous.Yaw != current.Yaw ||
            previous.Health != current.Health ||
            previous.Flags != current.Flags ||
            previous.Kills != current.Kills ||
            previous.Deaths != current.Deaths ||
            previous.Assists != current.Assists ||
            previous.Score != current.Score ||
            PoseChanged(previous.Pose, current.Pose);
    }

    private static bool PoseChanged(NetLobbyPoseState previous, NetLobbyPoseState current)
    {
        return previous.Grounded != current.Grounded ||
            previous.Crouching != current.Crouching ||
            previous.Sliding != current.Sliding ||
            previous.Vaulting != current.Vaulting ||
            Mathf.Abs(previous.VerticalSpeed - current.VerticalSpeed) > 0.25f ||
            Mathf.Abs(previous.AimPitch - current.AimPitch) > 0.5f ||
            Mathf.Abs(previous.AimProgress - current.AimProgress) > 0.02f;
    }

    private static NetLobbyPoseState BuildPose(GameObject actor)
    {
        if (!actor)
        {
            return NetLobbyPoseState.Default;
        }
        PlayerMoveCtrl move = actor.GetComponentInChildren<PlayerMoveCtrl>(true);
        if (!move)
        {
            return NetLobbyPoseState.Default;
        }
        float aimPitch = 0f;
        FirstPersonCameraCtrl camera = actor.GetComponentInChildren<FirstPersonCameraCtrl>(true);
        if (camera)
        {
            aimPitch = -camera.GetAimAngles().y;
        }
        float aimProgress = 0f;
        PlayerAimCtrl aim = actor.GetComponentInChildren<PlayerAimCtrl>(true);
        if (aim)
        {
            aimProgress = aim.AimProgress;
        }
        return new NetLobbyPoseState(
            move.IsGrounded,
            move.WorldVelocity.y,
            aimPitch,
            aimProgress,
            move.IsCrouching,
            move.IsSliding,
            move.IsVaulting);
    }

    public static NetSnapshotMessage BuildSnapshot(
        MatchManager match,
        uint sequence,
        NetEntityRegistry registry = null)
    {
        if (match == null)
        {
            return null;
        }
        List<NetTeamSnapshot> teams = new List<NetTeamSnapshot>();
        HashSet<int> seenTeams = new HashSet<int>();
        IReadOnlyList<MatchParticipant> roster = match.Roster;
        for (int i = 0; i < roster.Count && teams.Count < MaxTrackedTeams; i++)
        {
            MatchParticipant participant = roster[i];
            if (participant == null || !seenTeams.Add(participant.Team))
            {
                continue;
            }
            teams.Add(new NetTeamSnapshot((byte)participant.Team,
                match.GetTeamScore(participant.Team),
                match.GetTeamRoundWins(participant.Team)));
        }
        List<NetEntitySnapshot> entities = new List<NetEntitySnapshot>();
        for (int i = 0; i < roster.Count && entities.Count < byte.MaxValue; i++)
        {
            MatchParticipant participant = roster[i];
            if (participant == null)
            {
                continue;
            }
            GameObject actor = ResolveActor(participant, registry);
            Vector3 position = actor ? actor.transform.position : Vector3.zero;
            float yaw = actor ? actor.transform.eulerAngles.y : 0f;
            ushort health = participant.Health
                ? (ushort)Mathf.Clamp(Mathf.RoundToInt(participant.Health.CurrentHealth),
                    0f, MaxHealthValue)
                : (ushort)0;
            bool alive = participant.IsAlive &&
                (!participant.Health || !participant.Health.IsDead);
            byte flags = (byte)(alive ? 1 : 0);
            NetLobbyPoseState pose = BuildPose(actor);
            entities.Add(new NetEntitySnapshot((byte)participant.Slot,
                position, NetProtocol.QuantizeYaw(yaw), health, flags,
                participant.Kills, participant.Deaths, participant.Assists,
                participant.Score, pose));
        }
        return new NetSnapshotMessage(sequence, (byte)match.State,
            (byte)Math.Min(match.RoundIndex, byte.MaxValue),
            match.RoundTimeRemaining, teams, entities, true,
            match.PreparationProgress);
    }

    private static GameObject ResolveActor(MatchParticipant participant, NetEntityRegistry registry)
    {
        if (participant.Info)
        {
            return participant.Info.gameObject;
        }
        GameObject actor;
        if (registry != null && registry.TryGet(participant.Slot, out actor))
        {
            return actor;
        }
        return null;
    }

    private void HandleHostUdpPacket(NetworkParticipant participant, NetUdpPacket packet)
    {
        if (participant == null || packet.Type != NetMessageId.InputState)
        {
            return;
        }
        if (_manager == null || _manager.State != NetworkState.InMatch)
        {
            return;
        }
        if (!NetProtocol.TryDecodeInputBatch(packet.Payload, 0,
            packet.Payload.Length, out NetInputBatchMessage batch))
        {
            return;
        }
        MatchManager match = MatchManager.Instance;
        if (!match || match.IsNetworkMirror)
        {
            return;
        }
        MatchParticipant owner = FindParticipant(match, participant.ParticipantId);
        if (owner == null)
        {
            return;
        }
        if (_possession == null)
        {
            _possession = GetComponent<NetworkPossessionAuthority>();
        }
        GameObject actor = null;
        bool leased = _possession != null &&
            _possession.TryGetLeaseSlot(participant.ParticipantId, out int leasedSlot) &&
            leasedSlot == batch.Slot &&
            _possession.TryGetRoutedActor(participant.ParticipantId, out actor);
        if (!leased && owner.Slot != batch.Slot)
        {
            return;
        }
        if (!leased && (_registry == null ||
            !_registry.TryGet(owner.Slot, out actor)))
        {
            return;
        }
        if (!actor)
        {
            return;
        }
        PlayerOperationRouter router = PlayerOperationRouter.GetOrAdd(actor);
        if (router == null)
        {
            return;
        }
        if (!_inputSequences.TryGetValue(participant.ParticipantId,
            out uint applied))
        {
            applied = 0;
        }
        uint commandSequence = batch.BaseSequence;
        for (int i = 0; i < batch.Commands.Count; i++)
        {
            NetInputCommand command = batch.Commands[i];
            bool fresh = commandSequence > applied;
            if (fresh)
            {
                applied = commandSequence;
            }
            commandSequence++;
            if (!fresh || !IsAllowedAction(command.Action))
            {
                continue;
            }
            if (command.Action == (byte)GJInputAction.Look)
            {
                router.SubmitAimAngles(command.Value);
                continue;
            }
            router.SubmitInput(new PlayerInputCommand(
                (GJInputAction)command.Action,
                (PlayerInputPhase)command.Phase,
                command.Value));
        }
        _inputSequences[participant.ParticipantId] = applied;
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (previous != current)
        {
            _inputSequences.Clear();
            _lastEntities.Clear();
            _lastFullSnapshot = -1f;
        }
    }

    private static MatchParticipant FindParticipant(MatchManager match, string participantId)
    {
        if (string.IsNullOrEmpty(participantId))
        {
            return null;
        }
        IReadOnlyList<MatchParticipant> roster = match.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            MatchParticipant participant = roster[i];
            if (participant != null &&
                string.Equals(participant.ParticipantId, participantId, StringComparison.Ordinal))
            {
                return participant;
            }
        }
        return null;
    }

    public static bool IsAllowedAction(byte action)
    {
        GJInputAction value = (GJInputAction)action;
        switch (value)
        {
            case GJInputAction.Move:
            case GJInputAction.Look:
            case GJInputAction.CycleWeapon:
            case GJInputAction.JumpVault:
            case GJInputAction.Sprint:
            case GJInputAction.Slide:
            case GJInputAction.Fire:
            case GJInputAction.Aim:
            case GJInputAction.Reload:
            case GJInputAction.Inspect:
            case GJInputAction.ToggleView:
            case GJInputAction.Punch:
            case GJInputAction.Interact:
            case GJInputAction.DropWeapon:
            case GJInputAction.ThrowTactical:
            case GJInputAction.ThrowDamage:
                return true;
            default:
                return false;
        }
    }

}
