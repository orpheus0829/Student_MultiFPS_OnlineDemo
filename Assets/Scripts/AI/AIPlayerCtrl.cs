using System;
using UnityEngine;
using UnityEngine.AI;
using Unity.Profiling;

[DefaultExecutionOrder(-50)]
[DisallowMultipleComponent]
public sealed class AIPlayerCtrl : MonoBehaviour, IAIDifficultyControl, ISignalDecisionReceiver
{
    private static readonly ProfilerMarker ThrowableAimMarker =
        new ProfilerMarker("GunDemo.AI.ThrowableAim");
    private const float ModeInteractionRadius = 3.5f;
    private const float ModeInteractionRetryInterval = 0.25f;
    private const float WorldInteractionRetryInterval = 0.35f;
    private const float WorldInteractionProgressTimeout = 2.5f;
    private const float WorldInteractionRetryCooldown = 4f;
    private const float WorldInteractionProgressDistance = 0.35f;
    private static readonly System.Collections.Generic.List<AIPlayerCtrl> ActiveAI =
        new System.Collections.Generic.List<AIPlayerCtrl>();
    [Header("AI 身份")]
    [SerializeField, InspectorName("初始难度")] private AIDifficulty _difficulty = AIDifficulty.Normal;

    [Header("原生视角")]
    [SerializeField, InspectorName("默认使用第三人称")]
    private bool _startsInThirdPerson = true;

    [Header("导航与感知")]
    [SerializeField, Min(3f), InspectorName("巡逻半径")] private float _patrolRadius = 18f;
    [SerializeField, Min(3f), InspectorName("掩体搜索半径")] private float _coverSearchRadius = 14f;
    [SerializeField, InspectorName("掩体障碍层")] private LayerMask _coverMask = ~0;
    [SerializeField, InspectorName("视线遮挡层")] private LayerMask _sightMask = ~0;

    private readonly AIDecisionCore _decision = new AIDecisionCore();
    private readonly AIBehaviors _behaviors = new AIBehaviors();
    private readonly System.Collections.Generic.Dictionary<int, float> _ignoredWorldInteractions =
        new System.Collections.Generic.Dictionary<int, float>();
    private readonly System.Collections.Generic.Dictionary<int, int> _worldInteractionFailureCounts =
        new System.Collections.Generic.Dictionary<int, int>();
    private AICoverEvaluator _coverEvaluator;
    private NavMeshPath _patrolPath;
    private NavMeshPath _interactionPath;
    private PlayerActionCtrl _actionCtrl;
    private PlayerOperationRouter _operations;
    private PlayerLifeCtrl _lifeCtrl;
    private PlayerMoveCtrl _moveCtrl;
    private PlayerAimCtrl _aimCtrl;
    private WeaponCombatCtrl _combatCtrl;
    private PlayerMeleeCombatCtrl _meleeCombatCtrl;
    private WeaponActionCtrl _weaponActionCtrl;
    private PlayerWeaponInventoryCtrl _inventory;
    private PlayerThrowableCtrl _throwableCtrl;
    private PlayerThrowableStatusCtrl _throwableStatus;
    private FirstPersonCameraCtrl _cameraCtrl;
    private CharacterHealth _health;
    private BombInteractCtrl _bombInteractCtrl;
    private PlayerInteractionCtrl _interactionCtrl;
    private AIWorldModel _world;
    private AISignalDecisionMemory _signalMemory;
    private PlayerControlAuthorityCtrl _authority;
    private AIAimActuator _aimActuator;
    private AIFireActuator _fireActuator;
    private AIMotionActuator _motionActuator;
    private AIDifficultyProfile _profile;
    private AIIntent _intent;
    private Vector3 _patrolPoint;
    private Vector3 _coverPoint;
    private Vector3 _coverPeekPoint;
    private Vector3 _coverThreatPosition;
    private CharacterHealth _coverThreat;
    private float _nextCoverEvaluation;
    private float _lastCoverEvaluation = float.NegativeInfinity;
    private float _lastObservedDamageTime = float.NegativeInfinity;
    private float _nextModeInteractionAttempt;
    private float _modeInteractionRecoveryUntil;
    private float _nextWorldInteractionScan;
    private float _nextWorldInteractionAttempt;
    private float _nextWorldInteractionPathCheck;
    private float _worldInteractionLastProgressTime;
    private float _worldInteractionBestDistance;
    private bool _hasCover;
    private bool _isHoldingInteract;
    private int _modeInteractionFailures;
    private Vector3 _modeInteractionRecoveryPoint;
    private Vector3 _worldInteractionApproachPoint;
    private WorldInteractable _worldInteractionTarget;
    private IAIModePatchSession _modePatchSession;
    private bool _aiThrowableHeld;
    private GJInputAction _aiThrowableAction;
    private float _aiThrowableReleaseTime;
    private Vector3 _aiThrowableAim;
    private float _nextAiThrowableDecision;
    private float _nextThrowableAimSearchTime;

    public AIDifficulty Difficulty { get { return _difficulty; } }
    public AIDifficultyProfile Profile { get { return _profile; } }
    public bool IsAlive { get { return _health && !_health.IsDead; } }
    public PlayerInfo Info { get { return _health ? _health.PlayerInfo : null; } }
    public AIBehaviorId CurrentBehavior { get { return _decision.Current; } }
    public AITrackedTarget Target { get { return _world != null ? _world.CurrentTarget : null; } }
    public float RecentDamagePressure
    {
        get { return _world != null ? _world.RecentDamagePressure : 0f; }
    }
    public float TimeSinceDamaged
    {
        get { return _world != null ? _world.TimeSinceDamaged : float.PositiveInfinity; }
    }
    public AIIntent CurrentIntent { get { return _intent; } }
    public PlayerInfo SignalIdentity { get { return Info; } }
    public bool CanReceiveSignals
    {
        get { return isActiveAndEnabled && IsAlive && (!_authority || _authority.IsAIControlled); }
    }
    public int SignalDecisionCount { get { return _signalMemory != null ? _signalMemory.Count : 0; } }
    public string FirePhase { get { return _fireActuator != null ? _fireActuator.PhaseName : "None"; } }
    public int StuckRecoveryCount
    {
        get { return _motionActuator != null ? _motionActuator.StuckRecoveryCount : 0; }
    }
    public int PathFailureCount
    {
        get { return _motionActuator != null ? _motionActuator.PathFailureCount : 0; }
    }

