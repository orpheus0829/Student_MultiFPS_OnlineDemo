using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

[DisallowMultipleComponent]
public sealed class MatchPostGameStage : MonoBehaviour
{
    private const string RifleIdleState = "Rifle_Idle_GunDown";
    private const string Kar98kResourceId = "weapon.kar98k.data";
    private const float ReplayWhiteFadeDuration = 0.65f;
    private const float NetworkReplayWaitTimeout = 20f;

    [Header("胜利队伍展示")]
    [SerializeField, InspectorName("胜利展示根节点")] private GameObject _victoryRoot;
    [SerializeField, InspectorName("胜利展示镜头")] private Camera _victoryCamera;
    [SerializeField, InspectorName("胜利展示运镜 Rig")] private TimelineCamRig _victoryCameraRig;
    [SerializeField, InspectorName("胜利展示 Timeline")] private PlayableDirector _victoryDirector;
    [SerializeField, InspectorName("五人弧形站位")] private Transform[] _victorySlots = Array.Empty<Transform>();
    [SerializeField, InspectorName("胜利展示角色根节点")] private Transform _victoryActorRoot;

    [Header("全场最佳登场")]
    [SerializeField, InspectorName("最佳登场根节点")] private GameObject _highlightIntroRoot;
    [SerializeField, InspectorName("最佳登场镜头")] private Camera _highlightIntroCamera;
    [SerializeField, InspectorName("最佳登场运镜 Rig")] private TimelineCamRig _highlightIntroCameraRig;
    [SerializeField, InspectorName("最佳登场 Timeline")] private PlayableDirector _highlightIntroDirector;
    [SerializeField, InspectorName("最佳角色站位")] private Transform _highlightHeroAnchor;
    [SerializeField, InspectorName("最佳登场角色根节点")] private Transform _highlightActorRoot;
    [SerializeField, InspectorName("角色个人 Pose 目录")] private CharacterPostGamePoseCatalogSO _poseCatalog;

    [Header("历史回放")]
    [SerializeField, InspectorName("历史回放根节点")] private GameObject _replayRoot;
    [SerializeField, InspectorName("回放镜头")] private Camera _replayCamera;
    [SerializeField, InspectorName("最终结算清屏相机")] private Camera _resultCamera;
    [SerializeField, InspectorName("赛后资源预热缓存")] private Transform _prewarmRoot;

    [Header("正式 UI 层级")]
    [SerializeField, InspectorName("赛后 UI")] private MatchPostGameUI _ui;
    [SerializeField, ResourceId(typeof(GameObject)), InspectorName("玩家名牌资源 ID")]
    private string _nameplateResourceId = "ui.match.post_game.nameplate";
    [SerializeField, ResourceId(typeof(UnityEngine.Object)), InspectorName("大厅场景资源 ID")]
    private string _lobbySceneResourceId = "scene.lobby";
    [SerializeField, ResourceId(typeof(MatchReplayPortraitCatalogSO)), InspectorName("回放头像目录资源 ID")]
    private string _replayPortraitCatalogResourceId = "ui.match.replay.portrait_catalog";

    [Header("阶段时长")]
    [SerializeField, Range(0.01f, 1f), InspectorName("终局慢动作倍率")] private float _endSlowMotionScale = 0.12f;
    [SerializeField, Min(0f), InspectorName("胜败字幕前慢动作时长")] private float _endSlowMotionLead = 1f;
    [SerializeField, Min(0.01f), InspectorName("胜败字幕入场时长")] private float _endTitleEnterDuration = 0.22f;
    [SerializeField, Min(0.01f), InspectorName("胜败字幕缓移时长")] private float _endTitleDriftDuration = 2f;
    [SerializeField, Min(0.01f), InspectorName("胜败字幕退场时长")] private float _endTitleExitDuration = 0.18f;
    [SerializeField, Min(0.01f), InspectorName("快速黑屏时间")] private float _fastFadeDuration = 0.2f;
    [SerializeField, Min(0.01f), InspectorName("快速睁眼时间")] private float _fastRevealDuration = 0.3f;
    [SerializeField, Min(0.01f), InspectorName("回放结束闭眼时间")] private float _replayCloseDuration = 1f;
    [SerializeField, Min(1f), InspectorName("回放准备总时限")] private float _replayPreparationTimeout = 30f;

    private readonly List<GameObject> _spawnedVisuals = new List<GameObject>();
    private ResourceScope _visualResources;
    private ResourceScope _prewarmResources;
    private bool _stopping;
    private MatchInputReplayRunner _replayRunner;
    private Task _replayPreparation;
    private MatchReplayClip _preparedClip;
    private MatchConfig _preparedMatchConfig;
    private float _replayPreparationStartedAt;
    private ResourceScope _replayCardResources;
    private float _replayRevealStartedAt = -1f;
    private readonly List<GameObject> _victoryPresentationActors = new List<GameObject>();
    private readonly Dictionary<string, GameObject> _prewarmedInstances =
        new Dictionary<string, GameObject>(StringComparer.Ordinal);
    private MatchManager _match;
    private Coroutine _sequence;
    private bool _slowMotionActive;
    private float _previousTimeScale;
    private float _previousFixedDeltaTime;
    private bool _returning;
    private GameplayModalSession _resultModal;
    private MatchHudPresentationGate _hudGate;
    private ScoreboardUI _scoreboard;
    private PlayerCombatHudUI _replayCombatHud;
    private PlayerCrosshairUI _replayCrosshair;
    private PlayerAliveCountUI _replayAliveCount;
    private CombatVoiceSubtitleUI _replaySubtitle;
    private CombatFeedbackCtrl _replayCombatFeedback;
    private GameplayChatUI _replayChat;
    private string _prewarmSignature = string.Empty;
    private Coroutine _prewarmRoutine;
    private float _nextPrewarmCheck;
    private MatchConfig _prewarmMatchConfig;
    private string _replayFailureNotice;
    private RoomTeammateStatusUI _teammateStatus;
    private bool _teammateStatusWasEnabled;
    private readonly List<CameraState> _cameraStates = new List<CameraState>();
    private readonly PlayerPresentationVisibilityScope _liveVisibility =
        new PlayerPresentationVisibilityScope();
    private bool _postMatchPresentationActive;
    private int _visualGeneration;

    private sealed class CameraState
    {
        public Camera Camera;
        public bool CameraEnabled;
        public AudioListener Listener;
        public bool ListenerEnabled;
    }

    private void OnEnable()
    {
        _stopping = false;
        _visualResources = new ResourceScope(ResourceMgr.instance);
        BindMatch();
        ConfigurePresentationCameraCulling(_victoryCamera);
        ConfigurePresentationCameraCulling(_highlightIntroCamera);
        BindCameraTrackRuntime(_victoryDirector, _victoryCameraRig);
        BindCameraTrackRuntime(_highlightIntroDirector, _highlightIntroCameraRig);
        SetStageVisible(false, false, false);
        if (_ui && _ui.ReturnButton)
        {
            _ui.ReturnButton.onClick.AddListener(ReturnToLobby);
        }
    }

    private void OnDisable()
    {
        FinishVideoExport(true);
        _savedReplayActive = false;
        _savedReplayClip = null;
        _savedReplayLocalActor = null;
        _savedReplayParticipants.Clear();
        _stopping = true;
        StopAllCoroutines();
        _sequence = null;
        _prewarmRoutine = null;
        _prewarmSignature = string.Empty;
        _returning = false;
        if (_victoryDirector) _victoryDirector.Stop();
        if (_highlightIntroDirector) _highlightIntroDirector.Stop();
        _resultModal?.Release();
        _resultModal = null;
        EndSlowMotion();
        if (_match) _match.SetPostMatchTransitionMovement(false);
        _ui?.SetMatchEndVisible(false);
        if (_match)
        {
            _match.MatchFinished -= HandleMatchFinished;
        }
        if (_ui && _ui.ReturnButton)
        {
            _ui.ReturnButton.onClick.RemoveListener(ReturnToLobby);
        }
        CleanupVisuals();
        if (_hudGate) _hudGate.SetPostMatchMode(false);
        if (_scoreboard) _scoreboard.SetPostMatchCinematic(false);
        if (_scoreboard) _scoreboard.SetPostMatchVisible(false);
        if (_replayCombatHud) _replayCombatHud.EndReplayOverride();
        if (_replayCrosshair) _replayCrosshair.EndReplayOverride();
        if (_replayAliveCount) _replayAliveCount.EndReplayOverride();
        if (_scoreboard) _scoreboard.EndReplayOverride();
        if (_replaySubtitle)
        {
            _replaySubtitle.EndReplayOverride();
            _replaySubtitle.SetPostMatchSuppressed(false);
        }
        _replaySubtitle = null;
        if (_teammateStatus)
        {
            _teammateStatus.enabled = _teammateStatusWasEnabled;
        }
        _teammateStatus = null;
        RestoreGameplayCameras();
        _postMatchPresentationActive = false;
        RestoreLiveParticipantVisuals();
        ReleasePrewarmedResources();
    }

