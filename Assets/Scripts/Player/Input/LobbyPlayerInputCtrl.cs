using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-1000)]
public sealed class LobbyPlayerInputCtrl : MonoBehaviour
{
    [SerializeField] private InputActionCatalogSO _inputCatalog;
    private bool _sprintHeld;
    private bool _aimHeld;
    private readonly HashSet<GJInputAction> _toggledActions = new HashSet<GJInputAction>();
    private readonly HashSet<object> _blockOwners = new HashSet<object>();
    public event Action<PlayerInputCommand> CommandIssued;

    public bool IsGameplayInputBlocked
    {
        get { return _blockOwners.Count > 0; }
    }

    private void OnEnable()
    {
        InputMgr.instance.Configure(_inputCatalog);
    }

    private void Update()
    {
        if (_blockOwners.Count > 0)
        {
            return;
        }
        CommandIssued?.Invoke(new PlayerInputCommand(GJInputAction.Move, PlayerInputPhase.Performed, InputMgr.instance.ReadVector2(GJInputAction.Move)));
        CommandIssued?.Invoke(new PlayerInputCommand(GJInputAction.Look, PlayerInputPhase.Performed, InputMgr.instance.ReadVector2(GJInputAction.Look)));
        CommandIssued?.Invoke(new PlayerInputCommand(GJInputAction.CycleWeapon, PlayerInputPhase.Performed, InputMgr.instance.ReadVector2(GJInputAction.CycleWeapon)));
        EmitButton(GJInputAction.Sprint);
        EmitButton(GJInputAction.Aim);
        EmitButton(GJInputAction.Interact);
        EmitButton(GJInputAction.Scoreboard);
        EmitButton(GJInputAction.Settings);
        EmitButton(GJInputAction.Signal);
        EmitButton(GJInputAction.QuickSignal);
    }

    public void SetGameplayInputBlocked(object owner, bool blocked)
    {
        if (owner == null)
        {
            return;
        }
        if (blocked)
        {
            _blockOwners.Add(owner);
            _sprintHeld = false;
            if (_aimHeld)
            {
                _aimHeld = false;
                CommandIssued?.Invoke(new PlayerInputCommand(GJInputAction.Aim, PlayerInputPhase.Canceled));
            }
            foreach (GJInputAction action in _toggledActions)
                CommandIssued?.Invoke(new PlayerInputCommand(action, PlayerInputPhase.Canceled));
            _toggledActions.Clear();
        }
        else
        {
            _blockOwners.Remove(owner);
        }
    }

    private void OnDisable()
    {
        if (_sprintHeld)
        {
            _sprintHeld = false;
            CommandIssued?.Invoke(new PlayerInputCommand(GJInputAction.Sprint, PlayerInputPhase.Canceled));
        }
        if (_aimHeld)
        {
            _aimHeld = false;
            CommandIssued?.Invoke(new PlayerInputCommand(GJInputAction.Aim, PlayerInputPhase.Canceled));
        }
        foreach (GJInputAction action in _toggledActions)
            CommandIssued?.Invoke(new PlayerInputCommand(action, PlayerInputPhase.Canceled));
        _toggledActions.Clear();
    }

    private void EmitButton(GJInputAction action)
    {
        if (InputMgr.instance.GetActivationMode(action) == InputActivationMode.Toggle)
        {
            if (!InputMgr.instance.WasPressedThisFrame(action)) return;
            bool active = !_toggledActions.Remove(action);
            if (active) _toggledActions.Add(action);
            if (action == GJInputAction.Sprint) _sprintHeld = active;
            CommandIssued?.Invoke(new PlayerInputCommand(action,
                active ? PlayerInputPhase.Started : PlayerInputPhase.Canceled));
            return;
        }
        if (!InputMgr.instance.WasPressedThisFrame(action) && !InputMgr.instance.WasReleasedThisFrame(action))
        {
            return;
        }
        bool pressed = !InputMgr.instance.WasReleasedThisFrame(action);
        if (action == GJInputAction.Sprint)
        {
            _sprintHeld = pressed;
        }
        else if (action == GJInputAction.Aim)
        {
            _aimHeld = pressed;
        }
        CommandIssued?.Invoke(new PlayerInputCommand(action, pressed ? PlayerInputPhase.Started : PlayerInputPhase.Canceled));
    }
}
