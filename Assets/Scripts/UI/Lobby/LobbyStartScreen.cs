using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using UnityEngine.UI;

[DisallowMultipleComponent]
[DefaultExecutionOrder(100)]
public sealed class LobbyStartScreen : MonoBehaviour
{
    [Header("开始界面")]
    [SerializeField, InspectorName("游戏名称")] private string _gameTitle = "Fading Zone";
    [SerializeField] private CanvasGroup _menuGroup;
    [SerializeField] private TMP_Text _title;
    [SerializeField] private Button _startButton;
    [SerializeField] private Button _settingsButton;
    [SerializeField] private Button _quitButton;
    [Header("展示容器")]
    [SerializeField, InspectorName("展示物体根节点")] private GameObject _presentationRoot;
    [SerializeField, InspectorName("玩家展示站位")] private Transform _playerAnchor;
    [SerializeField, InspectorName("展示相机")] private Camera _presentationCamera;
    [SerializeField, InspectorName("Timeline 机位")] private Transform _cameraPose;
    [SerializeField, InspectorName("待机 Timeline")] private PlayableDirector _idleDirector;
    [SerializeField, ResourceId(typeof(TimelineAsset)), InspectorName("待机 Timeline 资源 ID")]
    private string _idleTimelineResourceId = "animation.lobby.timeline.idle";
    [SerializeField, InspectorName("玩家待机动画轨道名")]
    private string _idlePlayerAnimationTrackName = "玩家 · 随机靠墙待机";
    [NonSerialized] private AnimationTrack _idlePlayerAnimationTrack;
    [SerializeField, InspectorName("开始 Timeline")] private PlayableDirector _startDirector;
    [SerializeField, ResourceId(typeof(TimelineAsset)), InspectorName("开始 Timeline 资源 ID")]
    private string _startTimelineResourceId = "animation.lobby.timeline.enter";
    [SerializeField, InspectorName("玩家起身动画轨道名")]
    private string _playerAnimationTrackName = "玩家 · 起身";
    [NonSerialized] private AnimationTrack _playerAnimationTrack;
    [Header("随机待机")]
    [SerializeField, ResourceId(typeof(AnimationClip)), InspectorName("候选待机动作资源 ID")]
    private string[] _idleClipResourceIds = Array.Empty<string>();
    [NonSerialized] private AnimationClip[] _idleClips = Array.Empty<AnimationClip>();
    [Header("进入大厅")]
    [SerializeField, InspectorName("大厅加载遮罩")] private SceneTransitionView _entryLoadingView;
    [SerializeField, ResourceId(typeof(AudioClip)), InspectorName("大厅音乐资源 ID")]
    private string _lobbyMusicResourceId = "";
    [SerializeField, Min(0f), InspectorName("标题按钮渐隐时间")] private float _fadeDuration = 0.8f;

    private static bool _shownThisSession;
    private readonly Dictionary<Behaviour, bool> _pausedBehaviours = new Dictionary<Behaviour, bool>();
    private readonly Dictionary<Canvas, bool> _hiddenCanvases = new Dictionary<Canvas, bool>();
    private readonly Dictionary<GraphicRaycaster, bool> _hiddenRaycasters = new Dictionary<GraphicRaycaster, bool>();
    private GameplayModalSession _modal;
    private LobbyStartIdleAnimation _idleAnimation;
    private GameObject _player;
    private Animator _animator;
    private Camera _gameplayCamera;
    private LobbyPlayerCameraCtrl _cameraController;
    private bool _gameplayCameraEnabled;
    private bool _applyRootMotion;
    private Vector3 _originalPosition;
    private Quaternion _originalRotation;
    private Vector3 _modelLocalPosition;
    private Quaternion _modelLocalRotation;
    private bool _ownsSession;
    private bool _showStartScreen;
    private bool _ready;
    private bool _transitioning;
    private bool _openingSettings;
    private PauseSettingsMenuUI _settingsMenu;
    private ResourceScope _presentationResourceScope;
    private double _startTime;
    private double _startDuration;
    private float _transitionTime;
    private bool _gameplayRestored;
    private int _gameplayRestoredFrame;
    private Vector3 _gameplayPosition;
    private Quaternion _gameplayRotation;
    private Vector3 _cameraStartPosition;
    private Quaternion _cameraStartRotation;
    private float _cameraStartFieldOfView;
    private Vector3 _cameraTargetPosition;
    private Quaternion _cameraTargetRotation;
    private float _cameraTargetFieldOfView;

