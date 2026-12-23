using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class SignalMarkerUI : MonoBehaviour
{
    [SerializeField] private CanvasGroup _group;
    [SerializeField] private RectTransform _line;
    [SerializeField] private Image _lineImage;
    [SerializeField] private RectTransform _badge;
    [SerializeField] private Image _icon;
    [SerializeField] private Image _accent;
    [SerializeField] private TMP_Text _distance;
    [SerializeField, Min(0.1f)] private float _worldHeight = 0.9f;
    [SerializeField, Min(0.01f)] private float _riseSeconds = 0.24f;
    [SerializeField, Min(0.01f)] private float _fadeSeconds = 0.6f;
    [SerializeField] private Vector2 _scaleLimits = new Vector2(0.62f, 1.35f);
    [SerializeField, Min(0.1f), InspectorName("敌人头像尺寸倍率")] private float _enemyPortraitScale = 2f;
    private Canvas _canvas;
    private bool _hasEnemyPortrait;

    public SignalMessage Message { get; private set; }
    public Image Icon { get { return _icon; } }

    private void Awake()
    {
        _canvas = GetComponentInParent<Canvas>();
    }

    public void Configure(SignalMessage message)
    {
        Message = message;
        Configure(message.Color, !string.IsNullOrWhiteSpace(message.EnemyModelId));
    }

    public void Configure(Color color, bool hasEnemyPortrait)
    {
        _accent.color = color;
        _hasEnemyPortrait = hasEnemyPortrait;
    }

    public void Refresh(Camera camera, PlayerInfo viewer)
    {
        if (Message == null || !camera || !TacticalSignalMgr.CanObserve(Message, viewer))
        {
            _group.alpha = 0f;
            return;
        }
        Refresh(camera, Message.Position, GameplaySimulation.UnscaledTime(Message.Sender) - Message.CreatedAt, Message.Duration);
    }

    public void Refresh(Camera camera, Vector3 position, float elapsed, float duration)
    {
        if (!camera || elapsed < 0f)
        {
            _group.alpha = 0f;
            return;
        }
        Vector3 start = camera.WorldToScreenPoint(position);
        Vector3 end = camera.WorldToScreenPoint(position + Vector3.up * _worldHeight);
        if (start.z <= 0f || end.z <= 0f)
        {
            _group.alpha = 0f;
            return;
        }
        float growth = Mathf.SmoothStep(0f, 1f, elapsed / _riseSeconds);
        float canvasScale = Mathf.Max(0.001f, _canvas.scaleFactor);
        RectTransform parent = (RectTransform)_line.parent;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, start, null, out Vector2 origin);
        Vector2 delta = (Vector2)(end - start) / canvasScale;
        _line.anchoredPosition = origin;
        _line.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg - 90f);
        _line.sizeDelta = new Vector2(2.5f, delta.magnitude * growth);
        _badge.anchoredPosition = origin + delta * growth;
        float meters = Vector3.Distance(camera.transform.position, position);
        float scale = Mathf.Clamp(18f / Mathf.Max(1f, meters), _scaleLimits.x, _scaleLimits.y);
        if (_hasEnemyPortrait)
        {
            scale *= _enemyPortraitScale;
        }
        float popTime = Mathf.Clamp01((elapsed - _riseSeconds * 0.65f) / 0.22f);
        float pop = 1f + 2.70158f * Mathf.Pow(popTime - 1f, 3f) + 1.70158f * Mathf.Pow(popTime - 1f, 2f);
        _badge.localScale = Vector3.one * scale * Mathf.Max(0f, pop);
        _group.alpha = Mathf.Clamp01(1f - (elapsed - duration) / _fadeSeconds);
        _distance.text = Mathf.RoundToInt(meters) + " m";
    }
}