    public event Action<AIDifficulty> DifficultyChanged;
    public event Action<AIBehaviorId> BehaviorChanged;

    public static System.Collections.Generic.IReadOnlyList<AIPlayerCtrl> All
    {
        get { return ActiveAI; }
    }

    private void Awake()
    {
        _coverEvaluator = new AICoverEvaluator();
        _patrolPath = new NavMeshPath();
        _interactionPath = new NavMeshPath();
        TryGetComponent(out _actionCtrl);
        TryGetComponent(out _lifeCtrl);
        TryGetComponent(out _moveCtrl);
        TryGetComponent(out _aimCtrl);
        TryGetComponent(out _combatCtrl);
        TryGetComponent(out _meleeCombatCtrl);
        TryGetComponent(out _weaponActionCtrl);
        TryGetComponent(out _inventory);
        TryGetComponent(out _throwableCtrl);
        TryGetComponent(out _throwableStatus);
        TryGetComponent(out _health);
        if (!TryGetComponent(out _interactionCtrl))
        {
            _interactionCtrl = gameObject.AddComponent<PlayerInteractionCtrl>();
        }
        _cameraCtrl = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        if (!_actionCtrl || !_moveCtrl || !_aimCtrl || !_combatCtrl ||
            !_weaponActionCtrl || !_inventory || !_cameraCtrl || !_health)
        {
            Debug.LogError($"{name} 的 AI 操控脚本缺少玩家共用功能组件。", this);
            enabled = false;
            return;
        }
        SetDifficulty(_difficulty);
        _world = new AIWorldModel(_health, transform, _sightMask, _profile);
        TryGetComponent(out _authority);
        TryGetComponent(out PlayerInfo signalIdentity);
        _signalMemory = new AISignalDecisionMemory(signalIdentity, transform, _world);
        _operations = PlayerOperationRouter.GetOrAdd(gameObject);
        _aimActuator = new AIAimActuator(_cameraCtrl, transform, _profile, _operations.SubmitAimDirection);
        _fireActuator = new AIFireActuator(
            Send, _combatCtrl, _weaponActionCtrl, _inventory, _moveCtrl, _profile,
            _operations.SubmitWeaponSelection);
        _motionActuator = new AIMotionActuator(Send, transform, _cameraCtrl, _moveCtrl);
        if (!TryGetComponent<AIDebugHud>(out _))
        {
            gameObject.AddComponent<AIDebugHud>();
        }
    }

    private void OnEnable()
    {
        if (!ActiveAI.Contains(this)) ActiveAI.Add(this);
        SignalReactionDispatcher.Register(this);
        ResetLifeState();
        _world?.Enable();
        _fireActuator?.Enable();
        if (_lifeCtrl) _lifeCtrl.Respawned += HandleRespawned;
    }

    private void Start()
    {
        _cameraCtrl.SetThirdPerson(_startsInThirdPerson);
    }

    private void Update()
    {
        if (GameplaySimulation.IsReplay(this))
        {
            return;
        }
        if (_health.IsDead)
        {
            _signalMemory.Clear();
            StopAllCommands();
            return;
        }
        _signalMemory.Tick();
        _world.Sense();
        _modePatchSession?.Tick();
        RefreshCover();
        bool needsReload = NeedsReload();
        AIBehaviorId previous = _decision.Current;
        _decision.TrySelect(
            _world, _health, _profile, _hasCover, needsReload,
            _modePatchSession != null
                ? _modePatchSession.GetUtilityBias()
                : default,
            out AIBehaviorId selected);
        if (selected != previous)
        {
            BehaviorChanged?.Invoke(selected);
        }
        if (_decision.Current == AIBehaviorId.Patrol &&
            Vector3.Distance(transform.position, _patrolPoint) < 1.2f)
        {
            ChoosePatrolPoint();
        }
        int targetSlot = _world.CurrentTarget != null && _world.CurrentTarget.Actor
            ? GetTargetSlot(_world.CurrentTarget.Actor)
            : 0;
        _intent = _behaviors.Build(
            _decision.Current, _world, transform, _profile,
            _patrolPoint, _coverPoint, _coverPeekPoint, _hasCover, targetSlot,
            _weaponActionCtrl.CurrentWeaponData);
        ApplyModeObjective(ref _intent);
        _modePatchSession?.ModifyIntent(ref _intent);
        AIObjective? protectedObjective = _modePatchSession != null &&
            _modePatchSession.TryGetObjective(out AIObjective modeObjective) ? modeObjective : null;
        bool followsSignal = _signalMemory.ApplyIntent(ref _intent, protectedObjective);
        EnrichCombatIntent(ref _intent);
        ApplyModeInteraction(ref _intent, !followsSignal);
        StabilizeCombatIntent(ref _intent);
        ApplyEmptyWeaponApproach(ref _intent);
        ApplyThrowableAvoidance(ref _intent);
        ApplyThrowableStatusReaction(ref _intent);
        _motionActuator.PrepareLook(ref _intent);
        float lookMultiplier = _throwableStatus ? _throwableStatus.LookMultiplier : 1f;
        _aimActuator.Tick(_intent, _weaponActionCtrl.CurrentWeaponData,
            Time.deltaTime * lookMultiplier);
        TickThrowableUse(_intent);
        _fireActuator.Tick(
            _intent,
            _aimActuator.AngularError,
            _intent.ProtectedByCover);
        _motionActuator.Tick(_intent, _profile);
    }

    private void OnDisable()
    {
        ActiveAI.Remove(this);
        SignalReactionDispatcher.Unregister(this);
        _signalMemory?.Clear();
        if (_lifeCtrl) _lifeCtrl.Respawned -= HandleRespawned;
        _world?.Disable();
        _fireActuator?.Disable();
        StopAllCommands();
    }

    public void SetDifficulty(AIDifficulty difficulty)
    {
        _difficulty = difficulty;
        _profile = AIDifficultyProfile.Create(difficulty);
        _world?.SetProfile(_profile);
        _aimActuator?.SetProfile(_profile);
        _fireActuator?.SetProfile(_profile);
        DifficultyChanged?.Invoke(_difficulty);
    }

