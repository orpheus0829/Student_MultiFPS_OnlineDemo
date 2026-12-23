using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum PlayerSpawnZoneMode
{
    [InspectorName("AI 玩家复活区")] Ai = 0,
    [InspectorName("玩家复活区")] Player = 1,
    [InspectorName("单人模式复活点")] Solo = 2,
    [InspectorName("正式团队复活区")] Team = 3
}

public enum PlayerSpawnControlMode
{
    [InspectorName("正式对局注入")] MatchManaged = 0,
    [InspectorName("测试用自生成")] TestLocal = 1
}

public enum AICharacterModel
{
    [InspectorName("随机模型")] Random = 0,
    [InspectorName("安比")] Anbi = 1,
    [InspectorName("艾莲")] Ellen = 2,
    [InspectorName("朱鸢")] ZhuYuan = 3,
    [InspectorName("女主")] Belle = 4
}

[Serializable]
public sealed class AISpawnDefinition
{
    [SerializeField, InspectorName("角色模型")] private AICharacterModel _model;
    [SerializeField, InspectorName("AI 难度")] private AIDifficulty _difficulty = AIDifficulty.Normal;

    public AICharacterModel Model { get { return _model; } }
    public AIDifficulty Difficulty { get { return _difficulty; } }
}

[DisallowMultipleComponent]
public sealed class PlayerSpawnZone : MonoBehaviour
{
    private const string DefaultAiPrefabResourceId = "character.ai_player.prefab";

    private sealed class RespawnRequest
    {
        public PlayerLifeCtrl Life;
        public float RemainingTime;
        public int QueueOrder;
    }

    public event Action<CharacterHealth, int> Spawned;
    [Header("区域")]
    [SerializeField, InspectorName("复活区模式")] private PlayerSpawnZoneMode _mode;
    [SerializeField, InspectorName("控制方式")] private PlayerSpawnControlMode _controlMode =
        PlayerSpawnControlMode.TestLocal;
    [SerializeField, InspectorName("区域尺寸")] private Vector3 _size = new Vector3(10f, 3f, 10f);
    [SerializeField, InspectorName("地面层")] private LayerMask _groundMask = ~0;
    [SerializeField, Min(0f), InspectorName("离地高度")] private float _groundOffset = 0.15f;
    [SerializeField, Min(0), InspectorName("对局槽位起始编号")]
    private int _matchSlotOffset;
    [SerializeField, InspectorName("队伍编号（-1 接受任意队伍）")] private int _team = -1;

    [Header("复活保护发放")]
    [SerializeField, InspectorName("保护泡泡预制体")]
    private GameObject _spawnProtectionVisualPrefab;

    [Header("AI 玩家")]
    [SerializeField, InspectorName("AI 玩家预制体资源 ID")]
    private string _aiPrefabResourceId = DefaultAiPrefabResourceId;
    [SerializeField, Min(0), InspectorName("同时存活的 AI 数量")] private int _aiCount = 4;
    [SerializeField, InspectorName("逐个人机配置")]
    private List<AISpawnDefinition> _aiDefinitions = new List<AISpawnDefinition>();
    private readonly HashSet<GameObject> _instances = new HashSet<GameObject>();
    private readonly Dictionary<CharacterHealth, GameObject> _living =
        new Dictionary<CharacterHealth, GameObject>();
    private readonly List<RespawnRequest> _respawnQueue = new List<RespawnRequest>();
    private int _nextRespawnOrder;
    private ResourceMgr _resources;
    private bool _isClosing;
    private bool _matchControlActive;
    private bool _testModeSuspended;
    private int _nextNameIndex;
    private readonly HashSet<int> _managedSlots = new HashSet<int>();

    public PlayerSpawnZoneMode Mode
    {
        get { return _mode; }
    }

    public int MatchSlotOffset { get { return _matchSlotOffset; } }
    public PlayerSpawnControlMode ControlMode { get { return _controlMode; } }
    public int Team { get { return _team; } }
    public int ManagedSlotCount { get { return _managedSlots.Count; } }
    public GameObject SpawnProtectionVisualPrefab
    {
        get { return _spawnProtectionVisualPrefab; }
    }

