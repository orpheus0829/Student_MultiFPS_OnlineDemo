using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkMatchClient : MonoBehaviour
{
    private NetworkMgr _manager;
    private NetworkInterpolator _interpolator;
    private NetworkClientPrediction _prediction;
    private uint _lastSequence;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        _interpolator = GetComponent<NetworkInterpolator>();
        _prediction = GetComponent<NetworkClientPrediction>();
        if (_manager == null)
        {
            return;
        }
        _manager.ClientUdpPacketReceived += HandleClientUdpPacket;
        _manager.StateChanged += HandleStateChanged;
    }

    private void OnDisable()
    {
        if (_manager == null)
        {
            return;
        }
        _manager.ClientUdpPacketReceived -= HandleClientUdpPacket;
        _manager.StateChanged -= HandleStateChanged;
        _manager = null;
    }

    private void HandleClientUdpPacket(NetUdpPacket packet)
    {
        if (packet.Type != NetMessageId.Snapshot || _manager == null ||
            !_manager.IsClient || _manager.State != NetworkState.InMatch)
        {
            return;
        }
        if (!NetProtocol.TryDecodeSnapshot(packet.Payload, 0,
            packet.Payload.Length, out NetSnapshotMessage snapshot))
        {
            return;
        }
        if (snapshot.Sequence != 0 && snapshot.Sequence <= _lastSequence)
        {
            return;
        }
        _lastSequence = snapshot.Sequence;
        MatchManager match = MatchManager.Instance;
        if (match && match.IsNetworkMirror)
        {
            match.ApplyNetworkSnapshot(snapshot);
        }
        if (!_interpolator)
        {
            return;
        }
        if (!_prediction)
        {
            _prediction = GetComponent<NetworkClientPrediction>();
        }
        for (int i = 0; i < snapshot.Entities.Count; i++)
        {
            NetEntitySnapshot entity = snapshot.Entities[i];
            _interpolator.SetTarget(entity.Slot, entity.Position, entity.Yaw, entity.Pose);
            if (_prediction)
            {
                _prediction.ApplyAuthoritative(entity.Slot, entity.Position);
            }
        }
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.InMatch)
        {
            _lastSequence = 0;
            if (_interpolator)
            {
                _interpolator.Clear();
            }
        }
    }
}
