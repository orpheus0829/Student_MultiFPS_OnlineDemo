using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PlayerThrowableStatusCtrl : MonoBehaviour
{
    private struct Exposure
    {
        public float InitialOpacity;
        public float StartedAt;
        public float Duration;
        public float HoldDuration;
        public float MoveMultiplier;
        public float LookMultiplier;
        public ThrowableEffectType EffectType;
        public Vector3 SourcePosition;
    }

    private readonly List<Exposure> _exposures = new List<Exposure>();
    private CharacterHealth _health;
    private PlayerControlAuthorityCtrl _authority;
    private Canvas _canvas;
    private Image _whiteout;
    private float _moveMultiplier = 1f;
    private float _lookMultiplier = 1f;
    private float _opacity;
    private float _lastRefreshTime;
    private ThrowableEffectType _dominantEffectType;
    private Vector3 _dominantSourcePosition;

    public bool IsAffected { get { return _exposures.Count > 0; } }
    public float MoveMultiplier { get { RefreshSimulationStatus(); return _moveMultiplier; } }
    public float LookMultiplier { get { RefreshSimulationStatus(); return _lookMultiplier; } }
    public float Opacity { get { return _opacity; } }
    public ThrowableEffectType DominantEffectType { get { return _dominantEffectType; } }
    public Vector3 DominantSourcePosition { get { return _dominantSourcePosition; } }

    private void Awake()
    {
        TryGetComponent(out _health);
        TryGetComponent(out _authority);
    }

    private void Update()
    {
        if (!IsAffected) return;
        if (_health && _health.IsDead)
        {
            Clear();
            return;
        }
        RefreshStatus();
    }

    private void OnDisable()
    {
        Clear();
    }

    public void Apply(float duration, float holdDuration, float moveMultiplier = 1f,
        float lookMultiplier = 1f, float initialOpacity = 1f,
        ThrowableEffectType effectType = ThrowableEffectType.Flash,
        Vector3 sourcePosition = default)
    {
        if (!isActiveAndEnabled || _health && _health.IsDead || duration <= 0f)
        {
            return;
        }
        _exposures.Add(new Exposure
        {
            InitialOpacity = Mathf.Clamp01(initialOpacity),
            StartedAt = GameplaySimulation.Time(this),
            Duration = duration,
            HoldDuration = Mathf.Clamp(holdDuration, 0f, duration),
            MoveMultiplier = Mathf.Clamp01(moveMultiplier),
            LookMultiplier = Mathf.Clamp01(lookMultiplier),
            EffectType = effectType,
            SourcePosition = sourcePosition
        });
        RefreshStatus();
    }

    private void RefreshSimulationStatus()
    {
        if (IsAffected && GameplaySimulation.IsReplay(this) && GameplaySimulation.Time(this) != _lastRefreshTime)
            RefreshStatus();
    }

    private void RefreshStatus()
    {
        _lastRefreshTime = GameplaySimulation.Time(this);
        _opacity = 0f;
        _moveMultiplier = 1f;
        _lookMultiplier = 1f;
        float dominantOpacity = 0f;
        _dominantEffectType = ThrowableEffectType.Flash;
        _dominantSourcePosition = transform.position;
        for (int i = _exposures.Count - 1; i >= 0; i--)
        {
            Exposure exposure = _exposures[i];
            float elapsed = _lastRefreshTime - exposure.StartedAt;
            if (elapsed >= exposure.Duration)
            {
                _exposures.RemoveAt(i);
                continue;
            }
            float fade = 1f - Mathf.Clamp01((elapsed - exposure.HoldDuration) /
                Mathf.Max(0.001f, exposure.Duration - exposure.HoldDuration));
            float opacity = fade * exposure.InitialOpacity;
            if (opacity > dominantOpacity)
            {
                dominantOpacity = opacity;
                _dominantEffectType = exposure.EffectType;
                _dominantSourcePosition = exposure.SourcePosition;
            }
            _opacity = Mathf.Max(_opacity, opacity);
            _moveMultiplier = Mathf.Min(_moveMultiplier, exposure.MoveMultiplier);
            _lookMultiplier = Mathf.Min(_lookMultiplier, exposure.LookMultiplier);
        }
        bool visible = _opacity > 0f && (!_authority || _authority.IsLocallyControlled) &&
            !GameplaySimulation.IsReplay(this);
        if (visible && !_canvas)
        {
            CreateWhiteout();
        }
        if (_canvas)
        {
            _canvas.enabled = visible;
            _whiteout.color = new Color(1f, 1f, 1f, _opacity);
        }
    }

    private void CreateWhiteout()
    {
        GameObject root = new GameObject("投掷物闪白", typeof(RectTransform), typeof(Canvas));
        root.transform.SetParent(transform, false);
        _canvas = root.GetComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = short.MinValue;
        GameObject imageObject = new GameObject("白色遮罩", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        imageObject.transform.SetParent(root.transform, false);
        _whiteout = imageObject.GetComponent<Image>();
        _whiteout.raycastTarget = false;
        RectTransform rect = _whiteout.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private void Clear()
    {
        _exposures.Clear();
        _moveMultiplier = 1f;
        _lookMultiplier = 1f;
        _opacity = 0f;
        _dominantEffectType = ThrowableEffectType.Flash;
        _dominantSourcePosition = transform.position;
        if (_canvas)
        {
            _canvas.enabled = false;
        }
    }

}