    public bool OwnsMatchSlot(int slot)
    {
        if (slot < _matchSlotOffset)
        {
            return false;
        }

        if (_matchControlActive)
        {
            return _managedSlots.Contains(slot);
        }

        int capacity = _mode == PlayerSpawnZoneMode.Ai ? Mathf.Max(1, _aiCount) : 1;
        return slot < _matchSlotOffset + capacity;
    }

    private void Start()
    {
        if (GameplaySimulation.IsReplay(this))
        {
            return;
        }
        if (_controlMode != PlayerSpawnControlMode.TestLocal ||
            _mode != PlayerSpawnZoneMode.Ai)
        {
            return;
        }

        _resources = ResourceMgr.instance;
        for (int i = 0; i < _aiCount; i++)
        {
            AISpawnDefinition definition = GetDefinition(i);
            MatchSlotConfig slot = new MatchSlotConfig(
                _matchSlotOffset + i,
                0,
                string.Empty,
                true,
                false,
                ResolveTestModelId(definition),
                definition.Difficulty);
            SpawnAi(slot);
        }
    }

    private void Update()
    {
        if (_respawnQueue.Count == 0 || _isClosing ||
            !GameplaySimulation.BeginStep(this, nameof(Update)))
        {
            return;
        }

        float deltaTime = Mathf.Max(0f, GameplaySimulation.DeltaTime(this));
        for (int i = _respawnQueue.Count - 1; i >= 0; i--)
        {
            RespawnRequest request = _respawnQueue[i];
            PlayerLifeCtrl life = request != null ? request.Life : null;
            if (!life || !life.IsDead || !life.AutoRespawnEnabled ||
                life.SpawnZone != this)
            {
                RemoveRespawnAt(i);
                continue;
            }

            request.RemainingTime = Mathf.Max(0f, request.RemainingTime - deltaTime);
            if (request.RemainingTime > 0f)
            {
                continue;
            }

            RemoveRespawnAt(i);
            life.TryRespawnFromSpawnZone(this);
        }
    }

    private void OnDestroy()
    {
        _isClosing = true;
        ClearRespawns();
        foreach (GameObject instance in _instances)
        {
            if (instance)
            {
                _resources?.ReleaseInstance(instance);
            }
        }
        _living.Clear();
        _instances.Clear();
    }

