using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PauseSettingsMenuUI : MonoBehaviour
{
    [SerializeField] private CanvasGroup _rootGroup;
    [SerializeField] private GameObject _pausePage;
    [SerializeField] private GameObject _settingsPage;
    [SerializeField] private GameObject _returnLobbyButton;
    [SerializeField] private Button _resumeButton;
    [SerializeField] private Button _settingsButton;
    [SerializeField] private Button _quitButton;
    [SerializeField] private Button _lobbyButton;
    [SerializeField] private Button _closeButton;
    [SerializeField] private Button _volumeTab;
    [SerializeField] private Button _bindingsTab;
    [SerializeField] private Button _aboutTab;
    [SerializeField] private GameObject _volumePage;
    [SerializeField] private GameObject _bindingsPage;
    [SerializeField] private GameObject _aboutPage;
    [SerializeField] private Slider _masterSlider;
    [SerializeField] private Slider _musicSlider;
    [SerializeField] private Slider _sfxSlider;
    [SerializeField] private ScrollRect _bindingsScroll;
    [SerializeField] private RectTransform _bindingContent;
    [SerializeField] private GameObject _bindingRowTemplate;
    [SerializeField] private TMP_Text _bindingStatus;
    [SerializeField] private Button _resetAllButton;
    [SerializeField] private Image _volumeTabBackground;
    [SerializeField] private Image _bindingsTabBackground;
    [SerializeField] private Image _aboutTabBackground;
    private Button _controlTab;
    private Button _gameTab;
    private GameObject _controlPage;
    private GameObject _gamePage;
    private Image _controlTabBackground;
    private Image _gameTabBackground;
    private readonly List<Slider> _controlSliders = new List<Slider>();
    private Button _mobileLayoutButton;

    private static readonly Color TabSelected = new Color32(242, 209, 112, 255);
    private static readonly Color TabIdle = new Color32(48, 48, 50, 255);
    private GameplayModalSession _modal;
    private InputBindingService _bindings;
    private MatchPostGameUI _postGameUi;
    private bool _open;
    private bool _showSettings;
    private int _tab;
    private int _openedFrame;
    private bool _bindingsBuilt;
    private bool _externalSettings;
    private Action _onClosed;
    private Canvas _sortingCanvas;
    private bool _hasSortingCanvasSnapshot;
    private bool _originalOverrideSorting;
    private int _originalSortingOrder;

    public bool IsOpen { get { return _open; } }

    private void Awake()
    {
        SetRootVisible(false);
        _resumeButton.onClick.AddListener(Close);
        _settingsButton.onClick.AddListener(ShowSettings);
        _quitButton.onClick.AddListener(QuitGame);
        _lobbyButton.onClick.AddListener(ReturnLobby);
        _closeButton.onClick.AddListener(BackToPause);
        _volumeTab.onClick.AddListener(() => SelectTab(0));
        _bindingsTab.onClick.AddListener(() => SelectTab(1));
        _aboutTab.onClick.AddListener(() => SelectTab(2));
        _masterSlider.onValueChanged.AddListener(value => AudioMgr.instance.SetVolume(GJAudioVolumeChannel.Master, value));
        _musicSlider.onValueChanged.AddListener(value => AudioMgr.instance.SetVolume(GJAudioVolumeChannel.Music, value));
        _sfxSlider.onValueChanged.AddListener(value => AudioMgr.instance.SetVolume(GJAudioVolumeChannel.Sfx, value));
        if (_resetAllButton) _resetAllButton.onClick.AddListener(ResetAllBindings);
        EnsureExtendedSettingsUI();
        EnsureMobileLayoutButton();
    }

    private void Update()
    {
        if (_open && IsFinalResultVisible())
        {
            Close();
            return;
        }

        if (!InputMgr.instance || !InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings) ||
            InputMgr.instance.BindingService?.IsRebinding == true || Time.frameCount == _openedFrame)
            return;

        if (_open)
        {
            if (_showSettings) BackToPause();
            else Close();
            return;
        }

        if (!CanOpen()) return;
        Open();
    }

    private bool CanOpen()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        if (sceneName != "Lobby" && !sceneName.StartsWith("BattleField", StringComparison.Ordinal))
            return false;
        if (SceneTransitionService.IsLoading || GameplayModalSession.IsAnyActiveOrReleasedThisFrame ||
            Cursor.lockState != CursorLockMode.Locked || Cursor.visible)
            return false;
        if (IsFinalResultVisible()) return false;
        CharacterSelectionManager selection = FindFirstObjectByType<CharacterSelectionManager>();
        if (selection && selection.IsOpen) return false;
        ScoreboardUI scoreboard = FindFirstObjectByType<ScoreboardUI>();
        if (scoreboard && scoreboard.IsVisible) return false;
        return TryGetMenuPlayer(out _);
    }

    private bool IsFinalResultVisible()
    {
        if (!_postGameUi)
        {
            MatchManager match = MatchManager.Current;
            if (!match || match.State != MatchState.MatchOver)
            {
                return false;
            }
            _postGameUi = FindFirstObjectByType<MatchPostGameUI>(FindObjectsInactive.Include);
        }

        Transform resultRoot = _postGameUi ? _postGameUi.ResultRoot : null;
        return resultRoot && resultRoot.gameObject.activeInHierarchy;
    }

    private static bool TryGetMenuPlayer(out GameObject player)
    {
        if (LocalPlayerLocator.TryGet(out player))
        {
            return true;
        }

        MatchManager match = MatchManager.Current;
        MatchParticipant local = match ? match.LocalParticipant : null;
        player = local != null && local.Info ? local.Info.gameObject : null;
        return player;
    }

    private void Open()
    {
        if (!TryGetMenuPlayer(out GameObject player)) return;
        OpenForPlayer(player, false, null);
    }

    public bool OpenSettings(GameObject interactor, Action onClosed = null)
    {
        if (_open || !interactor || SceneTransitionService.IsLoading || IsFinalResultVisible())
            return false;
        OpenForPlayer(interactor, true, onClosed);
        ShowSettings();
        return true;
    }

    public void CloseExternalSettings()
    {
        if (_open && _externalSettings) Close();
    }

    private void OpenForPlayer(GameObject player, bool externalSettings, Action onClosed)
    {
        GameplayEventSystemUtility.Ensure();
        _modal = new GameplayModalSession(this, player);
        _modal.Acquire();
        _open = true;
        _showSettings = false;
        _externalSettings = externalSettings;
        _onClosed = onClosed;
        _openedFrame = Time.frameCount;
        SetSortingPriority();
        SetRootVisible(true);
        _pausePage.SetActive(true);
        _settingsPage.SetActive(false);
        _returnLobbyButton.SetActive(SceneManager.GetActiveScene().name != "Lobby");
    }

    private void Close()
    {
        if (!_open) return;
        _bindings?.CancelRebind();
        _open = false;
        _showSettings = false;
        RestoreSortingPriority();
        SetRootVisible(false);
        _modal?.Release();
        _modal = null;
        _externalSettings = false;
        Action onClosed = _onClosed;
        _onClosed = null;
        onClosed?.Invoke();
    }

    private void ShowSettings()
    {
        _showSettings = true;
        _pausePage.SetActive(false);
        _settingsPage.SetActive(true);
        _masterSlider.SetValueWithoutNotify(AudioMgr.instance.GetVolume(GJAudioVolumeChannel.Master));
        _musicSlider.SetValueWithoutNotify(AudioMgr.instance.GetVolume(GJAudioVolumeChannel.Music));
        _sfxSlider.SetValueWithoutNotify(AudioMgr.instance.GetVolume(GJAudioVolumeChannel.Sfx));
        _bindings = InputMgr.instance.BindingService;
        ConfigureBindingPageForPlatform();
        EnsureExtendedSettingsUI();
        EnsureMobileLayoutButton();
        SelectTab(0);
    }

    private void BackToPause()
    {
        if (_externalSettings)
        {
            Close();
            return;
        }
        _bindings?.CancelRebind();
        _showSettings = false;
        _settingsPage.SetActive(false);
        _pausePage.SetActive(true);
    }

    private void SelectTab(int tab)
    {
        _tab = tab;
        _volumePage.SetActive(tab == 0);
        _bindingsPage.SetActive(tab == 1);
        _aboutPage.SetActive(tab == 2);
        if (_controlPage) _controlPage.SetActive(tab == 3);
        if (_gamePage) _gamePage.SetActive(tab == 4);
        _volumeTabBackground.color = tab == 0 ? TabSelected : TabIdle;
        _bindingsTabBackground.color = tab == 1 ? TabSelected : TabIdle;
        _aboutTabBackground.color = tab == 2 ? TabSelected : TabIdle;
        if (_controlTabBackground) _controlTabBackground.color = tab == 3 ? TabSelected : TabIdle;
        if (_gameTabBackground) _gameTabBackground.color = tab == 4 ? TabSelected : TabIdle;
        SetTabTextColor(_volumeTab, tab == 0);
        SetTabTextColor(_bindingsTab, tab == 1);
        SetTabTextColor(_aboutTab, tab == 2);
        SetTabTextColor(_controlTab, tab == 3);
        SetTabTextColor(_gameTab, tab == 4);
        if (tab == 1)
        {
            if (_bindingsBuilt) RefreshVisibleBindingRows();
            else
            {
                RefreshBindings();
                _bindingsBuilt = true;
            }
        }
    }

    private void EnsureExtendedSettingsUI()
    {
        if (_controlTab && _gameTab && _controlPage && _gamePage) return;
        if (!_aboutTab || !_aboutPage || !_volumePage) return;
        _controlTab = CreateTab(_aboutTab, "控制");
        _gameTab = CreateTab(_aboutTab, "游戏");
        _controlTabBackground = _controlTab.GetComponent<Image>() ?? _controlTab.GetComponentInChildren<Image>(true);
        _gameTabBackground = _gameTab.GetComponent<Image>() ?? _gameTab.GetComponentInChildren<Image>(true);
        _controlTab.onClick.AddListener(() => SelectTab(3));
        _gameTab.onClick.AddListener(() => SelectTab(4));
        OrderSettingsTabs();
        _controlPage = CreateSettingsPage("控制页");
        _gamePage = CreateSettingsPage("游戏页");
        BuildControlPage(_controlPage.transform);
        BuildGamePage(_gamePage.transform);
        _controlPage.SetActive(false);
        _gamePage.SetActive(false);
    }

    private void OrderSettingsTabs()
    {
        if (_gameTab) _gameTab.transform.SetAsLastSibling();
        if (_controlTab) _controlTab.transform.SetAsLastSibling();
        if (_volumeTab) _volumeTab.transform.SetAsLastSibling();
        if (_bindingsTab) _bindingsTab.transform.SetAsLastSibling();
        if (_aboutTab) _aboutTab.transform.SetAsLastSibling();
    }

    private Button CreateTab(Button template, string label)
    {
        GameObject clone = Instantiate(template.gameObject, template.transform.parent);
        clone.name = label + "设置标签";
        clone.SetActive(true);
        Button button = clone.GetComponent<Button>();
        button.onClick.RemoveAllListeners();
        TMP_Text text = clone.GetComponentInChildren<TMP_Text>(true);
        if (text) text.text = label;
        clone.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
        return button;
    }

    private GameObject CreateSettingsPage(string name)
    {
        RectTransform source = _aboutPage.GetComponent<RectTransform>();
        GameObject page = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
        RectTransform rect = page.GetComponent<RectTransform>();
        rect.SetParent(source.parent, false);
        rect.anchorMin = source.anchorMin;
        rect.anchorMax = source.anchorMax;
        rect.pivot = source.pivot;
        rect.anchoredPosition = source.anchoredPosition;
        rect.sizeDelta = source.sizeDelta;
        page.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
        VerticalLayoutGroup layout = page.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(32, 32, 24, 24);
        layout.spacing = 14f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        page.transform.SetSiblingIndex(_aboutPage.transform.GetSiblingIndex() + 1);
        return page;
    }

    private void EnsureMobileLayoutButton()
    {
        if (_mobileLayoutButton || !_bindingsPage) return;
        GameObject buttonObject;
        if (_resetAllButton)
        {
            buttonObject = Instantiate(_resetAllButton.gameObject, _bindingsPage.transform);
            buttonObject.name = "按键布局调整";
            _mobileLayoutButton = buttonObject.GetComponent<Button>();
            _mobileLayoutButton.onClick.RemoveAllListeners();
        }
        else
        {
            buttonObject = new GameObject("按键布局调整", typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(_bindingsPage.transform, false);
            _mobileLayoutButton = buttonObject.GetComponent<Button>();
            Image background = buttonObject.GetComponent<Image>();
            background.color = new Color32(48, 48, 50, 230);
            _mobileLayoutButton.targetGraphic = background;
        }

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.offsetMin = new Vector2(52f, 60f);
        rect.offsetMax = new Vector2(-52f, -225f);
        LayoutElement layoutElement = buttonObject.GetComponent<LayoutElement>();
        if (layoutElement) layoutElement.ignoreLayout = true;

        TMP_Text label = buttonObject.GetComponentInChildren<TMP_Text>(true);
        if (label)
        {
            label.text = "按键布局调整";
            label.fontSize = 32f;
            label.alignment = TextAlignmentOptions.Center;
        }
        else
        {
            Text legacyLabel = buttonObject.GetComponentInChildren<Text>(true);
            if (legacyLabel) legacyLabel.text = "按键布局调整";
            else
            {
                TMP_Text newLabel = CreateText(buttonObject.transform, "按键布局调整", 24f);
                newLabel.alignment = TextAlignmentOptions.Center;
                RectTransform labelRect = newLabel.rectTransform;
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = Vector2.zero;
                labelRect.offsetMax = Vector2.zero;
            }
        }

        _mobileLayoutButton.onClick.AddListener(OpenMobileLayoutEditor);
        buttonObject.SetActive(false);
    }

    private void ConfigureBindingPageForPlatform()
    {
        bool isAndroid = Application.platform == RuntimePlatform.Android;
        if (_bindingsScroll) _bindingsScroll.gameObject.SetActive(!isAndroid);
        if (_resetAllButton) _resetAllButton.gameObject.SetActive(!isAndroid);
        if (_mobileLayoutButton) _mobileLayoutButton.gameObject.SetActive(isAndroid);
    }

    private void OpenMobileLayoutEditor()
    {
        MobileControlSystem mobileControls = MobileControlSystem.Instance;
        if (!mobileControls) return;
        TMP_Text label = _mobileLayoutButton ? _mobileLayoutButton.GetComponentInChildren<TMP_Text>(true) : null;
        mobileControls.OpenLayoutEditor(label ? label.font : null);
    }
    private void BuildControlPage(Transform parent)
    {
        _controlSliders.Clear();
        AddSensitivitySlider(parent, "大厅转视角灵敏度", AccountControlSensitivityKind.LobbyLook);
        AddSensitivitySlider(parent, "大厅视角缩放灵敏度", AccountControlSensitivityKind.LobbyZoom);
        AddSensitivitySlider(parent, "战斗第一人称视角灵敏度", AccountControlSensitivityKind.CombatFirstPersonLook);
        AddSensitivitySlider(parent, "战斗第一人称瞄准视角灵敏度", AccountControlSensitivityKind.CombatFirstPersonAim);
        AddSensitivitySlider(parent, "战斗第三人称视角灵敏度", AccountControlSensitivityKind.CombatThirdPersonLook);
        AddSensitivitySlider(parent, "战斗第三人称瞄准视角灵敏度", AccountControlSensitivityKind.CombatThirdPersonAim);
    }

    private void AddSensitivitySlider(Transform parent, string label, AccountControlSensitivityKind kind)
    {
        GameObject row = new GameObject(label, typeof(RectTransform), typeof(LayoutElement));
        row.transform.SetParent(parent, false);
        row.GetComponent<LayoutElement>().preferredHeight = 56f;
        TMP_Text text = CreateText(row.transform, label, 22f);
        text.rectTransform.anchorMin = new Vector2(0f, 0f);
        text.rectTransform.anchorMax = new Vector2(0.48f, 1f);
        text.rectTransform.offsetMin = Vector2.zero;
        text.rectTransform.offsetMax = Vector2.zero;
        Slider slider = Instantiate(_masterSlider.gameObject, row.transform).GetComponent<Slider>();
        slider.name = label + "滑条";
        slider.onValueChanged.RemoveAllListeners();
        slider.minValue = 0.25f;
        slider.maxValue = 2.5f;
        slider.wholeNumbers = false;
        slider.value = AccountDataService.Current.GetControlSensitivity(kind);
        slider.onValueChanged.AddListener(value => AccountDataService.Current.SetControlSensitivity(kind, value));
        RectTransform sliderRect = slider.GetComponent<RectTransform>();
        sliderRect.anchorMin = new Vector2(0.5f, 0.15f);
        sliderRect.anchorMax = new Vector2(1f, 0.85f);
        sliderRect.offsetMin = new Vector2(8f, 0f);
        sliderRect.offsetMax = new Vector2(-8f, 0f);
        _controlSliders.Add(slider);
    }

    private void BuildGamePage(Transform parent)
    {
        AddGameToggle(parent, "开启回放和全场最佳系统", MatchReplaySwitch.EnabledKey, true);
        AddGameToggle(parent, "投掷物落点预览", PlayerThrowableCtrl.PreviewPreferenceKey,
            PlayerThrowableCtrl.PreviewDefaultEnabled);
        AddGameToggle(parent, "启用角色语音", "GunDemo.Game.CharacterVoice", true);
        GameObject row = AddGameToggle(parent, "开火自动开镜", null, AccountDataService.Current.AutomaticAimOnFire);
        row.GetComponent<Toggle>().onValueChanged.AddListener(value => AccountDataService.Current.SetAutomaticAimOnFire(value));
        if (Application.platform == RuntimePlatform.Android)
        {
            AddGameToggle(parent, "切换开火跟随模式", MobileControlSystem.FireFollowPreferenceKey, true);
            AddGameToggle(parent, "开镜模式切换", MobileControlSystem.AimTogglePreferenceKey, true);
            AddGameToggle(parent, "无操作时隐藏摇杆", MobileControlSystem.HideJoystickIdlePreferenceKey, true);
        }
    }

    private GameObject AddGameToggle(Transform parent, string label, string preferenceKey, bool defaultValue)
    {
        GameObject row = new GameObject(label, typeof(RectTransform), typeof(LayoutElement), typeof(Toggle), typeof(Image));
        row.transform.SetParent(parent, false);
        row.GetComponent<LayoutElement>().preferredHeight = 58f;
        Image background = row.GetComponent<Image>();
        background.color = new Color32(48, 48, 50, 230);
        Toggle toggle = row.GetComponent<Toggle>();
        toggle.targetGraphic = background;
        toggle.isOn = preferenceKey == null ? defaultValue : PlayerPrefs.GetInt(preferenceKey, defaultValue ? 1 : 0) != 0;
        if (preferenceKey != null)
            toggle.onValueChanged.AddListener(value => { PlayerPrefs.SetInt(preferenceKey, value ? 1 : 0); PlayerPrefs.Save(); });
        TMP_Text text = CreateText(row.transform, label, 22f);
        text.rectTransform.anchorMin = new Vector2(0f, 0f);
        text.rectTransform.anchorMax = new Vector2(0.8f, 1f);
        text.rectTransform.offsetMin = new Vector2(18f, 0f);
        text.rectTransform.offsetMax = Vector2.zero;
        GameObject checkObject = new GameObject("勾选", typeof(RectTransform), typeof(Image));
        checkObject.transform.SetParent(row.transform, false);
        RectTransform checkRect = checkObject.GetComponent<RectTransform>();
        checkRect.anchorMin = new Vector2(0.88f, 0.24f);
        checkRect.anchorMax = new Vector2(0.96f, 0.76f);
        checkRect.offsetMin = Vector2.zero;
        checkRect.offsetMax = Vector2.zero;
        Image check = checkObject.GetComponent<Image>();
        check.color = new Color32(242, 209, 112, 255);
        toggle.graphic = check;
        checkObject.SetActive(toggle.isOn);
        toggle.onValueChanged.AddListener(value => checkObject.SetActive(value));
        return row;
    }

    private static TMP_Text CreateText(Transform parent, string value, float size)
    {
        GameObject textObject = new GameObject("文字", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(parent, false);
        TMP_Text text = textObject.GetComponent<TMP_Text>();
        text.text = value;
        text.fontSize = size;
        text.color = Color.white;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        return text;
    }

    private static void SetTabTextColor(Button button, bool selected)
    {
        TMP_Text label = button ? button.GetComponentInChildren<TMP_Text>(true) : null;
        if (label) label.color = selected ? new Color32(31, 31, 34, 255) : Color.white;
    }

    private void RefreshBindings()
    {
        if (!_bindingContent || !_bindingRowTemplate || _bindings == null) return;
        float scrollPosition = _bindingsScroll ? _bindingsScroll.verticalNormalizedPosition : 1f;
        for (int i = _bindingContent.childCount - 1; i >= 0; i--)
        {
            Transform child = _bindingContent.GetChild(i);
            if (child.gameObject != _bindingRowTemplate) Destroy(child.gameObject);
        }
        _bindingRowTemplate.SetActive(false);
        foreach (GJInputAction action in Enum.GetValues(typeof(GJInputAction)))
        {
            if (action == GJInputAction.Look) continue;
            var infos = _bindings.GetBindings(action);
            bool modeShown = false;
            for (int i = 0; i < infos.Count; i++)
            {
                InputBindingInfo info = infos[i];
                if (info.IsComposite) continue;
                GameObject row = Instantiate(_bindingRowTemplate, _bindingContent);
                row.name = action + "_" + info.BindingIndex;
                row.SetActive(true);
                bool showMode = !modeShown && InputMgr.CanChangeActivationMode(action);
                if (showMode) modeShown = true;
                row.GetComponent<InputBindingRowUI>().Configure(this, action, info.BindingIndex,
                    ActionName(action, info), BindingName(info), ModeName(action), showMode);
            }
        }
        if (_bindingStatus) _bindingStatus.text = string.Empty;
        if (_bindingsScroll)
        {
            Canvas.ForceUpdateCanvases();
            _bindingsScroll.verticalNormalizedPosition = scrollPosition;
        }
    }

    public void Rebind(InputBindingRowUI row)
    {
        if (!row || _bindings == null || _bindings.IsRebinding) return;
        if (_bindingStatus) _bindingStatus.text = string.Empty;
        row.ShowListening();
        if (_bindings.StartRebind(row.Action, row.BindingIndex,
            result =>
            {
                _openedFrame = Time.frameCount;
                RefreshBindingRow(row);
                if (_bindingStatus) _bindingStatus.text = result.IsSuccessful ? string.Empty : "按键冲突";
            },
            () =>
            {
                _openedFrame = Time.frameCount;
                RefreshBindingRow(row);
                if (_bindingStatus) _bindingStatus.text = string.Empty;
            }) == null)
        {
            RefreshBindingRow(row);
        }
    }

    public void ToggleMode(InputBindingRowUI row)
    {
        if (!row) return;
        GJInputAction action = row.Action;
        InputActivationMode current = InputMgr.instance.GetActivationMode(action);
        InputMgr.instance.SetActivationMode(action,
            current == InputActivationMode.Toggle ? InputActivationMode.Hold : InputActivationMode.Toggle);
        row.SetModeName(ModeName(action), true);
    }

    public void ResetBinding(InputBindingRowUI row)
    {
        if (!row || _bindings == null) return;
        _bindings.ResetBinding(row.Action, row.BindingIndex);
        RefreshBindingRow(row);
    }

    private void ResetAllBindings()
    {
        _bindings?.ResetAll();
        InputMgr.instance.ResetActivationModes();
        RefreshVisibleBindingRows();
        if (_bindingStatus) _bindingStatus.text = string.Empty;
    }

    private void RefreshVisibleBindingRows()
    {
        foreach (InputBindingRowUI row in _bindingContent.GetComponentsInChildren<InputBindingRowUI>(true))
        {
            if (row.gameObject == _bindingRowTemplate) continue;
            RefreshBindingRow(row);
            row.SetModeName(ModeName(row.Action), InputMgr.CanChangeActivationMode(row.Action) &&
                IsFirstBindingRow(row));
        }
    }

    private void RefreshBindingRow(InputBindingRowUI row)
    {
        if (!row || _bindings == null) return;
        var infos = _bindings.GetBindings(row.Action);
        for (int i = 0; i < infos.Count; i++)
        {
            if (infos[i].BindingIndex != row.BindingIndex) continue;
            row.SetBindingName(BindingName(infos[i]));
            return;
        }
    }

    private bool IsFirstBindingRow(InputBindingRowUI row)
    {
        for (int i = 0; i < _bindingContent.childCount; i++)
        {
            InputBindingRowUI candidate = _bindingContent.GetChild(i).GetComponent<InputBindingRowUI>();
            if (candidate && candidate.gameObject == _bindingRowTemplate) continue;
            if (candidate && candidate != row && candidate.Action == row.Action &&
                candidate.BindingIndex < row.BindingIndex) return false;
        }
        return true;
    }

    private static string ModeName(GJInputAction action)
    {
        return InputMgr.CanChangeActivationMode(action)
            ? InputMgr.instance.GetActivationMode(action) == InputActivationMode.Toggle ? "点击切换" : "按住生效"
            : string.Empty;
    }

    private static string BindingName(InputBindingInfo info)
    {
        return string.IsNullOrWhiteSpace(info.DisplayName) ? "未绑定" : info.DisplayName;
    }

    private static string ActionName(GJInputAction action, InputBindingInfo info)
    {
        string name = ActionName(action);
        if (!info.IsPartOfComposite) return name;
        switch (info.Name)
        {
            case "up": return name + " · 上";
            case "down": return name + " · 下";
            case "left": return name + " · 左";
            case "right": return name + " · 右";
            default: return name;
        }
    }

    private static string ActionName(GJInputAction action)
    {
        switch (action)
        {
            case GJInputAction.Move: return "移动";
            case GJInputAction.Look: return "视角";
            case GJInputAction.JumpVault: return "跳跃 / 翻越";
            case GJInputAction.Sprint: return "疾跑";
            case GJInputAction.Fire: return "开火";
            case GJInputAction.Aim: return "开镜";
            case GJInputAction.Reload: return "换弹";
            case GJInputAction.Inspect: return "检视";
            case GJInputAction.Scoreboard: return "战绩板";
            case GJInputAction.Settings: return "设置 / 返回";
            case GJInputAction.CycleWeapon: return "切换武器";
            case GJInputAction.Slide: return "滑铲";
            case GJInputAction.ToggleView: return "切换视角";
            case GJInputAction.Punch: return "近战";
            case GJInputAction.Interact: return "交互";
            case GJInputAction.OpenShop: return "打开商店";
            case GJInputAction.DropWeapon: return "丢弃武器";
            case GJInputAction.LobbyStartGame: return "开始比赛";
            case GJInputAction.LobbyLoadout: return "战备配置";
            case GJInputAction.LobbySwitchCharacter: return "切换角色";
            case GJInputAction.LobbyToggleArea: return "进入大厅 / 靶场";
            case GJInputAction.LobbyAccessories: return "饰品";
            case GJInputAction.LobbyFriends: return "我的";
            case GJInputAction.LobbyReturnWorld: return "回到自己的世界";
            case GJInputAction.Chat: return "聊天 / 发送";
            case GJInputAction.Signal: return "信号轮盘（长按）";
            case GJInputAction.QuickSignal: return "快捷标记";
            case GJInputAction.ThrowTactical: return "投掷战术道具";
            case GJInputAction.ThrowDamage: return "投掷伤害道具";
            case GJInputAction.LobbyWorld: return "世界";
            default: return "操作";
        }
    }

    private void ReturnLobby()
    {
        Close();
        NetworkMgr network = NetworkMgr.Existing;
        if (network != null && network.IsOnline)
        {
            NetworkRoomLifecycle lifecycle = network.GetComponent<NetworkRoomLifecycle>();
            if (lifecycle)
            {
                lifecycle.ReturnToOwnLobby();
                return;
            }
            network.ReturnToOffline();
        }
        SceneTransitionService.LoadScene(SceneTransitionService.LobbyResourceId);
    }

    private void QuitGame()
    {
        Close();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void SetSortingPriority()
    {
        if (!_sortingCanvas)
        {
            _sortingCanvas = GetComponentInParent<Canvas>();
            if (!_sortingCanvas) _sortingCanvas = GetComponentInChildren<Canvas>(true);
        }
        if (!_sortingCanvas) return;
        if (!_hasSortingCanvasSnapshot)
        {
            _originalOverrideSorting = _sortingCanvas.overrideSorting;
            _originalSortingOrder = _sortingCanvas.sortingOrder;
            _hasSortingCanvasSnapshot = true;
        }
        _sortingCanvas.overrideSorting = true;
        _sortingCanvas.sortingOrder = short.MaxValue + 1;
    }

    private void RestoreSortingPriority()
    {
        if (!_sortingCanvas || !_hasSortingCanvasSnapshot) return;
        _sortingCanvas.overrideSorting = _originalOverrideSorting;
        _sortingCanvas.sortingOrder = _originalSortingOrder;
        _hasSortingCanvasSnapshot = false;
    }

    private void SetRootVisible(bool visible)
    {
        if (!_rootGroup) return;
        _rootGroup.alpha = visible ? 1f : 0f;
        _rootGroup.interactable = visible;
        _rootGroup.blocksRaycasts = visible;
    }

    private void OnDestroy()
    {
        Close();
    }
}
