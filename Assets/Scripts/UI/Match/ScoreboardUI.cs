using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class ScoreboardUI : MonoBehaviour
{
    private const string BombTimerIcon = "<size=80%><sprite name=\"c4\" tint=1></size>  ";
    private const string PreparingMessage = "比赛准备中";

    [Header("顶部比分（Prefab层级）")]
    [SerializeField] private GameObject _topScorePanel;
    [SerializeField] private SoloTopScoreUI _soloTopScore;
    [SerializeField] private TMP_Text _friendlyScoreText;
    [SerializeField] private TMP_Text _hostileScoreText;
    [SerializeField] private TMP_Text _scoreCaptionText;
    [SerializeField] private TMP_Text _roundProgressText;
    [SerializeField] private TMP_Text _roundTimerText;
    [SerializeField] private TMP_SpriteAsset _bombTimerSpriteAsset;
    [Header("TAB战绩（Prefab层级）")]
    [SerializeField] private GameObject _panel;
    [SerializeField] private RectTransform _panelRect;
    [SerializeField] private TMP_Text _titleText;
    [SerializeField] private TMP_Text _summaryText;
    [SerializeField] private GameObject _statHeader;
    [SerializeField] private RectTransform _teamDivider;
    [SerializeField] private ScoreboardPlayerRowUI[] _rows;

    private readonly List<MatchParticipant> _sorted = new List<MatchParticipant>();
    private PlayerInputCtrl _input;
    private LobbyPlayerInputCtrl _lobbyInput;
    private GameObject _boundPlayer;
    private PlayerCrosshairUI _crosshair;
    private MatchManager _manager;
    private bool _crosshairWasActive;
    private bool _hasCrosshairVisibilitySnapshot;
    private bool _visible;
    private float _nextTopRefreshTime;
    private TMP_Text _preparingText;
    private bool _postMatchForcedVisible;
    private bool _postMatchCinematic;
    private bool _postMatchInteractive;
    private bool _replayOverride;
    private Transform _panelHome;
    private int _panelHomeSibling;
    private readonly Dictionary<string, Sprite> _identitySprites =
        new Dictionary<string, Sprite>(StringComparer.Ordinal);
    private readonly HashSet<string> _identityLoads = new HashSet<string>(StringComparer.Ordinal);
    private ResourceScope _identityScope;
    private PlayerAvatarCatalogSO _avatarCatalog;
    private int _identityVersion;

    public bool IsVisible { get { return _visible; } }

    public static Action<string> RoomRowClickHandler;

    public void ForceHide()
    {
        SetVisible(false);
    }

    public void BeginReplayOverride()
    {
        _replayOverride = true;
        _postMatchCinematic = false;
        if (_topScorePanel) _topScorePanel.SetActive(true);
        if (_soloTopScore) _soloTopScore.gameObject.SetActive(false);
    }

    public void ApplyReplaySnapshot(MatchReplayFrame frame)
    {
        if (!_replayOverride || frame == null || !_topScorePanel) return;
        _topScorePanel.SetActive(true);
        string caption = _manager && _manager.Config != null && _manager.Config.Mode
            ? _manager.Config.Mode.DisplayName : "比赛";
        if (_friendlyScoreText) _friendlyScoreText.text = frame.FriendlyScore.ToString("00");
        if (_hostileScoreText) _hostileScoreText.text = frame.HostileScore.ToString("00");
        if (_scoreCaptionText) _scoreCaptionText.text = caption;
        if (_roundProgressText)
        {
            SetRoundProgress(frame.CompletedRoundCount, frame.TotalRoundCount);
        }
        if (_roundTimerText)
        {
            int seconds = Mathf.Max(0, Mathf.CeilToInt(frame.RoundTimeRemaining));
            bool planted = frame.Bomb != null && frame.Bomb.Exists &&
                frame.Bomb.State == BombEntityState.Planted;
            _roundTimerText.text = (planted ? BombTimerIcon : string.Empty) +
                string.Format("{0:00}:{1:00}", seconds / 60, seconds % 60);
            _roundTimerText.color = planted
                ? new Color(1f, 0.18f, 0.12f, 1f) : Color.white;
        }
    }

    public void EndReplayOverride()
    {
        if (!_replayOverride) return;
        _replayOverride = false;
        RefreshTopScore();
    }

    private void Awake()
    {
        CreatePreparingNotice();
        if (_roundTimerText && _bombTimerSpriteAsset)
        {
            _roundTimerText.spriteAsset = _bombTimerSpriteAsset;
        }
        SetVisible(false);
        if (_topScorePanel) _topScorePanel.SetActive(false);
        if (_soloTopScore) _soloTopScore.gameObject.SetActive(false);
        ClearRows();
    }

    private void OnEnable()
    {
        _identityScope = new ResourceScope(ResourceMgr.instance);
        _ = LoadAvatarCatalogAsync(++_identityVersion);
        _manager = MatchManager.Instance;
        _manager.RosterChanged += Refresh;
        _manager.ParticipantStatChanged += HandleParticipantChanged;
        _manager.RoundStateChanged += HandleStateChanged;
        RoomPlayerIdentity.RosterChanged += Refresh;
        TryBindLocalPlayer();
    }

    private void Update()
    {
        TryBindLocalPlayer();
        RefreshPreparingNotice();
        if (Time.unscaledTime < _nextTopRefreshTime) return;
        _nextTopRefreshTime = Time.unscaledTime + 0.1f;
        RefreshTopScore();
    }

    private void CreatePreparingNotice()
    {
        GameObject noticeObject = new GameObject("比赛准备中提示",
            typeof(RectTransform), typeof(TextMeshProUGUI));
        noticeObject.transform.SetParent(transform, false);
        RectTransform rect = noticeObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.62f);
        rect.anchorMax = new Vector2(0.5f, 0.62f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(900f, 92f);
        _preparingText = noticeObject.GetComponent<TextMeshProUGUI>();
        _preparingText.text = PreparingMessage;
        _preparingText.font = _roundTimerText && _roundTimerText.font
            ? _roundTimerText.font
            : TMP_Settings.defaultFontAsset;
        _preparingText.fontSize = 40f;
        _preparingText.fontStyle = FontStyles.Bold;
        _preparingText.alignment = TextAlignmentOptions.Center;
        _preparingText.color = Color.white;
        _preparingText.raycastTarget = false;
        _preparingText.gameObject.SetActive(false);
    }

    private void RefreshPreparingNotice()
    {
        if (!_preparingText) return;
        bool visible = !_replayOverride && !_postMatchCinematic &&
            _manager && _manager.State == MatchState.Preparing && _manager.Config != null;
        _preparingText.gameObject.SetActive(visible);
        if (!visible)
        {
            return;
        }
        int percent = Mathf.Clamp(Mathf.RoundToInt(_manager.PreparationProgress * 100f), 0, 100);
        _preparingText.text = string.Format(PreparingMessage + " · 自由热身 {0}%", percent);
    }

    private void OnDisable()
    {
        if (_manager)
        {
            _manager.RosterChanged -= Refresh;
            _manager.ParticipantStatChanged -= HandleParticipantChanged;
            _manager.RoundStateChanged -= HandleStateChanged;
            _manager = null;
        }
        RoomPlayerIdentity.RosterChanged -= Refresh;
        RoomRowClickHandler = null;
        if (_input) _input.CommandIssued -= HandleCommand;
        if (_lobbyInput) _lobbyInput.CommandIssued -= HandleCommand;
        _input = null;
        _lobbyInput = null;
        _boundPlayer = null;
        SetPostMatchVisible(false);
        _identityVersion++;
        _identityScope?.Dispose();
        _identityScope = null;
        _avatarCatalog = null;
        _identitySprites.Clear();
        _identityLoads.Clear();
        ClearRows();
    }

    private void TryBindLocalPlayer()
    {
        GameObject player = null;
        if (!LocalPlayerLocator.TryGet(out player))
        {
            MatchParticipant local = _manager ? _manager.LocalParticipant : null;
            if (local != null && local.Info)
            {
                player = local.Info.gameObject;
            }
            else if (RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity roomPlayer))
            {
                player = roomPlayer.gameObject;
            }
        }
        if (player == _boundPlayer) return;
        if (_input) _input.CommandIssued -= HandleCommand;
        if (_lobbyInput) _lobbyInput.CommandIssued -= HandleCommand;
        _boundPlayer = player;
        _input = null;
        _lobbyInput = null;
        if (!player) return;
        player.TryGetComponent(out _input);
        player.TryGetComponent(out _lobbyInput);
        if (_input) _input.CommandIssued += HandleCommand;
        if (_lobbyInput) _lobbyInput.CommandIssued += HandleCommand;
        BindCrosshair(GetComponentInChildren<PlayerCrosshairUI>(true));
    }

    private void HandleCommand(PlayerInputCommand command)
    {
        if (_postMatchForcedVisible || _postMatchCinematic && !_postMatchInteractive ||
            !_postMatchInteractive && GameplayModalSession.IsAnyActiveOrReleasedThisFrame) return;
        if (command.Action != GJInputAction.Scoreboard) return;
        if (NetworkMgr.Existing != null && NetworkMgr.Existing.IsInRoomLobby) return;
        if (command.Phase == PlayerInputPhase.Started) SetVisible(true);
        else if (command.Phase == PlayerInputPhase.Canceled) SetVisible(false);
    }

    public void SetPostMatchVisible(bool visible)
    {
        _postMatchInteractive = false;
        _postMatchForcedVisible = visible;
        if (!visible) RestorePostMatchParent();
        SetVisible(visible);
    }

    public void EnablePostMatchScoreboard(Transform parent)
    {
        SetPostMatchVisible(false);
        SetPostMatchCinematic(true);
        SetPostMatchParent(parent);
        _postMatchInteractive = true;
    }

    public void SetPostMatchParent(Transform resultRoot)
    {
        if (!_panel || !resultRoot || _panel.transform.parent == resultRoot) return;
        if (!_panelHome)
        {
            _panelHome = _panel.transform.parent;
            _panelHomeSibling = _panel.transform.GetSiblingIndex();
        }
        _panel.transform.SetParent(resultRoot, false);
    }

    private void RestorePostMatchParent()
    {
        if (!_panelHome || !_panel) return;
        _panel.transform.SetParent(_panelHome, false);
        _panel.transform.SetSiblingIndex(_panelHomeSibling);
        _panelHome = null;
    }

    public void SetPostMatchCinematic(bool cinematic)
    {
        _postMatchCinematic = cinematic;
        _postMatchInteractive = false;
        if (cinematic)
        {
            if (_topScorePanel) _topScorePanel.SetActive(false);
            if (_soloTopScore) _soloTopScore.gameObject.SetActive(false);
            if (!_postMatchForcedVisible) SetVisible(false);
            return;
        }

        if (!_replayOverride) RefreshTopScore();
    }

    private void SetVisible(bool visible)
    {
        bool changed = _visible != visible;
        _visible = visible;
        if (_panel) _panel.SetActive(visible);
        if (changed) ApplyCrosshairVisibility(visible);
        if (visible) Refresh();
    }

    private void Refresh()
    {
        RefreshTopScore();
        if (!_panel) return;
        if (!_manager || _manager.State == MatchState.Idle) RefreshRoomRoster();
        else RefreshMatchRoster();
    }

    private void RefreshMatchRoster()
    {
        if (_panelRect) _panelRect.sizeDelta = new Vector2(1160f, 720f);
        _sorted.Clear();
        for (int i = 0; i < _manager.Roster.Count; i++) _sorted.Add(_manager.Roster[i]);
        bool solo = GetScoreStyle() == "solo";
        _sorted.Sort(solo ? CompareSoloParticipants : CompareParticipants);
        if (_titleText) _titleText.text = "对局战绩";
        if (_summaryText)
        {
            string modeName = _manager.Config != null && _manager.Config.Mode
                ? _manager.Config.Mode.DisplayName : "比赛";
            _summaryText.text = string.Format("{0}  ·  {1} 名参赛者", modeName, _sorted.Count);
        }
        if (_statHeader) _statHeader.SetActive(true);
        ClearRows();
        int count = Mathf.Min(_rows == null ? 0 : _rows.Length, _sorted.Count);
        for (int i = 0; i < count; i++)
        {
            MatchParticipant participant = _sorted[i];
            bool friendly = _manager.IsFriendlyToLocal(participant);
            string displayName = participant.Info ? participant.Info.PlayerName :
                string.IsNullOrWhiteSpace(participant.ConfiguredName)
                    ? "空位 " + participant.Slot : participant.ConfiguredName;
            if (participant.IsAI) displayName += "  <color=#E6C85B>AI</color>";
            bool alive = participant.IsBound && participant.Health && !participant.Health.IsDead;
            _rows[i].SetPing(ResolvePing(participant.ParticipantId));
            _rows[i].Bind(i + 1, displayName, participant.Kills, participant.Deaths,
                participant.Assists, participant.Score, friendly,
                participant.IsLocalPlayer, alive, false,
                _manager.State != MatchState.MatchOver);
            BindParticipantIdentity(_rows[i], participant);
        }
        if (_teamDivider && !solo)
        {
            for (int i = 1; i < count; i++)
            {
                if (_sorted[i].Team == _sorted[i - 1].Team)
                {
                    continue;
                }

                _teamDivider.SetSiblingIndex(i);
                _teamDivider.gameObject.SetActive(true);
                break;
            }
        }
    }

    private void RefreshRoomRoster()
    {
        IReadOnlyList<RoomPlayerIdentity> players = RoomPlayerIdentity.Active;
        RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity local);
        int count = 0;
        for (int i = 0; i < players.Count; i++)
            if (players[i] && players[i].isActiveAndEnabled) count++;
        if (_panelRect)
            _panelRect.sizeDelta = new Vector2(1160f, Mathf.Clamp(250f + count * 54f, 340f, 720f));
        if (_titleText) _titleText.text = "当前房间";
        if (_summaryText) _summaryText.text = string.Format("{0} 名玩家在线", count);
        if (_statHeader) _statHeader.SetActive(false);
        ClearRows();
        int row = 0;
        for (int i = 0; i < players.Count && row < (_rows == null ? 0 : _rows.Length); i++)
        {
            RoomPlayerIdentity player = players[i];
            if (!player || !player.isActiveAndEnabled) continue;
            bool isLocal = player == local;
            string playerName = player.PlayerInfo ? player.PlayerInfo.PlayerName : "玩家";
            _rows[row].SetPing(ResolvePing(player.ParticipantId));
            _rows[row].Bind(row + 1, playerName, 0, 0, 0, 0,
                true, isLocal, true, true);
            PlayerCharacterModelCtrl models = player.GetComponent<PlayerCharacterModelCtrl>();
            string modelId = models ? models.CurrentModelId : string.Empty;
            string avatarId = ResolveParticipantAvatarId(player.ParticipantId);
            _rows[row].SetIdentityVisuals(ResolveParticipantPortrait(avatarId, modelId, isLocal,
                player.ParticipantId), null, false);
            NetworkKickRow kickRow = _rows[row].GetComponent<NetworkKickRow>();
            if (!kickRow)
            {
                kickRow = _rows[row].gameObject.AddComponent<NetworkKickRow>();
            }
            kickRow.Bind(player.ParticipantId, RoomRowClickHandler != null);
            row++;
        }
    }

    private static int ResolvePing(string participantId)
    {
        NetworkMgr network = NetworkMgr.Existing;
        if (network == null || !network.IsOnline ||
            string.IsNullOrEmpty(participantId))
        {
            return -1;
        }
        IReadOnlyList<NetParticipantEntry> roster = network.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            NetParticipantEntry entry = roster[i];
            if (entry != null &&
                string.Equals(entry.ParticipantId, participantId, StringComparison.Ordinal))
            {
                return entry.LatencyMs;
            }
        }
        return -1;
    }

    private void BindParticipantIdentity(ScoreboardPlayerRowUI row, MatchParticipant participant)
    {
        string modelId = participant.ConfiguredModelId;
        if (participant.Info && participant.Info.TryGetComponent(out PlayerCharacterModelCtrl models) &&
            !string.IsNullOrWhiteSpace(models.CurrentModelId))
        {
            modelId = models.CurrentModelId;
        }
        Sprite portrait = ResolveParticipantPortrait(participant.AvatarId,
            modelId, participant.IsLocalPlayer, participant.ParticipantId);
        row.SetIdentityVisuals(portrait, null, false);
    }

    private Sprite ResolveParticipantPortrait(string avatarId, string modelId, bool isLocalPlayer,
        string participantId)
    {
        Sprite imported = PlayerAvatarLocalImage.ResolveImportedSprite(avatarId,
            participantId, isLocalPlayer);
        if (imported)
        {
            return imported;
        }
        string portraitId = _avatarCatalog
            ? _avatarCatalog.FindResourceId(avatarId, modelId) : string.Empty;
        return GetIdentitySprite(portraitId);
    }

    private static string ResolveParticipantAvatarId(string participantId)
    {
        NetworkMgr network = NetworkMgr.Existing;
        if (network == null || !network.IsOnline || string.IsNullOrEmpty(participantId))
        {
            return string.Empty;
        }
        IReadOnlyList<NetParticipantEntry> roster = network.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            NetParticipantEntry entry = roster[i];
            if (entry != null &&
                string.Equals(entry.ParticipantId, participantId, StringComparison.Ordinal))
            {
                return entry.AvatarId;
            }
        }
        return string.Empty;
    }

    private Sprite GetIdentitySprite(string resourceId)
    {
        if (string.IsNullOrWhiteSpace(resourceId) || _identityScope == null)
        {
            return null;
        }
        if (_identitySprites.TryGetValue(resourceId, out Sprite sprite))
        {
            return sprite;
        }
        if (_identityLoads.Add(resourceId))
        {
            _ = LoadIdentitySpriteAsync(resourceId, _identityVersion);
        }
        return null;
    }

    private async Task LoadAvatarCatalogAsync(int version)
    {
        try
        {
            PlayerAvatarCatalogSO catalog = await _identityScope.LoadAsync<PlayerAvatarCatalogSO>(
                PlayerAvatarCatalogSO.ResourceId);
            if (!this || version != _identityVersion || !isActiveAndEnabled)
            {
                return;
            }
            _avatarCatalog = catalog;
            if (_visible)
            {
                Refresh();
            }
        }
        catch (Exception exception)
        {
            ReportIdentityLoadFailure(version, exception);
        }
    }

    private async Task LoadIdentitySpriteAsync(string resourceId, int version)
    {
        try
        {
            Sprite sprite = await _identityScope.LoadAsync<Sprite>(resourceId);
            if (!this || version != _identityVersion || !isActiveAndEnabled)
            {
                return;
            }
            _identitySprites[resourceId] = sprite;
            if (_visible)
            {
                Refresh();
            }
        }
        catch (Exception exception)
        {
            ReportIdentityLoadFailure(version, exception);
        }
    }

    private void ReportIdentityLoadFailure(int version, Exception exception)
    {
        if (this && version == _identityVersion && isActiveAndEnabled)
        {
            Debug.LogWarning("战绩板身份图片读取失败：" + exception.Message, this);
        }
    }

    private void RefreshTopScore()
    {
        if (_replayOverride) return;
        if (!_topScorePanel || !_friendlyScoreText || !_hostileScoreText ||
            !_scoreCaptionText || !_roundProgressText || !_roundTimerText) return;
        if (_postMatchCinematic || !_manager || _manager.State == MatchState.Idle || _manager.Config == null ||
            !_manager.Config.Mode)
        {
            _topScorePanel.SetActive(false);
            if (_soloTopScore) _soloTopScore.gameObject.SetActive(false);
            return;
        }
        bool solo = GetScoreStyle() == "solo";
        _topScorePanel.SetActive(!solo);
        if (_soloTopScore)
        {
            _soloTopScore.gameObject.SetActive(solo);
            if (solo) _soloTopScore.Refresh(_manager);
        }
        RefreshRoundTimer();
        ModeDefinitionSO mode = _manager.Config.Mode;
        string style = GetScoreStyle();
        if (style == "rounds")
        {
            SetTopScores(
                _manager.GetFriendlyTeamRoundWins(),
                _manager.GetHostileTeamRoundWins(),
                mode.DisplayName);
            return;
        }
        if (style == "solo") return;
        SetTopScores(
            _manager.GetFriendlyTeamScore(),
            _manager.GetHostileTeamScore(),
            mode.DisplayName);
    }

    private void SetTopScores(int friendly, int hostile, string caption)
    {
        _friendlyScoreText.text = friendly.ToString("00");
        _hostileScoreText.text = hostile.ToString("00");
        _scoreCaptionText.text = caption;
        SetRoundProgress(_manager.CompletedRoundCount, _manager.TotalRoundCount);
    }

    private void SetRoundProgress(int completed, int total)
    {
        bool team = GetScoreStyle() == "team";
        _roundProgressText.text = team ? GetTeamTargetScore().ToString() :
            string.Format(
                "{0}/{1}",
                Mathf.Clamp(completed, 0, Mathf.Max(0, total)),
                Mathf.Max(0, total));
        _roundProgressText.color = team ? new Color(1f, 0.2f, 0.18f) : Color.white;
        if (!team && _manager && _manager.Config != null &&
            _manager.Config.Mode && _manager.Config.Mode.Kind == ModeKind.Bomb)
        {
            int regulationHalf = Mathf.Max(1, _manager.Config.Registry.GetInt(
                "bomb.regulationHalfRounds",
                (_manager.Config.Registry.GetInt("match.totalRounds",
                    BombSeriesFormat.DefaultRegulationRounds) + 1) / 2));
            int regulationRounds = regulationHalf * 2;
            int target = total > regulationRounds
                ? BombSeriesFormat.OvertimeWinsToWin(regulationRounds,
                    _manager.Config.Registry.GetInt("bomb.overtimeHalfRounds",
                        BombSeriesFormat.DefaultOvertimeHalfRounds))
                : BombSeriesFormat.RegulationWinsToWin(regulationRounds);
            _roundProgressText.text += string.Format(
                "  <size=80%>目标</size> <color=#FF3330>{0}</color>", target);
        }
    }

    private int GetTeamTargetScore()
    {
        if (!_manager || _manager.Config == null || !_manager.Config.Mode)
        {
            return 30;
        }

        return _manager.Config.Registry.GetInt("tdm.scoreToWin",
            _manager.Config.Mode.ScoreToWin);
    }

    private string GetScoreStyle()
    {
        if (!_manager || _manager.Config == null || !_manager.Config.Mode) return "team";
        string fallback = _manager.Config.Mode.Kind == ModeKind.Bomb ? "rounds" :
            _manager.Config.Mode.Kind == ModeKind.Solo ? "solo" : "team";
        string rulesType = _manager.Config.Registry.GetString("rules.type", fallback);
        return _manager.Config.Registry.GetString("hud.scoreStyle",
            rulesType == "bomb" ? "rounds" : rulesType);
    }

    private void RefreshRoundTimer()
    {
        _roundTimerText.gameObject.SetActive(true);
        if (_manager.State != MatchState.InRound && _manager.State != MatchState.Countdown)
        {
            float configuredDuration = GetConfiguredRoundDuration();
            int configuredSeconds = _manager.State == MatchState.Preparing
                ? Mathf.CeilToInt(configuredDuration)
                : 0;
            _roundTimerText.text = string.Format(
                "{0:00}:{1:00}", configuredSeconds / 60, configuredSeconds % 60);
            _roundTimerText.color = Color.white;
            return;
        }
        int totalSeconds = Mathf.CeilToInt(_manager.State == MatchState.Countdown
            ? _manager.CountdownRemaining
            : _manager.RoundTimeRemaining);
        if (totalSeconds <= 0 && GetScoreStyle() == "team" &&
            _manager.GetFriendlyTeamScore() == _manager.GetHostileTeamScore())
        {
            _roundTimerText.text = "加时";
            _roundTimerText.color = new Color(1f, 0.76f, 0.2f, 1f);
            return;
        }
        _roundTimerText.text = (_manager.IsBombPlanted ? BombTimerIcon : string.Empty) +
            string.Format("{0:00}:{1:00}", totalSeconds / 60, totalSeconds % 60);
        _roundTimerText.color = _manager.IsObjectiveTimerActive || totalSeconds <= 30
            ? new Color(1f, 0.18f, 0.12f, 1f) : Color.white;
    }

    private float GetConfiguredRoundDuration()
    {
        if (!_manager || _manager.Config == null || !_manager.Config.Mode)
        {
            return 0f;
        }
        ModeDefinitionSO mode = _manager.Config.Mode;
        string key = mode.Kind == ModeKind.Bomb ? "bomb.roundTimeLimit" :
            mode.Kind == ModeKind.Solo ? "solo.roundTimeLimit" :
            "tdm.roundTimeLimit";
        return Mathf.Max(0f, _manager.Config.Registry.GetFloat(key, mode.RoundTimeLimit));
    }

    private MatchParticipant FindLocalParticipant()
    {
        if (!_manager) return null;
        for (int i = 0; i < _manager.Roster.Count; i++)
            if (_manager.Roster[i].IsLocalPlayer) return _manager.Roster[i];
        return null;
    }

    private void ClearRows()
    {
        if (_teamDivider) _teamDivider.gameObject.SetActive(false);
        if (_rows == null) return;
        for (int i = 0; i < _rows.Length; i++) if (_rows[i]) _rows[i].Clear();
    }

    private static int CompareParticipants(MatchParticipant a, MatchParticipant b)
    {
        int team = a.Team.CompareTo(b.Team);
        if (team != 0) return team;
        int kills = b.Kills.CompareTo(a.Kills);
        return kills != 0 ? kills : a.Slot.CompareTo(b.Slot);
    }

    private static int CompareSoloParticipants(MatchParticipant a, MatchParticipant b)
    {
        int kills = b.Kills.CompareTo(a.Kills);
        if (kills != 0) return kills;
        int deaths = a.Deaths.CompareTo(b.Deaths);
        if (deaths != 0) return deaths;
        int assists = b.Assists.CompareTo(a.Assists);
        return assists != 0 ? assists : a.Slot.CompareTo(b.Slot);
    }

    private void BindCrosshair(PlayerCrosshairUI crosshair)
    {
        if (_crosshair == crosshair) return;
        if (_visible) RestoreCrosshairVisibility();
        _crosshair = crosshair;
        if (_visible) CaptureAndHideCrosshair();
    }
    private void ApplyCrosshairVisibility(bool visible)
    {
        if (visible) CaptureAndHideCrosshair(); else RestoreCrosshairVisibility();
    }
    private void CaptureAndHideCrosshair()
    {
        if (!_crosshair || _hasCrosshairVisibilitySnapshot) return;
        _crosshairWasActive = _crosshair.gameObject.activeSelf;
        _hasCrosshairVisibilitySnapshot = true;
        if (_crosshairWasActive) _crosshair.gameObject.SetActive(false);
    }
    private void RestoreCrosshairVisibility()
    {
        if (!_hasCrosshairVisibilitySnapshot) return;
        if (_crosshair) _crosshair.gameObject.SetActive(_crosshairWasActive);
        _hasCrosshairVisibilitySnapshot = false;
    }
    private void HandleParticipantChanged(MatchParticipant participant) { Refresh(); }
    private void HandleStateChanged(MatchState state)
    {
        if (state == MatchState.Idle)
        {
            _replayOverride = false;
            _postMatchCinematic = false;
            _postMatchForcedVisible = false;
            SetPostMatchVisible(false);
        }
        RefreshTopScore();
        if (_visible) Refresh();
    }
}
