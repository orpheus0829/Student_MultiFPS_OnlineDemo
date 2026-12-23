using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class LoadoutEditorTabletView : MonoBehaviour
{
    [Header("公共平板")]
    [SerializeField] private TabletPresentation _presentation;

    [Header("页头")]
    [SerializeField] private TMP_Text _titleText;
    [SerializeField] private Button _modeSwitchButton;
    [SerializeField] private Graphic _modeSwitchBackground;
    [SerializeField] private TMP_Text _modeSwitchText;
    [SerializeField] private TMP_Dropdown _planDropdown;
    [SerializeField] private Button _deletePlanButton;

    [Header("分类")]
    [SerializeField] private GameObject _lightSection;
    [SerializeField] private GameObject _mediumSection;
    [SerializeField] private GameObject _heavySection;
    [SerializeField] private GameObject _tacticalThrowableSection;
    [SerializeField] private GameObject _damageThrowableSection;
    [SerializeField] private TMP_Text _pistolSectionTitle;
    [SerializeField] private TMP_Text _lightSectionTitle;
    [SerializeField] private TMP_Text _mediumSectionTitle;
    [SerializeField] private TMP_Text _heavySectionTitle;
    [SerializeField] private TMP_Text _tacticalThrowableSectionTitle;
    [SerializeField] private TMP_Text _damageThrowableSectionTitle;
    [SerializeField] private LoadoutWeaponCardView[] _pistolCards = Array.Empty<LoadoutWeaponCardView>();
    [SerializeField] private LoadoutWeaponCardView[] _lightCards = Array.Empty<LoadoutWeaponCardView>();
    [SerializeField] private LoadoutWeaponCardView[] _mediumCards = Array.Empty<LoadoutWeaponCardView>();
    [SerializeField] private LoadoutWeaponCardView[] _heavyCards = Array.Empty<LoadoutWeaponCardView>();
    [SerializeField] private LoadoutWeaponCardView[] _tacticalThrowableCards = Array.Empty<LoadoutWeaponCardView>();
    [SerializeField] private LoadoutWeaponCardView[] _damageThrowableCards = Array.Empty<LoadoutWeaponCardView>();

    [Header("底栏")]
    [SerializeField] private Button _saveButton;
    [SerializeField] private Button _closeButton;
    [SerializeField] private TMP_Text _statusText;

    private readonly Dictionary<BombShopColumn, List<string>> _bombSelections =
        new Dictionary<BombShopColumn, List<string>>();
    private readonly List<string> _bombTacticalThrowableSelections = new List<string>();
    private readonly List<string> _bombDamageThrowableSelections = new List<string>();
    private readonly List<int> _planNumbers = new List<int>();
    private PlayerLoadoutProfileService _profileService;
    private PlayerLoadoutProfile _draftProfile;
    private int _activePlanNumber;
    private string _regularSidearmId;
    private string _regularPrimaryId;
    private string _regularTacticalThrowableId;
    private string _regularDamageThrowableId;
    private bool _regularMode;
    private bool _suppressDropdown;
    private Action<LoadoutEditorTabletView> _closeRequested;

    public bool IsRegularMode { get { return _regularMode; } }

    private void Awake()
    {
        if (_modeSwitchButton)
        {
            _modeSwitchButton.onClick.AddListener(SwitchMode);
        }
        if (_planDropdown)
        {
            _planDropdown.onValueChanged.AddListener(HandlePlanChanged);
        }
        if (_deletePlanButton)
        {
            _deletePlanButton.onClick.AddListener(DeleteCurrentPlan);
        }
        if (_saveButton)
        {
            _saveButton.onClick.AddListener(SaveDraft);
        }
        if (_closeButton)
        {
            _closeButton.onClick.AddListener(RequestClose);
        }
        SubscribeCards(_pistolCards);
        SubscribeCards(_lightCards);
        SubscribeCards(_mediumCards);
        SubscribeCards(_heavyCards);
        CreateThrowableCardsIfNeeded();
        SubscribeCards(_tacticalThrowableCards);
        SubscribeCards(_damageThrowableCards);
    }

    private void OnDestroy()
    {
        UnsubscribeCards(_pistolCards);
        UnsubscribeCards(_lightCards);
        UnsubscribeCards(_mediumCards);
        UnsubscribeCards(_heavyCards);
        UnsubscribeCards(_tacticalThrowableCards);
        UnsubscribeCards(_damageThrowableCards);
    }

    public void Configure(
        PlayerLoadoutProfileService profileService,
        Action<LoadoutEditorTabletView> closeRequested)
    {
        _profileService = profileService;
        _draftProfile = profileService?.CreateEditableCopy();
        _closeRequested = closeRequested;
        CopyProfileToDraft();
        SetMode(false, false);
    }

    public void Open()
    {
        if (_presentation)
        {
            _presentation.Open(true);
        }
    }

    public void Close()
    {
        if (!_presentation)
        {
            RequestClose();
            return;
        }
        _presentation.Closed -= HandlePresentationClosed;
        _presentation.Closed += HandlePresentationClosed;
        _presentation.Close();
    }

    public void BindCatalog(
        IReadOnlyList<BombShopItemConfig> items,
        IReadOnlyDictionary<string, Sprite> sprites)
    {
        ClearCards(_pistolCards);
        ClearCards(_lightCards);
        ClearCards(_mediumCards);
        ClearCards(_heavyCards);
        ClearCards(_tacticalThrowableCards);
        ClearCards(_damageThrowableCards);
        int pistol = 0;
        int light = 0;
        int medium = 0;
        int heavy = 0;
        int tacticalThrowable = 0;
        int damageThrowable = 0;
        if (items == null)
        {
            return;
        }
        for (int i = 0; i < items.Count; i++)
        {
            BombShopItemConfig item = items[i];
            if (item == null || item.Kind == BombShopItemKind.Armor ||
                item.Kind == BombShopItemKind.Helmet)
            {
                continue;
            }
            LoadoutWeaponCardView card = TakeCard(
                item.Column,
                item.Kind,
                ref pistol,
                ref light,
                ref medium,
                ref heavy,
                ref tacticalThrowable,
                ref damageThrowable);
            if (!card)
            {
                continue;
            }
            Sprite sprite = null;
            sprites?.TryGetValue(item.ResourceId, out sprite);
            card.Configure(item.ResourceId, item.DisplayName, item.Column, sprite);
        }
        RefreshSelectionVisuals();
    }

    private void SwitchMode()
    {
        if (_presentation && _presentation.IsTransitioning)
        {
            return;
        }
        bool next = !_regularMode;
        if (_presentation)
        {
            _presentation.PlayLoadingTransition(() => SetMode(next, true));
        }
        else
        {
            SetMode(next, true);
        }
    }

    private void SetMode(bool regular, bool refreshDraft)
    {
        _regularMode = regular;
        if (refreshDraft)
        {
            CopyProfileToDraft();
        }
        if (_titleText)
        {
            _titleText.text = regular
                ? "装备配置[<color=#559BFF>常规</color>]"
                : "装备配置[<color=#FF5656>爆破</color>]";
        }
        if (_modeSwitchText)
        {
            _modeSwitchText.text = regular ? "常规  ⇄" : "爆破  ⇄";
        }
        if (_modeSwitchBackground)
        {
            _modeSwitchBackground.color = regular
                ? new Color(0.12f, 0.39f, 0.72f, 1f)
                : new Color(0.72f, 0.14f, 0.14f, 1f);
        }
        if (_planDropdown)
        {
            _planDropdown.gameObject.SetActive(regular);
        }
        if (_deletePlanButton)
        {
            _deletePlanButton.gameObject.SetActive(regular);
        }
        if (_lightSection)
        {
            _lightSection.SetActive(true);
        }
        if (_mediumSection)
        {
            _mediumSection.SetActive(true);
        }
        if (_heavySection)
        {
            _heavySection.SetActive(true);
        }
        if (_tacticalThrowableSection)
        {
            _tacticalThrowableSection.SetActive(true);
        }
        if (_damageThrowableSection)
        {
            _damageThrowableSection.SetActive(true);
        }
        if (_pistolSectionTitle)
        {
            _pistolSectionTitle.text = "手枪";
        }
        if (_lightSectionTitle)
        {
            _lightSectionTitle.text = regular ? "长枪" : "轻型武器";
        }
        if (_mediumSectionTitle)
        {
            _mediumSectionTitle.text = regular ? string.Empty : "中型武器";
        }
        if (_heavySectionTitle)
        {
            _heavySectionTitle.text = regular ? string.Empty : "重型武器";
        }
        if (_tacticalThrowableSectionTitle)
        {
            _tacticalThrowableSectionTitle.text = "战术道具";
        }
        if (_damageThrowableSectionTitle)
        {
            _damageThrowableSectionTitle.text = "伤害道具";
        }
        RefreshPlanDropdown();
        RefreshSelectionVisuals();
        SetStatus(string.Empty);
    }

    private void HandleCardClicked(LoadoutWeaponCardView card)
    {
        if (!card || string.IsNullOrWhiteSpace(card.ResourceId))
        {
            return;
        }
        if (_regularMode)
        {
            if (card.Column == BombShopColumn.Pistol)
            {
                _regularSidearmId = card.ResourceId;
            }
            else if (card.Column == BombShopColumn.Throwable)
            {
                if (IsThrowableTactical(card)) _regularTacticalThrowableId = card.ResourceId;
                else _regularDamageThrowableId = card.ResourceId;
            }
            else
            {
                _regularPrimaryId = card.ResourceId;
            }
            RefreshSelectionVisuals();
            return;
        }
        List<string> selected;
        if (card.Column == BombShopColumn.Throwable)
        {
            selected = IsThrowableTactical(card) ? _bombTacticalThrowableSelections : _bombDamageThrowableSelections;
        }
        else if (!_bombSelections.TryGetValue(card.Column, out selected))
        {
            selected = new List<string>();
            _bombSelections[card.Column] = selected;
        }
        int existing = FindId(selected, card.ResourceId);
        if (existing >= 0)
        {
            selected.RemoveAt(existing);
        }
        else
        {
            selected.Add(card.ResourceId);
            int maximum = card.Column == BombShopColumn.Throwable
                ? PlayerLoadoutProfile.MaximumBombThrowableSelection
                : PlayerLoadoutProfile.MaximumBombSelectionPerColumn;
            while (selected.Count > maximum)
            {
                selected.RemoveAt(0);
            }
        }
        RefreshSelectionVisuals();
    }

    private void HandlePlanChanged(int dropdownIndex)
    {
        if (_suppressDropdown || !_regularMode)
        {
            return;
        }
        if (dropdownIndex >= _planNumbers.Count)
        {
            CreatePlan();
            return;
        }
        if (dropdownIndex < 0)
        {
            return;
        }
        LoadPlan(_planNumbers[dropdownIndex]);
    }

    private void CreatePlan()
    {
        if (_draftProfile == null)
        {
            return;
        }
        RegularLoadoutPlan plan = _draftProfile?.CreateRegularPlan();
        if (plan == null)
        {
            SetStatus("最多只能保存5套方案");
            RefreshPlanDropdown();
            return;
        }
        LoadPlan(plan.PlanNumber);
        RefreshPlanDropdown();
        SetStatus("已新建" + plan.DisplayName);
    }

    private void DeleteCurrentPlan()
    {
        if (_draftProfile == null || !_draftProfile.DeleteRegularPlan(_activePlanNumber))
        {
            SetStatus("至少保留一套方案");
            return;
        }
        RegularLoadoutPlan active = _draftProfile.GetActiveRegularPlan();
        LoadPlan(active != null ? active.PlanNumber : 1);
        RefreshPlanDropdown();
        SetStatus("方案已删除");
    }

    private void SaveDraft()
    {
        if (_profileService == null)
        {
            return;
        }
        if (_regularMode)
        {
            _draftProfile.SetRegularPlan(
                _activePlanNumber,
                _regularSidearmId,
                _regularPrimaryId,
                _regularTacticalThrowableId,
                _regularDamageThrowableId);
            _draftProfile.SetActiveRegularPlan(_activePlanNumber);
        }
        else
        {
            SaveBombColumn(BombShopColumn.Pistol);
            SaveBombColumn(BombShopColumn.Light);
            SaveBombColumn(BombShopColumn.Medium);
            SaveBombColumn(BombShopColumn.Heavy);
            _draftProfile.SetBombThrowableSelection(true, _bombTacticalThrowableSelections);
            _draftProfile.SetBombThrowableSelection(false, _bombDamageThrowableSelections);
        }
        if (_profileService.ApplyEditedProfile(_draftProfile))
        {
            _draftProfile = _profileService.CreateEditableCopy();
            SetStatus("战备已保存");
        }
        else
        {
            SetStatus("保存失败");
        }
    }

    private void SaveBombColumn(BombShopColumn column)
    {
        if (_bombSelections.TryGetValue(column, out List<string> selected))
        {
            _draftProfile.SetBombSelection(column, selected);
        }
    }

    private void CopyProfileToDraft()
    {
        if (_draftProfile == null)
        {
            return;
        }
        _bombSelections.Clear();
        CopyBombColumn(BombShopColumn.Pistol);
        CopyBombColumn(BombShopColumn.Light);
        CopyBombColumn(BombShopColumn.Medium);
        CopyBombColumn(BombShopColumn.Heavy);
        _bombTacticalThrowableSelections.Clear();
        _bombDamageThrowableSelections.Clear();
        _bombTacticalThrowableSelections.AddRange(_draftProfile.BombTacticalThrowableResourceIds);
        _bombDamageThrowableSelections.AddRange(_draftProfile.BombDamageThrowableResourceIds);
        RegularLoadoutPlan active = _draftProfile.GetActiveRegularPlan();
        LoadPlan(active != null ? active.PlanNumber : 1);
    }

    private void CopyBombColumn(BombShopColumn column)
    {
        IReadOnlyList<string> source = _draftProfile.GetBombSelection(column);
        _bombSelections[column] = new List<string>(source);
    }

    private void LoadPlan(int planNumber)
    {
        if (_draftProfile == null)
        {
            return;
        }
        RegularLoadoutPlan plan = _draftProfile.FindRegularPlan(planNumber);
        if (plan == null)
        {
            return;
        }
        _activePlanNumber = plan.PlanNumber;
        _regularSidearmId = plan.SidearmResourceId;
        _regularPrimaryId = plan.PrimaryResourceId;
        _regularTacticalThrowableId = plan.TacticalThrowableResourceId;
        _regularDamageThrowableId = plan.DamageThrowableResourceId;
        _draftProfile.SetActiveRegularPlan(_activePlanNumber);
        RefreshSelectionVisuals();
    }

    private void RefreshPlanDropdown()
    {
        if (!_planDropdown || _draftProfile == null)
        {
            return;
        }
        _suppressDropdown = true;
        _planNumbers.Clear();
        List<string> options = new List<string>();
        IReadOnlyList<RegularLoadoutPlan> plans = _draftProfile.RegularPlans;
        int selectedIndex = 0;
        for (int i = 0; i < plans.Count; i++)
        {
            RegularLoadoutPlan plan = plans[i];
            if (plan == null)
            {
                continue;
            }
            if (plan.PlanNumber == _activePlanNumber)
            {
                selectedIndex = _planNumbers.Count;
            }
            _planNumbers.Add(plan.PlanNumber);
            options.Add(plan.DisplayName);
        }
        if (_planNumbers.Count < PlayerLoadoutProfile.MaximumRegularPlanCount)
        {
            options.Add("新建方案");
        }
        _planDropdown.ClearOptions();
        _planDropdown.AddOptions(options);
        _planDropdown.SetValueWithoutNotify(Mathf.Clamp(selectedIndex, 0, options.Count - 1));
        _planDropdown.RefreshShownValue();
        _suppressDropdown = false;
    }

    private void RefreshSelectionVisuals()
    {
        RefreshCards(_pistolCards);
        RefreshCards(_lightCards);
        RefreshCards(_mediumCards);
        RefreshCards(_heavyCards);
        RefreshCards(_tacticalThrowableCards);
        RefreshCards(_damageThrowableCards);
    }

    private void RefreshCards(LoadoutWeaponCardView[] cards)
    {
        for (int i = 0; i < cards.Length; i++)
        {
            LoadoutWeaponCardView card = cards[i];
            if (!card || string.IsNullOrWhiteSpace(card.ResourceId))
            {
                continue;
            }
            bool selected;
            if (_regularMode)
            {
                if (card.Column == BombShopColumn.Pistol)
                {
                    selected = SameId(card.ResourceId, _regularSidearmId);
                }
                else if (card.Column == BombShopColumn.Throwable)
                {
                    selected = IsThrowableTactical(card)
                        ? SameId(card.ResourceId, _regularTacticalThrowableId)
                        : SameId(card.ResourceId, _regularDamageThrowableId);
                }
                else
                {
                    selected = SameId(card.ResourceId, _regularPrimaryId);
                }
            }
            else
            {
                List<string> ids = card.Column == BombShopColumn.Throwable
                    ? (IsThrowableTactical(card) ? _bombTacticalThrowableSelections : _bombDamageThrowableSelections)
                    : (_bombSelections.TryGetValue(card.Column, out List<string> existing) ? existing : null);
                selected = ids != null && FindId(ids, card.ResourceId) >= 0;
            }
            card.SetSelected(selected);
        }
    }

    private LoadoutWeaponCardView TakeCard(
        BombShopColumn column,
        BombShopItemKind kind,
        ref int pistol,
        ref int light,
        ref int medium,
        ref int heavy,
        ref int tacticalThrowable,
        ref int damageThrowable)
    {
        switch (column)
        {
            case BombShopColumn.Pistol: return Take(_pistolCards, ref pistol);
            case BombShopColumn.Light: return Take(_lightCards, ref light);
            case BombShopColumn.Medium: return Take(_mediumCards, ref medium);
            case BombShopColumn.Heavy: return Take(_heavyCards, ref heavy);
            case BombShopColumn.Throwable:
                return kind == BombShopItemKind.TacticalThrowable
                    ? Take(_tacticalThrowableCards, ref tacticalThrowable)
                    : Take(_damageThrowableCards, ref damageThrowable);
            default: return null;
        }
    }

    private static LoadoutWeaponCardView Take(LoadoutWeaponCardView[] cards, ref int index)
    {
        return index < cards.Length ? cards[index++] : null;
    }

    private void CreateThrowableCardsIfNeeded()
    {
        if (_tacticalThrowableCards.Length == 0 && _damageThrowableCards.Length == 0 && _heavyCards.Length > 0 && _heavyCards[0])
        {
            _tacticalThrowableCards = CreateClonedCards(_heavyCards[0], 3, "战术道具");
            _damageThrowableCards = CreateClonedCards(_heavyCards[0], 3, "伤害道具");
        }
    }

    private static LoadoutWeaponCardView[] CreateClonedCards(LoadoutWeaponCardView source, int count, string prefix)
    {
        LoadoutWeaponCardView[] cards = new LoadoutWeaponCardView[count];
        Transform parent = source.transform.parent;
        for (int index = 0; index < count; index++)
        {
            GameObject clone = UnityEngine.Object.Instantiate(source.gameObject, parent);
            clone.name = prefix + "_" + index;
            RectTransform rect = clone.transform as RectTransform;
            RectTransform sourceRect = source.transform as RectTransform;
            if (rect && sourceRect)
            {
                rect.anchoredPosition = sourceRect.anchoredPosition + new Vector2(0f, -110f * (index + 1));
            }
            cards[index] = clone.GetComponent<LoadoutWeaponCardView>();
            cards[index].Clear();
        }
        return cards;
    }

    private static bool IsThrowableTactical(LoadoutWeaponCardView card)
    {
        return card && (card.ResourceId.Contains("flash") || card.ResourceId.Contains("stun") ||
            card.ResourceId.Contains("electric_pulse"));
    }

    private void RequestClose()
    {
        _closeRequested?.Invoke(this);
    }

    private void HandlePresentationClosed()
    {
        if (_presentation)
        {
            _presentation.Closed -= HandlePresentationClosed;
        }
        RequestClose();
    }

    private void SetStatus(string value)
    {
        if (_statusText)
        {
            _statusText.text = value ?? string.Empty;
        }
    }

    private void SubscribeCards(LoadoutWeaponCardView[] cards)
    {
        for (int i = 0; i < cards.Length; i++)
        {
            if (cards[i])
            {
                cards[i].Clicked += HandleCardClicked;
            }
        }
    }

    private void UnsubscribeCards(LoadoutWeaponCardView[] cards)
    {
        for (int i = 0; i < cards.Length; i++)
        {
            if (cards[i])
            {
                cards[i].Clicked -= HandleCardClicked;
            }
        }
    }

    private static void ClearCards(LoadoutWeaponCardView[] cards)
    {
        for (int i = 0; i < cards.Length; i++)
        {
            if (cards[i])
            {
                cards[i].Clear();
            }
        }
    }

    private static int FindId(List<string> ids, string resourceId)
    {
        for (int i = 0; i < ids.Count; i++)
        {
            if (SameId(ids[i], resourceId))
            {
                return i;
            }
        }
        return -1;
    }

    private static bool SameId(string left, string right)
    {
        return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }
}