    public bool TryGetRandomPosition(out Vector3 position)
    {
        if (_size == Vector3.zero)
        {
            position = transform.position;
            return true;
        }

        Vector3 local = new Vector3(
            GameplaySimulation.Range(this, -_size.x * 0.5f, _size.x * 0.5f),
            0f,
            GameplaySimulation.Range(this, -_size.z * 0.5f, _size.z * 0.5f));
        Vector3 candidate = transform.TransformPoint(local);
        float navMeshRange = Mathf.Max(4f, _size.y + 2f);
        if (NavMesh.SamplePosition(
            candidate,
            out NavMeshHit navMeshHit,
            navMeshRange,
            NavMesh.AllAreas))
        {
            position = navMeshHit.position + Vector3.up * _groundOffset;
            return true;
        }

        Vector3 origin = candidate + Vector3.up * (_size.y * 0.5f + 2f);
        float length = Mathf.Max(5f, _size.y + 4f);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down,
            length, _groundMask, QueryTriggerInteraction.Ignore);
        float closestDistance = float.PositiveInfinity;
        Vector3 groundPoint = Vector3.zero;
        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.normal.y < 0.5f ||
                hit.collider.GetComponentInParent<CharacterHealth>())
            {
                continue;
            }

            if (hit.distance < closestDistance)
            {
                closestDistance = hit.distance;
                groundPoint = hit.point;
            }
        }

        if (closestDistance < float.PositiveInfinity)
        {
            position = groundPoint + Vector3.up * _groundOffset;
            return true;
        }

        position = candidate;
        return false;
    }

    public bool Contains(Vector3 worldPosition)
    {
        Vector3 localPosition = transform.InverseTransformPoint(worldPosition);
        Vector3 halfSize = _size * 0.5f;
        return Mathf.Abs(localPosition.x) <= halfSize.x &&
            Mathf.Abs(localPosition.y) <= halfSize.y &&
            Mathf.Abs(localPosition.z) <= halfSize.z;
    }

    public bool Accepts(MatchSlotConfig slot, ModeKind mode)
    {
        if (slot == null || _controlMode != PlayerSpawnControlMode.MatchManaged)
        {
            return false;
        }
        if (_mode == PlayerSpawnZoneMode.Solo)
        {
            return mode == ModeKind.Solo;
        }
        if (_mode == PlayerSpawnZoneMode.Team)
        {
            return mode != ModeKind.Solo && _team >= 0 && slot.Team == _team;
        }
        if (_team >= 0 && slot.Team != _team)
        {
            return false;
        }

        return slot.IsAI
            ? _mode == PlayerSpawnZoneMode.Ai
            : _mode == PlayerSpawnZoneMode.Player;
    }

    public bool CanInject(MatchSlotConfig slot, ModeKind mode)
    {
        if (!Accepts(slot, mode))
        {
            return false;
        }

        return _managedSlots.Contains(slot.Slot) ||
            _mode != PlayerSpawnZoneMode.Solo || _managedSlots.Count == 0;
    }

    public bool BeginMatchControl()
    {
        if (_controlMode != PlayerSpawnControlMode.MatchManaged)
        {
            return false;
        }

        _matchControlActive = true;
        _managedSlots.Clear();
        _resources = ResourceMgr.instance;
        return true;
    }

    public void SuspendTestMode()
    {
        if (_controlMode != PlayerSpawnControlMode.TestLocal || _testModeSuspended)
        {
            return;
        }

        _testModeSuspended = true;
        ReleaseAllInstances();
    }

    public void EndMatchControl()
    {
        ClearRespawns();
        if (!_matchControlActive)
        {
            return;
        }

        _matchControlActive = false;
        _managedSlots.Clear();
        ReleaseAllInstances();
    }

    public bool EnqueueRespawn(PlayerLifeCtrl life, float delay)
    {
        if (_isClosing || !life || !life.IsDead || !life.AutoRespawnEnabled ||
            life.SpawnZone != this)
        {
            return false;
        }

        float remaining = Mathf.Max(0f, delay);
        RespawnRequest request = FindRespawn(life);
        if (request == null)
        {
            request = new RespawnRequest { Life = life, QueueOrder = _nextRespawnOrder++ };
            _respawnQueue.Add(request);
        }
        else if (request.RemainingTime == remaining)
        {
            return true;
        }
        request.RemainingTime = remaining;
        life.NotifyRespawnScheduleChanged();
        return true;
    }

    public bool HasRespawnRequest(PlayerLifeCtrl life)
    {
        return GetRespawnRemaining(life) >= 0f;
    }

    public float GetRespawnRemaining(PlayerLifeCtrl life)
    {
        return FindRespawn(life)?.RemainingTime ?? -1f;
    }

    public int GetRespawnQueueOrder(PlayerLifeCtrl life)
    {
        return FindRespawn(life)?.QueueOrder ?? -1;
    }

    private RespawnRequest FindRespawn(PlayerLifeCtrl life)
    {
        for (int i = 0; i < _respawnQueue.Count; i++)
        {
            RespawnRequest request = _respawnQueue[i];
            if (request != null && request.Life == life)
            {
                return request;
            }
        }

        return null;
    }

    public void CancelRespawn(PlayerLifeCtrl life)
    {
        if (!life)
        {
            return;
        }

        for (int i = _respawnQueue.Count - 1; i >= 0; i--)
        {
            if (_respawnQueue[i] == null || _respawnQueue[i].Life == life)
            {
                RemoveRespawnAt(i);
            }
        }
    }

    public bool RestoreRespawnRequest(PlayerLifeCtrl life, float remainingTime)
    {
        if (_isClosing || !life || !life.IsDead || !life.AutoRespawnEnabled || life.SpawnZone != this)
        {
            return false;
        }

        CancelRespawn(life);
        return EnqueueRespawn(life, remainingTime);
    }

    private void RemoveRespawnAt(int index)
    {
        PlayerLifeCtrl life = _respawnQueue[index]?.Life;
        _respawnQueue.RemoveAt(index);
        if (life && life.SpawnZone == this) life.NotifyRespawnScheduleChanged();
    }

    private void ClearRespawns()
    {
        for (int i = _respawnQueue.Count - 1; i >= 0; i--)
        {
            RemoveRespawnAt(i);
        }
    }

    public bool InjectSpawn(MatchSlotConfig slot, ModeKind mode)
    {
        if (!_matchControlActive || !CanInject(slot, mode))
        {
            return false;
        }

        if (!_managedSlots.Add(slot.Slot))
        {
            return true;
        }
        if (slot.IsAI)
        {
            SpawnAi(slot);
        }
        return true;
    }

    public bool TryPlace(CharacterHealth actor)
    {
        if (!actor)
        {
            return false;
        }

        TryGetRandomPosition(out Vector3 position);
        CharacterController controller = actor.GetComponent<CharacterController>();
        if (controller)
        {
            controller.enabled = false;
        }
        actor.transform.SetPositionAndRotation(position, transform.rotation);
        if (controller)
        {
            controller.enabled = true;
        }
        return true;
    }

    public bool GrantSpawnProtection(
        CharacterHealth actor,
        SpawnProtectionPolicy policy)
    {
        if (!actor || !policy.Enabled || !_spawnProtectionVisualPrefab)
        {
            return false;
        }
        if (!actor.TryGetComponent(out PlayerSpawnProtectionCtrl protection))
        {
            Debug.LogError($"{actor.name} 缺少出生保护控制器，无法由 {name} 发放泡泡。", actor);
            return false;
        }

        return protection.Grant(this, policy, _spawnProtectionVisualPrefab);
    }

    public void ConfigureSoloPoint()
    {
        _mode = PlayerSpawnZoneMode.Solo;
        _controlMode = PlayerSpawnControlMode.MatchManaged;
        _size = new Vector3(0.6f, 1f, 0.6f);
        _team = -1;
        _aiCount = 0;
        _aiDefinitions.Clear();
    }

    public void ConfigureFallbackPoint(int matchSlot)
    {
        ConfigureSoloPoint();
        _matchSlotOffset = Mathf.Max(0, matchSlot);
        _size = Vector3.zero;
        _groundOffset = 0f;
    }

    public void ConfigureSpawnProtectionVisual(GameObject visualPrefab)
    {
        _spawnProtectionVisualPrefab = visualPrefab;
    }

    public void ConfigureMatchZone(
        PlayerSpawnZoneMode mode,
        int team,
        int matchSlotOffset,
        Vector3 size)
    {
        _mode = mode;
        _controlMode = PlayerSpawnControlMode.MatchManaged;
        _team = Mathf.Max(-1, team);
        _matchSlotOffset = Mathf.Max(0, matchSlotOffset);
        _size = size;
        _aiPrefabResourceId = DefaultAiPrefabResourceId;
        _aiCount = 0;
        _aiDefinitions.Clear();
    }

    private async void SpawnAi(MatchSlotConfig slot)
    {
        string prefabResourceId = ResolveAiPrefabResourceId();
        if (_isClosing || _testModeSuspended ||
            (_mode != PlayerSpawnZoneMode.Ai &&
            _mode != PlayerSpawnZoneMode.Solo &&
            _mode != PlayerSpawnZoneMode.Team) ||
            string.IsNullOrWhiteSpace(prefabResourceId))
        {
            return;
        }

        TryGetRandomPosition(out Vector3 position);
        GameObject instance = null;
        try
        {
            instance = await _resources.InstantiateAsync(
                prefabResourceId, position, transform.rotation);
        }
        catch (Exception exception)
        {
            Debug.LogError($"{name} 生成 AI 玩家失败：{exception}", this);
            return;
        }

        if (!instance)
        {
            Debug.LogError($"{name} 找不到 AI 玩家资源 {prefabResourceId}。", this);
            return;
        }
        if (!IsSpawnRequestActive(slot))
        {
            _resources.ReleaseInstance(instance);
            return;
        }

        CharacterHealth health = instance.GetComponent<CharacterHealth>();
        PlayerLifeCtrl life = instance.GetComponent<PlayerLifeCtrl>();
        AIPlayerCtrl aiCtrl = instance.GetComponent<AIPlayerCtrl>();
        PlayerCharacterModelCtrl models = instance.GetComponent<PlayerCharacterModelCtrl>();
        if (!health || !life || !aiCtrl || !models)
        {
            Debug.LogError($"{name} 的 AI 玩家预制体缺少生命、模型或 AI 马夫。", instance);
            _resources.ReleaseInstance(instance);
            return;
        }

        aiCtrl.SetDifficulty(slot.Difficulty);
        string modelId = ResolveModelId(models, slot.ModelId);
        if (!string.IsNullOrWhiteSpace(modelId))
        {
            await models.SwitchModelAsync(modelId);
        }
        if (!instance || !IsSpawnRequestActive(slot))
        {
            if (instance)
            {
                _resources.ReleaseInstance(instance);
            }
            return;
        }

        _instances.Add(instance);
        _living.Add(health, instance);
        life.BindSpawnZone(this);
        PlayerInfo info = instance.GetComponent<PlayerInfo>();
        if (info)
        {
            string displayName = string.IsNullOrWhiteSpace(slot.DisplayName)
                ? "AI 玩家 " + (++_nextNameIndex)
                : slot.DisplayName;
            info.SetPlayerName(displayName);
        }
        Spawned?.Invoke(health, slot.Slot);
    }

    private string ResolveAiPrefabResourceId()
    {
        if (!string.IsNullOrWhiteSpace(_aiPrefabResourceId))
        {
            return _aiPrefabResourceId;
        }

        if (_controlMode == PlayerSpawnControlMode.MatchManaged)
        {
            Debug.LogWarning(
                $"{name} 未配置 AI 玩家预制体资源 ID，正式对局将使用默认资源 " +
                $"{DefaultAiPrefabResourceId}。",
                this);
            return DefaultAiPrefabResourceId;
        }

        return string.Empty;
    }

    private bool IsSpawnRequestActive(MatchSlotConfig slot)
    {
        if (_isClosing || _testModeSuspended)
        {
            return false;
        }
        if (_controlMode != PlayerSpawnControlMode.MatchManaged)
        {
            return true;
        }

        return _matchControlActive && slot != null &&
            _managedSlots.Contains(slot.Slot);
    }

    private AISpawnDefinition GetDefinition(int slotIndex)
    {
        if (slotIndex >= 0 && slotIndex < _aiDefinitions.Count &&
            _aiDefinitions[slotIndex] != null)
        {
            return _aiDefinitions[slotIndex];
        }

        return new AISpawnDefinition();
    }

    private static string ResolveModelId(PlayerCharacterModelCtrl models, string configuredModelId)
    {
        if (!string.IsNullOrWhiteSpace(configuredModelId))
        {
            return configuredModelId;
        }
        if (!models || models.ModelCount <= 0)
        {
            return string.Empty;
        }

        return models.GetModelId(UnityEngine.Random.Range(0, models.ModelCount));
    }

    private static string ResolveTestModelId(AISpawnDefinition definition)
    {
        switch (definition.Model)
        {
            case AICharacterModel.Anbi:
                return "character.anbi";
            case AICharacterModel.Ellen:
                return "character.ellen";
            case AICharacterModel.ZhuYuan:
                return "character.zhuyuan";
            case AICharacterModel.Belle:
                return "character.belle";
        }
        return string.Empty;
    }

    private void OnValidate()
    {
        _aiCount = Mathf.Max(0, _aiCount);
        _matchSlotOffset = Mathf.Max(0, _matchSlotOffset);
        if (_aiDefinitions == null)
        {
            _aiDefinitions = new List<AISpawnDefinition>();
        }

        while (_aiDefinitions.Count < _aiCount)
        {
            _aiDefinitions.Add(new AISpawnDefinition());
        }
        while (_aiDefinitions.Count > _aiCount)
        {
            _aiDefinitions.RemoveAt(_aiDefinitions.Count - 1);
        }
    }

    private void ReleaseAllInstances()
    {
        ClearRespawns();
        foreach (GameObject instance in _instances)
        {
            if (instance)
            {
                _resources?.ReleaseInstance(instance);
            }
        }

        _living.Clear();
        _instances.Clear();
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = _mode == PlayerSpawnZoneMode.Ai
            ? new Color(1f, 0.35f, 0.2f, 0.75f)
            : _mode == PlayerSpawnZoneMode.Solo
                ? new Color(0.35f, 1f, 0.45f, 0.85f)
                : new Color(0.25f, 0.75f, 1f, 0.75f);
        Matrix4x4 previous = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(Vector3.zero, _size);
        Gizmos.matrix = previous;
    }
}
