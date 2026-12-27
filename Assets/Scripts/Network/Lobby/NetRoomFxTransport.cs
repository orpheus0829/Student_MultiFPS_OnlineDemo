using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class NetRoomFxTransport : MonoBehaviour
{
    private const string LobbySceneName = "Lobby";

    private NetworkMgr _manager;
    private bool _subscribed;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager == null)
        {
            return;
        }
        _manager.HostPacketReceived += HandleHostPacket;
        _manager.ClientPacketReceived += HandleClientPacket;
        _subscribed = true;
    }

    private void OnDisable()
    {
        if (_subscribed && _manager != null)
        {
            _manager.HostPacketReceived -= HandleHostPacket;
            _manager.ClientPacketReceived -= HandleClientPacket;
            _subscribed = false;
        }
        _manager = null;
    }

    public static void Publish(
        NetRoomFxKind kind,
        Component actor,
        Vector3 position,
        Vector3 direction,
        string resourceId = "",
        float fuse = 0f,
        int targetIndex = -1,
        float scale = 1f,
        int surface = 0)
    {
        NetworkMgr manager = NetworkMgr.Existing;
        if (manager == null || !IsSessionActive(manager))
        {
            return;
        }
        string participantId = ResolveParticipantId(manager, actor);
        if (string.IsNullOrWhiteSpace(participantId))
        {
            return;
        }
        NetRoomFxMessage message = new NetRoomFxMessage(
            kind, participantId, position, direction, resourceId, fuse, targetIndex, scale, surface);
        Send(message);
    }

    public static void PublishThrowableState(
        string participantId,
        Vector3 position,
        Vector3 velocity,
        Quaternion rotation,
        Vector3 angularVelocity,
        string weaponId,
        float fuse,
        int networkId,
        int state,
        float scale = 1f)
    {
        NetworkMgr manager = NetworkMgr.Existing;
        if (manager == null || !IsSessionActive(manager))
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(participantId))
        {
            return;
        }
        if (scale <= 0.0001f)
        {
            scale = 1f;
        }
        NetRoomFxMessage message = new NetRoomFxMessage(
            NetRoomFxKind.ThrowableState, participantId, position, velocity,
            weaponId, fuse, networkId, scale, state, rotation, angularVelocity);
        Send(message);
    }

    private static void Send(NetRoomFxMessage message)
    {
        NetworkMgr manager = NetworkMgr.Existing;
        if (manager == null)
        {
            return;
        }
        byte[] payload = NetProtocol.EncodeRoomFx(message);
        if (manager.IsHost)
        {
            manager.BroadcastToParticipants(NetMessageId.RoomFx, payload);
        }
        else if (manager.IsClient)
        {
            manager.SendToHost(NetMessageId.RoomFx, payload);
        }
    }

    private static string ResolveParticipantId(NetworkMgr manager, Component actor)
    {
        MatchManager match = MatchManager.Current;
        if (match != null && actor != null)
        {
            Transform root = actor.transform;
            IReadOnlyList<MatchParticipant> roster = match.Roster;
            for (int i = 0; i < roster.Count; i++)
            {
                MatchParticipant participant = roster[i];
                if (participant == null || !participant.Info) continue;
                Transform infoRoot = participant.Info.transform;
                if (root == infoRoot || root.IsChildOf(infoRoot))
                {
                    return participant.ParticipantId;
                }
            }
        }
        return manager.LocalParticipantId;
    }

    private static bool IsSessionActive(NetworkMgr manager)
    {
        if (manager == null || manager.Role == NetworkRole.Offline)
        {
            return false;
        }
        if (manager.State == NetworkState.Hosting || manager.State == NetworkState.Lobby)
        {
            return SceneManager.GetActiveScene().name == LobbySceneName;
        }
        return manager.State == NetworkState.InMatch;
    }

    private void HandleHostPacket(NetworkParticipant participant, NetPacket packet)
    {
        if (packet == null || packet.Type != NetMessageId.RoomFx ||
            _manager == null || !_manager.IsHost || !IsSessionActive(_manager))
        {
            return;
        }
        NetRoomFxMessage message;
        if (!NetProtocol.TryDecodeRoomFx(packet.Payload, 0, packet.Payload.Length, out message))
        {
            return;
        }
        if (!string.Equals(participant.ParticipantId, message.ParticipantId, StringComparison.Ordinal))
        {
            return;
        }
        ApplyRemote(message);
        _manager.BroadcastToParticipants(NetMessageId.RoomFx, packet.Payload);
    }

    private void HandleClientPacket(NetPacket packet)
    {
        if (packet == null || packet.Type != NetMessageId.RoomFx ||
            _manager == null || !_manager.IsClient || !IsSessionActive(_manager))
        {
            return;
        }
        NetRoomFxMessage message;
        if (!NetProtocol.TryDecodeRoomFx(packet.Payload, 0, packet.Payload.Length, out message))
        {
            return;
        }
        bool self = string.Equals(message.ParticipantId,
            _manager.LocalParticipantId, StringComparison.Ordinal);
        if (self)
        {
            if (!IsMirrorMatch(_manager))
            {
                return;
            }
            if (message.Kind == NetRoomFxKind.PunchStart ||
                message.Kind == NetRoomFxKind.PunchEnd)
            {
                return;
            }
        }
        ApplyRemote(message);
    }

    private static bool IsMirrorMatch(NetworkMgr manager)
    {
        if (manager == null || manager.State != NetworkState.InMatch)
        {
            return false;
        }
        MatchManager match = MatchManager.Current;
        return match != null && match.IsNetworkMirror;
    }

    private static void ApplyRemote(NetRoomFxMessage message)
    {
        if (message == null) return;
        switch (message.Kind)
        {
            case NetRoomFxKind.ThrowableState:
                ThrowableEffectBase.ApplyRemoteState(
                    message.ParticipantId, message.Position, message.Direction,
                    message.ResourceId, message.Fuse, message.TargetIndex,
                    message.Surface, message.Rotation, message.AngularVelocity,
                    message.Scale);
                break;
            case NetRoomFxKind.Projectile:
                WeaponProjectileCtrl.ApplyRemoteFlight(
                    message.Position, message.Direction, message.ResourceId,
                    message.Fuse, message.Scale);
                break;
            case NetRoomFxKind.Impact:
                BulletImpactCtrl.ApplyRemoteImpact(
                    message.Position, message.Direction, message.Surface);
                break;
            case NetRoomFxKind.BloodMist:
                BulletImpactCtrl.ApplyRemoteBloodMist(message.Position, message.Direction);
                break;
            case NetRoomFxKind.Melee:
                PlayerMeleeCombatCtrl.ApplyRemoteMeleeEffect(
                    message.Position, message.Direction, message.Scale);
                break;
            case NetRoomFxKind.Explosion:
                BombExplosionEffect.ApplyRemote(message.Position, message.Scale);
                break;
            case NetRoomFxKind.WeaponAction:
            {
                GameObject avatar = ResolveRemoteAvatar(message.ParticipantId);
                WeaponActionCtrl action = avatar ? avatar.GetComponent<WeaponActionCtrl>() : null;
                if (action)
                {
                    action.ApplyRemoteWeaponAction((byte)message.Surface,
                        (WeaponActionType)message.TargetIndex, message.Scale > 0.5f, message.Fuse);
                }
                break;
            }
            case NetRoomFxKind.WeaponChanged:
            {
                GameObject avatar = ResolveRemoteAvatar(message.ParticipantId);
                WeaponActionCtrl action = avatar ? avatar.GetComponent<WeaponActionCtrl>() : null;
                if (action)
                {
                    action.ApplyRemoteWeapon(message.ResourceId);
                }
                break;
            }
            case NetRoomFxKind.PunchStart:
            {
                PlayerAnimationCtrl animation = ResolveRemoteAnimation(message.ParticipantId);
                if (animation)
                {
                    if (!animation.RemoteDriven)
                    {
                        animation.EnterRemoteDrive();
                    }
                    animation.ApplyRemotePunch(true);
                }
                break;
            }
            case NetRoomFxKind.PunchEnd:
            {
                PlayerAnimationCtrl animation = ResolveRemoteAnimation(message.ParticipantId);
                if (animation)
                {
                    animation.ApplyRemotePunch(false);
                }
                break;
            }
            case NetRoomFxKind.ThrowStart:
            {
                GameObject avatar = ResolveRemoteAvatar(message.ParticipantId);
                PlayerThrowableCtrl throwable = avatar ? avatar.GetComponent<PlayerThrowableCtrl>() : null;
                if (throwable)
                {
                    throwable.ApplyRemoteThrowStart(message.ResourceId, message.Fuse);
                }
                break;
            }
            case NetRoomFxKind.ThrowRelease:
            {
                GameObject avatar = ResolveRemoteAvatar(message.ParticipantId);
                PlayerThrowableCtrl throwable = avatar ? avatar.GetComponent<PlayerThrowableCtrl>() : null;
                if (throwable)
                {
                    throwable.ApplyRemoteThrowRelease();
                }
                break;
            }
            case NetRoomFxKind.ThrowCancel:
            {
                GameObject avatar = ResolveRemoteAvatar(message.ParticipantId);
                PlayerThrowableCtrl throwable = avatar ? avatar.GetComponent<PlayerThrowableCtrl>() : null;
                if (throwable)
                {
                    throwable.ApplyRemoteThrowEnd();
                }
                break;
            }
            case NetRoomFxKind.MuzzleFlash:
            {
                GameObject avatar = ResolveRemoteAvatar(message.ParticipantId);
                WeaponFeedbackCtrl feedback = avatar ? avatar.GetComponent<WeaponFeedbackCtrl>() : null;
                if (feedback)
                {
                    feedback.ApplyRemoteMuzzleFlash(
                        message.ResourceId, message.Position, message.Direction);
                }
                break;
            }
            case NetRoomFxKind.ThrowableExposure:
            {
                PlayerThrowableStatusCtrl status = ResolveExposureStatus(message.TargetIndex);
                if (status)
                {
                    status.Apply(message.Fuse, message.Scale,
                        message.Direction.x, message.Direction.y, message.Direction.z,
                        (ThrowableEffectType)message.Surface, message.Position);
                }
                break;
            }
            case NetRoomFxKind.PlayerElectrocute:
            {
                GameObject target = ResolveLocalTarget(message.TargetIndex);
                PlayerWeaponWorldInteractionCtrl weapons = target
                    ? target.GetComponent<PlayerWeaponWorldInteractionCtrl>() : null;
                if (weapons)
                {
                    _ = weapons.TryDropPrimaryForElectrocutionAsync(
                        message.Fuse > 0f ? message.Fuse : 3f);
                }
                break;
            }
        }
    }

    private static PlayerThrowableStatusCtrl ResolveExposureStatus(int targetIndex)
    {
        GameObject target = ResolveLocalTarget(targetIndex);
        return target ? target.GetComponent<PlayerThrowableStatusCtrl>() : null;
    }

    private static GameObject ResolveLocalTarget(int targetIndex)
    {
        if (targetIndex < 0)
        {
            return null;
        }
        MatchManager match = MatchManager.Current;
        if (match != null && match.State != MatchState.Idle)
        {
            MatchParticipant participant = match.GetParticipantBySlot(targetIndex);
            return participant != null && participant.IsLocalPlayer && participant.Info
                ? participant.Info.gameObject : null;
        }
        if (!RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity local) ||
            !local || !local.PlayerInfo)
        {
            return null;
        }
        NetworkMgr manager = NetworkMgr.Existing;
        if (manager == null)
        {
            return null;
        }
        IReadOnlyList<NetParticipantEntry> roster = manager.Roster;
        if (targetIndex >= roster.Count || roster[targetIndex] == null ||
            !string.Equals(roster[targetIndex].ParticipantId, local.ParticipantId,
                StringComparison.Ordinal))
        {
            return null;
        }
        return local.PlayerInfo.gameObject;
    }

    private static PlayerAnimationCtrl ResolveRemoteAnimation(string participantId)
    {
        GameObject avatar = ResolveRemoteAvatar(participantId);
        return avatar ? avatar.GetComponent<PlayerAnimationCtrl>() : null;
    }

    private static GameObject ResolveRemoteAvatar(string participantId)
    {
        if (string.IsNullOrEmpty(participantId))
        {
            return null;
        }
        NetworkMgr manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (manager == null)
        {
            return null;
        }
        LobbyAvatarSpawner spawner = manager.GetComponent<LobbyAvatarSpawner>();
        if (spawner && spawner.TryGetAvatar(participantId, out GameObject lobbyAvatar) && lobbyAvatar)
        {
            return lobbyAvatar;
        }
        MatchManager match = MatchManager.Current;
        NetEntityRegistry registry = manager.GetComponent<NetEntityRegistry>();
        if (match && registry)
        {
            IReadOnlyList<MatchParticipant> roster = match.Roster;
            for (int i = 0; i < roster.Count; i++)
            {
                MatchParticipant participant = roster[i];
                if (participant == null)
                {
                    continue;
                }
                if (string.Equals(participant.ParticipantId, participantId, StringComparison.Ordinal))
                {
                    if (participant.Info)
                    {
                        return participant.Info.gameObject;
                    }
                    if (registry.TryGet(participant.Slot, out GameObject actor) && actor)
                    {
                        return actor;
                    }
                }
            }
        }
        return null;
    }
}