    public bool IsOpen => _ownsSession;
    public bool IsReady => _ready;
    public bool IsEntryReady { get; private set; }
    public bool IsEntryLoading { get; private set; }
    public bool IsTransitioning => _transitioning;
    public Animator BoundAnimator => _animator;
    public AnimationClip CurrentIdleClip => _idleAnimation?.CurrentClip;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession()
    {
        _shownThisSession = false;
    }

    private void Awake()
    {
        IsEntryLoading = true;
        if (_entryLoadingView) _entryLoadingView.ShowEntryLoading();
        SetMenuVisible(false);
        if (_presentationRoot) _presentationRoot.SetActive(false);
        if (_presentationCamera) _presentationCamera.enabled = false;
        if (_startButton) _startButton.onClick.AddListener(BeginGame);
        if (_settingsButton) _settingsButton.onClick.AddListener(OpenSettings);
        if (_quitButton) _quitButton.onClick.AddListener(QuitGame);
        _showStartScreen = !_shownThisSession;
        if (_showStartScreen) _shownThisSession = true;
        _ownsSession = true;
        if (!LocalPlayerLocator.TryGet(out _player) || _player.scene != gameObject.scene) _player = null;
        _modal = new GameplayModalSession(this, _player);
        _modal.Acquire();
    }

