using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class WeaponCharmTabletUI
{
    [Header("饰品类别")]
    [SerializeField] private TMP_Text _title;
    [SerializeField] private Button _modeSwitchButton;
    [SerializeField] private Graphic _modeSwitchBackground;
    [SerializeField] private TMP_Text _modeSwitchText;

    [Header("手套与动作")]
    [SerializeField, ResourceId(typeof(GloveSkinDefinitionSO))] private string[] _gloveResourceIds;
    [SerializeField] private GlovePreview _glovePreview;
    [SerializeField] private GameObject _actionBar;
    [SerializeField] private Button _reloadButton;
    [SerializeField] private Button _emptyReloadButton;
    [SerializeField] private Button _fireButton;

    private readonly Dictionary<string, GloveSkinDefinitionSO> _gloves = new Dictionary<string, GloveSkinDefinitionSO>(StringComparer.Ordinal);
    private readonly List<LoadoutWeaponCardView> _gloveCards = new List<LoadoutWeaponCardView>();
    private readonly List<LoadoutWeaponCardView> _gloveWeaponCards = new List<LoadoutWeaponCardView>();
    private GloveSkinEditSession _gloveEdit;
    private bool _gloveMode;
    private string _gloveWeaponId;
    private int _gloveSelectionVersion;
    private bool _pendingGloveMode;

    public bool IsGloveMode { get { return _gloveMode; } }
    public string SelectedGloveResourceId { get { return _gloveEdit == null ? null : _gloveEdit.SelectedResourceId; } }
    public string SelectedGloveWeaponResourceId { get { return _gloveWeaponId; } }
    public string OwnerAccountId { get { return _account == null ? null : _account.AccountId; } }

    private void InitializeGlovePage()
    {
        _modeSwitchButton.onClick.AddListener(SwitchMode);
        _reloadButton.onClick.AddListener(PreviewReload);
        _emptyReloadButton.onClick.AddListener(PreviewEmptyReload);
        _fireButton.onClick.AddListener(PreviewFire);
        _glovePreview.gameObject.SetActive(false);
        _actionBar.SetActive(false);
        RefreshModeTitle();
    }

    public void SwitchMode()
    {
        SetGloveMode(!_gloveMode);
    }

    public void SetGloveMode(bool gloves)
    {
        if (_closing || _gloveMode == gloves || _edit == null || _gloveCards.Count == 0 ||
            _gloveWeaponCards.Count == 0 || _presentation.IsTransitioning)
        {
            return;
        }
        _pendingGloveMode = gloves;
        _glovePreview.StopAction();
        ResetEquippedCallout();
        _presentation.PlayLoadingTransition(ApplyPendingMode);
    }

    private void ApplyPendingMode()
    {
        if (_closing)
        {
            return;
        }
        bool gloves = _pendingGloveMode;
        _selectionVersion++;
        _gloveSelectionVersion++;
        _edit.Revert();
        _gloveEdit.Revert();
        _preview.ClearPreview();
        _glovePreview.ClearPreview();
        ClearMountButtons();
        _gloveMode = gloves;
        SetAccessoryListExpanded(false);
        _listProgress = 0f;
        ResetEquippedCallout();
        _selectedResourceId = null;
        _gloveWeaponId = null;
        _mountOverlay.gameObject.SetActive(!gloves);
        _preview.gameObject.SetActive(!gloves);
        _glovePreview.gameObject.SetActive(gloves);
        _actionBar.SetActive(gloves);
        SetCardsActive(_cards, !gloves);
        SetCardsActive(_accessoryCards, !gloves);
        SetCardsActive(_gloveCards, gloves);
        SetCardsActive(_gloveWeaponCards, gloves);
        RefreshModeTitle();
        SetStatus(string.Empty);
        if (gloves)
        {
            string initial = _gloves.ContainsKey(_gloveEdit.SelectedResourceId)
                ? _gloveEdit.SelectedResourceId : _gloveCards[0].ResourceId;
            SelectGlove(initial);
        }
        else
        {
            SelectWeapon(_cards[0].ResourceId);
        }
    }

    private void ResetEquippedCallout()
    {
        _calloutProgress = 0f;
        _calloutVisible = false;
        _equippedName.text = string.Empty;
        _equippedDescription.text = string.Empty;
        _saveButton.gameObject.SetActive(false);
        _saveButton.interactable = false;
        UpdateEquippedCalloutLayout(false, string.Empty);
        _equippedCallout.SetActive(false);
    }

    public void SelectGlove(string resourceId)
    {
        if (_closing || !_gloveMode || !_gloves.ContainsKey(resourceId))
        {
            return;
        }
        _gloveEdit.Select(resourceId);
        SetAccessoryListExpanded(true);
        _mountName.text = "枪械";
        SetStatus(string.Empty);
        if (string.IsNullOrEmpty(_gloveWeaponId))
        {
            SelectGloveWeapon(_gloveWeaponCards[0].ResourceId);
        }
        else
        {
            _glovePreview.StopAction();
            PreviewTask = ShowGloveSelectionAsync(null, ++_gloveSelectionVersion);
        }
        RefreshGloveVisuals();
    }

    public void SelectGloveWeapon(string resourceId)
    {
        if (_closing || !_gloveMode || !_listExpanded ||
            !_weapons.TryGetValue(resourceId, out WeaponDefinitionSO definition))
        {
            return;
        }
        if (_gloveWeaponId == resourceId)
        {
            return;
        }
        _glovePreview.StopAction();
        _gloveWeaponId = resourceId;
        _weaponName.text = definition.Basic.WeaponName;
        SetStatus(string.Empty);
        RefreshGloveVisuals();
        PreviewTask = ShowGloveSelectionAsync(definition, ++_gloveSelectionVersion);
    }

    public void PreviewReload()
    {
        PlayGloveAction(WeaponActionType.Reload);
    }

    public void PreviewEmptyReload()
    {
        PlayGloveAction(WeaponActionType.EmptyReload);
    }

    public void PreviewFire()
    {
        PlayGloveAction(WeaponActionType.Fire);
    }

    private void PlayGloveAction(WeaponActionType action)
    {
        if (!_closing && _gloveMode && _listExpanded)
        {
            _glovePreview.PlayAction(action);
        }
    }

    private async Task LoadGloveCardsAsync(ResourceScope resources)
    {
        List<Task<GloveSkinDefinitionSO>> loads = new List<Task<GloveSkinDefinitionSO>>();
        for (int i = 0; i < _gloveResourceIds.Length; i++)
        {
            loads.Add(resources.LoadAsync<GloveSkinDefinitionSO>(_gloveResourceIds[i]));
        }
        GloveSkinDefinitionSO[] definitions = await Task.WhenAll(loads);
        if (!this || resources.IsDisposed)
        {
            return;
        }
        List<Task> thumbnails = new List<Task>();
        for (int i = 0; i < definitions.Length; i++)
        {
            GloveSkinDefinitionSO definition = definitions[i];
            if (!definition)
            {
                throw new InvalidOperationException("手套数据无法加载：" + _gloveResourceIds[i]);
            }
            LoadoutWeaponCardView card = Instantiate(_cardTemplate, _listContent);
            card.name = _gloveResourceIds[i];
            card.SetPreserveSpriteColor(true);
            card.Configure(_gloveResourceIds[i], definition.DisplayName, BombShopColumn.Pistol, null);
            card.Clicked += HandleGloveClicked;
            card.gameObject.SetActive(false);
            _gloveCards.Add(card);
            _gloves.Add(_gloveResourceIds[i], definition);
            thumbnails.Add(LoadGloveThumbnailAsync(resources, card, definition));
        }
        await Task.WhenAll(thumbnails);
    }

    private async Task LoadGloveThumbnailAsync(ResourceScope resources, LoadoutWeaponCardView card, GloveSkinDefinitionSO definition)
    {
        Sprite sprite = await resources.LoadAsync<Sprite>(definition.ThumbnailResourceId);
        if (!this || resources.IsDisposed || !card)
        {
            return;
        }
        if (!sprite)
        {
            throw new InvalidOperationException("手套配色缩略图无法加载：" + definition.DisplayName);
        }
        card.Configure(card.ResourceId, definition.DisplayName, BombShopColumn.Pistol, sprite);
        card.gameObject.SetActive(_gloveMode);
    }

    private async Task BuildGloveWeaponCardsAsync(ResourceScope resources)
    {
        List<Task> sprites = new List<Task>();
        for (int i = 0; i < _cards.Count; i++)
        {
            LoadoutWeaponCardView card = Instantiate(_accessoryCardTemplate, _accessoryListContent);
            card.name = "GloveWeapon_" + _cards[i].name;
            string id = _cards[i].ResourceId;
            WeaponDefinitionSO definition = _weapons[id];
            card.Configure(id, definition.Basic.WeaponName, BombShopColumn.Pistol, null);
            card.Clicked += HandleGloveWeaponClicked;
            card.SetSelected(false);
            card.gameObject.SetActive(false);
            _gloveWeaponCards.Add(card);
            sprites.Add(LoadSilhouetteAsync(resources, card, definition));
        }
        await Task.WhenAll(sprites);
        if (this && !resources.IsDisposed)
        {
            SetCardsActive(_gloveWeaponCards, _gloveMode);
        }
    }

    private async Task ShowGloveSelectionAsync(WeaponDefinitionSO weapon, int version)
    {
        try
        {
            string skinId = _gloveEdit.SelectedResourceId;
            Task<bool> skinTask = _glovePreview.ShowSkinAsync(skinId, _gloves[skinId]);
            Task<bool> weaponTask = weapon ? _glovePreview.ShowWeaponAsync(weapon) : Task.FromResult(true);
            await Task.WhenAll(skinTask, weaponTask);
            if (!this || _closing || !_gloveMode || version != _gloveSelectionVersion)
            {
                return;
            }
            if (!skinTask.Result || !weaponTask.Result)
            {
                SetStatus("手套预览加载失败，请重新选择。");
            }
        }
        catch (Exception exception)
        {
            if (this && !_closing && _gloveMode && version == _gloveSelectionVersion)
            {
                SetStatus("手套预览加载失败，请重新选择。");
                Debug.LogWarning("手套预览加载失败：" + exception.Message, this);
            }
        }
    }

    private void SaveGloveChanges()
    {
        if (_closing || _gloveEdit == null || !_gloveEdit.IsDirty)
        {
            return;
        }
        if (_activeAccountIdAtOpen != AccountDataService.ActiveAccountId || !_gloveEdit.TrySave())
        {
            SetStatus("保存失败，账户配置可能已发生变化。请取消后重试。");
            return;
        }
        SetStatus(string.Empty);
        RefreshGloveVisuals();
    }

    private void RevertGloveSelection()
    {
        _gloveEdit.Revert();
        _glovePreview.StopAction();
        if (_gloves.ContainsKey(_gloveEdit.SelectedResourceId))
        {
            PreviewTask = ShowGloveSelectionAsync(null, ++_gloveSelectionVersion);
        }
    }

    private void RefreshGloveVisuals()
    {
        for (int i = 0; i < _gloveCards.Count; i++)
        {
            _gloveCards[i].SetSelected(_gloveCards[i].ResourceId == _gloveEdit.SelectedResourceId);
        }
        for (int i = 0; i < _gloveWeaponCards.Count; i++)
        {
            _gloveWeaponCards[i].SetSelected(_gloveWeaponCards[i].ResourceId == _gloveWeaponId);
        }
        _saveButton.gameObject.SetActive(HasUnsavedChanges);
        _saveButton.interactable = HasUnsavedChanges;
        bool visible = _listExpanded && _gloves.TryGetValue(_gloveEdit.SelectedResourceId, out _);
        string description = string.Empty;
        if (visible)
        {
            GloveSkinDefinitionSO definition = _gloves[_gloveEdit.SelectedResourceId];
            _equippedName.text = definition.DisplayName;
            description = definition.Description;
        }
        _actionBar.SetActive(_listExpanded);
        UpdateEquippedCalloutLayout(visible, description);
    }

    private void RefreshModeTitle()
    {
        _title.text = _gloveMode ? "饰品[手套]" : "饰品[挂件]";
        _modeSwitchText.text = _gloveMode ? "手套  ⇄" : "挂件  ⇄";
        _modeSwitchBackground.color = _gloveMode
            ? new Color(0.72f, 0.14f, 0.14f, 1f)
            : new Color(0.12f, 0.39f, 0.72f, 1f);
    }

    private static void SetCardsActive(List<LoadoutWeaponCardView> cards, bool active)
    {
        for (int i = 0; i < cards.Count; i++)
        {
            cards[i].gameObject.SetActive(active);
        }
    }

    private void HandleGloveClicked(LoadoutWeaponCardView card)
    {
        SelectGlove(card.ResourceId);
    }

    private void HandleGloveWeaponClicked(LoadoutWeaponCardView card)
    {
        SelectGloveWeapon(card.ResourceId);
    }
}
