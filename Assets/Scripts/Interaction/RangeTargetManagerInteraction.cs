using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class RangeTargetManagerInteraction : MonoBehaviour, IWorldInteraction
{
    [Header("场景范围")]
    [SerializeField] private Transform _shootingRange;
    [SerializeField] private Transform _lineShooting;
    [SerializeField] private Transform _lineLimit;
    [Tooltip("可选。拖拽并调整这个 BoxCollider，用它限制靶子的最近、最远和左右活动范围。")]
    [SerializeField] private BoxCollider _targetMovementBounds;
    [Header("生成")]
    [SerializeField] private GameObject _targetPrefab;
    [SerializeField] private RangeTargetManagerPanel _panelPrefab;

    [Header("房间")]
    [SerializeField] private RoomSessionCtrl _roomSession;

    private const string LobbySceneName = "Lobby";
    private readonly Dictionary<GameObject, Session> _sessions =
        new Dictionary<GameObject, Session>();
    private readonly List<GameObject> _sessionKeys = new List<GameObject>();
    private bool _restoringLayout;
    private NetworkMgr _network;
    private bool _networkSubscribed;
    private float _targetStateBroadcastTimer;
    private float _nextLayoutRequestTime;
    private const float TargetStateBroadcastInterval = 0.05f;
    private const float LayoutRequestInterval = 0.5f;

    public bool CanInteract(GameObject interactor)
    {
        if (!HasHostAuthority())
        {
            return false;
        }
        ResolveSceneReferences();
        return interactor && !_sessions.ContainsKey(interactor) &&
            _shootingRange && _lineShooting && _lineLimit && _targetPrefab && _panelPrefab;
    }

    private void OnEnable()
    {
        SubscribeNetwork();
    }

    private void Start()
    {
        GetTargets();
        SubscribeNetwork();
        if (IsClientInLobby())
        {
            RequestHostLayout();
        }
        else
        {
            RestoreLayout();
        }
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor)) return;
        GameplayEventSystemUtility.Ensure();
        Session session = new Session(this, interactor, Instantiate(_panelPrefab));
        _sessions.Add(interactor, session);
        session.Open();
    }

    private void Update()
    {
        if (IsHostInLobby())
        {
            TickTargetStateBroadcast();
        }
        if (_sessions.Count == 0 || !InputMgr.instance ||
            !InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings)) return;

        _sessionKeys.Clear();
        foreach (KeyValuePair<GameObject, Session> entry in _sessions)
            if (IsLocallyControlled(entry.Key)) _sessionKeys.Add(entry.Key);
        for (int i = 0; i < _sessionKeys.Count; i++)
            if (_sessions.TryGetValue(_sessionKeys[i], out Session session)) session.Close();
    }

    private void OnDisable()
    {
        UnsubscribeNetwork();
        CloseAll();
    }

    public IReadOnlyList<RangeTargetCtrl> GetTargets()
    {
        ResolveSceneReferences();
        RangeTargetCtrl[] targets = _shootingRange
            ? _shootingRange.GetComponentsInChildren<RangeTargetCtrl>(true)
            : Array.Empty<RangeTargetCtrl>();
        bool hasRetiring = false;
        for (int i = 0; i < targets.Length; i++)
        {
            if (targets[i] && targets[i].IsRetiring)
            {
                hasRetiring = true;
                break;
            }
        }
        if (!hasRetiring)
        {
            for (int i = 0; i < targets.Length; i++)
                if (targets[i]) targets[i].SetMovementBounds(_targetMovementBounds);
            return targets;
        }
        List<RangeTargetCtrl> active = new List<RangeTargetCtrl>(targets.Length);
        for (int i = 0; i < targets.Length; i++)
        {
            if (!targets[i] || targets[i].IsRetiring) continue;
            targets[i].SetMovementBounds(_targetMovementBounds);
            active.Add(targets[i]);
        }
        return active;
    }

    public int GetTargetIndex(RangeTargetCtrl target)
    {
        if (!target) return -1;
        IReadOnlyList<RangeTargetCtrl> targets = GetTargets();
        for (int i = 0; i < targets.Count; i++)
        {
            if (targets[i] == target) return i;
        }
        return -1;
    }

    public float MinimumPlacementDistance
    {
        get
        {
            ResolveSceneReferences();
            return TryGetMovementBoundsInterval(out float minimum, out _)
                ? Mathf.Max(0f, minimum) : 0f;
        }
    }

    public float MaximumPlacementDistance
    {
        get
        {
            ResolveSceneReferences();
            if (!_lineShooting) return 0f;
            if (TryGetMovementBoundsInterval(out _, out float maximum))
                return Mathf.Max(MinimumPlacementDistance, maximum);
            if (!_lineLimit) return 0f;
            return Mathf.Max(0f, Vector3.Dot(
                _lineLimit.position - _lineShooting.position, _lineShooting.right));
        }
    }

    public float GetPlacementDistance(RangeTargetCtrl target)
    {
        if (!target || !_lineShooting) return 0f;
        return Mathf.Clamp(Vector3.Dot(
            target.PlacementOriginPosition - _lineShooting.position,
            _lineShooting.right), MinimumPlacementDistance, MaximumPlacementDistance);
    }

    public float GetMaximumMoveDistance(
        RangeTargetMoveAxis moveAxis,
        float placementDistance)
    {
        ResolveSceneReferences();
        if (!_lineShooting || !_targetMovementBounds ||
            moveAxis == RangeTargetMoveAxis.Stationary)
            return 0f;

        Vector3 placementAxis = _lineShooting.right.normalized;
        if (moveAxis == RangeTargetMoveAxis.LocalForward)
        {
            float distance = Mathf.Clamp(placementDistance,
                MinimumPlacementDistance, MaximumPlacementDistance);
            return Mathf.Max(0f, Mathf.Min(
                distance - MinimumPlacementDistance,
                MaximumPlacementDistance - distance));
        }

        Vector3 lateralAxis = Vector3.Cross(Vector3.up, placementAxis).normalized;
        if (lateralAxis.sqrMagnitude <= 0.0001f ||
            !TryGetBoundsProjectionInterval(lateralAxis, _lineShooting.position,
                out float minimum, out float maximum))
            return 0f;
        float center = (minimum + maximum) * 0.5f;
        return Mathf.Max(0f, Mathf.Min(center - minimum, maximum - center));
    }

    public RangeTargetCtrl CreateTarget(RangeTargetEditData data)
    {
        ResolveSceneReferences();
        if (!_shootingRange || !_lineShooting || !_targetPrefab) return null;
        GameObject instance = Instantiate(_targetPrefab, _shootingRange);
        RangeTargetCtrl target = instance.GetComponent<RangeTargetCtrl>();
        if (!target) target = instance.AddComponent<RangeTargetCtrl>();
        ApplyTarget(target, data);
        return target;
    }

    public void ApplyTarget(RangeTargetCtrl target, RangeTargetEditData data)
    {
        if (!target || !_lineShooting) return;
        float distance = Mathf.Clamp(data.PlacementDistance,
            MinimumPlacementDistance, MaximumPlacementDistance);
        Vector3 placementDirection = _lineShooting.right.normalized;
        Vector3 basePosition = _lineShooting.position + placementDirection * distance;
        if (_targetMovementBounds)
        {
            Vector3 lateralAxis = Vector3.Cross(Vector3.up, placementDirection).normalized;
            if (lateralAxis.sqrMagnitude > 0.0001f)
            {
                float lateralOffset = Vector3.Dot(
                    _targetMovementBounds.bounds.center - _lineShooting.position,
                    lateralAxis);
                basePosition += lateralAxis * lateralOffset;
            }
        }
        Vector3 horizontalDirection = Vector3.ProjectOnPlane(placementDirection, Vector3.up);
        Quaternion targetRotation = target.transform.rotation;
        if (horizontalDirection.sqrMagnitude > 0.0001f)
            targetRotation = Quaternion.LookRotation(-horizontalDirection.normalized, Vector3.up);
        target.transform.SetPositionAndRotation(basePosition, targetRotation);
        target.SetMovementBounds(_targetMovementBounds);
        target.ApplyConfiguration(data.Name, data.Health, data.MoveAxis,
            data.MoveDistance, data.MoveSpeed, data.AutoWander, data.ReverseOnObstacle,
            data.FallAngle, data.FallDuration, data.DeathDuration, data.StandUpDuration);
        if (!_restoringLayout)
        {
            SaveLayout();
            BroadcastLayout();
        }
    }

    public void DeleteTarget(RangeTargetCtrl target)
    {
        if (!target) return;
        target.MarkRetiring();
        SaveLayout(target);
        Destroy(target.gameObject);
        BroadcastLayout(target);
    }

    private void RestoreLayout()
    {
        AccountRangeData saved = AccountDataService.Current.ShootingRange;
        ApplyLayout(saved.HasSavedLayout ? saved.Targets : Array.Empty<RangeTargetEditData>());
    }

    private void ApplyLayout(IReadOnlyList<RangeTargetEditData> layout)
    {
        if (layout == null) return;
        ResolveSceneReferences();
        if (!_shootingRange || !_lineShooting || !_targetPrefab) return;
        _restoringLayout = true;
        IReadOnlyList<RangeTargetCtrl> existing = GetTargets();
        for (int i = 0; i < existing.Count; i++)
        {
            if (!existing[i]) continue;
            existing[i].MarkRetiring();
            existing[i].gameObject.SetActive(false);
            Destroy(existing[i].gameObject);
        }
        for (int i = 0; i < layout.Count; i++) CreateTarget(layout[i]);
        bool mirror = _network != null && _network.IsClient;
        IReadOnlyList<RangeTargetCtrl> created = GetTargets();
        for (int i = 0; i < created.Count; i++)
            if (created[i]) created[i].SetNetworkMirror(mirror);
        _restoringLayout = false;
    }

    private void SaveLayout(RangeTargetCtrl excluded = null)
    {
        if (_restoringLayout) return;
        AccountDataService.Current.SetRangeLayout(BuildLayoutData(excluded));
    }

    private List<RangeTargetEditData> BuildLayoutData(RangeTargetCtrl excluded)
    {
        List<RangeTargetEditData> layout = new List<RangeTargetEditData>();
        IReadOnlyList<RangeTargetCtrl> targets = GetTargets();
        for (int i = 0; i < targets.Count; i++)
        {
            RangeTargetCtrl target = targets[i];
            if (!target || target == excluded || !target.gameObject.activeSelf) continue;
            layout.Add(new RangeTargetEditData
            {
                Name = target.DisplayName,
                Health = target.MaximumHealth,
                MoveAxis = target.MoveAxis,
                MoveDistance = target.MoveDistance,
                MoveSpeed = target.MoveSpeed,
                AutoWander = target.AutoWander,
                ReverseOnObstacle = target.ReverseOnObstacle,
                PlacementDistance = GetPlacementDistance(target),
                FallAngle = target.FallAngle,
                FallDuration = target.FallDuration,
                DeathDuration = target.DeathDuration,
                StandUpDuration = target.StandUpDuration
            });
        }
        return layout;
    }

    private bool HasHostAuthority()
    {
        if (!_roomSession) _roomSession = FindFirstObjectByType<RoomSessionCtrl>();
        if (!_roomSession) return true;
        _roomSession.RefreshOfflineRoster();
        return _roomSession.IsLocalHost;
    }

    private void SubscribeNetwork()
    {
        if (_network == null)
        {
            _network = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        }
        if (_network == null || _networkSubscribed) return;
        _network.HostPacketReceived += HandleHostPacket;
        _network.ClientPacketReceived += HandleClientPacket;
        _network.StateChanged += HandleNetworkStateChanged;
        _network.RosterChanged += HandleRosterChanged;
        _networkSubscribed = true;
    }

    private void UnsubscribeNetwork()
    {
        if (_network != null && _networkSubscribed)
        {
            _network.HostPacketReceived -= HandleHostPacket;
            _network.ClientPacketReceived -= HandleClientPacket;
            _network.StateChanged -= HandleNetworkStateChanged;
            _network.RosterChanged -= HandleRosterChanged;
        }
        _networkSubscribed = false;
        _network = null;
    }

    private bool IsClientInLobby()
    {
        return _network != null && _network.IsClient && _network.IsInRoomLobby &&
            SceneManager.GetActiveScene().name == LobbySceneName;
    }

    private bool IsHostInLobby()
    {
        return _network != null && _network.IsHost && _network.IsInRoomLobby &&
            SceneManager.GetActiveScene().name == LobbySceneName;
    }

    private void HandleNetworkStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.Lobby) return;
        if (_network == null) return;
        if (_network.IsClient)
        {
            RequestHostLayout();
        }
        else if (_network.IsHost)
        {
            BroadcastLayout();
        }
    }

    private void HandleRosterChanged()
    {
        if (_network == null) return;
        if (_network.IsHost && _network.IsInRoomLobby &&
            SceneManager.GetActiveScene().name == LobbySceneName)
        {
            BroadcastLayout();
        }
    }

    private void RequestHostLayout()
    {
        if (_network == null || !_network.IsClient || !_network.IsInRoomLobby) return;
        if (SceneManager.GetActiveScene().name != LobbySceneName) return;
        if (Time.unscaledTime < _nextLayoutRequestTime) return;
        _nextLayoutRequestTime = Time.unscaledTime + LayoutRequestInterval;
        _network.SendToHost(NetMessageId.RangeLayoutRequest,
            NetProtocol.EncodeRangeLayoutRequest());
    }

    private void HandleHostPacket(NetworkParticipant participant, NetPacket packet)
    {
        if (participant == null || packet == null ||
            packet.Type != NetMessageId.RangeLayoutRequest ||
            _network == null || !_network.IsHost || !_network.IsInRoomLobby ||
            SceneManager.GetActiveScene().name != LobbySceneName)
        {
            return;
        }
        if (!NetProtocol.TryDecodeRangeLayoutRequest(packet.Payload, 0, packet.Payload.Length))
        {
            return;
        }
        BroadcastLayout();
    }

    private void HandleClientPacket(NetPacket packet)
    {
        if (packet == null || _network == null || !_network.IsClient ||
            !_network.IsInRoomLobby || SceneManager.GetActiveScene().name != LobbySceneName)
        {
            return;
        }
        if (packet.Type == NetMessageId.RangeTargetState)
        {
            HandleClientTargetState(packet);
            return;
        }
        if (packet.Type != NetMessageId.RangeLayoutUpdate)
        {
            return;
        }
        if (!NetProtocol.TryDecodeRangeLayout(packet.Payload, 0, packet.Payload.Length,
                out NetRangeLayoutMessage message))
        {
            return;
        }
        List<RangeTargetEditData> layout = new List<RangeTargetEditData>();
        for (int i = 0; i < message.Targets.Length; i++)
        {
            NetRangeTargetLayout source = message.Targets[i];
            if (source == null) continue;
            layout.Add(new RangeTargetEditData
            {
                Name = source.Name,
                Health = source.Health,
                MoveAxis = source.MoveAxis,
                MoveDistance = source.MoveDistance,
                MoveSpeed = source.MoveSpeed,
                AutoWander = source.AutoWander,
                ReverseOnObstacle = source.ReverseOnObstacle,
                PlacementDistance = source.PlacementDistance,
                FallAngle = source.FallAngle,
                FallDuration = source.FallDuration,
                DeathDuration = source.DeathDuration,
                StandUpDuration = source.StandUpDuration
            });
        }
        ApplyLayout(layout);
    }

    private void TickTargetStateBroadcast()
    {
        if (_network == null || !_network.IsHost || !_network.IsInRoomLobby)
        {
            return;
        }
        _targetStateBroadcastTimer += Time.unscaledDeltaTime;
        if (_targetStateBroadcastTimer < TargetStateBroadcastInterval)
        {
            return;
        }
        _targetStateBroadcastTimer = 0f;
        IReadOnlyList<RangeTargetCtrl> targets = GetTargets();
        NetRangeTargetState[] states = new NetRangeTargetState[targets.Count];
        for (int i = 0; i < targets.Count; i++)
        {
            RangeTargetCtrl target = targets[i];
            if (!target)
            {
                continue;
            }
            CharacterHealth health = target.GetComponent<CharacterHealth>();
            ushort value = health
                ? (ushort)Mathf.Clamp(Mathf.RoundToInt(health.CurrentHealth), 0, ushort.MaxValue)
                : (ushort)0;
            states[i] = new NetRangeTargetState(i, target.transform.position,
                target.transform.rotation, value);
        }
        _network.BroadcastToParticipants(NetMessageId.RangeTargetState,
            NetProtocol.EncodeRangeTargetState(new NetRangeTargetStateMessage(states)));
    }

    private void HandleClientTargetState(NetPacket packet)
    {
        if (_restoringLayout)
        {
            return;
        }
        if (!NetProtocol.TryDecodeRangeTargetState(packet.Payload, 0, packet.Payload.Length,
                out NetRangeTargetStateMessage message))
        {
            return;
        }
        IReadOnlyList<RangeTargetCtrl> targets = GetTargets();
        if (targets.Count != message.States.Length)
        {
            RequestHostLayout();
            return;
        }
        for (int i = 0; i < message.States.Length; i++)
        {
            NetRangeTargetState state = message.States[i];
            if (state == null || state.TargetIndex < 0 || state.TargetIndex >= targets.Count)
            {
                continue;
            }
            RangeTargetCtrl target = targets[state.TargetIndex];
            if (!target)
            {
                continue;
            }
            target.SetNetworkMirror(true);
            target.ApplyNetworkState(state.Position, state.Rotation, state.Health);
        }
    }

    private void BroadcastLayout(RangeTargetCtrl excluded = null)
    {
        if (!IsHostInLobby()) return;
        List<RangeTargetEditData> layout = BuildLayoutData(excluded);
        NetRangeTargetLayout[] targets = new NetRangeTargetLayout[layout.Count];
        for (int i = 0; i < layout.Count; i++)
        {
            RangeTargetEditData source = layout[i];
            targets[i] = new NetRangeTargetLayout(
                source.Name,
                source.Health,
                source.MoveAxis,
                source.MoveDistance,
                source.MoveSpeed,
                source.AutoWander,
                source.ReverseOnObstacle,
                source.PlacementDistance,
                source.FallAngle,
                source.FallDuration,
                source.DeathDuration,
                source.StandUpDuration);
        }
        byte[] payload = NetProtocol.EncodeRangeLayout(new NetRangeLayoutMessage(targets));
        _network.BroadcastToParticipants(NetMessageId.RangeLayoutUpdate, payload);
    }

    public string NextDefaultName()
    {
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<RangeTargetCtrl> targets = GetTargets();
        for (int i = 0; i < targets.Count; i++) names.Add(targets[i].DisplayName);
        int index = 1;
        while (names.Contains("训练标靶" + index)) index++;
        return "训练标靶" + index;
    }

    public void Close(RangeTargetManagerPanel panel)
    {
        Session session = FindSession(panel);
        session?.Close();
    }

    public void NotifyPanelDestroyed(RangeTargetManagerPanel panel)
    {
        Session session = FindSession(panel);
        if (session != null) FinishSession(session, false);
    }

    private Session FindSession(RangeTargetManagerPanel panel)
    {
        if (!panel) return null;
        foreach (KeyValuePair<GameObject, Session> entry in _sessions)
            if (entry.Value.Panel == panel) return entry.Value;
        return null;
    }

    private void FinishSession(Session session, bool destroyPanel)
    {
        if (session == null) return;
        if (session.Interactor) _sessions.Remove(session.Interactor);
        session.Dispose(destroyPanel);
    }

    private void CloseAll()
    {
        _sessionKeys.Clear();
        foreach (KeyValuePair<GameObject, Session> entry in _sessions)
            _sessionKeys.Add(entry.Key);
        for (int i = 0; i < _sessionKeys.Count; i++)
            if (_sessions.TryGetValue(_sessionKeys[i], out Session session))
                FinishSession(session, true);
        _sessions.Clear();
    }

    private static bool IsLocallyControlled(GameObject interactor)
    {
        if (!interactor) return false;
        PlayerControlAuthorityCtrl authority =
            interactor.GetComponent<PlayerControlAuthorityCtrl>();
        return !authority || authority.IsLocallyControlled;
    }

    private sealed class Session
    {
        private readonly RangeTargetManagerInteraction _owner;
        private readonly GameplayModalSession _modal;
        private bool _disposed;

        public GameObject Interactor { get; }
        public RangeTargetManagerPanel Panel { get; private set; }

        public Session(RangeTargetManagerInteraction owner, GameObject interactor,
            RangeTargetManagerPanel panel)
        {
            _owner = owner;
            Interactor = interactor;
            Panel = panel;
            _modal = new GameplayModalSession(this, interactor);
        }

        public void Open()
        {
            _modal.Acquire();
            Panel.Open(_owner);
        }

        public void Close()
        {
            if (_disposed) return;
            _owner.FinishSession(this, true);
        }

        public void Dispose(bool destroyPanel)
        {
            if (_disposed) return;
            _disposed = true;
            _modal.Release();
            RangeTargetManagerPanel panel = Panel;
            Panel = null;
            if (destroyPanel && panel) UnityEngine.Object.Destroy(panel.gameObject);
        }
    }

    private void ResolveSceneReferences()
    {
        if (!_shootingRange)
        {
            GameObject root = GameObject.Find("ShootingRange");
            if (root) _shootingRange = root.transform;
        }
        if (_shootingRange && !_lineShooting) _lineShooting = FindChild(_shootingRange, "LineShooting");
        if (_shootingRange && !_lineLimit) _lineLimit = FindChild(_shootingRange, "LineLimit");
    }

    private static Transform FindChild(Transform root, string childName)
    {
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
            if (children[i].name == childName) return children[i];
        return null;
    }

    private bool TryGetMovementBoundsInterval(out float minimum, out float maximum)
    {
        minimum = 0f;
        maximum = 0f;
        if (!_targetMovementBounds || !_targetMovementBounds.enabled || !_lineShooting)
            return false;

        if (!TryGetBoundsProjectionInterval(
            _lineShooting.right.normalized,
            _lineShooting.position,
            out minimum,
            out maximum) || maximum < 0f)
            return false;
        minimum = Mathf.Max(0f, minimum);
        return maximum >= minimum;
    }

    private bool TryGetBoundsProjectionInterval(
        Vector3 direction,
        Vector3 origin,
        out float minimum,
        out float maximum)
    {
        minimum = 0f;
        maximum = 0f;
        if (!_targetMovementBounds || !_targetMovementBounds.enabled ||
            direction.sqrMagnitude <= 0.0001f)
            return false;

        direction.Normalize();
        Transform boundsTransform = _targetMovementBounds.transform;
        Vector3 halfSize = _targetMovementBounds.size * 0.5f;
        minimum = float.PositiveInfinity;
        maximum = float.NegativeInfinity;
        for (int x = -1; x <= 1; x += 2)
        {
            for (int y = -1; y <= 1; y += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 localCorner = _targetMovementBounds.center +
                        Vector3.Scale(halfSize, new Vector3(x, y, z));
                    Vector3 worldCorner = boundsTransform.TransformPoint(localCorner);
                    float projection = Vector3.Dot(worldCorner - origin, direction);
                    minimum = Mathf.Min(minimum, projection);
                    maximum = Mathf.Max(maximum, projection);
                }
            }
        }
        return maximum >= minimum;
    }
}

[Serializable]
public struct RangeTargetEditData
{
    public string Name;
    public float Health;
    public RangeTargetMoveAxis MoveAxis;
    public float MoveDistance;
    public float MoveSpeed;
    public bool AutoWander;
    public bool ReverseOnObstacle;
    public float PlacementDistance;
    public float FallAngle;
    public float FallDuration;
    public float DeathDuration;
    public float StandUpDuration;
}
