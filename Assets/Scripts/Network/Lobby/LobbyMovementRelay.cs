using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class LobbyMovementRelay : MonoBehaviour
{
    private const string LobbySceneName = "Lobby";
    private const float SnapDistance = 6f;
    private const float SmoothRate = 16f;
    private const float MinHostBroadcastInterval = 1f / 15f;
    private const float MinClientSendInterval = 1f / 20f;
    private const float MaxPositionMagnitude = 2000f;
    private const float MaxJumpDistance = 40f;

    private readonly Dictionary<string, NetLobbyPosition> _targets = new Dictionary<string, NetLobbyPosition>();
    private readonly List<NetLobbyPosition> _batch = new List<NetLobbyPosition>();
    private readonly List<string> _stale = new List<string>();
    private NetworkMgr _manager;
    private LobbyAvatarSpawner _spawner;
    private float _sendTimer;
    private float _broadcastTimer;
    private bool _subscribed;

    public int TrackedCount { get { return _targets.Count; } }

    private void Awake()
    {
        _manager = GetComponent<NetworkMgr>();
        _spawner = GetComponent<LobbyAvatarSpawner>();
    }

    private void OnEnable()
    {
        Subscribe();
    }

    private void OnDisable()
    {
        Unsubscribe();
        _targets.Clear();
    }

    private void Subscribe()
    {
        if (_subscribed || _manager == null)
        {
            return;
        }
        _manager.HostUdpPacketReceived += HandleHostUdp;
        _manager.ClientUdpPacketReceived += HandleClientUdp;
        _manager.ParticipantRemoved += HandleParticipantRemoved;
        _manager.StateChanged += HandleStateChanged;
        _subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!_subscribed || _manager == null)
        {
            return;
        }
        _manager.HostUdpPacketReceived -= HandleHostUdp;
        _manager.ClientUdpPacketReceived -= HandleClientUdp;
        _manager.ParticipantRemoved -= HandleParticipantRemoved;
        _manager.StateChanged -= HandleStateChanged;
        _subscribed = false;
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.Hosting && current != NetworkState.Lobby)
        {
            _targets.Clear();
        }
    }

    private void HandleParticipantRemoved(NetworkParticipant participant, NetDisconnectReason reason)
    {
        if (participant != null)
        {
            _targets.Remove(participant.ParticipantId);
        }
    }

    public bool TryGetTarget(string participantId, out Vector3 position, out float yaw)
    {
        position = Vector3.zero;
        yaw = 0f;
        if (string.IsNullOrEmpty(participantId) ||
            !_targets.TryGetValue(participantId, out NetLobbyPosition entry))
        {
            return false;
        }
        position = entry.Position;
        yaw = NetProtocol.DequantizeYaw(entry.Yaw);
        return true;
    }

    public void ClearTargets()
    {
        _targets.Clear();
    }

    private void Update()
    {
        if (_manager == null)
        {
            return;
        }
        bool active = _manager.Role != NetworkRole.Offline &&
            _manager.IsInRoomLobby &&
            SceneManager.GetActiveScene().name == LobbySceneName;
        if (!active)
        {
            if (_targets.Count > 0)
            {
                _targets.Clear();
            }
            return;
        }
        float deltaTime = Time.unscaledDeltaTime;
        if (deltaTime > 0.25f)
        {
            deltaTime = 0.25f;
        }
        if (_manager.Role == NetworkRole.Client)
        {
            TickClient(deltaTime);
        }
        else
        {
            TickHost(deltaTime);
        }
        SmoothAvatars(deltaTime);
    }

    private void TickClient(float deltaTime)
    {
        _sendTimer += deltaTime;
        if (_sendTimer < MinClientSendInterval)
        {
            return;
        }
        _sendTimer = 0f;
        if (!TryGetLocalPose(out Vector3 position, out float yaw))
        {
            return;
        }
        byte[] payload = NetProtocol.EncodeLobbyPosition(position, NetProtocol.QuantizeYaw(yaw));
        _manager.SendUdpToHost(NetMessageId.LobbyPos, payload);
    }

    private void TickHost(float deltaTime)
    {
        string hostId = _manager.HostParticipantId ?? string.Empty;
        if (TryGetLocalPose(out Vector3 localPosition, out float localYaw))
        {
            _targets[hostId] = new NetLobbyPosition(
                hostId,
                localPosition,
                NetProtocol.QuantizeYaw(localYaw));
        }
        _broadcastTimer += deltaTime;
        if (_broadcastTimer < MinHostBroadcastInterval)
        {
            return;
        }
        _broadcastTimer = 0f;
        _batch.Clear();
        foreach (KeyValuePair<string, NetLobbyPosition> pair in _targets)
        {
            _batch.Add(pair.Value);
        }
        if (_batch.Count == 0)
        {
            return;
        }
        byte[] payload = NetProtocol.EncodeLobbyPosBatch(_batch);
        _manager.BroadcastUdp(NetMessageId.LobbyPos, payload);
    }

    private void HandleHostUdp(NetworkParticipant participant, NetUdpPacket packet)
    {
        if (packet.Type != NetMessageId.LobbyPos || participant == null)
        {
            return;
        }
        if (!NetProtocol.TryDecodeLobbyPosition(packet.Payload, 0, packet.Payload.Length,
                out Vector3 position, out ushort yaw))
        {
            return;
        }
        if (!IsSanePosition(position))
        {
            return;
        }
        string participantId = participant.ParticipantId;
        if (_targets.TryGetValue(participantId, out NetLobbyPosition previous) &&
            Vector3.Distance(previous.Position, position) > MaxJumpDistance)
        {
            return;
        }
        _targets[participantId] = new NetLobbyPosition(participantId, position, yaw);
    }

    private void HandleClientUdp(NetUdpPacket packet)
    {
        if (packet.Type != NetMessageId.LobbyPos)
        {
            return;
        }
        if (!NetProtocol.TryDecodeLobbyPosBatch(packet.Payload, 0, packet.Payload.Length, out List<NetLobbyPosition> entries))
        {
            return;
        }
        string localId = _manager.LocalParticipantId ?? string.Empty;
        for (int i = 0; i < entries.Count; i++)
        {
            NetLobbyPosition entry = entries[i];
            if (string.IsNullOrEmpty(entry.ParticipantId) ||
                string.Equals(entry.ParticipantId, localId, System.StringComparison.Ordinal) ||
                !IsSanePosition(entry.Position))
            {
                continue;
            }
            _targets[entry.ParticipantId] = entry;
        }
    }

    private void SmoothAvatars(float deltaTime)
    {
        if (_spawner == null || _targets.Count == 0)
        {
            return;
        }
        string localId = _manager.LocalParticipantId ?? string.Empty;
        float alpha = 1f - Mathf.Exp(-SmoothRate * deltaTime);
        foreach (KeyValuePair<string, NetLobbyPosition> pair in _targets)
        {
            if (string.Equals(pair.Key, localId, System.StringComparison.Ordinal))
            {
                continue;
            }
            if (!_spawner.TryGetAvatar(pair.Key, out GameObject avatar) || !avatar)
            {
                continue;
            }
            Vector3 targetPosition = pair.Value.Position;
            float targetYaw = NetProtocol.DequantizeYaw(pair.Value.Yaw);
            Vector3 currentPosition = avatar.transform.position;
            if (Vector3.SqrMagnitude(targetPosition - currentPosition) > SnapDistance * SnapDistance)
            {
                avatar.transform.position = targetPosition;
            }
            else
            {
                avatar.transform.position = Vector3.Lerp(currentPosition, targetPosition, alpha);
            }
            Quaternion targetRotation = Quaternion.Euler(0f, targetYaw, 0f);
            avatar.transform.rotation = Quaternion.Slerp(avatar.transform.rotation, targetRotation, alpha);
        }
    }

    private static bool TryGetLocalPose(out Vector3 position, out float yaw)
    {
        position = Vector3.zero;
        yaw = 0f;
        if (!RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity local) || !local)
        {
            return false;
        }
        Transform transform = local.transform;
        position = transform.position;
        yaw = transform.eulerAngles.y;
        return IsSanePosition(position);
    }

    private static bool IsSanePosition(Vector3 position)
    {
        if (float.IsNaN(position.x) || float.IsNaN(position.y) || float.IsNaN(position.z) ||
            float.IsInfinity(position.x) || float.IsInfinity(position.y) || float.IsInfinity(position.z))
        {
            return false;
        }
        return position.sqrMagnitude <= MaxPositionMagnitude * MaxPositionMagnitude;
    }
}
