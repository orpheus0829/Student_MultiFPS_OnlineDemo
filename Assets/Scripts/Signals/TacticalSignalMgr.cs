using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

public sealed class SignalMessage
{
    public long Sequence { get; internal set; }
    public PlayerInfo Sender { get; internal set; }
    public int SenderTeam { get; internal set; }
    public int RoundIndex { get; internal set; }
    public string SignalId { get; internal set; }
    public Vector3 Position { get; internal set; }
    public Color Color { get; internal set; }
    public float CreatedAt { get; internal set; }
    public double MatchCreatedAt { get; internal set; }
    public float Duration { get; internal set; }
    public string IconResourceId { get; internal set; }
    public string WeaponResourceId { get; internal set; }
    public string EnemyModelId { get; internal set; }
    public string Notice { get; internal set; }
    public SignalCharacterLine Voice { get; internal set; }
    internal Transform FollowTarget { get; set; }
    internal Vector3 FollowLocalPosition { get; set; }
    internal SignalTargetKind TargetKind { get; set; }
    internal CharacterHealth TargetHealth { get; set; }
    internal BombEntity TargetBomb { get; set; }
    internal DroppedEquipmentEntity TargetWeapon { get; set; }
}

public sealed class TacticalSignalMgr : BaseMgr<TacticalSignalMgr>
{
    private readonly List<SignalMessage> _messages = new List<SignalMessage>();
    private readonly Dictionary<PlayerInfo, float> _nextSendTimes = new Dictionary<PlayerInfo, float>();
    private readonly List<PlayerInfo> _expiredSenders = new List<PlayerInfo>();
    private long _sequence;
    private ResourceScope _resources;

    public IReadOnlyList<SignalMessage> Messages { get { return _messages; } }
    public Task PendingPublication { get; private set; } = Task.CompletedTask;
    public event Action<SignalMessage> Published;

    protected override void Awake()
    {
        base.Awake();
        _resources = new ResourceScope(ResourceMgr.instance);
    }

    private void OnDestroy()
    {
        _resources?.Dispose();
        Published = null;
    }

    private void Update()
    {
        RefreshSimulation(null);
    }

    public void RefreshSimulation(GameplaySimulationContext context)
    {
        for (int i = _messages.Count - 1; i >= 0; i--)
        {
            SignalMessage message = _messages[i];
            if (context != null && (!message.Sender || message.Sender.gameObject.scene != context.Scene))
            {
                continue;
            }
            RefreshTarget(message);
            if (GameplaySimulation.UnscaledTime(message.Sender) > message.CreatedAt + message.Duration + 0.6f ||
                !IsCurrent(message))
            {
                _messages.RemoveAt(i);
            }
        }
        _expiredSenders.Clear();
        foreach (KeyValuePair<PlayerInfo, float> pair in _nextSendTimes)
        {
            if (!pair.Key)
            {
                _expiredSenders.Add(pair.Key);
            }
        }
        for (int i = 0; i < _expiredSenders.Count; i++)
        {
            _nextSendTimes.Remove(_expiredSenders[i]);
        }
    }

    public void ClearSimulation(GameplaySimulationContext context)
    {
        if (context == null)
        {
            return;
        }
        for (int i = _messages.Count - 1; i >= 0; i--)
        {
            SignalMessage message = _messages[i];
            if (!message.Sender || message.Sender.gameObject.scene == context.Scene)
            {
                _messages.RemoveAt(i);
            }
        }
        _expiredSenders.Clear();
        foreach (KeyValuePair<PlayerInfo, float> pair in _nextSendTimes)
        {
            if (!pair.Key || pair.Key.gameObject.scene == context.Scene)
            {
                _expiredSenders.Add(pair.Key);
            }
        }
        for (int i = 0; i < _expiredSenders.Count; i++)
        {
            _nextSendTimes.Remove(_expiredSenders[i]);
        }
    }