    private IEnumerator Start()
    {
        if (!_ownsSession) yield break;
        while (!LocalPlayerLocator.TryGet(out _player) || _player.scene != gameObject.scene ||
            !_player.GetComponent<LobbyCharacterModelCtrl>())
        {
            yield return null;
        }
        GameplayModalSession playerModal = new GameplayModalSession(this, _player);
        _modal.Release();
        _modal = playerModal;
        _modal.Acquire();
        LobbyCharacterModelCtrl model = _player.GetComponent<LobbyCharacterModelCtrl>();
        yield return null;
        yield return WaitForEntryAssets(model);
        if (!_showStartScreen || !model || !model.CurrentBodyAnimator ||
            !model.CurrentBodyAnimator.gameObject.activeInHierarchy)
        {
            yield return CompleteEntry();
            Finish(true);
            yield break;
        }
        Task loadTask = LoadPresentationAssetsAsync();
        while (!loadTask.IsCompleted) yield return null;
        if (loadTask.IsFaulted)
        {
            Debug.LogException(loadTask.Exception, this);
            yield return CompleteEntry();
            Finish(true);
            yield break;
        }
        PauseBehaviour(_player.GetComponent<LobbyPlayerMoveCtrl>());
        PauseBehaviour(_player.GetComponent<LobbyPlayerAnimationCtrl>());
        PauseBehaviour(_player.GetComponent<PlayerInteractionCtrl>());
        ConfigureDirector(_idleDirector);
        ConfigureDirector(_startDirector);
        BindPresentationTimeline(_idleDirector, _idlePlayerAnimationTrackName, true);
        BindPresentationTimeline(_startDirector, _playerAnimationTrackName, false);
        if (!_presentationCamera ||
            !_startDirector || !_startDirector.playableAsset || !_menuGroup || !_playerAnimationTrack ||
            !_cameraPose || !_idleDirector || !_idleDirector.playableAsset || !_idlePlayerAnimationTrack)
        {
            Debug.LogError("开始界面的角色、相机、UI 或开始 Timeline 配置不可用。", this);
            yield return CompleteEntry();
            Finish(true);
            yield break;
        }
        _animator = model.CurrentBodyAnimator;
        _modelLocalPosition = _animator.transform.localPosition;
        _modelLocalRotation = _animator.transform.localRotation;
        _applyRootMotion = _animator.applyRootMotion;
        _animator.applyRootMotion = false;
        _originalPosition = _player.transform.position;
        _originalRotation = _player.transform.rotation;
        if (_playerAnchor) MovePlayer(_playerAnchor.position, _playerAnchor.rotation);
        SettlePlayerOnGround();
        _cameraController = _player.GetComponentInChildren<LobbyPlayerCameraCtrl>(true);
        _gameplayCamera = _cameraController ? _cameraController.ViewCamera : null;
        if (!_gameplayCamera)
        {
            Debug.LogError("开始界面未找到正常大厅相机。", this);
            MovePlayer(_originalPosition, _originalRotation);
            yield return CompleteEntry();
            Finish(true);
            yield break;
        }
        _gameplayCameraEnabled = _gameplayCamera.enabled;
        _gameplayCamera.enabled = false;
        foreach (AudioListener listener in _player.GetComponentsInChildren<AudioListener>(true))
            PauseBehaviour(listener);
        if (_presentationRoot) _presentationRoot.SetActive(true);
        _presentationCamera.enabled = true;
        _idleDirector.SetGenericBinding(_idlePlayerAnimationTrack, _animator);
        if (_playerAnimationTrack) _startDirector.SetGenericBinding(_playerAnimationTrack, _animator);
        _idleAnimation = new LobbyStartIdleAnimation(_idleDirector, _idlePlayerAnimationTrack, _idleClips);
        if (!_idleAnimation.CurrentClip)
        {
            Debug.LogError("开始界面的待机 Timeline 中没有可用的候选动作。", this);
            _presentationCamera.enabled = false;
            if (_presentationRoot) _presentationRoot.SetActive(false);
            _gameplayCamera.enabled = _gameplayCameraEnabled;
            MovePlayer(_originalPosition, _originalRotation);
            yield return CompleteEntry();
            Finish(true);
            yield break;
        }
        GameplayEventSystemUtility.Ensure();
        if (_title) _title.text = _gameTitle;
        SetMenuVisible(true);
        HideGameplayUi();
        yield return WaitForEntryAssets(model);
        _ready = true;
        yield return CompleteEntry();
    }

    private async Task LoadPresentationAssetsAsync()
    {
        _presentationResourceScope = new ResourceScope(ResourceMgr.instance);
        if (!string.IsNullOrWhiteSpace(_idleTimelineResourceId))
        {
            TimelineAsset idleTimeline = await _presentationResourceScope
                .LoadAsync<TimelineAsset>(_idleTimelineResourceId);
            if (!idleTimeline) throw new InvalidOperationException("大厅待机 Timeline 地址无效。");
            _idleDirector.playableAsset = idleTimeline;
        }
        if (!string.IsNullOrWhiteSpace(_startTimelineResourceId))
        {
            TimelineAsset startTimeline = await _presentationResourceScope
                .LoadAsync<TimelineAsset>(_startTimelineResourceId);
            if (!startTimeline) throw new InvalidOperationException("大厅起身 Timeline 地址无效。");
            _startDirector.playableAsset = startTimeline;
        }
        List<AnimationClip> clips = new List<AnimationClip>();
        for (int i = 0; i < _idleClipResourceIds.Length; i++)
        {
            string resourceId = _idleClipResourceIds[i];
            if (string.IsNullOrWhiteSpace(resourceId)) continue;
            AnimationClip clip = await _presentationResourceScope.LoadAsync<AnimationClip>(resourceId);
            if (clip) clips.Add(clip);
        }
        if (clips.Count > 0) _idleClips = clips.ToArray();
    }

