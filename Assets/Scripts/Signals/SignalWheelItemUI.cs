using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class SignalWheelItemUI : MonoBehaviour
{
    [SerializeField] private RadialSliceGraphic _slice;
    [SerializeField] private RectTransform _content;
    [SerializeField] private Image _icon;
    [SerializeField] private TMP_Text _label;
    [SerializeField] private Color _normalContentColor = new Color(0.95f, 0.97f, 1f, 1f);
    [SerializeField] private Color _selectedContentColor = new Color(0.13f, 0.15f, 0.18f, 1f);
    private bool _selected;
    private float _highlight;
    private float _selectedAt;

    public SignalDefinition Definition { get; private set; }
    public Image Icon { get { return _icon; } }

    private void Update()
    {
        float elapsed = Time.unscaledTime - _selectedAt;
        _highlight = Mathf.MoveTowards(_highlight, _selected ? 1f : 0f, Time.unscaledDeltaTime * 8f);
        _slice.SetHighlight(_highlight, _selected ? Mathf.Clamp01(elapsed / 0.22f) : 1f);
        float bounce = _selected ? Mathf.Sin(elapsed * 23f) * Mathf.Exp(-elapsed * 10f) * 0.07f : 0f;
        _content.localScale = Vector3.one * (1f + 0.05f * _highlight + bounce);
        Color contentColor = Color.Lerp(_normalContentColor, _selectedContentColor, _highlight);
        _icon.color = contentColor;
        _label.color = contentColor;
    }

    public void Configure(SignalDefinition definition, int index, int count, float radius)
    {
        Definition = definition;
        _slice.Configure(index, count);
        _label.text = definition.Label;
        float angle = (90f - index * 360f / count) * Mathf.Deg2Rad;
        _content.anchoredPosition = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius * 0.64f;
        float width = Mathf.Min(146f, radius * 1.05f * Mathf.Sin(Mathf.PI / Mathf.Max(2, count)));
        _content.sizeDelta = new Vector2(width, width * 0.85f);
        _label.fontSize = Mathf.Clamp(width * 0.18f, 12f, 26f);
        SetSelected(false);
    }

    public void SetSelected(bool selected)
    {
        if (_selected != selected)
        {
            _selected = selected;
            _selectedAt = Time.unscaledTime;
        }
    }
}
