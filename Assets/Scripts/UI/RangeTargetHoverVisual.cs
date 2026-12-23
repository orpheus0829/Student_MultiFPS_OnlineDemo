using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class RangeTargetHoverVisual : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [SerializeField] private Graphic _background;
    [SerializeField] private Color _hoverBackground = new Color32(226, 226, 230, 255);
    [SerializeField] private Color _hoverForeground = new Color32(22, 22, 24, 255);

    private Graphic[] _foregrounds;
    private Color _normalBackground;
    private Color[] _normalForegrounds;
    private bool _pointerInside;

    private void Awake()
    {
        if (!_background) _background = GetComponent<Graphic>();
        _foregrounds = GetComponentsInChildren<Graphic>(true);
        _normalForegrounds = new Color[_foregrounds.Length];
        for (int i = 0; i < _foregrounds.Length; i++)
            _normalForegrounds[i] = _foregrounds[i].color;
        if (_background) _normalBackground = _background.color;
    }

    private void OnDisable()
    {
        _pointerInside = false;
        Apply(false, false);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _pointerInside = true;
        Apply(true, false);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _pointerInside = false;
        Apply(false, false);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        Apply(true, true);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        Apply(_pointerInside, false);
    }

    private void Apply(bool hovered, bool pressed)
    {
        if (!_background || _foregrounds == null) return;
        _background.color = hovered
            ? (pressed ? new Color32(202, 202, 206, 255) : _hoverBackground)
            : _normalBackground;
        for (int i = 0; i < _foregrounds.Length; i++)
        {
            Graphic foreground = _foregrounds[i];
            if (!foreground || foreground == _background) continue;
            foreground.color = hovered ? _hoverForeground : _normalForegrounds[i];
        }
    }
}