    public bool TrySetDifficulty(string difficulty)
    {
        if (!Enum.TryParse(difficulty, true, out AIDifficulty parsed))
        {
            return false;
        }
        SetDifficulty(parsed);
        return true;
    }

    public void InstallModePatch(IAIModePatch patch, AIModeContext context)
    {
        UninstallModePatch();
        if (patch == null)
        {
            return;
        }
        _modePatchSession = patch.CreateSession(this, context);
        _world?.SetTargetFilter(context != null ? context.TargetFilter : null);
        _modePatchSession?.OnMatchStart();
    }

    public void UninstallModePatch()
    {
        CancelModeInteraction();
        _modePatchSession = null;
        _world?.SetTargetFilter(null);
    }

    public void NotifyRoundStart(int roundIndex)
    {
        ResetLifeState();
        _modePatchSession?.OnRoundStart(roundIndex);
    }

    private void HandleRespawned()
    {
        ResetLifeState();
    }

    private void ResetLifeState()
    {
        _signalMemory?.Clear();
        StopAllCommands();
        _world?.ResetMemory();
        _decision.Reset();
        _behaviors.Reset();
        _aimActuator?.Reset();
        _fireActuator?.Reset();
        _hasCover = false;
        _coverThreat = null;
        _coverThreatPosition = Vector3.zero;
        _nextCoverEvaluation = 0f;
        _lastCoverEvaluation = float.NegativeInfinity;
        _lastObservedDamageTime = float.NegativeInfinity;
        _modeInteractionFailures = 0;
        _nextModeInteractionAttempt = 0f;
        _modeInteractionRecoveryUntil = 0f;
        _modeInteractionRecoveryPoint = Vector3.zero;
        _nextWorldInteractionScan = 0f;
        _nextWorldInteractionAttempt = 0f;
        _nextWorldInteractionPathCheck = 0f;
        _ignoredWorldInteractions.Clear();
        _worldInteractionFailureCounts.Clear();
        _intent = default;
        TryGetComponent(out _bombInteractCtrl);
        ChoosePatrolPoint();
    }

    public void NotifyRoundEnd(bool won)
    {
        _signalMemory?.Clear();
        CancelModeInteraction();
        _modePatchSession?.OnRoundEnd(won);
    }

    public void NotifyTargetKilled(PlayerInfo victim)
    {
        _modePatchSession?.OnTargetKilled(victim);
    }

    private void ApplyModeObjective(ref AIIntent intent)
    {
        if (_modePatchSession == null ||
            !_modePatchSession.TryGetObjective(out AIObjective objective))
        {
            return;
        }

        bool hasVisibleTarget = intent.Target != null && intent.Target.Visible;
        if (!objective.ForceCommit &&
            (intent.Behavior == AIBehaviorId.Retreat || hasVisibleTarget))
        {
            return;
        }

        if (objective.Kind == AIObjectiveKind.Regroup &&
            intent.Behavior != AIBehaviorId.Patrol)
        {
            return;
        }

        Vector3 objectivePosition = objective.Position;
        if (objective.AllowInteraction && Time.time < _modeInteractionRecoveryUntil)
        {
            objectivePosition = _modeInteractionRecoveryPoint;
        }

        Vector3 offset = objectivePosition - transform.position;
        if (AIPathNavigator.IsWithinArrivalTolerance(
                transform.position, objectivePosition, objective.ArrivalRadius))
        {
            intent.HasMoveDestination = false;
            intent.Sprint = false;
            intent.Mobility = AIMobilityIntent.None;
            intent.Aim = false;
            intent.Fire = false;
            return;
        }

        intent.HasMoveDestination = true;
        intent.MoveDestination = objectivePosition;
        offset.y = 0f;
        intent.Sprint = objective.Sprint &&
            offset.magnitude > objective.ArrivalRadius + 2f;
        intent.Aim = false;
        intent.Fire = false;
    }

    public void ReceiveSharedTarget(AITrackedTarget target, float confidence)
    {
        _world?.ReceiveSharedTarget(target, confidence);
    }

    public void ReceiveSignalDecision(SignalDecisionPatch patch)
    {
        if (CanReceiveSignals)
        {
            _signalMemory?.Receive(patch);
        }
    }

    public bool PrioritizeModeTarget(CharacterHealth target, float awarenessRange)
    {
        return _world != null && _world.PrioritizeModeTarget(target, awarenessRange);
    }

    private void ApplyModeInteraction(ref AIIntent intent, bool allowLoot)
    {
        if (_isHoldingInteract && (!_bombInteractCtrl || !_bombInteractCtrl.IsInteracting))
        {
            ReleaseModeInteraction();
        }

        bool hasVisibleTarget = intent.Target != null && intent.Target.Visible;
        AIObjective objective = default;
        bool hasObjective = _modePatchSession != null &&
            _modePatchSession.TryGetObjective(out objective);
        if (hasObjective &&
            (!hasVisibleTarget || objective.ForceCommit) &&
            CanInteractWithObjective(objective))
        {
            TryBeginModeInteraction(ref intent, objective);
            return;
        }

        CancelModeInteraction();
        TryApplyWorldInteraction(
            ref intent,
            allowLoot && CanLootDuringObjective(hasObjective, objective));
    }

    private static bool CanLootDuringObjective(
        bool hasObjective,
        AIObjective objective)
    {
        return !hasObjective ||
            !objective.ForceCommit && !objective.AllowInteraction &&
            objective.Kind != AIObjectiveKind.Bomb &&
            objective.Kind != AIObjectiveKind.RecoverBomb;
    }

