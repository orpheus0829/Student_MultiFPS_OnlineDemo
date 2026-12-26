using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class LocalPlayerSpectatorCtrl : MonoBehaviour
{
    private enum SpectatorState
    {
        AliveHome,
        HomeDeathCamera,
        PossessedDeathCamera,
        Spectating,
        RespawnTransition,
        Possessing
    }

    [Header("界面")]
    [SerializeField] private PlayerRequiredEnvironmentCtrl _environment;
    [SerializeField] private SpectatorOverlayUI _overlay;
    [SerializeField] private DeathDamageCardUI _deathDamageCard;

    [Header("时序")]
    [SerializeField, Min(0f), InspectorName("死亡镜头保留时间")]
    private float _deathCameraDuration = 3f;
    [SerializeField, Min(0f), InspectorName("复活前退场时间")]
    private float _respawnExitDuration = 1f;

    private SpectatorState _state;
    private MatchManager _match;
    private MatchParticipant _homeParticipant;
    private MatchParticipant _controlledParticipant;
    private GameObject _homePlayer;
    private CharacterHealth _homeHealth;
    private PlayerLifeCtrl _homeLife;
    private PlayerViewEndpoint _homeView;
    private PlayerControlAuthorityCtrl _homeAuthority;
    private MatchParticipant _viewedParticipant;
    private CharacterHealth _viewedHealth;
    private PlayerViewEndpoint _viewedView;
    private MatchParticipant _possessionLease;
    private float _deathStartedAt;
    private bool _exitStarted;
    private bool _moveHeld;
    private float _nextBindAttempt;
    private PlayerInfo _lastDeadControlledInfo;
    private readonly Dictionary<CharacterHealth, DamageParts> _damageByTarget =
        new Dictionary<CharacterHealth, DamageParts>();
    private readonly Dictionary<CharacterHealth, DeathSource> _pendingDeathSources =
        new Dictionary<CharacterHealth, DeathSource>();

    private sealed class DamageParts
    {
        public float Head;
        public float Upper;
        public float Lower;

        public void Add(BodyPart part, float damage)
        {
            if (part == BodyPart.Head) Head += damage;
            else if (part == BodyPart.UpperBody) Upper += damage;
            else if (part == BodyPart.LowerBody) Lower += damage;
        }
    }

    private sealed class DeathSource
    {
        public PlayerInfo Instigator;
        public string SourceIconId;
    }

    public MatchParticipant HomeParticipant { get { return _homeParticipant; } }
    public MatchParticipant ControlledParticipant { get { return _controlledParticipant; } }
    public MatchParticipant ViewedParticipant { get { return _viewedParticipant; } }
    public bool HasPossessionLease { get { return _possessionLease != null; } }

    private void Awake()
    {
        if (!_environment) _environment = GetComponent<PlayerRequiredEnvironmentCtrl>();
        if (!_overlay) _overlay = GetComponentInChildren<SpectatorOverlayUI>(true);
        if (!_deathDamageCard) _deathDamageCard = GetComponentInChildren<DeathDamageCardUI>(true);
        _overlay?.HideImmediate();
        _deathDamageCard?.Hide();
    }

    private void OnEnable()
    {
        BindMatch();
        TryBindHomePlayer();
        CombatDamage.DamageResolved += HandleDamageResolved;
    }

    private void OnDisable()
    {
        RevokePossessionLease(true);
        UnbindViewedPlayer();
        UnbindHomePlayer();
        UnbindMatch();
        _overlay?.HideImmediate();
        _deathDamageCard?.Hide();
        _damageByTarget.Clear();
        _pendingDeathSources.Clear();
        CombatDamage.DamageResolved -= HandleDamageResolved;
    }

    private void Update()
    {
        if (_match != MatchManager.Current)
        {
            BindMatch();
        }

        if (!_homePlayer)
        {
            if (Time.unscaledTime >= _nextBindAttempt)
            {
                _nextBindAttempt = Time.unscaledTime + 0.25f;
                BindMatch();
                TryBindHomePlayer();
            }
            return;
        }

        if ((_state == SpectatorState.HomeDeathCamera ||
            _state == SpectatorState.PossessedDeathCamera) &&
            Time.time >= _deathStartedAt + _deathCameraDuration)
        {
            if (_state == SpectatorState.PossessedDeathCamera)
            {
                SetViewedParticipant(null);
            }
            _state = SpectatorState.Spectating;
            SelectRandomLivingTeammate();
        }

        if (_state == SpectatorState.Spectating ||
            _state == SpectatorState.HomeDeathCamera ||
            _state == SpectatorState.PossessedDeathCamera)
        {
            MatchRespawnPolicy respawnPolicy = GetRespawnPolicy();
            float remaining = respawnPolicy.ShowCountdown && _homeLife
                ? _homeLife.RespawnRemaining
                : -1f;
            if (_state == SpectatorState.Spectating)
            {
                HandleSpectatorSwitchInput();
                bool showRespawn = respawnPolicy.ShowCountdown &&
                    _homeLife && _homeLife.HasScheduledRespawn;
                _overlay?.Show(
                    _viewedParticipant != null && _viewedParticipant.Info
                        ? _viewedParticipant.Info.PlayerName
                        : string.Empty,
                    remaining,
                    showRespawn,
                    GetLivingTeammateCount() > 1,
                    CanPossessViewedPlayer());
            }
            else
            {
                _moveHeld = false;
            }

            if (!_exitStarted && remaining >= 0f && remaining <= _respawnExitDuration)
            {
                _exitStarted = true;
                _state = SpectatorState.RespawnTransition;
                _overlay?.BeginRespawnExit();
            }

            if (_state == SpectatorState.Spectating && CanPossessViewedPlayer() &&
                !GameplayModalSession.IsAnyActive &&
                InputMgr.instance && InputMgr.instance.WasPressedThisFrame(GJInputAction.Interact))
            {
                TryRequestPossession();
            }
        }
    }

    public bool TryRequestPossession()
    {
        if (!CanPossessViewedPlayer())
        {
            return false;
        }
        NetworkMgr manager = NetworkMgr.Existing;
        if (manager != null && manager.IsClient)
        {
            manager.SendToHost(NetMessageId.PossessRequest,
                NetProtocol.EncodePossessRequest((byte)_viewedParticipant.Slot));
            return true;
        }
        return TryPossessViewedPlayer();
    }

    public int NetworkPossessedSlot
    {
        get { return _possessionLease != null ? _possessionLease.Slot : -1; }
    }

    public void ApplyNetworkPossessionResult(bool ok, byte slot)
    {
        if (!ok)
        {
            WordNote.ShowTransient("夺舍失败", 2f);
            return;
        }
        if (_state == SpectatorState.Possessing)
        {
            return;
        }
        MatchParticipant target = _match ? _match.GetParticipantBySlot(slot) : null;
        if (target == null || !target.IsAI || !target.Info)
        {
            return;
        }
        PlayerControlAuthorityCtrl targetAuthority =
            target.Info.GetComponent<PlayerControlAuthorityCtrl>();
        if (!targetAuthority || !_homeAuthority)
        {
            return;
        }
        _homeLife?.SuspendAutomaticRespawnUntilRoundReset();
        _homeAuthority.SetAuthority(PlayerControlAuthority.RemotePlayer);
        targetAuthority.SetAuthority(PlayerControlAuthority.LocalPlayer);
        _possessionLease = target;
        _controlledParticipant = target;
        _environment?.SetPresentationOverride(target.Info.gameObject);
        _viewedView?.ReleaseObservation(this);
        _overlay?.HideImmediate();
        _deathDamageCard?.Hide();
        _damageByTarget.Clear();
        _pendingDeathSources.Clear();
        _moveHeld = false;
        _state = SpectatorState.Possessing;
    }

    public void ApplyNetworkPossessionEnd()
    {
        if (_possessionLease == null)
        {
            return;
        }
        RevokePossessionLease(true);
        if (_state == SpectatorState.Possessing)
        {
            _state = SpectatorState.Spectating;
        }
    }

    private void BindMatch()
    {
        MatchManager manager = MatchManager.Current;
        if (_match == manager) return;
        UnbindMatch();
        _match = manager;
        if (_match)
        {
            _match.RoundStateChanged += HandleRoundStateChanged;
            _match.RosterChanged += HandleRosterChanged;
            _match.NetworkDamageApplied += HandleNetworkDamageApplied;
            ResolveHomeParticipant();
        }
    }

    private void UnbindMatch()
    {
        if (_match)
        {
            _match.RoundStateChanged -= HandleRoundStateChanged;
            _match.RosterChanged -= HandleRosterChanged;
            _match.NetworkDamageApplied -= HandleNetworkDamageApplied;
        }
        _match = null;
        _homeParticipant = null;
    }

    private void TryBindHomePlayer()
    {
        if (_homePlayer)
        {
            ResolveHomeParticipant();
            return;
        }
        if (_match)
        {
            IReadOnlyList<MatchParticipant> roster = _match.Roster;
            for (int i = 0; i < roster.Count; i++)
            {
                if (roster[i].IsLocalPlayer && roster[i].IsBound)
                {
                    _homeParticipant = roster[i];
                    BindHomePlayer(roster[i].Info.gameObject);
                    return;
                }
            }
        }

        if (LocalPlayerLocator.TryGet(out GameObject player)) BindHomePlayer(player);
    }

    private void HandleRosterChanged()
    {
        if (!_homePlayer)
        {
            TryBindHomePlayer();
            return;
        }

        ResolveHomeParticipant();
    }

    private void ResolveHomeParticipant()
    {
        _homeParticipant = null;
        if (!_match || !_homePlayer ||
            !_homePlayer.TryGetComponent(out PlayerInfo homeInfo))
        {
            return;
        }

        _homeParticipant = _match.GetParticipant(homeInfo);
        if (_homeParticipant != null) return;

        IReadOnlyList<MatchParticipant> roster = _match.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            if (roster[i].IsLocalPlayer && roster[i].IsBound)
            {
                _homeParticipant = roster[i];
                return;
            }
        }
    }

    private void BindHomePlayer(GameObject player)
    {
        if (!player || player == _homePlayer) return;
        UnbindHomePlayer();
        _homePlayer = player;
        _homeHealth = player.GetComponent<CharacterHealth>();
        _homeLife = player.GetComponent<PlayerLifeCtrl>();
        _homeView = player.GetComponent<PlayerViewEndpoint>();
        _homeAuthority = player.GetComponent<PlayerControlAuthorityCtrl>();
        if (_homeHealth) _homeHealth.Died += HandleHomeDied;
        if (_homeLife) _homeLife.Respawned += HandleHomeRespawned;
        _state = _homeHealth && _homeHealth.IsDead
            ? SpectatorState.HomeDeathCamera
            : SpectatorState.AliveHome;
        if (_state == SpectatorState.HomeDeathCamera)
        {
            _deathStartedAt = Time.time;
        }
        ResolveHomeParticipant();
        if (_state == SpectatorState.AliveHome)
        {
            _controlledParticipant = _homeParticipant;
        }
    }

    private void UnbindHomePlayer()
    {
        if (_homeHealth) _homeHealth.Died -= HandleHomeDied;
        if (_homeLife) _homeLife.Respawned -= HandleHomeRespawned;
        _homePlayer = null;
        _homeHealth = null;
        _homeLife = null;
        _homeView = null;
        _homeAuthority = null;
        _homeParticipant = null;
        _controlledParticipant = null;
    }

    private void HandleHomeDied()
    {
        RevokePossessionLease(true);
        UnbindViewedPlayer();
        _environment?.ClearPresentationOverride();
        _deathStartedAt = Time.time;
        _exitStarted = false;
        _moveHeld = false;
        _controlledParticipant = null;
        _state = SpectatorState.HomeDeathCamera;
        _overlay?.HideImmediate();
        ShowPendingDeathDamage(_homeHealth);
    }

    private void HandleHomeRespawned()
    {
        RevokePossessionLease(true);
        UnbindViewedPlayer();
        _homeView?.SetCameraOutput(true);
        _environment?.ClearPresentationOverride();
        _overlay?.HideImmediate();
        _deathDamageCard?.Hide();
        _damageByTarget.Clear();
        _pendingDeathSources.Clear();
        _lastDeadControlledInfo = null;
        _exitStarted = false;
        _moveHeld = false;
        _controlledParticipant = _homeParticipant;
        _state = SpectatorState.AliveHome;
    }

    private void SelectRandomLivingTeammate()
    {
        List<MatchParticipant> candidates = new List<MatchParticipant>();
        CollectLivingTeammates(candidates);

        SetViewedParticipant(candidates.Count > 0
            ? candidates[Random.Range(0, candidates.Count)]
            : null);
    }

    private void HandleSpectatorSwitchInput()
    {
        if (GameplayModalSession.IsAnyActive)
        {
            _moveHeld = false;
            return;
        }

        if (!InputMgr.instance)
        {
            return;
        }

        float horizontal = InputMgr.instance.ReadVector2(GJInputAction.Move).x;
        if (Mathf.Abs(horizontal) < 0.35f)
        {
            _moveHeld = false;
            return;
        }

        if (_moveHeld)
        {
            return;
        }

        _moveHeld = true;
        SelectRelativeLivingTeammate(horizontal < 0f ? -1 : 1);
    }

    private void SelectRelativeLivingTeammate(int direction)
    {
        List<MatchParticipant> candidates = new List<MatchParticipant>();
        CollectLivingTeammates(candidates);
        if (candidates.Count == 0)
        {
            SetViewedParticipant(null);
            return;
        }

        int currentIndex = candidates.IndexOf(_viewedParticipant);
        if (currentIndex < 0)
        {
            SetViewedParticipant(direction < 0
                ? candidates[candidates.Count - 1]
                : candidates[0]);
            return;
        }

        int nextIndex = (currentIndex + (direction < 0 ? -1 : 1) +
            candidates.Count) % candidates.Count;
        SetViewedParticipant(candidates[nextIndex]);
    }

    private int GetLivingTeammateCount()
    {
        if (!CanObserveTeammates())
        {
            return 0;
        }

        int count = 0;
        IReadOnlyList<MatchParticipant> roster = _match.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            if (IsLivingTeammate(roster[i]))
            {
                count++;
            }
        }
        return count;
    }

    private void CollectLivingTeammates(List<MatchParticipant> results)
    {
        results.Clear();
        if (!CanObserveTeammates())
        {
            return;
        }

        IReadOnlyList<MatchParticipant> roster = _match.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            MatchParticipant candidate = roster[i];
            if (IsLivingTeammate(candidate))
            {
                results.Add(candidate);
            }
        }
    }

    private bool CanObserveTeammates()
    {
        return _match && _homeParticipant != null && _match.Config != null &&
            _match.Config.Mode && _match.Config.Mode.Kind != ModeKind.Solo;
    }

    private bool IsLivingTeammate(MatchParticipant candidate)
    {
        return candidate != null && candidate != _homeParticipant &&
            candidate.IsBound && candidate.Health && !candidate.Health.IsDead &&
            candidate.Team == _homeParticipant.Team;
    }

    private void SetViewedParticipant(MatchParticipant participant)
    {
        if (_viewedParticipant == participant) return;

        CharacterHealth previousHealth = _viewedHealth;
        PlayerViewEndpoint previousView = _viewedView;
        if (previousHealth) previousHealth.Died -= HandleViewedDied;

        _viewedParticipant = participant;
        _viewedHealth = participant != null ? participant.Health : null;
        _viewedView = participant != null && participant.Info
            ? participant.Info.GetComponent<PlayerViewEndpoint>()
            : null;

        if (_viewedView) _viewedView.AcquireObservation(this);
        else _homeView?.SetCameraOutput(true);

        if (previousView) previousView.ReleaseObservation(this);
        if (_viewedView) _homeView?.SetCameraOutput(false);

        if (_viewedHealth) _viewedHealth.Died += HandleViewedDied;
        if (_environment)
        {
            if (participant != null && participant.Info)
                _environment.SetPresentationOverride(participant.Info.gameObject);
            else
                _environment.ClearPresentationOverride();
        }
    }

    private void UnbindViewedPlayer()
    {
        if (_viewedHealth) _viewedHealth.Died -= HandleViewedDied;
        if (_viewedView) _viewedView.ReleaseObservation(this);
        _viewedParticipant = null;
        _viewedHealth = null;
        _viewedView = null;
    }

    private void HandleViewedDied()
    {
        if (_state == SpectatorState.Possessing &&
            _viewedParticipant != null &&
            _viewedParticipant == _possessionLease)
        {
            HandlePossessedBodyDied();
            return;
        }

        SetViewedParticipant(null);
        SelectRandomLivingTeammate();
    }

    private bool CanPossessViewedPlayer()
    {
        return _state == SpectatorState.Spectating &&
            _viewedParticipant != null && _viewedParticipant.IsAI &&
            _viewedParticipant.Health && !_viewedParticipant.Health.IsDead;
    }

    public bool TryPossessViewedPlayer()
    {
        if (!CanPossessViewedPlayer() || !_viewedParticipant.Info) return false;
        PlayerControlAuthorityCtrl targetAuthority =
            _viewedParticipant.Info.GetComponent<PlayerControlAuthorityCtrl>();
        if (!targetAuthority || !_homeAuthority || !_match ||
            !_match.TryBeginPossession(_homeParticipant, _viewedParticipant))
        {
            return false;
        }

        _homeLife?.SuspendAutomaticRespawnUntilRoundReset();
        _homeAuthority.SetAuthority(PlayerControlAuthority.RemotePlayer);
        targetAuthority.SetAuthority(PlayerControlAuthority.LocalPlayer);
        _possessionLease = _viewedParticipant;
        _controlledParticipant = _viewedParticipant;
        _environment?.SetPresentationOverride(_viewedParticipant.Info.gameObject);
        _viewedView?.ReleaseObservation(this);
        _overlay?.HideImmediate();
        _deathDamageCard?.Hide();
        _damageByTarget.Clear();
        _pendingDeathSources.Clear();
        _moveHeld = false;
        _state = SpectatorState.Possessing;
        return true;
    }

    private void HandlePossessedBodyDied()
    {
        MatchParticipant deadPossession = _possessionLease;
        CharacterHealth possessionHealth = deadPossession != null ? deadPossession.Health : null;
        _lastDeadControlledInfo = deadPossession != null ? deadPossession.Info : null;
        if (deadPossession != null && deadPossession.Info &&
            deadPossession.Info.TryGetComponent(
                out PlayerControlAuthorityCtrl targetAuthority))
        {
            targetAuthority.SetAuthority(PlayerControlAuthority.AI);
        }

        _possessionLease = null;
        _controlledParticipant = null;

        if (_homeAuthority)
        {
            _homeAuthority.SetAuthority(PlayerControlAuthority.LocalPlayer);
        }

        _viewedView?.AcquireObservation(this);
        if (_viewedView)
        {
            _homeView?.SetCameraOutput(false);
        }
        if (_environment && deadPossession != null && deadPossession.Info)
        {
            _environment.SetPresentationOverride(deadPossession.Info.gameObject);
        }

        MatchRespawnPolicy respawnPolicy = GetRespawnPolicy();
        if (respawnPolicy.AllowsMidRoundRespawn)
        {
            _homeLife?.RestartAutomaticRespawnCountdown(respawnPolicy.Delay);
        }
        else
        {
            _homeLife?.CancelScheduledRespawn();
        }

        _deathStartedAt = Time.time;
        _exitStarted = false;
        _moveHeld = false;
        _state = SpectatorState.PossessedDeathCamera;
        _overlay?.HideImmediate();
        ShowPendingDeathDamage(possessionHealth);
    }

    private void HandleDamageResolved(DamageResult result)
    {
        if (result == null || !result.WasApplied)
        {
            return;
        }
        ApplyDamageFeedback(result.Instigator, result.Victim, result.Target,
            result.BodyPart, result.AppliedDamage, result.WasKill, result.SourceIconId);
    }

    private void HandleNetworkDamageApplied(NetDamageAppliedMessage message)
    {
        if (message == null || _match == null)
        {
            return;
        }
        MatchParticipant instigator = message.InstigatorSlot < 255
            ? _match.GetParticipantBySlot(message.InstigatorSlot)
            : null;
        MatchParticipant target = message.TargetSlot < 255
            ? _match.GetParticipantBySlot(message.TargetSlot)
            : null;
        if (target == null || !target.Health)
        {
            return;
        }
        ApplyDamageFeedback(instigator != null ? instigator.Info : null,
            target.Info, target.Health, (BodyPart)message.BodyPart,
            message.AppliedDamage, message.WasKill, message.SourceIconId);
    }

    private void ApplyDamageFeedback(PlayerInfo instigator, PlayerInfo victim,
        CharacterHealth target, BodyPart bodyPart, float appliedDamage,
        bool wasKill, string sourceIconId)
    {
        if (!target)
        {
            return;
        }
        PlayerInfo controlledInfo = _controlledParticipant != null
            ? _controlledParticipant.Info
            : _homeHealth && !_homeHealth.IsDead ? _homeHealth.PlayerInfo : null;
        if (controlledInfo && instigator == controlledInfo && target != _homeHealth)
        {
            if (!_damageByTarget.TryGetValue(target, out DamageParts parts))
            {
                parts = new DamageParts();
                _damageByTarget.Add(target, parts);
            }
            parts.Add(bodyPart, appliedDamage);
        }

        if (wasKill && instigator != controlledInfo)
        {
            if (IsDeathCardTarget(target, victim))
            {
                ShowDeathDamageCard(instigator, sourceIconId);
                _lastDeadControlledInfo = null;
                _pendingDeathSources.Remove(target);
            }
            else if (target == _homeHealth ||
                _possessionLease != null && victim == _possessionLease.Info)
            {
                _pendingDeathSources[target] = new DeathSource
                {
                    Instigator = instigator,
                    SourceIconId = sourceIconId
                };
            }
        }

        if (wasKill)
        {
            _damageByTarget.Remove(target);
        }
    }

    private bool IsDeathCardTarget(CharacterHealth target, PlayerInfo victim)
    {
        if (target == _homeHealth)
        {
            return _homeHealth && _homeHealth.IsDead;
        }
        return _lastDeadControlledInfo != null && victim == _lastDeadControlledInfo &&
            _state == SpectatorState.PossessedDeathCamera;
    }

    private void ShowPendingDeathDamage(CharacterHealth target)
    {
        if (!target || !_pendingDeathSources.TryGetValue(target, out DeathSource source))
        {
            return;
        }
        _pendingDeathSources.Remove(target);
        ShowDeathDamageCard(source.Instigator, source.SourceIconId);
        _lastDeadControlledInfo = null;
    }

    private void ShowDeathDamageCard(PlayerInfo instigator, string sourceIconId)
    {
        if (!_deathDamageCard || !instigator ||
            !instigator.TryGetComponent(out CharacterHealth killerHealth))
        {
            _deathDamageCard?.Hide();
            return;
        }
        _damageByTarget.TryGetValue(killerHealth, out DamageParts parts);
        MatchParticipant killer = _match ? _match.GetParticipant(instigator) : null;
        AccountDataService account = killer != null && killer.IsLocalPlayer && !killer.IsAI
            ? AccountDataService.Current : null;
        string avatarId = account != null ? account.AvatarId :
            killer != null ? killer.AvatarId : string.Empty;
        _deathDamageCard.Show(
            instigator.PlayerName,
            killer != null ? killer.ConfiguredModelId : string.Empty,
            avatarId,
            killer != null && killer.IsAI,
            killer != null && killer.IsLocalPlayer,
            account != null ? account.AccountId : string.Empty,
            killer != null ? killer.ParticipantId : string.Empty,
            sourceIconId,
            parts != null ? parts.Head : 0f,
            parts != null ? parts.Upper : 0f,
            parts != null ? parts.Lower : 0f,
            killerHealth.CurrentHealth,
            killerHealth.MaxHealth);
    }

    private void RevokePossessionLease(bool restoreHomeAuthority)
    {
        if (_match && _possessionLease != null)
        {
            _match.EndPossession(_possessionLease);
        }
        if (_possessionLease != null && _possessionLease.Info &&
            _possessionLease.Info.TryGetComponent(
                out PlayerControlAuthorityCtrl targetAuthority))
        {
            targetAuthority.SetAuthority(PlayerControlAuthority.AI);
        }

        _possessionLease = null;
        if (restoreHomeAuthority && _homeAuthority)
        {
            _homeAuthority.SetAuthority(PlayerControlAuthority.LocalPlayer);
        }
        _controlledParticipant = restoreHomeAuthority ? _homeParticipant : null;
    }

    private MatchRespawnPolicy GetRespawnPolicy()
    {
        if (_match)
        {
            return _match.GetRespawnPolicy(_homeParticipant);
        }

        bool enabled = _homeLife && _homeLife.AutoRespawnEnabled;
        return new MatchRespawnPolicy(
            enabled,
            enabled,
            false,
            _homeLife ? _homeLife.RespawnDelay : 10f);
    }

    private void HandleRoundStateChanged(MatchState state)
    {
        if (state == MatchState.MatchOver)
        {
            _deathDamageCard?.Hide();
            return;
        }
        if (state == MatchState.Countdown || state == MatchState.InRound ||
            state == MatchState.Idle)
        {
            ResetForRound();
        }
    }

    public void ResetForRound()
    {
        RevokePossessionLease(true);
        UnbindViewedPlayer();
        _homeView?.SetCameraOutput(true);
        _environment?.ClearPresentationOverride();
        _overlay?.HideImmediate();
        _deathDamageCard?.Hide();
        _damageByTarget.Clear();
        _pendingDeathSources.Clear();
        _lastDeadControlledInfo = null;
        _exitStarted = false;
        _moveHeld = false;
        _state = _homeHealth && _homeHealth.IsDead
            ? SpectatorState.HomeDeathCamera
            : SpectatorState.AliveHome;
        _controlledParticipant = _state == SpectatorState.AliveHome
            ? _homeParticipant
            : null;
    }
}
