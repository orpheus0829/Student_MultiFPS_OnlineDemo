using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[DefaultExecutionOrder(1800)]
public sealed partial class WeaponCharmTabletUI : MonoBehaviour
{
    public const string ResourceId = "ui.weapon_charm.tablet";

    [Header("公共平板")]
    [SerializeField] private TabletPresentation _presentation;
    [SerializeField] private Button _closeButton;
    [SerializeField] private TMP_Text _cancelLabel;
    [SerializeField] private Button _saveButton;
    [SerializeField, ResourceId(typeof(WeaponCatalogSO))] private string _catalogResourceId = "weapon.catalog";
    [SerializeField, ResourceId(typeof(AccessoryDefinitionSO))] private string[] _accessoryResourceIds;

    [Header("枪械浏览")]
    [SerializeField] private LoadoutWeaponCardView _cardTemplate;
    [SerializeField] private RectTransform _listContent;
    [SerializeField] private WeaponCharmPreview _preview;
    [SerializeField] private RectTransform _previewPanel;
    [SerializeField] private TMP_Text _weaponName;
    [SerializeField] private TMP_Text _status;

    [Header("挂点与挂件")]
    [SerializeField] private WeaponCharmMountButtonUI _mountTemplate;
    [SerializeField] private RectTransform _mountOverlay;
    [SerializeField] private LoadoutWeaponCardView _accessoryCardTemplate;
    [SerializeField] private RectTransform _accessoryListContent;
    [SerializeField] private RectTransform _accessoryListRoot;
    [SerializeField] private TMP_Text _mountName;
    [SerializeField] private GameObject _equippedCallout;
    [SerializeField] private RectTransform _equippedRule;
    [SerializeField] private TMP_Text _equippedName;
    [SerializeField] private TMP_Text _equippedDescription;
    [SerializeField, Min(1f)] private float _descriptionLineHeight = 27f;
    [SerializeField, Min(0.01f)] private float _listSlideDuration = 0.22f;
    [SerializeField, Min(0f)] private float _listGap = 4f;
    [SerializeField, Min(0.01f)] private float _calloutSlideDuration = 0.24f;

    private readonly List<LoadoutWeaponCardView> _cards = new List<LoadoutWeaponCardView>();
    private readonly List<LoadoutWeaponCardView> _accessoryCards = new List<LoadoutWeaponCardView>();
    private readonly List<WeaponCharmMountButtonUI> _mountButtons = new List<WeaponCharmMountButtonUI>();
    private readonly Dictionary<string, WeaponDefinitionSO> _weapons = new Dictionary<string, WeaponDefinitionSO>(StringComparer.Ordinal);
    private readonly Dictionary<string, AccessoryDefinitionSO> _accessories = new Dictionary<string, AccessoryDefinitionSO>(StringComparer.Ordinal);
    private ResourceScope _resources;
    private GameplayModalSession _modal;
    private WeaponCharmEditSession _edit;
    private AccountDataService _account;
    private AccessoryMountSettingsSO _mounts;
    private string _selectedResourceId;
    private string _selectedMountId;
    private bool _closing;
    private bool _listExpanded;
    private float _listProgress;
    private RectTransform _saveRect;
    private RectTransform _accessoryListClip;
    private RectTransform _calloutRect;
    private Vector2 _calloutShownPosition;
    private bool _calloutVisible;
    private float _calloutProgress;
    private float _calloutDescriptionHeight;
    private int _selectionVersion;
    private int _openedFrame;
    private int _lastBackFrame = -1;
    private bool _lastCalloutVisible;
    private string _lastCalloutDescription = string.Empty;
    private float _lastCalloutWidth = -1f;
    private string _activeAccountIdAtOpen;

    public string SelectedResourceId { get { return _selectedResourceId; } }
    public string SelectedMountId { get { return _selectedMountId; } }
    public bool HasUnsavedChanges { get { return _gloveMode ? _gloveEdit != null && _gloveEdit.IsDirty : _edit != null && _edit.IsDirty; } }
    public Task LoadingTask { get; private set; }
    public Task PreviewTask { get; private set; }