    private void BindPresentationTimeline(PlayableDirector director, string playerTrackName, bool idle)
    {
        if (!director || !(director.playableAsset is TimelineAsset timeline)) return;
        AnimationTrack playerTrack = null;
        foreach (TrackAsset track in timeline.GetOutputTracks())
        {
            if (!(track is AnimationTrack animationTrack)) continue;
            if (string.Equals(track.name, playerTrackName, StringComparison.Ordinal))
            {
                playerTrack = animationTrack;
            }
            else if (track.name.IndexOf("CameraPose", StringComparison.OrdinalIgnoreCase) >= 0 &&
                _cameraPose && _cameraPose.TryGetComponent(out Animator cameraAnimator))
            {
                director.SetGenericBinding(track, cameraAnimator);
            }
        }
        if (idle) _idlePlayerAnimationTrack = playerTrack;
        else _playerAnimationTrack = playerTrack;
    }

    private IEnumerator WaitForEntryAssets(LobbyCharacterModelCtrl model)
    {
        while (true)
        {
            while (!AreEntryAssetsReady(model)) yield return null;
            yield return null;
            if (AreEntryAssetsReady(model)) yield break;
        }
    }

    private bool AreEntryAssetsReady(LobbyCharacterModelCtrl model)
    {
        if (model && !model.InitialModelLoad.IsCompleted)
        {
            return false;
        }
        bool foundDisplay = false;
        foreach (LobbyLoadoutWeaponDisplay display in FindObjectsByType<LobbyLoadoutWeaponDisplay>(FindObjectsSortMode.None))
        {
            if (!display.isActiveAndEnabled || display.gameObject.scene != gameObject.scene) continue;
            foundDisplay = true;
            if (display.IsLoadingComplete) continue;
            return false;
        }
        if (!foundDisplay)
        {
            return false;
        }
        return true;
    }

    private IEnumerator CompleteEntry()
    {
        if (_menuGroup) _menuGroup.interactable = false;
        IsEntryReady = true;
        if (SceneTransitionService.IsLoading)
        {
            if (_entryLoadingView) _entryLoadingView.HideEntryLoading();
            while (SceneTransitionService.IsLoading) yield return null;
        }
        else if (_entryLoadingView)
        {
            System.Threading.Tasks.Task leaving = _entryLoadingView.FinishEntryLoadingAsync();
            while (!leaving.IsCompleted) yield return null;
            if (leaving.IsFaulted) Debug.LogException(leaving.Exception, this);
        }
        IsEntryLoading = false;
        StartLobbyMusic();
        if (_ready && _menuGroup) _menuGroup.interactable = true;
    }

    private void StartLobbyMusic()
    {
        if (string.IsNullOrWhiteSpace(_lobbyMusicResourceId) || !AudioMgr.instance) return;
        _ = AudioMgr.instance.PlayMusicAsync(_lobbyMusicResourceId, true);
    }

    private void Update()
    {
        if (!_ownsSession) return;
        HideGameplayUi();
        if (!_ready) return;
        float delta = Time.unscaledDeltaTime;
        if (!_transitioning) return;
        _transitionTime += delta;
        _startTime += delta;
        if (_menuGroup) _menuGroup.alpha = 1f - Progress(_transitionTime, _fadeDuration);
    }

    private void LateUpdate()
    {
        if (!_ownsSession || !_ready) return;
        if (!_transitioning)
        {
            _idleAnimation?.Tick(Time.unscaledDeltaTime);
            return;
        }
        if (!_gameplayRestored)
        {
            EvaluateDirector(_startDirector, Math.Min(_startTime, _startDuration));
            if (_startTime >= _startDuration) RestoreGameplayPose();
        }
        float progress = _startDuration <= 0d ? 1f : Mathf.Clamp01((float)(_startTime / _startDuration));
        float blend = progress >= 1f ? 1f : Mathf.Sin(progress * Mathf.PI * 0.5f);
        Transform view = _presentationCamera.transform;
        view.SetPositionAndRotation(
            Vector3.Lerp(_cameraStartPosition, _cameraTargetPosition, blend),
            Quaternion.Slerp(_cameraStartRotation, _cameraTargetRotation, blend));
        _presentationCamera.fieldOfView = Mathf.Lerp(_cameraStartFieldOfView, _cameraTargetFieldOfView, blend);
        if (_gameplayRestored && Time.frameCount > _gameplayRestoredFrame &&
            _transitionTime >= _fadeDuration && _startTime >= _startDuration) Finish(true);
    }

