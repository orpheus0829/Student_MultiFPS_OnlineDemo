using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MatchSetupTabletView : MonoBehaviour
{
    private const int BanditTeam = 0;
    private const int PoliceTeam = 1;

    private enum Page
    {
        Mode,
        Map,
        Team
    }

    [Header("公共平板")]
    [SerializeField] private TabletPresentation _presentation;
    [SerializeField] private TMP_Text _title;
    [SerializeField] private Button _cancelButton;

    [Header("模式页")]
    [SerializeField] private GameObject _modePage;
    [SerializeField] private MatchSetupModeButton[] _modeButtons =
        Array.Empty<MatchSetupModeButton>();

    [Header("地图页")]
    [SerializeField] private GameObject _mapPage;
    [SerializeField] private RectTransform _mapContent;
    [SerializeField] private MatchSetupMapCard _mapCardPrefab;

    [Header("队伍页")]
    [SerializeField] private GameObject _teamPage;
    [SerializeField] private GameObject _blueColumn;
    [SerializeField] private TMP_Text _blueColumnTitle;
    [SerializeField] private RectTransform _blueContent;
    [SerializeField] private GameObject _redColumn;
    [SerializeField] private TMP_Text _redColumnTitle;
    [SerializeField] private RectTransform _redContent;
    [SerializeField] private MatchSetupRosterItemView _rosterItemPrefab;
    [SerializeField] private Sprite _playerSilhouette;
    [SerializeField] private Button _startButton;
    [SerializeField] private Button _fillAiButton;
    [SerializeField] private Button _removeAllAiButton;
    [SerializeField] private Toggle _thirdPersonToggle;

    [Header("上下文菜单")]
    [SerializeField] private RectTransform _contextMenu;
    [SerializeField] private Button _joinButton;
    [SerializeField] private Button _addAiButton;
    [SerializeField] private Button _deleteButton;
    [SerializeField] private Button _swapButton;

    [Header("AI 窗口")]
    [SerializeField] private GameObject _aiModal;
    [SerializeField] private TMP_Dropdown _modelDropdown;
    [SerializeField] private TMP_Dropdown _difficultyDropdown;
    [SerializeField] private Button _aiConfirmButton;
    [SerializeField] private Button _aiCancelButton;

    [Header("颜色")]
    [SerializeField] private Color _bluePlayerColor = new Color32(44, 157, 255, 255);
    [SerializeField] private Color _redPlayerColor = new Color32(255, 79, 75, 255);
    [SerializeField] private Color _bluePlusColor = new Color32(151, 204, 239, 255);
    [SerializeField] private Color _redPlusColor = new Color32(239, 169, 169, 255);

    private readonly List<MatchSetupMapCard> _mapCards = new List<MatchSetupMapCard>();
    private readonly List<MatchSetupRosterItemView> _rosterItems =
        new List<MatchSetupRosterItemView>();
    private readonly List<ModeDefinitionSO> _modes = new List<ModeDefinitionSO>();
    private MatchSetupInteraction _interaction;
    private MatchSetupService _service;
    private MapCatalogSO _mapCatalog;
    private MatchSetupRosterItemView _contextItem;
    private int _aiTargetTeam;
    private bool _fillAi;
    private bool _handlesLocalInput = true;
    private Page _page;
    private GameObject _dragGhost;
    private Button _replaceMemberButton;
    private readonly List<ScrollRect> _lockedScrolls = new List<ScrollRect>();
    private bool _onlineRoom;
    private bool _replaceMode;
    private MatchSetupRosterItemView _replaceFirstItem;
    private bool _replaceFirstIsPlus;
    private int _replaceFirstTeam = -1;

    public string CurrentPageName { get { return _page.ToString(); } }

    private void Awake()
    {
        _cancelButton?.onClick.AddListener(GoBack);
        _startButton?.onClick.AddListener(StartPreparation);
        _fillAiButton?.onClick.AddListener(OpenFillAiModal);
        _removeAllAiButton?.onClick.AddListener(RemoveAllAI);
        _thirdPersonToggle?.onValueChanged.AddListener(SetAllowThirdPerson);
        _joinButton?.onClick.AddListener(JoinContextTeam);
        _addAiButton?.onClick.AddListener(OpenContextAiModal);
        _deleteButton?.onClick.AddListener(DeleteContextAI);
        if (_swapButton)
        {
            _swapButton.gameObject.SetActive(false);
        }
        _aiConfirmButton?.onClick.AddListener(ConfirmAI);
        _aiCancelButton?.onClick.AddListener(CloseAiModal);
        if (_presentation)
        {
            _presentation.Closed += HandlePresentationClosed;
        }
        SetContextVisible(false);
        if (_aiModal)
        {
            _aiModal.SetActive(false);
        }
    }

    private void Update()
    {
        if (_presentation && _presentation.IsTransitioning)
        {
            return;
        }
        CloseContextMenuFromOutsideClick();
        UpdateDragGhost();
        if (_handlesLocalInput && InputMgr.instance &&
            InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings))
        {
            GoBack();
        }
    }

    private void OnDestroy()
    {
        if (_presentation)
        {
            _presentation.Closed -= HandlePresentationClosed;
        }
        if (_service != null)
        {
            _service.Changed -= RefreshTeamPage;
        }
        _thirdPersonToggle?.onValueChanged.RemoveListener(SetAllowThirdPerson);
        UnlockScrolls();
    }

    public void Configure(
        MatchSetupInteraction interaction,
        MatchSetupService service,
        MapCatalogSO mapCatalog,
        IEnumerable<ModeDefinitionSO> modes,
        bool handlesLocalInput = true)
    {
        _interaction = interaction;
        _handlesLocalInput = handlesLocalInput;
        _onlineRoom = NetworkMgr.Existing != null && NetworkMgr.Existing.IsOnline;
        SetReplaceMode(false);
        EnsureReplaceMemberButton();
        if (_service != null)
        {
            _service.Changed -= RefreshTeamPage;
        }
        _service = service;
        _mapCatalog = mapCatalog;
        _modes.Clear();
        if (modes != null)
        {
            foreach (ModeDefinitionSO mode in modes)
            {
                if (mode)
                {
                    _modes.Add(mode);
                }
            }
        }
        if (_service != null)
        {
            _service.Changed += RefreshTeamPage;
        }
        BindModes();
        ShowPage(Page.Mode);
    }

    public void Open()
    {
        ShowPage(Page.Mode);
        _presentation?.Open(true, false);
    }

    public void RequestClose()
    {
        CloseAiModal();
        SetContextVisible(false);
        if (_presentation)
        {
            _presentation.Close(false);
        }
        else
        {
            HandlePresentationClosed();
        }
    }

    private void BindModes()
    {
        for (int i = 0; i < _modeButtons.Length; i++)
        {
            MatchSetupModeButton button = _modeButtons[i];
            if (!button)
            {
                continue;
            }
            button.Selected -= SelectMode;
            button.Selected += SelectMode;
            button.Bind(i < _modes.Count ? _modes[i] : null);
        }
    }

    private void SelectMode(ModeDefinitionSO mode)
    {
        if (_service == null || !_service.Begin(mode))
        {
            return;
        }
        BuildMapCards();
        TransitionTo(Page.Map);
    }

    private void BuildMapCards()
    {
        ClearMapCards();
        if (!_mapContent || !_mapCardPrefab || !_mapCatalog ||
            _service == null || !_service.Draft.Mode)
        {
            return;
        }
        IReadOnlyList<MapDefinitionSO> maps = _mapCatalog.Maps;
        for (int i = 0; i < maps.Count; i++)
        {
            MapDefinitionSO map = maps[i];
            if (!map || !map.IsLobbySelectable ||
                !map.SupportsMode(_service.Draft.Mode.Kind))
            {
                continue;
            }
            MatchSetupMapCard card = Instantiate(_mapCardPrefab, _mapContent);
            card.gameObject.SetActive(false);
            card.Bind(map);
            card.Selected += SelectMap;
            card.gameObject.SetActive(true);
            _mapCards.Add(card);
        }
    }

    private void SelectMap(MatchSetupMapCard card)
    {
        if (!card || _service == null || !_service.SelectMap(card.Map))
        {
            return;
        }
        TransitionTo(Page.Team, RefreshTeamPage);
    }

    private void RefreshTeamPage()
    {
        if (_page != Page.Team || _service == null || !_service.Draft.Mode)
        {
            return;
        }
        ClearRosterItems();
        SetContextVisible(false);
        ModeDefinitionSO mode = _service.Draft.Mode;
        bool solo = mode.Kind == ModeKind.Solo;
        if (_blueColumn)
        {
            _blueColumn.SetActive(!solo);
        }
        if (_redColumn)
        {
            _redColumn.SetActive(true);
        }
        if (_blueColumnTitle)
        {
            _blueColumnTitle.text = "蓝队 · 警察";
        }
        if (_redColumnTitle)
        {
            _redColumnTitle.text = solo ? "参与列表" : "红队 · 匪徒";
        }
        if (_thirdPersonToggle)
        {
            _thirdPersonToggle.SetIsOnWithoutNotify(_service.Draft.AllowThirdPerson);
        }
        RectTransform soloContent = _redContent;
        IReadOnlyList<MatchSetupDraft.Slot> slots = _service.Draft.Slots;
        for (int i = 0; i < slots.Count; i++)
        {
            MatchSetupDraft.Slot slot = slots[i];
            RectTransform parent = solo
                ? soloContent
                : slot.Team == PoliceTeam ? _blueContent : _redContent;
            if (!parent)
            {
                continue;
            }
            MatchSetupRosterItemView item = Instantiate(_rosterItemPrefab, parent);
            item.gameObject.SetActive(false);
            Color color = solo
                ? (slot.IsLocalPlayer ? _bluePlayerColor : _redPlayerColor)
                : slot.Team == PoliceTeam ? _bluePlayerColor : _redPlayerColor;
            item.BindPlayer(slot, color, _playerSilhouette, solo);
            item.DragRequiresLongPress = !_replaceMode;
            item.DragEnabled = !_replaceMode;
            item.Selected += SelectRosterItem;
            item.DragBegan += HandleDragBegan;
            item.DragEnded += HandleDragEnded;
            item.gameObject.SetActive(true);
            _rosterItems.Add(item);
        }
        if (solo)
        {
            AddPlusItem(0, _redContent, _redPlusColor);
        }
        else
        {
            AddPlusItem(PoliceTeam, _blueContent, _bluePlusColor);
            AddPlusItem(BanditTeam, _redContent, _redPlusColor);
        }
    }

    private void AddPlusItem(int team, RectTransform parent, Color color)
    {
        if (!parent || !_rosterItemPrefab || _service == null ||
            !_service.Draft.Mode)
        {
            return;
        }
        int capacity = _service.Draft.Mode.Kind == ModeKind.Solo
            ? _service.Draft.Mode.TeamCount * _service.Draft.Mode.TeamSize
            : _service.Draft.Mode.TeamSize;
        int count = 0;
        for (int i = 0; i < _service.Draft.Slots.Count; i++)
        {
            if (_service.Draft.Mode.Kind == ModeKind.Solo ||
                _service.Draft.Slots[i].Team == team)
            {
                count++;
            }
        }
        if (count >= capacity)
        {
            return;
        }
        MatchSetupRosterItemView plus = Instantiate(_rosterItemPrefab, parent);
        plus.gameObject.SetActive(false);
        plus.BindPlus(team, color);
        plus.DragRequiresLongPress = !_replaceMode;
        plus.DragEnabled = !_replaceMode;
        plus.Selected += SelectRosterItem;
        plus.DragBegan += HandleDragBegan;
        plus.DragEnded += HandleDragEnded;
        plus.gameObject.SetActive(true);
        _rosterItems.Add(plus);
    }

    private void HandleDragBegan(MatchSetupRosterItemView item, Vector2 screenPosition)
    {
        if (_replaceMode || _service == null || !_service.CanEdit)
        {
            return;
        }
        if (!item || item.IsPlus || item.Slot == null || _service == null)
        {
            return;
        }
        SetContextVisible(false);
        CreateDragGhost(item.Slot.DisplayName);
    }

    private void HandleDragEnded(MatchSetupRosterItemView item, Vector2 screenPosition)
    {
        DestroyDragGhost();
        if (!item || item.IsPlus || item.Slot == null || _service == null)
        {
            return;
        }
        Camera eventCamera = ResolveEventCamera();
        MatchSetupRosterItemView target = ResolveDropItem(screenPosition, eventCamera, item);
        if (target && target.Slot != null)
        {
            _service.SwapParticipants(item.Slot.ParticipantId, target.Slot.ParticipantId);
            return;
        }
        int team = ResolveDropTeam(screenPosition, eventCamera);
        if (team >= 0)
        {
            _service.MoveToTeam(item.Slot.ParticipantId, team);
        }
    }

    private void CreateDragGhost(string displayName)
    {
        DestroyDragGhost();
        Transform parent = _contextMenu ? _contextMenu.parent : transform;
        Image image = NetworkUiFactory.CreateImage(parent, "拖拽中的玩家",
            new Color32(212, 176, 92, 235));
        RectTransform rect = image.rectTransform;
        NetworkUiFactory.Place(rect, new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(220f, 48f));
        TMP_Text label = NetworkUiFactory.CreateText(rect, "文字",
            string.IsNullOrWhiteSpace(displayName) ? "玩家" : displayName,
            22f, new Color32(24, 26, 32, 255), TextAlignmentOptions.Center);
        NetworkUiFactory.Stretch(label.rectTransform, 4f, 2f, 4f, 2f);
        _dragGhost = image.gameObject;
    }

    private void UpdateDragGhost()
    {
        if (!_dragGhost || Mouse.current == null)
        {
            return;
        }
        RectTransform rect = _dragGhost.transform as RectTransform;
        RectTransform parent = rect ? rect.parent as RectTransform : null;
        if (!rect || !parent)
        {
            return;
        }
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parent, Mouse.current.position.ReadValue(), ResolveEventCamera(),
            out Vector2 local))
        {
            rect.anchoredPosition = local;
        }
    }

    private void DestroyDragGhost()
    {
        if (_dragGhost)
        {
            Destroy(_dragGhost);
            _dragGhost = null;
        }
    }

    private Camera ResolveEventCamera()
    {
        Canvas canvas = _contextMenu
            ? _contextMenu.GetComponentInParent<Canvas>()
            : GetComponentInParent<Canvas>();
        return canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera : null;
    }

    private MatchSetupRosterItemView ResolveDropItem(Vector2 screenPosition,
        Camera eventCamera, MatchSetupRosterItemView source)
    {
        for (int i = 0; i < _rosterItems.Count; i++)
        {
            MatchSetupRosterItemView candidate = _rosterItems[i];
            if (!candidate || candidate == source || candidate.IsPlus ||
                candidate.Slot == null || !candidate.gameObject.activeInHierarchy)
            {
                continue;
            }
            RectTransform rect = candidate.transform as RectTransform;
            if (rect && RectTransformUtility.RectangleContainsScreenPoint(
                rect, screenPosition, eventCamera))
            {
                return candidate;
            }
        }
        return null;
    }

    private int ResolveDropTeam(Vector2 screenPosition, Camera eventCamera)
    {
        if (_blueContent && _blueContent.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(
                _blueContent, screenPosition, eventCamera))
        {
            return PoliceTeam;
        }
        if (_redContent && _redContent.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(
                _redContent, screenPosition, eventCamera))
        {
            return BanditTeam;
        }
        return -1;
    }

    private void SelectRosterItem(MatchSetupRosterItemView item, Vector2 screenPosition)
    {
        if (!item || _service == null ||
            (_presentation && _presentation.IsTransitioning))
        {
            return;
        }
        if (_replaceMode)
        {
            HandleReplaceItemSelected(item);
            return;
        }
        if (_service == null || !_service.CanEdit)
        {
            return;
        }
        _contextItem = item;
        PositionContextMenu(screenPosition);
        bool plus = item.IsPlus;
        bool ai = !plus && item.Slot != null && item.Slot.IsAI;
        if (_joinButton)
        {
            _joinButton.gameObject.SetActive(plus &&
                _service.Draft.Mode.Kind != ModeKind.Solo);
        }
        if (_addAiButton)
        {
            _addAiButton.gameObject.SetActive(plus);
        }
        if (_deleteButton)
        {
            _deleteButton.gameObject.SetActive(ai);
        }
        if (_swapButton)
        {
            _swapButton.gameObject.SetActive(false);
        }
        SetContextVisible(true);
    }

    private void HandleReplaceItemSelected(MatchSetupRosterItemView item)
    {
        if (!item || _service == null || !_service.CanEdit)
        {
            return;
        }
        if (_replaceFirstItem == null || !_replaceFirstItem)
        {
            _replaceFirstItem = item;
            _replaceFirstIsPlus = item.IsPlus;
            _replaceFirstTeam = item.Team;
            item.SetSelected(true);
            return;
        }
        if (_replaceFirstItem == item)
        {
            ClearReplaceSelection();
            return;
        }
        bool firstPlus = _replaceFirstIsPlus;
        int firstPlusTeam = _replaceFirstTeam;
        string firstId = !firstPlus && _replaceFirstItem.Slot != null
            ? _replaceFirstItem.Slot.ParticipantId
            : null;
        ClearReplaceSelection();
        if (firstPlus)
        {
            if (!item.IsPlus && item.Slot != null && item.Slot.Team != firstPlusTeam)
            {
                _service.MoveToTeam(item.Slot.ParticipantId, firstPlusTeam);
            }
            return;
        }
        if (item.IsPlus)
        {
            MatchSetupDraft.Slot source = string.IsNullOrEmpty(firstId)
                ? null : _service.Draft.Find(firstId);
            if (source != null && source.Team != item.Team)
            {
                _service.MoveToTeam(firstId, item.Team);
            }
            return;
        }
        if (!string.IsNullOrEmpty(firstId) && item.Slot != null)
        {
            _service.SwapParticipants(firstId, item.Slot.ParticipantId);
        }
    }

    private void ClearReplaceSelection()
    {
        if (_replaceFirstItem)
        {
            _replaceFirstItem.SetSelected(false);
        }
        _replaceFirstItem = null;
        _replaceFirstIsPlus = false;
        _replaceFirstTeam = -1;
    }

    private void PositionContextMenu(Vector2 screenPosition)
    {
        if (!_contextMenu)
        {
            return;
        }
        RectTransform parent = _contextMenu.parent as RectTransform;
        Canvas canvas = _contextMenu.GetComponentInParent<Canvas>();
        Camera eventCamera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera
            : null;
        if (parent && RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parent,
            screenPosition,
            eventCamera,
            out Vector2 local))
        {
            _contextMenu.anchoredPosition = local;
        }
    }

    private void JoinContextTeam()
    {
        if (_contextItem == null || !_contextItem.IsPlus || _service == null)
        {
            return;
        }
        _service.JoinTeam(_interaction.LocalParticipantId, _contextItem.Team);
        SetContextVisible(false);
    }

    private void OpenContextAiModal()
    {
        if (_contextItem == null || !_contextItem.IsPlus)
        {
            return;
        }
        _aiTargetTeam = _contextItem.Team;
        _fillAi = false;
        SetContextVisible(false);
        if (_aiModal)
        {
            _aiModal.SetActive(true);
        }
    }

    private void OpenFillAiModal()
    {
        _fillAi = true;
        SetContextVisible(false);
        if (_aiModal)
        {
            _aiModal.SetActive(true);
        }
    }

    private void ConfirmAI()
    {
        if (_service == null)
        {
            return;
        }
        AICharacterModel model = (AICharacterModel)Mathf.Clamp(
            _modelDropdown ? _modelDropdown.value : 0,
            0,
            Enum.GetValues(typeof(AICharacterModel)).Length - 1);
        AIDifficulty difficulty = (AIDifficulty)Mathf.Clamp(
            _difficultyDropdown ? _difficultyDropdown.value : 1,
            (int)AIDifficulty.Easy,
            (int)AIDifficulty.Hard);
        if (_fillAi)
        {
            _service.FillAI(model, difficulty);
        }
        else
        {
            _service.AddAI(_aiTargetTeam, model, difficulty);
        }
        CloseAiModal();
    }

    private void CloseAiModal()
    {
        if (_aiModal)
        {
            _aiModal.SetActive(false);
        }
    }

    private void DeleteContextAI()
    {
        if (_contextItem != null && _contextItem.Slot != null)
        {
            _service?.RemoveAI(_contextItem.Slot.ParticipantId);
        }
        SetContextVisible(false);
    }

    private void CloseContextMenuFromOutsideClick()
    {
        if (!_contextMenu || !_contextMenu.gameObject.activeSelf ||
            Mouse.current == null ||
            !Mouse.current.leftButton.wasPressedThisFrame &&
            !Mouse.current.rightButton.wasPressedThisFrame)
        {
            return;
        }

        Canvas canvas = _contextMenu.GetComponentInParent<Canvas>();
        Camera eventCamera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera
            : null;
        if (!RectTransformUtility.RectangleContainsScreenPoint(
            _contextMenu,
            Mouse.current.position.ReadValue(),
            eventCamera))
        {
            SetContextVisible(false);
        }
    }

    private void RemoveAllAI()
    {
        _service?.RemoveAllAI();
    }

    private void SetAllowThirdPerson(bool allowed)
    {
        _service?.SetAllowThirdPerson(allowed);
    }

    private void StartPreparation()
    {
        if (_replaceMode)
        {
            return;
        }
        MatchConfig config = _service?.BuildConfig();
        if (config == null)
        {
            return;
        }
        if (_interaction && _interaction.BeginPreparation(config))
        {
            RequestClose();
        }
    }

    private void GoBack()
    {
        if (_presentation && _presentation.IsTransitioning)
        {
            return;
        }
        if (_aiModal && _aiModal.activeSelf)
        {
            CloseAiModal();
            return;
        }
        if (_replaceMode)
        {
            SetReplaceMode(false);
            return;
        }
        if (_contextMenu && _contextMenu.gameObject.activeSelf)
        {
            SetContextVisible(false);
            return;
        }
        if (_page == Page.Team)
        {
            ShowPage(Page.Map);
        }
        else if (_page == Page.Map)
        {
            ShowPage(Page.Mode);
        }
        else
        {
            RequestClose();
        }
    }

    private void ShowPage(Page page)
    {
        _page = page;
        if (_modePage)
        {
            _modePage.SetActive(page == Page.Mode);
        }
        if (_mapPage)
        {
            _mapPage.SetActive(page == Page.Map);
        }
        if (_teamPage)
        {
            _teamPage.SetActive(page == Page.Team);
        }
        if (page != Page.Team)
        {
            SetReplaceMode(false);
        }
        SetContextVisible(false);
        CloseAiModal();
        SetTitle(page == Page.Mode
            ? "请选择游戏模式"
            : page == Page.Map ? "请选择游戏地图" : "请选择队伍");
    }

    private void TransitionTo(Page page, Action afterTransition = null)
    {
        if (_presentation)
        {
            _presentation.PlayLoadingTransition(() =>
            {
                ShowPage(page);
                afterTransition?.Invoke();
            });
            return;
        }

        ShowPage(page);
        afterTransition?.Invoke();
    }

    private void SetTitle(string value)
    {
        if (_title)
        {
            _title.text = value;
        }
    }

    private void EnsureReplaceMemberButton()
    {
        if (!_onlineRoom || !_startButton || _replaceMemberButton)
        {
            return;
        }
        GameObject clone = Instantiate(_startButton.gameObject,
            _startButton.transform.parent);
        clone.name = "ReplaceMemberButton";
        _replaceMemberButton = clone.GetComponent<Button>();
        if (!_replaceMemberButton)
        {
            Destroy(clone);
            return;
        }
        _replaceMemberButton.onClick.RemoveAllListeners();
        _replaceMemberButton.onClick.AddListener(ToggleReplaceMode);
        RectTransform rect = clone.transform as RectTransform;
        NetworkUiFactory.Place(rect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f),
            new Vector2(-260f, 38f), new Vector2(190f, 68f));
        UpdateReplaceControls();
    }

    private void ToggleReplaceMode()
    {
        SetReplaceMode(!_replaceMode);
    }

    private void SetReplaceMode(bool enabled)
    {
        if (_replaceMode == enabled)
        {
            return;
        }
        _replaceMode = enabled;
        ClearReplaceSelection();
        if (_replaceMode)
        {
            SetContextVisible(false);
            CloseAiModal();
            LockScrolls();
        }
        else
        {
            DestroyDragGhost();
            UnlockScrolls();
        }
        UpdateReplaceControls();
        for (int i = 0; i < _rosterItems.Count; i++)
        {
            if (_rosterItems[i])
            {
                _rosterItems[i].DragRequiresLongPress = !_replaceMode;
                _rosterItems[i].DragEnabled = !_replaceMode;
            }
        }
    }

    private void UpdateReplaceControls()
    {
        if (_replaceMemberButton)
        {
            TMP_Text label = _replaceMemberButton.GetComponentInChildren<TMP_Text>(true);
            if (label)
            {
                label.text = _replaceMode ? "完成替换" : "替换成员";
            }
        }
        if (_startButton)
        {
            _startButton.interactable = !_replaceMode;
        }
    }

    private void LockScrolls()
    {
        UnlockScrolls();
        RectTransform[] contents = new RectTransform[] { _blueContent, _redContent };
        for (int i = 0; i < contents.Length; i++)
        {
            RectTransform content = contents[i];
            if (!content || !content.parent)
            {
                continue;
            }
            ScrollRect scroll = content.parent.GetComponent<ScrollRect>();
            if (scroll && scroll.enabled)
            {
                scroll.enabled = false;
                _lockedScrolls.Add(scroll);
            }
        }
    }

    private void UnlockScrolls()
    {
        for (int i = 0; i < _lockedScrolls.Count; i++)
        {
            if (_lockedScrolls[i])
            {
                _lockedScrolls[i].enabled = true;
            }
        }
        _lockedScrolls.Clear();
    }

    private void SetContextVisible(bool visible)
    {
        if (_contextMenu)
        {
            _contextMenu.gameObject.SetActive(visible);
        }
        if (!visible)
        {
            _contextItem = null;
        }
    }

    private void ClearMapCards()
    {
        for (int i = 0; i < _mapCards.Count; i++)
        {
            if (_mapCards[i])
            {
                Destroy(_mapCards[i].gameObject);
            }
        }
        _mapCards.Clear();
    }

    private void ClearRosterItems()
    {
        for (int i = 0; i < _rosterItems.Count; i++)
        {
            if (_rosterItems[i])
            {
                _rosterItems[i].Selected -= SelectRosterItem;
                _rosterItems[i].DragBegan -= HandleDragBegan;
                _rosterItems[i].DragEnded -= HandleDragEnded;
                Destroy(_rosterItems[i].gameObject);
            }
        }
        _rosterItems.Clear();
        _replaceFirstItem = null;
        DestroyDragGhost();
    }

    private void HandlePresentationClosed()
    {
        SetReplaceMode(false);
        _interaction?.NotifyPanelClosed(this);
    }
}