    public bool TrySend(SignalCatalogSO catalog, PlayerInfo sender, Ray ray, string selectedId = null)
    {
        if (!catalog || !sender || !sender.isActiveAndEnabled ||
            !sender.TryGetComponent(out CharacterHealth health) || health.IsDead ||
            _nextSendTimes.TryGetValue(sender, out float next) && GameplaySimulation.UnscaledTime(sender) < next ||
            !IsPlayable(sender))
        {
            return false;
        }
        SignalTarget target;
        SignalDefinition definition;
        if (string.IsNullOrEmpty(selectedId))
        {
            definition = SignalTargetResolver.ResolveQuick(catalog, sender, ray, out target);
        }
        else
        {
            definition = catalog.Find(selectedId);
            if (definition == null || !definition.ShowInWheel)
            {
                return false;
            }
            target = SignalTargetResolver.Resolve(sender, ray, definition);
        }
        if (definition == null)
        {
            return false;
        }
        MatchManager match = MatchManager.Current;
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(sender);
        bool replay = simulation != null && simulation.IsReplay;
        MatchParticipant participant = !replay && match ? match.GetParticipant(sender) : null;
        SignalMessage message = new SignalMessage
        {
            Sequence = ++_sequence,
            Sender = sender,
            SenderTeam = replay ? simulation.GetTeam(sender) : participant != null ? participant.Team : -1,
            RoundIndex = replay ? simulation.RoundIndex : match ? match.RoundIndex : 0,
            SignalId = definition.Id,
            Position = target.Position,
            Color = definition.Color,
            CreatedAt = GameplaySimulation.UnscaledTime(sender),
            Duration = definition.Duration,
            IconResourceId = target.Recognized || string.IsNullOrWhiteSpace(definition.FallbackIconResourceId)
                ? definition.IconResourceId : definition.FallbackIconResourceId,
            EnemyModelId = SignalTargetResolver.GetModelId(target.Enemy),
            WeaponResourceId = target.WeaponResourceId,
            Notice = definition.FormatNotice(sender.PlayerName),
            Voice = definition.FindLine(SignalTargetResolver.GetModelId(sender)),
            FollowTarget = target.FollowTarget,
            FollowLocalPosition = target.FollowTarget ? target.FollowTarget.InverseTransformPoint(target.Position) : Vector3.zero,
            TargetKind = definition.TargetKind
        };
        if (message.FollowTarget)
        {
            message.TargetHealth = message.FollowTarget.GetComponent<CharacterHealth>();
            message.TargetBomb = message.FollowTarget.GetComponent<BombEntity>();
            DroppedEquipmentEntity equipment = message.FollowTarget.GetComponent<DroppedEquipmentEntity>();
            message.TargetWeapon = equipment && equipment.IsWeapon ? equipment : null;
        }
        _nextSendTimes[sender] = GameplaySimulation.UnscaledTime(sender) + catalog.Cooldown;
        PendingPublication = PublishAsync(message, definition);
        return true;
    }