    private void RestoreGameplayPose()
    {
        _startDirector.Stop();
        _animator.applyRootMotion = false;
        _animator.transform.SetLocalPositionAndRotation(_modelLocalPosition, _modelLocalRotation);
        RestoreIdleAnimationPose();
        _animator.applyRootMotion = _applyRootMotion;
        MovePlayer(_gameplayPosition, _gameplayRotation);
        Physics.SyncTransforms();
        _cameraController.RefreshView(true);
        RestoreBehaviour(_player.GetComponent<LobbyPlayerMoveCtrl>());
        RestoreBehaviour(_player.GetComponent<LobbyPlayerAnimationCtrl>());
        _gameplayRestored = true;
        _gameplayRestoredFrame = Time.frameCount;
    }

    private void RestoreIdleAnimationPose()
    {
        if (!_animator || !_animator.runtimeAnimatorController) return;
        int idleState = Animator.StringToHash("Idle");
        if (!_animator.HasState(0, idleState)) return;
        _animator.SetFloat(Animator.StringToHash("MoveX"), 0f);
        _animator.SetFloat(Animator.StringToHash("MoveY"), 0f);
        _animator.SetFloat(Animator.StringToHash("Speed"), 0f);
        _animator.SetBool(Animator.StringToHash("Sprinting"), false);
        float normalizedTime = 0f;
        if (_playerAnimationTrack)
        {
            TimelineClip finalClip = null;
            foreach (TimelineClip clip in _playerAnimationTrack.GetClips())
                if (clip.end >= _startDuration - 0.001d && (finalClip == null || clip.end > finalClip.end))
                    finalClip = clip;
            AnimationPlayableAsset animation = finalClip?.asset as AnimationPlayableAsset;
            AnimationClip source = animation ? animation.clip : null;
            if (source && source.length > 0f && source.name == "Idle")
            {
                double sampledTime = finalClip.clipIn + finalClip.duration * finalClip.timeScale;
                normalizedTime = Mathf.Repeat((float)(sampledTime / source.length), 1f);
            }
        }
        _animator.Play(idleState, 0, normalizedTime);
        _animator.Update(0f);
    }

    public void BeginGame()
    {
        if (!_ownsSession || !_ready || IsEntryLoading || _transitioning || _openingSettings ||
            (_settingsMenu && _settingsMenu.IsOpen)) return;
        _startDuration = _startDirector.duration;
        if (double.IsNaN(_startDuration) || double.IsInfinity(_startDuration) || _startDuration < 0d)
        {
            Debug.LogError("开始 Timeline 的时长必须为有限的非负数。", this);
            Finish(false);
            return;
        }
        _startTime = 0d;
        _transitionTime = 0f;
        _transitioning = true;
        _menuGroup.interactable = false;
        _menuGroup.blocksRaycasts = false;
        _idleAnimation?.Dispose();
        _idleAnimation = null;
        Vector3 position = _presentationCamera.transform.position;
        Quaternion rotation = _presentationCamera.transform.rotation;
        float fieldOfView = _presentationCamera.fieldOfView;
        _cameraStartPosition = position;
        _cameraStartRotation = rotation;
        _cameraStartFieldOfView = fieldOfView;
        if (_idleDirector) _idleDirector.Stop();
        _startDirector.Play();
        EvaluateDirector(_startDirector, 0d);
        PrepareGameplayDestination();
        EvaluateDirector(_startDirector, 0d);
        _presentationCamera.transform.SetPositionAndRotation(position, rotation);
        _presentationCamera.fieldOfView = fieldOfView;
    }

