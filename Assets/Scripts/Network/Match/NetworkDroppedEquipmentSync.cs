using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class NetworkDroppedEquipmentSync : MonoBehaviour
{
    private const string LobbySceneName = "Lobby";

    private NetworkMgr _manager;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        DroppedEquipmentEntity.NetworkSpawned += HandleSpawned;
        DroppedEquipmentEntity.NetworkRemoved += HandleRemoved;
        DroppedEquipmentEntity.NetworkImpacted += HandleImpacted;
        DroppedEquipmentEntity.NetworkImpactRequested += HandleImpactRequested;
        DroppedEquipmentEntity.NetworkSpawnRequested += HandleSpawnRequested;
        DroppedEquipmentEntity.NetworkRemoveRequested += HandleRemoveRequested;
        DroppedEquipmentEntity.NetworkPoseUpdated += HandlePoseUpdated;
        if (_manager != null)
        {
            _manager.ClientPacketReceived += HandleClientPacket;
            _manager.HostPacketReceived += HandleHostPacket;
            _manager.StateChanged += HandleStateChanged;
        }
    }

    private void OnDisable()
    {
        DroppedEquipmentEntity.NetworkSpawned -= HandleSpawned;
        DroppedEquipmentEntity.NetworkRemoved -= HandleRemoved;
        DroppedEquipmentEntity.NetworkImpacted -= HandleImpacted;
        DroppedEquipmentEntity.NetworkImpactRequested -= HandleImpactRequested;
        DroppedEquipmentEntity.NetworkSpawnRequested -= HandleSpawnRequested;
        DroppedEquipmentEntity.NetworkRemoveRequested -= HandleRemoveRequested;
        DroppedEquipmentEntity.NetworkPoseUpdated -= HandlePoseUpdated;
        if (_manager != null)
        {
            _manager.ClientPacketReceived -= HandleClientPacket;
            _manager.HostPacketReceived -= HandleHostPacket;
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
    }

    private bool CanBroadcast()
    {
        return _manager != null && _manager.IsHost &&
            DroppedEquipmentEntity.IsHostSessionActive();
    }

    private void HandleSpawned(DroppedEquipmentEntity entity)
    {
        if (!entity || !CanBroadcast())
        {
            return;
        }
        NetDroppedEquipmentMessage message = new NetDroppedEquipmentMessage(
            entity.NetworkId, entity.IsThrowable, entity.WeaponResourceId,
            entity.MagazineAmmo, entity.ReserveAmmo, entity.ThrowableResourceId,
            (byte)entity.Category, entity.ThrowableCapacity,
            entity.transform.position, entity.transform.rotation,
            entity.transform.localScale, entity.LaunchVelocity,
            entity.LifetimeSeconds);
        _manager.BroadcastToParticipants(NetMessageId.DroppedEquipment,
            NetProtocol.EncodeDroppedEquipment(message));
    }

    private void HandleRemoved(int networkId)
    {
        if (!CanBroadcast())
        {
            return;
        }
        NetDroppedEquipmentMessage message = new NetDroppedEquipmentMessage(networkId);
        _manager.BroadcastToParticipants(NetMessageId.DroppedEquipment,
            NetProtocol.EncodeDroppedEquipment(message));
    }

    private void HandleImpacted(DroppedEquipmentEntity entity, Vector3 direction,
        float impulse, Vector3 hitPoint)
    {
        if (!entity || !CanBroadcast())
        {
            return;
        }
        NetDroppedEquipmentMessage message = new NetDroppedEquipmentMessage(
            entity.NetworkId, direction, impulse, hitPoint);
        _manager.BroadcastToParticipants(NetMessageId.DroppedEquipment,
            NetProtocol.EncodeDroppedEquipment(message));
    }

    private void HandleImpactRequested(int networkId, Vector3 direction,
        float impulse, Vector3 hitPoint)
    {
        if (networkId <= 0 || _manager == null || !_manager.IsClient ||
            !DroppedEquipmentEntity.IsClientSessionActive())
        {
            return;
        }
        NetDroppedEquipmentMessage message = new NetDroppedEquipmentMessage(
            networkId, direction, impulse, hitPoint, NetDroppedEquipmentKind.ImpactRequest);
        _manager.SendToHost(NetMessageId.DroppedEquipment,
            NetProtocol.EncodeDroppedEquipment(message));
    }

    private void HandlePoseUpdated(DroppedEquipmentEntity entity)
    {
        if (!entity || entity.NetworkId <= 0 || !CanBroadcast())
        {
            return;
        }
        NetDroppedEquipmentMessage message = new NetDroppedEquipmentMessage(
            entity.NetworkId, entity.transform.position,
            entity.transform.rotation, entity.transform.localScale);
        _manager.BroadcastToParticipants(NetMessageId.DroppedEquipment,
            NetProtocol.EncodeDroppedEquipment(message));
    }

    private void HandleSpawnRequested(NetDroppedEquipmentMessage message)
    {
        if (message == null || _manager == null || !_manager.IsClient ||
            !DroppedEquipmentEntity.IsClientSessionActive())
        {
            return;
        }
        _manager.SendToHost(NetMessageId.DroppedEquipment,
            NetProtocol.EncodeDroppedEquipment(message));
    }

    private void HandleRemoveRequested(int networkId)
    {
        if (networkId <= 0 || _manager == null || !_manager.IsClient ||
            !DroppedEquipmentEntity.IsClientSessionActive())
        {
            return;
        }
        NetDroppedEquipmentMessage message = new NetDroppedEquipmentMessage(
            networkId, NetDroppedEquipmentKind.RemoveRequest);
        _manager.SendToHost(NetMessageId.DroppedEquipment,
            NetProtocol.EncodeDroppedEquipment(message));
    }

    private void HandleHostPacket(NetworkParticipant participant, NetPacket packet)
    {
        if (packet == null || packet.Type != NetMessageId.DroppedEquipment ||
            _manager == null || !_manager.IsHost ||
            !DroppedEquipmentEntity.IsHostSessionActive())
        {
            return;
        }
        if (!NetProtocol.TryDecodeDroppedEquipment(packet.Payload, 0,
            packet.Payload.Length, out NetDroppedEquipmentMessage message))
        {
            return;
        }
        if (message.Kind == (byte)NetDroppedEquipmentKind.SpawnRequest)
        {
            _ = DroppedEquipmentEntity.HostAcceptSpawnRequestAsync(message);
        }
        else if (message.Kind == (byte)NetDroppedEquipmentKind.RemoveRequest)
        {
            DroppedEquipmentEntity.ApplyNetworkRemoveRequest(message.NetworkId);
        }
        else if (message.Kind == (byte)NetDroppedEquipmentKind.ImpactRequest)
        {
            DroppedEquipmentEntity.ApplyNetworkImpactRequest(message.NetworkId,
                message.Direction, message.Impulse, message.HitPoint);
        }
        else if (message.Kind == (byte)NetDroppedEquipmentKind.SyncRequest)
        {
            DroppedEquipmentEntity.HostSyncAll();
        }
    }

    private void HandleClientPacket(NetPacket packet)
    {
        if (packet == null || packet.Type != NetMessageId.DroppedEquipment ||
            _manager == null || !_manager.IsClient ||
            !DroppedEquipmentEntity.IsClientSessionActive())
        {
            return;
        }
        if (!NetProtocol.TryDecodeDroppedEquipment(packet.Payload, 0,
            packet.Payload.Length, out NetDroppedEquipmentMessage message))
        {
            return;
        }
        if (message.Kind == (byte)NetDroppedEquipmentKind.Spawn)
        {
            _ = DroppedEquipmentEntity.ApplyNetworkSpawnAsync(message);
        }
        else if (message.Kind == (byte)NetDroppedEquipmentKind.Remove)
        {
            DroppedEquipmentEntity.ApplyNetworkRemove(message.NetworkId);
        }
        else if (message.Kind == (byte)NetDroppedEquipmentKind.Impact)
        {
            DroppedEquipmentEntity.ApplyNetworkImpact(message.NetworkId,
                message.Direction, message.Impulse, message.HitPoint);
        }
        else if (message.Kind == (byte)NetDroppedEquipmentKind.Pose)
        {
            DroppedEquipmentEntity.ApplyNetworkPose(message.NetworkId,
                message.Position, message.Rotation, message.Scale);
        }
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (_manager == null)
        {
            return;
        }
        if (current == NetworkState.Lobby && _manager.IsClient && IsLobbyScene())
        {
            DroppedEquipmentEntity.ClearLocalForClientSession();
            DroppedEquipmentEntity.ClearRemote();
            _manager.SendToHost(NetMessageId.DroppedEquipment,
                NetProtocol.EncodeDroppedEquipment(
                    new NetDroppedEquipmentMessage(NetDroppedEquipmentKind.SyncRequest)));
            return;
        }
        if (current == NetworkState.InMatch ||
            ((current == NetworkState.Hosting || current == NetworkState.Lobby) &&
             IsLobbyScene()))
        {
            return;
        }
        DroppedEquipmentEntity.ClearRemote();
    }

    private static bool IsLobbyScene()
    {
        return SceneManager.GetActiveScene().name == LobbySceneName;
    }
}