    private void TryBeginModeInteraction(ref AIIntent intent, AIObjective objective)
    {
        if (_bombInteractCtrl && _bombInteractCtrl.IsInteracting)
        {
            SuppressIntentForInteraction(ref intent);
            return;
        }

        if (Time.time < _nextModeInteractionAttempt)
        {
            return;
        }

        _nextModeInteractionAttempt = Time.time + ModeInteractionRetryInterval;
        if (!_bombInteractCtrl && !TryGetComponent(out _bombInteractCtrl))
        {
            return;
        }

        _interactionCtrl?.ClearCommandTarget();
        BombRules bombRules = MatchManager.Current
            ? MatchManager.Current.BombRuntime : null;
        if (bombRules && bombRules.CanDefuse(Info) && bombRules.Bomb &&
            bombRules.Bomb.TryGetComponent(out WorldInteractable bombInteractable))
        {
            _operations.SubmitInteraction(bombInteractable);
        }
        else
        {
            Send(GJInputAction.Interact, PlayerInputPhase.Started, Vector2.zero);
        }
        if (!_bombInteractCtrl.IsInteracting)
        {
            _modeInteractionFailures++;
            if (_modeInteractionFailures >= 3)
            {
                BeginModeInteractionRecovery(ref intent, objective);
            }
            return;
        }

        _modeInteractionFailures = 0;
        _modeInteractionRecoveryUntil = 0f;
        _isHoldingInteract = true;
        SuppressIntentForInteraction(ref intent);
    }

    private void BeginModeInteractionRecovery(
        ref AIIntent intent,
        AIObjective objective)
    {
        _modeInteractionFailures = 0;
        int step = Mathf.Abs(GetInstanceID() + Mathf.FloorToInt(Time.time * 3f));
        float angle = step % 8 * 45f;
        Vector3 raw = objective.Position +
            Quaternion.Euler(0f, angle, 0f) * Vector3.forward * 1.1f;
        _modeInteractionRecoveryPoint = NavMesh.SamplePosition(
            raw,
            out NavMeshHit hit,
            1.5f,
            NavMesh.AllAreas)
            ? hit.position
            : objective.Position;
        _modeInteractionRecoveryUntil = Time.time + 1.2f;
        intent.HasMoveDestination = true;
        intent.MoveDestination = _modeInteractionRecoveryPoint;
        intent.Sprint = false;
        intent.Aim = false;
        intent.Fire = false;
    }

    private void TryApplyWorldInteraction(ref AIIntent intent, bool allowLoot)
    {
        if (!_interactionCtrl || intent.Target != null && intent.Target.Visible ||
            intent.Behavior == AIBehaviorId.Retreat)
        {
            ClearWorldInteractionTarget();
            return;
        }

        if (!IsWorldInteractionTargetUseful(_worldInteractionTarget, intent, allowLoot))
        {
            ClearWorldInteractionTarget();
        }

        if (!_worldInteractionTarget && Time.time >= _nextWorldInteractionScan)
        {
            _nextWorldInteractionScan = Time.time + GetWorldInteractionScanInterval();
            _worldInteractionTarget = FindWorldInteractionTarget(intent, allowLoot);
            if (_worldInteractionTarget)
            {
                _worldInteractionBestDistance = _worldInteractionTarget.GetDistance(
                    transform.position);
                _worldInteractionLastProgressTime = Time.time;
            }
        }

        if (!_worldInteractionTarget)
        {
            return;
        }

        float distance = _worldInteractionTarget.GetDistance(transform.position);
        bool isLootTarget = _worldInteractionTarget.TryGetInteraction(
            out DroppedEquipmentEntity _);
        if (distance > _worldInteractionTarget.InteractionRadius)
        {
            if (isLootTarget && _worldInteractionBestDistance - distance >=
                WorldInteractionProgressDistance)
            {
                _worldInteractionBestDistance = distance;
                _worldInteractionLastProgressTime = Time.time;
            }
            else if (isLootTarget &&
                Time.time - _worldInteractionLastProgressTime >=
                WorldInteractionProgressTimeout)
            {
                IgnoreWorldInteraction(_worldInteractionTarget);
                ClearWorldInteractionTarget();
                return;
            }

            intent.HasMoveDestination = true;
            intent.MoveDestination = isLootTarget
                ? _worldInteractionApproachPoint
                : _worldInteractionTarget.GetPromptPosition(transform.position);
            intent.Sprint = distance >
                (_profile.Difficulty == AIDifficulty.Hard ? 5f :
                    _profile.Difficulty == AIDifficulty.Normal ? 7f : 9f);
            intent.Aim = false;
            intent.Fire = false;
            return;
        }

        SuppressIntentForInteraction(ref intent);
        if (Time.time < _nextWorldInteractionAttempt)
        {
            return;
        }

        WorldInteractable target = _worldInteractionTarget;
        _nextWorldInteractionAttempt = Time.time + WorldInteractionRetryInterval;
        _interactionCtrl.SetCommandTarget(target);
        Send(GJInputAction.Interact, PlayerInputPhase.Started, Vector2.zero);
        Send(GJInputAction.Interact, PlayerInputPhase.Canceled, Vector2.zero);
        _interactionCtrl.ClearCommandTarget(target);
        if (target && isLootTarget && target.CanInteract(gameObject))
        {
            IgnoreWorldInteraction(target);
        }
        ClearWorldInteractionTarget();
    }

    private WorldInteractable FindWorldInteractionTarget(
        AIIntent intent,
        bool allowLoot)
    {
        System.Collections.Generic.IReadOnlyList<WorldInteractable> items =
            WorldInteractable.Items;
        WorldInteractable bestLoot = null;
        WorldInteractable bestDoor = null;
        Vector3 bestLootApproachPoint = Vector3.zero;
        float bestLootDistance = float.PositiveInfinity;
        float bestDoorDistance = float.PositiveInfinity;
        for (int i = 0; i < items.Count; i++)
        {
            WorldInteractable item = items[i];
            if (!item || !item.isActiveAndEnabled ||
                item.InputAction != GJInputAction.Interact ||
                IsWorldInteractionIgnored(item) ||
                !item.CanInteract(gameObject))
            {
                continue;
            }

            float distance = item.GetDistance(transform.position);
            if (allowLoot &&
                item.TryGetInteraction(out DroppedEquipmentEntity droppedWeapon) &&
                droppedWeapon.IsWeapon &&
                distance <= GetLootSearchRadius() &&
                ShouldLoot(droppedWeapon) &&
                TryGetReachableLootDestination(item, out Vector3 approachPoint) &&
                !HasCloserAiClaim(item, droppedWeapon) &&
                distance < bestLootDistance)
            {
                bestLoot = item;
                bestLootDistance = distance;
                bestLootApproachPoint = approachPoint;
                continue;
            }

            if (item.TryGetInteraction(out DoorRotationInteraction door) &&
                ShouldOpenDoor(item, door, intent, distance) &&
                distance < bestDoorDistance)
            {
                bestDoor = item;
                bestDoorDistance = distance;
            }
        }

        if (bestDoor && (bestDoorDistance <= 3.2f || !bestLoot))
        {
            return bestDoor;
        }

        _worldInteractionApproachPoint = bestLootApproachPoint;
        return bestLoot;
    }