    private async Task PublishAsync(SignalMessage message, SignalDefinition definition)
    {
        if (!string.IsNullOrWhiteSpace(message.WeaponResourceId))
        {
            try
            {
                WeaponDefinitionSO weapon = await GameplaySimulation.AwaitAsync(message.Sender,
                    _resources.LoadAsync<WeaponDefinitionSO>(message.WeaponResourceId), "signal.weapon");
                if (weapon)
                {
                    message.Notice = definition.FormatNotice(message.Sender ? message.Sender.PlayerName : string.Empty,
                        weapon.Basic.WeaponName);
                    if (!string.IsNullOrWhiteSpace(weapon.Basic.SilhouetteResourceId))
                    {
                        message.IconResourceId = weapon.Basic.SilhouetteResourceId;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("读取标记枪械失败：" + exception.Message);
            }
            finally
            {
                _resources.Release<WeaponDefinitionSO>(message.WeaponResourceId);
            }
        }
        if (!this || !IsCurrent(message))
        {
            return;
        }
        message.CreatedAt = GameplaySimulation.UnscaledTime(message.Sender);
        RefreshTarget(message);
        int sceneCount = 0;
        int oldestIndex = -1;
        for (int i = 0; i < _messages.Count; i++)
        {
            if (_messages[i].Sender && _messages[i].Sender.gameObject.scene == message.Sender.gameObject.scene)
            {
                sceneCount++;
                if (oldestIndex < 0)
                {
                    oldestIndex = i;
                }
            }
        }
        if (sceneCount >= 16 && oldestIndex >= 0)
        {
            _messages.RemoveAt(oldestIndex);
        }
        _messages.Add(message);
        MatchManager match = MatchManager.Current;
        bool replay = GameplaySimulation.IsReplay(message.Sender);
        if (!replay && match && match.GetParticipant(message.Sender) != null)
        {
            message.MatchCreatedAt = match.MatchTimelineTime;
        }
        if (!replay)
        {
            SignalReactionDispatcher.React(message, definition);
        }
        if (message.Sender && message.Voice != null &&
            message.Sender.TryGetComponent(out CombatVoiceCtrl voice))
        {
            voice.SpeakSignal(message.Voice.Text, message.Voice.AudioResourceId);
        }
        Published?.Invoke(message);
    }

    private static void RefreshTarget(SignalMessage message)
    {
        Transform target = message.FollowTarget;
        if (!target)
        {
            return;
        }
        bool valid = target.gameObject.activeInHierarchy && message.Sender &&
            target.gameObject.scene == message.Sender.gameObject.scene;
        if (message.TargetKind == SignalTargetKind.Enemy)
        {
            valid &= CombatDamage.CanDamage(message.TargetHealth, message.Sender);
        }
        else if (message.TargetKind == SignalTargetKind.Bomb)
        {
            BombEntity bomb = message.TargetBomb;
            valid &= bomb && bomb.isActiveAndEnabled &&
                (bomb.State == BombEntityState.OnGround || bomb.State == BombEntityState.Planted);
        }
        else if (message.TargetKind == SignalTargetKind.Weapon)
        {
            DroppedEquipmentEntity weapon = message.TargetWeapon;
            valid &= weapon && weapon.IsWeapon && weapon.isActiveAndEnabled;
        }
        if (!valid)
        {
            message.FollowTarget = null;
            return;
        }
        message.Position = target.TransformPoint(message.FollowLocalPosition);
    }

    public static bool CanObserve(SignalMessage message, PlayerInfo viewer)
    {
        if (message == null || !IsCurrent(message) ||
            !SignalTargetResolver.CanObserve(message.Sender, viewer))
        {
            return false;
        }
        MatchManager match = MatchManager.Current;
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(message.Sender);
        if (simulation != null && simulation.IsReplay)
        {
            return simulation.GetTeam(message.Sender) == message.SenderTeam;
        }
        MatchParticipant sender = match ? match.GetParticipant(message.Sender) : null;
        return sender == null ? message.SenderTeam < 0 : sender.Team == message.SenderTeam;
    }

    private static bool IsCurrent(SignalMessage message)
    {
        if (!message.Sender)
        {
            return false;
        }
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(message.Sender);
        if (simulation != null && simulation.IsReplay)
        {
            return simulation.RoundIndex == message.RoundIndex && simulation.IsPlayable;
        }
        MatchManager match = MatchManager.Current;
        return message.Sender && (!match || match.RoundIndex == message.RoundIndex) && IsPlayable();
    }

    public static bool IsPlayable()
    {
        MatchManager match = MatchManager.Current;
        return !SceneTransitionService.IsLoading && (!match || match.State != MatchState.MatchOver &&
            match.State != MatchState.RoundOver);
    }

    public static bool IsPlayable(Component owner)
    {
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(owner);
        return simulation != null && simulation.IsReplay ? simulation.IsPlayable : IsPlayable();
    }
}
