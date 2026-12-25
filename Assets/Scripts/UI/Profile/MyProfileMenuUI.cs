using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MyProfileMenuUI : MonoBehaviour
{
    public const string ResourceId = "ui.profile.menu";
    private const string AvatarCatalogResourceId = PlayerAvatarCatalogSO.ResourceId;
    public const string ImportedAvatarId = PlayerAvatarLocalImage.ImportedAvatarId;
    private const long MaximumAvatarFileSize = 20 * 1024 * 1024;
    private const int MaximumAvatarDimension = 8192;
    private const long MaximumAvatarPixels = 4 * 1024 * 1024;
    private const int ImportedAvatarMaxDimension = 1024;
    public static readonly Color SelectedTabColor = new Color32(242, 209, 112, 255);
    private static readonly Color IdleTabColor = new Color32(48, 48, 50, 255);

    [Header("窗口")]
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private Button _closeButton;
    [Header("分栏")]
    [SerializeField] private Button _profileTabButton;
    [SerializeField] private Button _historyTabButton;
    [SerializeField] private Button _friendsTabButton;
    [SerializeField] private GameObject _profilePage;
    [SerializeField] private GameObject _historyPage;
    [SerializeField] private GameObject _friendsPage;
    [Header("我的档案")]
    [SerializeField] private TMP_Text _profileNameText;
    [SerializeField] private TMP_Text _accountIdText;
    [SerializeField] private TMP_Text[] _careerStatValues;
    [SerializeField] private TMP_Text _careerStatusText;
    [SerializeField] private Image _profileAvatar;
    [SerializeField] private Button _renameButton;
    [SerializeField] private Button _avatarButton;
    [Header("战绩列表")]
    [SerializeField] private RectTransform _historyContent;
    [SerializeField] private MatchHistoryCardUI _historyCardTemplate;
    [SerializeField] private TMP_Text _historyEmptyText;
    [SerializeField] private MapCatalogSO _mapCatalog;
    [Header("战绩详情")]
    [SerializeField] private GameObject _detailPage;
    [SerializeField] private Button _detailCloseButton;
    [SerializeField] private TMP_Text _detailOutcomeText;
    [SerializeField] private TMP_Text _detailFriendlyScoreText;
    [SerializeField] private TMP_Text _detailHostileScoreText;
    [SerializeField] private TMP_Text _detailModeText;
    [SerializeField] private TMP_Text _detailMapNameText;
    [SerializeField] private TMP_Text _detailDateText;
    [SerializeField] private Image _detailMapImage;
    [SerializeField] private ScoreboardPlayerRowUI[] _detailRows;
    [Header("改名窗口")]
    [SerializeField] private GameObject _renamePopup;
    [SerializeField] private Button _renameCloseButton;
    [SerializeField] private NameEntryForm _nameForm;
    [Header("头像选择")]
    [SerializeField] private GameObject _avatarPopup;
    [SerializeField] private Button _avatarCloseButton;
    [SerializeField] private RectTransform _avatarContent;
    [SerializeField] private PlayerAvatarOptionUI _avatarOptionTemplate;
    [SerializeField] private TMP_Text _avatarStatusText;

    private readonly List<MatchHistoryCardUI> _historyCards = new List<MatchHistoryCardUI>();
    private readonly List<PlayerAvatarOptionUI> _avatarOptions = new List<PlayerAvatarOptionUI>();
    private readonly List<MatchHistoryPlayerRecord> _sortedPlayers = new List<MatchHistoryPlayerRecord>();
    private readonly Dictionary<string, Task<Sprite>> _spriteLoads =
        new Dictionary<string, Task<Sprite>>(StringComparer.Ordinal);
    private readonly Dictionary<string, Task<WeaponDefinitionSO>> _weaponLoads =
        new Dictionary<string, Task<WeaponDefinitionSO>>(StringComparer.Ordinal);
    private IReadOnlyList<MatchHistoryRecord> _records;
    private AccountDataService _account;
    private GameplayModalSession _modal;
    private ResourceScope _scope;
    private PlayerAvatarCatalogSO _avatarCatalog;
    private Task<PlayerAvatarCatalogSO> _catalogLoad;
    private Task<WeaponCatalogSO> _weaponCatalogLoad;
    private string _activeAccountIdAtOpen;
    private int _openVersion;
    private int _detailVersion;
    private int _profileVersion;
    private int _openedFrame;
    private int _pageIndex;
    private bool _isOpen;
    private bool _historyLoaded;
    private bool _showingDetail;
    private TMP_Text[] _tabLabels;
    private Task _loadingTask = Task.CompletedTask;
    private CareerProfilePageView _careerProfileView;
    private Coroutine _avatarImportRoutine;
    private bool _avatarImportPending;
    private GameObject _avatarPickerRoot;
    private TMP_InputField _avatarPathInput;
    private TMP_Text _avatarPickerHint;
    private RectTransform _avatarListContent;

    public bool IsOpen { get { return _isOpen; } }
    public Task LoadingTask { get { return _loadingTask; } }
    public event Action Closed;

    private void Awake()
    {
        if (_profileAvatar)
        {
            _profileAvatar.preserveAspect = true;
        }
        AddListener(_closeButton, Back);
        AddListener(_profileTabButton, ShowProfile);
        AddListener(_historyTabButton, ShowHistory);
        AddListener(_friendsTabButton, ShowFriends);
        AddListener(_renameButton, OpenRename);
        AddListener(_avatarButton, OpenAvatarPicker);
        AddListener(_detailCloseButton, Back);
        AddListener(_renameCloseButton, Back);
        AddListener(_avatarCloseButton, Back);
        _tabLabels = new TMP_Text[4];
        TMP_Text profileTextTemplate = _careerStatValues != null && _careerStatValues.Length > 0
            ? _careerStatValues[0] : GetComponentInChildren<TMP_Text>(true);
        _careerProfileView = new CareerProfilePageView(_profilePage, profileTextTemplate,
            RequestCareerWeaponIcon);
        _careerProfileView.Initialize();
        CacheTabLabel(_profileTabButton, 0);
        CacheTabLabel(_historyTabButton, 1);
        CacheTabLabel(_friendsTabButton, 2);
        InitializeReplayPage();
        SetPageActive(_historyCardTemplate ? _historyCardTemplate.gameObject : null, false);
        SetPageActive(_avatarOptionTemplate ? _avatarOptionTemplate.gameObject : null, false);
        SetVisible(false);
    }

    private void OnEnable()
    {
        LocalPlayerNameService.Changed += HandleNameChanged;
    }

    private void Update()
    {
        if (!_isOpen)
        {
            return;
        }
        if (!string.Equals(_activeAccountIdAtOpen, AccountDataService.ActiveAccountId,
            StringComparison.Ordinal))
        {
            CloseImmediately();
            return;
        }
        if (_pageIndex == 3 && Time.unscaledTime >= _nextReplayDownloadStatusRefresh)
        {
            RefreshReplayDownloadedStatus();
        }
        if (Time.frameCount == _openedFrame || !InputMgr.instance ||
            InputMgr.instance.BindingService != null && InputMgr.instance.BindingService.IsRebinding)
        {
            return;
        }
        if (InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings))
        {
            Back();
        }
    }

    private void OnDisable()
    {
        LocalPlayerNameService.Changed -= HandleNameChanged;
        CloseImmediately();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus && _isOpen)
        {
            RefreshReplayDownloadedStatus();
        }
    }

    private void OnDestroy()
    {
        RemoveListener(_closeButton, Back);
        RemoveListener(_profileTabButton, ShowProfile);
        RemoveListener(_historyTabButton, ShowHistory);
        RemoveListener(_friendsTabButton, ShowFriends);
        RemoveListener(_renameButton, OpenRename);
        RemoveListener(_avatarButton, OpenAvatarPicker);
        RemoveListener(_detailCloseButton, Back);
        RemoveListener(_renameCloseButton, Back);
        RemoveListener(_avatarCloseButton, Back);
        ReleaseReplayListeners();
        StopAvatarImport();
        CloseImmediately();
    }

    public bool OpenForAccount(GameObject interactor, AccountDataService account)
    {
        if (_isOpen || account == null || !_canvasGroup)
        {
            return false;
        }
        GameplayEventSystemUtility.Ensure();
        _account = account;
        _activeAccountIdAtOpen = AccountDataService.ActiveAccountId;
        _scope = new ResourceScope(ResourceMgr.instance);
        _modal = new GameplayModalSession(this, interactor);
        _modal.Acquire();
        _isOpen = true;
        _openedFrame = Time.frameCount;
        _openVersion++;
        _historyLoaded = false;
        _records = null;
        ResetReplayPage();
        SetPageActive(_historyEmptyText ? _historyEmptyText.gameObject : null, false);
        gameObject.SetActive(true);
        SetVisible(true);
        ShowProfile();
        _loadingTask = Task.WhenAll(LoadHistoryAsync(_openVersion), LoadReplayRecordsAsync(_openVersion));
        return true;
    }

    public void CloseImmediately()
    {
        if (!_isOpen)
        {
            return;
        }
        _isOpen = false;
        CloseManagedAvatarPicker();
        StopAvatarImport();
        _openVersion++;
        _detailVersion++;
        _profileVersion++;
        HideNestedPages();
        _careerProfileView?.ClearGeneratedViews();
        ClearGeneratedViews();
        ClearSprites();
        _scope?.Dispose();
        _scope = null;
        _catalogLoad = null;
        _weaponCatalogLoad = null;
        _avatarCatalog = null;
        _spriteLoads.Clear();
        _weaponLoads.Clear();
        _records = null;
        _account = null;
        _modal?.Release();
        _modal = null;
        SetVisible(false);
        Closed?.Invoke();
    }

    public void Back()
    {
        if (!_isOpen)
        {
            return;
        }
        if (_renamePopup && _renamePopup.activeSelf)
        {
            _renamePopup.SetActive(false);
            return;
        }
        if (_avatarPopup && _avatarPopup.activeSelf)
        {
            _avatarPopup.SetActive(false);
            return;
        }
        if (_showingDetail)
        {
            ShowHistory();
            return;
        }
        CloseImmediately();
    }

    public void ShowProfile()
    {
        SelectPage(0);
        RefreshProfile();
    }

    public void ShowHistory()
    {
        SelectPage(1);
    }

    public void ShowFriends()
    {
        SelectPage(2);
    }

    public void OpenRename()
    {
        if (!_isOpen || !_renamePopup || !_nameForm)
        {
            return;
        }
        SetPageActive(_avatarPopup, false);
        _renamePopup.SetActive(true);
        _nameForm.Configure(_account, HandleRenameApplied);
    }

    public void OpenAvatarPicker()
    {
        if (!_isOpen || !_avatarPopup)
        {
            return;
        }
        SetPageActive(_renamePopup, false);
        _avatarPopup.SetActive(true);
        _ = BuildAvatarOptionsAsync(_openVersion);
    }

    public void ShowMatchDetail(MatchHistoryRecord record)
    {
        if (!_isOpen || record == null || !_detailPage)
        {
            return;
        }
        HideNestedPages();
        _showingDetail = true;
        SetPageActive(_profilePage, false);
        SetPageActive(_historyPage, false);
        SetPageActive(_friendsPage, false);
        SetPageActive(_replaysPage, false);
        _detailPage.SetActive(true);
        int detailVersion = ++_detailVersion;
        SetText(_detailOutcomeText, MatchHistoryCardUI.GetOutcomeText(record.Outcome));
        if (_detailOutcomeText)
        {
            _detailOutcomeText.color = MatchHistoryCardUI.GetOutcomeColor(record.Outcome);
        }
        SetText(_detailFriendlyScoreText, MatchHistoryCardUI.FormatScore(record, true));
        SetText(_detailHostileScoreText, MatchHistoryCardUI.FormatScore(record, false));
        SetText(_detailModeText, record.ModeName);
        SetText(_detailMapNameText, record.MapName);
        SetText(_detailDateText, MatchHistoryCardUI.FormatDate(record.FinishedAtUtc));
        SetSprite(_detailMapImage, null);
        _ = LoadDetailMapAsync(record, _openVersion, detailVersion);
        _sortedPlayers.Clear();
        for (int i = 0; i < record.Players.Count; i++)
        {
            if (record.Players[i] != null)
            {
                _sortedPlayers.Add(record.Players[i]);
            }
        }
        _sortedPlayers.Sort((first, second) =>
            CompareHistoryPlayers(first, second, record.IsSolo));
        int rowCount = _detailRows == null ? 0 : _detailRows.Length;
        for (int i = 0; i < rowCount; i++)
        {
            ScoreboardPlayerRowUI row = _detailRows[i];
            if (!row)
            {
                continue;
            }
            if (i >= _sortedPlayers.Count)
            {
                row.Clear();
                continue;
            }
            MatchHistoryPlayerRecord player = _sortedPlayers[i];
            string displayName = player.PlayerName +
                (player.IsAI ? "  <color=#E6C85B>AI</color>" : string.Empty);
            row.Bind(i + 1, displayName, player.Kills, player.Deaths, player.Assists, player.Score,
                player.Team == record.LocalTeam, player.Slot == record.LocalSlot, true, false, false);
            row.SetIdentityVisuals(null, null, false);
            _ = LoadDetailIdentityAsync(row, player,
                record.ShowsPrimaryWeaponSilhouette, _openVersion, detailVersion);
        }
    }

    private void SelectPage(int index)
    {
        _pageIndex = index;
        HideNestedPages();
        SetPageActive(_profilePage, index == 0);
        SetPageActive(_historyPage, index == 1);
        SetPageActive(_friendsPage, index == 2);
        SetPageActive(_replaysPage, index == 3);
        RefreshTab(_profileTabButton, 0);
        RefreshTab(_historyTabButton, 1);
        RefreshTab(_friendsTabButton, 2);
        RefreshTab(_replaysTabButton, 3);
    }

    private void HideNestedPages()
    {
        _showingDetail = false;
        _detailVersion++;
        SetPageActive(_detailPage, false);
        SetPageActive(_renamePopup, false);
        SetPageActive(_avatarPopup, false);
    }

    private void RefreshProfile()
    {
        if (!_isOpen || _account == null)
        {
            return;
        }
        SetText(_profileNameText, string.IsNullOrWhiteSpace(_account.Nickname) ? "玩家" : _account.Nickname);
        SetText(_accountIdText, string.Empty);
        int profileVersion = ++_profileVersion;
        RefreshCareerStatistics(profileVersion);
        _ = LoadProfileAvatarAsync(_openVersion, profileVersion);
    }

    private void RefreshCareerStatistics(int profileVersion)
    {
        AccountCareerProfileSnapshot snapshot = _account.CreateCareerProfileSnapshot();
        AccountCareerStatistics statistics = snapshot.CareerStatistics;
        bool detailed = statistics.HasDetailedStatistics;
        string[] values =
        {
            statistics.TotalMatches.ToString(), statistics.WinRate.ToString("0.0%"),
            detailed ? statistics.HighlightCount.ToString() : "—", statistics.KillDeathRatio.ToString("0.00"),
            statistics.Kills.ToString("N0"), statistics.Deaths.ToString("N0"),
            statistics.Assists.ToString("N0"), statistics.KillDeathAssistRatio.ToString("0.00"),
            detailed ? statistics.HeadshotKills.ToString("N0") : "—",
            detailed ? statistics.HeadshotRate.ToString("0.0%") : "—",
            detailed ? statistics.BestKillStreak.ToString() : "—", statistics.LongestWinStreak.ToString(),
            statistics.BestMatchKills.ToString(), statistics.AverageKills.ToString("0.0"),
            statistics.BestMatchScore.ToString("N0"), statistics.TotalScore.ToString("N0")
        };
        for (int i = 0; i < (_careerStatValues == null ? 0 : _careerStatValues.Length); i++)
        {
            SetText(_careerStatValues[i], i < values.Length ? values[i] : string.Empty);
        }
        SetText(_careerStatusText, string.Empty);
        _careerProfileView?.Render(snapshot, snapshot.WeaponProficiencies);
        _ = LoadCatalogWeaponProficienciesAsync(snapshot, _openVersion, profileVersion);
    }

    private async Task LoadCatalogWeaponProficienciesAsync(
        AccountCareerProfileSnapshot snapshot, int version, int profileVersion)
    {
        try
        {
            if (_weaponCatalogLoad == null)
                _weaponCatalogLoad = _scope.LoadAsync<WeaponCatalogSO>("weapon.catalog");
            WeaponCatalogSO catalog = await _weaponCatalogLoad;
            if (!IsCurrent(version) || profileVersion != _profileVersion || !catalog) return;

            IReadOnlyList<string> resourceIds = catalog.WeaponResourceIds;
            List<Task<WeaponDefinitionSO>> weaponTasks = new List<Task<WeaponDefinitionSO>>(resourceIds.Count);
            for (int i = 0; i < resourceIds.Count; i++)
            {
                string resourceId = resourceIds[i];
                if (!_weaponLoads.TryGetValue(resourceId, out Task<WeaponDefinitionSO> task))
                {
                    task = _scope.LoadAsync<WeaponDefinitionSO>(resourceId);
                    _weaponLoads.Add(resourceId, task);
                }
                weaponTasks.Add(task);
            }
            await Task.WhenAll(weaponTasks);
            if (!IsCurrent(version) || profileVersion != _profileVersion) return;

            List<AccountWeaponProficiency> allWeapons = new List<AccountWeaponProficiency>();
            for (int i = 0; i < weaponTasks.Count; i++)
            {
                WeaponDefinitionSO definition = weaponTasks[i].Result;
                if (!definition || AccountWeaponProficiencyData.IsExcludedWeapon(
                    definition.Basic.WeaponId)) continue;
                AccountWeaponProficiency saved = FindWeaponProficiency(
                    snapshot.WeaponProficiencies, definition.Basic.WeaponId);
                allWeapons.Add(saved == null
                    ? CreateDefaultWeaponProficiency(definition)
                    : CopyWeaponProficiency(saved, definition));
            }
            IReadOnlyList<string> throwableIds = catalog.ThrowableResourceIds;
            List<Task<ThrowableWeaponDefinitionSO>> throwableTasks =
                new List<Task<ThrowableWeaponDefinitionSO>>(throwableIds.Count);
            for (int i = 0; i < throwableIds.Count; i++)
                throwableTasks.Add(_scope.LoadAsync<ThrowableWeaponDefinitionSO>(throwableIds[i]));
            await Task.WhenAll(throwableTasks);
            for (int i = 0; i < throwableTasks.Count; i++)
            {
                ThrowableWeaponDefinitionSO definition = throwableTasks[i].Result;
                if (!definition || AccountWeaponProficiencyData.IsExcludedWeapon(
                    definition.Basic.WeaponId)) continue;
                AccountWeaponProficiency saved = FindWeaponProficiency(
                    snapshot.WeaponProficiencies, definition.Basic.WeaponId);
                allWeapons.Add(saved == null
                    ? CreateDefaultWeaponProficiency(definition)
                    : CopyWeaponProficiency(saved, definition));
            }
            if (snapshot.WeaponProficiencies != null)
            {
                for (int i = 0; i < snapshot.WeaponProficiencies.Count; i++)
                {
                    AccountWeaponProficiency saved = snapshot.WeaponProficiencies[i];
                    if (saved != null && !AccountWeaponProficiencyData.IsExcludedWeapon(saved.WeaponId) &&
                        FindWeaponProficiency(allWeapons, saved.WeaponId) == null)
                        allWeapons.Add(CopyWeaponProficiency(saved, null));
                }
            }
            _careerProfileView?.Render(snapshot, allWeapons);
        }
        catch (Exception exception)
        {
            ReportImageFailure(version, exception);
        }
    }

    private static AccountWeaponProficiency FindWeaponProficiency(
        IReadOnlyList<AccountWeaponProficiency> weapons, string weaponId)
    {
        if (weapons == null || string.IsNullOrWhiteSpace(weaponId)) return null;
        for (int i = 0; i < weapons.Count; i++)
            if (weapons[i] != null && string.Equals(weapons[i].WeaponId, weaponId,
                StringComparison.Ordinal)) return weapons[i];
        return null;
    }

    private static AccountWeaponProficiency CreateDefaultWeaponProficiency(
        WeaponDataSO definition)
    {
        return new AccountWeaponProficiency
        {
            WeaponId = definition.Basic.WeaponId,
            WeaponName = definition.Basic.WeaponName,
            SilhouetteResourceId = definition.Basic.SilhouetteResourceId,
            Category = definition.Basic.Category
        };
    }

    private static AccountWeaponProficiency CopyWeaponProficiency(
        AccountWeaponProficiency source, WeaponDataSO definition)
    {
        return new AccountWeaponProficiency
        {
            WeaponId = source.WeaponId,
            WeaponName = definition ? definition.Basic.WeaponName : source.WeaponName,
            SilhouetteResourceId = definition
                ? definition.Basic.SilhouetteResourceId : source.SilhouetteResourceId,
            Category = definition ? definition.Basic.Category : source.Category,
            Experience = source.Experience,
            Kills = source.Kills,
            Score = source.Score,
            StreakKills = source.StreakKills,
            ThrowableEffectApplications = source.ThrowableEffectApplications,
            KillReasons = CopyReasonCounts(source.KillReasons)
        };
    }

    private static List<WeaponKillReasonCount> CopyReasonCounts(
        List<WeaponKillReasonCount> source)
    {
        List<WeaponKillReasonCount> result = new List<WeaponKillReasonCount>();
        if (source == null) return result;
        for (int i = 0; i < source.Count; i++)
            if (source[i] != null)
                result.Add(new WeaponKillReasonCount
                {
                    Reason = source[i].Reason,
                    Count = source[i].Count
                });
        return result;
    }

    private void RequestCareerWeaponIcon(Image image, string resourceId)
    {
        if (image && !string.IsNullOrWhiteSpace(resourceId))
            _ = LoadCareerWeaponIconAsync(image, resourceId, _openVersion, _profileVersion);
    }

    private async Task LoadCareerWeaponIconAsync(Image image, string resourceId,
        int version, int profileVersion)
    {
        try
        {
            Sprite sprite = await LoadSpriteAsync(resourceId);
            if (IsCurrent(version) && profileVersion == _profileVersion && image)
                image.sprite = sprite;
        }
        catch (Exception exception)
        {
            ReportImageFailure(version, exception);
        }
    }

    private async Task LoadHistoryAsync(int version)
    {
        try
        {
            IReadOnlyList<MatchHistoryRecord> records =
                await MatchHistoryService.GetLocalRecordsAsync(_account.AccountId);
            if (!IsCurrent(version))
            {
                return;
            }
            _records = records;
            _historyLoaded = true;
            SetPageActive(_historyEmptyText ? _historyEmptyText.gameObject : null,
                records == null || records.Count == 0);
            if (_historyContent && _historyCardTemplate)
            {
                for (int i = 0; records != null && i < records.Count; i++)
                {
                    MatchHistoryCardUI card = Instantiate(_historyCardTemplate, _historyContent);
                    card.Bind(records[i], ShowMatchDetail);
                    card.gameObject.SetActive(true);
                    _historyCards.Add(card);
                    _ = LoadCardMapAsync(card, records[i], version);
                }
            }
            RefreshProfile();
        }
        catch (Exception exception)
        {
            if (IsCurrent(version))
            {
                SetPageActive(_historyEmptyText ? _historyEmptyText.gameObject : null, false);
                Debug.LogWarning("我的战绩读取失败：" + exception.Message, this);
            }
        }
    }

    private Task<PlayerAvatarCatalogSO> LoadCatalogAsync()
    {
        if (_avatarCatalog)
        {
            return Task.FromResult(_avatarCatalog);
        }
        if (_scope == null || _scope.IsDisposed)
        {
            return Task.FromResult<PlayerAvatarCatalogSO>(null);
        }
        if (_catalogLoad == null)
        {
            _catalogLoad = _scope.LoadAsync<PlayerAvatarCatalogSO>(AvatarCatalogResourceId);
        }
        return _catalogLoad;
    }

    private Task<Sprite> LoadSpriteAsync(string resourceId)
    {
        if (string.IsNullOrWhiteSpace(resourceId) || _scope == null || _scope.IsDisposed)
        {
            return Task.FromResult<Sprite>(null);
        }
        if (!_spriteLoads.TryGetValue(resourceId, out Task<Sprite> task))
        {
            task = _scope.LoadAsync<Sprite>(resourceId);
            _spriteLoads.Add(resourceId, task);
        }
        return task;
    }

    private async Task LoadProfileAvatarAsync(int version, int profileVersion)
    {
        try
        {
            PlayerAvatarCatalogSO catalog = await LoadCatalogAsync();
            if (!IsCurrent(version) || profileVersion != _profileVersion || !catalog)
            {
                return;
            }
            _avatarCatalog = catalog;
            Sprite sprite = string.Equals(_account.AvatarId, ImportedAvatarId, StringComparison.Ordinal)
                ? LoadImportedAvatarSprite()
                : null;
            if (!sprite)
            {
                sprite = await LoadSpriteAsync(catalog.FindResourceId(
                    _account.AvatarId, _account.LastModelId, false));
            }
            if (IsCurrent(version) && profileVersion == _profileVersion)
            {
                SetSprite(_profileAvatar, sprite);
            }
        }
        catch (Exception exception)
        {
            ReportImageFailure(version, exception);
        }
    }

    private async Task BuildAvatarOptionsAsync(int version)
    {
        try
        {
            PlayerAvatarCatalogSO catalog = await LoadCatalogAsync();
            if (!IsCurrent(version) || !catalog || !_avatarContent || !_avatarOptionTemplate)
            {
                return;
            }
            _avatarCatalog = catalog;
            if (_avatarOptions.Count == 0)
            {
                AddAvatarOption(string.Empty, "跟随当前角色",
                    catalog.FindResourceId(string.Empty, _account.LastModelId, false), version);
                for (int i = 0; i < catalog.Entries.Count; i++)
                {
                    PlayerAvatarEntry entry = catalog.Entries[i];
                    if (entry != null && !string.IsNullOrWhiteSpace(entry.AvatarId))
                    {
                        AddAvatarOption(entry.AvatarId, entry.DisplayName, entry.SpriteResourceId, version);
                    }
                }
                AddAvatarOption(ImportedAvatarId, "从本地导入", string.Empty, version);
            }
            RefreshAvatarSelection();
            SetText(_avatarStatusText, string.Empty);
        }
        catch (Exception exception)
        {
            if (IsCurrent(version))
            {
                Debug.LogWarning("头像目录读取失败：" + exception.Message, this);
            }
        }
    }

    private void AddAvatarOption(string id, string displayName, string spriteId, int version)
    {
        PlayerAvatarOptionUI option = Instantiate(_avatarOptionTemplate, _avatarContent);
        option.Bind(id, displayName, string.Equals(id, _account.AvatarId, StringComparison.Ordinal),
            SelectAvatar, PlayerAvatarLocalImage.IsImportedAvatar(id) ? ImportAvatar : null);
        option.gameObject.SetActive(true);
        _avatarOptions.Add(option);
        if (string.Equals(id, ImportedAvatarId, StringComparison.Ordinal))
        {
            option.SetPortrait(LoadImportedAvatarSprite());
        }
        else
        {
            _ = LoadAvatarOptionAsync(option, spriteId, version);
        }
    }

    private async Task LoadAvatarOptionAsync(PlayerAvatarOptionUI option, string spriteId, int version)
    {
        try
        {
            Sprite sprite = await LoadSpriteAsync(spriteId);
            if (IsCurrent(version) && option)
            {
                option.SetPortrait(sprite);
            }
        }
        catch (Exception exception)
        {
            ReportImageFailure(version, exception);
        }
    }

    private void SelectAvatar(string id)
    {
        if (!_isOpen || _account == null || !_avatarCatalog ||
            (PlayerAvatarLocalImage.IsImportedAvatar(id)
                ? !LoadImportedAvatarSprite()
                : !string.IsNullOrEmpty(id) && _avatarCatalog.Find(id) == null))
        {
            return;
        }
        if (!_account.SetAvatarId(id))
        {
            SetText(_avatarStatusText, string.Empty);
            return;
        }
        RefreshAvatarSelection();
        RefreshProfile();
        SetText(_avatarStatusText, string.Empty);
        NetworkAppearanceSync.NotifyProfileChanged();
    }

    private void ImportAvatar()
    {
        if (!_isOpen || _account == null || _avatarImportPending)
        {
            return;
        }
#if UNITY_ANDROID && !UNITY_EDITOR
        _avatarImportPending = true;
        Coroutine routine = StartCoroutine(ImportAvatarFromAndroidPicker());
        _avatarImportRoutine = _avatarImportPending ? routine : null;
#elif UNITY_EDITOR
        string sourcePath = UnityEditor.EditorUtility.OpenFilePanel("选择头像", string.Empty, "png,jpg,jpeg");
        if (!string.IsNullOrWhiteSpace(sourcePath))
        {
            ApplyImportedAvatar(sourcePath);
        }
#else
        OpenManagedAvatarPicker();
#endif
    }

    private void ApplyImportedAvatar(string sourcePath)
    {
        if (_account == null || string.IsNullOrWhiteSpace(sourcePath))
        {
            return;
        }
        try
        {
            FileInfo sourceInfo = new FileInfo(sourcePath);
            if (!sourceInfo.Exists || sourceInfo.Length <= 0 || sourceInfo.Length > MaximumAvatarFileSize)
            {
                return;
            }
            byte[] sourceData = File.ReadAllBytes(sourcePath);
            byte[] pngData;
            Texture2D decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(decoded, sourceData, false) ||
                    decoded.width <= 0 || decoded.height <= 0)
                {
                    Debug.LogWarning("头像导入失败：无法解析所选图片。", this);
                    return;
                }
                Texture2D output = decoded;
                Texture2D resized = null;
                int width = decoded.width;
                int height = decoded.height;
                if (width > ImportedAvatarMaxDimension || height > ImportedAvatarMaxDimension)
                {
                    float scale = Mathf.Min((float)ImportedAvatarMaxDimension / width,
                        (float)ImportedAvatarMaxDimension / height);
                    int targetWidth = Mathf.Max(1, Mathf.RoundToInt(width * scale));
                    int targetHeight = Mathf.Max(1, Mathf.RoundToInt(height * scale));
                    RenderTexture target = RenderTexture.GetTemporary(targetWidth, targetHeight, 0,
                        RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    RenderTexture previous = RenderTexture.active;
                    try
                    {
                        Graphics.Blit(decoded, target);
                        RenderTexture.active = target;
                        resized = new Texture2D(targetWidth, targetHeight, TextureFormat.RGBA32, false);
                        resized.ReadPixels(new Rect(0, 0, targetWidth, targetHeight), 0, 0);
                        resized.Apply(false, false);
                    }
                    finally
                    {
                        RenderTexture.active = previous;
                        RenderTexture.ReleaseTemporary(target);
                    }
                    output = resized;
                }
                pngData = ImageConversion.EncodeToPNG(output);
                if (resized)
                {
                    Destroy(resized);
                }
                if (pngData == null || pngData.Length == 0)
                {
                    return;
                }
            }
            finally
            {
                Destroy(decoded);
            }
            string destinationPath = PlayerAvatarLocalImage.GetImportedAvatarPath(_account.AccountId);
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath));
            string temporaryPath = destinationPath + ".tmp";
            File.WriteAllBytes(temporaryPath, pngData);
            if (File.Exists(destinationPath))
            {
                File.Replace(temporaryPath, destinationPath, null);
            }
            else
            {
                File.Move(temporaryPath, destinationPath);
            }
            if (!_account.SetAvatarId(ImportedAvatarId))
            {
                return;
            }
            Sprite importedSprite = PlayerAvatarLocalImage.ReloadImportedAvatar(_account.AccountId);
            for (int i = 0; i < _avatarOptions.Count; i++)
            {
                if (_avatarOptions[i] && _avatarOptions[i].Matches(ImportedAvatarId))
                {
                    _avatarOptions[i].SetPortrait(importedSprite);
                }
            }
            RefreshAvatarSelection();
            SetSprite(_profileAvatar, importedSprite);
            NetworkAppearanceSync.NotifyProfileChanged();
        }
        catch (Exception exception)
        {
            Debug.LogWarning("头像导入失败：" + exception.Message, this);
        }
    }

    private void StopAvatarImport()
    {
        if (_avatarImportRoutine != null)
        {
            StopCoroutine(_avatarImportRoutine);
            _avatarImportRoutine = null;
        }
        if (_avatarImportPending)
        {
            _avatarImportPending = false;
#if UNITY_ANDROID && !UNITY_EDITOR
            CancelAndroidAvatarPickerWait();
#endif
        }
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private const string AndroidAvatarPickerClass = "com.gundemo.avatarpicker.AvatarPicker";
    private const string AndroidAvatarPickerPending = "__gundemo_avatar_picker_pending__";
    private static AndroidJavaClass _androidAvatarPicker;

    private static AndroidJavaClass GetAndroidAvatarPicker()
    {
        if (_androidAvatarPicker == null)
        {
            _androidAvatarPicker = new AndroidJavaClass(AndroidAvatarPickerClass);
        }
        return _androidAvatarPicker;
    }

    private bool TryOpenAndroidAvatarPicker()
    {
        try
        {
            using (AndroidJavaClass player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            {
                return activity != null && GetAndroidAvatarPicker().CallStatic<bool>("open", activity);
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("无法打开图片选择器：" + exception.Message, this);
            return false;
        }
    }

    private static string TryPollAndroidAvatarPicker()
    {
        try
        {
            return GetAndroidAvatarPicker().CallStatic<string>("poll");
        }
        catch (Exception exception)
        {
            Debug.LogWarning("头像导入失败：" + exception.Message);
            return string.Empty;
        }
    }

    private static string TryTakeAndroidAvatarPickerError()
    {
        try
        {
            return GetAndroidAvatarPicker().CallStatic<string>("lastError");
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static void CancelAndroidAvatarPickerWait()
    {
        try
        {
            GetAndroidAvatarPicker().CallStatic("cancelWait");
        }
        catch (Exception)
        {
        }
    }

    private static void DeleteTemporaryAvatarFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception)
        {
        }
    }

    private bool CanContinueAvatarImport(int version, string accountId)
    {
        return _isOpen && version == _openVersion && _account != null &&
            string.Equals(_account.AccountId, accountId, StringComparison.Ordinal);
    }

    private void FinishAvatarImport()
    {
        _avatarImportRoutine = null;
        _avatarImportPending = false;
    }

    private IEnumerator ImportAvatarFromAndroidPicker()
    {
        string accountId = _account.AccountId;
        int version = _openVersion;
        if (!TryOpenAndroidAvatarPicker())
        {
            FinishAvatarImport();
            yield break;
        }
        while (true)
        {
            if (!CanContinueAvatarImport(version, accountId))
            {
                CancelAndroidAvatarPickerWait();
                break;
            }
            string sourcePath = TryPollAndroidAvatarPicker();
            if (string.Equals(sourcePath, AndroidAvatarPickerPending, StringComparison.Ordinal))
            {
                yield return null;
                continue;
            }
            if (sourcePath.Length == 0)
            {
                string error = TryTakeAndroidAvatarPickerError();
                if (!string.IsNullOrEmpty(error))
                {
                    Debug.LogWarning("头像导入失败：" + error, this);
                }
                break;
            }
            try
            {
                ApplyImportedAvatar(sourcePath);
            }
            finally
            {
                DeleteTemporaryAvatarFile(sourcePath);
            }
            break;
        }
        FinishAvatarImport();
    }
#endif

    private static bool TryGetAvatarDimensions(byte[] data, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (data == null) return false;

        if (data.Length >= 24 && data[0] == 137 && data[1] == 80 && data[2] == 78 && data[3] == 71 &&
            data[4] == 13 && data[5] == 10 && data[6] == 26 && data[7] == 10 &&
            ReadBigEndianUInt32(data, 8) == 13 && data[12] == 73 && data[13] == 72 &&
            data[14] == 68 && data[15] == 82)
        {
            return TrySetAvatarDimensions(ReadBigEndianUInt32(data, 16),
                ReadBigEndianUInt32(data, 20), out width, out height);
        }

        if (data.Length < 4 || data[0] != 255 || data[1] != 216) return false;
        int offset = 2;
        while (offset < data.Length)
        {
            if (data[offset++] != 255) continue;
            while (offset < data.Length && data[offset] == 255) offset++;
            if (offset >= data.Length) return false;
            int marker = data[offset++];
            if (marker == 0 || marker == 1 || marker == 216 || marker == 217 ||
                marker >= 208 && marker <= 215)
                continue;
            if (offset + 2 > data.Length) return false;
            int segmentLength = data[offset] << 8 | data[offset + 1];
            if (segmentLength < 2 || offset + segmentLength > data.Length) return false;
            if (IsJpegStartOfFrame(marker))
            {
                if (segmentLength < 7) return false;
                uint parsedHeight = (uint)(data[offset + 3] << 8 | data[offset + 4]);
                uint parsedWidth = (uint)(data[offset + 5] << 8 | data[offset + 6]);
                return TrySetAvatarDimensions(parsedWidth, parsedHeight, out width, out height);
            }
            offset += segmentLength;
        }
        return false;
    }

    private static bool IsJpegStartOfFrame(int marker)
    {
        return marker == 192 || marker == 193 || marker == 194 || marker == 195 ||
            marker == 197 || marker == 198 || marker == 199 || marker == 201 ||
            marker == 202 || marker == 203 || marker == 205 || marker == 206 || marker == 207;
    }

    private static bool TrySetAvatarDimensions(uint parsedWidth, uint parsedHeight, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (parsedWidth == 0 || parsedHeight == 0 || parsedWidth > int.MaxValue || parsedHeight > int.MaxValue)
            return false;
        width = (int)parsedWidth;
        height = (int)parsedHeight;
        return true;
    }

    private static uint ReadBigEndianUInt32(byte[] data, int offset)
    {
        return (uint)data[offset] << 24 | (uint)data[offset + 1] << 16 |
            (uint)data[offset + 2] << 8 | data[offset + 3];
    }

    private static bool IsAvatarImageSizeAllowed(int width, int height)
    {
        return width > 0 && height > 0 && width <= MaximumAvatarDimension &&
            height <= MaximumAvatarDimension && (long)width * height <= MaximumAvatarPixels;
    }

    private Sprite LoadImportedAvatarSprite()
    {
        return _account == null
            ? null : PlayerAvatarLocalImage.LoadImportedAvatar(_account.AccountId);
    }

    private void OpenManagedAvatarPicker()
    {
        if (_avatarPickerRoot)
        {
            Destroy(_avatarPickerRoot);
        }
        GameObject root = new GameObject("本地头像选择界面",
            typeof(RectTransform), typeof(Image));
        root.transform.SetParent(transform, false);
        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;
        Image background = root.GetComponent<Image>();
        background.color = new Color32(12, 14, 20, 235);
        _avatarPickerRoot = root;

        TMP_Text title = CreatePickerText(root.transform, "标题", "选择本地头像图片",
            30f, new Vector2(0.5f, 1f), new Vector2(0f, -48f), new Vector2(700f, 48f));
        title.alignment = TextAlignmentOptions.Center;

        TMP_InputField pathInput = CreatePickerInput(root.transform,
            new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(760f, 52f));
        _avatarPathInput = pathInput;

        Button confirm = CreatePickerButton(root.transform, "确认导入",
            new Vector2(0.5f, 1f), new Vector2(-110f, -178f), new Vector2(210f, 50f));
        confirm.onClick.AddListener(HandleAvatarPickerConfirm);

        Button cancel = CreatePickerButton(root.transform, "取消",
            new Vector2(0.5f, 1f), new Vector2(110f, -178f), new Vector2(210f, 50f));
        cancel.onClick.AddListener(CloseManagedAvatarPicker);

        _avatarPickerHint = CreatePickerText(root.transform, "提示", string.Empty,
            20f, new Vector2(0.5f, 1f), new Vector2(0f, -226f), new Vector2(800f, 40f));
        _avatarPickerHint.alignment = TextAlignmentOptions.Center;

        GameObject listObject = new GameObject("头像文件列表", typeof(RectTransform), typeof(Image));
        listObject.transform.SetParent(root.transform, false);
        RectTransform listRect = listObject.GetComponent<RectTransform>();
        listRect.anchorMin = new Vector2(0.5f, 0f);
        listRect.anchorMax = new Vector2(0.5f, 0f);
        listRect.pivot = new Vector2(0.5f, 0f);
        listRect.anchoredPosition = new Vector2(0f, 40f);
        listRect.sizeDelta = new Vector2(800f, 420f);
        listObject.GetComponent<Image>().color = new Color32(28, 32, 42, 240);
        ScrollRect scroll = listObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        GameObject content = new GameObject("内容", typeof(RectTransform), typeof(VerticalLayoutGroup));
        content.transform.SetParent(listObject.transform, false);
        RectTransform contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.offsetMin = new Vector2(0f, 0f);
        contentRect.offsetMax = new Vector2(0f, 0f);
        VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();
        layout.childControlHeight = true;
        layout.childForceExpandHeight = false;
        layout.spacing = 4f;
        layout.padding = new RectOffset(8, 8, 8, 8);
        scroll.content = contentRect;
        _avatarListContent = contentRect;

        List<string> candidates = new List<string>();
        CollectAvatarCandidates(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), candidates);
        CollectAvatarCandidates(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), candidates);
        CollectAvatarCandidates(Application.persistentDataPath, candidates);
        if (candidates.Count == 0 && _avatarPickerHint)
        {
            _avatarPickerHint.text = "未找到常用目录中的图片，可直接粘贴图片完整路径后确认";
        }
        for (int i = 0; i < candidates.Count; i++)
        {
            string path = candidates[i];
            Button row = CreatePickerButton(contentRect, Path.GetFileName(path),
                new Vector2(0.5f, 1f), Vector2.zero, new Vector2(760f, 44f));
            AvatarCandidateButton candidate = row.gameObject.AddComponent<AvatarCandidateButton>();
            candidate.Path = path;
            candidate.Selected = SetManagedAvatarPath;
            row.onClick.AddListener(candidate.HandleClick);
        }
    }

    private void SetManagedAvatarPath(string path)
    {
        if (_avatarPathInput) _avatarPathInput.text = path;
    }

    private void HandleAvatarPickerConfirm()
    {
        string path = _avatarPathInput ? _avatarPathInput.text.Trim() : string.Empty;
        if (string.IsNullOrWhiteSpace(path))
        {
            if (_avatarPickerHint) _avatarPickerHint.text = "请输入或选择图片路径";
            return;
        }
        if (!File.Exists(path))
        {
            if (_avatarPickerHint) _avatarPickerHint.text = "文件不存在，请检查路径";
            return;
        }
        CloseManagedAvatarPicker();
        ApplyImportedAvatar(path);
    }

    private void CloseManagedAvatarPicker()
    {
        if (_avatarPickerRoot)
        {
            Destroy(_avatarPickerRoot);
            _avatarPickerRoot = null;
        }
        _avatarPathInput = null;
        _avatarPickerHint = null;
        _avatarListContent = null;
    }

    private static void CollectAvatarCandidates(string directory, List<string> result)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return;
        }
        try
        {
            string[] files = Directory.GetFiles(directory);
            for (int i = 0; i < files.Length && result.Count < 60; i++)
            {
                string extension = Path.GetExtension(files[i]);
                if (string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(files[i]);
                }
            }
        }
        catch (Exception)
        {
        }
    }

    private static TMP_Text CreatePickerText(Transform parent, string name, string text,
        float fontSize, Vector2 anchor, Vector2 position, Vector2 size)
    {
        GameObject item = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        item.transform.SetParent(parent, false);
        RectTransform rect = item.GetComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        TMP_Text label = item.GetComponent<TextMeshProUGUI>();
        label.text = text;
        if (TMP_Settings.defaultFontAsset)
        {
            label.font = TMP_Settings.defaultFontAsset;
        }
        label.fontSize = fontSize;
        label.color = Color.white;
        label.raycastTarget = false;
        return label;
    }

    private static TMP_InputField CreatePickerInput(Transform parent, Vector2 anchor,
        Vector2 position, Vector2 size)
    {
        GameObject item = new GameObject("图片路径", typeof(RectTransform), typeof(Image),
            typeof(TMP_InputField));
        item.transform.SetParent(parent, false);
        RectTransform rect = item.GetComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        item.GetComponent<Image>().color = new Color32(36, 40, 50, 255);
        TMP_InputField input = item.GetComponent<TMP_InputField>();
        input.textComponent = CreatePickerText(item.transform, "文本", string.Empty,
            20f, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(720f, 44f));
        input.textComponent.alignment = TextAlignmentOptions.Left;
        input.textComponent.rectTransform.offsetMin = new Vector2(14f, 0f);
        input.textComponent.rectTransform.offsetMax = new Vector2(-14f, 0f);
        return input;
    }

    private static Button CreatePickerButton(Transform parent, string label,
        Vector2 anchor, Vector2 position, Vector2 size)
    {
        GameObject item = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
        item.transform.SetParent(parent, false);
        RectTransform rect = item.GetComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        item.GetComponent<Image>().color = new Color32(62, 68, 82, 255);
        TMP_Text text = CreatePickerText(item.transform, "文字", label,
            22f, new Vector2(0.5f, 0.5f), Vector2.zero, size);
        text.alignment = TextAlignmentOptions.Center;
        return item.GetComponent<Button>();
    }

    private void RefreshAvatarSelection()
    {
        for (int i = 0; i < _avatarOptions.Count; i++)
        {
            if (_avatarOptions[i])
            {
                _avatarOptions[i].SetSelected(_avatarOptions[i].Matches(_account.AvatarId));
            }
        }
    }

    private async Task LoadCardMapAsync(MatchHistoryCardUI card, MatchHistoryRecord record, int version)
    {
        try
        {
            Sprite sprite = await LoadSpriteAsync(FindMapPreviewId(record));
            if (IsCurrent(version) && card)
            {
                card.SetMapSprite(sprite);
            }
        }
        catch (Exception exception)
        {
            ReportImageFailure(version, exception);
        }
    }

    private async Task LoadDetailMapAsync(MatchHistoryRecord record, int version, int detailVersion)
    {
        try
        {
            Sprite sprite = await LoadSpriteAsync(FindMapPreviewId(record));
            if (IsCurrent(version) && detailVersion == _detailVersion)
            {
                SetSprite(_detailMapImage, sprite);
            }
        }
        catch (Exception exception)
        {
            ReportImageFailure(version, exception);
        }
    }

    private async Task LoadDetailIdentityAsync(ScoreboardPlayerRowUI row, MatchHistoryPlayerRecord player,
        bool showWeapon, int version, int detailVersion)
    {
        try
        {
            PlayerAvatarCatalogSO catalog = await LoadCatalogAsync();
            if (!IsCurrent(version) || detailVersion != _detailVersion || !catalog)
            {
                return;
            }
            Sprite portrait = await LoadSpriteAsync(
                catalog.FindCharacterResourceId(player.ModelId));
            Sprite weapon = null;
            string weaponId = player.SelectedPrimaryWeaponResourceId;
            if (showWeapon && !string.IsNullOrWhiteSpace(weaponId) && IsCurrent(version))
            {
                if (!_weaponLoads.TryGetValue(weaponId, out Task<WeaponDefinitionSO> weaponTask))
                {
                    weaponTask = _scope.LoadAsync<WeaponDefinitionSO>(weaponId);
                    _weaponLoads.Add(weaponId, weaponTask);
                }
                WeaponDefinitionSO definition = await weaponTask;
                if (definition && IsCurrent(version))
                {
                    weapon = await LoadSpriteAsync(definition.Basic.SilhouetteResourceId);
                }
            }
            if (IsCurrent(version) && detailVersion == _detailVersion && row)
            {
                row.SetIdentityVisuals(portrait, showWeapon ? weapon : null, showWeapon);
            }
        }
        catch (Exception exception)
        {
            ReportImageFailure(version, exception);
        }
    }

    private string FindMapPreviewId(MatchHistoryRecord record)
    {
        if (!string.IsNullOrWhiteSpace(record.MapPreviewResourceId))
        {
            return record.MapPreviewResourceId;
        }
        if (_mapCatalog)
        {
            for (int i = 0; i < _mapCatalog.Maps.Count; i++)
            {
                MapDefinitionSO map = _mapCatalog.Maps[i];
                if (map && string.Equals(map.MapId, record.MapId, StringComparison.Ordinal))
                {
                    return map.PreviewResourceId;
                }
            }
        }
        return string.Empty;
    }

    private void ReportImageFailure(int version, Exception exception)
    {
        if (IsCurrent(version))
        {
            Debug.LogWarning("我的界面图片读取失败：" + exception.Message, this);
        }
    }

    private void ClearGeneratedViews()
    {
        for (int i = 0; i < _historyCards.Count; i++)
        {
            if (_historyCards[i])
            {
                _historyCards[i].gameObject.SetActive(false);
                Destroy(_historyCards[i].gameObject);
            }
        }
        for (int i = 0; i < _avatarOptions.Count; i++)
        {
            if (_avatarOptions[i])
            {
                _avatarOptions[i].gameObject.SetActive(false);
                Destroy(_avatarOptions[i].gameObject);
            }
        }
        _historyCards.Clear();
        _avatarOptions.Clear();
        ClearReplayViews();
    }

    private void ClearSprites()
    {
        SetSprite(_profileAvatar, null);
        SetSprite(_detailMapImage, null);
        for (int i = 0; i < (_detailRows == null ? 0 : _detailRows.Length); i++)
        {
            if (_detailRows[i])
            {
                _detailRows[i].SetIdentityVisuals(null, null, false);
            }
        }
    }

    private void HandleRenameApplied()
    {
        SetPageActive(_renamePopup, false);
        RefreshProfile();
    }

    private void HandleNameChanged(string playerName)
    {
        RefreshProfile();
    }

    private bool IsCurrent(int version)
    {
        return this && _isOpen && version == _openVersion && _scope != null && !_scope.IsDisposed;
    }

    private void CacheTabLabel(Button button, int index)
    {
        if (button)
        {
            _tabLabels[index] = button.GetComponentInChildren<TMP_Text>(true);
        }
    }

    private void RefreshTab(Button button, int index)
    {
        bool selected = _pageIndex == index;
        if (button && button.targetGraphic)
        {
            button.targetGraphic.color = selected ? SelectedTabColor : IdleTabColor;
        }
        if (_tabLabels != null && _tabLabels[index])
        {
            _tabLabels[index].color = selected ? new Color32(24, 24, 26, 255) : Color.white;
        }
    }

    private void SetVisible(bool visible)
    {
        if (_canvasGroup)
        {
            _canvasGroup.alpha = visible ? 1f : 0f;
            _canvasGroup.interactable = visible;
            _canvasGroup.blocksRaycasts = visible;
        }
    }

    private static void SetPageActive(GameObject page, bool active)
    {
        if (page)
        {
            page.SetActive(active);
        }
    }

    private static void SetText(TMP_Text text, string value)
    {
        if (text)
        {
            text.text = value;
        }
    }

    private static void SetSprite(Image image, Sprite sprite)
    {
        if (image)
        {
            image.sprite = sprite;
            image.enabled = sprite;
        }
    }

    private static void AddListener(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button)
        {
            button.onClick.AddListener(action);
        }
    }

    private static void RemoveListener(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button)
        {
            button.onClick.RemoveListener(action);
        }
    }

    private static int CompareHistoryPlayers(MatchHistoryPlayerRecord first,
        MatchHistoryPlayerRecord second, bool solo)
    {
        if (!solo)
        {
            int team = first.Team.CompareTo(second.Team);
            if (team != 0)
            {
                return team;
            }
        }
        int kills = second.Kills.CompareTo(first.Kills);
        if (kills != 0)
        {
            return kills;
        }
        int deaths = first.Deaths.CompareTo(second.Deaths);
        if (deaths != 0)
        {
            return deaths;
        }
        int assists = second.Assists.CompareTo(first.Assists);
        if (assists != 0)
        {
            return assists;
        }
        int score = second.Score.CompareTo(first.Score);
        return score != 0 ? score : first.Slot.CompareTo(second.Slot);
    }

    [Header("最佳回放")]
    [SerializeField] private Button _replaysTabButton;
    [SerializeField] private GameObject _replaysPage;
    [SerializeField] private RectTransform _replaysContent;
    [SerializeField] private MatchReplayCardUI _replayCardTemplate;
    [SerializeField] private GameObject _replayActions;
    [SerializeField] private Button _replayPlayButton;
    [SerializeField] private Button _replayDownloadButton;
    [SerializeField] private Button _replayRevealButton;
    [SerializeField] private Button _replayDeleteButton;
    [SerializeField] private Button _replayDownloadFolderButton;
    [SerializeField] private TMP_Text _replayDownloadPathText;
    [SerializeField] private TMP_Text _replayEmptyText;

    private readonly List<MatchReplayCardUI> _replayCards = new List<MatchReplayCardUI>();
    private readonly Dictionary<string, AccountReplayRecord> _replayRecords =
        new Dictionary<string, AccountReplayRecord>(StringComparer.Ordinal);
    private MatchReplayCardUI _selectedReplayCard;
    private AccountReplayService _replayService;
    private bool _replaysLoaded;
    private float _nextReplayDownloadStatusRefresh;

    public void ShowReplays()
    {
        RefreshReplayDownloadPath();
        RefreshReplayDownloadedStatus();
        SelectPage(3);
    }

    private void InitializeReplayPage()
    {
        AddListener(_replaysTabButton, ShowReplays);
        AddListener(_replayPlayButton, PlaySelectedReplay);
        AddListener(_replayDownloadButton, DownloadSelectedReplay);
        AddListener(_replayRevealButton, RevealSelectedReplayVideo);
        AddListener(_replayDeleteButton, DeleteSelectedReplay);
        AddListener(_replayDownloadFolderButton, SelectReplayDownloadFolder);
        CacheTabLabel(_replaysTabButton, 3);
        SetPageActive(_replayCardTemplate ? _replayCardTemplate.gameObject : null, false);
        SetPageActive(_replayActions, false);
        SetPageActive(_replayEmptyText ? _replayEmptyText.gameObject : null, false);
    }

    private void ReleaseReplayListeners()
    {
        RemoveListener(_replaysTabButton, ShowReplays);
        RemoveListener(_replayPlayButton, PlaySelectedReplay);
        RemoveListener(_replayDownloadButton, DownloadSelectedReplay);
        RemoveListener(_replayRevealButton, RevealSelectedReplayVideo);
        RemoveListener(_replayDeleteButton, DeleteSelectedReplay);
        RemoveListener(_replayDownloadFolderButton, SelectReplayDownloadFolder);
    }

    private void ResetReplayPage()
    {
        _selectedReplayCard = null;
        _replaysLoaded = false;
        _nextReplayDownloadStatusRefresh = 0f;
        SetPageActive(_replayRevealButton ? _replayRevealButton.gameObject : null, false);
        SetPageActive(_replayDeleteButton ? _replayDeleteButton.gameObject : null, false);
        SetPageActive(_replayEmptyText ? _replayEmptyText.gameObject : null, false);
        if (_replayPlayButton)
        {
            _replayPlayButton.interactable = true;
        }
        SetPageActive(_replayActions, false);
    }

    private async Task LoadReplayRecordsAsync(int version)
    {
        try
        {
            if (_replayService == null)
            {
                _replayService = AccountReplayService.CreateLocalService();
            }
            string accountId = _account.AccountId;
            IReadOnlyList<AccountReplayRecord> records =
                await Task.Run(() => _replayService.GetRecords(accountId));
            if (!IsCurrent(version))
            {
                return;
            }
            _replaysLoaded = true;
            SetPageActive(_replayEmptyText ? _replayEmptyText.gameObject : null, records.Count == 0);
            if (!_replaysContent || !_replayCardTemplate)
            {
                return;
            }
            List<Task> images = new List<Task>();
            for (int i = 0; i < records.Count; i++)
            {
                AccountReplayRecord record = records[i];
                MatchReplayCardUI card = Instantiate(_replayCardTemplate, _replaysContent);
                card.Bind(record.ReplayId, record.ModeName,
                    MatchReplayClip.GetTitle(record.Kind), SelectReplayCard);
                card.gameObject.SetActive(true);
                _replayCards.Add(card);
                _replayRecords.Add(record.ReplayId, record);
                images.Add(LoadReplayCardImagesAsync(card, record, version));
            }
            RefreshReplayDownloadedStatus();
            await Task.WhenAll(images);
        }
        catch (Exception exception)
        {
            if (IsCurrent(version))
            {
                Debug.LogWarning("最佳回放读取失败：" + exception.Message, this);
            }
        }
    }

    private async Task LoadReplayCardImagesAsync(MatchReplayCardUI card,
        AccountReplayRecord record, int version)
    {
        try
        {
            string mapResourceId = record.MapPreviewResourceId;
            if (string.IsNullOrWhiteSpace(mapResourceId) && _mapCatalog)
            {
                for (int i = 0; i < _mapCatalog.Maps.Count; i++)
                {
                    MapDefinitionSO map = _mapCatalog.Maps[i];
                    if (map && string.Equals(map.MapId, record.MapId, StringComparison.Ordinal))
                    {
                        mapResourceId = map.PreviewResourceId;
                        break;
                    }
                }
            }
            Task<Sprite> mapTask = LoadSpriteAsync(mapResourceId);
            PlayerAvatarCatalogSO catalog = await LoadCatalogAsync();
            if (!IsCurrent(version) || !card)
            {
                return;
            }
            Sprite portrait = null;
            if (PlayerAvatarLocalImage.IsImportedAvatar(_account.AvatarId))
            {
                portrait = LoadImportedAvatarSprite();
            }
            if (!portrait && catalog)
            {
                string portraitId = catalog.FindResourceId(_account.AvatarId,
                    _account.LastModelId);
                if (!string.IsNullOrWhiteSpace(portraitId))
                    portrait = await LoadSpriteAsync(portraitId);
            }
            Sprite preview = await mapTask;
            if (IsCurrent(version) && card)
            {
                card.SetMapSprite(preview);
                card.SetCharacterPortrait(portrait);
            }
        }
        catch (Exception exception)
        {
            ReportImageFailure(version, exception);
        }
    }

    private void SelectReplayCard(MatchReplayCardUI selected)
    {
        if (!_isOpen)
        {
            return;
        }
        _selectedReplayCard = selected;
        for (int i = 0; i < _replayCards.Count; i++)
        {
            if (_replayCards[i])
            {
                _replayCards[i].SetSelected(_replayCards[i] == selected);
            }
        }
        SetPageActive(_replayActions, selected);
        RefreshReplayDownloadedStatus();
    }

    private void PlaySelectedReplay()
    {
        if (TryGetSelectedReplay(out AccountReplayRecord record) &&
            SavedMatchReplayPlayback.Play(_account, record, _replayService))
        {
            CloseImmediately();
        }
    }

    private void DownloadSelectedReplay()
    {
        if (TryGetSelectedReplay(out AccountReplayRecord record) &&
            SavedMatchReplayPlayback.Download(_account, record, _replayService))
        {
            CloseImmediately();
        }
    }

    private void SelectReplayDownloadFolder()
    {
        if (_isOpen)
        {
            try
            {
                ReplayVideoExportSettings.ChooseDownloadDirectory(RefreshReplayDownloadPath);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("无法修改回放视频下载地址：" + exception.Message, this);
            }
        }
    }

    private void RevealSelectedReplayVideo()
    {
        if (!TryGetSelectedReplay(out AccountReplayRecord record))
        {
            return;
        }
        string path = _replayService.GetDownloadedVideoPath(_account.AccountId, record.ReplayId);
        if (!string.IsNullOrWhiteSpace(path))
        {
            ReplayVideoExportSettings.RevealVideoFile(path);
        }
        RefreshReplayDownloadedStatus();
    }

    private void DeleteSelectedReplay()
    {
        if (!TryGetSelectedReplay(out AccountReplayRecord record) || _replayService == null)
        {
            return;
        }
        if (!_replayService.RemoveReplay(_account.AccountId, record.ReplayId, out _))
        {
            Debug.LogWarning("无法删除回放记录。", this);
            return;
        }
        MatchReplayCardUI removedCard = _selectedReplayCard;
        _selectedReplayCard = null;
        _replayRecords.Remove(record.ReplayId);
        _replayCards.Remove(removedCard);
        if (removedCard)
        {
            removedCard.gameObject.SetActive(false);
            Destroy(removedCard.gameObject);
        }
        SetPageActive(_replayActions, false);
        SetPageActive(_replayRevealButton ? _replayRevealButton.gameObject : null, false);
        SetPageActive(_replayDeleteButton ? _replayDeleteButton.gameObject : null, false);
        SetPageActive(_replayEmptyText ? _replayEmptyText.gameObject : null, _replayCards.Count == 0);
    }

    private void RefreshReplayDownloadedStatus()
    {
        _nextReplayDownloadStatusRefresh = Time.unscaledTime + 1f;
        bool selectedDownloaded = false;
        if (_account != null && _replayService != null)
        {
            for (int i = 0; i < _replayCards.Count; i++)
            {
                MatchReplayCardUI card = _replayCards[i];
                if (!card)
                {
                    continue;
                }
                bool downloaded = !string.IsNullOrWhiteSpace(
                    _replayService.GetDownloadedVideoPath(_account.AccountId, card.ReplayId));
                card.SetDownloaded(downloaded);
                if (card == _selectedReplayCard)
                {
                    selectedDownloaded = downloaded;
                }
            }
        }
        SetPageActive(_replayDownloadButton ? _replayDownloadButton.gameObject : null,
            _selectedReplayCard && _replayActions.activeSelf && !selectedDownloaded);
        SetPageActive(_replayRevealButton ? _replayRevealButton.gameObject : null,
            _selectedReplayCard && _replayActions.activeSelf && selectedDownloaded);
        SetPageActive(_replayDeleteButton ? _replayDeleteButton.gameObject : null,
            _selectedReplayCard && _replayActions.activeSelf);
        PositionReplayActionButtons(selectedDownloaded);
    }

    private void PositionReplayActionButtons(bool downloaded)
    {
        SetReplayActionButtonPosition(_replayPlayButton, -240f, 190f);
        SetReplayActionButtonPosition(downloaded ? _replayRevealButton : _replayDownloadButton, 0f, 190f);
        SetReplayActionButtonPosition(_replayDeleteButton, 240f, 190f);
    }

    private static void SetReplayActionButtonPosition(Button button, float x, float width)
    {
        if (!button)
        {
            return;
        }
        RectTransform rect = button.transform as RectTransform;
        if (!rect)
        {
            return;
        }
        rect.anchoredPosition = new Vector2(x, rect.anchoredPosition.y);
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
    }

    private void RefreshReplayDownloadPath()
    {
        SetText(_replayDownloadPathText, ReplayVideoExportSettings.DownloadLocationDisplay);
        if (ReplayVideoExportSettings.IsAndroidPlatform && _replayDownloadFolderButton)
        {
            TMP_Text label = _replayDownloadFolderButton.GetComponentInChildren<TMP_Text>(true);
            if (label && label.text != "修改位置") label.text = "修改位置";
        }
    }

    private bool TryGetSelectedReplay(out AccountReplayRecord record)
    {
        record = null;
        return _isOpen && _account != null && _selectedReplayCard &&
            _replayRecords.TryGetValue(_selectedReplayCard.ReplayId, out record);
    }

    private void ClearReplayViews()
    {
        for (int i = 0; i < _replayCards.Count; i++)
        {
            if (_replayCards[i])
            {
                _replayCards[i].gameObject.SetActive(false);
                Destroy(_replayCards[i].gameObject);
            }
        }
        _replayCards.Clear();
        _replayRecords.Clear();
        ResetReplayPage();
    }

    private sealed class AvatarCandidateButton : MonoBehaviour
    {
        public string Path;
        public Action<string> Selected;

        public void HandleClick()
        {
            if (Selected != null)
            {
                Selected(Path);
            }
        }
    }

}
