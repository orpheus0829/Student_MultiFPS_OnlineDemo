using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class NetworkLobbyDamageSync : MonoBehaviour
{
    private const string LobbySceneName = "Lobby";
    private const float ActorHealthBroadcastInterval = 0.1f;

    private readonly List<NetLobbyActorHealthEntry> _actorEntries =
        new List<NetLobbyActorHealthEntry>(8);
    private NetworkMgr _manager;
    private bool _subscribed;
    private float _nextActorHealthBroadcast;

    public event Action<NetLobbyTargetHealth> TargetDamageApplied;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager == null)
        {
            return;
        }
        _manager.HostPacketReceived += HandleHostPacket;
        _manager.ClientPacketReceived += HandleClientPacket;
        CombatDamage.DamageResolved += HandleDamageResolved;
        _subscribed = true;
        _nextActorHealthBroadcast = 0f;
    }

    private void OnDisable()
    {
        if (_subscribed && _manager != null)
        {
            _manager.HostPacketReceived -= HandleHostPacket;
            _manager.ClientPacketReceived -= HandleClientPacket;
            CombatDamage.DamageResolved -= HandleDamageResolved;
            _subscribed = false;
        }
        _manager = null;
        _actorEntries.Clear();
        _nextActorHealthBroadcast = 0f;
    }

    private void Update()
    {
        if (_manager == null || !IsLobbySession(_manager))
        {
            return;
        }
        if (_manager.IsHost)
        {
            if (Time.unscaledTime < _nextActorHealthBroadcast)
            {
                return;
            }
            _nextActorHealthBroadcast = Time.unscaledTime + ActorHealthBroadcastInterval;
            BroadcastActorHealth();
            return;
        }
        if (_manager.IsClient)
        {
            DisableActorRecovery();
        }
    }

    public static bool TryForwardDamage(DamageRequest request)
    {
        if (request == null || !request.Target)
        {
            return false;
        }
        NetworkMgr manager = NetworkMgr.Existing;
        if (manager == null || !manager.IsClient || !IsLobbySession(manager) ||
            GameplaySimulation.IsReplay(request.Target))
        {
            return false;
        }
        int targetIndex = ResolveTargetIndex(request.Target);
        string targetParticipantId = targetIndex < 0
            ? ResolveTargetParticipantId(request.Target) : string.Empty;
        if (targetIndex < 0 && string.IsNullOrEmpty(targetParticipantId))
        {
            return false;
        }
        float damage = Mathf.Max(0f, request.BaseDamage) * Mathf.Max(0f, request.BodyDamageFactor);
        if (damage <= 0f)
        {
            return false;
        }
        NetLobbyDamageRequest message = new NetLobbyDamageRequest(
            targetIndex,
            damage,
            (byte)request.BodyPart,
            request.HitPoint,
            request.HitDirection,
            request.BaseDamage,
            request.BodyDamageFactor,
            request.SourceId,
            request.SourceName,
            request.SourceIconId,
            request.SourceWeaponCategory.HasValue ? (int)request.SourceWeaponCategory.Value : -1,
            (int)request.KillReasons,
            request.RagdollImpulse,
            request.HitDistance,
            request.BaseHitScore,
            request.DamageScorePerHealth,
            request.WeaponScoreFactor,
            request.DistanceScoreFactor,
            request.BodyScoreFactor,
            request.KillBonus,
            request.BypassArmor,
            request.AllowFriendlyFire,
            targetParticipantId);
        manager.SendToHost(NetMessageId.LobbyDamageRequest,
            NetProtocol.EncodeLobbyDamageRequest(message));
        return true;
    }

    private void BroadcastActorHealth()
    {
        IReadOnlyList<RoomPlayerIdentity> identities = RoomPlayerIdentity.Active;
        _actorEntries.Clear();
        for (int i = 0; i < identities.Count; i++)
        {
            RoomPlayerIdentity identity = identities[i];
            if (!identity || string.IsNullOrEmpty(identity.ParticipantId) || !identity.Health)
            {
                continue;
            }
            ushort health = (ushort)Mathf.Clamp(
                Mathf.RoundToInt(identity.Health.CurrentHealth), 0, ushort.MaxValue);
            _actorEntries.Add(new NetLobbyActorHealthEntry(identity.ParticipantId, health));
        }
        if (_actorEntries.Count == 0)
        {
            return;
        }
        _manager.BroadcastToParticipants(NetMessageId.LobbyActorHealth,
            NetProtocol.EncodeLobbyActorHealth(
                new NetLobbyActorHealthMessage(_actorEntries.ToArray())));
    }

    private static void DisableActorRecovery()
    {
        IReadOnlyList<RoomPlayerIdentity> identities = RoomPlayerIdentity.Active;
        for (int i = 0; i < identities.Count; i++)
        {
            RoomPlayerIdentity identity = identities[i];
            if (identity && identity.Health && identity.Health.RecoveryEnabled)
            {
                identity.Health.SetRecoveryEnabled(false);
            }
        }
    }

    private void ApplyActorHealth(NetLobbyActorHealthMessage message)
    {
        if (message == null || message.Entries == null)
        {
            return;
        }
        for (int i = 0; i < message.Entries.Length; i++)
        {
            NetLobbyActorHealthEntry entry = message.Entries[i];
            if (entry == null)
            {
                continue;
            }
            CharacterHealth health = ResolveActorHealth(entry.ParticipantId);
            if (!health)
            {
                continue;
            }
            if (health.RecoveryEnabled)
            {
                health.SetRecoveryEnabled(false);
            }
            ushort current = (ushort)Mathf.Clamp(
                Mathf.RoundToInt(health.CurrentHealth), 0, ushort.MaxValue);
            if (current == entry.Health)
            {
                continue;
            }
            health.ApplyNetworkHealth(entry.Health);
        }
    }

    private void HandleDamageResolved(DamageResult result)
    {
        if (_manager == null || !_manager.IsHost || !IsLobbySession(_manager) ||
            result == null || !result.WasApplied || !result.Target)
        {
            return;
        }
        int targetIndex = ResolveTargetIndex(result.Target);
        string targetParticipantId = targetIndex < 0
            ? ResolveTargetParticipantId(result.Target) : string.Empty;
        if (targetIndex < 0 && string.IsNullOrEmpty(targetParticipantId))
        {
            return;
        }
        ushort health = (ushort)Mathf.Clamp(
            Mathf.RoundToInt(result.Target.CurrentHealth), 0, ushort.MaxValue);
        string instigatorId = ResolveInstigatorParticipantId(result.Instigator);
        _manager.BroadcastToParticipants(NetMessageId.LobbyTargetHealth,
            NetProtocol.EncodeLobbyTargetHealth(new NetLobbyTargetHealth(
                targetIndex, health, instigatorId, result.BodyPart,
                result.KillReasons, result.AppliedDamage, result.AwardedScore,
                result.WasKill, result.SourceId, result.SourceName,
                result.SourceIconId, result.HitPoint, result.HitDirection,
                targetParticipantId)));
    }

    private void HandleHostPacket(NetworkParticipant participant, NetPacket packet)
    {
        if (participant == null || packet == null || packet.Type != NetMessageId.LobbyDamageRequest ||
            _manager == null || !_manager.IsHost || !IsLobbySession(_manager))
        {
            return;
        }
        if (!NetProtocol.TryDecodeLobbyDamageRequest(packet.Payload, 0, packet.Payload.Length,
                out NetLobbyDamageRequest message))
        {
            return;
        }
        CharacterHealth health;
        if (message.TargetIndex >= 0)
        {
            RangeTargetCtrl target = ResolveTarget(message.TargetIndex);
            health = target ? target.GetComponent<CharacterHealth>() : null;
        }
        else
        {
            health = ResolveActorHealth(message.TargetParticipantId);
        }
        if (!health || health.IsDead)
        {
            return;
        }
        DamageRequest request = new DamageRequest(health, message.BaseDamage);
        request.Instigator = ResolveInstigator(participant.ParticipantId);
        request.BodyPart = (BodyPart)message.BodyPart;
        request.BodyDamageFactor = message.BodyDamageFactor;
        request.SourceId = message.SourceId;
        request.SourceName = message.SourceName;
        request.SourceIconId = message.SourceIconId;
        request.SourceWeaponCategory = message.SourceWeaponCategory >= 0
            ? (WeaponCategory?)message.SourceWeaponCategory
            : null;
        request.KillReasons = (DamageKillReason)message.KillReasons;
        request.RagdollImpulse = message.RagdollImpulse;
        request.HitDistance = message.HitDistance;
        request.BaseHitScore = message.BaseHitScore;
        request.DamageScorePerHealth = message.DamageScorePerHealth;
        request.WeaponScoreFactor = message.WeaponScoreFactor;
        request.DistanceScoreFactor = message.DistanceScoreFactor;
        request.BodyScoreFactor = message.BodyScoreFactor;
        request.KillBonus = message.KillBonus;
        request.HitPoint = message.HitPoint;
        request.HitDirection = message.HitDirection;
        request.BypassArmor = message.BypassArmor;
        request.AllowFriendlyFire = message.AllowFriendlyFire;
        if (message.TargetIndex < 0 && health.PreventLethalThrowableDamage &&
            message.SourceWeaponCategory == (int)WeaponCategory.Throwable)
        {
            float factor = Mathf.Max(0f, request.BodyDamageFactor);
            float maximumDamage = Mathf.Max(0f, health.CurrentHealth - 1f);
            if (Mathf.Max(0f, request.BaseDamage) * factor > maximumDamage)
            {
                request.BaseDamage = factor > 0.0001f ? maximumDamage / factor : 0f;
            }
        }
        CombatDamage.Apply(request);
    }

    private void HandleClientPacket(NetPacket packet)
    {
        if (packet == null || _manager == null || !_manager.IsClient ||
            !IsLobbySession(_manager))
        {
            return;
        }
        if (packet.Type == NetMessageId.LobbyActorHealth)
        {
            if (NetProtocol.TryDecodeLobbyActorHealth(packet.Payload, 0,
                    packet.Payload.Length, out NetLobbyActorHealthMessage actorMessage))
            {
                ApplyActorHealth(actorMessage);
            }
            return;
        }
        if (packet.Type != NetMessageId.LobbyTargetHealth)
        {
            return;
        }
        if (!NetProtocol.TryDecodeLobbyTargetHealth(packet.Payload, 0, packet.Payload.Length,
                out NetLobbyTargetHealth message))
        {
            return;
        }
        CharacterHealth health;
        if (message.TargetIndex >= 0)
        {
            RangeTargetCtrl target = ResolveTarget(message.TargetIndex);
            health = target ? target.GetComponent<CharacterHealth>() : null;
        }
        else
        {
            health = ResolveActorHealth(message.TargetParticipantId);
        }
        if (health)
        {
            health.ApplyNetworkHealth(message.Health);
        }
        TargetDamageApplied?.Invoke(message);
    }

    private static bool IsLobbySession(NetworkMgr manager)
    {
        if (manager == null || manager.Role == NetworkRole.Offline)
        {
            return false;
        }
        return manager.IsInRoomLobby && SceneManager.GetActiveScene().name == LobbySceneName;
    }

    private static int ResolveTargetIndex(CharacterHealth health)
    {
        if (!health)
        {
            return -1;
        }
        RangeTargetCtrl target = health.GetComponentInParent<RangeTargetCtrl>();
        if (!target)
        {
            return -1;
        }
        RangeTargetManagerInteraction interaction = FindFirstObjectByType<RangeTargetManagerInteraction>();
        return interaction ? interaction.GetTargetIndex(target) : -1;
    }

    internal static RangeTargetCtrl ResolveTarget(int targetIndex)
    {
        if (targetIndex < 0)
        {
            return null;
        }
        RangeTargetManagerInteraction interaction = FindFirstObjectByType<RangeTargetManagerInteraction>();
        if (!interaction)
        {
            return null;
        }
        IReadOnlyList<RangeTargetCtrl> targets = interaction.GetTargets();
        return targets != null && targetIndex < targets.Count ? targets[targetIndex] : null;
    }

    private static string ResolveTargetParticipantId(CharacterHealth health)
    {
        if (!health)
        {
            return string.Empty;
        }
        RoomPlayerIdentity identity = health.GetComponent<RoomPlayerIdentity>();
        return identity && !string.IsNullOrEmpty(identity.ParticipantId)
            ? identity.ParticipantId : string.Empty;
    }

    private static CharacterHealth ResolveActorHealth(string participantId)
    {
        if (string.IsNullOrEmpty(participantId))
        {
            return null;
        }
        IReadOnlyList<RoomPlayerIdentity> identities = RoomPlayerIdentity.Active;
        for (int i = 0; i < identities.Count; i++)
        {
            RoomPlayerIdentity identity = identities[i];
            if (identity && identity.Health &&
                string.Equals(identity.ParticipantId, participantId, StringComparison.Ordinal))
            {
                return identity.Health;
            }
        }
        return null;
    }

    private static string ResolveInstigatorParticipantId(PlayerInfo instigator)
    {
        if (!instigator)
        {
            return string.Empty;
        }
        IReadOnlyList<RoomPlayerIdentity> identities = RoomPlayerIdentity.Active;
        for (int i = 0; i < identities.Count; i++)
        {
            RoomPlayerIdentity identity = identities[i];
            if (identity && ResolveIdentityPlayer(identity) == instigator)
            {
                return identity.ParticipantId ?? string.Empty;
            }
        }
        return string.Empty;
    }

    private static PlayerInfo ResolveInstigator(string participantId)
    {
        if (string.IsNullOrEmpty(participantId))
        {
            return null;
        }
        IReadOnlyList<RoomPlayerIdentity> identities = RoomPlayerIdentity.Active;
        for (int i = 0; i < identities.Count; i++)
        {
            RoomPlayerIdentity identity = identities[i];
            if (identity && string.Equals(identity.ParticipantId, participantId, StringComparison.Ordinal))
            {
                return ResolveIdentityPlayer(identity);
            }
        }
        return null;
    }

    private static PlayerInfo ResolveIdentityPlayer(RoomPlayerIdentity identity)
    {
        return identity.PlayerInfo ? identity.PlayerInfo : identity.GetComponent<PlayerInfo>();
    }
}