    private bool IsWorldInteractionTargetUseful(
        WorldInteractable target,
        AIIntent intent,
        bool allowLoot)
    {
        if (!target || !target.isActiveAndEnabled ||
            target.InputAction != GJInputAction.Interact ||
            !target.CanInteract(gameObject))
        {
            return false;
        }

        if (target.TryGetInteraction(out DroppedEquipmentEntity droppedWeapon))
        {
            if (!droppedWeapon.IsWeapon || !allowLoot ||
                target.GetDistance(transform.position) > GetLootSearchRadius() ||
                !ShouldLoot(droppedWeapon))
            {
                return false;
            }

            if (Time.time >= _nextWorldInteractionPathCheck)
            {
                _nextWorldInteractionPathCheck = Time.time +
                    WorldInteractionRetryInterval;
                if (!TryGetReachableLootDestination(
                    target, out _worldInteractionApproachPoint))
                {
                    IgnoreWorldInteraction(target);
                    return false;
                }
            }

            return true;
        }

        if (target.TryGetInteraction(out DoorRotationInteraction door))
        {
            return ShouldOpenDoor(
                target,
                door,
                intent,
                target.GetDistance(transform.position));
        }

        return false;
    }

    private bool ShouldLoot(DroppedEquipmentEntity droppedWeapon)
    {
        if (droppedWeapon && droppedWeapon.IsThrowable)
        {
            return true;
        }
        if (!droppedWeapon || !droppedWeapon.IsWeapon ||
            string.IsNullOrWhiteSpace(droppedWeapon.WeaponResourceId) ||
            _inventory.IsSwitching)
        {
            return false;
        }

        int droppedAmmo = droppedWeapon.MagazineAmmo + droppedWeapon.ReserveAmmo;
        int currentAmmo = _combatCtrl.MagazineAmmo + _combatCtrl.ReserveAmmo;
        if (string.IsNullOrWhiteSpace(_inventory.PrimaryWeaponResourceId))
        {
            return true;
        }

        if (string.Equals(
            droppedWeapon.WeaponResourceId,
            _inventory.CurrentWeaponResourceId,
            StringComparison.Ordinal))
        {
            return droppedAmmo > currentAmmo + 8;
        }

        return currentAmmo <= 0;
    }

