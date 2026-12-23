using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class CharacterSelectionPanel : MonoBehaviour
{
    [SerializeField] private Canvas _canvas;
    [SerializeField] private CanvasGroup _interfaceGroup;
    [SerializeField] private Image _fadeOverlay;
    [SerializeField] private TMP_Text _characterName;
    [SerializeField] private Button _leftButton;
    [SerializeField] private Button _applyButton;
    [SerializeField] private Button _rightButton;
    [SerializeField] private TMP_Text _leftKeyText;
    [SerializeField] private TMP_Text _rightKeyText;

    private Coroutine _applyFeedback;
    private Color _applyBaseColor = Color.white;

    public event Action PreviousClicked;
    public event Action ApplyClicked;
    public event Action NextClicked;

    public float FadeAlpha
    {
        get => _fadeOverlay ? _fadeOverlay.color.a : 0f;
        set
        {
            if (!_fadeOverlay) return;
            Color color = _fadeOverlay.color;
            color.a = Mathf.Clamp01(value);
            _fadeOverlay.color = color;
            _fadeOverlay.raycastTarget = color.a > 0.001f;
        }
    }

    private void Awake()
    {
        EnsureEventSystem();
        _leftButton?.onClick.AddListener(Previous);
        _applyButton?.onClick.AddListener(Apply);
        _rightButton?.onClick.AddListener(Next);
        if (_applyButton && _applyButton.targetGraphic)
            _applyBaseColor = _applyButton.targetGraphic.color;
        SetInterfaceVisible(false);
        FadeAlpha = 0f;
    }

    private static void EnsureEventSystem()
    {
        GameplayEventSystemUtility.Ensure();
    }

    private void OnDestroy()
    {
        _leftButton?.onClick.RemoveListener(Previous);
        _applyButton?.onClick.RemoveListener(Apply);
        _rightButton?.onClick.RemoveListener(Next);
    }

    public void Configure(Canvas canvas, CanvasGroup interfaceGroup, Image fadeOverlay,
        TMP_Text characterName, Button leftButton, Button applyButton, Button rightButton,
        TMP_Text leftKeyText, TMP_Text rightKeyText)
    {
        _canvas = canvas;
        _interfaceGroup = interfaceGroup;
        _fadeOverlay = fadeOverlay;
        _characterName = characterName;
        _leftButton = leftButton;
        _applyButton = applyButton;
        _rightButton = rightButton;
        _leftKeyText = leftKeyText;
        _rightKeyText = rightKeyText;
    }

    public void SetInterfaceVisible(bool visible)
    {
        if (!_interfaceGroup) return;
        _interfaceGroup.alpha = visible ? 1f : 0f;
        _interfaceGroup.interactable = visible;
        _interfaceGroup.blocksRaycasts = visible;
    }

    public void SetCharacterName(string value)
    {
        if (_characterName) _characterName.text = value ?? string.Empty;
    }

    public void SetMoveKeyNames(string left, string right)
    {
        if (_leftKeyText) _leftKeyText.text = string.IsNullOrWhiteSpace(left) ? "A" : left.ToUpperInvariant();
        if (_rightKeyText) _rightKeyText.text = string.IsNullOrWhiteSpace(right) ? "D" : right.ToUpperInvariant();
    }

    public void ShowCanvas(bool visible)
    {
        if (_canvas) _canvas.enabled = visible;
    }

    public void FlashApply()
    {
        if (!_applyButton || !_applyButton.targetGraphic) return;
        if (_applyFeedback != null) StopCoroutine(_applyFeedback);
        _applyFeedback = StartCoroutine(FlashApplyRoutine());
    }

    private IEnumerator FlashApplyRoutine()
    {
        Graphic target = _applyButton.targetGraphic;
        target.color = new Color(1f, 1f, 1f, 1f);
        yield return new WaitForSecondsRealtime(0.14f);
        if (target) target.color = _applyBaseColor;
        _applyFeedback = null;
    }

    private void Previous() => PreviousClicked?.Invoke();
    private void Apply() => ApplyClicked?.Invoke();
    private void Next() => NextClicked?.Invoke();
}
