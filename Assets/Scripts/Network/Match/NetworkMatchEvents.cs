using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkMatchEvents : MonoBehaviour
{
    private NetworkMgr _manager;
    private MatchManager _match;
    private NetworkReplayTransfer _replay;
    private bool _endSent;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        _replay = GetComponent<NetworkReplayTransfer>();
        if (_manager == null)
        {
            return;
        }
        _manager.ClientPacketReceived += HandleClientPacket;
        _manager.StateChanged += HandleStateChanged;
    }

    private void OnDisable()
    {
        if (_manager != null)
        {
            _manager.ClientPacketReceived -= HandleClientPacket;
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
        DetachMatch();
    }

    private void Update()
    {
        if (_manager == null || _manager.Role == NetworkRole.Offline)
        {
            return;
        }
        if (_manager.State == NetworkState.InMatch ||
            _manager.State == NetworkState.PostGame)
        {
            AttachMatch();
        }
    }

    private void AttachMatch()
    {
        MatchManager current = MatchManager.Current;
        if (current == _match)
        {
            return;
        }
        DetachMatch();
        _match = current;
        if (_match == null)
        {
            return;
        }
        _match.MatchFinished += HandleMatchFinished;
        _match.KillAwarded += HandleKillAwarded;
        _match.RoundStateChanged += HandleRoundStateChanged;
        _match.ParticipantStateChanged += HandleParticipantStateChanged;
        CombatDamage.DamageResolved += HandleDamageResolved;
    }

    private void DetachMatch()
    {
        if (_match == null)
        {
            return;
        }
        _match.MatchFinished -= HandleMatchFinished;
        _match.KillAwarded -= HandleKillAwarded;
        _match.RoundStateChanged -= HandleRoundStateChanged;
        _match.ParticipantStateChanged -= HandleParticipantStateChanged;
        CombatDamage.DamageResolved -= HandleDamageResolved;
        _match = null;
    }

    private void HandleMatchFinished(int winningTeam)
    {
        if (_manager == null || !_manager.IsHost || _endSent || _match == null)
        {
            return;
        }
        _endSent = true;
        NetMatchResultMessage result = NetworkMatchResult.Build(_match, winningTeam);
        if (result != null)
        {
            _manager.BroadcastToParticipants(NetMessageId.MatchEnd,
                NetProtocol.EncodeMatchResult(result));
        }
        _manager.NotifyMatchEnded();
        if (_replay)
        {
            _replay.BeginHostTransfer();
        }
    }

    private void HandleKillAwarded(KillAwardedEvent kill)
    {
        if (_manager == null || !_manager.IsHost || kill == null ||
            _manager.State != NetworkState.InMatch)
        {
            return;
        }
        byte killer = kill.Killer != null ? (byte)kill.Killer.Slot : (byte)255;
        byte victim = kill.Victim != null ? (byte)kill.Victim.Slot : (byte)255;
        byte category = kill.WeaponCategory.HasValue
            ? (byte)kill.WeaponCategory.Value : (byte)255;
        NetKillEventMessage message = new NetKillEventMessage(killer, victim,
            kill.WeaponId, kill.WeaponName, kill.WasHeadshot, category,
            kill.RoundIndex);
        _manager.BroadcastToParticipants(NetMessageId.KillEvent,
            NetProtocol.EncodeKillEvent(message));
    }

    private void HandleDamageResolved(DamageResult result)
    {
        if (_manager == null || !_manager.IsHost || _match == null ||
            result == null || !result.WasApplied ||
            _manager.State != NetworkState.InMatch)
        {
            return;
        }
        MatchParticipant instigator = _match.GetParticipant(result.Instigator);
        MatchParticipant target = _match.GetParticipant(result.Victim);
        if (target == null)
        {
            return;
        }
        byte instigatorSlot = instigator != null ? (byte)instigator.Slot : (byte)255;
        NetDamageAppliedMessage message = new NetDamageAppliedMessage(
            instigatorSlot, (byte)target.Slot, (byte)result.BodyPart,
            (byte)result.KillReasons, result.AwardedScore, result.AppliedDamage,
            result.SourceId, result.SourceName, result.SourceIconId, result.WasKill);
        _manager.BroadcastToParticipants(NetMessageId.DamageApplied,
            NetProtocol.EncodeDamageApplied(message));
    }

    private void HandleParticipantStateChanged(MatchParticipantChange change)
    {
        if (_manager == null || !_manager.IsHost || _match == null ||
            change.Kind != MatchParticipantChangeKind.Throwables || change.Throwables == null ||
            _manager.State != NetworkState.InMatch)
        {
            return;
        }
        _manager.BroadcastToParticipants(NetMessageId.ParticipantThrowables,
            NetProtocol.EncodeParticipantThrowables((byte)change.Slot,
                change.Throwables.TacticalCounts, change.Throwables.DamageCounts));
    }

    private void HandleRoundStateChanged(MatchState state)
    {
        if (_manager == null || !_manager.IsHost ||
            _manager.State != NetworkState.InMatch)
        {
            return;
        }
        _manager.BroadcastToParticipants(NetMessageId.RoundState,
            new byte[] { (byte)state });
    }

    private void HandleClientPacket(NetPacket packet)
    {
        if (packet == null || _manager == null || !_manager.IsClient)
        {
            return;
        }
        MatchManager match = MatchManager.Instance;
        if (packet.Type == NetMessageId.MatchEnd)
        {
            if (!NetProtocol.TryDecodeMatchResult(packet.Payload, 0,
                packet.Payload.Length, out NetMatchResultMessage result))
            {
                return;
            }
            if (match)
            {
                match.ApplyNetworkMatchResult(result);
            }
            _manager.NotifyMatchEnded();
            return;
        }
        if (packet.Type == NetMessageId.KillEvent)
        {
            if (match && NetProtocol.TryDecodeKillEvent(packet.Payload, 0,
                packet.Payload.Length, out NetKillEventMessage kill))
            {
                match.ApplyNetworkKill(kill);
            }
            return;
        }
        if (packet.Type == NetMessageId.RoundState &&
            packet.Payload != null && packet.Payload.Length > 0 && match)
        {
            match.ApplyNetworkState(packet.Payload[0]);
            return;
        }
        if (packet.Type == NetMessageId.DamageApplied && match &&
            NetProtocol.TryDecodeDamageApplied(packet.Payload, 0,
                packet.Payload.Length, out NetDamageAppliedMessage damage))
        {
            match.ApplyNetworkDamage(damage);
            return;
        }
        if (packet.Type == NetMessageId.ParticipantThrowables && match &&
            NetProtocol.TryDecodeParticipantThrowables(packet.Payload, 0,
                packet.Payload.Length, out byte throwSlot,
                out int[] tacticalCounts, out int[] damageCounts))
        {
            match.ApplyNetworkThrowables(throwSlot, tacticalCounts, damageCounts);
        }
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current == NetworkState.Offline || current == NetworkState.Disconnected ||
            current == NetworkState.Hosting || current == NetworkState.Lobby)
        {
            _endSent = false;
            DetachMatch();
        }
    }
}
