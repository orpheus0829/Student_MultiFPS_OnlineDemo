using System.Threading.Tasks;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerOperationRouter : MonoBehaviour
{
    private PlayerActionCtrl _action;
    private FirstPersonCameraCtrl _camera;
    private PlayerInteractionCtrl _interaction;
    private PlayerInfo _info;
    private PlayerControlAuthorityCtrl _authority;
    private PlayerWeaponInventoryCtrl _inventory;
    private PlayerWeaponWorldInteractionCtrl _worldInteraction;
    private PlayerLifeCtrl _life;
    private PlayerArmorCtrl _armor;
    private SignalCatalogSO _signalCatalog;
    private ResourceScope _resources;
    private Task _prepareTask;
    private Task _pendingOperation = Task.CompletedTask;
    private readonly object _replayMovementLockOwner = new object();
    private readonly Dictionary<GJInputAction, GameplayOperation> _initialInputs =
        new Dictionary<GJInputAction, GameplayOperation>();

    public Task PendingOperation
    {
        get { return _pendingOperation; }
    }

    private void Awake()
    {
        CacheReferences();
    }

    private void CacheReferences()
    {
        TryGetComponent(out _action);
        TryGetComponent(out _interaction);
        TryGetComponent(out _info);
        TryGetComponent(out _authority);
        TryGetComponent(out _inventory);
        TryGetComponent(out _worldInteraction);
        TryGetComponent(out _life);
        TryGetComponent(out _armor);
        if (!_camera) _camera = GetComponentInChildren<FirstPersonCameraCtrl>(true);
    }

    private void OnDestroy()
    {
        _resources?.Dispose();
    }

    public static PlayerOperationRouter GetOrAdd(GameObject actor)
    {
        if (!actor)
        {
            return null;
        }
        if (!actor.TryGetComponent(out PlayerOperationRouter router))
        {
            router = actor.AddComponent<PlayerOperationRouter>();
        }
        router.CacheReferences();
        return router;
    }

    public Task PrepareAsync()
    {
        CacheReferences();
        if (_prepareTask == null)
        {
            _prepareTask = PrepareResourcesAsync();
        }
        return _prepareTask;
    }

    public void SubmitInput(PlayerInputCommand command)
    {
        if (command.Action == GJInputAction.Signal || command.Action == GJInputAction.QuickSignal)
        {
            return;
        }
        if (command.Action == GJInputAction.Settings || command.Action == GJInputAction.Scoreboard ||
            command.Action == GJInputAction.OpenShop)
        {
            if (!GameplaySimulation.IsReplay(this) && _action && _action.isActiveAndEnabled)
            {
                _action.Receive(command);
            }
            return;
        }
        if (command.Action == GJInputAction.Look && CameraControlAuthority.IsControlled)
        {
            return;
        }
        GameplayOperation operation = new GameplayOperation
        {
            Kind = GameplayOperationKind.Input,
            Action = command.Action,
            Phase = command.Phase,
            Value = command.Value
        };
        if (_interaction && command.Phase == PlayerInputPhase.Started)
        {
            WorldInteractable target = _interaction.ResolveOperationTarget(command.Action);
            if (target)
            {
                operation.TargetId = GameplaySimulation.GetObjectId(target.gameObject);
            }
        }
        Submit(operation);
    }

    public void SubmitAimDirection(Vector3 direction)
    {
        Submit(new GameplayOperation
        {
            Kind = GameplayOperationKind.AimDirection,
            Direction = direction
        });
    }

    public void SubmitAimAngles(Vector2 angles)
    {
        _camera?.SetAimAngles(angles);
    }

    public void SubmitInteraction(WorldInteractable target)
    {
        if (!target)
        {
            return;
        }
        Submit(new GameplayOperation
        {
            Kind = GameplayOperationKind.Interaction,
            TargetId = GameplaySimulation.GetObjectId(target.gameObject)
        });
    }

    public void SubmitSignal(SignalCatalogSO catalog, Ray ray, string selectedId)
    {
        if (!catalog || !_info)
        {
            return;
        }
        _signalCatalog = catalog;
        if (string.IsNullOrWhiteSpace(selectedId))
        {
            SignalDefinition definition = SignalTargetResolver.ResolveQuick(catalog, _info, ray, out _);
            if (definition == null)
            {
                return;
            }
            selectedId = definition.Id;
        }
        Submit(new GameplayOperation
        {
            Kind = GameplayOperationKind.Signal,
            ResourceId = selectedId,
            Origin = ray.origin,
            Direction = ray.direction
        });
    }

    public void Submit(GameplayOperation operation)
    {
        if (GameplaySimulation.IsReplay(this))
        {
            return;
        }
        GameplaySimulation.RecordOperation(this, operation);
        Execute(operation);
    }

    public bool SubmitWeaponSelection(int index)
    {
        if (GameplaySimulation.IsReplay(this) || !_inventory) return false;
        GameplaySimulation.RecordOperation(this, new GameplayOperation
        {
            Kind = GameplayOperationKind.WeaponSelection,
            IntValue = index
        });
        return _inventory.TryEquipIndex(index);
    }

    public void Execute(GameplayOperation operation)
    {
        switch (operation.Kind)
        {
            case GameplayOperationKind.Input:
                ExecuteInput(operation);
                break;
            case GameplayOperationKind.AimDirection:
                _camera?.SetAimDirection(operation.Direction);
                break;
            case GameplayOperationKind.CameraControl:
                _camera?.SetExternalControl(operation.BoolValue);
                break;
            case GameplayOperationKind.Interaction:
                GameObject target = GameplaySimulation.ResolveObject(this, operation.TargetId);
                if (target && target.TryGetComponent(out WorldInteractable interactable))
                {
                    interactable.Execute(gameObject);
                }
                break;
            case GameplayOperationKind.Signal:
                if (_signalCatalog && _info)
                {
                    TacticalSignalMgr signals = TacticalSignalMgr.instance;
                    _pendingOperation = signals.TrySend(_signalCatalog, _info,
                        new Ray(operation.Origin, operation.Direction), operation.ResourceId)
                        ? signals.PendingPublication : Task.CompletedTask;
                }
                break;
            case GameplayOperationKind.Purchase:
                _pendingOperation = ExecutePurchaseAsync(operation);
                break;
            case GameplayOperationKind.WeaponSelection:
                if (_inventory)
                {
                    _inventory.TryEquipIndex(operation.IntValue);
                }
                break;
            case GameplayOperationKind.Respawn:
                _life?.ApplyRespawnOperation(operation.Origin, Quaternion.Euler(operation.Direction),
                    operation.IntValue != 0);
                break;
            case GameplayOperationKind.Authority:
                if (_authority && !GameplaySimulation.IsReplay(this))
                {
                    _authority.SetAuthority((PlayerControlAuthority)operation.IntValue);
                }
                break;
            case GameplayOperationKind.SpawnProtection:
                GetComponent<PlayerSpawnProtectionCtrl>()?.RestoreSimulationState(operation.Protection);
                break;
            case GameplayOperationKind.MovementLock:
                if (TryGetComponent(out PlayerMoveCtrl movement))
                    movement.SetExternalLock(_replayMovementLockOwner, operation.BoolValue);
                break;
            case GameplayOperationKind.MotionState:
                if (GameplaySimulation.IsReplay(this) && operation.Motion != null)
                {
                    transform.SetPositionAndRotation(operation.Motion.Position, operation.Motion.Rotation);
                    GetComponent<PlayerMoveCtrl>()?.RestoreSimulationState(operation.Motion.Movement);
                }
                break;
        }
    }

    private void ExecuteInput(GameplayOperation operation)
    {
        if (IsLatchedInput(operation.Action)) _initialInputs[operation.Action] = operation;
        PlayerInputCommand command = new PlayerInputCommand(operation.Action, operation.Phase, operation.Value);
        if (command.Action == GJInputAction.Look || command.Action == GJInputAction.ToggleView)
        {
            _camera?.Receive(command);
            return;
        }
        WorldInteractable target = null;
        if (_interaction && !string.IsNullOrWhiteSpace(operation.TargetId))
        {
            GameObject targetObject = GameplaySimulation.ResolveObject(this, operation.TargetId);
            if (targetObject)
            {
                targetObject.TryGetComponent(out target);
            }
            _interaction.SetCommandTarget(target);
        }
        if (_action && _action.isActiveAndEnabled)
        {
            _action.Receive(command);
        }
        if (_interaction && target)
        {
            _interaction.ClearCommandTarget(target);
        }
    }

    public List<GameplayOperation> CaptureInitialInputs()
    {
        List<GameplayOperation> result = new List<GameplayOperation>(4);
        TryGetComponent(out PlayerMoveCtrl movement);
        TryGetComponent(out PlayerAimCtrl aim);
        TryGetComponent(out WeaponCombatCtrl combat);
        foreach (GJInputAction action in new[] { GJInputAction.Move, GJInputAction.Sprint, GJInputAction.Aim, GJInputAction.Fire })
        {
            _initialInputs.TryGetValue(action, out GameplayOperation operation);
            operation.Kind = GameplayOperationKind.Input;
            operation.Action = action;
            if (action == GJInputAction.Move && movement)
            {
                operation.Value = movement.MoveInput;
                operation.Phase = operation.Value.sqrMagnitude > 0f ? PlayerInputPhase.Performed : PlayerInputPhase.Canceled;
            }
            else if (action == GJInputAction.Sprint && movement)
                operation.Phase = movement.IsSprintRequested ? PlayerInputPhase.Started : PlayerInputPhase.Canceled;
            else if (action == GJInputAction.Aim && aim)
                operation.Phase = aim.IsAimInputHeld ? PlayerInputPhase.Started : PlayerInputPhase.Canceled;
            else if (action == GJInputAction.Fire && combat)
                operation.Phase = combat.IsFireHeld ? PlayerInputPhase.Started : PlayerInputPhase.Canceled;
            else if (!_initialInputs.ContainsKey(action))
                operation.Phase = PlayerInputPhase.Canceled;
            result.Add(operation);
        }
        return result;
    }

    public void RestoreInitialInputs(IReadOnlyList<GameplayOperation> inputs)
    {
        if (inputs == null) return;
        CacheReferences();
        TryGetComponent(out PlayerMoveCtrl movement);
        TryGetComponent(out PlayerAimCtrl aim);
        for (int i = 0; i < inputs.Count; i++)
        {
            GameplayOperation operation = inputs[i];
            if (!IsLatchedInput(operation.Action)) continue;
            _initialInputs[operation.Action] = operation;
            bool held = operation.Phase != PlayerInputPhase.Canceled;
            if (operation.Action == GJInputAction.Move) movement?.SetMoveInput(operation.Value);
            else if (operation.Action == GJInputAction.Sprint) movement?.SetSprintInput(held);
            else if (operation.Action == GJInputAction.Aim) aim?.ReceiveAimInput(operation.Phase);
            else if (operation.Action == GJInputAction.Fire) _action?.RestoreSimulationFireInput(held);
        }
    }

    private static bool IsLatchedInput(GJInputAction action)
    {
        return action == GJInputAction.Move || action == GJInputAction.Sprint ||
            action == GJInputAction.Aim || action == GJInputAction.Fire;
    }

    private async Task PrepareResourcesAsync()
    {
        _resources = new ResourceScope(ResourceMgr.instance);
        _signalCatalog = await _resources.LoadAsync<SignalCatalogSO>(SignalCatalogSO.ResourceId);
    }

    private async Task ExecutePurchaseAsync(GameplayOperation operation)
    {
        if (string.IsNullOrWhiteSpace(operation.ResourceId))
        {
            return;
        }
        BombShopItemKind kind = (BombShopItemKind)operation.IntValue;
        PlayerEquipmentGrantCtrl grant = PlayerEquipmentGrantCtrl.GetOrAdd(gameObject);
        if (grant)
        {
            await grant.GrantAsync(kind, operation.ResourceId);
        }
    }

    public Task<bool> AcquireEquipmentAsync(string resourceId)
    {
        PlayerEquipmentGrantCtrl grant = PlayerEquipmentGrantCtrl.GetOrAdd(gameObject);
        return grant ? grant.GrantProtectionAsync(resourceId) :
            Task.FromResult(false);
    }
}

