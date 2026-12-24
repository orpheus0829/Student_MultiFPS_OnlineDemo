using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkPossessionAuthority : MonoBehaviour
{
    private const float CheckInterval = 0.25f;

    private readonly Dictionary<string, int> _leases = new Dictionary<string, int>();
    private NetworkMgr _manager;
    private NetworkInputFeeder _feeder;
    private float _nextCheck;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        _feeder = GetComponent<NetworkInputFeeder>();
        if (_manager == null)
        {
            return;
        }
        _manager.HostPacketReceived += HandleHostPacket;
        _manager.ClientPacketReceived += HandleClientPacket;
        _manager.StateChanged += HandleStateChanged;
    }

    private void OnDisable()
    {
        if (_manager != null)
        {
            _manager.HostPacketReceived -= HandleHostPacket;
            _manager.ClientPacketReceived -= HandleClientPacket;
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
        _leases.Clear();
    }

    private void Update()
    {
        if (_manager == null || !_manager.IsHost ||
            _manager.State != NetworkState.InMatch ||
            Time.unscaledTime < _nextCheck)
        {
            return;
        }
        _nextCheck = Time.unscaledTime + CheckInterval;
        MatchManager match = MatchManager.Instance;
        if (!match)
        {
            return;
        }
        List<string> expired = new List<string>();
        foreach (KeyValuePair<string, int> entry in _leases)
        {
            MatchParticipant target = match.GetParticipantBySlot(entry.Value);
            if (target == null || !target.IsAI || !target.IsAlive || !target.Info)
            {
                expired.Add(entry.Key);
            }
        }
        for (int i = 0; i < expired.Count; i++)
        {
            Release(expired[i]);
        }
    }

    public bool TryGetLeaseSlot(string participantId, out int slot)
    {
        return _leases.TryGetValue(participantId, out slot);
    }

    public bool TryGetRoutedActor(string participantId, out GameObject actor)
    {
        actor = null;
        if (!_leases.TryGetValue(participantId, out int slot))
        {
            return false;
        }
        MatchManager match = MatchManager.Instance;
        MatchParticipant target = match ? match.GetParticipantBySlot(slot) : null;
        if (target == null || !target.Info)
        {
            return false;
        }
        actor = target.Info.gameObject;
        return true;
    }

    private void HandleHostPacket(NetworkParticipant participant, NetPacket packet)
    {
        if (participant == null || packet == null ||
            packet.Type != NetMessageId.PossessRequest || _manager == null ||
            !_manager.IsHost || _manager.State != NetworkState.InMatch)
        {
            return;
        }
        if (!NetProtocol.TryDecodePossessRequest(packet.Payload, 0,
            packet.Payload.Length, out byte slot))
        {
            return;
        }
        MatchManager match = MatchManager.Instance;
        MatchParticipant target = match ? match.GetParticipantBySlot(slot) : null;
        string id = participant.ParticipantId;
        bool valid = target != null && target.IsAI && target.IsAlive &&
            target.Info && !_leases.ContainsKey(id) && !_leases.ContainsValue(slot);
        if (!valid)
        {
            _manager.SendToParticipant(participant, NetMessageId.PossessionResult,
                NetProtocol.EncodePossessionResult(false, slot));
            return;
        }
        AIPlayerCtrl ai = target.Info.GetComponent<AIPlayerCtrl>();
        if (ai)
        {
            ai.enabled = false;
        }
        _leases[id] = slot;
        _manager.SendToParticipant(participant, NetMessageId.PossessionResult,
            NetProtocol.EncodePossessionResult(true, slot));
    }

    private void HandleClientPacket(NetPacket packet)
    {
        if (packet == null || _manager == null || !_manager.IsClient)
        {
            return;
        }
        LocalPlayerSpectatorCtrl spectator =
            FindFirstObjectByType<LocalPlayerSpectatorCtrl>();
        if (packet.Type == NetMessageId.PossessionResult)
        {
            if (!NetProtocol.TryDecodePossessionResult(packet.Payload, 0,
                packet.Payload.Length, out bool ok, out byte slot))
            {
                return;
            }
            if (spectator)
            {
                spectator.ApplyNetworkPossessionResult(ok, slot);
            }
            if (_feeder)
            {
                _feeder.SetPossessedSlot(ok ? slot : -1);
            }
            return;
        }
        if (packet.Type == NetMessageId.PossessionEnd)
        {
            if (spectator)
            {
                spectator.ApplyNetworkPossessionEnd();
            }
            if (_feeder)
            {
                _feeder.SetPossessedSlot(-1);
            }
        }
    }

    private void Release(string participantId)
    {
        if (!_leases.TryGetValue(participantId, out int slot))
        {
            return;
        }
        _leases.Remove(participantId);
        MatchManager match = MatchManager.Instance;
        MatchParticipant target = match ? match.GetParticipantBySlot(slot) : null;
        if (target != null && target.Info)
        {
            AIPlayerCtrl ai = target.Info.GetComponent<AIPlayerCtrl>();
            if (ai)
            {
                ai.enabled = true;
            }
        }
        if (_manager != null)
        {
            _manager.SendToParticipantId(participantId, NetMessageId.PossessionEnd,
                NetProtocol.EncodePossessRequest((byte)slot));
        }
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.InMatch)
        {
            _leases.Clear();
            if (_feeder)
            {
                _feeder.SetPossessedSlot(-1);
            }
        }
    }
}
