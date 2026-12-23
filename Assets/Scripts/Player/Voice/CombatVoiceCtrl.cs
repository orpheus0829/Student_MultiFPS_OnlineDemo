using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public sealed class CombatVoiceSimulationState
{
    public string ProfileResourceId;
    public uint RandomState;
    public int KillStreak;
    public float LastKillElapsed;
    public float AutomaticCooldownRemaining;
    public float FriendlyFireCooldownRemaining;
    public CombatVoiceLine PendingMisfireLine;
    public float BusyRemaining;
    public float PlayingDuration;
    public bool HasPlayingLine;
    public bool HasLoadingLine;
    public CombatVoiceLine PlayingLine;
    public CombatVoiceLine LoadingLine;
    public List<CombatVoiceLine> Queue = new List<CombatVoiceLine>();
}

[DisallowMultipleComponent]
public sealed class CombatVoiceCtrl : MonoBehaviour
{
    [Header("角色语音")]
    [SerializeField, ResourceId(typeof(CombatVoiceSO)), InspectorName("语音盒资源 ID")]
    private string _voiceResourceId = "character.anbi.voice";
    [SerializeField, InspectorName("语音播放组件（可留空自动创建）")]
    private AudioSource _audioSource;

    private readonly Queue<CombatVoiceLine> _audioQueue = new Queue<CombatVoiceLine>();
    private static CombatVoiceCtrl _localListener;
    private PlayerInfo _playerInfo;
    private PlayerInfo _simulationListener;
    private PlayerInputCtrl _inputCtrl;
    private LobbyPlayerInputCtrl _lobbyInputCtrl;
    private PlayerLifeCtrl _lifeCtrl;
    private WeaponActionCtrl _weaponActionCtrl;
    private CombatVoiceSO _voiceData;
    private ResourceMgr _resources;
    private string _loadedVoiceResourceId;
    private string _playingAudioResourceId;
    private bool _isLoadingAudio;
    private int _loadVersion;
    private int _killStreak;
    private float _lastKillTime;
    private float _nextAutomaticVoiceTime;
    private float _nextMisfireVoiceTime;
    private uint _randomState = 0x85ebca6bu;
    private float _voiceBusyUntil;
    private float _playingDuration;
    private CombatVoiceLine _playingLine;
    private CombatVoiceLine _loadingLine;
    private CombatVoiceLine _pendingMisfireLine;
    private bool _pendingMisfirePlaying;
    private Task _voiceProfileTask = Task.CompletedTask;
    private Task _voiceAudioTask = Task.CompletedTask;

    public string VoiceResourceId { get { return _voiceResourceId; } }
    public Task VoicePreparationTask { get { return Task.WhenAll(_voiceProfileTask, _voiceAudioTask); } }

    private void Awake()
    {
        TryGetComponent(out _playerInfo);
        TryGetComponent(out _inputCtrl);
        TryGetComponent(out _lobbyInputCtrl);
        TryGetComponent(out _lifeCtrl);
        TryGetComponent(out _weaponActionCtrl);
        if (!_audioSource)
        {
            GameObject voiceObject = new GameObject("战斗语音音源");
            voiceObject.transform.SetParent(transform, false);
            _audioSource = voiceObject.AddComponent<AudioSource>();
        }
        _audioSource.playOnAwake = false;
        _audioSource.spatialBlend = 1f;
        _audioSource.rolloffMode = AudioRolloffMode.Linear;
        _audioSource.minDistance = 2f;
    }

    private void OnEnable()
    {
        GameplaySimulation.SubscribeDamage(this, HandleDamageResolved);
        CombatVoiceEvents.EffectApplied += HandleEffectApplied;
        if (_weaponActionCtrl)
        {
            _weaponActionCtrl.ActionStarted += HandleActionStarted;
        }
        if (_lifeCtrl)
        {
            _lifeCtrl.Respawned += HandleRespawned;
        }
    }

    private void Start()
    {
        if (_inputCtrl && _inputCtrl.enabled || _lobbyInputCtrl && _lobbyInputCtrl.enabled)
        {
            _localListener = this;
        }
        _ = SetVoiceProfileAsync(_voiceResourceId);
    }

