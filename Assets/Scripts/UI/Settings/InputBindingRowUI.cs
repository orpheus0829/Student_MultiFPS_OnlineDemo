using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class InputBindingRowUI : MonoBehaviour
{
    [SerializeField] private TMP_Text _actionName;
    [SerializeField] private TMP_Text _bindingName;
    [SerializeField] private TMP_Text _modeLabel;
    [SerializeField] private Button _rebindButton;
    [SerializeField] private Button _modeButton;
    [SerializeField] private Button _resetButton;

    private PauseSettingsMenuUI _owner;
    private GJInputAction _action;
    private int _bindingIndex;

    public GJInputAction Action { get { return _action; } }
    public int BindingIndex { get { return _bindingIndex; } }

    public void Configure(PauseSettingsMenuUI owner, GJInputAction action, int bindingIndex,
        string actionName, string bindingName, string modeName, bool canChangeMode)
    {
        _owner = owner;
        _action = action;
        _bindingIndex = bindingIndex;
        if (_actionName) _actionName.text = actionName;
        if (_bindingName) _bindingName.text = bindingName;
        SetModeName(modeName, canChangeMode);
        _rebindButton.onClick.RemoveAllListeners();
        _rebindButton.onClick.AddListener(() => _owner.Rebind(this));
        if (_modeButton)
        {
            _modeButton.onClick.RemoveAllListeners();
            _modeButton.onClick.AddListener(() => _owner.ToggleMode(this));
        }
        if (_resetButton)
        {
            _resetButton.onClick.RemoveAllListeners();
            _resetButton.onClick.AddListener(() => _owner.ResetBinding(this));
        }
    }

    public void SetBindingName(string bindingName)
    {
        if (_bindingName) _bindingName.text = bindingName;
    }

    public void ShowListening()
    {
        SetBindingName("监听中");
    }

    public void SetModeName(string modeName, bool canChangeMode)
    {
        if (_modeLabel) _modeLabel.text = canChangeMode ? modeName : string.Empty;
        if (_modeButton) _modeButton.interactable = canChangeMode;
    }
}