    private void Update()
    {
        if (_replayRevealStartedAt >= 0f && _ui)
        {
            float progress = (Time.unscaledTime - _replayRevealStartedAt) /
                ReplayWhiteFadeDuration;
            _ui.WhiteAlpha = 1f - Mathf.Clamp01(progress);
            if (progress >= 1f)
            {
                _replayRevealStartedAt = -1f;
            }
        }
        if (!_match)
        {
            BindMatch();
        }
        if (_postMatchPresentationActive)
        {
            SuppressLiveParticipantVisuals();
        }
        if (_savedReplayActive)
        {
            UpdateSavedReplayInput();
        }
        if (!_savedReplayActive && _match && _sequence == null &&
            _prewarmRoutine == null && Time.unscaledTime >= _nextPrewarmCheck)
        {
            _nextPrewarmCheck = Time.unscaledTime + 0.5f;
            if (_prewarmMatchConfig != _match.Config)
            {
                ReleasePrewarmedResources();
                _prewarmSignature = string.Empty;
                _prewarmMatchConfig = _match.Config;
            }
            string signature = BuildPrewarmSignature();
            if (!string.Equals(signature, _prewarmSignature, StringComparison.Ordinal))
            {
                _prewarmSignature = signature;
                _prewarmRoutine = StartCoroutine(RefreshPrewarmCache());
            }
        }
    }

    private void BindMatch()
    {
        _match = MatchManager.Current ? MatchManager.Current : MatchManager.Instance;
        if (_match)
        {
            _match.MatchFinished -= HandleMatchFinished;
            _match.MatchFinished += HandleMatchFinished;
        }
    }

    private string BuildPrewarmSignature()
    {
        if (!_match || _match.Roster == null) return string.Empty;
        System.Text.StringBuilder builder = new System.Text.StringBuilder();
        for (int i = 0; i < _match.Roster.Count; i++)
        {
            MatchParticipant participant = _match.Roster[i];
            if (participant == null || !participant.Info) continue;
            PlayerCharacterModelCtrl models =
                participant.Info.GetComponent<PlayerCharacterModelCtrl>();
            PlayerWeaponInventoryCtrl inventory =
                participant.Info.GetComponent<PlayerWeaponInventoryCtrl>();
            builder.Append(participant.Slot).Append('|')
                .Append(models ? models.GetCurrentBodyResourceId() : string.Empty).Append('|')
                .Append(models ? models.GetCurrentArmsResourceId() : string.Empty).Append('|')
                .Append(inventory ? inventory.CurrentWeaponResourceId : string.Empty).Append(';');
        }
        return builder.ToString();
    }

    private IEnumerator RefreshPrewarmCache()
    {
        if (!_match || !_prewarmRoot) yield break;
        if (_prewarmResources == null) _prewarmResources = new ResourceScope(ResourceMgr.instance);
        _prewarmRoot.gameObject.SetActive(false);
        int layer = LayerMask.NameToLayer("PostGamePresentation");
        for (int i = 0; i < _match.Roster.Count; i++)
        {
            MatchParticipant participant = _match.Roster[i];
            if (participant == null || !participant.Info) continue;
            PlayerCharacterModelCtrl models =
                participant.Info.GetComponent<PlayerCharacterModelCtrl>();
            PlayerWeaponInventoryCtrl inventory =
                participant.Info.GetComponent<PlayerWeaponInventoryCtrl>();
            if (models)
            {
                yield return PrewarmPrefab(models.GetCurrentBodyResourceId(), layer);
            }
            string weaponId = inventory ? inventory.CurrentWeaponResourceId : string.Empty;
            if (string.IsNullOrWhiteSpace(weaponId) ||
                weaponId == PlayerWeaponInventoryCtrl.BombSlotResourceId)
            {
                continue;
            }
            Task<WeaponDefinitionSO> load =
                _prewarmResources.LoadAsync<WeaponDefinitionSO>(weaponId);
            while (!load.IsCompleted) yield return null;
            if (load.IsCompletedSuccessfully && load.Result)
            {
                WeaponDefinitionSO weapon = load.Result;
                yield return PrewarmPrefab(weapon.Resources.FirstPersonPrefabResourceId, layer);
                yield return PrewarmPrefab(weapon.Resources.WorldModelPrefabResourceId, layer);
                _prewarmResources.Release<WeaponDefinitionSO>(weaponId);
            }
        }
        _prewarmRoutine = null;
    }

    private IEnumerator PrewarmPrefab(string resourceId, int layer)
    {
        if (string.IsNullOrWhiteSpace(resourceId) ||
            _prewarmedInstances.ContainsKey(resourceId)) yield break;
        Task<GameObject> task = _prewarmResources.InstantiateAsync(resourceId, _prewarmRoot);
        while (!task.IsCompleted) yield return null;
        if (!task.IsCompletedSuccessfully || !task.Result) yield break;
        GameObject instance = task.Result;
        instance.name = "预热_" + resourceId;
        if (layer >= 0) SetLayerRecursively(instance.transform, layer);
        instance.SetActive(false);
        _prewarmedInstances[resourceId] = instance;
    }

    private void ReleasePrewarmedResources()
    {
        _prewarmResources?.Dispose();
        _prewarmResources = null;
        _prewarmedInstances.Clear();
    }

