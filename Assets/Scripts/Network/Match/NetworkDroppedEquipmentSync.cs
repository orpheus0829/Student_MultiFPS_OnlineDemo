using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkDroppedEquipmentSync : MonoBehaviour
{
    private NetworkMgr _manager;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        DroppedEquipmentEntity.NetworkSpawned += HandleSpawned;
        DroppedEquipmentEntity.NetworkRemoved += HandleRemoved;
        DroppedEquipmentEntity.NetworkImpacted += HandleImpacted;
        if (_manager != null)
        {
            _manager.ClientPacketReceived += HandleClientPacket;
            _manager.StateChanged += HandleStateChanged;
        }
    }

    private void OnDisable()
    {
        DroppedEquipmentEntity.NetworkSpawned -= HandleSpawned;
        DroppedEquipmentEntity.NetworkRemoved -= HandleRemoved;
        DroppedEquipmentEntity.NetworkImpacted -= HandleImpacted;
        if (_manager != null)
        {
            _manager.ClientPacketReceived -= HandleClientPacket;
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
    }

    private bool CanBroadcast()
    {
        return _manager != null && _manager.IsHost &&
            _manager.State == NetworkState.InMatch;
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

    private void HandleClientPacket(NetPacket packet)
    {
        if (packet == null || packet.Type != NetMessageId.DroppedEquipment ||
            _manager == null || !_manager.IsClient ||
            _manager.State != NetworkState.InMatch)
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
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.InMatch)
        {
            DroppedEquipmentEntity.ClearRemote();
        }
    }
}
