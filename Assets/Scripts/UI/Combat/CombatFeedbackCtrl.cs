using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CombatFeedbackCtrl : MonoBehaviour
{
    private const string FeedbackAudioDataId = "audio.combat-feedback.data";
    private PlayerInfo _simulationViewer;

    public void PresentSimulationDamage(DamageResult result, PlayerInfo viewer)
    {
        if (!viewer || !GameplaySimulation.SameWorld(viewer, result != null ? result.Victim : null))
        {
            return;
        }
        _simulationViewer = viewer;
        try
        {
            ReceiveDamageResult(result);
        }
        finally
        {
            _simulationViewer = null;
        }
    }

    [Header("本地玩家")]
    [SerializeField, InspectorName("本地玩家身份")] private PlayerInfo _localPlayer;
    [SerializeField, InspectorName("未指定玩家时显示首位攻击者得分")] private bool _acceptAnyInstigator = true;

    [Header("界面引用")]
    [SerializeField, InspectorName("击杀播报")] private KillFeedUI _killFeedUI;
    [SerializeField, InspectorName("分数反馈")] private CombatScoreFeedbackUI _scoreFeedbackUI;
    [SerializeField, InspectorName("准心命中反馈")] private CrosshairHitFeedbackUI _crosshairFeedbackUI;

    [Header("图标资源")]
    [SerializeField, ResourceId(typeof(TMP_SpriteAsset)), InspectorName("击杀图标资源 ID")]
    private string _spriteAssetId = "ui.killfeed.sprite_asset";

    private AudioSource _feedbackAudioSource;
    private AudioMgr _audioMgr;
    private CombatFeedbackAudioSO _feedbackAudioData;
    private AudioClip _hitAudioClip;
    private AudioClip _killAudioClip;
    private AudioClip _headshotKillAudioClip;
    private bool _hasLoadedSpriteAsset;
    private bool _hasLoadedFeedbackAudioData;
    private bool _hasLoadedHitAudio;
    private bool _hasLoadedKillAudio;
    private bool _hasLoadedHeadshotKillAudio;
    private EventMgr.Subscription _damageSubscription;
    private ResourceMgr _resourceMgr;
    private MatchManager _match;
    private NetworkLobbyDamageSync _lobbyDamage;

    private void Awake()
    {
        if (!_killFeedUI)
        {
            _killFeedUI = GetComponentInChildren<KillFeedUI>(true);
        }

        if (!_scoreFeedbackUI)
        {
            _scoreFeedbackUI = GetComponentInChildren<CombatScoreFeedbackUI>(true);
        }

        _feedbackAudioSource = gameObject.AddComponent<AudioSource>();
        _feedbackAudioSource.playOnAwake = false;
        _feedbackAudioSource.loop = false;
        _feedbackAudioSource.spatialBlend = 0f;
    }

    private void OnEnable()
    {
        _damageSubscription = EventMgr.Bind(this, StartListening, StopListening);
    }

    private void OnDisable()
    {
        if (_damageSubscription != null)
        {
            _damageSubscription.Dispose();
            _damageSubscription = null;
        }
    }

    private void Update()
    {
        if (_match == null)
        {
            BindMatch();
        }
        if (_lobbyDamage == null)
        {
            BindLobbyDamage();
        }
    }

    private void Start()
    {
        PlayerRequiredEnvironmentCtrl environment =
            GetComponentInParent<PlayerRequiredEnvironmentCtrl>();
        if (environment)
        {
            _crosshairFeedbackUI = environment.GetComponentInChildren<CrosshairHitFeedbackUI>(true);
        }

        _resourceMgr = ResourceMgr.instance;
        _audioMgr = AudioMgr.instance;
        _ = LoadSpriteAssetAsync();
        _ = LoadFeedbackAudioAsync();
        BindMatch();
    }

    private void OnDestroy()
    {
        if (_audioMgr && _feedbackAudioSource)
        {
            _audioMgr.UnregisterSource(_feedbackAudioSource);
        }

        ReleaseFeedbackAudio();
        UnbindLobbyDamage();
        if (_hasLoadedSpriteAsset && _resourceMgr)
        {
            _resourceMgr.Release<TMP_SpriteAsset>(_spriteAssetId);
            _hasLoadedSpriteAsset = false;
        }
    }

    public void SetLocalPlayer(PlayerInfo playerInfo)
    {
        _localPlayer = playerInfo;
    }

    private async Task LoadSpriteAssetAsync()
    {
        if (string.IsNullOrWhiteSpace(_spriteAssetId))
        {
            return;
        }

        try
        {
            TMP_SpriteAsset spriteAsset = await _resourceMgr.LoadAsync<TMP_SpriteAsset>(_spriteAssetId);
            if (!this)
            {
                _resourceMgr.Release<TMP_SpriteAsset>(_spriteAssetId);
                return;
            }

            if (!spriteAsset)
            {
                _resourceMgr.Release<TMP_SpriteAsset>(_spriteAssetId);
                return;
            }

            _hasLoadedSpriteAsset = true;
            if (_killFeedUI)
            {
                _killFeedUI.SetSpriteAsset(spriteAsset);
            }

            if (_scoreFeedbackUI)
            {
                _scoreFeedbackUI.SetSpriteAsset(spriteAsset);
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"击杀图标资源加载失败：{exception.Message}", this);
        }
    }

    private async Task LoadFeedbackAudioAsync()
    {
        try
        {
            CombatFeedbackAudioSO audioData =
                await _resourceMgr.LoadAsync<CombatFeedbackAudioSO>(FeedbackAudioDataId);
            if (!this)
            {
                _resourceMgr.Release<CombatFeedbackAudioSO>(FeedbackAudioDataId);
                return;
            }

            if (!audioData)
            {
                _resourceMgr.Release<CombatFeedbackAudioSO>(FeedbackAudioDataId);
                return;
            }

            _feedbackAudioData = audioData;
            _hasLoadedFeedbackAudioData = true;
            _hitAudioClip = await LoadFeedbackClipAsync(audioData.HitResourceId);
            _hasLoadedHitAudio = _hitAudioClip;
            _killAudioClip = await LoadFeedbackClipAsync(audioData.KillResourceId);
            _hasLoadedKillAudio = _killAudioClip;
            _headshotKillAudioClip =
                await LoadFeedbackClipAsync(audioData.HeadshotKillResourceId);
            _hasLoadedHeadshotKillAudio = _headshotKillAudioClip;
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"战斗反馈音频加载失败：{exception.Message}", this);
        }
    }

    private async Task<AudioClip> LoadFeedbackClipAsync(string resourceId)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            return null;
        }

        AudioClip clip = await _resourceMgr.LoadAsync<AudioClip>(resourceId);
        if (!this || !clip)
        {
            _resourceMgr.Release<AudioClip>(resourceId);
            return null;
        }

        return clip;
    }

    private void ReceiveDamageResult(DamageResult result)
    {
        if (result == null || !result.WasApplied)
        {
            return;
        }

        if (result.WasKill && _killFeedUI)
        {
            ShowKillFeed(result);
        }

        if (_crosshairFeedbackUI && ShouldShowLocalFeedback(result))
        {
            ShowCrosshairFeedback(result.WasHeadshot);
        }

        if (ShouldShowLocalFeedback(result))
        {
            PlayCombatFeedback(result);
        }

        if ((result.AwardedScore <= 0 && !result.WasKill) ||
            !_scoreFeedbackUI ||
            !ShouldShowLocalFeedback(result))
        {
            return;
        }

        string victimName = result.Victim ? result.Victim.PlayerName : string.Empty;
        _scoreFeedbackUI.Show(new CombatScoreFeedbackData(
            result.AwardedScore,
            result.WasKill,
            victimName,
            result.WasHeadshot,
            result.SourceName));
    }

    private void ShowKillFeed(DamageResult result)
    {
        if (_simulationViewer)
        {
            bool hasKiller = result.Instigator && result.Instigator != result.Victim;
            _killFeedUI.ShowKill(new KillFeedMessage(
                hasKiller ? result.Instigator.PlayerName : string.Empty,
                result.Victim ? result.Victim.PlayerName : string.Empty,
                result.SourceIconId, result.KillReasons,
                hasKiller ? ResolveSimulationRelation(result.Instigator)
                    : KillFeedNameRelation.Neutral,
                ResolveSimulationRelation(result.Victim)));
            return;
        }
        _killFeedUI.ShowKill(new KillFeedMessage(
            result.Instigator && result.Instigator != result.Victim
                ? result.Instigator
                : null,
            result.Victim,
            result.SourceIconId,
            result.KillReasons,
            KillFeedKind.Neutral));
    }

    private void ShowCrosshairFeedback(bool isHeadshot)
    {
        if (!_crosshairFeedbackUI || !_crosshairFeedbackUI.isActiveAndEnabled)
        {
            return;
        }

        if (isHeadshot)
        {
            _crosshairFeedbackUI.ShowHeadshot();
            return;
        }

        _crosshairFeedbackUI.ShowNormalHit();
    }

    private void PlayCombatFeedback(DamageResult result)
    {
        PlayCombatFeedback(result.WasKill, result.WasHeadshot);
    }

    private void PlayCombatFeedback(bool wasKill, bool wasHeadshot)
    {
        if (!_feedbackAudioData || !_feedbackAudioSource || !_audioMgr)
        {
            return;
        }

        AudioClip clip;
        float volume;
        Vector2 pitchRange;
        if (wasKill && wasHeadshot)
        {
            clip = _headshotKillAudioClip;
            volume = _feedbackAudioData.HeadshotKillVolume;
            pitchRange = _feedbackAudioData.HeadshotKillPitchRange;
        }
        else if (wasKill)
        {
            clip = _killAudioClip;
            volume = _feedbackAudioData.KillVolume;
            pitchRange = _feedbackAudioData.KillPitchRange;
        }
        else
        {
            clip = _hitAudioClip;
            volume = _feedbackAudioData.HitVolume;
            pitchRange = _feedbackAudioData.HitPitchRange;
        }

        if (!clip)
        {
            return;
        }

        if (wasKill)
        {
            _feedbackAudioSource.Stop();
        }

        _feedbackAudioSource.pitch = UnityEngine.Random.Range(
            Mathf.Min(pitchRange.x, pitchRange.y),
            Mathf.Max(pitchRange.x, pitchRange.y));
        PlayFeedbackClip(clip, volume, wasKill && wasHeadshot);
    }

    private void PlayFeedbackClip(AudioClip clip, float volume, bool isHeadshotKill)
    {
        if (isHeadshotKill)
        {
            _audioMgr.Play(
                _feedbackAudioSource,
                clip,
                GJAudioBus.FeedbackSfx,
                volume,
                false,
                _feedbackAudioData.HeadshotKillStartOffsetSeconds);
            return;
        }

        _audioMgr.PlayOneShot(
            _feedbackAudioSource,
            clip,
            GJAudioBus.FeedbackSfx,
            volume);
    }

    private void ReleaseFeedbackAudio()
    {
        if (!_resourceMgr)
        {
            return;
        }

        if (_hasLoadedHitAudio && _feedbackAudioData)
        {
            _resourceMgr.Release<AudioClip>(_feedbackAudioData.HitResourceId);
        }
        if (_hasLoadedKillAudio && _feedbackAudioData)
        {
            _resourceMgr.Release<AudioClip>(_feedbackAudioData.KillResourceId);
        }
        if (_hasLoadedHeadshotKillAudio && _feedbackAudioData)
        {
            _resourceMgr.Release<AudioClip>(_feedbackAudioData.HeadshotKillResourceId);
        }
        if (_hasLoadedFeedbackAudioData)
        {
            _resourceMgr.Release<CombatFeedbackAudioSO>(FeedbackAudioDataId);
        }

        _hasLoadedHitAudio = false;
        _hasLoadedKillAudio = false;
        _hasLoadedHeadshotKillAudio = false;
        _hasLoadedFeedbackAudioData = false;
        _hitAudioClip = null;
        _killAudioClip = null;
        _headshotKillAudioClip = null;
        _feedbackAudioData = null;
    }

    private void StartListening()
    {
        CombatDamage.DamageResolved += ReceiveDamageResult;
        BindMatch();
    }

    private void StopListening()
    {
        CombatDamage.DamageResolved -= ReceiveDamageResult;
        UnbindMatch();
        UnbindLobbyDamage();
    }

    private void BindMatch()
    {
        MatchManager manager = MatchManager.Instance;
        if (_match == manager) return;
        UnbindMatch();
        _match = manager;
        if (_match != null)
        {
            _match.NetworkDamageApplied += ReceiveNetworkDamage;
        }
    }

    private void UnbindMatch()
    {
        if (_match != null)
        {
            _match.NetworkDamageApplied -= ReceiveNetworkDamage;
            _match = null;
        }
    }

    private void BindLobbyDamage()
    {
        if (_lobbyDamage != null)
        {
            return;
        }
        NetworkMgr manager = NetworkMgr.Existing;
        if (manager == null)
        {
            return;
        }
        _lobbyDamage = manager.GetComponent<NetworkLobbyDamageSync>();
        if (_lobbyDamage != null)
        {
            _lobbyDamage.TargetDamageApplied += ReceiveLobbyDamage;
        }
    }

    private void UnbindLobbyDamage()
    {
        if (_lobbyDamage != null)
        {
            _lobbyDamage.TargetDamageApplied -= ReceiveLobbyDamage;
            _lobbyDamage = null;
        }
    }

    private void ReceiveLobbyDamage(NetLobbyTargetHealth message)
    {
        if (message == null)
        {
            return;
        }
        PlayerInfo instigator = ResolveLobbyPlayer(message.InstigatorParticipantId);
        RangeTargetCtrl target = message.TargetIndex >= 0
            ? NetworkLobbyDamageSync.ResolveTarget(message.TargetIndex) : null;
        PlayerInfo victim = target
            ? target.GetComponent<PlayerInfo>()
            : ResolveLobbyPlayer(message.TargetParticipantId);
        string victimName = target
            ? target.DisplayName : victim ? victim.PlayerName : string.Empty;
        bool isLocalInstigator = IsLocalLobbyPlayer(instigator);
        if (message.WasKill && _killFeedUI)
        {
            KillFeedNameRelation killerRelation = isLocalInstigator
                ? KillFeedNameRelation.Self
                : instigator
                    ? KillFeedNameRelation.Friendly
                    : KillFeedNameRelation.Neutral;
            _killFeedUI.ShowKill(new KillFeedMessage(
                instigator ? instigator.PlayerName : string.Empty,
                victimName,
                message.SourceIconId,
                message.KillReasons,
                killerRelation,
                KillFeedNameRelation.Hostile));
        }
        if (!isLocalInstigator)
        {
            return;
        }
        bool wasHeadshot = (message.KillReasons & DamageKillReason.Headshot) != 0;
        if (_crosshairFeedbackUI)
        {
            ShowCrosshairFeedback(wasHeadshot);
        }
        PlayCombatFeedback(message.WasKill, wasHeadshot);
        if ((message.AwardedScore <= 0 && !message.WasKill) || !_scoreFeedbackUI)
        {
            return;
        }
        _scoreFeedbackUI.Show(new CombatScoreFeedbackData(
            message.AwardedScore,
            message.WasKill,
            victimName,
            wasHeadshot,
            message.SourceName));
    }

    private static PlayerInfo ResolveLobbyPlayer(string participantId)
    {
        if (string.IsNullOrEmpty(participantId))
        {
            return null;
        }
        IReadOnlyList<RoomPlayerIdentity> identities = RoomPlayerIdentity.Active;
        for (int i = 0; i < identities.Count; i++)
        {
            RoomPlayerIdentity identity = identities[i];
            if (identity && string.Equals(identity.ParticipantId, participantId,
                    StringComparison.Ordinal))
            {
                return identity.PlayerInfo
                    ? identity.PlayerInfo
                    : identity.GetComponent<PlayerInfo>();
            }
        }
        return null;
    }

    private static bool IsLocalLobbyPlayer(PlayerInfo player)
    {
        if (!player)
        {
            return false;
        }
        return RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity local) &&
            local && local.PlayerInfo == player;
    }

    private void ReceiveNetworkDamage(NetDamageAppliedMessage message)
    {
        if (message == null) return;
        MatchManager match = _match;
        if (match == null) return;
        MatchParticipant instigator = message.InstigatorSlot < 255
            ? match.GetParticipantBySlot(message.InstigatorSlot) : null;
        MatchParticipant target = message.TargetSlot < 255
            ? match.GetParticipantBySlot(message.TargetSlot) : null;
        MatchParticipant local = match.LocallyControlledParticipant;
        bool wasHeadshot = ((DamageKillReason)message.KillReasons &
            DamageKillReason.Headshot) != 0;
        if (message.WasKill && _killFeedUI)
        {
            bool hasKiller = instigator != null && instigator != target;
            _killFeedUI.ShowKill(new KillFeedMessage(
                hasKiller ? instigator.ConfiguredName : string.Empty,
                target != null ? target.ConfiguredName : string.Empty,
                message.SourceIconId,
                (DamageKillReason)message.KillReasons,
                hasKiller ? ResolveNetworkRelation(instigator, local)
                    : KillFeedNameRelation.Neutral,
                ResolveNetworkRelation(target, local)));
        }
        if (instigator == null || instigator != local)
        {
            return;
        }
        if (_crosshairFeedbackUI)
        {
            ShowCrosshairFeedback(wasHeadshot);
        }
        PlayCombatFeedback(message.WasKill, wasHeadshot);
        if ((message.AwardedScore <= 0 && !message.WasKill) || !_scoreFeedbackUI)
        {
            return;
        }
        _scoreFeedbackUI.Show(new CombatScoreFeedbackData(
            message.AwardedScore,
            message.WasKill,
            target != null ? target.ConfiguredName : string.Empty,
            wasHeadshot,
            message.SourceName));
    }

    private static KillFeedNameRelation ResolveNetworkRelation(
        MatchParticipant actor, MatchParticipant local)
    {
        if (actor == null || local == null) return KillFeedNameRelation.Neutral;
        if (actor == local) return KillFeedNameRelation.Self;
        return actor.Team == local.Team
            ? KillFeedNameRelation.Friendly : KillFeedNameRelation.Hostile;
    }

    private bool ShouldShowLocalFeedback(DamageResult result)
    {
        if (_simulationViewer)
        {
            return result.Instigator == _simulationViewer;
        }
        if (!result.Instigator)
        {
            return false;
        }

        MatchManager match = MatchManager.Current;
        if (match && match.State != MatchState.Idle)
        {
            MatchParticipant instigator = match.GetParticipant(result.Instigator);
            MatchParticipant controlled = match.LocallyControlledParticipant;
            if (instigator != null && controlled != null)
            {
                return instigator == controlled;
            }
        }

        if (_localPlayer)
        {
            return result.Instigator == _localPlayer;
        }

        if (RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity localIdentity) &&
            localIdentity && localIdentity.PlayerInfo)
        {
            return result.Instigator == localIdentity.PlayerInfo;
        }

        return _acceptAnyInstigator;
    }

    private KillFeedNameRelation ResolveSimulationRelation(PlayerInfo actor)
    {
        if (!actor)
        {
            return KillFeedNameRelation.Neutral;
        }
        if (actor == _simulationViewer)
        {
            return KillFeedNameRelation.Self;
        }
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(_simulationViewer);
        return simulation != null && simulation.GetTeam(actor) == simulation.GetTeam(_simulationViewer)
            ? KillFeedNameRelation.Friendly : KillFeedNameRelation.Hostile;
    }
}
