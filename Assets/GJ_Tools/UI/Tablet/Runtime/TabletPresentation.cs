using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class TabletPresentation : MonoBehaviour
{
    [Header("公共平板层级")]
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private RectTransform _motionRoot;
    [SerializeField] private RectTransform _screenContentRoot;
    [SerializeField] private GameObject _loadingOverlay;
    [SerializeField] private Image _loadingImage;
    [SerializeField] private Sprite[] _loadingFrames = Array.Empty<Sprite>();
    [SerializeField] private TabletPresentationProfileSO _profile;

    private Vector2 _shownPosition;
    private Coroutine _motionRoutine;
    private Coroutine _loadingRoutine;
    private bool _holdLoading;
    private bool _isTransitioning;

    public RectTransform ScreenContentRoot { get { return _screenContentRoot; } }
    public bool IsOpen { get; private set; }
    public bool IsTransitioning { get { return _isTransitioning; } }
    public event Action Opened;
    public event Action Closed;
    public event Action LoadingFinished;

    private void Awake()
    {
        if (_motionRoot)
        {
            _shownPosition = _motionRoot.anchoredPosition;
        }
        ApplyHiddenState();
    }

    public void Open(bool showLoading = true, bool holdLoading = false)
    {
        gameObject.SetActive(true);
        IsOpen = true;
        _holdLoading = holdLoading;
        StopRoutines();
        _motionRoutine = StartCoroutine(AnimateOpen());
        if (showLoading)
        {
            _loadingRoutine = StartCoroutine(AnimateLoading());
        }
        else
        {
            SetLoadingVisible(false);
        }
    }

    public void FinishLoading()
    {
        _holdLoading = false;
    }

    public void PlayLoadingTransition(Action switchContent)
    {
        if (!isActiveAndEnabled || _isTransitioning)
        {
            return;
        }

        if (_loadingRoutine != null)
        {
            StopCoroutine(_loadingRoutine);
        }
        _loadingRoutine = StartCoroutine(AnimateLoadingTransition(switchContent));
    }

    public void Close(bool immediate = false)
    {
        if (!gameObject.activeSelf)
        {
            return;
        }
        IsOpen = false;
        StopRoutines();
        if (immediate)
        {
            ApplyHiddenState();
            gameObject.SetActive(false);
            Closed?.Invoke();
            return;
        }
        _motionRoutine = StartCoroutine(AnimateClose());
    }

    private IEnumerator AnimateOpen()
    {
        float duration = _profile ? _profile.OpenDuration : 0.42f;
        Vector2 hiddenOffset = _profile
            ? _profile.HiddenOffset
            : new Vector2(0f, -1180f);
        if (_motionRoot)
        {
            _motionRoot.anchoredPosition = _shownPosition + hiddenOffset;
        }
        if (_canvasGroup)
        {
            _canvasGroup.alpha = 0f;
            _canvasGroup.interactable = true;
            _canvasGroup.blocksRaycasts = true;
        }
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(elapsed / duration), 3f);
            if (_motionRoot)
            {
                _motionRoot.anchoredPosition = Vector2.LerpUnclamped(
                    _shownPosition + hiddenOffset,
                    _shownPosition,
                    t);
            }
            if (_canvasGroup)
            {
                _canvasGroup.alpha = t;
            }
            yield return null;
        }
        if (_motionRoot)
        {
            _motionRoot.anchoredPosition = _shownPosition;
        }
        if (_canvasGroup)
        {
            _canvasGroup.alpha = 1f;
        }
        _motionRoutine = null;
        Opened?.Invoke();
    }

    private IEnumerator AnimateClose()
    {
        float duration = _profile ? _profile.CloseDuration : 0.24f;
        Vector2 hiddenOffset = _profile
            ? _profile.HiddenOffset
            : new Vector2(0f, -1180f);
        Vector2 start = _motionRoot ? _motionRoot.anchoredPosition : _shownPosition;
        float startAlpha = _canvasGroup ? _canvasGroup.alpha : 1f;
        if (_canvasGroup)
        {
            _canvasGroup.interactable = false;
            _canvasGroup.blocksRaycasts = false;
        }
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            t *= t;
            if (_motionRoot)
            {
                _motionRoot.anchoredPosition = Vector2.LerpUnclamped(
                    start,
                    _shownPosition + hiddenOffset,
                    t);
            }
            if (_canvasGroup)
            {
                _canvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, t);
            }
            yield return null;
        }
        ApplyHiddenState();
        _motionRoutine = null;
        gameObject.SetActive(false);
        Closed?.Invoke();
    }

    private IEnumerator AnimateLoading()
    {
        SetLoadingVisible(true);
        float duration = _profile ? _profile.LoadingDuration : 0.475f;
        float loops = _profile ? _profile.LoadingLoops : 1.2f;
        float elapsed = 0f;
        while (elapsed < duration || _holdLoading)
        {
            elapsed += Time.unscaledDeltaTime;
            if (_loadingImage && _loadingFrames != null && _loadingFrames.Length > 0)
            {
                float normalized = elapsed / duration;
                int frame = Mathf.FloorToInt(normalized * _loadingFrames.Length * loops) %
                    _loadingFrames.Length;
                _loadingImage.sprite = _loadingFrames[frame];
            }
            yield return null;
        }
        SetLoadingVisible(false);
        _loadingRoutine = null;
        LoadingFinished?.Invoke();
    }

    private IEnumerator AnimateLoadingTransition(Action switchContent)
    {
        _isTransitioning = true;
        if (_canvasGroup)
        {
            _canvasGroup.interactable = false;
        }
        SetLoadingVisible(true);

        float duration = _profile ? _profile.LoadingDuration : 0.475f;
        float loops = _profile ? _profile.LoadingLoops : 1.2f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            ApplyLoadingFrame(elapsed, duration, loops);
            yield return null;
        }

        switchContent?.Invoke();
        SetLoadingVisible(false);
        if (_canvasGroup && IsOpen)
        {
            _canvasGroup.interactable = true;
        }
        _isTransitioning = false;
        _loadingRoutine = null;
        LoadingFinished?.Invoke();
    }

    private void ApplyLoadingFrame(float elapsed, float duration, float loops)
    {
        if (!_loadingImage || _loadingFrames == null || _loadingFrames.Length == 0)
        {
            return;
        }

        float normalized = elapsed / Mathf.Max(0.001f, duration);
        int frame = Mathf.FloorToInt(normalized * _loadingFrames.Length * loops) %
            _loadingFrames.Length;
        _loadingImage.sprite = _loadingFrames[frame];
    }

    private void SetLoadingVisible(bool visible)
    {
        if (_loadingOverlay)
        {
            _loadingOverlay.SetActive(visible);
        }
    }

    private void ApplyHiddenState()
    {
        Vector2 hiddenOffset = _profile
            ? _profile.HiddenOffset
            : new Vector2(0f, -1180f);
        if (_motionRoot)
        {
            _motionRoot.anchoredPosition = _shownPosition + hiddenOffset;
        }
        if (_canvasGroup)
        {
            _canvasGroup.alpha = 0f;
            _canvasGroup.interactable = false;
            _canvasGroup.blocksRaycasts = false;
        }
        SetLoadingVisible(false);
    }

    private void StopRoutines()
    {
        if (_motionRoutine != null)
        {
            StopCoroutine(_motionRoutine);
            _motionRoutine = null;
        }
        if (_loadingRoutine != null)
        {
            StopCoroutine(_loadingRoutine);
            _loadingRoutine = null;
        }
        _isTransitioning = false;
    }
}