    private void PrepareGameplayDestination()
    {
        Vector3 playerPosition = _player.transform.position;
        Quaternion playerRotation = _player.transform.rotation;
        EvaluateDirector(_startDirector, _startDuration);
        Vector3 modelPosition = _animator.transform.position;
        Quaternion modelRotation = _animator.transform.rotation;
        _animator.transform.SetLocalPositionAndRotation(_modelLocalPosition, _modelLocalRotation);
        Quaternion rotationDelta = modelRotation * Quaternion.Inverse(_animator.transform.rotation);
        Vector3 modelOffset = _animator.transform.position - _player.transform.position;
        MovePlayer(modelPosition - rotationDelta * modelOffset, rotationDelta * playerRotation);
        SettlePlayerOnGround();
        _gameplayPosition = _player.transform.position;
        _gameplayRotation = _player.transform.rotation;
        _cameraController.RefreshView(true);
        _cameraTargetPosition = _gameplayCamera.transform.position;
        _cameraTargetRotation = _gameplayCamera.transform.rotation;
        _cameraTargetFieldOfView = _gameplayCamera.fieldOfView;
        MovePlayer(playerPosition, playerRotation);
        _animator.transform.SetLocalPositionAndRotation(_modelLocalPosition, _modelLocalRotation);
        Physics.SyncTransforms();
    }

    private void SettlePlayerOnGround()
    {
        Physics.SyncTransforms();
        CharacterController controller = _player.GetComponent<CharacterController>();
        if (!controller || !controller.enabled) return;
        float groundProbeDistance = Mathf.Max(controller.skinWidth, 0.001f);
        for (int i = 0; i < 8; i++)
        {
            Vector3 previous = _player.transform.position;
            controller.Move(Vector3.down * groundProbeDistance);
            if (controller.isGrounded && Vector3.Distance(previous, _player.transform.position) < 0.0001f) break;
        }
    }

    private async void OpenSettings()
    {
        if (!_ownsSession || !_ready || IsEntryLoading || _transitioning || _openingSettings) return;
        _openingSettings = true;
        _menuGroup.interactable = false;
        try
        {
            PauseSettingsMenuUI menu = await PauseSettingsMenuBootstrap.GetOrCreateMenuAsync();
            if (!this || !_ownsSession || _transitioning) return;
            _settingsMenu = menu;
            if (!menu || !menu.OpenSettings(_player, HandleSettingsClosed)) HandleSettingsClosed();
        }
        catch (Exception exception)
        {
            if (this) Debug.LogException(exception, this);
            HandleSettingsClosed();
        }
        finally
        {
            _openingSettings = false;
        }
    }

    private void HandleSettingsClosed()
    {
        if (this && _ownsSession && _ready && !_transitioning) _menuGroup.interactable = true;
    }

