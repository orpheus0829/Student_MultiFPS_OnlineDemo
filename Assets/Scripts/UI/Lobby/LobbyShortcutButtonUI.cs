using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum LobbyShortcutVisibility
{
    Always,
    LobbyOnly,
    RangeOnly,
    Hidden
}

[DisallowMultipleComponent]
public sealed class LobbyShortcutButtonUI : MonoBehaviour
{
    [Header("快捷按钮")]
    [SerializeField] private GJInputAction _action;
    [SerializeField] private LobbyShortcutVisibility _visibility;
    [SerializeField] private string _displayName;
    [SerializeField] private Button _button;
    [SerializeField] private Image _icon;
    [SerializeField] private TMP_Text _caption;
    [SerializeField, Min(0.01f)] private float _pressDuration = 0.12f;

    private bool _pressing;

    public GJInputAction Action { get { return _action; } }
    public event Action<GJInputAction> Activated;

    public bool IsVisibleIn(LobbyCombatMode mode)
    {
        return _visibility == LobbyShortcutVisibility.Always ||
            _visibility == LobbyShortcutVisibility.LobbyOnly && mode == LobbyCombatMode.Lobby ||
            _visibility == LobbyShortcutVisibility.RangeOnly && mode == LobbyCombatMode.ShootingRange;
    }

    private void Awake()
    {
        if (!_button || !_icon || !_caption)
        {
            Debug.LogError(name + " 缺少快捷按钮组件。", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (_button) _button.onClick.AddListener(Press);
        RefreshBinding();
    }

    private void OnDisable()
    {
        if (_button) _button.onClick.RemoveListener(Press);
        StopAllCoroutines();
        _pressing = false;
        if (_icon)
        {
            _icon.rectTransform.localScale = Vector3.one;
            _icon.color = Color.white;
        }
    }

    public void RefreshBinding()
    {
        if (!_caption) return;
        if (MobileControlSystem.UsesTouchUi)
        {
            _caption.text = _displayName;
            return;
        }
        InputBindingService bindings = InputMgr.instance.BindingService;
        string key = bindings != null ? bindings.GetDisplayString(_action, 0) : string.Empty;
        _caption.text = string.IsNullOrWhiteSpace(key)
            ? _displayName : _displayName + " [" + key + "]";
    }

    public void Press()
    {
        if (_pressing || !isActiveAndEnabled) return;
        StartCoroutine(PressRoutine());
    }

    private IEnumerator PressRoutine()
    {
        _pressing = true;
        _icon.rectTransform.localScale = Vector3.one * 0.9f;
        _icon.color = new Color(0.78f, 0.84f, 0.9f, 1f);
        yield return new WaitForSecondsRealtime(_pressDuration);
        _icon.rectTransform.localScale = Vector3.one;
        _icon.color = Color.white;
        _pressing = false;
        Activated?.Invoke(_action);
    }
}
