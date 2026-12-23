using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-1000)]
public class PlayerInputCtrl : MonoBehaviour
{
    [Header("输入数据")]
    [SerializeField] private InputActionCatalogSO _inputCatalog;

    private readonly HashSet<GJInputAction> _activeStates = new HashSet<GJInputAction>();
    private readonly HashSet<object> _gameplayInputBlockers = new HashSet<object>();
    private PlayerOperationRouter _operations;

    public event Action<PlayerInputCommand> CommandIssued;

    public bool IsGameplayInputBlocked
    {
        get { return _gameplayInputBlockers.Count > 0; }
    }

    private void Awake()
    {
        _operations = PlayerOperationRouter.GetOrAdd(gameObject);
    }

    private void OnEnable()
    {
        InputMgr.instance.Configure(_inputCatalog);
    }

    private void Update()
    {
        if (GameplaySimulation.IsReplay(this))
        {
            return;
        }
        if (_gameplayInputBlockers.Count > 0)
        {
            EmitButton(GJInputAction.Scoreboard);
            EmitButton(GJInputAction.OpenShop);
            EmitButton(GJInputAction.Settings);
            return;
        }

        EmitContinuous(GJInputAction.Move, InputMgr.instance.ReadVector2(GJInputAction.Move));
        EmitContinuous(GJInputAction.Look, InputMgr.instance.ReadVector2(GJInputAction.Look));
        EmitContinuous(
            GJInputAction.CycleWeapon,
            InputMgr.instance.ReadVector2(GJInputAction.CycleWeapon));

        EmitButton(GJInputAction.JumpVault);
        EmitButton(GJInputAction.Sprint);
        EmitButton(GJInputAction.Slide);
        EmitButton(GJInputAction.Fire);
        EmitButton(GJInputAction.Aim);
        EmitButton(GJInputAction.Reload);
        EmitButton(GJInputAction.Inspect);
        EmitButton(GJInputAction.Scoreboard);
        EmitButton(GJInputAction.ToggleView);
        EmitButton(GJInputAction.Punch);
        EmitButton(GJInputAction.Interact);
        EmitButton(GJInputAction.OpenShop);
        EmitButton(GJInputAction.DropWeapon);
        EmitButton(GJInputAction.Settings);
        EmitButton(GJInputAction.Signal);
        EmitButton(GJInputAction.QuickSignal);
        EmitButton(GJInputAction.ThrowTactical);
        EmitButton(GJInputAction.ThrowDamage);
    }

    private void OnDisable()
    {
        foreach (GJInputAction action in _activeStates)
        {
            Issue(new PlayerInputCommand(action, PlayerInputPhase.Canceled));
        }

        _activeStates.Clear();
        _gameplayInputBlockers.Clear();
    }

    public void SetGameplayInputBlocked(object owner, bool blocked)
    {
        if (owner == null)
        {
            return;
        }

        bool changed = blocked
            ? _gameplayInputBlockers.Add(owner)
            : _gameplayInputBlockers.Remove(owner);
        if (!changed || !blocked)
        {
            return;
        }
        foreach (GJInputAction action in _activeStates)
            Issue(new PlayerInputCommand(action, PlayerInputPhase.Canceled));
        _activeStates.Clear();
        Issue(new PlayerInputCommand(GJInputAction.Fire, PlayerInputPhase.Canceled));
        Issue(new PlayerInputCommand(GJInputAction.Aim, PlayerInputPhase.Canceled));
        Issue(new PlayerInputCommand(GJInputAction.Sprint, PlayerInputPhase.Canceled));
    }

    private void EmitContinuous(GJInputAction action, Vector2 value)
    {
        Issue(new PlayerInputCommand(action, PlayerInputPhase.Performed, value));
    }

    private void Issue(PlayerInputCommand command)
    {
        _operations?.SubmitInput(command);
        CommandIssued?.Invoke(command);
    }

    private void EmitButton(GJInputAction action)
    {
        bool throwableAction = action == GJInputAction.ThrowTactical ||
            action == GJInputAction.ThrowDamage;
        InputActivationMode activationMode = throwableAction
            ? InputActivationMode.Hold
            : InputMgr.instance.GetActivationMode(action);
        if (activationMode == InputActivationMode.Toggle)
        {
            EmitToggle(action);
            return;
        }

        if (InputMgr.instance.WasPressedThisFrame(action))
        {
            if (activationMode == InputActivationMode.Hold)
            {
                _activeStates.Add(action);
            }
            Issue(new PlayerInputCommand(action, PlayerInputPhase.Started));
        }

        if (activationMode == InputActivationMode.Hold && InputMgr.instance.WasReleasedThisFrame(action))
        {
            _activeStates.Remove(action);
            Issue(new PlayerInputCommand(action, PlayerInputPhase.Canceled));
        }
    }

    private void EmitToggle(GJInputAction action)
    {
        if (!InputMgr.instance.WasPressedThisFrame(action))
        {
            return;
        }

        if (_activeStates.Remove(action))
        {
            Issue(new PlayerInputCommand(action, PlayerInputPhase.Canceled));
        }
        else
        {
            _activeStates.Add(action);
            Issue(new PlayerInputCommand(action, PlayerInputPhase.Started));
        }
    }
}