    private void Awake()
    {
        _closeButton.onClick.AddListener(Back);
        _saveButton.onClick.AddListener(SaveChanges);
        _saveRect = _saveButton.transform as RectTransform;
        _saveRect.anchorMin = new Vector2(1f, 0.5f);
        _saveRect.anchorMax = new Vector2(1f, 0.5f);
        _saveRect.pivot = new Vector2(1f, 0.5f);
        _accessoryListClip = _accessoryListRoot.parent as RectTransform;
        _calloutRect = _equippedCallout.transform as RectTransform;
        _presentation.Closed += HandleClosed;
        _saveButton.gameObject.SetActive(false);
        _equippedCallout.SetActive(false);
        _accessoryListRoot.gameObject.SetActive(false);
        InitializeGlovePage();
    }

    private void Update()
    {
        if (_closing)
        {
            return;
        }
        if (_account != null && _activeAccountIdAtOpen != AccountDataService.ActiveAccountId)
        {
            Close();
            return;
        }
        AnimateAccessoryList();
        RefreshEquippedCalloutLayoutIfNeeded();
        AnimateEquippedCallout();
        if (_presentation.IsOpen && Time.frameCount != _openedFrame && InputMgr.instance &&
            InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings))
        {
            Back();
        }
    }

    private void LateUpdate()
    {
        for (int i = 0; i < _mountButtons.Count; i++)
        {
            WeaponCharmMountButtonUI button = _mountButtons[i];
            bool visible = _preview.TryGetMountViewportPosition(button.MountId, out Vector2 position);
            button.gameObject.SetActive(visible);
            if (visible)
            {
                Rect rect = _mountOverlay.rect;
                button.rectTransform.anchoredPosition = new Vector2(
                    (position.x - 0.5f) * rect.width, (position.y - 0.5f) * rect.height);
                if (_preview.TryGetMountViewportDiameter(button.MountId, out float diameter))
                {
                    button.rectTransform.sizeDelta = Vector2.one * Mathf.Max(20f, diameter * rect.height);
                }
            }
        }
    }

    private void OnDisable()
    {
        ReleaseSession();
    }

    private void OnDestroy()
    {
        ReleaseSession();
        _presentation.Closed -= HandleClosed;
    }

    public void Open(GameObject interactor)
    {
        OpenForAccount(interactor, AccountDataService.Current);
    }

    public void OpenForAccount(GameObject interactor, AccountDataService account)
    {
        if (!interactor || account == null || _resources != null)
        {
            return;
        }
        GameplayEventSystemUtility.Ensure();
        _account = account;
        _activeAccountIdAtOpen = AccountDataService.ActiveAccountId;
        _gloveEdit = new GloveSkinEditSession(account);
        _cancelLabel.text = "取消";
        _modal = new GameplayModalSession(this, interactor);
        _modal.Acquire();
        _resources = new ResourceScope(ResourceMgr.instance);
        _closing = false;
        _openedFrame = Time.frameCount;
        _lastBackFrame = -1;
        _presentation.Open(true, true);
        LoadingTask = LoadCatalogAsync(_resources);
    }

    public void Back()
    {
        if (_closing || _lastBackFrame == Time.frameCount)
        {
            return;
        }
        _lastBackFrame = Time.frameCount;
        if (_listExpanded)
        {
            if (_gloveMode)
            {
                RevertGloveSelection();
                SetAccessoryListExpanded(false);
                RefreshGloveVisuals();
                return;
            }
            _edit?.Revert();
            SetAccessoryListExpanded(false);
            RefreshEquipment();
            return;
        }
        Close();
    }

    public void Close()
    {
        if (_closing)
        {
            return;
        }
        _closing = true;
        _edit?.Revert();
        _gloveEdit?.Revert();
        _selectionVersion++;
        _resources?.Dispose();
        _preview.ClearPreview();
        _glovePreview.ClearPreview();
        _presentation.Close();
    }

    public void CloseImmediately()
    {
        _closing = true;
        _edit?.Revert();
        _gloveEdit?.Revert();
        _presentation.Close(true);
    }

    public void SelectWeapon(string resourceId)
    {
        if (_closing || _gloveMode || !_weapons.TryGetValue(resourceId, out WeaponDefinitionSO definition))
        {
            return;
        }
        if (_selectedResourceId == resourceId)
        {
            return;
        }
        if (_selectedResourceId != resourceId)
        {
            _edit.Revert();
        }
        _selectedResourceId = resourceId;
        _selectedMountId = null;
        SetAccessoryListExpanded(false);
        ClearMountButtons();
        for (int i = 0; i < _cards.Count; i++)
        {
            _cards[i].SetSelected(_cards[i].ResourceId == resourceId);
        }
        _weaponName.text = definition.Basic.WeaponName;
        SetStatus(string.Empty);
        RefreshSelectionVisuals();
        PreviewTask = ShowSelectionAsync(definition, ++_selectionVersion);
    }

    public void SelectMount(string mountId)
    {
        if (_closing || _gloveMode || _edit == null || !TryGetHost(out string hostId) ||
            _mounts.FindHostSlot(hostId, mountId) == null)
        {
            return;
        }
        if (_selectedMountId != mountId && _listExpanded)
        {
            _edit.Revert();
            RefreshEquipment();
        }
        _selectedMountId = mountId;
        _preview.SetSelectedMount(mountId);
        _mountName.text = _mounts.FindHostSlot(hostId, mountId).DisplayName;
        SetAccessoryListExpanded(true);
        RefreshSelectionVisuals();
    }

    public void SelectAccessory(string resourceId)
    {
        resourceId = resourceId ?? string.Empty;
        if (_closing || _gloveMode || !_listExpanded || _edit == null || !TryGetHost(out string hostId) ||
            (!string.IsNullOrEmpty(resourceId) && !_accessories.ContainsKey(resourceId)))
        {
            return;
        }
        if (_edit.GetEquippedResourceId(hostId, _selectedMountId) == resourceId)
        {
            return;
        }
        if (_edit.Equip(hostId, _selectedMountId, resourceId))
        {
            SetStatus(string.Empty);
            RefreshEquipment();
        }
    }

    public void SaveChanges()
    {
        if (_gloveMode)
        {
            SaveGloveChanges();
            return;
        }
        if (_closing || _edit == null || !_edit.IsDirty)
        {
            return;
        }
        if (_activeAccountIdAtOpen != AccountDataService.ActiveAccountId || !_edit.TrySave())
        {
            SetStatus("保存失败，账户配置可能已发生变化。请取消后重试。");
            return;
        }
        SetStatus(string.Empty);
        RefreshSelectionVisuals();
    }

    private async Task LoadCatalogAsync(ResourceScope resources)
    {
        try
        {
            Task<WeaponCatalogSO> catalogTask = resources.LoadAsync<WeaponCatalogSO>(_catalogResourceId);
            Task<AccessoryMountSettingsSO> mountsTask = resources.LoadAsync<AccessoryMountSettingsSO>(AccessoryMountSettingsSO.DefaultResourceId);
            List<Task<AccessoryDefinitionSO>> accessoryLoads = new List<Task<AccessoryDefinitionSO>>();
            for (int i = 0; i < _accessoryResourceIds.Length; i++)
            {
                accessoryLoads.Add(resources.LoadAsync<AccessoryDefinitionSO>(_accessoryResourceIds[i]));
            }
            await Task.WhenAll(catalogTask, mountsTask, Task.WhenAll(accessoryLoads));
            if (!this || resources.IsDisposed)
            {
                return;
            }
            WeaponCatalogSO catalog = catalogTask.Result;
            _mounts = mountsTask.Result;
            if (!catalog || !_mounts)
            {
                throw new InvalidOperationException("枪械目录或挂点配置无法加载。");
            }
            _edit = new WeaponCharmEditSession(_account, _mounts);
            List<Task> sprites = new List<Task>();
            Task glovesTask = LoadGloveCardsAsync(resources);
            BuildAccessoryCards(resources, accessoryLoads, sprites);
            List<string> ids = new List<string>();
            List<Task<WeaponDefinitionSO>> loads = new List<Task<WeaponDefinitionSO>>();
            for (int i = 0; i < catalog.WeaponResourceIds.Count; i++)
            {
                string id = catalog.WeaponResourceIds[i];
                if (catalog.IsSelectableResourceId(id))
                {
                    ids.Add(id);
                    loads.Add(resources.LoadAsync<WeaponDefinitionSO>(id));
                }
            }
            WeaponDefinitionSO[] definitions = await Task.WhenAll(loads);
            if (!this || resources.IsDisposed)
            {
                return;
            }
            for (int i = 0; i < definitions.Length; i++)
            {
                WeaponDefinitionSO definition = definitions[i];
                if (!definition || string.IsNullOrWhiteSpace(definition.Resources.WorldModelPrefabResourceId))
                {
                    continue;
                }
                LoadoutWeaponCardView card = Instantiate(_cardTemplate, _listContent);
                card.name = definition.Basic.WeaponId;
                card.Configure(ids[i], definition.Basic.WeaponName, BombShopColumn.Pistol, null);
                card.Clicked += HandleWeaponClicked;
                _cards.Add(card);
                _weapons.Add(ids[i], definition);
                sprites.Add(LoadSilhouetteAsync(resources, card, definition));
            }
            if (_cards.Count == 0)
            {
                throw new InvalidOperationException("没有可展示的枪械。");
            }
            string initial = _weapons.ContainsKey(catalog.DefaultWeaponResourceId)
                ? catalog.DefaultWeaponResourceId : _cards[0].ResourceId;
            SelectWeapon(initial);
            await Task.WhenAll(Task.WhenAll(sprites), glovesTask, PreviewTask);
            if (this && !resources.IsDisposed)
            {
                await BuildGloveWeaponCardsAsync(resources);
            }
        }
        catch (Exception exception)
        {
            if (this && !resources.IsDisposed)
            {
                SetStatus(exception.Message);
                Debug.LogWarning("挂饰平板加载失败：" + exception.Message, this);
            }
        }
        finally
        {
            if (this && _presentation)
            {
                _presentation.FinishLoading();
            }
        }
    }

    private void BuildAccessoryCards(ResourceScope resources, List<Task<AccessoryDefinitionSO>> loads, List<Task> sprites)
    {
        AddAccessoryCard(string.Empty, "无");
        for (int i = 0; i < loads.Count; i++)
        {
            AccessoryDefinitionSO definition = loads[i].Result;
            if (definition && !_accessories.ContainsKey(_accessoryResourceIds[i]))
            {
                _accessories.Add(_accessoryResourceIds[i], definition);
                LoadoutWeaponCardView card = AddAccessoryCard(_accessoryResourceIds[i], definition.DisplayName);
                sprites.Add(LoadAccessorySilhouetteAsync(resources, card, definition));
            }
        }
    }

    private LoadoutWeaponCardView AddAccessoryCard(string id, string displayName)
    {
        LoadoutWeaponCardView card = Instantiate(_accessoryCardTemplate, _accessoryListContent);
        card.name = string.IsNullOrEmpty(id) ? "None" : id;
        card.Configure(id, displayName, BombShopColumn.Pistol, null);
        card.Clicked += HandleAccessoryClicked;
        _accessoryCards.Add(card);
        return card;
    }

    private async Task LoadAccessorySilhouetteAsync(ResourceScope resources, LoadoutWeaponCardView card, AccessoryDefinitionSO definition)
    {
        Sprite silhouette = await resources.LoadAsync<Sprite>(definition.SilhouetteResourceId);
        if (this && !resources.IsDisposed && card)
        {
            if (!silhouette)
            {
                throw new InvalidOperationException(definition.DisplayName + "的挂件剪影无法加载：" + definition.SilhouetteResourceId);
            }
            card.Configure(card.ResourceId, definition.DisplayName, BombShopColumn.Pistol, silhouette);
        }
    }

    private async Task LoadSilhouetteAsync(ResourceScope resources, LoadoutWeaponCardView card, WeaponDefinitionSO definition)
    {
        Sprite silhouette = await resources.LoadAsync<Sprite>(definition.Basic.SilhouetteResourceId);
        if (this && !resources.IsDisposed && card)
        {
            card.Configure(card.ResourceId, definition.Basic.WeaponName, BombShopColumn.Pistol, silhouette);
        }
    }

    private async Task ShowSelectionAsync(WeaponDefinitionSO definition, int version)
    {
        try
        {
            bool shown = await _preview.ShowWeaponAsync(definition);
            if (!this || _closing || version != _selectionVersion)
            {
                return;
            }
            if (!shown)
            {
                SetStatus("模型加载失败，请重新选择枪械。");
                return;
            }
            await _preview.ConfigureEquipmentAsync(_edit.GetBindings(definition.Basic.WeaponId));
            if (this && !_closing && version == _selectionVersion)
            {
                BuildMountButtons();
            }
        }
        catch (Exception exception)
        {
            if (this && !_closing && version == _selectionVersion)
            {
                SetStatus("模型加载失败，请重新选择枪械。");
                Debug.LogWarning("挂饰预览加载失败：" + exception.Message, this);
            }
        }
    }

    private void RefreshEquipment()
    {
        if (TryGetHost(out string hostId) && _preview.WeaponRoot)
        {
            PreviewTask = _preview.ConfigureEquipmentAsync(_edit.GetBindings(hostId));
        }
        RefreshSelectionVisuals();
    }

    private void RefreshSelectionVisuals()
    {
        if (_gloveMode)
        {
            RefreshGloveVisuals();
            return;
        }
        string equipped = _edit != null && TryGetHost(out string hostId)
            ? _edit.GetEquippedResourceId(hostId, _selectedMountId) : string.Empty;
        string description = string.Empty;
        for (int i = 0; i < _accessoryCards.Count; i++)
        {
            _accessoryCards[i].SetSelected(_accessoryCards[i].ResourceId == equipped);
        }
        _saveButton.gameObject.SetActive(HasUnsavedChanges);
        _saveButton.interactable = HasUnsavedChanges;
        bool showCallout = _listExpanded && !string.IsNullOrEmpty(equipped);
        if (showCallout)
        {
            if (_accessories.TryGetValue(equipped, out AccessoryDefinitionSO definition))
            {
                _equippedName.text = definition.DisplayName;
                description = definition.Description;
            }
            else
            {
                _equippedName.text = "挂件资源不可用";
            }
        }
        UpdateEquippedCalloutLayout(showCallout, description);
    }

    private void UpdateEquippedCalloutLayout(bool visible, string description)
    {
        _calloutVisible = visible;
        if (visible || _calloutProgress <= 0f)
        {
            _equippedDescription.text = visible ? description : string.Empty;
        }
        _equippedCallout.SetActive(visible || _calloutProgress > 0f);
        RectTransform callout = _calloutRect;
        callout.offsetMin = new Vector2(40f, 12f);
        callout.offsetMax = new Vector2(-16f, 38f);
        _equippedRule.anchorMin = Vector2.zero;
        _equippedRule.anchorMax = Vector2.right;
        RectTransform nameRect = _equippedName.rectTransform;
        nameRect.anchorMin = Vector2.zero;
        nameRect.anchorMax = Vector2.right;
        RectTransform descriptionRect = _equippedDescription.rectTransform;
        descriptionRect.anchorMin = new Vector2(0.6f, 0f);
        descriptionRect.anchorMax = new Vector2(1f, 0f);
        descriptionRect.offsetMin = new Vector2(0f, 14f);
        descriptionRect.offsetMax = new Vector2(-8f, 14f + 3f * _descriptionLineHeight);
        _equippedDescription.maxVisibleLines = 3;
        _equippedDescription.overflowMode = TextOverflowModes.Ellipsis;
        _equippedDescription.alignment = TextAlignmentOptions.TopLeft;
        _equippedDescription.ForceMeshUpdate();
        int lineCount = string.IsNullOrWhiteSpace(_equippedDescription.text)
            ? 0 : Mathf.Clamp(_equippedDescription.textInfo.lineCount, 1, 3);
        float descriptionHeight = lineCount * _descriptionLineHeight;
        float lineY = 14f + descriptionHeight + (lineCount > 0 ? 8f : 0f);
        callout.offsetMax = new Vector2(-16f, lineY + 38f);
        _equippedRule.offsetMin = new Vector2(0f, lineY);
        _equippedRule.offsetMax = new Vector2(0f, lineY + 2f);
        nameRect.offsetMin = new Vector2(0f, lineY + 5f);
        nameRect.offsetMax = new Vector2(-6f, lineY + 34f);
        descriptionRect.offsetMax = new Vector2(-8f, 14f + descriptionHeight);
        _calloutShownPosition = callout.anchoredPosition;
        _calloutDescriptionHeight = descriptionHeight;
        ApplyEquippedCalloutPosition();
        _lastCalloutVisible = visible;
        _lastCalloutDescription = _equippedDescription.text;
        _lastCalloutWidth = callout.rect.width;
    }

    private void RefreshEquippedCalloutLayoutIfNeeded()
    {
        if (!_equippedCallout || !_equippedDescription)
        {
            return;
        }
        RectTransform callout = _calloutRect;
        if (!callout)
        {
            return;
        }
        bool visible = _calloutVisible;
        string description = _equippedDescription.text ?? string.Empty;
        float width = callout.rect.width;
        if (visible != _lastCalloutVisible || !string.Equals(description, _lastCalloutDescription, StringComparison.Ordinal) ||
            Mathf.Abs(width - _lastCalloutWidth) > 0.5f)
        {
            UpdateEquippedCalloutLayout(visible, description);
        }
    }

    private void AnimateEquippedCallout()
    {
        float target = _calloutVisible ? 1f : 0f;
        if (_calloutProgress == target)
        {
            return;
        }
        _calloutProgress = Mathf.MoveTowards(_calloutProgress, target,
            Time.unscaledDeltaTime / _calloutSlideDuration);
        ApplyEquippedCalloutPosition();
        if (!_calloutVisible && _calloutProgress <= 0f)
        {
            UpdateEquippedCalloutLayout(false, string.Empty);
        }
    }

    private void ApplyEquippedCalloutPosition()
    {
        float eased = _calloutProgress * _calloutProgress * (3f - 2f * _calloutProgress);
        float distance = _calloutRect.rect.height + _previewPanel.offsetMin.y + 24f;
        _calloutRect.anchoredPosition = _calloutShownPosition + Vector2.down * ((1f - eased) * distance);
        Vector2 savePosition;
        if (_calloutDescriptionHeight > 0f && (_calloutVisible || _calloutProgress > 0f))
        {
            RectTransform description = _equippedDescription.rectTransform;
            Vector3 descriptionLeft = _previewPanel.InverseTransformPoint(description.TransformPoint(
                new Vector3(description.rect.xMin, description.rect.center.y, 0f)));
            savePosition = new Vector2(descriptionLeft.x - 12f, descriptionLeft.y);
        }
        else
        {
            savePosition = new Vector2(_previewPanel.rect.center.x + _saveRect.rect.width * 0.5f,
                _previewPanel.rect.yMin + 36f);
        }
        _saveRect.anchoredPosition = savePosition - new Vector2(_previewPanel.rect.xMax, _previewPanel.rect.center.y);
        _preview.SetAvailableAreaBottomOffset(Mathf.Lerp(24f, 128f + _calloutDescriptionHeight, eased));
    }

    private void BuildMountButtons()
    {
        ClearMountButtons();
        foreach (string mountId in _preview.MountIds)
        {
            WeaponCharmMountButtonUI button = Instantiate(_mountTemplate, _mountOverlay);
            button.Configure(mountId);
            button.Clicked += HandleMountClicked;
            _mountButtons.Add(button);
        }
    }

    private void ClearMountButtons()
    {
        for (int i = 0; i < _mountButtons.Count; i++)
        {
            _mountButtons[i].gameObject.SetActive(false);
            Destroy(_mountButtons[i].gameObject);
        }
        _mountButtons.Clear();
    }

    private void SetAccessoryListExpanded(bool expanded)
    {
        _listExpanded = expanded;
        if (expanded)
        {
            _accessoryListRoot.gameObject.SetActive(true);
        }
        else
        {
            _selectedMountId = null;
            _preview.SetSelectedMount(null);
        }
    }

    private void AnimateAccessoryList()
    {
        float target = _listExpanded ? 1f : 0f;
        _listProgress = Mathf.MoveTowards(_listProgress, target, Time.unscaledDeltaTime / _listSlideDuration);
        float eased = _listProgress * _listProgress * (3f - 2f * _listProgress);
        float width = _accessoryListRoot.rect.width + _listGap;
        _accessoryListRoot.anchoredPosition = new Vector2((eased - 1f) * width, 0f);
        Vector2 offset = _previewPanel.offsetMin;
        offset.x = _accessoryListClip.offsetMin.x + width * eased;
        _previewPanel.offsetMin = offset;
        if (!_listExpanded && _listProgress <= 0f)
        {
            _accessoryListRoot.gameObject.SetActive(false);
        }
    }

    private bool TryGetHost(out string hostId)
    {
        hostId = null;
        if (_selectedResourceId == null || !_weapons.TryGetValue(_selectedResourceId, out WeaponDefinitionSO definition))
        {
            return false;
        }
        hostId = definition.Basic.WeaponId;
        return true;
    }

    private void HandleWeaponClicked(LoadoutWeaponCardView card)
    {
        SelectWeapon(card.ResourceId);
    }

    private void HandleAccessoryClicked(LoadoutWeaponCardView card)
    {
        SelectAccessory(card.ResourceId);
    }

    private void HandleMountClicked(WeaponCharmMountButtonUI button)
    {
        SelectMount(button.MountId);
    }

    private void HandleClosed()
    {
        ReleaseSession();
        ResourceMgr.instance.ReleaseInstance(gameObject);
    }

    private void ReleaseSession()
    {
        _closing = true;
        _selectionVersion++;
        _edit?.Revert();
        _gloveEdit?.Revert();
        if (_glovePreview)
        {
            _glovePreview.ClearPreview();
        }
        _resources?.Dispose();
        _resources = null;
        _modal?.Release();
        _modal = null;
    }

    private void SetStatus(string value)
    {
        _status.text = value;
    }
}
