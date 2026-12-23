using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class WordNoteUI : MonoBehaviour
{
    private enum DisplayState
    {
        Hidden,
        Entering,
        Showing,
        Exiting
    }

    private static WordNoteUI _instance;

    [Header("默认文字样式")]
    [SerializeField, InspectorName("默认字体")] private TMP_FontAsset _defaultFont;
    [SerializeField, InspectorName("默认字号"), Min(1f)] private float _defaultFontSize = 42f;
    [SerializeField, InspectorName("默认文字颜色")] private Color _defaultFontColor = Color.white;
    [SerializeField, InspectorName("默认文字居中")] private bool _defaultCentered = true;
    [SerializeField, InspectorName("默认描边颜色")] private Color _defaultOutlineColor = Color.black;
    [SerializeField, InspectorName("默认 TMP 图标资源")] private TMP_SpriteAsset _defaultSpriteAsset;
    [SerializeField, InspectorName("默认停留时间"), Min(0f)] private float _defaultDuration = 2f;

    [Header("上浮动画")]
    [SerializeField, InspectorName("上浮距离"), Min(0f)] private float _floatDistance = 36f;
    [SerializeField, InspectorName("进入时间"), Min(0f)] private float _enterDuration = 0.2f;
    [SerializeField, InspectorName("离开时间"), Min(0f)] private float _exitDuration = 0.18f;
    [SerializeField, Range(0f, 1f), InspectorName("一次性提示起点屏幕高度")] private float _transientHeight = 0.2f;
    [SerializeField, Range(0f, 1f), InspectorName("一次性提示终点屏幕高度")] private float _transientEndHeight = 0.4f;
    [SerializeField, Min(0.01f), InspectorName("一次性提示上浮减速强度")] private float _transientRiseSharpness = 5f;
    [SerializeField, Min(0f), InspectorName("一次性提示右移距离")] private float _transientExitDistance = 120f;
    [SerializeField, Min(0.01f), InspectorName("一次性提示退场时间")] private float _transientExitDuration = 0.45f;

    [Header("屏幕适配")]
    [SerializeField, InspectorName("安全区域")] private RectTransform _safeArea;
    [SerializeField, InspectorName("底部文字")] private TextMeshProUGUI _text;
    [SerializeField, InspectorName("跨场景保留")] private bool _dontDestroyOnLoad = true;

    [Header("堆叠区域")]
    [SerializeField, InspectorName("区域组件")] private List<WordNoteStackRegionUI> _stackRegions =
        new List<WordNoteStackRegionUI>();

    private readonly List<WordNoteRequest> _queue = new List<WordNoteRequest>();
    private WordNoteRequest _active;
    private int _nextId;
    private int _screenWidth;
    private int _screenHeight;
    private Rect _lastSafeArea;
    private TMP_FontAsset _prefabFont;
    private DisplayState _displayState;
    private Vector2 _basePosition;
    private Vector2 _exitStartPosition;
    private float _exitStartAlpha;
    private float _animationTime;
    private TextMeshProUGUI _transientText;
    private Coroutine _transientRoutine;

    public static WordNoteUI Instance
    {
        get
        {
            return _instance;
        }
    }

    public float DefaultDuration
    {
        get
        {
            return _defaultDuration;
        }
    }

    public int QueueCount
    {
        get
        {
            return _queue.Count;
        }
    }

    public WordNoteStyle DefaultStyle
    {
        get
        {
            return new WordNoteStyle(
                _defaultFont,
                _defaultFontSize,
                _defaultFontColor,
                _defaultCentered,
                _defaultOutlineColor,
                _defaultSpriteAsset);
        }
    }

    private void Awake()
    {
        if (_instance && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        if (_dontDestroyOnLoad)
        {
            DontDestroyOnLoad(gameObject);
        }

        if (!_safeArea || !_text)
        {
            Debug.LogError($"{name} 缺少安全区或文字引用。", this);
            enabled = false;
            return;
        }

        _prefabFont = _text.font;
        _basePosition = _text.rectTransform.anchoredPosition;
        _text.gameObject.SetActive(false);
        _displayState = DisplayState.Hidden;
        RefreshSafeArea(true);
    }

    private void OnEnable()
    {
        if (_instance && _instance != this)
        {
            enabled = false;
            return;
        }
        _instance = this;
    }

    private void Update()
    {
        RefreshSafeArea(false);

        switch (_displayState)
        {
            case DisplayState.Entering:
                UpdateEnter();
                break;
            case DisplayState.Showing:
                UpdateShowing();
                break;
            case DisplayState.Exiting:
                UpdateExit();
                break;
        }
    }

    private void OnDisable()
    {
        StopTransient();
        Clear();
        if (_instance == this)
        {
            _instance = null;
        }
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    public WordNoteHandle Enqueue(
        string content,
        WordNoteStyle style,
        float duration)
    {
        return Enqueue(WordNoteRegion.Bottom, content, style, duration);
    }

    public void ShowTransient(string content, float duration)
    {
        if (string.IsNullOrWhiteSpace(content) || !_text)
        {
            return;
        }

        StopTransient();
        Transform screenRoot = _text.canvas ? _text.canvas.rootCanvas.transform : _text.transform.parent;
        _transientText = Instantiate(_text, screenRoot);
        _transientText.name = "一次性上浮提示";
        _transientText.text = content;
        _transientText.alpha = 0f;
        _transientText.gameObject.SetActive(true);
        ApplyStyle(_transientText, DefaultStyle);
        _transientText.enableAutoSizing = false;
        _transientText.fontSize *= 0.5f;
        _transientText.alignment = TextAlignmentOptions.Center;
        _transientText.raycastTarget = false;
        RectTransform rect = _transientText.rectTransform;
        rect.anchorMin = new Vector2(0.08f, _transientHeight);
        rect.anchorMax = new Vector2(0.92f, _transientHeight);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(0f, 140f);
        _transientRoutine = StartCoroutine(AnimateTransient(Mathf.Max(0f, duration)));
    }

    public WordNoteHandle Enqueue(
        WordNoteRegion region,
        string content,
        WordNoteStyle style,
        float duration)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        _nextId++;
        WordNoteRequest request = new WordNoteRequest
        {
            Id = _nextId,
            Region = region,
            Content = content,
            Style = style,
            Duration = Mathf.Max(0f, duration),
            Remaining = Mathf.Max(0f, duration)
        };

        if (region != WordNoteRegion.Bottom)
        {
            WordNoteStackRegionUI stackRegion = FindStackRegion(region);
            if (!stackRegion || !stackRegion.Add(request))
            {
                Debug.LogWarning($"[WordNote] 区域 {region} 尚未配置。", this);
                return null;
            }

            return new WordNoteHandle(this, request.Id);
        }

        _queue.Add(request);
        TryShowNext();
        return new WordNoteHandle(this, request.Id);
    }

    public bool Contains(int id)
    {
        for (int i = 0; i < _queue.Count; i++)
        {
            if (_queue[i].Id == id)
            {
                return true;
            }
        }

        for (int i = 0; i < _stackRegions.Count; i++)
        {
            WordNoteStackRegionUI stackRegion = _stackRegions[i];
            if (stackRegion && stackRegion.Contains(id))
            {
                return true;
            }
        }

        return false;
    }

    public bool Close(int id)
    {
        int index = FindIndex(id);
        if (index < 0)
        {
            for (int i = 0; i < _stackRegions.Count; i++)
            {
                WordNoteStackRegionUI stackRegion = _stackRegions[i];
                if (stackRegion && stackRegion.Close(id))
                {
                    return true;
                }
            }

            return false;
        }

        bool wasActive = _active != null && _active.Id == id;
        if (wasActive)
        {
            StartExit();
        }
        else
        {
            _queue.RemoveAt(index);
        }

        return true;
    }

    public void Clear()
    {
        Clear(WordNoteRegion.Bottom);
        for (int i = 0; i < _stackRegions.Count; i++)
        {
            WordNoteStackRegionUI stackRegion = _stackRegions[i];
            if (stackRegion)
            {
                stackRegion.Clear();
            }
        }
    }

    public void Clear(WordNoteRegion region)
    {
        if (region == WordNoteRegion.Bottom)
        {
            _queue.Clear();
            _active = null;
            HideText();
            return;
        }

        WordNoteStackRegionUI stackRegion = FindStackRegion(region);
        if (stackRegion)
        {
            stackRegion.Clear();
        }
    }

    private void TryShowNext()
    {
        if (_active != null || _queue.Count == 0 || !_text)
        {
            return;
        }

        _active = _queue[0];
        _active.Remaining = _active.Duration;
        _text.text = _active.Content;
        _text.alpha = 0f;
        _text.gameObject.SetActive(true);
        ApplyStyle(_active.Style);
        _animationTime = 0f;
        _text.rectTransform.anchoredPosition =
            _basePosition + Vector2.down * _floatDistance;
        _text.alpha = 0f;

        if (_enterDuration <= 0f)
        {
            CompleteEnter();
            return;
        }

        _displayState = DisplayState.Entering;
    }

    private void UpdateEnter()
    {
        if (_active == null)
        {
            return;
        }

        _animationTime += Time.unscaledDeltaTime;
        float progress = Mathf.Clamp01(_animationTime / _enterDuration);
        float easedProgress = Mathf.SmoothStep(0f, 1f, progress);
        _text.rectTransform.anchoredPosition = Vector2.LerpUnclamped(
            _basePosition + Vector2.down * _floatDistance,
            _basePosition,
            easedProgress);
        _text.alpha = easedProgress;
        if (progress >= 1f)
        {
            CompleteEnter();
        }
    }

    private void CompleteEnter()
    {
        _text.rectTransform.anchoredPosition = _basePosition;
        _text.alpha = 1f;
        _active.Remaining = _active.Duration;
        _displayState = DisplayState.Showing;
    }

    private void UpdateShowing()
    {
        if (_active == null || _active.Duration <= 0f)
        {
            return;
        }

        _active.Remaining -= Time.unscaledDeltaTime;
        if (_active.Remaining <= 0f)
        {
            StartExit();
        }
    }

    private void StartExit()
    {
        if (_active == null || _displayState == DisplayState.Exiting)
        {
            return;
        }

        _animationTime = 0f;
        _exitStartPosition = _text.rectTransform.anchoredPosition;
        _exitStartAlpha = _text.alpha;
        if (_exitDuration <= 0f)
        {
            CompleteExit();
            return;
        }

        _displayState = DisplayState.Exiting;
    }

    private void UpdateExit()
    {
        _animationTime += Time.unscaledDeltaTime;
        float progress = Mathf.Clamp01(_animationTime / _exitDuration);
        float easedProgress = Mathf.SmoothStep(0f, 1f, progress);
        _text.rectTransform.anchoredPosition = Vector2.LerpUnclamped(
            _exitStartPosition,
            _exitStartPosition + Vector2.up * _floatDistance,
            easedProgress);
        _text.alpha = Mathf.LerpUnclamped(
            _exitStartAlpha,
            0f,
            easedProgress);
        if (progress >= 1f)
        {
            CompleteExit();
        }
    }

    private void CompleteExit()
    {
        if (_active == null)
        {
            HideText();
            return;
        }

        int id = _active.Id;
        _active = null;
        int index = FindIndex(id);
        if (index >= 0)
        {
            _queue.RemoveAt(index);
        }

        HideText();
        TryShowNext();
    }

    private void ApplyStyle(WordNoteStyle style)
    {
        ApplyStyle(_text, style);
    }

    private void ApplyStyle(TMP_Text target, WordNoteStyle style)
    {
        TMP_FontAsset font = style.Font
            ? style.Font
            : _defaultFont
                ? _defaultFont
                : _prefabFont;
        float fontSize = style.FontSize > 0f
            ? style.FontSize
            : _defaultFontSize;

        if (font)
        {
            target.font = font;
        }

        target.fontSize = fontSize;
        target.color = style.FontColor;
        target.alignment = style.AlignRight
            ? TextAlignmentOptions.Right
            : style.Centered
                ? TextAlignmentOptions.Center
                : TextAlignmentOptions.Left;
        target.outlineColor = style.OutlineColor;
        target.outlineWidth = 0.08f;
        target.spriteAsset = style.SpriteAsset
            ? style.SpriteAsset
            : _defaultSpriteAsset;
    }

    private IEnumerator AnimateTransient(float duration)
    {
        RectTransform rect = _transientText.rectTransform;
        float elapsed = 0f;
        Vector2 enterStart = Vector2.zero;
        RectTransform screen = rect.parent as RectTransform;
        float riseDistance = screen ? screen.rect.height * Mathf.Max(0f, _transientEndHeight - _transientHeight) : 0f;
        Vector2 riseTarget = Vector2.up * riseDistance;
        float sharpness = Mathf.Max(0.01f, _transientRiseSharpness);
        float riseProgress = 0f;
        float fadeInDuration = Mathf.Max(0.01f, _enterDuration * 0.5f);
        rect.anchoredPosition = enterStart;
        _transientText.alpha = 0f;
        while (riseProgress < 0.97f && elapsed < Mathf.Max(fadeInDuration, duration))
        {
            elapsed += Time.unscaledDeltaTime;
            riseProgress = 1f - Mathf.Exp(-sharpness * elapsed);
            rect.anchoredPosition = Vector2.LerpUnclamped(enterStart, riseTarget, riseProgress);
            _transientText.alpha = Mathf.Clamp01(elapsed / fadeInDuration);
            yield return null;
        }

        float riseElapsed = elapsed;
        float exitStartAlpha = _transientText.alpha;
        elapsed = 0f;
        while (elapsed < _transientExitDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.SmoothStep(0f, 1f,
                Mathf.Clamp01(elapsed / _transientExitDuration));
            riseProgress = 1f - Mathf.Exp(-sharpness * (riseElapsed + elapsed));
            rect.anchoredPosition = Vector2.LerpUnclamped(enterStart, riseTarget, riseProgress) +
                Vector2.right * (_transientExitDistance * progress);
            _transientText.alpha = exitStartAlpha * (1f - progress);
            yield return null;
        }

        Destroy(_transientText.gameObject);
        _transientText = null;
        _transientRoutine = null;
    }

    private void StopTransient()
    {
        if (_transientRoutine != null)
        {
            StopCoroutine(_transientRoutine);
            _transientRoutine = null;
        }

        if (_transientText)
        {
            Destroy(_transientText.gameObject);
            _transientText = null;
        }
    }

    private void HideText()
    {
        if (!_text)
        {
            return;
        }

        _text.text = string.Empty;
        _text.alpha = 0f;
        _text.rectTransform.anchoredPosition = _basePosition;
        _text.gameObject.SetActive(false);
        _displayState = DisplayState.Hidden;
    }

    private void RefreshSafeArea(bool force)
    {
        if (!_safeArea || Screen.width <= 0 || Screen.height <= 0)
        {
            return;
        }

        Rect safeArea = Screen.safeArea;
        if (!force &&
            _screenWidth == Screen.width &&
            _screenHeight == Screen.height &&
            _lastSafeArea == safeArea)
        {
            return;
        }

        _screenWidth = Screen.width;
        _screenHeight = Screen.height;
        _lastSafeArea = safeArea;
        _safeArea.anchorMin = new Vector2(
            safeArea.xMin / Screen.width,
            safeArea.yMin / Screen.height);
        _safeArea.anchorMax = new Vector2(
            safeArea.xMax / Screen.width,
            safeArea.yMax / Screen.height);
        _safeArea.offsetMin = Vector2.zero;
        _safeArea.offsetMax = Vector2.zero;
    }

    private int FindIndex(int id)
    {
        for (int i = 0; i < _queue.Count; i++)
        {
            if (_queue[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    private WordNoteStackRegionUI FindStackRegion(WordNoteRegion region)
    {
        for (int i = 0; i < _stackRegions.Count; i++)
        {
            WordNoteStackRegionUI stackRegion = _stackRegions[i];
            if (stackRegion &&
                stackRegion.Region == region &&
                stackRegion.IsReady)
            {
                return stackRegion;
            }
        }

        return null;
    }
}
