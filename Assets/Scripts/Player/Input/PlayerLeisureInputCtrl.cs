using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerLeisureInputCtrl : MonoBehaviour
{
    [Header("休闲输入")]
    [SerializeField, InspectorName("玩家输入")] private PlayerInputCtrl _inputCtrl;
    [SerializeField, InspectorName("玩家移动")] private PlayerMoveCtrl _moveCtrl;

    private PlayerControlModeCtrl _modeCtrl;

    private void Awake()
    {
        if (!_inputCtrl)
        {
            TryGetComponent(out _inputCtrl);
        }
        if (!_moveCtrl)
        {
            TryGetComponent(out _moveCtrl);
        }
        TryGetComponent(out _modeCtrl);
    }

    private void OnEnable()
    {
        if (_inputCtrl)
        {
            _inputCtrl.CommandIssued += HandleCommand;
        }
    }

    private void OnDisable()
    {
        if (_inputCtrl)
        {
            _inputCtrl.CommandIssued -= HandleCommand;
        }
        if (_moveCtrl)
        {
            _moveCtrl.SetMoveInput(Vector2.zero);
            _moveCtrl.SetSprintInput(false);
        }
    }

    private void HandleCommand(PlayerInputCommand command)
    {
        if (!_modeCtrl || _modeCtrl.IsCombatMode || !_moveCtrl)
        {
            return;
        }

        if (command.Action == GJInputAction.Move && command.Phase == PlayerInputPhase.Performed)
        {
            _moveCtrl.SetMoveInput(command.Value);
        }
        else if (command.Action == GJInputAction.Sprint)
        {
            _moveCtrl.SetSprintInput(command.Phase != PlayerInputPhase.Canceled);
        }
    }
}
