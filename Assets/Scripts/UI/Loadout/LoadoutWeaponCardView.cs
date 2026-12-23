using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class LoadoutWeaponCardView : MonoBehaviour,
    IPointerClickHandler,
    IPointerEnterHandler,
    IPointerExitHandler
{
    [Header("显示")]
    [SerializeField] private Image _background;
    [SerializeField] private Image _silhouette;
    [SerializeField] private TMP_Text _nameText;
    [SerializeField] private Outline _highlightOutline;

    [Header("颜色")]
    [SerializeField] private Color _normalColor = new Color(0.055f, 0.06f, 0.07f, 0.96f);
    [SerializeField] private Color _hoverColor = new Color(0.31f, 0.33f, 0.36f, 0.98f);
    [SerializeField] private Color _selectedColor = new Color(0.78f, 0.8f, 0.83f, 1f);

    private string _resourceId;
    private BombShopColumn _column;
    private bool _isSelected;
    private bool _isHovered;
    private bool _preserveSpriteColor;

    public string ResourceId { get { return _resourceId; } }
    public BombShopColumn Column { get { return _column; } }
    public event Action<LoadoutWeaponCardView> Clicked;

    public void Configure(
        string resourceId,
        string displayName,
        BombShopColumn column,
        Sprite silhouette)
    {
        _resourceId = resourceId ?? string.Empty;
        _column = column;
        if (_nameText)
        {
            _nameText.text = displayName ?? string.Empty;
        }
        if (_silhouette)
        {
            _silhouette.sprite = silhouette;
            _silhouette.enabled = silhouette;
        }
        gameObject.SetActive(true);
        RefreshVisual();
    }

    public void SetSelected(bool selected)
    {
        _isSelected = selected;
        RefreshVisual();
    }

    public void SetPreserveSpriteColor(bool preserve)
    {
        _preserveSpriteColor = preserve;
        RefreshVisual();
    }

    public void Clear()
    {
        _resourceId = string.Empty;
        _isSelected = false;
        _isHovered = false;
        gameObject.SetActive(false);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left &&
            eventData.button != PointerEventData.InputButton.Right)
        {
            return;
        }
        Clicked?.Invoke(this);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _isHovered = true;
        RefreshVisual();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _isHovered = false;
        RefreshVisual();
    }

    private void RefreshVisual()
    {
        if (_background)
        {
            _background.color = _isSelected
                ? _selectedColor
                : (_isHovered ? _hoverColor : _normalColor);
        }
        if (_nameText)
        {
            _nameText.color = _isSelected ? Color.black : Color.white;
        }
        if (_silhouette)
        {
            _silhouette.color = _preserveSpriteColor ? Color.white : (_isSelected ? Color.black : Color.white);
        }
        if (_highlightOutline)
        {
            _highlightOutline.enabled = _isSelected || _isHovered;
        }
    }
}
