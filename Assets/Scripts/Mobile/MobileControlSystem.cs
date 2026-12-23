using TMPro;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MobileControlSystem : MonoBehaviour
{
    private enum ControlContext
    {
        Lobby = 0,
        Combat = 1
    }

    [Serializable]
    private sealed class LayoutEntry
    {
        public string Action;
        public Vector2 Position = new Vector2(0.5f, 0.5f);
        public float Size = 96f;
        public float Opacity = MobileControlSystem.DefaultButtonOpacity;
        public bool FollowOnDrag;
        public bool ShowOnlyOnTouch;
    }

    [Serializable]
    private sealed class LayoutDocument
    {
        public List<LayoutEntry> Entries = new List<LayoutEntry>();
    }

    private sealed class CircleImage : Image
    {
        public override bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (!raycastTarget) return true;
            RectTransform rect = transform as RectTransform;
            if (!rect) return true;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screenPoint, eventCamera,
                out Vector2 local)) return false;
            Vector2 size = rect.rect.size;
            float radius = Mathf.Min(size.x, size.y) * 0.5f * ButtonVisibleScale;
            return local.sqrMagnitude <= radius * radius;
        }
    }

    private sealed class RuntimeButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler
    {
        public MobileControlSystem Owner;
        public GJInputAction Action;
        public RectTransform Rect;
        public Image Background;
        public Image Icon;
        public Text Label;
        public Outline SelectionOutline;
        public float Opacity = MobileControlSystem.DefaultButtonOpacity;
        public bool IsDragging;
        public bool FollowOnDrag;
        public bool ShowOnlyOnTouch;
        private bool _pressed;
        private bool _latched;
        private bool _signalHeld;
        private bool _signalLong;
        private int _signalPointer = -1;
        private float _signalStart;
        private int _lookPointer = -1;
        private int _pointerId = -1;
        private Vector2 _followHomeNormalized;
        private bool _hasFollowHome;

        private bool SupportsDragLook()
        {
            if (Owner == null) return false;
            if (Action == GJInputAction.Aim || Action == GJInputAction.ThrowTactical || Action == GJInputAction.ThrowDamage)
                return true;
            return Action == GJInputAction.Fire && Owner.IsFireFollowActive;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (Owner == null) return;
            if (Owner._editing)
            {
                Owner.SelectButton(this);
                return;
            }
            _pointerId = eventData.pointerId;
            if (SupportsDragLook()) _lookPointer = eventData.pointerId;
            if (IsToggleAction())
            {
                _latched = !_latched;
                _pressed = _latched;
                Owner.PressButton(Action, _pressed);
                ApplyPressedVisual(_pressed);
                return;
            }
            if (Action == GJInputAction.Signal)
            {
                if (_signalHeld) return;
                _signalHeld = true;
                _signalLong = false;
                _signalPointer = eventData.pointerId;
                _signalStart = Time.unscaledTime;
                ApplyPressedVisual(true);
                return;
            }
            if (FollowOnDrag) BeginFollow();
            _pressed = true;
            Owner.PressButton(Action, true);
            ApplyPressedVisual(true);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (Owner == null) return;
            if (Owner._editing)
            {
                IsDragging = false;
                return;
            }
            if (eventData.pointerId == _lookPointer) _lookPointer = -1;
            if (eventData.pointerId == _pointerId)
            {
                _pointerId = -1;
                if (FollowOnDrag) RestoreFollow();
            }
            if (IsToggleAction())
            {
                return;
            }
            if (Action == GJInputAction.Signal)
            {
                if (_signalHeld && eventData.pointerId == _signalPointer)
                {
                    _signalHeld = false;
                    _signalPointer = -1;
                    if (_signalLong) Owner.PressButton(GJInputAction.Signal, false);
                    else Owner.TriggerQuickSignal();
                    _signalLong = false;
                }
                ApplyPressedVisual(false);
                return;
            }
            _pressed = false;
            Owner.PressButton(Action, false);
            ApplyPressedVisual(false);
        }

        private bool IsToggleAction()
        {
            return Owner != null && Owner.IsToggleAction(Action);
        }

        private void BeginFollow()
        {
            if (!Rect) return;
            _followHomeNormalized = new Vector2(Rect.anchorMin.x, Rect.anchorMin.y);
            _hasFollowHome = true;
            Rect.SetAsLastSibling();
        }

        private void RestoreFollow()
        {
            if (!_hasFollowHome || !Rect) return;
            _hasFollowHome = false;
            Rect.anchorMin = _followHomeNormalized;
            Rect.anchorMax = _followHomeNormalized;
            Rect.anchoredPosition = Vector2.zero;
        }

        public void TickSignalHold(float now)
        {
            if (!_signalHeld || _signalLong || Owner == null) return;
            if (now - _signalStart < MobileControlSystem.SignalHoldSeconds) return;
            _signalLong = true;
            Owner.PressButton(GJInputAction.Signal, true);
        }

        public void ReleaseFromOwner()
        {
            if (_pressed && Owner != null)
            {
                _pressed = false;
                Owner.PressButton(Action, false);
            }
            _latched = false;
            ResetVisualState();
        }

        public void ReleaseDisabledToggle()
        {
            if (!_latched || Owner == null || Owner.IsToggleAction(Action)) return;
            _latched = false;
            _pressed = false;
            Owner.PressButton(Action, false);
            ApplyPressedVisual(false);
        }

        public void ResetVisualState()
        {
            if (_latched && Owner != null) Owner.PressButton(Action, false);
            _latched = false;
            IsDragging = false;
            _pressed = false;
            _signalHeld = false;
            _signalLong = false;
            _signalPointer = -1;
            _lookPointer = -1;
            _pointerId = -1;
            RestoreFollow();
            transform.localScale = Vector3.one;
            if (Background && Owner != null) Background.color = MobileControlSystem.WithOpacity(Owner._idleColor, Opacity);
        }

        private void ApplyPressedVisual(bool pressed)
        {
            if (Background && Owner != null)
                Background.color = MobileControlSystem.WithOpacity(pressed ? Owner._pressedColor : Owner._idleColor,
                    pressed ? Mathf.Min(1f, Opacity + 0.12f) : Opacity);
            transform.localScale = pressed ? Vector3.one * 0.92f : Vector3.one;
        }

        private void OnDisable()
        {
            IsDragging = false;
            _pressed = false;
            _latched = false;
            _signalHeld = false;
            _signalLong = false;
            _signalPointer = -1;
            _lookPointer = -1;
            _pointerId = -1;
            RestoreFollow();
            transform.localScale = Vector3.one;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (Owner && Owner._editing)
            {
                IsDragging = true;
                Owner.SelectButton(this);
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Owner == null) return;
            if (Owner._editing)
            {
                if (IsDragging) Owner.DragEditorItem(Rect, eventData);
                return;
            }
            if (Action == GJInputAction.Signal)
            {
                if (_signalHeld && _signalLong && eventData.pointerId == _signalPointer)
                    Owner.AddLook(eventData.delta * MobileControlSystem.LookDragSensitivity);
                return;
            }
            if (_lookPointer == eventData.pointerId && SupportsDragLook())
                Owner.AddLook(eventData.delta * MobileControlSystem.LookDragSensitivity);
            if (FollowOnDrag && eventData.pointerId == _pointerId)
                Owner.DragFollowingButton(Rect, eventData);
        }
    }

    private sealed class TouchLookArea : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        public MobileControlSystem Owner;
        private int _pointerId = -1;

        public void OnPointerDown(PointerEventData eventData)
        {
            _pointerId = eventData.pointerId;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId == _pointerId) _pointerId = -1;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Owner == null || Owner._editing) return;
            if (eventData.pointerId != _pointerId) return;
            if (Input.touchCount >= 2) return;
            Owner.AddLook(eventData.delta * 0.65f);
        }
    }

    private sealed class Joystick : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler
    {
        public MobileControlSystem Owner;
        public RectTransform Area;
        public RectTransform Knob;
        public Image Background;
        public Outline SelectionOutline;
        public Text Label;
        public float Opacity = MobileControlSystem.DefaultButtonOpacity;
        public bool IsDragging;
        public bool ShowOnlyOnTouch;
        public bool IsHeld { get { return _held; } }
        public bool IdleHidden { get; private set; }
        private bool _held;
        private int _pointerId = -1;
        private int _editorPointer = -1;

        public void SetIdleHidden(bool hidden)
        {
            if (IdleHidden == hidden) return;
            IdleHidden = hidden;
            if (Knob) Knob.gameObject.SetActive(!hidden);
            RefreshBackground();
        }

        public void RefreshBackground()
        {
            if (!Background || Owner == null) return;
            bool selected = Owner._selectedJoystick == this;
            Color baseColor = selected ? Owner._selectedColor : Owner._joystickIdleColor;
            bool hidden = IdleHidden && !Owner._editing && !_held;
            Background.color = MobileControlSystem.WithOpacity(baseColor, hidden ? 0f : Opacity);
            Background.raycastTarget = true;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (Owner == null) return;
            if (Owner._editing)
            {
                _editorPointer = eventData.pointerId;
                Owner.SelectJoystick(this);
                return;
            }
            if (_held) return;
            _held = true;
            _pointerId = eventData.pointerId;
            if (IdleHidden) SetIdleHidden(false);
            UpdateValue(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (Owner == null) return;
            if (Owner._editing)
            {
                if (_editorPointer == eventData.pointerId || _editorPointer < 0)
                {
                    _editorPointer = -1;
                    IsDragging = false;
                }
                return;
            }
            if (!_held || eventData.pointerId != _pointerId) return;
            _held = false;
            _pointerId = -1;
            if (Knob) Knob.anchoredPosition = Vector2.zero;
            Owner.SetMove(Vector2.zero);
            Owner.SetSprint(false);
            if (ShowOnlyOnTouch && MobileControlSystem.HideJoystickIdleEnabled) SetIdleHidden(true);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (Owner == null) return;
            if (Owner._editing)
            {
                _editorPointer = eventData.pointerId;
                IsDragging = true;
                Owner.SelectJoystick(this);
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Owner == null) return;
            if (Owner._editing)
            {
                if (_editorPointer == eventData.pointerId || IsDragging)
                {
                    IsDragging = true;
                    Owner.DragEditorItem(Area, eventData);
                }
                return;
            }
            if (!_held || eventData.pointerId != _pointerId) return;
            UpdateValue(eventData);
        }

        public void ResetVisualState()
        {
            _held = false;
            _pointerId = -1;
            _editorPointer = -1;
            IsDragging = false;
            if (Knob) Knob.anchoredPosition = Vector2.zero;
            if (Owner != null) Owner.SetSprint(false);
            if (ShowOnlyOnTouch && Owner != null && MobileControlSystem.HideJoystickIdleEnabled && !Owner._editing)
                SetIdleHidden(true);
            RefreshBackground();
        }

        private void OnDisable()
        {
            _held = false;
            _pointerId = -1;
            _editorPointer = -1;
            IsDragging = false;
            if (Owner != null) Owner.SetSprint(false);
        }

        private void UpdateValue(PointerEventData eventData)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Area, eventData.position,
                eventData.pressEventCamera, out Vector2 point)) return;
            float radius = Mathf.Max(1f, Area.rect.width * 0.32f);
            Vector2 value = Vector2.ClampMagnitude(point / radius, 1f);
            if (Knob) Knob.anchoredPosition = value * radius * 0.6f;
            Owner.SetMove(value);
            Owner.SetSprint(value.magnitude >= MobileControlSystem.SprintJoystickThreshold);
        }
    }

    private const string Prefix = "GunDemo.MobileControls.";
    public const string FireFollowPreferenceKey = "GunDemo.Mobile.FireFollowMode";
    public const string AimTogglePreferenceKey = "GunDemo.Mobile.AimToggleMode";
    public const string HideJoystickIdlePreferenceKey = "GunDemo.Mobile.HideJoystickIdle";
    private const string DefaultsVersionKey = Prefix + "DefaultsVersion";
    private const int DefaultsVersion = 2;
    private const int PlanCount = 3;
    private const int DefaultCanvasOrder = 100;
    private const int EditorCanvasOrder = 10000;
    private const float MinimumButtonSize = 52f;
    private const float MaximumButtonSize = 320f;
    private const float DefaultButtonOpacity = 0.5f;
    private const float MinimumButtonOpacity = 0.1f;
    private const float SignalHoldSeconds = 0.28f;
    private const float LookDragSensitivity = 0.65f;
    private const float SprintJoystickThreshold = 0.85f;
    private const float PinchStep = 16f;
    private const float IconFillScale = 1.28f;
    private const float ButtonVisibleScale = 1056f / 1254f;
    private readonly Dictionary<string, RuntimeButton> _buttons = new Dictionary<string, RuntimeButton>();
    private readonly Dictionary<string, Button> _editorButtons = new Dictionary<string, Button>();
    private readonly List<LayoutEntry> _defaultCombat = new List<LayoutEntry>();
    private readonly List<LayoutEntry> _defaultLobby = new List<LayoutEntry>();
    private readonly HashSet<string> _layoutActions = new HashSet<string>(StringComparer.Ordinal);
    private ControlContext _context = ControlContext.Combat;
    private int _plan;
    private bool _editing;
    private RuntimeButton _selected;
    private Joystick _selectedJoystick;
    private Slider _sizeSlider;
    private Slider _opacitySlider;
    private RectTransform _playArea;
    private RectTransform _buttonLayer;
    private Joystick _joystick;
    private Canvas _canvas;
    private Image _editorBackdrop;
    private GameObject _editorPanel;
    private TMP_FontAsset _editorFont;
    private bool _controlsVisible;
    private readonly Color _idleColor = new Color(0.92f, 0.94f, 0.97f, DefaultButtonOpacity);
    private readonly Color _pressedColor = new Color(1f, 1f, 1f, 1f);
    private readonly Color _selectedColor = new Color(1f, 1f, 1f, 1f);
    private readonly Color _joystickIdleColor = new Color(1f, 1f, 1f, DefaultButtonOpacity);
    private Sprite _buttonSprite;
    private Sprite _knobSprite;
    private readonly Dictionary<string, Sprite> _buttonSprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
    private bool _sprintHeld;
    private int _pinchFingerA = -1;
    private int _pinchFingerB = -1;
    private float _pinchPreviousDistance;
    private float _pinchAccumulator;

    public bool IsLayoutEditorOpen { get { return _editing; } }
    public bool ControlsVisible { get { return _controlsVisible; } }
    public static MobileControlSystem Instance { get; private set; }
    public static bool FireFollowEnabled { get { return PlayerPrefs.GetInt(FireFollowPreferenceKey, 1) != 0; } }
    public static bool AimToggleEnabled { get { return PlayerPrefs.GetInt(AimTogglePreferenceKey, 1) != 0; } }
    public static bool HideJoystickIdleEnabled { get { return PlayerPrefs.GetInt(HideJoystickIdlePreferenceKey, 1) != 0; } }
    public static bool UsesTouchUi
    {
        get
        {
            if (Application.platform == RuntimePlatform.Android) return true;
            return Instance != null && Instance._controlsVisible;
        }
    }

    private bool IsFireFollowActive
    {
        get { return FireFollowEnabled && _context == ControlContext.Combat; }
    }

    private bool IsToggleAction(GJInputAction action)
    {
        return action == GJInputAction.Aim && AimToggleEnabled;
    }

    private RectTransform SelectedRect
    {
        get
        {
            if (_selected) return _selected.Rect;
            return _selectedJoystick ? _selectedJoystick.Area : null;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<MobileControlSystem>() != null) return;
        GameObject root = new GameObject("MobileControlSystem");
        root.AddComponent<MobileControlSystem>();
        DontDestroyOnLoad(root);
    }

    private void Awake()
    {
        Instance = this;
        BuildDefaults();
        ResetLegacyLayoutsIfNeeded();
        BuildCanvas();
        if (_canvas) _canvas.enabled = false;
        ApplyContextForPlayer();
    }

    private void OnDestroy()
    {
        ResetTouchState();
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (!ShouldShowControls())
        {
            if (_controlsVisible) ResetTouchState();
            _controlsVisible = false;
            if (_canvas) _canvas.enabled = false;
            return;
        }
        _controlsVisible = true;
        if (EventSystem.current == null) GameplayEventSystemUtility.Ensure();
        if (_canvas) _canvas.enabled = true;
        if (_editing) return;
        GameObject player = null;
        if (TryResolveContext(out ControlContext next, out player) && next != _context)
        {
            _context = next;
            _plan = LoadSelectedPlan(_context);
            ClearSelectedButton();
            ApplyLayout();
            RefreshToolbarState();
        }
        UpdateDynamicButtons(player);
        UpdateJoystickVisibility();
        UpdatePinchZoom(player);
        foreach (KeyValuePair<string, RuntimeButton> pair in _buttons)
        {
            if (pair.Value) pair.Value.ReleaseDisabledToggle();
        }
        if (_buttons.TryGetValue("Signal", out RuntimeButton signal) && signal && signal.gameObject.activeInHierarchy)
            signal.TickSignalHold(Time.unscaledTime);
    }

    private void ResetLegacyLayoutsIfNeeded()
    {
        if (PlayerPrefs.GetInt(DefaultsVersionKey, 0) >= DefaultsVersion) return;
        for (int plan = 0; plan < PlanCount; plan++)
        {
            PlayerPrefs.DeleteKey(StorageKey(ControlContext.Lobby, plan));
            PlayerPrefs.DeleteKey(StorageKey(ControlContext.Combat, plan));
        }
        PlayerPrefs.SetInt(DefaultsVersionKey, DefaultsVersion);
        PlayerPrefs.Save();
    }

    private bool ShouldShowControls()
    {
        string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        if (!string.Equals(scene, "Lobby", StringComparison.Ordinal) &&
            !scene.StartsWith("BattleField", StringComparison.Ordinal))
            return false;
#if UNITY_EDITOR
        if (!Application.isPlaying || (Application.platform != RuntimePlatform.Android &&
            PlayerPrefs.GetInt(Prefix + "PreviewInEditor", 0) == 0))
            return false;
#else
        if (Application.platform != RuntimePlatform.Android)
            return false;
#endif
        if (_editing) return true;
        if (GameplayModalSession.IsAnyActive) return false;
        if (!TryResolveContext(out _, out GameObject player) || !player) return false;
        if (player.TryGetComponent(out LobbyPlayerInputCtrl lobbyInput))
            return !lobbyInput.IsGameplayInputBlocked;
        if (player.TryGetComponent(out PlayerInputCtrl combatInput))
            return !combatInput.IsGameplayInputBlocked;
        return false;
    }

    private static bool TryResolveContext(out ControlContext context, out GameObject player)
    {
        context = ControlContext.Combat;
        if (!LocalPlayerLocator.TryGet(out player) || !player) return false;
        if (player.TryGetComponent(out LobbyPlayerInputCtrl _))
        {
            context = ControlContext.Lobby;
            return true;
        }
        if (player.TryGetComponent(out PlayerInputCtrl _) || player.TryGetComponent(out PlayerActionCtrl _))
        {
            context = ControlContext.Combat;
            return true;
        }
        return false;
    }

    private void BuildCanvas()
    {
        GameObject canvasObject = new GameObject("MobileControlsCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        _canvas = canvasObject.GetComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = DefaultCanvasOrder;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        GameObject backdropObject = new GameObject("LayoutEditorBackdrop", typeof(RectTransform), typeof(Image));
        backdropObject.transform.SetParent(canvasObject.transform, false);
        _editorBackdrop = backdropObject.GetComponent<Image>();
        _editorBackdrop.color = new Color32(18, 18, 20, 250);
        _editorBackdrop.raycastTarget = false;
        Stretch(backdropObject.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        backdropObject.SetActive(false);

        _playArea = CreateRect("PlayArea", canvasObject.transform);
        Stretch(_playArea, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Image touchAreaImage = _playArea.gameObject.AddComponent<Image>();
        touchAreaImage.color = new Color(1f, 1f, 1f, 0.001f);
        touchAreaImage.raycastTarget = true;
        TouchLookArea touchLookArea = _playArea.gameObject.AddComponent<TouchLookArea>();
        touchLookArea.Owner = this;
        _buttonLayer = CreateRect("ButtonLayer", _playArea);
        Stretch(_buttonLayer, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Texture2D buttonTexture = Resources.Load<Texture2D>("UI/Mobile/MobileButtonBase");
        if (!buttonTexture) buttonTexture = Resources.Load<Texture2D>("UI/Mobile/MobileControlButton");
        if (buttonTexture)
        {
            _buttonSprite = Sprite.Create(buttonTexture, new Rect(0f, 0f, buttonTexture.width, buttonTexture.height), new Vector2(0.5f, 0.5f), 100f);
        }
        Texture2D knobTexture = Resources.Load<Texture2D>("UI/Mobile/MobileJoystickKnob");
        if (knobTexture)
        {
            _knobSprite = Sprite.Create(knobTexture, new Rect(0f, 0f, knobTexture.width, knobTexture.height), new Vector2(0.5f, 0.5f), 100f);
        }
        BuildButtons();
        BuildEditorPanel(canvasObject.transform);
    }

    private void BuildButtons()
    {
        List<LayoutEntry> entries = new List<LayoutEntry>();
        for (int i = 0; i < _defaultCombat.Count; i++)
        {
            if (_defaultCombat[i].Action != "Move") entries.Add(_defaultCombat[i]);
        }
        for (int i = 0; i < _defaultLobby.Count; i++)
        {
            if (_defaultLobby[i].Action == "Move") continue;
            if (!entries.Exists(entry => entry.Action == _defaultLobby[i].Action))
            {
                entries.Add(_defaultLobby[i]);
            }
        }
        for (int i = 0; i < entries.Count; i++)
        {
            LayoutEntry entry = entries[i];
            GameObject buttonObject = new GameObject(entry.Action, typeof(RectTransform), typeof(CircleImage), typeof(RuntimeButton));
            buttonObject.transform.SetParent(_buttonLayer, false);
            RuntimeButton button = buttonObject.GetComponent<RuntimeButton>();
            button.Owner = this;
            button.Action = ParseAction(entry.Action);
            button.Rect = buttonObject.GetComponent<RectTransform>();
            button.Background = buttonObject.GetComponent<Image>();
            button.Opacity = DefaultButtonOpacity;
            button.Background.color = WithOpacity(_idleColor, button.Opacity);
            button.Background.raycastTarget = true;
            button.Background.type = Image.Type.Simple;
            button.Background.sprite = _buttonSprite;
            button.Background.preserveAspect = true;
            Sprite actionSprite = LoadActionSprite(entry.Action);
            GameObject iconObject = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconObject.transform.SetParent(buttonObject.transform, false);
            Image iconImage = iconObject.GetComponent<Image>();
            iconImage.sprite = actionSprite;
            iconImage.color = Color.white;
            iconImage.raycastTarget = false;
            iconImage.preserveAspect = true;
            button.Icon = iconImage;
            RectTransform iconRect = iconObject.GetComponent<RectTransform>();
            Stretch(iconRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            iconRect.localScale = Vector3.one * IconFillScale;
            iconObject.SetActive(actionSprite != null);
            button.SelectionOutline = buttonObject.AddComponent<Outline>();
            button.SelectionOutline.effectColor = new Color32(242, 209, 112, 255);
            button.SelectionOutline.effectDistance = new Vector2(5f, 5f);
            button.SelectionOutline.useGraphicAlpha = false;
            button.SelectionOutline.enabled = false;
            GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelObject.transform.SetParent(buttonObject.transform, false);
            button.Label = labelObject.GetComponent<Text>();
            button.Label.alignment = TextAnchor.UpperCenter;
            button.Label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            button.Label.fontSize = 16;
            button.Label.fontStyle = FontStyle.Bold;
            button.Label.color = new Color(1f, 1f, 1f, 0.96f);
            button.Label.raycastTarget = false;
            button.Label.text = ActionDisplayName(button.Action);
            RectTransform labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0.5f, 0f);
            labelRect.anchorMax = new Vector2(0.5f, 0f);
            labelRect.pivot = new Vector2(0.5f, 1f);
            labelRect.anchoredPosition = new Vector2(0f, -6f);
            labelRect.sizeDelta = new Vector2(170f, 26f);
            labelObject.SetActive(false);
            _buttons.Add(entry.Action, button);
        }
        GameObject joystickObject = new GameObject("MoveJoystick", typeof(RectTransform), typeof(CircleImage), typeof(Joystick));
        joystickObject.transform.SetParent(_buttonLayer, false);
        RectTransform joystickRect = joystickObject.GetComponent<RectTransform>();
        Image joystickImage = joystickObject.GetComponent<Image>();
        joystickImage.color = WithOpacity(_joystickIdleColor, DefaultButtonOpacity);
        joystickImage.sprite = _buttonSprite;
        joystickImage.preserveAspect = true;
        joystickImage.raycastTarget = true;
        Joystick joystick = joystickObject.GetComponent<Joystick>();
        joystick.Owner = this;
        joystick.Area = joystickRect;
        joystick.Background = joystickImage;
        joystick.Opacity = DefaultButtonOpacity;
        joystick.SelectionOutline = joystickObject.AddComponent<Outline>();
        joystick.SelectionOutline.effectColor = new Color32(242, 209, 112, 255);
        joystick.SelectionOutline.effectDistance = new Vector2(5f, 5f);
        joystick.SelectionOutline.useGraphicAlpha = false;
        joystick.SelectionOutline.enabled = false;
        _joystick = joystick;
        GameObject knobObject = new GameObject("Knob", typeof(RectTransform), typeof(Image));
        knobObject.transform.SetParent(joystickObject.transform, false);
        joystick.Knob = knobObject.GetComponent<RectTransform>();
        Image knobImage = knobObject.GetComponent<Image>();
        if (_knobSprite)
        {
            knobImage.sprite = _knobSprite;
            knobImage.color = Color.white;
        }
        else
        {
            knobImage.sprite = _buttonSprite;
            knobImage.color = new Color(0.86f, 0.88f, 0.91f, 0.94f);
        }
        knobImage.preserveAspect = true;
        knobImage.raycastTarget = false;
        StretchCenter(joystick.Knob, 78f);
        ApplyRect(joystickRect, new Vector2(0.14f, 0.18f), 210f);
        GameObject joystickLabelObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
        joystickLabelObject.transform.SetParent(joystickObject.transform, false);
        joystick.Label = joystickLabelObject.GetComponent<Text>();
        joystick.Label.alignment = TextAnchor.UpperCenter;
        joystick.Label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        joystick.Label.fontSize = 16;
        joystick.Label.fontStyle = FontStyle.Bold;
        joystick.Label.color = new Color(1f, 1f, 1f, 0.96f);
        joystick.Label.raycastTarget = false;
        joystick.Label.text = "移动";
        RectTransform joystickLabelRect = joystickLabelObject.GetComponent<RectTransform>();
        joystickLabelRect.anchorMin = new Vector2(0.5f, 0f);
        joystickLabelRect.anchorMax = new Vector2(0.5f, 0f);
        joystickLabelRect.pivot = new Vector2(0.5f, 1f);
        joystickLabelRect.anchoredPosition = new Vector2(0f, -6f);
        joystickLabelRect.sizeDelta = new Vector2(170f, 26f);
        joystickLabelObject.SetActive(false);
    }

    private Sprite LoadActionSprite(string action)
    {
        if (string.IsNullOrWhiteSpace(action)) return null;
        if (_buttonSprites.TryGetValue(action, out Sprite cached)) return cached;
        Texture2D texture = Resources.Load<Texture2D>("UI/Mobile/Buttons/" + action);
        if (!texture) return null;
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height),
            new Vector2(0.5f, 0.5f), 100f);
        _buttonSprites.Add(action, sprite);
        return sprite;
    }

    private void BuildEditorPanel(Transform parent)
    {
        _editorPanel = new GameObject("LayoutEditorTools", typeof(RectTransform), typeof(Image));
        _editorPanel.transform.SetParent(parent, false);
        RectTransform rect = _editorPanel.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(0f, 92f);
        _editorPanel.GetComponent<Image>().color = new Color32(31, 31, 34, 245);

        CreateEditorTitle();
        CreateEditorButton("Lobby", "大厅", new Vector2(0.22f, 0.5f), () => SetContext(true));
        CreateEditorButton("Combat", "战斗", new Vector2(0.29f, 0.5f), () => SetContext(false));
        CreateEditorButton("Plan1", "方案1", new Vector2(0.39f, 0.5f), () => SelectPlan(0));
        CreateEditorButton("Plan2", "方案2", new Vector2(0.46f, 0.5f), () => SelectPlan(1));
        CreateEditorButton("Plan3", "方案3", new Vector2(0.53f, 0.5f), () => SelectPlan(2));
        CreateSizeLabel();
        CreateEditorButton("Save", "保存", new Vector2(0.85f, 0.5f), SaveLayout);
        CreateEditorButton("Close", "退出", new Vector2(0.94f, 0.5f), () => CloseLayoutEditor(false));

        _sizeSlider = CreateEditorSlider("SelectedButtonSize", 16f, MinimumButtonSize, MaximumButtonSize, OnSizeChanged);
        _opacitySlider = CreateEditorSlider("SelectedButtonOpacity", -18f, MinimumButtonOpacity, 1f, OnOpacityChanged);
        _editorPanel.SetActive(false);
    }

    private Slider CreateEditorSlider(string name, float y, float min, float max, UnityEngine.Events.UnityAction<float> callback)
    {
        GameObject sliderObject = new GameObject(name, typeof(RectTransform), typeof(Slider));
        sliderObject.transform.SetParent(_editorPanel.transform, false);
        Slider slider = sliderObject.GetComponent<Slider>();
        slider.minValue = min;
        slider.maxValue = max;
        slider.onValueChanged.AddListener(callback);
        RectTransform sliderRect = sliderObject.GetComponent<RectTransform>();
        sliderRect.anchorMin = new Vector2(0.68f, 0.5f);
        sliderRect.anchorMax = new Vector2(0.68f, 0.5f);
        sliderRect.pivot = new Vector2(0.5f, 0.5f);
        sliderRect.anchoredPosition = new Vector2(0f, y);
        sliderRect.sizeDelta = new Vector2(300f, 24f);
        BuildSliderVisuals(slider);
        slider.gameObject.SetActive(false);
        return slider;
    }

    private void CreateEditorTitle()
    {
        GameObject titleObject = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
        titleObject.transform.SetParent(_editorPanel.transform, false);
        RectTransform rect = titleObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.025f, 0.5f);
        rect.anchorMax = new Vector2(0.025f, 0.5f);
        rect.pivot = new Vector2(0f, 0.5f);
        rect.sizeDelta = new Vector2(190f, 52f);
        TMP_Text title = titleObject.GetComponent<TMP_Text>();
        title.fontSize = 30;
        title.alignment = TextAlignmentOptions.MidlineLeft;
        title.color = Color.white;
        title.text = "按键布局";
        title.raycastTarget = false;
    }

    private void CreateSizeLabel()
    {
        CreateSliderLabel("SizeLabel", "大小", 16f);
        CreateSliderLabel("OpacityLabel", "透明", -18f);
    }

    private void CreateSliderLabel(string name, string value, float y)
    {
        GameObject labelObject = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        labelObject.transform.SetParent(_editorPanel.transform, false);
        RectTransform rect = labelObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.598f, 0.5f);
        rect.anchorMax = new Vector2(0.598f, 0.5f);
        rect.pivot = new Vector2(1f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, y);
        rect.sizeDelta = new Vector2(96f, 40f);
        TMP_Text label = labelObject.GetComponent<TMP_Text>();
        label.fontSize = 20;
        label.alignment = TextAlignmentOptions.MidlineRight;
        label.color = Color.white;
        label.text = value;
        label.raycastTarget = false;
    }

    private void CreateEditorButton(string name, string text, Vector2 anchor, UnityEngine.Events.UnityAction action)
    {
        GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(_editorPanel.transform, false);
        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchorMin = anchor;
        buttonRect.anchorMax = anchor;
        buttonRect.sizeDelta = new Vector2(112f, 52f);
        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color32(48, 48, 50, 245);
        Button button = buttonObject.GetComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(action);
        _editorButtons[name] = button;
        GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        labelObject.transform.SetParent(buttonObject.transform, false);
        TMP_Text label = labelObject.GetComponent<TMP_Text>();
        label.fontSize = 20;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.text = text;
        Stretch(labelObject.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
    }

    private void BuildSliderVisuals(Slider slider)
    {
        GameObject trackObject = new GameObject("Track", typeof(RectTransform), typeof(Image));
        trackObject.transform.SetParent(slider.transform, false);
        RectTransform trackRect = trackObject.GetComponent<RectTransform>();
        Stretch(trackRect, new Vector2(0f, 0.3f), new Vector2(1f, 0.7f), Vector2.zero, Vector2.zero);
        trackObject.GetComponent<Image>().color = new Color32(68, 68, 72, 255);

        GameObject fillObject = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fillObject.transform.SetParent(trackObject.transform, false);
        RectTransform fillRect = fillObject.GetComponent<RectTransform>();
        Stretch(fillRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        fillObject.GetComponent<Image>().color = new Color32(242, 209, 112, 255);

        GameObject handleObject = new GameObject("Handle", typeof(RectTransform), typeof(Image));
        handleObject.transform.SetParent(slider.transform, false);
        RectTransform handleRect = handleObject.GetComponent<RectTransform>();
        handleRect.sizeDelta = new Vector2(28f, 28f);
        handleObject.GetComponent<Image>().color = new Color32(248, 248, 248, 255);
        slider.fillRect = fillRect;
        slider.handleRect = handleRect;
        slider.targetGraphic = handleObject.GetComponent<Image>();
    }

    private void ClearSelectedButton()
    {
        if (_selected && _selected.Background) _selected.Background.color = WithOpacity(_idleColor, _selected.Opacity);
        if (_selected) _selected.transform.localScale = Vector3.one;
        if (_selected && _selected.SelectionOutline) _selected.SelectionOutline.enabled = false;
        if (_selectedJoystick)
        {
            if (_selectedJoystick.SelectionOutline) _selectedJoystick.SelectionOutline.enabled = false;
            _selectedJoystick.IsDragging = false;
        }
        _selected = null;
        _selectedJoystick = null;
        if (_joystick) _joystick.RefreshBackground();
        if (_sizeSlider) _sizeSlider.gameObject.SetActive(false);
        if (_opacitySlider) _opacitySlider.gameObject.SetActive(false);
    }

    private void SelectButton(RuntimeButton button)
    {
        if (!_editing || !button) return;
        ClearSelectedButton();
        _selected = button;
        if (button.Background) button.Background.color = WithOpacity(_selectedColor, button.Opacity);
        if (button.SelectionOutline) button.SelectionOutline.enabled = true;
        ShowSelectionSliders(button.Rect.rect.width, button.Opacity);
    }

    private void SelectJoystick(Joystick joystick)
    {
        if (!_editing || !joystick) return;
        ClearSelectedButton();
        _selectedJoystick = joystick;
        joystick.RefreshBackground();
        if (joystick.SelectionOutline) joystick.SelectionOutline.enabled = true;
        ShowSelectionSliders(joystick.Area.rect.width, joystick.Opacity);
    }

    private void ShowSelectionSliders(float size, float opacity)
    {
        if (_sizeSlider)
        {
            _sizeSlider.gameObject.SetActive(true);
            _sizeSlider.SetValueWithoutNotify(Mathf.Clamp(size, MinimumButtonSize, MaximumButtonSize));
        }
        if (_opacitySlider)
        {
            _opacitySlider.gameObject.SetActive(true);
            _opacitySlider.SetValueWithoutNotify(ClampOpacity(opacity));
        }
    }

    private void RefreshToolbarState()
    {
        SetToolbarButtonState("Lobby", _context == ControlContext.Lobby);
        SetToolbarButtonState("Combat", _context == ControlContext.Combat);
        SetToolbarButtonState("Plan1", _plan == 0);
        SetToolbarButtonState("Plan2", _plan == 1);
        SetToolbarButtonState("Plan3", _plan == 2);
    }

    private void SetToolbarButtonState(string key, bool selected)
    {
        if (!_editorButtons.TryGetValue(key, out Button button) || !button) return;
        Image image = button.GetComponent<Image>();
        if (image) image.color = selected
            ? new Color32(242, 209, 112, 255)
            : new Color32(48, 48, 50, 245);
        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
        if (label) label.color = selected ? new Color32(31, 31, 34, 255) : Color.white;
    }

    private void SetPlayAreaForEditor(bool editing)
    {
        if (!_playArea) return;
        _playArea.offsetMin = Vector2.zero;
        _playArea.offsetMax = editing ? new Vector2(0f, -92f) : Vector2.zero;
    }

    private void BuildDefaults()
    {
        _defaultCombat.Add(new LayoutEntry { Action = "Move", Position = new Vector2(0.139f, 0.182f), Size = 284f, Opacity = DefaultButtonOpacity, ShowOnlyOnTouch = true });
        _defaultCombat.Add(new LayoutEntry { Action = "Fire", Position = new Vector2(0.680f, 0.507f), Size = 194f, Opacity = DefaultButtonOpacity });
        _defaultCombat.Add(new LayoutEntry { Action = "Aim", Position = new Vector2(0.759f, 0.548f), Size = 166f, Opacity = DefaultButtonOpacity });
        _defaultCombat.Add(new LayoutEntry { Action = "Reload", Position = new Vector2(0.631f, 0.111f), Size = 173f, Opacity = DefaultButtonOpacity });
        _defaultCombat.Add(new LayoutEntry { Action = "CycleWeapon", Position = new Vector2(0.562f, 0.120f), Size = 175f, Opacity = DefaultButtonOpacity });
        _defaultCombat.Add(new LayoutEntry { Action = "DropWeapon", Position = new Vector2(0.443f, 0.120f), Size = 150f, Opacity = DefaultButtonOpacity });
        _defaultCombat.Add(new LayoutEntry { Action = "Slide", Position = new Vector2(0.079f, 0.412f), Size = 252f, Opacity = DefaultButtonOpacity });
        _defaultCombat.Add(new LayoutEntry { Action = "JumpVault", Position = new Vector2(0.948f, 0.359f), Size = 216f, Opacity = DefaultButtonOpacity });
        _defaultCombat.Add(new LayoutEntry { Action = "Punch", Position = new Vector2(0.828f, 0.770f), Size = 150f, Opacity = DefaultButtonOpacity });
        _defaultCombat.Add(new LayoutEntry { Action = "ThrowTactical", Position = new Vector2(0.947f, 0.587f), Size = 154f, Opacity = DefaultButtonOpacity });
        _defaultCombat.Add(new LayoutEntry { Action = "ThrowDamage", Position = new Vector2(0.951f, 0.783f), Size = 156f, Opacity = DefaultButtonOpacity });
        _defaultCombat.Add(new LayoutEntry { Action = "Scoreboard", Position = new Vector2(0.951f, 0.924f), Size = 132f, Opacity = DefaultButtonOpacity });
        _defaultCombat.Add(new LayoutEntry { Action = "ToggleView", Position = new Vector2(0.170f, 0.694f), Size = 152f, Opacity = DefaultButtonOpacity });
        _defaultCombat.Add(new LayoutEntry { Action = "Interact", Position = new Vector2(0.566f, 0.498f), Size = 160f, Opacity = DefaultButtonOpacity });
        _defaultCombat.Add(new LayoutEntry { Action = "Signal", Position = new Vector2(0.262f, 0.860f), Size = 135f, Opacity = DefaultButtonOpacity });
        _defaultCombat.Add(new LayoutEntry { Action = "Settings", Position = new Vector2(0.053f, 0.799f), Size = 137f, Opacity = DefaultButtonOpacity });
        AddChatDefault(_defaultCombat);

        _defaultLobby.Add(new LayoutEntry { Action = "Move", Position = new Vector2(0.139f, 0.181f), Size = 300f, Opacity = DefaultButtonOpacity, ShowOnlyOnTouch = true });
        _defaultLobby.Add(new LayoutEntry { Action = "Aim", Position = new Vector2(0.749f, 0.552f), Size = 207f, Opacity = DefaultButtonOpacity });
        _defaultLobby.Add(new LayoutEntry { Action = "Signal", Position = new Vector2(0.197f, 0.788f), Size = 82f, Opacity = DefaultButtonOpacity });
        _defaultLobby.Add(new LayoutEntry { Action = "Interact", Position = new Vector2(0.647f, 0.541f), Size = 171f, Opacity = DefaultButtonOpacity });
        _defaultLobby.Add(new LayoutEntry { Action = "Scoreboard", Position = new Vector2(0.939f, 0.901f), Size = 133f, Opacity = DefaultButtonOpacity });
        _defaultLobby.Add(new LayoutEntry { Action = "Settings", Position = new Vector2(0.049f, 0.794f), Size = 148f, Opacity = DefaultButtonOpacity });
        AddChatDefault(_defaultLobby);
    }

    private static void AddChatDefault(List<LayoutEntry> entries)
    {
        LayoutEntry move = entries.Find(entry => entry.Action == "Move");
        if (move == null) return;
        float size = move.Size * 0.5f;
        entries.Add(new LayoutEntry
        {
            Action = "Chat",
            Position = ChatPositionAbove(move, size),
            Size = size,
            Opacity = DefaultButtonOpacity
        });
    }

    private static Vector2 ChatPositionAbove(LayoutEntry move, float chatSize)
    {
        float offset = (move.Size + chatSize) * 0.5f * ButtonVisibleScale / CanvasHeightUnits();
        return new Vector2(move.Position.x, move.Position.y + offset);
    }

    private static float CanvasHeightUnits()
    {
        float width = Mathf.Max(1f, Screen.width);
        float height = Mathf.Max(1f, Screen.height);
        float scale = Mathf.Sqrt((width / 1920f) * (height / 1080f));
        return height / Mathf.Max(0.0001f, scale);
    }

    private void ApplyContextForPlayer()
    {
        if (TryResolveContext(out ControlContext context, out _))
        {
            _context = context;
            _plan = LoadSelectedPlan(_context);
        }
        ApplyLayout();
    }

    private void ApplyLayout()
    {
        LayoutDocument document = LoadLayout(_context, _plan);
        Dictionary<string, LayoutEntry> entries = new Dictionary<string, LayoutEntry>(StringComparer.Ordinal);
        for (int i = 0; i < document.Entries.Count; i++) entries[document.Entries[i].Action] = document.Entries[i];
        _layoutActions.Clear();
        foreach (KeyValuePair<string, LayoutEntry> pair in entries) _layoutActions.Add(pair.Key);
        foreach (KeyValuePair<string, RuntimeButton> pair in _buttons)
        {
            if (!entries.TryGetValue(pair.Key, out LayoutEntry entry))
            {
                pair.Value.gameObject.SetActive(false);
                continue;
            }
            pair.Value.gameObject.SetActive(true);
            ApplyRect(pair.Value.Rect, entry.Position, entry.Size);
            pair.Value.Opacity = ClampOpacity(entry.Opacity);
            pair.Value.FollowOnDrag = entry.FollowOnDrag;
            pair.Value.ShowOnlyOnTouch = entry.ShowOnlyOnTouch;
            if (entry.FollowOnDrag) pair.Value.transform.SetAsLastSibling();
            if (pair.Value.Background)
                pair.Value.Background.color = WithOpacity(pair.Value == _selected ? _selectedColor : _idleColor, pair.Value.Opacity);
            if (pair.Value.Label) pair.Value.Label.gameObject.SetActive(_editing);
        }
        if (_joystick)
        {
            if (!entries.TryGetValue("Move", out LayoutEntry moveEntry))
                moveEntry = new LayoutEntry { Action = "Move", Position = new Vector2(0.139f, 0.181f), Size = 300f, Opacity = DefaultButtonOpacity, ShowOnlyOnTouch = true };
            _joystick.gameObject.SetActive(true);
            _joystick.ShowOnlyOnTouch = moveEntry.ShowOnlyOnTouch;
            ApplyRect(_joystick.Area, moveEntry.Position, moveEntry.Size);
            _joystick.Opacity = ClampOpacity(moveEntry.Opacity);
            _joystick.RefreshBackground();
            if (_joystick.Knob) StretchCenter(_joystick.Knob, Mathf.Clamp(moveEntry.Size * 0.371f, 44f, 120f));
            if (_joystick.Label) _joystick.Label.gameObject.SetActive(_editing);
            UpdateJoystickVisibility();
        }
        if (_selected && entries.TryGetValue(_selected.name, out LayoutEntry selectedEntry))
            ShowSelectionSliders(selectedEntry.Size, selectedEntry.Opacity);
        else if (_selectedJoystick && entries.TryGetValue("Move", out LayoutEntry selectedMove))
            ShowSelectionSliders(selectedMove.Size, selectedMove.Opacity);
    }

    private void UpdateDynamicButtons(GameObject player)
    {
        if (!_buttons.TryGetValue("Interact", out RuntimeButton interactButton) || !interactButton) return;
        bool hasInteractable = false;
        if (player && player.TryGetComponent(out PlayerInteractionCtrl interaction))
            hasInteractable = interaction.HasInteractable;
        bool inLayout = _layoutActions.Contains("Interact");
        bool shouldShow = inLayout && (_editing || hasInteractable);
        if (interactButton.gameObject.activeSelf == shouldShow) return;
        if (!shouldShow) interactButton.ReleaseFromOwner();
        interactButton.gameObject.SetActive(shouldShow);
    }

    private void UpdateJoystickVisibility()
    {
        if (!_joystick) return;
        bool hide = _joystick.ShowOnlyOnTouch && HideJoystickIdleEnabled && !_editing && !_joystick.IsHeld;
        _joystick.SetIdleHidden(hide);
    }

    private void DragFollowingButton(RectTransform rect, PointerEventData eventData)
    {
        if (!rect || !_buttonLayer) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_buttonLayer, eventData.position,
            eventData.pressEventCamera, out Vector2 local)) return;
        Vector2 areaSize = _buttonLayer.rect.size;
        float halfButton = rect.rect.width * 0.5f;
        float minX = halfButton / Mathf.Max(1f, areaSize.x);
        float minY = halfButton / Mathf.Max(1f, areaSize.y);
        Vector2 normalized = new Vector2((local.x + areaSize.x * 0.5f) / Mathf.Max(1f, areaSize.x),
            (local.y + areaSize.y * 0.5f) / Mathf.Max(1f, areaSize.y));
        normalized.x = Mathf.Clamp(normalized.x, minX, 1f - minX);
        normalized.y = Mathf.Clamp(normalized.y, minY, 1f - minY);
        rect.anchorMin = normalized;
        rect.anchorMax = normalized;
        rect.anchoredPosition = Vector2.zero;
    }

    private void UpdatePinchZoom(GameObject player)
    {
        if (_editing || _context != ControlContext.Lobby || !player || Input.touchCount < 2)
        {
            ResetPinch();
            return;
        }
        Touch first = Input.GetTouch(0);
        Touch second = Input.GetTouch(1);
        if (first.fingerId != _pinchFingerA || second.fingerId != _pinchFingerB)
        {
            _pinchFingerA = first.fingerId;
            _pinchFingerB = second.fingerId;
            _pinchPreviousDistance = Vector2.Distance(first.position, second.position);
            _pinchAccumulator = 0f;
            return;
        }
        float distance = Vector2.Distance(first.position, second.position);
        float delta = distance - _pinchPreviousDistance;
        _pinchPreviousDistance = distance;
        if (Mathf.Abs(delta) > 200f) return;
        _pinchAccumulator += delta;
        if (Mathf.Abs(_pinchAccumulator) < PinchStep) return;
        LobbyPlayerCameraCtrl lobbyCamera = player.GetComponentInChildren<LobbyPlayerCameraCtrl>(true);
        if (!lobbyCamera)
        {
            _pinchAccumulator = 0f;
            return;
        }
        while (Mathf.Abs(_pinchAccumulator) >= PinchStep)
        {
            float sign = Mathf.Sign(_pinchAccumulator);
            lobbyCamera.AdjustDistance(sign);
            _pinchAccumulator -= sign * PinchStep;
        }
    }

    private void ResetPinch()
    {
        _pinchFingerA = -1;
        _pinchFingerB = -1;
        _pinchPreviousDistance = 0f;
        _pinchAccumulator = 0f;
    }

    public void SetContext(bool lobby)
    {
        if (_editing) SaveLayout();
        _context = lobby ? ControlContext.Lobby : ControlContext.Combat;
        _plan = LoadSelectedPlan(_context);
        ClearSelectedButton();
        ApplyLayout();
        RefreshToolbarState();
    }

    public void SelectPlan(int plan)
    {
        if (_editing) SaveLayout();
        _plan = Mathf.Clamp(plan, 0, PlanCount - 1);
        SaveSelectedPlan(_context, _plan);
        ClearSelectedButton();
        ApplyLayout();
        RefreshToolbarState();
    }

    public void OpenLayoutEditor()
    {
        OpenLayoutEditor(null);
    }

    public void OpenLayoutEditor(TMP_FontAsset font)
    {
        ResetTouchState();
        _editing = true;
        _editorFont = font;
        if (TryResolveContext(out ControlContext context, out _))
        {
            _context = context;
            _plan = LoadSelectedPlan(_context);
        }
        if (_editorFont && _editorPanel)
        {
            TMP_Text[] texts = _editorPanel.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++) texts[i].font = _editorFont;
        }
        if (_canvas) _canvas.sortingOrder = EditorCanvasOrder;
        if (_editorBackdrop)
        {
            _editorBackdrop.raycastTarget = true;
            _editorBackdrop.gameObject.SetActive(true);
        }
        if (_editorPanel) _editorPanel.SetActive(true);
        SetPlayAreaForEditor(true);
        ClearSelectedButton();
        ApplyLayout();
        RefreshToolbarState();
    }

    public void CloseLayoutEditor(bool save)
    {
        if (save) SaveLayout();
        _editing = false;
        ClearSelectedButton();
        if (_editorPanel) _editorPanel.SetActive(false);
        if (_editorBackdrop)
        {
            _editorBackdrop.gameObject.SetActive(false);
            _editorBackdrop.raycastTarget = false;
        }
        if (_canvas) _canvas.sortingOrder = DefaultCanvasOrder;
        SetPlayAreaForEditor(false);
        ApplyContextForPlayer();
    }

    public void SaveLayout()
    {
        LayoutDocument document = new LayoutDocument();
        foreach (KeyValuePair<string, RuntimeButton> pair in _buttons)
        {
            if (!_layoutActions.Contains(pair.Key)) continue;
            document.Entries.Add(new LayoutEntry
            {
                Action = pair.Key,
                Position = NormalizedPosition(pair.Value.Rect),
                Size = pair.Value.Rect.rect.width,
                Opacity = ClampOpacity(pair.Value.Opacity),
                FollowOnDrag = pair.Value.FollowOnDrag,
                ShowOnlyOnTouch = pair.Value.ShowOnlyOnTouch
            });
        }
        if (_joystick)
        {
            document.Entries.Add(new LayoutEntry
            {
                Action = "Move",
                Position = NormalizedPosition(_joystick.Area),
                Size = _joystick.Area.rect.width,
                Opacity = ClampOpacity(_joystick.Opacity),
                ShowOnlyOnTouch = _joystick.ShowOnlyOnTouch
            });
        }
        PlayerPrefs.SetString(StorageKey(_context, _plan), JsonUtility.ToJson(document));
        SaveSelectedPlan(_context, _plan);
        PlayerPrefs.Save();
    }

    private void DragEditorItem(RectTransform rect, PointerEventData eventData)
    {
        if (!rect || !_buttonLayer) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_buttonLayer, eventData.position,
            eventData.pressEventCamera, out Vector2 local)) return;
        Vector2 areaSize = _buttonLayer.rect.size;
        float halfButton = rect.rect.width * 0.5f;
        float minX = halfButton / Mathf.Max(1f, areaSize.x);
        float minY = halfButton / Mathf.Max(1f, areaSize.y);
        float maxX = 1f - minX;
        float maxY = 1f - minY;
        Vector2 normalized = new Vector2((local.x + areaSize.x * 0.5f) / Mathf.Max(1f, areaSize.x),
            (local.y + areaSize.y * 0.5f) / Mathf.Max(1f, areaSize.y));
        normalized.x = Mathf.Clamp(normalized.x, minX, maxX);
        normalized.y = Mathf.Clamp(normalized.y, minY, maxY);
        rect.anchorMin = normalized;
        rect.anchorMax = normalized;
        rect.anchoredPosition = Vector2.zero;
    }

    private void OnSizeChanged(float value)
    {
        RectTransform rect = SelectedRect;
        if (!rect) return;
        ApplyRect(rect, NormalizedPosition(rect), value);
        ClampButtonToPlayArea(rect);
        if (_selectedJoystick && _selectedJoystick.Knob)
            StretchCenter(_selectedJoystick.Knob, Mathf.Clamp(value * 0.371f, 44f, 120f));
    }

    private void OnOpacityChanged(float value)
    {
        float opacity = ClampOpacity(value);
        if (_selected)
        {
            _selected.Opacity = opacity;
            if (_selected.Background) _selected.Background.color = WithOpacity(_selectedColor, opacity);
        }
        else if (_selectedJoystick)
        {
            _selectedJoystick.Opacity = opacity;
            _selectedJoystick.RefreshBackground();
        }
    }

    private void ClampButtonToPlayArea(RectTransform rect)
    {
        if (!rect || !_buttonLayer) return;
        Vector2 areaSize = _buttonLayer.rect.size;
        float halfButton = rect.rect.width * 0.5f;
        float minX = halfButton / Mathf.Max(1f, areaSize.x);
        float minY = halfButton / Mathf.Max(1f, areaSize.y);
        Vector2 position = NormalizedPosition(rect);
        position.x = Mathf.Clamp(position.x, minX, 1f - minX);
        position.y = Mathf.Clamp(position.y, minY, 1f - minY);
        rect.anchorMin = position;
        rect.anchorMax = position;
        rect.anchoredPosition = Vector2.zero;
    }

    private void PressButton(GJInputAction action, bool pressed)
    {
        InputMgr input = InputMgr.instance;
        if (!input) return;
        if (action == GJInputAction.CycleWeapon)
        {
            if (pressed) input.AddVirtualDelta(action, Vector2.up);
            return;
        }
        input.SetVirtualButton(action, pressed);
    }

    private void TriggerQuickSignal()
    {
        PressButton(GJInputAction.QuickSignal, true);
        PressButton(GJInputAction.QuickSignal, false);
    }

    private void SetSprint(bool pressed)
    {
        if (_sprintHeld == pressed) return;
        _sprintHeld = pressed;
        InputMgr input = InputMgr.instance;
        if (input) input.SetVirtualButton(GJInputAction.Sprint, pressed);
    }

    private void SetMove(Vector2 value)
    {
        InputMgr input = InputMgr.instance;
        if (input) input.SetVirtualVector(GJInputAction.Move, value);
    }

    private void AddLook(Vector2 delta)
    {
        InputMgr input = InputMgr.instance;
        if (input) input.AddVirtualDelta(GJInputAction.Look, delta);
    }

    private void ResetTouchState()
    {
        foreach (KeyValuePair<string, RuntimeButton> pair in _buttons)
        {
            if (pair.Value) pair.Value.ResetVisualState();
        }
        if (_joystick) _joystick.ResetVisualState();
        _sprintHeld = false;
        ResetPinch();
        InputMgr input = InputMgr.Existing;
        if (input) input.ClearVirtualInputs();
    }

    private LayoutDocument LoadLayout(ControlContext context, int plan)
    {
        LayoutDocument loaded = null;
        string json = PlayerPrefs.GetString(StorageKey(context, plan), string.Empty);
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                LayoutDocument candidate = JsonUtility.FromJson<LayoutDocument>(json);
                if (candidate != null && candidate.Entries != null && candidate.Entries.Count > 0)
                    loaded = candidate;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("手机按键布局读取失败，将使用默认布局：" + exception.Message);
            }
        }
        List<LayoutEntry> defaults = context == ControlContext.Lobby ? _defaultLobby : _defaultCombat;
        if (loaded == null)
        {
            loaded = new LayoutDocument();
            for (int i = 0; i < defaults.Count; i++)
                loaded.Entries.Add(new LayoutEntry { Action = defaults[i].Action, Position = defaults[i].Position, Size = defaults[i].Size, Opacity = ClampOpacity(defaults[i].Opacity), FollowOnDrag = defaults[i].FollowOnDrag, ShowOnlyOnTouch = defaults[i].ShowOnlyOnTouch });
            return loaded;
        }
        loaded.Entries.RemoveAll(entry => entry.Action == "Sprint");
        for (int i = 0; i < loaded.Entries.Count; i++)
        {
            if (loaded.Entries[i].Action == "Move") loaded.Entries[i].ShowOnlyOnTouch = true;
        }
        for (int i = 0; i < defaults.Count; i++)
        {
            if (loaded.Entries.Exists(entry => entry.Action == defaults[i].Action))
                continue;
            LayoutEntry added = new LayoutEntry
            {
                Action = defaults[i].Action,
                Position = defaults[i].Position,
                Size = defaults[i].Size,
                Opacity = ClampOpacity(defaults[i].Opacity),
                FollowOnDrag = defaults[i].FollowOnDrag,
                ShowOnlyOnTouch = defaults[i].ShowOnlyOnTouch
            };
            if (added.Action == "Chat")
            {
                LayoutEntry move = loaded.Entries.Find(entry => entry.Action == "Move");
                if (move == null) move = defaults.Find(entry => entry.Action == "Move");
                if (move != null) added.Position = ChatPositionAbove(move, added.Size);
            }
            loaded.Entries.Add(added);
        }
        return loaded;
    }

    private string StorageKey(ControlContext context, int plan)
    {
        return Prefix + (context == ControlContext.Lobby ? "Lobby" : "Combat") + ".Plan" + (plan + 1);
    }

    private static string SelectedPlanKey(ControlContext context)
    {
        return Prefix + (context == ControlContext.Lobby ? "SelectedLobbyPlan" : "SelectedCombatPlan");
    }

    private static int LoadSelectedPlan(ControlContext context)
    {
        return Mathf.Clamp(PlayerPrefs.GetInt(SelectedPlanKey(context), 0), 0, PlanCount - 1);
    }

    private static void SaveSelectedPlan(ControlContext context, int plan)
    {
        PlayerPrefs.SetInt(SelectedPlanKey(context), Mathf.Clamp(plan, 0, PlanCount - 1));
    }

    private static GJInputAction ParseAction(string value)
    {
        if (Enum.TryParse(value, out GJInputAction action)) return action;
        return GJInputAction.Interact;
    }

    private static string ActionDisplayName(GJInputAction action)
    {
        switch (action)
        {
            case GJInputAction.Move: return "移动";
            case GJInputAction.Fire: return "开火";
            case GJInputAction.Aim: return "瞄准";
            case GJInputAction.Reload: return "换弹";
            case GJInputAction.CycleWeapon: return "切枪";
            case GJInputAction.Slide: return "滑铲";
            case GJInputAction.Sprint: return "冲刺";
            case GJInputAction.JumpVault: return "跳跃/翻越";
            case GJInputAction.Punch: return "近战";
            case GJInputAction.ThrowTactical: return "战术投掷";
            case GJInputAction.ThrowDamage: return "伤害投掷";
            case GJInputAction.Scoreboard: return "战绩";
            case GJInputAction.ToggleView: return "视角";
            case GJInputAction.Interact: return "交互";
            case GJInputAction.Settings: return "设置";
            case GJInputAction.Signal: return "标点";
            case GJInputAction.QuickSignal: return "快捷标点";
            case GJInputAction.Chat: return "发言";
            case GJInputAction.DropWeapon: return "丢弃";
            default: return action.ToString();
        }
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject objectRoot = new GameObject(name, typeof(RectTransform));
        objectRoot.transform.SetParent(parent, false);
        return objectRoot.GetComponent<RectTransform>();
    }

    private static void Stretch(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    private static void StretchCenter(RectTransform rect, float size)
    {
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(size, size);
    }

    private static void ApplyRect(RectTransform rect, Vector2 normalized, float size)
    {
        rect.anchorMin = normalized;
        rect.anchorMax = normalized;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        float clamped = Mathf.Clamp(size, MinimumButtonSize, MaximumButtonSize);
        rect.sizeDelta = new Vector2(clamped, clamped);
    }

    private static Vector2 NormalizedPosition(RectTransform rect)
    {
        return new Vector2(Mathf.Clamp01(rect.anchorMin.x), Mathf.Clamp01(rect.anchorMin.y));
    }

    private static float ClampOpacity(float opacity)
    {
        return Mathf.Clamp(opacity <= 0f ? DefaultButtonOpacity : opacity, MinimumButtonOpacity, 1f);
    }

    private static Color WithOpacity(Color color, float opacity)
    {
        color.a = opacity;
        return color;
    }
}
