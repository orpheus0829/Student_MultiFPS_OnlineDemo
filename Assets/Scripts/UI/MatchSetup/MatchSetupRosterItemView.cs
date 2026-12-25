using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MatchSetupRosterItemView : MonoBehaviour,
    IPointerClickHandler, IPointerDownHandler, IPointerUpHandler
{
    public const float LongPressSeconds = 0.35f;

    [SerializeField] private Graphic _background;
    [SerializeField] private Image _avatar;
    [SerializeField] private TMP_Text _playerName;
    [SerializeField] private TMP_Text _aiLabel;
    [SerializeField] private TMP_Text _difficultyLabel;
    [SerializeField] private TMP_Text _plus;
    [SerializeField] private Color _selectedColor = new Color32(255, 214, 102, 255);

    private MatchSetupDraft.Slot _slot;
    private int _team;
    private bool _isPlus;
    private bool _pressed;
    private bool _dragging;
    private bool _suppressClick;
    private bool _selected;
    private float _pressTime;
    private Color _baseColor = Color.white;

    public bool DragRequiresLongPress { get; set; } = true;
    public bool DragEnabled { get; set; } = true;

    public event Action<MatchSetupRosterItemView, Vector2> Selected;
    public event Action<MatchSetupRosterItemView, Vector2> DragBegan;
    public event Action<MatchSetupRosterItemView, Vector2> DragEnded;
    public MatchSetupDraft.Slot Slot { get { return _slot; } }
    public int Team { get { return _team; } }
    public bool IsPlus { get { return _isPlus; } }

    public void SetSelected(bool selected)
    {
        if (_selected == selected)
        {
            return;
        }
        _selected = selected;
        ApplyBackgroundColor();
    }

    private void ApplyBackgroundColor()
    {
        if (!_background)
        {
            return;
        }
        _background.color = _selected ? _selectedColor : _baseColor;
    }

    public void BindPlayer(
        MatchSetupDraft.Slot slot,
        Color color,
        Sprite avatar,
        bool solo)
    {
        _slot = slot;
        _team = slot != null ? slot.Team : 0;
        _isPlus = false;
        _baseColor = color;
        _selected = false;
        ApplyBackgroundColor();
        if (_avatar)
        {
            _avatar.gameObject.SetActive(true);
            _avatar.sprite = avatar;
            _avatar.enabled = avatar;
            _avatar.color = Color.black;
        }
        if (_plus)
        {
            _plus.gameObject.SetActive(false);
        }
        if (_playerName)
        {
            _playerName.gameObject.SetActive(true);
            _playerName.text = slot != null && slot.IsAI
                ? GetAiNumber(slot.DisplayName)
                : GetPlayerName(slot);
        }
        if (_aiLabel)
        {
            bool isAI = slot != null && slot.IsAI;
            _aiLabel.gameObject.SetActive(isAI);
            if (isAI)
            {
                _aiLabel.text = "AI玩家";
            }
        }
        if (_difficultyLabel)
        {
            bool isAI = slot != null && slot.IsAI;
            _difficultyLabel.gameObject.SetActive(isAI);
            if (isAI)
            {
                _difficultyLabel.text = GetDifficultyLabel(slot.Difficulty);
            }
        }
    }

    public void BindPlus(int team, Color color)
    {
        _slot = null;
        _team = team;
        _isPlus = true;
        _baseColor = color;
        _selected = false;
        ApplyBackgroundColor();
        if (_avatar)
        {
            _avatar.gameObject.SetActive(false);
        }
        if (_playerName)
        {
            _playerName.gameObject.SetActive(false);
        }
        if (_aiLabel)
        {
            _aiLabel.gameObject.SetActive(false);
        }
        if (_difficultyLabel)
        {
            _difficultyLabel.gameObject.SetActive(false);
        }
        if (_plus)
        {
            _plus.gameObject.SetActive(true);
            _plus.text = "+";
        }
    }

    private void Update()
    {
        if (!_pressed || _dragging || !DragEnabled)
        {
            return;
        }
        if (DragRequiresLongPress &&
            Time.unscaledTime - _pressTime < LongPressSeconds)
        {
            return;
        }
        _dragging = true;
        DragBegan?.Invoke(this, CurrentPointerPosition());
    }

    private void OnDisable()
    {
        _pressed = false;
        _dragging = false;
        _suppressClick = false;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData == null || eventData.button != PointerEventData.InputButton.Left)
        {
            return;
        }
        _pressed = true;
        _dragging = false;
        _pressTime = Time.unscaledTime;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!_pressed)
        {
            return;
        }
        if (_dragging)
        {
            _suppressClick = true;
            DragEnded?.Invoke(this, eventData != null
                ? eventData.position : CurrentPointerPosition());
        }
        _pressed = false;
        _dragging = false;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (_suppressClick)
        {
            _suppressClick = false;
            return;
        }
        if (eventData.button == PointerEventData.InputButton.Left ||
            eventData.button == PointerEventData.InputButton.Right)
        {
            Selected?.Invoke(this, eventData.position);
        }
    }

    private static Vector2 CurrentPointerPosition()
    {
        return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
    }

    private static string GetPlayerName(MatchSetupDraft.Slot slot)
    {
        if (slot == null || string.IsNullOrWhiteSpace(slot.DisplayName))
        {
            return "玩家";
        }
        return slot.DisplayName;
    }

    private static string GetAiNumber(string displayName)
    {
        const string Prefix = "AI玩家";
        if (string.IsNullOrWhiteSpace(displayName) ||
            !displayName.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return string.Empty;
        }
        return displayName.Substring(Prefix.Length);
    }

    private static string GetDifficultyLabel(AIDifficulty difficulty)
    {
        switch (difficulty)
        {
            case AIDifficulty.Easy:
                return "[简单]";
            case AIDifficulty.Hard:
                return "[困难]";
            default:
                return "[普通]";
        }
    }
}