    private void Update()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(Update)))
        {
            return;
        }
        if (_lifeCtrl && _lifeCtrl.IsDead)
        {
            return;
        }
        if (_isLoadingAudio || GameplaySimulation.Time(this) < _voiceBusyUntil)
        {
            return;
        }

        if (_pendingMisfirePlaying)
        {
            _pendingMisfireLine = null;
            _pendingMisfirePlaying = false;
        }
        ReleasePlayingAudio();
        _playingLine = null;
        if (_pendingMisfireLine != null)
        {
            PlayPendingMisfire();
            return;
        }
        PlayNextAudio();
    }

    private void OnDisable()
    {
        GameplaySimulation.UnsubscribeDamage(this, HandleDamageResolved);
        CombatVoiceEvents.EffectApplied -= HandleEffectApplied;
        if (_weaponActionCtrl)
        {
            _weaponActionCtrl.ActionStarted -= HandleActionStarted;
        }
        if (_lifeCtrl)
        {
            _lifeCtrl.Respawned -= HandleRespawned;
        }
        StopVoice();
        if (_audioSource)
        {
            if (AudioMgr.Existing) AudioMgr.Existing.UnregisterSource(_audioSource);
        }
    }

    private void OnDestroy()
    {
        _loadVersion++;
        if (_localListener == this)
        {
            _localListener = null;
        }
        ReleaseVoiceProfile();
    }

    public Task<bool> SetVoiceProfileAsync(string voiceResourceId)
    {
        Task<bool> loading = LoadVoiceProfileAsync(voiceResourceId, true);
        _voiceProfileTask = loading;
        return loading;
    }

    private async Task<bool> LoadVoiceProfileAsync(string voiceResourceId, bool speakRespawn)
    {
        int version = ++_loadVersion;
        if (string.IsNullOrWhiteSpace(voiceResourceId))
        {
            StopVoice();
            ReleaseVoiceProfile();
            _voiceResourceId = string.Empty;
            return true;
        }

        ResourceMgr resources = ResourceMgr.instance;
        CombatVoiceSO loaded;
        try
        {
            loaded = await GameplaySimulation.AwaitAsync(this, resources.LoadAsync<CombatVoiceSO>(voiceResourceId), "CombatVoiceCtrl.await.1",
                profile => { if (profile && resources) resources.Release<CombatVoiceSO>(voiceResourceId); });
        }
        catch (OperationCanceledException) { return false; }
        catch (Exception exception)
        {
            Debug.LogWarning($"{name} 读取角色语音盒 {voiceResourceId} 失败：{exception.Message}", this);
            return false;
        }

        if (!this || version != _loadVersion)
        {
            resources.Release<CombatVoiceSO>(voiceResourceId);
            return false;
        }
        if (!loaded)
        {
            resources.Release<CombatVoiceSO>(voiceResourceId);
            return false;
        }

        StopVoice();
        ReleaseVoiceProfile();
        _resources = resources;
        _voiceData = loaded;
        _voiceResourceId = voiceResourceId;
        _loadedVoiceResourceId = voiceResourceId;
        _audioSource.maxDistance = Mathf.Max(2f, loaded.HearingDistance);
        if (speakRespawn) TrySpeak(CombatVoiceCue.Respawn);
        return true;
    }

    public void SetVoiceProfile(CombatVoiceSO profile)
    {
        _loadVersion++;
        StopVoice();
        ReleaseVoiceProfile();
        _voiceData = profile;
        _voiceResourceId = string.Empty;
        if (_audioSource && profile)
        {
            _audioSource.maxDistance = Mathf.Max(2f, profile.HearingDistance);
        }
    }

    public void TrySpeak(CombatVoiceCue cue)
    {
        if (!VoiceEnabled || !_voiceData || _lifeCtrl && _lifeCtrl.IsDead || GameplaySimulation.Time(this) < _nextAutomaticVoiceTime ||
            _isLoadingAudio || GameplaySimulation.Time(this) < _voiceBusyUntil ||
            !_voiceData.TryPickLine(cue, ref _randomState, out CombatVoiceLine line))
        {
            return;
        }

        _nextAutomaticVoiceTime = GameplaySimulation.Time(this) + _voiceData.AutomaticCooldown;
        PlayLine(line);
    }

    public void Speak(CombatVoiceCue cue)
    {
        if (!VoiceEnabled || !_voiceData || _lifeCtrl && _lifeCtrl.IsDead || !_voiceData.TryGetLine(cue, ref _randomState, out CombatVoiceLine line))
        {
            return;
        }

        PlayLine(line);
    }

    private void TrySpeakMisfire()
    {
        if (!VoiceEnabled) return;
        float now = GameplaySimulation.Time(this);
        if (!_voiceData || now < _nextMisfireVoiceTime || _pendingMisfireLine != null ||
            !_voiceData.TryGetLine(CombatVoiceCue.Misfire, ref _randomState,
                out CombatVoiceLine line))
        {
            return;
        }

        _nextMisfireVoiceTime = now + 20f;
        _pendingMisfireLine = line;
        if (!_lifeCtrl || !_lifeCtrl.IsDead)
        {
            PlayPendingMisfire();
        }
    }

    private void PlayPendingMisfire()
    {
        if (_pendingMisfireLine == null || _lifeCtrl && _lifeCtrl.IsDead ||
            _isLoadingAudio || GameplaySimulation.Time(this) < _voiceBusyUntil)
        {
            return;
        }

        CombatVoiceLine line = _pendingMisfireLine;
        _pendingMisfirePlaying = true;
        if (!string.IsNullOrWhiteSpace(line.AudioResourceId))
        {
            _voiceAudioTask = LoadAndPlayAudioAsync(line, 0f, true);
            return;
        }

        float duration = _voiceData ? _voiceData.TextDuration : 2.2f;
        _playingDuration = Mathf.Max(0.1f, duration);
        _voiceBusyUntil = GameplaySimulation.Time(this) + _playingDuration;
        _playingLine = line;
        PublishSubtitle(line.Subtitle, _playingDuration);
    }
    private void PlayLine(CombatVoiceLine line)
    {
        if (!VoiceEnabled) return;

        if (string.IsNullOrWhiteSpace(line.AudioResourceId))
        {
            PublishSubtitle(line.Subtitle, _voiceData ? _voiceData.TextDuration : 2.2f);
            return;
        }

        _audioQueue.Enqueue(line);
        if (!_isLoadingAudio && GameplaySimulation.Time(this) >= _voiceBusyUntil)
        {
            PlayNextAudio();
        }
    }

    public void SpeakSignal(string text, string audioResourceId)
    {
        if (!VoiceEnabled || string.IsNullOrWhiteSpace(text) || !isActiveAndEnabled || _lifeCtrl && _lifeCtrl.IsDead)
        {
            return;
        }
        PlayLine(new CombatVoiceLine(text, audioResourceId));
    }

    private void HandleActionStarted(WeaponActionDefinition action, bool startedWhileAiming)
    {
        if (action == null)
        {
            return;
        }
        if (action.ActionType == WeaponActionType.Reload ||
            action.ActionType == WeaponActionType.EmptyReload ||
            action.ActionType == WeaponActionType.PerRoundStart)
        {
            TrySpeak(CombatVoiceCue.Reload);
        }
    }

    private void HandleEffectApplied(PlayerInfo instigator, PlayerInfo victim)
    {
        if (instigator != _playerInfo || !victim || victim == _playerInfo ||
            CombatDamage.CanCreditKill(instigator, victim))
        {
            return;
        }

        TrySpeakMisfire();
    }
    private void HandleDamageResolved(DamageResult result)
    {
        if (result == null || !result.WasApplied)
        {
            return;
        }
        bool causedMisfire = result.Instigator == _playerInfo && result.Victim &&
            result.Victim != _playerInfo &&
            !CombatDamage.CanCreditKill(result.Instigator, result.Victim);
        if (result.Victim == _playerInfo)
        {
            if (result.WasKill)
            {
                _killStreak = 0;
                StopVoice();
            }
            else if (!causedMisfire)
            {
                TrySpeak(CombatVoiceCue.Hurt);
            }
        }
        if (causedMisfire)
        {
            TrySpeakMisfire();
            return;
        }
        if (!_voiceData || !result.WasKill || result.Instigator != _playerInfo ||
            result.Victim == _playerInfo)
        {
            return;
        }

        _killStreak = GameplaySimulation.Time(this) - _lastKillTime <= _voiceData.StreakWindow
            ? _killStreak + 1 : 1;
        _lastKillTime = GameplaySimulation.Time(this);
        if (_killStreak == 3)
        {
            TrySpeak(CombatVoiceCue.TripleKill);
        }
        else
        {
            TrySpeak(CombatVoiceCue.Kill);
        }
    }

    private void HandleRespawned()
    {
        _killStreak = 0;
        _nextAutomaticVoiceTime = 0f;
        _pendingMisfirePlaying = false;
        if (_pendingMisfireLine != null)
        {
            PlayPendingMisfire();
            return;
        }
        TrySpeak(CombatVoiceCue.Respawn);
    }

    private void PlayNextAudio()
    {
        if (_isLoadingAudio || _audioQueue.Count == 0 || GameplaySimulation.Time(this) < _voiceBusyUntil)
            return;
        ReleasePlayingAudio();
        _voiceAudioTask = LoadAndPlayAudioAsync(_audioQueue.Dequeue(), 0f, true);
    }

    private async Task LoadAndPlayAudioAsync(CombatVoiceLine line, float resumeRemaining, bool publish)
    {
        string resourceId = line.AudioResourceId;
        int version = _loadVersion;
        _isLoadingAudio = true;
        _loadingLine = line;
        AudioClip clip = null;
        try
        {
            _resources = ResourceMgr.instance;
            ResourceMgr resources = _resources;
            clip = await GameplaySimulation.AwaitAsync(this, resources.LoadAsync<AudioClip>(resourceId), "CombatVoiceCtrl.await.2",
                loaded => { if (loaded && resources) resources.Release<AudioClip>(resourceId); });
        }
        catch (OperationCanceledException) { return; }
        catch (Exception exception)
        {
            Debug.LogWarning($"{name} 读取战斗语音 {resourceId} 失败：{exception.Message}", this);
        }
        if (!this || version != _loadVersion)
        {
            _resources?.Release<AudioClip>(resourceId);
            return;
        }
        _isLoadingAudio = false;
        _loadingLine = null;
        float duration = clip ? clip.length : _voiceData ? _voiceData.TextDuration : 2.2f;
        float remaining = resumeRemaining > 0f ? resumeRemaining : duration;
        _voiceBusyUntil = GameplaySimulation.Time(this) + Mathf.Max(0.1f, remaining);
        _playingDuration = duration;
        _playingLine = line;
        if (clip)
        {
            _playingAudioResourceId = resourceId;
            _audioSource.clip = clip;
            if (CanLocalHearVoice())
            {
                AudioMgr.instance.Play(_audioSource, clip, GJAudioBus.CharacterVoice,
                    startTimeSeconds: Mathf.Clamp(duration - remaining, 0f, Mathf.Max(0f, clip.length - 0.001f)));
            }
        }
        else
        {
            _resources?.Release<AudioClip>(resourceId);
        }
        if (publish) PublishSubtitle(line.Subtitle, remaining);
    }

    public CombatVoiceSimulationState CaptureSimulationState()
    {
        float now = GameplaySimulation.Time(this);
        return new CombatVoiceSimulationState
        {
            ProfileResourceId = _voiceResourceId,
            RandomState = _randomState,
            KillStreak = _killStreak,
            LastKillElapsed = Mathf.Max(0f, now - _lastKillTime),
            AutomaticCooldownRemaining = Mathf.Max(0f, _nextAutomaticVoiceTime - now),
            FriendlyFireCooldownRemaining = Mathf.Max(0f, _nextMisfireVoiceTime - now),
            PendingMisfireLine = _pendingMisfireLine,
            BusyRemaining = Mathf.Max(0f, _voiceBusyUntil - now),
            PlayingDuration = _playingDuration,
            HasPlayingLine = _playingLine != null,
            HasLoadingLine = _loadingLine != null,
            PlayingLine = _playingLine,
            LoadingLine = _loadingLine,
            Queue = new List<CombatVoiceLine>(_audioQueue)
        };
    }

    public async Task RestoreSimulationStateAsync(CombatVoiceSimulationState state)
    {
        if (state == null) return;
        StopVoice();
        if (!string.IsNullOrWhiteSpace(state.ProfileResourceId) &&
            (!_voiceData || _loadedVoiceResourceId != state.ProfileResourceId))
            await LoadVoiceProfileAsync(state.ProfileResourceId, false);
        if (!this) return;
        _randomState = state.RandomState == 0 ? 1u : state.RandomState;
        _killStreak = state.KillStreak;
        float now = GameplaySimulation.Time(this);
        _lastKillTime = now - state.LastKillElapsed;
        _nextAutomaticVoiceTime = now + state.AutomaticCooldownRemaining;
        _nextMisfireVoiceTime = now + state.FriendlyFireCooldownRemaining;
        _pendingMisfireLine = state.PendingMisfireLine;
        _voiceBusyUntil = now + state.BusyRemaining;
        _playingDuration = state.PlayingDuration;
        _playingLine = state.HasPlayingLine ? state.PlayingLine : null;
        if (state.Queue != null)
            for (int i = 0; i < state.Queue.Count; i++)
                if (state.Queue[i] != null) _audioQueue.Enqueue(state.Queue[i]);
        if (state.HasLoadingLine && state.LoadingLine != null)
            await LoadAndPlayAudioAsync(state.LoadingLine, 0f, true);
        else if (_playingLine != null && state.BusyRemaining > 0f &&
            !string.IsNullOrWhiteSpace(_playingLine.AudioResourceId))
            await LoadAndPlayAudioAsync(_playingLine, state.BusyRemaining, false);
        if (state.HasPlayingLine && state.PlayingLine != null && state.BusyRemaining > 0f)
            PublishSubtitle(state.PlayingLine.Subtitle, state.BusyRemaining);
    }

    public void ResumeSimulationPresentation()
    {
        float remaining = _voiceBusyUntil - GameplaySimulation.Time(this);
        if (!_audioSource || !_audioSource.clip || remaining <= 0f || !CanLocalHearVoice()) return;
        AudioMgr.instance.Play(_audioSource, _audioSource.clip, GJAudioBus.CharacterVoice,
            startTimeSeconds: Mathf.Clamp(_playingDuration - remaining, 0f,
                Mathf.Max(0f, _audioSource.clip.length - 0.001f)));
    }

    public void StopSimulationPresentation()
    {
        if (_audioSource && AudioMgr.Existing) AudioMgr.Existing.Stop(_audioSource);
    }

    public void SetSimulationListener(PlayerInfo listener)
    {
        _simulationListener = listener;
    }

    private void PublishSubtitle(string subtitle, float duration)
    {
        float safeDuration = Mathf.Max(0.1f, duration);
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (simulation != null && simulation.IsReplay)
        {
            simulation.PublishVoice(_playerInfo, subtitle, safeDuration,
                _voiceData ? _voiceData.HearingDistance : 0f);
            return;
        }
        CombatVoiceEvents.RaiseLinePublished(
            _playerInfo,
            subtitle,
            safeDuration,
            _voiceData ? _voiceData.HearingDistance : 0f);
        if (!CanLocalHearVoice() || !_localListener || !_localListener._playerInfo)
        {
            return;
        }
        bool isLocal = _localListener == this;
        if (!isLocal && Vector3.Distance(transform.position,
            _localListener.transform.position) > (_voiceData ? _voiceData.HearingDistance : 0f))
        {
            return;
        }
        CombatVoiceEvents.RaiseLineStarted(_playerInfo, subtitle,
            safeDuration, isLocal);
    }

    private bool CanLocalHearVoice()
    {
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (simulation != null && simulation.IsReplay)
        {
            if (simulation.PresentationSuppressed || !_simulationListener || !_playerInfo ||
                GameplaySimulation.GetContext(_simulationListener) != simulation) return false;
            if (_simulationListener == _playerInfo) return true;
            int listenerTeam = simulation.GetTeam(_simulationListener);
            return simulation.Mode != ModeKind.Solo && listenerTeam >= 0 &&
                listenerTeam == simulation.GetTeam(_playerInfo) &&
                Vector3.Distance(_simulationListener.transform.position, transform.position) <=
                (_voiceData ? _voiceData.HearingDistance : 0f);
        }
        if (!_playerInfo || !_localListener || !_localListener._playerInfo)
        {
            return false;
        }

        MatchManager match = MatchManager.Current;
        if (match && match.State != MatchState.Idle)
        {
            return match.AreFriendlyParticipants(
                match.LocalParticipant, match.GetParticipant(_playerInfo));
        }

        return _localListener == this ||
            SceneManager.GetActiveScene().name == "Lobby" &&
            _localListener.TryGetComponent(out RoomPlayerIdentity _) &&
            TryGetComponent(out RoomPlayerIdentity _);
    }

    private void StopVoice()
    {
        if (_playerInfo)
        {
            CombatVoiceEvents.RaiseLineCleared(_playerInfo);
        }
        _loadVersion++;
        _audioQueue.Clear();
        if (_audioSource)
        {
            if (AudioMgr.Existing) AudioMgr.Existing.Stop(_audioSource);
        }
        ReleasePlayingAudio();
        _isLoadingAudio = false;
        _loadingLine = null;
        _voiceBusyUntil = 0f;
        _playingDuration = 0f;
        _playingLine = null;
        _pendingMisfirePlaying = false;
    }

    private void ReleasePlayingAudio()
    {
        if (string.IsNullOrWhiteSpace(_playingAudioResourceId))
        {
            return;
        }
        if (_audioSource)
        {
            _audioSource.clip = null;
        }
        _resources?.Release<AudioClip>(_playingAudioResourceId);
        _playingAudioResourceId = string.Empty;
    }

    private void ReleaseVoiceProfile()
    {
        if (!string.IsNullOrWhiteSpace(_loadedVoiceResourceId))
        {
            _resources?.Release<CombatVoiceSO>(_loadedVoiceResourceId);
        }
        _loadedVoiceResourceId = string.Empty;
        _voiceData = null;
    }
    private bool VoiceEnabled
    {
        get { return PlayerPrefs.GetInt("GunDemo.Game.CharacterVoice", 1) != 0; }
    }

}
