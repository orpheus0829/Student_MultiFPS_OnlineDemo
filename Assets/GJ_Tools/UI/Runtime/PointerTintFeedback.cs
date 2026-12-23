using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PointerTintFeedback : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    IPointerDownHandler,
    IPointerUpHandler
{
    [SerializeField] private Graphic _target;
    [SerializeField] private Color _hoverColor = new Color32(245, 245, 245, 255);
    [SerializeField] private Color _pressedColor = new Color32(216, 216, 216, 255);
    [SerializeField] private bool _tintChildren;
    [SerializeField] private Color _hoverChildColor = new Color32(22, 22, 24, 255);

    private Graphic[] _children;
    private Color[] _normalChildColors;
    private Color _normalColor;
    private bool _inside;

    private void Awake()
    {
        if (!_target)
        {
            _target = GetComponent<Graphic>();
        }
        _children = GetComponentsInChildren<Graphic>(true);
        _normalChildColors = new Color[_children.Length];
        CaptureNormalState();
    }

    public void CaptureNormalState()
    {
        _normalColor = _target ? _target.color : Color.white;
        for (int i = 0; i < _children.Length; i++)
        {
            _normalChildColors[i] = _children[i].color;
        }
    }

    private void OnDisable()
    {
        _inside = false;
        Apply(false, false);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!_inside)
        {
            CaptureNormalState();
        }
        _inside = true;
        Apply(true, false);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _inside = false;
        Apply(false, false);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        Apply(true, true);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        Apply(_inside, false);
    }

    private void Apply(bool highlighted, bool pressed)
    {
        if (_target)
        {
            _target.color = highlighted
                ? (pressed ? _pressedColor : _hoverColor)
                : _normalColor;
        }
        if (!_tintChildren || _children == null)
        {
            return;
        }
        for (int i = 0; i < _children.Length; i++)
        {
            if (_children[i] && _children[i] != _target)
            {
                _children[i].color = highlighted
                    ? _hoverChildColor
                    : _normalChildColors[i];
            }
        }
    }
}