    private static void SetLayerRecursively(Transform root, int layer)
    {
        if (!root) return;
        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++)
            SetLayerRecursively(root.GetChild(i), layer);
    }

    private void HandleMatchFinished(int winningTeam)
    {
        if (_sequence != null)
        {
            StopCoroutine(_sequence);
        }
        EndSlowMotion();
        _sequence = StartCoroutine(RunSequence(winningTeam));
    }

    private IEnumerator RunSequence(int winningTeam)
    {
        MatchReplayClip clip = MatchReplaySwitch.Enabled && _match ? _match.BestReplayClip : null;
        CleanupStageActors();
        if (clip == null || !clip.IsValid)
        {
            ReleaseReplayPreparation();
        }
        if (_ui)
        {
            _ui.SetResultVisible(false);
            _ui.SetReplayHud(false);
            _ui.SetReplayHeader(false);
            _ui.SetHighlightTitle(string.Empty, false);
            _ui.BlackAlpha = 0f;
            _ui.WhiteAlpha = 0f;
            _ui.SetMatchEndVisible(false);
        }
        CaptureGameplayCameras();
        _match?.SetPostMatchTransitionMovement(true);
        BeginSlowMotion();
        try
        {
            _ui?.SetMatchEndVisible(true);
            yield return new WaitForSecondsRealtime(_endSlowMotionLead);
            MatchParticipant local = _match ? _match.LocalParticipant : null;
            float titleStartX = _ui ? _ui.MatchEndTextStartX : 1350f;
            _ui?.SetMatchEndTextPosition(titleStartX);
            _ui?.ShowMatchEndText(local != null && local.Team == winningTeam,
                _match != null && _match.LocalMatchLeftEarly);
            yield return MoveMatchEndText(titleStartX, 80f, _endTitleEnterDuration);
            yield return MoveMatchEndText(80f, -80f, _endTitleDriftDuration);
            yield return MoveMatchEndText(-80f, -310f, _endTitleExitDuration, true);
            _hudGate = FindFirstObjectByType<MatchHudPresentationGate>(
                FindObjectsInactive.Include);
            if (_hudGate) _hudGate.SetPostMatchMode(true);
            _replaySubtitle = FindFirstObjectByType<CombatVoiceSubtitleUI>(
                FindObjectsInactive.Include);
            _replaySubtitle?.SetPostMatchSuppressed(true);
            _teammateStatus = FindFirstObjectByType<RoomTeammateStatusUI>(
                FindObjectsInactive.Include);
            if (_teammateStatus)
            {
                _teammateStatusWasEnabled = _teammateStatus.enabled;
                _teammateStatus.enabled = false;
            }
            _scoreboard = FindFirstObjectByType<ScoreboardUI>(FindObjectsInactive.Include);
            if (_scoreboard)
            {
                _scoreboard.SetPostMatchVisible(false);
                _scoreboard.SetPostMatchCinematic(true);
            }
            yield return FadeBlack(1f, _fastFadeDuration);
        }
        finally
        {
            _ui?.SetMatchEndVisible(false);
            EndSlowMotion();
            _match?.SetPostMatchTransitionMovement(false);
        }
        _postMatchPresentationActive = true;
        _match?.SuspendLiveGameplayForPostMatch();
        if (MatchReplaySwitch.Enabled && _match && _match.IsNetworkMirror)
        {
            if (!_match.BestReplayResolved)
            {
                yield return WaitForNetworkBestReplay();
            }
            clip = _match.BestReplayClip;
        }
        if (clip != null && clip.IsValid)
        {
            if (!CanReusePreparedReplay(clip))
            {
                BeginReplayPreparation(clip);
            }
            if (_replayRunner != null)
            {
                _replayRunner.PreparationFrameBudgetMilliseconds = 16f;
            }
            _replayCardResources?.Dispose();
            _replayCardResources = new ResourceScope(ResourceMgr.instance);
            _ = PrepareReplayPlayerCardAsync(clip, _replayCardResources);
        }
        _match?.PublishPostMatchReplay();
        HideLiveParticipantVisuals();
        SetStageVisible(true, false, false);
        yield return SpawnVictoryTeam(winningTeam);
        ActivateExclusiveCamera(_victoryCamera);
        PlayDirector(_victoryDirector);
        yield return FadeBlack(0f, _fastRevealDuration);
        yield return WaitForDirector(_victoryDirector, 5f);

        if (clip != null && clip.IsValid)
        {
            yield return FadeBlack(1f, _fastFadeDuration);
            CleanupStageActors();
            SetStageVisible(false, true, false);
            SpawnHighlightHero(clip.HighlightOwnerSlot);
            ActivateExclusiveCamera(_highlightIntroCamera);
            PlayDirector(_highlightIntroDirector);
            yield return FadeBlack(0f, _fastRevealDuration);
            yield return ShowHighlightTitle(clip.HighlightPlayerName, _highlightIntroDirector, 6f,
                clip.Kind);

            yield return FadeBlack(1f, _fastFadeDuration);
            SetStageVisible(false, false, true);
            ActivateExclusiveCamera(_replayCamera);
            yield return PlayReplay(clip);
        }

        float closeDuration = clip != null && clip.IsValid
            ? _replayCloseDuration
            : _fastFadeDuration;
        yield return FadeBlack(1f, closeDuration);
        EndReplayPresentation();
        SetStageVisible(false, false, false);
        if (_resultCamera)
        {
            _resultCamera.gameObject.SetActive(true);
            ActivateExclusiveCamera(_resultCamera);
        }
        CleanupVisuals();
        _ui?.SetReplayHud(false);
        LocalPlayerLocator.TryGet(out GameObject resultPlayer);
        GameplayEventSystemUtility.Ensure();
        _resultModal = new GameplayModalSession(this, resultPlayer);
        _resultModal.Acquire();
        Task settlement = _match ? _match.MatchHistorySaveTask : null;
        while (settlement != null && !settlement.IsCompleted) yield return null;
        if (_ui && _match && _match.LocalMatchSummary != null)
        {
            Task prepare = _ui.PrepareSummaryAsync(_match.LocalMatchSummary);
            while (!prepare.IsCompleted) yield return null;
            if (prepare.IsFaulted) Debug.LogWarning("赛后总结图片读取失败：" + prepare.Exception.GetBaseException().Message);
        }
        _ui?.SetResultVisible(true);
        EnableFinalScoreboard();
        yield return FadeBlack(0f, _fastRevealDuration);
        if (_match && _match.LocalMatchSummary != null && !_match.LocalMatchSummary.RewardsSaved)
            WordNote.ShowTransient("本场战绩与熟练度保存失败", 3f);
        if (!string.IsNullOrEmpty(_replayFailureNotice))
        {
            WordNote.ShowTransient(_replayFailureNotice, 3f);
            _replayFailureNotice = null;
        }
        _sequence = null;
    }

    private IEnumerator WaitForNetworkBestReplay()
    {
        float deadline = Time.realtimeSinceStartup + NetworkReplayWaitTimeout;
        while (_match && _match.IsNetworkMirror && !_match.BestReplayResolved &&
            Time.realtimeSinceStartup < deadline)
        {
            yield return null;
        }
    }

    private IEnumerator MoveMatchEndText(
        float from,
        float to,
        float duration,
        bool fadeOut = false)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(elapsed / duration);
            _ui?.SetMatchEndTextPosition(Mathf.Lerp(from, to, progress));
            if (fadeOut)
            {
                _ui?.SetMatchEndTextAlpha(1f - progress);
            }
            yield return null;
        }
    }

    private void BeginSlowMotion()
    {
        if (_slowMotionActive)
        {
            return;
        }

        _previousTimeScale = Time.timeScale;
        _previousFixedDeltaTime = Time.fixedDeltaTime;
        Time.timeScale = _endSlowMotionScale;
        Time.fixedDeltaTime = _previousFixedDeltaTime * _endSlowMotionScale;
        _slowMotionActive = true;
    }

    private void EndSlowMotion()
    {
        if (!_slowMotionActive)
        {
            return;
        }

        Time.timeScale = _previousTimeScale;
        Time.fixedDeltaTime = _previousFixedDeltaTime;
        _slowMotionActive = false;
    }

    private IEnumerator SpawnVictoryTeam(int winningTeam)
    {
        if (!_match || _victorySlots == null || _victorySlots.Length == 0)
        {
            yield break;
        }

        List<MatchParticipant> winners = GetWinners(winningTeam);
        Shuffle(winners);
        int count = Mathf.Min(winners.Count, _victorySlots.Length);
        List<Transform> centeredSlots = GetCenteredVictorySlots(count);
        List<Task> loadTasks = new List<Task>();
        for (int i = 0; i < count; i++)
        {
            GameObject clone = SpawnPresentationClone(
                winners[i],
                centeredSlots[i],
                _victoryActorRoot,
                _victoryCamera,
                true);
            if (clone)
            {
                _victoryPresentationActors.Add(clone);
                loadTasks.Add(ConfigureVictoryWeaponAsync(winners[i], clone));
            }
        }
        Task allLoads = Task.WhenAll(loadTasks);
        while (!allLoads.IsCompleted)
        {
            yield return null;
        }
        if (allLoads.IsFaulted)
        {
            Debug.LogException(allLoads.Exception, this);
        }
        BindVictoryActorTracks();
        BindCameraTrackRuntime(_victoryDirector, _victoryCameraRig);
    }

    private void SpawnHighlightHero(int slot)
    {
        MatchParticipant participant = FindParticipant(slot);
        if (participant != null)
        {
            PlayerCharacterModelCtrl models = participant.Info
                ? participant.Info.GetComponent<PlayerCharacterModelCtrl>()
                : null;
            string modelId = models ? models.CurrentModelId : participant.ConfiguredModelId;
            PlayableAsset personalPose = _poseCatalog ? _poseCatalog.Find(modelId) : null;
            if (_highlightIntroDirector && personalPose)
            {
                _highlightIntroDirector.playableAsset = personalPose;
                BindLegacyCameraAnimationTrackRuntime(
                    _highlightIntroDirector,
                    _highlightIntroCamera ? _highlightIntroCamera.transform.parent : null);
            }
            GameObject clone = SpawnPresentationClone(
                participant,
                _highlightHeroAnchor,
                _highlightActorRoot,
                _highlightIntroCamera,
                false,
                true);
            BindNamedActorTrack(_highlightIntroDirector, "最佳角色动作轨道", clone);
            BindCameraTrackRuntime(_highlightIntroDirector, _highlightIntroCameraRig);
        }
    }

    private GameObject SpawnPresentationClone(
        MatchParticipant participant,
        Transform anchor,
        Transform parent,
        Camera labelCamera,
        bool forceRifleIdle,
        bool createNameplate = true)
    {
        if (participant == null || !participant.Info || !anchor)
        {
            return null;
        }
        GameObject placementRoot = new GameObject(
            participant.Info.PlayerName + "_站位根");
        placementRoot.transform.SetParent(parent, false);
        placementRoot.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
        GameObject animationRoot = new GameObject("角色动画容器");
        animationRoot.transform.SetParent(placementRoot.transform, false);
        PlayerPresentationRig rig = PlayerPresentationFacade.CreateThirdPersonRig(
            participant.Info,
            animationRoot.transform,
            participant.Info.PlayerName + "_赛后展示模型");
        if (rig == null || !rig.Root)
        {
            Destroy(placementRoot);
            return null;
        }
        GameObject clone = placementRoot;
        rig.Root.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        rig.Root.transform.localScale = Vector3.one;
        int presentationLayer = LayerMask.NameToLayer("PostGamePresentation");
        if (presentationLayer >= 0)
        {
            SetLayerRecursively(clone.transform, presentationLayer);
        }
        Animator animator = rig.Animator;
        if (animator)
        {
            animator.enabled = true;
            animator.speed = 1f;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind();
            animator.Update(0f);
            if (forceRifleIdle)
            {
                int stateHash = Animator.StringToHash(RifleIdleState);
                if (animator.HasState(0, stateHash))
                {
                    animator.Play(stateHash, 0, UnityEngine.Random.value);
                }
            }
        }
        _spawnedVisuals.Add(clone);
        if (createNameplate)
        {
            _ = SpawnNameplate(
                participant,
                clone.transform,
                labelCamera,
                _visualGeneration);
        }
        return clone;
    }

    private void HideLiveParticipantVisuals()
    {
        RestoreLiveParticipantVisuals();
        _postMatchPresentationActive = true;
        SuppressLiveParticipantVisuals();
    }

    private void SuppressLiveParticipantVisuals()
    {
        if (_savedReplayLocalActor)
        {
            _liveVisibility.Suppress(_savedReplayLocalActor);
        }
        if (_match)
        {
            for (int i = 0; i < _match.Roster.Count; i++)
            {
                MatchParticipant participant = _match.Roster[i];
                if (participant == null || !participant.Info) continue;
                _liveVisibility.Suppress(participant.Info);
            }
        }
        if (LocalPlayerLocator.TryGet(out GameObject localPlayer) && localPlayer &&
            localPlayer.TryGetComponent(out PlayerInfo localInfo) &&
            localInfo != _savedReplayLocalActor)
        {
            _liveVisibility.Suppress(localInfo);
        }
    }

    private void RestoreLiveParticipantVisuals()
    {
        _liveVisibility.Restore();
    }

    private async Task ConfigureVictoryWeaponAsync(
        MatchParticipant participant,
        GameObject clone)
    {
        ResourceScope resources = _visualResources;
        int generation = _visualGeneration;
        string weaponId = await ResolveVictoryWeaponAsync(resources);
        if (!this || generation != _visualGeneration || !clone ||
            resources.IsDisposed || string.IsNullOrWhiteSpace(weaponId)) return;
        Animator animator = clone.GetComponentInChildren<Animator>(true);
        Transform weaponMount = PlayerPresentationFacade.CreateThirdPersonWeaponMount(
            participant.Info,
            animator,
            "赛后第三人称武器挂点");
        if (!weaponMount) return;

        WeaponDefinitionSO weapon = await resources.LoadAsync<WeaponDefinitionSO>(weaponId);
        if (!weapon || !this || generation != _visualGeneration || !weaponMount) return;
        string modelId = weapon.Resources.WorldModelPrefabResourceId;
        WeaponIkData pose = weapon.Ik;
        if (string.IsNullOrWhiteSpace(modelId))
        {
            resources.Release<WeaponDefinitionSO>(weaponId);
            return;
        }
        GameObject model = await resources.InstantiateAsync(modelId, weaponMount);
        resources.Release<WeaponDefinitionSO>(weaponId);
        if (!model) return;
        model.name = "赛后随机长枪_" + model.name;
        model.transform.localPosition = pose.UseThirdPersonGrip
            ? pose.ThirdPersonGripPosition : pose.WeaponPositionOffset;
        model.transform.localRotation = pose.UseThirdPersonGrip
            ? pose.ThirdPersonGripRotation : pose.WeaponRotationOffset;
        model.transform.localScale = pose.UseThirdPersonGrip
            ? pose.ThirdPersonGripScale : Vector3.one;
        bool isKar98k = string.Equals(
            weaponId, Kar98kResourceId, StringComparison.Ordinal);
        if (isKar98k)
        {
            WeaponBoneVisibilityCtrl[] visibilityControls =
                model.GetComponentsInChildren<WeaponBoneVisibilityCtrl>(true);
            for (int i = 0; i < visibilityControls.Length; i++)
            {
                visibilityControls[i].HideConfiguredBonesNow();
            }
        }
        PlayerPresentationFacade.PrepareExternalVisual(model);
        PlayerPresentationFacade.SetRenderersVisible(model, true);
        if (isKar98k)
        {
            HideVictoryKar98kLooseAmmo(model);
        }
        int presentationLayer = LayerMask.NameToLayer("PostGamePresentation");
        if (presentationLayer >= 0)
        {
            SetLayerRecursively(model.transform, presentationLayer);
        }
        _spawnedVisuals.Add(model);
        int stateHash = Animator.StringToHash(RifleIdleState);
        if (animator && animator.HasState(0, stateHash))
        {
            animator.Play(stateHash, 0, UnityEngine.Random.value);
            animator.Update(0f);
        }
    }

    private static void HideVictoryKar98kLooseAmmo(GameObject model)
    {
        Animator[] weaponAnimators = model.GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < weaponAnimators.Length; i++)
        {
            weaponAnimators[i].enabled = false;
        }
        Transform[] children = model.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            Transform child = children[i];
            if (child == model.transform ||
                !child.name.StartsWith("Cartridge", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            child.gameObject.SetActive(false);
        }
    }

    private async Task<string> ResolveVictoryWeaponAsync(ResourceScope resources)
    {
        WeaponCatalogSO catalog = await resources.LoadAsync<WeaponCatalogSO>("weapon.catalog");
        if (!catalog) return PlayerLoadoutProfile.DefaultPrimaryResourceId;

        List<string> candidates = new List<string>();
        for (int i = 0; i < catalog.WeaponResourceIds.Count; i++)
        {
            string id = catalog.WeaponResourceIds[i];
            WeaponDefinitionSO data = await resources.LoadAsync<WeaponDefinitionSO>(id);
            bool longGun = data && IsVictoryLongGun(data.Basic.Category);
            if (data) resources.Release<WeaponDefinitionSO>(id);
            if (longGun) candidates.Add(id);
        }
        resources.Release<WeaponCatalogSO>("weapon.catalog");
        return candidates.Count > 0
            ? candidates[UnityEngine.Random.Range(0, candidates.Count)]
            : PlayerLoadoutProfile.DefaultPrimaryResourceId;
    }

    private static bool IsVictoryLongGun(WeaponCategory category)
    {
        return category != WeaponCategory.SubmachineGun &&
            category != WeaponCategory.Pistol &&
            category != WeaponCategory.Revolver &&
            category != WeaponCategory.Melee;
    }

    private async Task SpawnNameplate(
        MatchParticipant participant,
        Transform actor,
        Camera labelCamera,
        int generation)
    {
        ResourceScope resources = _visualResources;
        GameObject nameplate = await resources.InstantiateAsync(
            _nameplateResourceId,
            actor);
        if (!this || !nameplate)
        {
            return;
        }
        if (generation != _visualGeneration || !actor)
        {
            if (!resources.ReleaseInstance(nameplate)) Destroy(nameplate);
            return;
        }
        nameplate.transform.localPosition = new Vector3(0f, 2.15f, 0f);
        nameplate.transform.localRotation = Quaternion.identity;
        MatchPostGameNameplate plate = nameplate.GetComponent<MatchPostGameNameplate>();
        if (plate)
        {
            plate.Bind(
                participant.Info ? participant.Info.PlayerName : participant.ConfiguredName,
                _match && _match.IsFriendlyToLocal(participant),
                labelCamera);
        }
        _spawnedVisuals.Add(nameplate);
    }

    private bool CanReusePreparedReplay(MatchReplayClip clip)
    {
        return clip != null && _preparedClip != null &&
            _preparedMatchConfig == _match.Config && _replayRunner != null &&
            _replayPreparation != null && !_replayPreparation.IsFaulted &&
            !_replayPreparation.IsCanceled &&
            _preparedClip.HighlightSlot == clip.HighlightSlot &&
            _preparedClip.HighlightOwnerSlot == clip.HighlightOwnerSlot &&
            _preparedClip.PeakTime == clip.PeakTime &&
            _preparedClip.StartTime == clip.StartTime && _preparedClip.EndTime == clip.EndTime;
    }

    private void BeginReplayPreparation(MatchReplayClip clip)
    {
        _replayRunner?.Dispose();
        _replayRunner = new MatchInputReplayRunner();
        _replayRunner.PreparationFrameBudgetMilliseconds = 16f;
        _preparedClip = clip;
        _replayFailureNotice = null;
        _preparedMatchConfig = _match.Config;
        _replayPreparationStartedAt = Time.realtimeSinceStartup;
        _replayPreparation = PrepareReplayAsync(clip, _replayRunner);
    }

    private async Task PrepareReplayAsync(MatchReplayClip clip, MatchInputReplayRunner runner)
    {
        await Task.Yield();
        if (_stopping || _replayRunner != runner || _preparedClip != clip)
        {
            return;
        }
        try
        {
            await runner.PrepareAsync(clip, _match, _replayCamera);
        }
        catch (Exception exception)
        {
            string stage = runner.PreparationStage;
            double stageMilliseconds = runner.PreparationStageMilliseconds;
            runner.Dispose();
            if (!_stopping && _replayRunner == runner)
            {
                Debug.LogWarning($"操作回放准备失败（阶段 {stage}，耗时 {stageMilliseconds:F0} 毫秒）：" +
                    exception, this);
                SetReplayFailure("回放初始化失败");
                _replayRunner = null;
            }
        }
    }

    private async Task PrepareReplayPlayerCardAsync(MatchReplayClip clip, ResourceScope resources)
    {
        try
        {
            await LoadReplayPlayerCardAsync(clip, resources);
        }
        catch (Exception exception)
        {
            if (!_stopping && resources == _replayCardResources)
            {
                Debug.LogWarning("回放名牌资源加载失败：" + exception.Message, this);
            }
        }
    }

    private void SetReplayFailure(string reason)
    {
        _replayFailureNotice = reason + (_savedReplayActive
            ? "，已返回大厅。" : "，已跳过回放并进入结算。");
    }

    private IEnumerator PlayReplay(MatchReplayClip clip)
    {
        if (!MatchReplaySwitch.Enabled)
        {
            SetReplayFailure("回放系统已关闭");
            CleanupVisuals();
            yield break;
        }
        CleanupStageActors();
        SuppressLiveParticipantVisuals();
        if (_replayPreparation == null)
        {
            BeginReplayPreparation(clip);
        }
        if (_replayRunner != null)
        {
            _replayRunner.PreparationFrameBudgetMilliseconds = 40f;
        }
        while (!_replayPreparation.IsCompleted &&
            Time.realtimeSinceStartup - _replayPreparationStartedAt < _replayPreparationTimeout)
        {
            yield return null;
        }
        if (!_replayPreparation.IsCompleted)
        {
            SetReplayFailure("回放准备超时");
            Debug.LogWarning(
                $"操作回放准备超时，已等待 {Time.realtimeSinceStartup - _replayPreparationStartedAt:F1} 秒；" +
                $"当前阶段 {_replayRunner?.PreparationStage} {_replayRunner?.PreparationStageMilliseconds:F0} 毫秒，" +
                $"世界重建 {_replayRunner?.WorldPreparationMilliseconds:F0} 毫秒，" +
                $"预滚 {_replayRunner?.HiddenPreRollMilliseconds:F0} 毫秒，" +
                $"已执行 {_replayRunner?.ExecutedInstructionCount ?? 0} 条指令。跳过回放并进入结算。",
                this);
            CleanupVisuals();
            yield break;
        }
        if (_replayPreparation.IsFaulted || _replayPreparation.IsCanceled ||
            _replayRunner == null || !_replayRunner.IsReady)
        {
            if (string.IsNullOrEmpty(_replayFailureNotice))
            {
                Debug.LogWarning("操作回放初始化失败：" +
                    (_replayPreparation.Exception?.ToString() ?? "回放准备未完成。"), this);
            }
            SetReplayFailure("回放初始化失败");
            _replayRunner?.Dispose();
            _replayRunner = null;
            CleanupVisuals();
            yield break;
        }
        ActivateExclusiveCamera(_replayRunner.ViewCamera);
        _replayRunner.ActivateView();
        if (_scoreboard)
        {
            _scoreboard.SetPostMatchVisible(false);
        }
        if (_hudGate)
        {
            _hudGate.SetPostMatchMode(false);
        }
        PlayerRequiredEnvironmentCtrl environment =
            FindFirstObjectByType<PlayerRequiredEnvironmentCtrl>(FindObjectsInactive.Include);
        _replayCombatHud = environment
            ? environment.GetComponentInChildren<PlayerCombatHudUI>(true) : null;
        _replayCrosshair = environment
            ? environment.GetComponentInChildren<PlayerCrosshairUI>(true) : null;
        _replayAliveCount = environment
            ? environment.GetComponentInChildren<PlayerAliveCountUI>(true) : null;
        _replayCombatFeedback = environment
            ? environment.GetComponentInChildren<CombatFeedbackCtrl>(true) : null;
        _replayChat = environment
            ? environment.GetComponentInChildren<GameplayChatUI>(true) : null;
        _replayRunner.DamageResolved += HandleReplayDamage;
        _replayRunner.VoicePublished += HandleReplayVoice;
        _replayRunner.SignalPublished += HandleReplaySignal;
        _replaySubtitle?.BeginReplayOverride();
        _replayChat?.BeginReplayOverride();
        _replayCombatHud?.BeginReplayOverride();
        _replayCrosshair?.BeginReplayOverride();
        _replayAliveCount?.BeginReplayOverride();
        _scoreboard?.BeginReplayOverride();
        _replayRunner.PublishCurrentPresentation();
        _ui?.SetReplayHud(false);
        _ui?.SetReplayHeader(true);
        if (_ui)
        {
            _ui.WhiteAlpha = 1f;
            _ui.BlackAlpha = 0f;
            _replayRevealStartedAt = Time.unscaledTime;
        }

        float elapsed = 0f;
        float duration = Mathf.Min(MatchHighlightConfig.FixedReplayDuration, clip.Duration);
        while (elapsed < duration && _replayRunner != null && _replayRunner.IsReady)
        {
            if (!MatchReplaySwitch.Enabled)
            {
                SetReplayFailure("回放系统已关闭");
                Debug.Log("游戏内回放系统已关闭，停止当前回放。", this);
                _replayRunner.Dispose();
                break;
            }
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            Task advance = _replayRunner.AdvanceToAsync(
                Math.Min(clip.StartTime + elapsed, clip.EndTime));
            float advanceDeadline = Time.realtimeSinceStartup + _replayPreparationTimeout;
            while (!advance.IsCompleted && Time.realtimeSinceStartup < advanceDeadline)
            {
                yield return null;
            }
            if (!advance.IsCompleted)
            {
                SetReplayFailure("回放播放超时");
                Debug.LogWarning(
                    $"操作回放播放超时：进度 {elapsed:F2}/{duration:F2} 秒，" +
                    $"已执行 {_replayRunner.ExecutedInstructionCount} 条指令。进入结算。",
                    this);
                _replayRunner.Dispose();
                break;
            }
            if (advance.IsFaulted || advance.IsCanceled)
            {
                SetReplayFailure("回放播放失败");
                Debug.LogWarning("操作回放执行失败：" + advance.Exception, this);
                break;
            }
            MatchReplayFrame view = _replayRunner.CaptureView();
            MatchReplayActorFrame actor = null;
            for (int i = 0; i < view.Actors.Count; i++)
            {
                if (view.Actors[i].Slot == clip.HighlightSlot)
                {
                    actor = view.Actors[i];
                    break;
                }
            }
            if (actor != null)
            {
                _ui?.UpdateReplayHud(actor, view, clip.HighlightPlayerName);
                _replayCombatHud?.ApplyReplaySnapshot(actor);
                _replayCrosshair?.ApplyReplaySnapshot(actor, _replayRunner.ViewCamera);
            }
            _replayAliveCount?.ApplyReplaySnapshot(view.FriendlyAlive, view.HostileAlive);
            _scoreboard?.ApplyReplaySnapshot(view);
            _replayChat?.ApplyReplayTime(_replayRunner.Time);
            yield return null;
        }
    }

    private void EndReplayPresentation()
    {
        _replayCombatHud?.EndReplayOverride();
        _replayCrosshair?.EndReplayOverride();
        _replayAliveCount?.EndReplayOverride();
        _scoreboard?.EndReplayOverride();
        _replayChat?.EndReplayOverride();
        _replayChat = null;
        if (_replaySubtitle)
        {
            _replaySubtitle.EndReplayOverride();
            _replaySubtitle.SetPostMatchSuppressed(true);
        }
        _replayCombatHud = null;
        _replayCrosshair = null;
        _replayAliveCount = null;
        _replayCombatFeedback = null;
        if (_replayRunner != null)
        {
            _replayRunner.DamageResolved -= HandleReplayDamage;
            _replayRunner.VoicePublished -= HandleReplayVoice;
            _replayRunner.SignalPublished -= HandleReplaySignal;
        }
        _replayRunner?.Dispose();
        _replayRunner = null;
        if (_hudGate)
        {
            _hudGate.SetPostMatchMode(true);
        }
        _ui?.SetReplayHeader(false);
    }

    private void HandleReplayDamage(DamageResult result)
    {
        if (_replayRunner != null && _replayCombatFeedback)
        {
            _replayCombatFeedback.PresentSimulationDamage(result, _replayRunner.Viewer);
        }
    }

    private void HandleReplayVoice(PlayerInfo speaker, string text, float duration)
    {
        if (_replayRunner != null && speaker)
        {
            _replaySubtitle?.ShowReplay(speaker.PlayerName, text,
                speaker == _replayRunner.Viewer, duration);
        }
    }

    private void HandleReplaySignal(SignalMessage message)
    {
        if (_replayRunner != null && message != null)
        {
            _replayChat?.ShowReplaySignalNotice(message.Notice, message.MatchCreatedAt);
        }
    }

    private async Task LoadReplayPlayerCardAsync(MatchReplayClip clip, ResourceScope resources)
    {
        MatchParticipant owner = FindParticipant(clip.HighlightOwnerSlot);
        PlayerCharacterModelCtrl ownerModels = owner != null && owner.Info
            ? owner.Info.GetComponent<PlayerCharacterModelCtrl>() : null;
        string modelId = ownerModels ? ownerModels.CurrentModelId
            : owner != null ? owner.ConfiguredModelId : string.Empty;
        string fallback = modelId == "character.miyabi" ? "雅" : "?";
        _ui?.SetReplayPlayerCard(
            clip.HighlightPlayerName,
            clip.FinalKills,
            clip.FinalDeaths,
            clip.FinalAssists,
            null,
            fallback);

        if (owner != null && !owner.IsAI &&
            PlayerAvatarLocalImage.IsImportedAvatar(owner.AvatarId))
        {
            Sprite importedPortrait = PlayerAvatarLocalImage.ResolveImportedSprite(
                owner.AvatarId, owner.ParticipantId, owner.IsLocalPlayer);
            if (importedPortrait)
            {
                _ui?.SetReplayPlayerCard(
                    clip.HighlightPlayerName,
                    clip.FinalKills,
                    clip.FinalDeaths,
                    clip.FinalAssists,
                    importedPortrait,
                    fallback);
                return;
            }
        }

        string portraitId = string.Empty;
        if (owner != null && !owner.IsAI && !string.IsNullOrWhiteSpace(owner.AvatarId))
        {
            PlayerAvatarCatalogSO avatars = await resources
                .LoadAsync<PlayerAvatarCatalogSO>(PlayerAvatarCatalogSO.ResourceId);
            if (_stopping || resources != _replayCardResources) return;
            if (avatars) portraitId = avatars.FindResourceId(owner.AvatarId, modelId);
            resources.Release<PlayerAvatarCatalogSO>(PlayerAvatarCatalogSO.ResourceId);
        }
        if (string.IsNullOrWhiteSpace(portraitId))
        {
            MatchReplayPortraitCatalogSO catalog = await resources
                .LoadAsync<MatchReplayPortraitCatalogSO>(_replayPortraitCatalogResourceId);
            if (_stopping || resources != _replayCardResources || !catalog) return;
            portraitId = catalog.FindResourceId(modelId);
            resources.Release<MatchReplayPortraitCatalogSO>(_replayPortraitCatalogResourceId);
        }
        if (string.IsNullOrWhiteSpace(portraitId))
        {
            return;
        }
        Sprite portrait = await resources.LoadAsync<Sprite>(portraitId);
        if (_stopping || resources != _replayCardResources || !portrait)
        {
            return;
        }
        _ui?.SetReplayPlayerCard(
            clip.HighlightPlayerName,
            clip.FinalKills,
            clip.FinalDeaths,
            clip.FinalAssists,
            portrait,
            fallback);
    }

    private IEnumerator ShowHighlightTitle(
        string playerName,
        PlayableDirector director,
        float fallbackDuration,
        MatchReplayKind kind = MatchReplayKind.MatchBest)
    {
        float duration = GetPlayableDuration(director, fallbackDuration);
        float elapsed = director && director.playableAsset
            ? (float)director.time : 0f;
        if (!_ui)
        {
            while (elapsed < duration)
            {
                yield return null;
                elapsed = director && director.playableAsset
                    ? (float)director.time : elapsed + Time.unscaledDeltaTime;
            }
            yield break;
        }
        _ui.SetHighlightTitle(playerName, true, kind);
        float enterDuration = Mathf.Min(0.35f, duration * 0.25f);
        float exitDuration = Mathf.Min(1f, Mathf.Max(0f, duration - enterDuration));
        float exitStartsAt = Mathf.Max(enterDuration, duration - exitDuration);
        while (elapsed < duration)
        {
            if (elapsed < enterDuration)
            {
                float enterProgress = enterDuration > 0f ? elapsed / enterDuration : 1f;
                _ui.SetHighlightTitlePosition(enterProgress);
            }
            else if (elapsed >= exitStartsAt)
            {
                float exitProgress = exitDuration > 0f
                    ? (elapsed - exitStartsAt) / exitDuration
                    : 1f;
                _ui.SetHighlightTitleExitPosition(exitProgress);
            }
            else
            {
                _ui.SetHighlightTitlePosition(1f);
            }
            yield return null;
            elapsed = director && director.playableAsset
                ? (float)director.time : elapsed + Time.unscaledDeltaTime;
        }
        _ui.SetHighlightTitle(playerName, false, kind);
    }

    private IEnumerator FadeBlack(float target, float duration)
    {
        if (!_ui)
        {
            yield return new WaitForSecondsRealtime(duration);
            yield break;
        }
        float start = _ui.BlackAlpha;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            _ui.BlackAlpha = Mathf.Lerp(start, target, elapsed / duration);
            yield return null;
        }
        _ui.BlackAlpha = target;
    }

    private IEnumerator WaitForDirector(PlayableDirector director, float fallback)
    {
        float duration = GetDirectorDuration(director, fallback);
        if (duration > 0f)
        {
            yield return new WaitForSecondsRealtime(duration);
        }
    }

    private void ReturnToLobby()
    {
        if (!_returning)
        {
            StartCoroutine(ReturnToLobbyRoutine());
        }
    }

    private IEnumerator ReturnToLobbyRoutine()
    {
        _returning = true;
        Task historySave = _match ? _match.MatchHistorySaveTask : null;
        while (historySave != null && !historySave.IsCompleted)
        {
            yield return null;
        }
        string notice = _replayFailureNotice;
        NetworkMgr network = NetworkMgr.Existing;
        if (network != null && network.IsOnline)
        {
            NetworkRoomLifecycle lifecycle =
                network.GetComponent<NetworkRoomLifecycle>();
            if (lifecycle)
            {
                lifecycle.ReturnToOwnLobby();
            }
            else
            {
                network.ReturnToOffline();
            }
            if (!string.IsNullOrEmpty(notice)) WordNote.ShowTransient(notice, 3f);
            yield break;
        }
        if (!SceneTransitionService.LoadScene(_lobbySceneResourceId,
            onRevealed: () =>
            {
                if (!string.IsNullOrEmpty(notice)) WordNote.ShowTransient(notice, 3f);
            },
            onFailed: exception =>
            {
                if (this)
                {
                    FinishVideoExport(true);
                    _returning = false;
                }
                WordNote.ShowTransient("返回大厅失败，请重试。", 3f);
            },
            onCovered: _videoRecorder && _videoRecorder.IsRecording
                ? (Action)(() => FinishVideoExport()) : null))
        {
            FinishVideoExport(true);
            _returning = false;
            Debug.LogWarning("返回大厅未能启动场景加载，可再次点击重试。", this);
            WordNote.ShowTransient("暂时无法返回大厅，请重试。", 3f);
        }
        yield break;
    }

    private List<MatchParticipant> GetWinners(int winningTeam)
    {
        List<MatchParticipant> winners = new List<MatchParticipant>();
        bool solo = _match.Config != null && _match.Config.Mode &&
            _match.Config.Mode.Kind == ModeKind.Solo;
        if (solo)
        {
            MatchParticipant winner = null;
            for (int i = 0; i < _match.Roster.Count; i++)
            {
                MatchParticipant candidate = _match.Roster[i];
                if (winner == null || candidate.Score > winner.Score ||
                    candidate.Score == winner.Score && candidate.Kills > winner.Kills)
                {
                    winner = candidate;
                }
            }
            if (winner != null)
            {
                winners.Add(winner);
            }
            return winners;
        }

        for (int i = 0; i < _match.Roster.Count; i++)
        {
            if (_match.Roster[i].Team == winningTeam)
            {
                winners.Add(_match.Roster[i]);
            }
        }
        return winners;
    }

    private MatchParticipant FindParticipant(int slot)
    {
        if (_savedReplayActive && _savedReplayParticipants.TryGetValue(slot,
            out MatchParticipant savedParticipant)) return savedParticipant;
        if (!_match)
        {
            return null;
        }
        for (int i = 0; i < _match.Roster.Count; i++)
        {
            if (_match.Roster[i].Slot == slot)
            {
                return _match.Roster[i];
            }
        }
        return null;
    }

    private void SetStageVisible(bool victory, bool intro, bool replay)
    {
        if (_victoryRoot) _victoryRoot.SetActive(victory);
        if (_highlightIntroRoot) _highlightIntroRoot.SetActive(intro);
        if (_replayRoot) _replayRoot.SetActive(replay);
        if (_victoryCamera) _victoryCamera.enabled = false;
        if (_highlightIntroCamera) _highlightIntroCamera.enabled = false;
        if (_replayCamera) _replayCamera.enabled = false;
        if (_resultCamera)
        {
            _resultCamera.enabled = false;
            if (!victory && !intro && !replay) _resultCamera.gameObject.SetActive(false);
        }
    }

    private void ActivateExclusiveCamera(Camera camera)
    {
        Camera[] cameras = FindObjectsByType<Camera>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        for (int i = 0; i < cameras.Length; i++)
        {
            cameras[i].enabled = cameras[i] == camera;
            AudioListener listener = cameras[i].GetComponent<AudioListener>();
            if (listener)
            {
                listener.enabled = cameras[i] == camera;
            }
        }
    }

    private void CaptureGameplayCameras()
    {
        _cameraStates.Clear();
        Camera[] cameras = FindObjectsByType<Camera>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera current = cameras[i];
            if (!current || current == _victoryCamera ||
                current == _highlightIntroCamera || current == _replayCamera ||
                current == _resultCamera)
            {
                continue;
            }
            AudioListener listener = current.GetComponent<AudioListener>();
            _cameraStates.Add(new CameraState
            {
                Camera = current,
                CameraEnabled = current.enabled,
                Listener = listener,
                ListenerEnabled = listener && listener.enabled
            });
        }
    }

    private void RestoreGameplayCameras()
    {
        for (int i = 0; i < _cameraStates.Count; i++)
        {
            CameraState state = _cameraStates[i];
            if (state.Camera) state.Camera.enabled = state.CameraEnabled;
            if (state.Listener) state.Listener.enabled = state.ListenerEnabled;
        }
        _cameraStates.Clear();
    }

    private void EnableFinalScoreboard()
    {
        ScoreboardUI scoreboard = _scoreboard ? _scoreboard :
            FindFirstObjectByType<ScoreboardUI>(FindObjectsInactive.Include);
        if (scoreboard)
        {
            scoreboard.EnablePostMatchScoreboard(_ui ? _ui.ScoreboardRoot : null);
        }
    }

    private static void PlayDirector(PlayableDirector director)
    {
        if (!director || !director.playableAsset)
        {
            return;
        }
        director.time = 0d;
        director.Play();
    }

    private void BindVictoryActorTracks()
    {
        for (int i = 0; i < _victoryPresentationActors.Count; i++)
        {
            BindNamedActorTrack(
                _victoryDirector,
                "胜利角色" + (i + 1) + "动作轨道",
                _victoryPresentationActors[i]);
        }
    }

    private static void BindNamedActorTrack(
        PlayableDirector director,
        string trackName,
        GameObject actor)
    {
        if (!director || !director.playableAsset || !actor)
        {
            return;
        }
        Animator animator = actor.GetComponentInChildren<Animator>(true);
        foreach (PlayableBinding output in director.playableAsset.outputs)
        {
            if (output.sourceObject is AnimationTrack track && track.name == trackName)
            {
                director.SetGenericBinding(track, animator ? animator : actor);
                return;
            }
        }
    }

    private static void BindLegacyCameraAnimationTrackRuntime(
        PlayableDirector director,
        Transform target)
    {
        if (!director || !director.playableAsset || !target) return;
        foreach (PlayableBinding output in director.playableAsset.outputs)
        {
            if (output.sourceObject is AnimationTrack track &&
                track.name.IndexOf("镜头", StringComparison.Ordinal) >= 0)
            {
                director.SetGenericBinding(track, target);
                return;
            }
        }
    }

    private static void BindCameraTrackRuntime(
        PlayableDirector director,
        TimelineCamRig rig)
    {
        if (!director || !director.playableAsset || !rig)
        {
            return;
        }
        foreach (PlayableBinding output in director.playableAsset.outputs)
        {
            if (output.sourceObject is CameraTimelineTrack track)
            {
                director.SetGenericBinding(track, rig);
            }
        }
    }

    private static void ConfigurePresentationCameraCulling(Camera camera)
    {
        if (!camera)
        {
            return;
        }
        int thirdPersonLayer = LayerMask.NameToLayer("ThirdPersonBody");
        int firstPersonLayer = LayerMask.NameToLayer("FirstPersonArms");
        if (thirdPersonLayer >= 0)
        {
            camera.cullingMask &= ~(1 << thirdPersonLayer);
        }
        if (firstPersonLayer >= 0)
        {
            camera.cullingMask &= ~(1 << firstPersonLayer);
        }
    }

    private static float GetDirectorDuration(PlayableDirector director, float fallback)
    {
        return Mathf.Max(Mathf.Max(0f, fallback), GetPlayableDuration(director, 0f));
    }

    private static float GetPlayableDuration(PlayableDirector director, float fallback)
    {
        if (director && director.playableAsset)
        {
            double duration = director.playableAsset is TimelineAsset timeline
                ? timeline.duration : director.duration;
            if (!double.IsNaN(duration) && !double.IsInfinity(duration) &&
                duration > 0.05d)
            {
                return (float)duration;
            }
        }
        return Mathf.Max(0f, fallback);
    }

    private static void Shuffle(List<MatchParticipant> participants)
    {
        for (int i = participants.Count - 1; i > 0; i--)
        {
            int swap = UnityEngine.Random.Range(0, i + 1);
            MatchParticipant value = participants[i];
            participants[i] = participants[swap];
            participants[swap] = value;
        }
    }

    private List<Transform> GetCenteredVictorySlots(int requestedCount)
    {
        List<Transform> valid = new List<Transform>();
        for (int i = 0; i < _victorySlots.Length; i++)
        {
            if (_victorySlots[i]) valid.Add(_victorySlots[i]);
        }
        valid.Sort((a, b) => a.localPosition.x.CompareTo(b.localPosition.x));
        int count = Mathf.Clamp(requestedCount, 0, valid.Count);
        if (count == 0 || count == valid.Count) return valid;

        float centerX = (valid[0].localPosition.x +
            valid[valid.Count - 1].localPosition.x) * 0.5f;
        List<Transform> left = valid.FindAll(slot => slot.localPosition.x < centerX);
        List<Transform> right = valid.FindAll(slot => slot.localPosition.x > centerX);
        left.Sort((a, b) => b.localPosition.x.CompareTo(a.localPosition.x));
        right.Sort((a, b) => a.localPosition.x.CompareTo(b.localPosition.x));
        Transform center = valid[0];
        for (int i = 1; i < valid.Count; i++)
        {
            if (Mathf.Abs(valid[i].localPosition.x - centerX) <
                Mathf.Abs(center.localPosition.x - centerX))
            {
                center = valid[i];
            }
        }

        List<Transform> selected = new List<Transform>(count);
        if ((count & 1) != 0) selected.Add(center);
        int pair = 0;
        while (selected.Count < count && (pair < left.Count || pair < right.Count))
        {
            if (pair < left.Count && selected.Count < count) selected.Add(left[pair]);
            if (pair < right.Count && selected.Count < count) selected.Add(right[pair]);
            pair++;
        }
        for (int i = 0; i < valid.Count && selected.Count < count; i++)
        {
            if (!selected.Contains(valid[i])) selected.Add(valid[i]);
        }
        selected.Sort((a, b) => a.localPosition.x.CompareTo(b.localPosition.x));
        return selected;
    }

    private void CleanupVisuals()
    {
        _replayRevealStartedAt = -1f;
        if (_ui) _ui.WhiteAlpha = 0f;
        _replayChat?.EndReplayOverride();
        _replayChat = null;
        ReleaseReplayPreparation();
        CleanupStageActors();
        _postMatchPresentationActive = false;
        RestoreLiveParticipantVisuals();
    }

    private void ReleaseReplayPreparation()
    {
        if (_replayRunner != null)
        {
            _replayRunner.DamageResolved -= HandleReplayDamage;
            _replayRunner.VoicePublished -= HandleReplayVoice;
            _replayRunner.SignalPublished -= HandleReplaySignal;
        }
        _replayRunner?.Dispose();
        _replayRunner = null;
        _replayPreparation = null;
        _preparedClip = null;
        _preparedMatchConfig = null;
        _replayCardResources?.Dispose();
        _replayCardResources = null;
    }

    private void CleanupStageActors()
    {
        _visualGeneration++;
        for (int i = _spawnedVisuals.Count - 1; i >= 0; i--)
        {
            GameObject visual = _spawnedVisuals[i];
            if (!visual)
            {
                continue;
            }
            if (_visualResources == null || !_visualResources.ReleaseInstance(visual))
            {
                Destroy(visual);
            }
        }
        _spawnedVisuals.Clear();
        _victoryPresentationActors.Clear();
        _visualResources?.Dispose();
        if (!_stopping)
        {
            _visualResources = new ResourceScope(ResourceMgr.instance);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.75f, 1f, 0.8f);
        if (_victorySlots != null)
        {
            for (int i = 0; i < _victorySlots.Length; i++)
            {
                if (!_victorySlots[i]) continue;
                Gizmos.DrawWireSphere(_victorySlots[i].position, 0.25f);
                Gizmos.DrawRay(_victorySlots[i].position, _victorySlots[i].forward);
            }
        }
        Gizmos.color = new Color(1f, 0.78f, 0.12f, 0.9f);
        if (_highlightHeroAnchor)
        {
            Gizmos.DrawWireCube(_highlightHeroAnchor.position, new Vector3(0.5f, 1.8f, 0.5f));
            Gizmos.DrawRay(_highlightHeroAnchor.position, _highlightHeroAnchor.forward);
        }
    }

    private readonly Dictionary<int, MatchParticipant> _savedReplayParticipants =
        new Dictionary<int, MatchParticipant>();
    private bool _savedReplayActive;
    private bool _savedReplayIntroPrepared;
    private MatchReplayClip _savedReplayClip;
    private PlayerInfo _savedReplayLocalActor;
    private ReplayVideoRecorder _videoRecorder;
    private Action<string> _videoExportCompleted;

    public bool IsSavedReplayActive { get { return _savedReplayActive; } }
    public bool IsSavedReplayReady
    {
        get { return _savedReplayActive && _replayRunner != null && _replayRunner.IsReady; }
    }

    public async Task PrepareSavedReplayAsync(MatchReplayClip clip)
    {
        if (!MatchReplaySwitch.Enabled)
            throw new InvalidOperationException("游戏内回放系统已关闭。");
        if (clip == null || !clip.IsValid)
            throw new ArgumentException("回放数据不完整。", nameof(clip));
        _savedReplayActive = true;
        _savedReplayIntroPrepared = false;
        _postMatchPresentationActive = true;
        _savedReplayClip = clip;
        BindMatch();
        CleanupStageActors();
        CaptureGameplayCameras();
        LocalPlayerLocator.TryGet(out GameObject localPlayer);
        _resultModal = new GameplayModalSession(this, localPlayer);
        _resultModal.Acquire();
        if (localPlayer && localPlayer.TryGetComponent(out PlayerInfo localInfo))
        {
            _savedReplayLocalActor = localInfo;
            _liveVisibility.Suppress(localInfo);
        }
        _hudGate = FindFirstObjectByType<MatchHudPresentationGate>(FindObjectsInactive.Include);
        if (_hudGate) _hudGate.SetPostMatchMode(true);
        _scoreboard = FindFirstObjectByType<ScoreboardUI>(FindObjectsInactive.Include);
        if (_scoreboard) _scoreboard.SetPostMatchCinematic(true);
        _replaySubtitle = FindFirstObjectByType<CombatVoiceSubtitleUI>(FindObjectsInactive.Include);
        _replaySubtitle?.SetPostMatchSuppressed(true);
        _ui?.SetMatchEndVisible(false);
        _ui?.SetResultVisible(false);
        _ui?.SetReplayHud(false);
        _ui?.SetReplayHeader(false);
        if (_ui) { _ui.BlackAlpha = 0f; _ui.WhiteAlpha = 0f; }
        BeginReplayPreparation(clip);
        Task completed = await Task.WhenAny(_replayPreparation, Task.Delay(120000));
        if (!this || _stopping) throw new OperationCanceledException();
        if (completed != _replayPreparation || _replayRunner == null || !_replayRunner.IsReady)
        {
            ReleaseReplayPreparation();
            throw new InvalidOperationException("回放世界未能准备完成。");
        }
        await _replayPreparation;
        _savedReplayParticipants.Clear();
        foreach (MatchReplayActorBootstrap actor in clip.Bootstraps[0].Actors)
        {
            MatchSlotConfig slot = new MatchSlotConfig(actor.Slot, actor.Team,
                actor.PlayerName, false, actor.Slot == clip.HighlightOwnerSlot,
                actor.ModelId);
            if (slot.IsLocalPlayer && _match)
            {
                MatchParticipant matchParticipant = _match.GetParticipantBySlot(actor.Slot);
                if (matchParticipant != null) slot.SetAvatarId(matchParticipant.AvatarId);
            }
            MatchParticipant participant = new MatchParticipant(slot);
            PlayerInfo info = _replayRunner.GetActorInfo(actor.Slot);
            participant.Bind(info, info ? info.GetComponent<CharacterHealth>() : null);
            _savedReplayParticipants[actor.Slot] = participant;
        }
        _replayCardResources?.Dispose();
        _replayCardResources = new ResourceScope(ResourceMgr.instance);
        await PrepareReplayPlayerCardAsync(clip, _replayCardResources);
        SetStageVisible(false, true, false);
        SpawnHighlightHero(clip.HighlightOwnerSlot);
        ActivateExclusiveCamera(_highlightIntroCamera);
        _savedReplayIntroPrepared = PrepareDirectorAtStart(_highlightIntroDirector);
        await Task.Yield();
        if (!this || _stopping) throw new OperationCanceledException();
        if (_savedReplayIntroPrepared)
        {
            _highlightIntroDirector.Evaluate();
            _highlightIntroDirector.Pause();
            _savedReplayIntroPrepared = _highlightIntroDirector.playableGraph.IsValid() &&
                _highlightIntroDirector.state == PlayState.Paused &&
                Math.Abs(_highlightIntroDirector.time) < 0.0001d;
        }
    }

    private static bool PrepareDirectorAtStart(PlayableDirector director)
    {
        if (!director || !director.playableAsset) return false;
        director.Stop();
        director.time = 0d;
        director.Evaluate();
        director.Pause();
        return director.playableGraph.IsValid() && director.state == PlayState.Paused &&
            Math.Abs(director.time) < 0.0001d;
    }

    public void PlayPreparedSavedReplay(string videoPath = null,
        Action<string> videoExportCompleted = null)
    {
        if (!MatchReplaySwitch.Enabled) return;
        if (!IsSavedReplayReady || _sequence != null || _returning) return;
        _videoExportCompleted = videoExportCompleted;
        if (!string.IsNullOrWhiteSpace(videoPath))
        {
            try
            {
                _videoRecorder = gameObject.AddComponent<ReplayVideoRecorder>();
                _videoRecorder.Begin(videoPath, ReplayWhiteFadeDuration);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("无法开始导出视频：" + exception.Message, this);
                WordNote.ShowTransient("无法开始导出视频，请检查下载目录。", 3f);
                if (_videoRecorder) Destroy(_videoRecorder);
                _videoRecorder = null;
            }
        }
        _sequence = StartCoroutine(RunSavedReplay());
    }

    private IEnumerator RunSavedReplay()
    {
        if (_savedReplayIntroPrepared && _highlightIntroDirector)
        {
            _savedReplayIntroPrepared = false;
            _highlightIntroDirector.Play();
        }
        else
        {
            PlayDirector(_highlightIntroDirector);
        }
        yield return ShowHighlightTitle(_savedReplayClip.HighlightPlayerName,
            _highlightIntroDirector, 6f, _savedReplayClip.Kind);
        yield return FadeBlack(1f, _fastFadeDuration);
        SetStageVisible(false, false, true);
        yield return PlayReplay(_savedReplayClip);
        if (!string.IsNullOrEmpty(_replayFailureNotice)) FinishVideoExport(true);
        _sequence = null;
        ReturnToLobby();
    }

    private void UpdateSavedReplayInput()
    {
        if (_returning || !InputMgr.instance ||
            InputMgr.instance.BindingService != null && InputMgr.instance.BindingService.IsRebinding)
            return;
        if (!InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings)) return;
        if (_sequence != null) StopCoroutine(_sequence);
        _sequence = null;
        FinishVideoExport(true);
        ReturnToLobby();
    }

    private void FinishVideoExport(bool cancel = false)
    {
        if (!_videoRecorder)
        {
            _videoExportCompleted = null;
            return;
        }
        string outputPath = _videoRecorder.OutputPath;
        if (cancel) _videoRecorder.Cancel();
        else _videoRecorder.Finish();
        Action<string> completed = _videoExportCompleted;
        _videoExportCompleted = null;
        if (!cancel && !string.IsNullOrWhiteSpace(outputPath) && File.Exists(outputPath))
        {
            try { completed?.Invoke(outputPath); }
            catch (Exception exception)
            {
                Debug.LogWarning("无法登记回放视频：" + exception.Message, this);
            }
        }
        Destroy(_videoRecorder);
        _videoRecorder = null;
    }

}
