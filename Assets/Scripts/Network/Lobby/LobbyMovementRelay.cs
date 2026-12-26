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
    private byte _lastLocalMode;
    private Vector3 _lastLocalPosition;
    private bool _hasLastLocalPosition;
    private readonly Dictionary<string, byte> _avatarModes = new Dictionary<string, byte>();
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
        ClearTargets();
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
            ClearTargets();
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

    public bool TryGetMotion(string participantId, out NetLobbyPosition entry)
    {
        entry = default(NetLobbyPosition);
        if (string.IsNullOrEmpty(participantId))
        {
            return false;
        }
        return _targets.TryGetValue(participantId, out entry);
    }

    public void ClearTargets()
    {
        _targets.Clear();
        _avatarModes.Clear();
        _hasLastLocalPosition = false;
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
            if (_targets.Count > 0 || _avatarModes.Count > 0)
            {
                ClearTargets();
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
        if (!TryGetLocalPose(out Vector3 position, out float yaw,
                out byte mode, out Vector2 moveInput, out float speed, out bool sprinting,
                out NetLobbyPoseState poseState))
        {
            return;
        }
        bool teleport = ConsumeLocalTeleport(position, mode);
        byte[] payload = NetProtocol.EncodeLobbyPosition(
            position, NetProtocol.QuantizeYaw(yaw), mode,
            moveInput.x, moveInput.y, speed, sprinting, teleport, poseState);
        _manager.SendUdpToHost(NetMessageId.LobbyPos, payload);
    }

    private void TickHost(float deltaTime)
    {
        string hostId = _manager.HostParticipantId ?? string.Empty;
        if (TryGetLocalPose(out Vector3 localPosition, out float localYaw,
                out byte mode, out Vector2 moveInput, out float speed, out bool sprinting,
                out NetLobbyPoseState poseState))
        {
            bool teleport = ConsumeLocalTeleport(localPosition, mode);
            _targets[hostId] = new NetLobbyPosition(
                hostId,
                localPosition,
                NetProtocol.QuantizeYaw(localYaw),
                mode,
                moveInput.x,
                moveInput.y,
                speed,
                sprinting,
                teleport,
                poseState);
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

    private bool ConsumeLocalTeleport(Vector3 position, byte mode)
    {
        bool teleport = mode != _lastLocalMode ||
            (_hasLastLocalPosition && Vector3.Distance(position, _lastLocalPosition) > MaxJumpDistance);
        _lastLocalMode = mode;
        _lastLocalPosition = position;
        _hasLastLocalPosition = true;
        return teleport;
    }

    private void HandleHostUdp(NetworkParticipant participant, NetUdpPacket packet)
    {
        if (packet.Type != NetMessageId.LobbyPos || participant == null)
        {
            return;
        }
        if (!NetProtocol.TryDecodeLobbyPosition(packet.Payload, 0, packet.Payload.Length,
                out Vector3 position, out ushort yaw, out byte mode,
                out float moveX, out float moveY, out float speed,
                out bool sprinting, out bool teleport, out NetLobbyPoseState poseState))
        {
            return;
        }
        if (!IsSanePosition(position))
        {
            return;
        }
        string participantId = participant.ParticipantId;
        if (!teleport &&
            _targets.TryGetValue(participantId, out NetLobbyPosition previous) &&
            previous.Mode == mode &&
            Vector3.Distance(previous.Position, position) > MaxJumpDistance)
        {
            return;
        }
        _targets[participantId] = new NetLobbyPosition(
            participantId, position, yaw, mode, moveX, moveY, speed, sprinting, teleport, poseState);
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
            if (IsDeadAvatar(avatar))
            {
                continue;
            }
            NetLobbyPosition entry = pair.Value;
            bool modeChanged = _avatarModes.TryGetValue(pair.Key, out byte previousMode) &&
                previousMode != entry.Mode;
            _avatarModes[pair.Key] = entry.Mode;
            Vector3 targetPosition = entry.Position;
            float targetYaw = NetProtocol.DequantizeYaw(entry.Yaw);
            Vector3 currentPosition = avatar.transform.position;
            if (entry.Teleport || modeChanged ||
                Vector3.SqrMagnitude(targetPosition - currentPosition) > SnapDistance * SnapDistance)
            {
                avatar.transform.position = targetPosition;
                avatar.transform.rotation = Quaternion.Euler(0f, targetYaw, 0f);
            }
            else
            {
                avatar.transform.position = Vector3.Lerp(currentPosition, targetPosition, alpha);
                Quaternion targetRotation = Quaternion.Euler(0f, targetYaw, 0f);
                avatar.transform.rotation = Quaternion.Slerp(avatar.transform.rotation, targetRotation, alpha);
            }
            LobbyPlayerAnimationCtrl animation = avatar.GetComponent<LobbyPlayerAnimationCtrl>();
            if (animation)
            {
                animation.RemoteDriven = true;
                animation.ApplyRemotePose(new Vector2(entry.MoveX, entry.MoveY),
                    entry.Speed, entry.Sprinting, entry.State);
            }
        }
    }

    private static bool IsDeadAvatar(GameObject avatar)
    {
        if (avatar.TryGetComponent(out PlayerLifeCtrl life) && life.IsDead)
        {
            return true;
        }
        return avatar.TryGetComponent(out CharacterHealth health) && health.IsDead;
    }

    private static bool TryGetLocalPose(
        out Vector3 position,
        out float yaw,
        out byte mode,
        out Vector2 moveInput,
        out float speed,
        out bool sprinting,
        out NetLobbyPoseState poseState)
    {
        position = Vector3.zero;
        yaw = 0f;
        mode = (byte)LobbyCombatModeInteraction.ActiveMode;
        moveInput = Vector2.zero;
        speed = 0f;
        sprinting = false;
        poseState = NetLobbyPoseState.Default;
        if (!RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity local) || !local)
        {
            return false;
        }
        Transform transform = local.transform;
        position = transform.position;
        yaw = transform.eulerAngles.y;
        GameObject player = local.gameObject;
        bool grounded = true;
        float verticalSpeed = 0f;
        bool crouching = false;
        bool sliding = false;
        bool vaulting = false;
        float aimProgress = 0f;
        LobbyPlayerMoveCtrl lobbyMove = player.GetComponent<LobbyPlayerMoveCtrl>();
        if (lobbyMove)
        {
            Vector3 localVelocity = lobbyMove.LocalVelocity;
            moveInput = new Vector2(localVelocity.x, localVelocity.z);
            speed = lobbyMove.Speed;
            sprinting = lobbyMove.IsSprinting;
            if (speed > 0.001f && moveInput.sqrMagnitude > 0.00001f)
            {
                moveInput /= speed;
            }
            moveInput = Vector2.ClampMagnitude(moveInput, 1f);
        }
        else
        {
            PlayerMoveCtrl combatMove = player.GetComponent<PlayerMoveCtrl>();
            if (combatMove)
            {
                Vector3 localVelocity = combatMove.LocalVelocity;
                moveInput = new Vector2(localVelocity.x, localVelocity.z);
                speed = new Vector2(localVelocity.x, localVelocity.z).magnitude;
                sprinting = combatMove.IsSprinting;
                grounded = combatMove.IsGrounded;
                verticalSpeed = combatMove.VerticalSpeed;
                crouching = combatMove.IsCrouching;
                sliding = combatMove.IsSliding;
                vaulting = combatMove.IsVaulting;
                if (speed > 0.001f && moveInput.sqrMagnitude > 0.00001f)
                {
                    moveInput /= speed;
                }
                moveInput = Vector2.ClampMagnitude(moveInput, 1f);
            }
            PlayerAimCtrl aim = player.GetComponent<PlayerAimCtrl>();
            if (aim)
            {
                aimProgress = aim.AimProgress;
            }
        }
        float aimPitch = 0f;
        PlayerViewEndpoint endpoint = player.GetComponent<PlayerViewEndpoint>();
        Camera viewCamera = endpoint ? endpoint.ViewCamera : null;
        if (!viewCamera)
        {
            LobbyPlayerCameraCtrl lobbyCamera = player.GetComponentInChildren<LobbyPlayerCameraCtrl>(true);
            if (lobbyCamera)
            {
                viewCamera = lobbyCamera.ViewCamera;
            }
        }
        if (!viewCamera)
        {
            FirstPersonCameraCtrl firstPersonCamera = player.GetComponentInChildren<FirstPersonCameraCtrl>(true);
            if (firstPersonCamera)
            {
                viewCamera = firstPersonCamera.ViewCamera;
            }
        }
        if (viewCamera)
        {
            Vector3 forward = viewCamera.transform.forward;
            aimPitch = Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        }
        if (local.TryGetComponent(out CharacterHealth localHealth) && localHealth.IsDead)
        {
            moveInput = Vector2.zero;
            speed = 0f;
            sprinting = false;
            grounded = true;
            verticalSpeed = 0f;
            crouching = false;
            sliding = false;
            vaulting = false;
            aimProgress = 0f;
            aimPitch = 0f;
        }
        poseState = new NetLobbyPoseState(grounded, verticalSpeed, aimPitch, aimProgress,
            crouching, sliding, vaulting);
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