    private void Finish(bool completed)
    {
        if (!_ownsSession) return;
        _ownsSession = false;
        _ready = false;
        _transitioning = false;
        if (_settingsMenu && _settingsMenu.IsOpen) _settingsMenu.CloseExternalSettings();
        _idleAnimation?.Dispose();
        _idleAnimation = null;
        if (_idleDirector) _idleDirector.Stop();
        if (_startDirector && !_gameplayRestored) _startDirector.Stop();
        if (_animator && !_gameplayRestored)
        {
            _animator.applyRootMotion = _applyRootMotion;
            _animator.transform.SetLocalPositionAndRotation(_modelLocalPosition, _modelLocalRotation);
        }
        if (!completed && _animator && _player) MovePlayer(_originalPosition, _originalRotation);
        if (_presentationCamera) _presentationCamera.enabled = false;
        if (_presentationRoot) _presentationRoot.SetActive(false);
        SetMenuVisible(false);
        if (_gameplayCamera) _gameplayCamera.enabled = _gameplayCameraEnabled;
        foreach (KeyValuePair<Behaviour, bool> item in _pausedBehaviours)
            if (item.Key) item.Key.enabled = item.Value;
        _pausedBehaviours.Clear();
        foreach (KeyValuePair<Canvas, bool> item in _hiddenCanvases)
            if (item.Key) item.Key.enabled = item.Value;
        _hiddenCanvases.Clear();
        foreach (KeyValuePair<GraphicRaycaster, bool> item in _hiddenRaycasters)
            if (item.Key) item.Key.enabled = item.Value;
        _hiddenRaycasters.Clear();
        _modal?.Release();
        _modal = null;
        _presentationResourceScope?.Dispose();
        _presentationResourceScope = null;
        _idleClips = Array.Empty<AnimationClip>();
        _idlePlayerAnimationTrack = null;
        _playerAnimationTrack = null;
        if (completed && !GameplayModalSession.IsAnyActive)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void HideGameplayUi()
    {
        foreach (PlayerCrosshairUI hud in FindObjectsByType<PlayerCrosshairUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            HideCanvases(hud.transform.root);
        foreach (PlayerCombatHudUI hud in FindObjectsByType<PlayerCombatHudUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            HideCanvases(hud.transform.root);
        foreach (WordNoteUI note in FindObjectsByType<WordNoteUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            HideCanvases(note.transform);
    }

    private void HideCanvases(Transform root)
    {
        foreach (Canvas canvas in root.GetComponentsInChildren<Canvas>(true))
        {
            if (!_hiddenCanvases.ContainsKey(canvas)) _hiddenCanvases.Add(canvas, canvas.enabled);
            canvas.enabled = false;
        }
        foreach (GraphicRaycaster raycaster in root.GetComponentsInChildren<GraphicRaycaster>(true))
        {
            if (!_hiddenRaycasters.ContainsKey(raycaster)) _hiddenRaycasters.Add(raycaster, raycaster.enabled);
            raycaster.enabled = false;
        }
    }

    private void PauseBehaviour(Behaviour behaviour)
    {
        if (!behaviour || _pausedBehaviours.ContainsKey(behaviour)) return;
        _pausedBehaviours.Add(behaviour, behaviour.enabled);
        behaviour.enabled = false;
    }

    private void RestoreBehaviour(Behaviour behaviour)
    {
        if (behaviour && _pausedBehaviours.TryGetValue(behaviour, out bool enabled)) behaviour.enabled = enabled;
    }

    private void MovePlayer(Vector3 position, Quaternion rotation)
    {
        CharacterController controller = _player.GetComponent<CharacterController>();
        bool wasEnabled = controller && controller.enabled;
        if (controller) controller.enabled = false;
        _player.transform.SetPositionAndRotation(position, rotation);
        if (controller) controller.enabled = wasEnabled;
    }

    private void SetMenuVisible(bool visible)
    {
        if (!_menuGroup) return;
        _menuGroup.alpha = visible ? 1f : 0f;
        _menuGroup.interactable = visible;
        _menuGroup.blocksRaycasts = visible;
    }

    private static void ConfigureDirector(PlayableDirector director)
    {
        if (!director) return;
        director.playOnAwake = false;
        director.timeUpdateMode = DirectorUpdateMode.Manual;
        director.extrapolationMode = DirectorWrapMode.Hold;
    }

    private static void EvaluateDirector(PlayableDirector director, double time)
    {
        if (!director || !director.playableAsset) return;
        director.time = time;
        director.Evaluate();
    }

    private void OnDestroy()
    {
        if (AudioMgr.instance)
        {
            AudioMgr.instance.StopMusicIfPlaying(_lobbyMusicResourceId);
        }
    }

    private static float Progress(float time, float duration) => duration <= 0f ? 1f : Mathf.Clamp01(time / duration);

    private void QuitGame()
    {
        if (!_ownsSession || IsEntryLoading || _transitioning || _openingSettings) return;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        Finish(false);
        IsEntryReady = false;
        IsEntryLoading = false;
        if (_entryLoadingView) _entryLoadingView.HideEntryLoading();
    }

    private void OnValidate()
    {
        if (_title) _title.text = _gameTitle;
    }
}