    private bool HasCloserAiClaim(
        WorldInteractable item,
        DroppedEquipmentEntity droppedWeapon)
    {
        float ownDistance = Vector3.SqrMagnitude(transform.position - item.transform.position);
        for (int i = 0; i < ActiveAI.Count; i++)
        {
            AIPlayerCtrl other = ActiveAI[i];
            if (!other || other == this || !other.isActiveAndEnabled ||
                !other._health || other._health.IsDead ||
                !other.ShouldLoot(droppedWeapon) ||
                !item.CanInteract(other.gameObject))
            {
                continue;
            }

            float otherDistance = Vector3.SqrMagnitude(
                other.transform.position - item.transform.position);
            if (otherDistance < ownDistance - 0.01f ||
                Mathf.Abs(otherDistance - ownDistance) <= 0.01f &&
                other.GetInstanceID() < GetInstanceID())
            {
                if (!other.IsWorldInteractionIgnored(item) &&
                    other.TryGetReachableLootDestination(item, out _))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool ShouldOpenDoor(
        WorldInteractable item,
        DoorRotationInteraction door,
        AIIntent intent,
        float distance)
    {
        if (!item || !door || door.IsOpen || door.IsRotating ||
            !intent.HasMoveDestination || distance > 4.5f)
        {
            return false;
        }

        if (!door.TryGetNavigationFootprint(out Vector3 center, out float radius))
        {
            return false;
        }

        if (_motionActuator == null)
        {
            return false;
        }

        if (_motionActuator.IsOnCurrentPath(center, radius + 0.65f))
        {
            return true;
        }

        if (!_motionActuator.IsPathUnavailableFor(intent.MoveDestination))
        {
            return false;
        }

        Vector3 toGoal = intent.MoveDestination - transform.position;
        Vector3 toDoor = center - transform.position;
        toGoal.y = 0f;
        toDoor.y = 0f;
        float goalDistance = toGoal.magnitude;
        if (goalDistance <= radius + 1f)
        {
            return false;
        }

        Vector3 direction = toGoal / goalDistance;
        float doorProgress = Vector3.Dot(toDoor, direction);
        Vector3 lateral = toDoor - direction * doorProgress;
        if (doorProgress < 0.3f ||
            doorProgress > Mathf.Min(5f, goalDistance - radius * 0.5f) ||
            lateral.magnitude > radius + 0.65f)
        {
            return false;
        }

        float sideOffset = Mathf.Min(
            radius + 0.35f,
            Mathf.Max(0.6f, item.InteractionRadius * 0.75f));
        Vector3 nearSide = center - direction * sideOffset;
        Vector3 farSide = center + direction * sideOffset;
        return HasCompleteInteractionPath(transform.position, nearSide) &&
            HasCompleteInteractionPath(farSide, intent.MoveDestination);
    }

    private bool HasCompleteInteractionPath(Vector3 from, Vector3 to)
    {
        if (!NavMesh.SamplePosition(
                from, out NavMeshHit start, 1.5f, NavMesh.AllAreas) ||
            !NavMesh.SamplePosition(
                to, out NavMeshHit end, 1.5f, NavMesh.AllAreas))
        {
            return false;
        }

        return NavMesh.CalculatePath(
                start.position,
                end.position,
                NavMesh.AllAreas,
                _interactionPath) &&
            _interactionPath.status == NavMeshPathStatus.PathComplete;
    }

    private bool TryGetReachableLootDestination(
        WorldInteractable item,
        out Vector3 destination)
    {
        destination = Vector3.zero;
        Vector3 prompt = item.GetPromptPosition(transform.position);
        if (!NavMesh.SamplePosition(
                prompt, out NavMeshHit endpoint, 1.5f, NavMesh.AllAreas) ||
            item.GetDistance(endpoint.position) >
                item.InteractionRadius - 1f ||
            !HasCompleteInteractionPath(transform.position, endpoint.position))
        {
            return false;
        }

        destination = endpoint.position;
        return true;
    }

    private bool IsWorldInteractionIgnored(WorldInteractable item)
    {
        int id = item.GetInstanceID();
        if (!_ignoredWorldInteractions.TryGetValue(id, out float until))
        {
            return false;
        }

        if (Time.time < until)
        {
            return true;
        }

        _ignoredWorldInteractions.Remove(id);
        return false;
    }

    private void IgnoreWorldInteraction(WorldInteractable item)
    {
        if (!item)
        {
            return;
        }

        int id = item.GetInstanceID();
        _worldInteractionFailureCounts.TryGetValue(id, out int previousFailures);
        int failures = Mathf.Min(previousFailures + 1, 4);
        _worldInteractionFailureCounts[id] = failures;
        float cooldown = Mathf.Min(
            30f,
            WorldInteractionRetryCooldown * (1 << (failures - 1)));
        _ignoredWorldInteractions[id] = Time.time + cooldown;
    }

    private float GetLootSearchRadius()
    {
        if (_profile.Difficulty == AIDifficulty.Hard)
        {
            return 12f;
        }

        return _profile.Difficulty == AIDifficulty.Normal ? 8f : 4f;
    }

    private float GetWorldInteractionScanInterval()
    {
        if (_profile.Difficulty == AIDifficulty.Hard)
        {
            return 0.18f;
        }

        return _profile.Difficulty == AIDifficulty.Normal ? 0.35f : 0.65f;
    }

    private void ClearWorldInteractionTarget()
    {
        if (_interactionCtrl)
        {
            _interactionCtrl.ClearCommandTarget(_worldInteractionTarget);
        }

        _worldInteractionTarget = null;
        _worldInteractionApproachPoint = Vector3.zero;
        _worldInteractionBestDistance = float.PositiveInfinity;
        _worldInteractionLastProgressTime = 0f;
        _nextWorldInteractionPathCheck = 0f;
    }

    private bool CanInteractWithObjective(AIObjective objective)
    {
        if (!objective.AllowInteraction ||
            objective.Kind != AIObjectiveKind.AttackSite &&
            objective.Kind != AIObjectiveKind.Bomb)
        {
            return false;
        }

        Vector3 offset = objective.Position - transform.position;
        offset.y = 0f;
        return offset.sqrMagnitude <= ModeInteractionRadius * ModeInteractionRadius;
    }

    private void SuppressIntentForInteraction(ref AIIntent intent)
    {
        intent.HasMoveDestination = false;
        intent.Sprint = false;
        intent.Mobility = AIMobilityIntent.None;
        intent.Aim = false;
        intent.Fire = false;
        intent.Reload = false;
        intent.Melee = false;
        intent.SwitchWeapon = false;
    }

    private void EnrichCombatIntent(ref AIIntent intent)
    {
        if (intent.Target == null)
        {
            return;
        }
        float distance = intent.Target.Distance;
        WeaponDefinitionSO meleeWeapon = _meleeCombatCtrl
            ? _meleeCombatCtrl.WeaponData : null;
        float meleeRange = meleeWeapon && meleeWeapon.Melee.Enabled
            ? Mathf.Max(0f, meleeWeapon.Melee.Range - 0.1f) : 0f;
        intent.Melee = _profile.CanMelee && intent.Target.Visible &&
            distance <= meleeRange && _combatCtrl.MagazineAmmo <= 0;
        intent.Reload = NeedsReload();
        intent.SwitchWeapon = _profile.CanSwitchWeapon &&
            _combatCtrl.MagazineAmmo <= 0 && _combatCtrl.ReserveAmmo <= 0;
    }

    private void ApplyThrowableAvoidance(ref AIIntent intent)
    {
        if (_world == null || !_world.HasVisibleThrowable) return;
        Vector3 toThrowable = _world.VisibleThrowablePosition - transform.position;
        toThrowable.y = 0f;
        float distance = toThrowable.magnitude;
        if (distance <= 0.1f || distance > 18f) return;
        if (_world.VisibleThrowableType == ThrowableEffectType.Flash)
        {
            Vector3 away = -toThrowable.normalized;
            intent.HasLookPosition = true;
            intent.LookPosition = transform.position + away * 4f + Vector3.up * 1.3f;
            return;
        }
        Vector3 escape = transform.position - toThrowable.normalized *
            (_profile.Difficulty == AIDifficulty.Hard ? 6f :
                _profile.Difficulty == AIDifficulty.Normal ? 4.5f : 3.2f);
        if (NavMesh.SamplePosition(escape, out NavMeshHit hit, 3f, NavMesh.AllAreas))
        {
            intent.HasMoveDestination = true;
            intent.MoveDestination = hit.position;
            intent.Sprint = true;
            intent.CombatTactic = AICombatTactic.Withdraw;
        }
    }

    private void ApplyThrowableStatusReaction(ref AIIntent intent)
    {
        if (!_throwableStatus || _throwableStatus.Opacity <= 0.1f)
        {
            return;
        }

        intent.Aim = false;
        intent.Fire = false;
        intent.Melee = false;
        if (_throwableStatus.DominantEffectType != ThrowableEffectType.Flash)
        {
            return;
        }

        Vector3 away = transform.position - _throwableStatus.DominantSourcePosition;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
        {
            away = -transform.forward;
        }
        intent.HasLookPosition = true;
        intent.LookPosition = transform.position + away.normalized * 4f + Vector3.up * 1.3f;
    }

    private void CancelHeldThrowable()
    {
        if (_throwableCtrl.IsThrowing)
        {
            Send(GJInputAction.Aim, PlayerInputPhase.Started, Vector2.zero);
        }
        _aiThrowableHeld = false;
        _aiThrowableAim = Vector3.zero;
    }

    private void TickThrowableUse(AIIntent intent)
    {
        if (!_throwableCtrl || !_throwableCtrl.IsPrepared || !IsAlive)
        {
            _aiThrowableHeld = false;
            _aiThrowableAim = Vector3.zero;
            return;
        }
        if (_throwableStatus && _throwableStatus.Opacity > 0.1f)
        {
            if (_aiThrowableHeld)
            {
                CancelHeldThrowable();
            }
            return;
        }
        if (_aiThrowableHeld)
        {
            if (!_throwableCtrl.IsThrowing || _world.HasVisibleThrowable ||
                intent.Target == null || !intent.Target.Actor)
            {
                CancelHeldThrowable();
                return;
            }
            if (_aiThrowableAim == Vector3.zero && _throwableCtrl.CanPredictHeldThrow &&
                Time.time >= _nextThrowableAimSearchTime)
            {
                _nextThrowableAimSearchTime = Time.time + 0.12f;
                if (TryFindThrowableAim(intent.Target, out Vector3 predictedAim))
                {
                    _aiThrowableAim = predictedAim;
                    _aiThrowableReleaseTime = Time.time +
                        (_profile.Difficulty == AIDifficulty.Hard ? 0.15f :
                            _profile.Difficulty == AIDifficulty.Normal ? 0.28f : 0.45f);
                }
            }
            if (_aiThrowableAim != Vector3.zero)
                _operations.SubmitAimDirection(_aiThrowableAim);
            if (_aiThrowableAim != Vector3.zero && Time.time >= _aiThrowableReleaseTime)
            {
                Send(_aiThrowableAction, PlayerInputPhase.Canceled, Vector2.zero);
                _aiThrowableHeld = false;
                _aiThrowableAim = Vector3.zero;
            }
            else if (_aiThrowableAim == Vector3.zero && Time.time >= _aiThrowableReleaseTime)
            {
                CancelHeldThrowable();
            }
            return;
        }
        if (_throwableCtrl.IsThrowing || _world.HasVisibleThrowable ||
            Time.time < _nextAiThrowableDecision || intent.Target == null ||
            !intent.Target.Visible || intent.Target.Distance < 5f)
        {
            return;
        }
        float chance = _profile.Difficulty == AIDifficulty.Easy ? 0.07f :
            _profile.Difficulty == AIDifficulty.Normal ? 0.12f : 0.18f;
        _nextAiThrowableDecision = Time.time + (_profile.Difficulty == AIDifficulty.Hard ? 8f :
            _profile.Difficulty == AIDifficulty.Normal ? 11f : 15f);
        if (UnityEngine.Random.value > chance)
        {
            return;
        }
        GJInputAction action = intent.Target.Distance > _profile.PreferredRange
            ? GJInputAction.ThrowDamage
            : GJInputAction.ThrowTactical;
        if (action == GJInputAction.ThrowTactical && _throwableCtrl.TacticalCount <= 0)
        {
            action = GJInputAction.ThrowDamage;
        }
        if (action == GJInputAction.ThrowDamage && _throwableCtrl.DamageCount <= 0)
        {
            if (_throwableCtrl.TacticalCount <= 0) return;
            action = GJInputAction.ThrowTactical;
        }
        Vector3 initialAim = (intent.Target.Actor.transform.position + Vector3.up -
            (transform.position + Vector3.up * 1.15f)).normalized;
        if (initialAim.sqrMagnitude < 0.001f) return;
        _operations.SubmitAimDirection(initialAim);
        _aiThrowableAction = action;
        _aiThrowableHeld = true;
        _aiThrowableAim = Vector3.zero;
        _aiThrowableReleaseTime = Time.time + 2f;
        _nextThrowableAimSearchTime = 0f;
        Send(action, PlayerInputPhase.Started, Vector2.zero);
    }

    private bool TryFindThrowableAim(AITrackedTarget target, out Vector3 bestDirection)
    {
        using (ThrowableAimMarker.Auto())
        {
            bestDirection = Vector3.zero;
            if (target == null || !target.Actor)
            {
                return false;
            }
            Vector3 origin = transform.position + Vector3.up * 1.15f;
            Vector3 targetPosition = target.Actor.transform.position + Vector3.up * 1.0f;
            Vector3 targetDirection = (targetPosition - origin).normalized;
            Vector3 pitchAxis = Vector3.Cross(Vector3.up, targetDirection).normalized;
            if (pitchAxis.sqrMagnitude < 0.001f) return false;
            float bestMiss = float.PositiveInfinity;
            for (int yaw = -8; yaw <= 8; yaw += 8)
            {
                for (int pitch = -45; pitch <= 35; pitch += 8)
                {
                    Vector3 direction = Quaternion.AngleAxis(yaw, Vector3.up) *
                        (Quaternion.AngleAxis(pitch, pitchAxis) * targetDirection);
                    if (!_throwableCtrl.TryPredictHeldThrow(direction, out Vector3 landing, out float radius))
                        continue;
                    float miss = (landing - targetPosition).sqrMagnitude;
                    if (miss >= bestMiss || miss > radius * radius ||
                        (landing - origin).sqrMagnitude < radius * radius) continue;
                    bestMiss = miss;
                    bestDirection = direction;
                }
            }
            return bestDirection != Vector3.zero;
        }
    }
    private void ApplyEmptyWeaponApproach(ref AIIntent intent)
    {
        if (intent.Melee && intent.Target != null && intent.Target.Visible)
        {
            intent.HasMoveDestination = false;
            intent.Sprint = false;
            intent.Mobility = AIMobilityIntent.None;
            return;
        }

        if (!_fireActuator.NeedsMeleeApproach ||
            intent.Target == null || !intent.Target.Visible || _isHoldingInteract ||
            _bombInteractCtrl && _bombInteractCtrl.IsInteracting)
        {
            return;
        }
        if (_modePatchSession != null &&
            _modePatchSession.TryGetObjective(out AIObjective objective) &&
            (objective.ForceCommit || objective.AllowInteraction ||
             objective.Kind == AIObjectiveKind.Bomb ||
             objective.Kind == AIObjectiveKind.RecoverBomb))
        {
            return;
        }

        intent.CombatTactic = AICombatTactic.Advance;
        intent.ProtectedByCover = false;
        intent.HasMoveDestination = true;
        intent.MoveDestination = intent.Target.LastKnownPosition;
        intent.Aim = false;
        intent.Fire = false;
        intent.AllowMovingFire = false;
        intent.Mobility = AIMobilityIntent.None;
        intent.Sprint = intent.Target.Distance > 6f;
    }

    private void StabilizeCombatIntent(ref AIIntent intent)
    {
        bool canSlideFire = _moveCtrl.IsSliding && intent.Target != null &&
            intent.Target.Visible &&
            Time.time - intent.Target.VisibleSince >=
                _profile.GetReactionTime(intent.Target.Distance);
        if (canSlideFire)
        {
            intent.Aim = false;
            intent.Fire = true;
            intent.AllowMovingFire = true;
            return;
        }

        if (!intent.Fire)
        {
            return;
        }

        bool moving = intent.HasMoveDestination || _moveCtrl.IsMoving ||
            intent.Mobility != AIMobilityIntent.None;
        if (!moving)
        {
            return;
        }

        if (intent.Sprint || intent.Mobility == AIMobilityIntent.JumpVault)
        {
            intent.Fire = false;
            return;
        }

        if (intent.Target != null && intent.Target.Visible)
        {
            intent.AllowMovingFire = true;
            intent.Aim = true;
        }
    }

    private bool NeedsReload()
    {
        WeaponDefinitionSO weapon = _weaponActionCtrl.CurrentWeaponData;
        if (!weapon || _combatCtrl.ReserveAmmo <= 0)
        {
            return false;
        }
        if (_combatCtrl.MagazineAmmo <= 0)
        {
            return true;
        }
        float ratio = _combatCtrl.MagazineAmmo /
            Mathf.Max(1f, weapon.Ammo.MagazineCapacity);
        return _profile.TacticalReloadRatio > 0f &&
            ratio < _profile.TacticalReloadRatio &&
            (_world.CurrentTarget == null || !_world.CurrentTarget.Visible || _hasCover);
    }

    private void RefreshCover()
    {
        AITrackedTarget target = _world.CurrentTarget;
        if (target == null)
        {
            _hasCover = false;
            _coverThreat = null;
            return;
        }

        float damageTime = Time.time - _world.TimeSinceDamaged;
        bool wasJustDamaged = !float.IsInfinity(damageTime) &&
            damageTime > _lastObservedDamageTime + 0.001f;
        bool targetChanged = _coverThreat != target.Actor;
        bool targetMoved = _hasCover &&
            Vector3.SqrMagnitude(
                _coverThreatPosition - target.LastKnownPosition) > 16f;
        if (!wasJustDamaged && !targetChanged && !targetMoved &&
            Time.time < _nextCoverEvaluation)
        {
            return;
        }
        if (!targetChanged &&
            Time.time - _lastCoverEvaluation < GetCoverEvaluationInterval())
        {
            return;
        }

        _lastObservedDamageTime = Mathf.Max(_lastObservedDamageTime, damageTime);
        _coverThreat = target.Actor;
        _coverThreatPosition = target.LastKnownPosition;
        _lastCoverEvaluation = Time.time;
        _hasCover = _coverEvaluator.TryFind(
            transform.position,
            target.LastKnownPosition,
            _coverSearchRadius,
            _coverMask,
            _profile.PreferredRange,
            target.Actor,
            out _coverPoint,
            out _coverPeekPoint);
        _nextCoverEvaluation = Time.time +
            (_hasCover ? 8f : GetCoverEvaluationInterval());
    }

    private float GetCoverEvaluationInterval()
    {
        if (_profile.Difficulty == AIDifficulty.Hard)
        {
            return 0.3f;
        }
        return _profile.Difficulty == AIDifficulty.Normal ? 0.55f : 0.9f;
    }

    private void ChoosePatrolPoint()
    {
        if (!NavMesh.SamplePosition(
            transform.position,
            out NavMeshHit origin,
            4f,
            NavMesh.AllAreas))
        {
            _patrolPoint = transform.position;
            return;
        }

        for (int i = 0; i < 8; i++)
        {
            Vector2 circle = UnityEngine.Random.insideUnitCircle * _patrolRadius;
            Vector3 candidate = transform.position +
                new Vector3(circle.x, 0f, circle.y);
            if (!NavMesh.SamplePosition(
                candidate,
                out NavMeshHit destination,
                4f,
                NavMesh.AllAreas))
            {
                continue;
            }
            if (!NavMesh.CalculatePath(
                origin.position,
                destination.position,
                NavMesh.AllAreas,
                _patrolPath) ||
                _patrolPath.status != NavMeshPathStatus.PathComplete ||
                _patrolPath.corners.Length <= 1)
            {
                continue;
            }

            _patrolPoint = destination.position;
            return;
        }

        _patrolPoint = origin.position;
    }

    public int GetTargetSlot(CharacterHealth target)
    {
        int slot = 0;
        for (int i = 0; i < ActiveAI.Count; i++)
        {
            AIPlayerCtrl other = ActiveAI[i];
            if (!other || other == this || other.Target == null ||
                other.Target.Actor != target)
            {
                continue;
            }
            if (other.GetInstanceID() < GetInstanceID()) slot++;
        }
        return slot;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        ActiveAI.Clear();
    }

    private void StopAllCommands()
    {
        CancelModeInteraction();
        ClearWorldInteractionTarget();
        _fireActuator?.Stop();
        _motionActuator?.Stop();
    }

    private void CancelModeInteraction()
    {
        if (_isHoldingInteract || _bombInteractCtrl && _bombInteractCtrl.IsInteracting)
        {
            ReleaseModeInteraction();
        }
    }

    private void ReleaseModeInteraction()
    {
        Send(GJInputAction.Interact, PlayerInputPhase.Canceled, Vector2.zero);
        _isHoldingInteract = false;
    }

    private void Send(
        GJInputAction action,
        PlayerInputPhase phase,
        Vector2 value)
    {
        if (_actionCtrl)
        {
            _operations.SubmitInput(new PlayerInputCommand(action, phase, value));
        }
    }
}


