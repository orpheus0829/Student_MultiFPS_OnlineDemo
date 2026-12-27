using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public sealed class MatchInputReplayRunner : IDisposable
{
    private sealed class Actor
    {
        public MatchReplayActorBootstrap Bootstrap;
        public GameObject Root;
        public PlayerInfo Info;
        public CharacterHealth Health;
        public PlayerArmorCtrl Armor;
        public PlayerWeaponInventoryCtrl Inventory;
        public WeaponCombatCtrl Combat;
        public PlayerAimCtrl Aim;
        public PlayerMoveCtrl Movement;
        public PlayerViewEndpoint Endpoint;
        public FirstPersonCameraCtrl Camera;
        public PlayerCharacterModelCtrl Models;
        public PlayerWeaponViewCtrl WeaponView;
        public PlayerOperationRouter Router;
        public PlayerLifeCtrl Life;
        public PlayerKinemationViewCtrl Kinemation;
        public int Kills;
        public BombInteractCtrl BombInteraction;
        public PlayerMeleeCombatCtrl Melee;
        public CombatVoiceCtrl Voice;
        public PlayerThrowableCtrl Throwables;
    }

    private sealed class RendererState
    {
        public Renderer Renderer;
        public bool ForceRenderingOff;
    }

    private readonly Dictionary<int, Actor> _actors = new Dictionary<int, Actor>();
    private readonly List<RendererState> _sourceRenderers = new List<RendererState>();
    private readonly Dictionary<Renderer, bool> _hiddenRenderers = new Dictionary<Renderer, bool>();
    private readonly HashSet<Renderer> _replayRenderers = new HashSet<Renderer>();
    private readonly List<Animator> _animators = new List<Animator>();
    private readonly List<ParticleSystem> _particles = new List<ParticleSystem>();
    private readonly HashSet<string> _missingSteps = new HashSet<string>();
    private readonly HashSet<string> _missingContinuations = new HashSet<string>();
    private readonly Dictionary<CharacterHealth, DamageResult> _lastDamageByTarget =
        new Dictionary<CharacterHealth, DamageResult>();
    private readonly HashSet<Animator> _evaluatedAnimators = new HashSet<Animator>();
    private readonly Dictionary<Animator, DirectorUpdateMode> _animatorUpdateModes =
        new Dictionary<Animator, DirectorUpdateMode>();
    private MatchReplayClip _clip;
    private MatchManager _match;
    private Camera _outputCamera;
    private Scene _sourceScene;
    private Scene _scene;
    private GameObject _stagingRoot;
    private GameplaySimulationContext _simulation;
    private ResourceScope _resources;
    private SignalViewUI _signalView;
    private int _instructionIndex;
    private int _bootstrapIndex = -1;
    private int _generation;
    private bool _disposed;
    private bool _visible;
    private long _currentTick = -1;
    private long _evaluatedTick = -1;
    private float _tickDeltaTime;
    private double _time;
    private int _friendlyKills;
    private int _hostileKills;
    private MatchReplayBootstrap _bootstrap;
    private BombRules _bombRules;
    private GameplayMatchLifecycle _lifecycle;
    private bool _executing;
    private PlayerInfo _subtitleSpeaker;
    private string _subtitleText;
    private float _subtitleExpiresAt;
    private readonly System.Diagnostics.Stopwatch _preparationStageClock = new System.Diagnostics.Stopwatch();

    public bool IsReady { get; private set; }
    public int ExecutedInstructionCount { get; private set; }
    public int MissingStepCount { get { return _missingSteps.Count; } }
    public int MissingContinuationCount { get { return _missingContinuations.Count; } }
    public double WorldPreparationMilliseconds { get; private set; }
    public double HiddenPreRollMilliseconds { get; private set; }
    public string PreparationStage { get; private set; } = "idle";
    public double PreparationStageMilliseconds { get { return _preparationStageClock.Elapsed.TotalMilliseconds; } }
    public int WorldBuildCount { get; private set; }
    public float PreparationFrameBudgetMilliseconds { get; set; } = 8f;
    public GameplaySimulationContext Simulation { get { return _simulation; } }
    public Scene Scene { get { return _scene; } }
    public PlayerInfo Viewer
    {
        get
        {
            Actor viewer = FindViewer();
            return viewer != null ? viewer.Info : null;
        }
    }
    public Camera ViewCamera
    {
        get
        {
            Actor viewer = FindViewer();
            return viewer != null && viewer.Endpoint && viewer.Endpoint.ViewCamera
                ? viewer.Endpoint.ViewCamera : _outputCamera;
        }
    }
    public double Time { get { return _time; } }
    public PlayerInfo GetActorInfo(int slot)
    {
        return _actors.TryGetValue(slot, out Actor actor) ? actor.Info : null;
    }
    public event Action<DamageResult> DamageResolved;
    public event Action<PlayerInfo, string, float> VoicePublished;
    public event Action<SignalMessage> SignalPublished;
    public event Action<int, GameObject> ActorReady;

    public async Task PrepareAsync(MatchReplayClip clip, MatchManager match, Camera outputCamera)
    {
        if (_disposed || clip == null || !clip.TryUpgradeForPlayback())
        {
            return;
        }
        bool continuePreparation = IsReady && !_visible && _simulation != null &&
            _clip != null && _clip.Bootstraps.Count > 0 &&
            ReferenceEquals(_clip.Bootstraps[0], clip.Bootstraps[0]) &&
            clip.StartTime >= _clip.StartTime && _instructionIndex <= clip.Instructions.Count;
        Actor previousViewer = FindViewer();
        int previousTeam = previousViewer != null ? previousViewer.Bootstrap.Team : -1;
        if (_clip == null)
        {
            RenderPipelineManager.beginCameraRendering += HandleCameraRendering;
            RenderPipelineManager.endCameraRendering += HandleCameraRendered;
        }
        _clip = clip;
        IsReady = false;
        _match = match;
        _outputCamera = outputCamera;
        int bootstrap = FindBootstrap(clip.StartTime);
        if (bootstrap < 0)
        {
            throw new InvalidOperationException("操作回放缺少起始世界。");
        }
        System.Diagnostics.Stopwatch preparation = System.Diagnostics.Stopwatch.StartNew();
        if (!continuePreparation)
        {
            _sourceScene = ResolveSourceScene(_clip.Bootstraps[bootstrap].SceneName, match);
            await BuildWorldAsync(bootstrap);
            if (_disposed)
            {
                return;
            }
            WorldPreparationMilliseconds = preparation.Elapsed.TotalMilliseconds;
            HiddenPreRollMilliseconds = 0d;
            _instructionIndex = FindInstructionStart(_clip.Bootstraps[bootstrap].Stamp.Sequence);
        }
        else
        {
            Actor viewer = FindViewer();
            if (!IsSolo() && previousTeam >= 0 && viewer != null &&
                viewer.Bootstrap.Team >= 0 && viewer.Bootstrap.Team != previousTeam)
            {
                int friendlyKills = _friendlyKills;
                _friendlyKills = _hostileKills;
                _hostileKills = friendlyKills;
            }
            if (previousViewer != viewer)
            {
                _subtitleSpeaker = null;
                _subtitleText = null;
                _subtitleExpiresAt = 0f;
            }
            foreach (Actor actor in _actors.Values)
            {
                bool observed = actor.Bootstrap.Slot == clip.HighlightSlot;
                if (actor.Endpoint)
                {
                    if (observed)
                    {
                        actor.Endpoint.AcquireSimulationObservation(this);
                    }
                    else
                    {
                        actor.Endpoint.ReleaseObservation(this);
                    }
                    actor.Endpoint.SetCameraOutput(false);
                }
                actor.WeaponView?.SetObservedPresentation(observed);
                actor.Voice?.SetSimulationListener(Viewer);
            }
        }
        SetPreparationStage("preroll");
        preparation.Restart();
        await AdvanceToAsync(clip.StartTime);
        if (_disposed)
        {
            return;
        }
        HiddenPreRollMilliseconds += preparation.Elapsed.TotalMilliseconds;
        RefreshView();
        IsReady = true;
        SetPreparationStage("ready");
        _preparationStageClock.Stop();
    }

    public async Task AdvanceToAsync(double targetTime)
    {
        if (_disposed || _clip == null || _simulation == null)
        {
            return;
        }
        targetTime = Math.Min(targetTime, _clip.EndTime);
        int work = 0;
        System.Diagnostics.Stopwatch batch = System.Diagnostics.Stopwatch.StartNew();
        SetNativeExecution(true);
        try
        {
            while (_instructionIndex < _clip.Instructions.Count)
            {
                MatchReplayInstruction instruction = _clip.Instructions[_instructionIndex];
                if (instruction.Stamp.MatchTime > targetTime &&
                    instruction.Stamp.Tick != _currentTick)
                {
                    break;
                }
                _instructionIndex++;
                if (instruction.Kind == MatchReplayInstructionKind.Bootstrap)
                {
                    if (RequiresWorldRebuild(instruction.BootstrapIndex))
                    {
                        await BuildWorldAsync(instruction.BootstrapIndex);
                        if (_disposed)
                        {
                            return;
                        }
                        SetNativeExecution(true);
                    }
                    continue;
                }
                if (_currentTick != instruction.Stamp.Tick)
                {
                    EvaluateNativeWorld();
                    _currentTick = instruction.Stamp.Tick;
                    _tickDeltaTime = 0f;
                }
                _time = instruction.Stamp.MatchTime;
                _simulation.RoundIndex = instruction.Stamp.RoundIndex;
                if (instruction.Step != null)
                {
                    _simulation.SetClock(instruction.Step);
                    if (instruction.Step.MethodName != "FixedUpdate")
                    {
                        _tickDeltaTime = instruction.Step.DeltaTime;
                    }
                }
                if (instruction.Kind == MatchReplayInstructionKind.AsyncContinuation)
                {
                    SetNativeExecution(false);
                    bool applied = await _simulation.ReleaseAsyncContinuationAsync(
                        instruction.ContinuationId, ResumeNativeExecution);
                    if (_disposed)
                    {
                        return;
                    }
                    if (!applied && TryRecoverLegacyDeathDrop(instruction.ContinuationId))
                    {
                        applied = await _simulation.ReleaseAsyncContinuationAsync(
                            instruction.ContinuationId, ResumeNativeExecution);
                    }
                    SetNativeExecution(true);
                    if (!applied)
                    {
                        _missingContinuations.Add(instruction.ContinuationId);
                        Debug.LogWarning("操作回放找不到异步续体：" + instruction.ContinuationId);
                        throw new InvalidOperationException("回放异步操作与记录不一致。");
                    }
                }
                else if (instruction.Kind == MatchReplayInstructionKind.Step && instruction.Step != null)
                {
                    if (instruction.Step.MethodName == "LateUpdate")
                    {
                        EvaluateNativeWorld();
                    }
                    if (!IsInfrastructureStep(instruction.Step.TargetId) &&
                        !_simulation.ExecuteStep(instruction.Step.TargetId, instruction.Step.MethodName))
                    {
                        ReportMissingStep(instruction.Step);
                        throw new InvalidOperationException("回放对象与记录不一致：" +
                            instruction.Step.TargetId + ":" + instruction.Step.MethodName +
                            "，instruction=" + _instructionIndex + "，matchTime=" + _time);
                    }
                }
                else if (instruction.Kind == MatchReplayInstructionKind.Operation &&
                    instruction.Operation.Kind == GameplayOperationKind.DamageState)
                {
                    CombatDamage.RestoreSimulationState(_simulation, instruction.Operation.Damage);
                }
                else if (instruction.Kind == MatchReplayInstructionKind.Operation &&
                    _actors.TryGetValue(instruction.ActorSlot, out Actor actor) && actor.Router)
                {
                    if (instruction.Operation.Kind == GameplayOperationKind.AccessoryEquipment)
                    {
                        ApplyAccessoryEquipment(actor.Root, instruction.Operation.StringValue);
                    }
                    else if (instruction.Operation.Kind == GameplayOperationKind.GloveSkin)
                    {
                        if (actor.Root.TryGetComponent(out PlayerGloveSkinCtrl gloves))
                        {
                            gloves.ApplySkinSnapshot(instruction.Operation.StringValue);
                        }
                    }
                    else
                    {
                        actor.Router.Execute(instruction.Operation);
                    }
                }
                else if (instruction.Kind == MatchReplayInstructionKind.ParticipantChange &&
                    instruction.ParticipantEvent != null)
                {
                    await ApplyParticipantChangeAsync(instruction.ParticipantEvent.Change);
                    if (_disposed) return;
                }
                else if (instruction.Kind == MatchReplayInstructionKind.Lifecycle &&
                    instruction.Lifecycle != null && _lifecycle)
                {
                    _lifecycle.ApplyState(instruction.Lifecycle);
                    _friendlyKills = 0;
                    _hostileKills = 0;
                }
                ExecutedInstructionCount++;
                work++;
                if (!_visible && work >= 128 && batch.Elapsed.TotalMilliseconds >=
                    Mathf.Clamp(PreparationFrameBudgetMilliseconds, 1f, 50f))
                {
                    work = 0;
                    SetNativeExecution(false);
                    await Task.Yield();
                    if (_disposed)
                    {
                        return;
                    }
                    SetNativeExecution(true);
                    batch.Restart();
                }
            }
            EvaluateNativeWorld();
            TacticalSignalMgr.Existing?.RefreshSimulation(_simulation);
            RefreshView();
        }
        finally
        {
            SetNativeExecution(false);
        }
    }

    private void ResumeNativeExecution()
    {
        if (!_disposed)
        {
            SetNativeExecution(true);
        }
    }

    public MatchReplayFrame CaptureView()
    {
        Actor viewer = FindViewer();
        int team = viewer != null ? viewer.Bootstrap.Team : -1;
        int friendlyTeam = _lifecycle ? _lifecycle.FriendlyTeam :
            _bootstrap != null ? _bootstrap.FriendlyTeam : -1;
        bool swapTeams = team >= 0 && friendlyTeam >= 0 && team != friendlyTeam;
        int baseFriendlyScore = _lifecycle ? _lifecycle.FriendlyScore :
            _bootstrap != null ? _bootstrap.FriendlyScore : 0;
        int baseHostileScore = _lifecycle ? _lifecycle.HostileScore :
            _bootstrap != null ? _bootstrap.HostileScore : 0;
        int friendlyScore = swapTeams ? baseHostileScore : baseFriendlyScore;
        int hostileScore = swapTeams ? baseFriendlyScore : baseHostileScore;
        bool solo = IsSolo();
        if (solo)
        {
            friendlyScore = viewer != null ? viewer.Kills : 0;
            hostileScore = 0;
            foreach (Actor actor in _actors.Values)
            {
                if (actor != viewer)
                {
                    hostileScore = Mathf.Max(hostileScore, actor.Kills);
                }
            }
        }
        else if (!UsesRoundScore())
        {
            friendlyScore += _friendlyKills;
            hostileScore += _hostileKills;
        }
        MatchReplayFrame frame = new MatchReplayFrame
        {
            Time = _time,
            RoundIndex = _lifecycle ? _lifecycle.RoundIndex :
                _simulation != null ? _simulation.RoundIndex : 0,
            MatchState = _lifecycle ? _lifecycle.State :
                _bootstrap != null ? _bootstrap.MatchState : MatchState.InRound,
            FriendlyScore = friendlyScore,
            HostileScore = hostileScore,
            CompletedRoundCount = _lifecycle ? _lifecycle.CompletedRoundCount :
                _bootstrap != null ? _bootstrap.CompletedRoundCount : 0,
            TotalRoundCount = _lifecycle ? _lifecycle.TotalRoundCount :
                _bootstrap != null ? _bootstrap.TotalRoundCount : 0,
            RoundTimeRemaining = _lifecycle ? _lifecycle.RoundTimeRemaining : _bootstrap != null
                ? Mathf.Max(0f, _bootstrap.RoundTimeRemaining - (float)(_time - _bootstrap.Stamp.MatchTime)) : 0f
        };
        if (_bombRules && _bombRules.Bomb)
        {
            BombEntity bomb = _bombRules.Bomb;
            frame.Bomb.Exists = true;
            frame.Bomb.State = bomb.State;
            frame.Bomb.Position = bomb.transform.position;
            frame.Bomb.Rotation = bomb.transform.rotation;
            frame.Bomb.Scale = bomb.transform.lossyScale;
            Actor carrier = FindActor(bomb.Carrier);
            Actor defuser = FindActor(_bombRules.ActiveDefuser);
            frame.Bomb.CarrierSlot = carrier != null ? carrier.Bootstrap.Slot : -1;
            frame.Bomb.DefuserSlot = defuser != null ? defuser.Bootstrap.Slot : -1;
            if (bomb.State == BombEntityState.Planted)
            {
                frame.RoundTimeRemaining = bomb.FuseRemaining;
            }
        }
        foreach (Actor actor in _actors.Values)
        {
            if (!actor.Root)
            {
                continue;
            }
            Camera camera = actor.Endpoint ? actor.Endpoint.ViewCamera : null;
            MatchReplayActorFrame view = new MatchReplayActorFrame
            {
                Slot = actor.Bootstrap.Slot,
                Team = actor.Bootstrap.Team,
                PlayerName = actor.Info ? actor.Info.PlayerName : actor.Bootstrap.PlayerName,
                ModelId = actor.Models ? actor.Models.CurrentModelId : actor.Bootstrap.ModelId,
                Position = actor.Root.transform.position,
                Rotation = actor.Root.transform.rotation,
                CameraPosition = camera ? camera.transform.position : actor.Root.transform.position,
                CameraRotation = camera ? camera.transform.rotation : actor.Root.transform.rotation,
                CameraFieldOfView = camera ? camera.fieldOfView : 60f,
                HealthNormalized = actor.Health
                    ? actor.Health.CurrentHealth / Mathf.Max(1f, actor.Health.MaxHealth) : 0f,
                ArmorNormalized = actor.Armor
                    ? actor.Armor.Armor / Mathf.Max(1f, actor.Armor.MaximumArmor) : 0f,
                HelmetNormalized = actor.Armor
                    ? actor.Armor.HelmetDurability /
                        Mathf.Max(1f, actor.Armor.MaximumHelmetDurability) : 0f,
                HasHelmet = actor.Armor && actor.Armor.HasHelmet,
                IsAlive = actor.Health && !actor.Health.IsDead,
                IsThirdPerson = actor.Camera && actor.Camera.IsThirdPerson,
                AimProgress = actor.Aim ? actor.Aim.AimProgress : 0f,
                CrosshairSpreadDegrees = actor.Combat ? actor.Combat.CurrentSpreadDegrees : 0f,
                MagazineAmmo = actor.Combat ? actor.Combat.MagazineAmmo : 0,
                ReserveAmmo = actor.Combat ? actor.Combat.ReserveAmmo : 0,
                WeaponResourceId = actor.Inventory ? actor.Inventory.CurrentWeaponResourceId : string.Empty,
                IsBombSelected = actor.Inventory && actor.Inventory.IsBombSelected,
                IsBombPlanting = actor.BombInteraction &&
                    actor.BombInteraction.Interaction == BombInteractionType.Plant,
                IsMeleeActive = actor.Melee && actor.Melee.IsPunching,
                MeleeProgress = actor.Melee ? actor.Melee.NormalizedProgress : 0f
            };
            frame.Actors.Add(view);
            if (view.IsAlive)
            {
                if (actor.Bootstrap.Slot == _clip.HighlightSlot ||
                    !solo && team >= 0 && team == actor.Bootstrap.Team)
                {
                    frame.FriendlyAlive++;
                }
                else
                {
                    frame.HostileAlive++;
                }
            }
        }
        return frame;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        RenderPipelineManager.beginCameraRendering -= HandleCameraRendering;
        RenderPipelineManager.endCameraRendering -= HandleCameraRendered;
        _generation++;
        IsReady = false;
        ReleaseWorld();
        _clip = null;
        _match = null;
    }

    public void ActivateView()
    {
        if (!_visible && IsReady)
        {
            SetVisible(true);
            RefreshView();
        }
        ApplyViewOutput();
    }

    private void ApplyViewOutput()
    {
        Actor viewer = FindViewer();
        if (viewer != null && viewer.Endpoint)
        {
            viewer.Endpoint.SetCameraOutput(_visible);
        }
    }

    public void PublishCurrentPresentation()
    {
        if (_visible && _simulation != null && _subtitleSpeaker &&
            _subtitleExpiresAt > _simulation.Time)
        {
            VoicePublished?.Invoke(_subtitleSpeaker, _subtitleText,
                _subtitleExpiresAt - _simulation.Time);
        }
        TacticalSignalMgr manager = TacticalSignalMgr.Existing;
        PlayerInfo viewer = Viewer;
        if (!_visible || !manager || !viewer || _simulation == null)
        {
            return;
        }
        IReadOnlyList<SignalMessage> messages = manager.Messages;
        for (int i = 0; i < messages.Count; i++)
        {
            SignalMessage message = messages[i];
            if (message.Sender && message.Sender.gameObject.scene == _scene &&
                TacticalSignalMgr.CanObserve(message, viewer))
            {
                SignalPublished?.Invoke(message);
            }
        }
    }

    private async Task BuildWorldAsync(int bootstrapIndex)
    {
        if (bootstrapIndex < 0 || bootstrapIndex >= _clip.Bootstraps.Count)
        {
            throw new InvalidOperationException("操作回放起始世界索引无效。");
        }
        bool wasVisible = _visible;
        ReleaseWorld();
        WorldBuildCount++;
        SetPreparationStage("world");
        int generation = ++_generation;
        _bootstrapIndex = bootstrapIndex;
        MatchReplayBootstrap bootstrap = _clip.Bootstraps[bootstrapIndex];
        _bootstrap = bootstrap;
        _time = bootstrap.Stamp.MatchTime;
        _currentTick = -1;
        _evaluatedTick = -1;
        _tickDeltaTime = 0f;
        _friendlyKills = 0;
        _hostileKills = 0;
        _scene = SceneManager.CreateScene("操作回放_" + Guid.NewGuid().ToString("N"),
            new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        _simulation = new GameplaySimulationContext(_scene, true, bootstrap.RandomState);
        _simulation.UsesSceneMap = bootstrap.UsesSceneMap;
        _simulation.DroppedWeaponLifetimeSeconds = bootstrap.DroppedWeaponLifetimeSeconds > 0f
            ? bootstrap.DroppedWeaponLifetimeSeconds : 60f;
        _simulation.AuthoritativeActorStates = _clip.HasAuthoritativeActorStates;
        _simulation.PresentationRandomState = bootstrap.PresentationRandomState;
        _simulation.Mode = bootstrap.Mode;
        _simulation.IsBootstrapping = true;
        _simulation.RoundIndex = bootstrap.Stamp.RoundIndex;
        _simulation.DamageResolved += HandleDamage;
        _simulation.ObjectRegistered += CacheRegisteredObject;
        _simulation.VoicePublished += HandleVoice;
        _simulation.PresentationSuppressed = true;
        ConfigureInitialClock(bootstrap);
        GameplaySimulation.Register(_simulation);
        _resources = new ResourceScope(ResourceMgr.instance);
        _stagingRoot = new GameObject("回放实例准备区");
        _stagingRoot.SetActive(false);
        SceneManager.MoveGameObjectToScene(_stagingRoot, _scene);
        CloneWorld(bootstrap);
        GameObject physicsObject = new GameObject("回放物理时钟");
        SceneManager.MoveGameObjectToScene(physicsObject, _scene);
        physicsObject.AddComponent<GameplaySimulationPhysicsDriver>();
        _simulation.RegisterObject("service.physics", physicsObject);
        SetPreparationStage("actors");
        List<Task> actorPreparations = new List<Task>(bootstrap.Actors.Count);
        for (int i = 0; i < bootstrap.Actors.Count; i++)
        {
            actorPreparations.Add(BuildActorAsync(bootstrap.Actors[i]));
        }
        await Task.WhenAll(actorPreparations);
        if (_disposed || generation != _generation)
        {
            return;
        }
        SetPreparationStage("voices");
        foreach (Actor actor in _actors.Values)
        {
            if (!actor.Voice)
            {
                continue;
            }
            actor.Voice.SetSimulationListener(Viewer);
            await actor.Voice.VoicePreparationTask;
            if (_disposed || generation != _generation)
            {
                return;
            }
            await actor.Voice.RestoreSimulationStateAsync(actor.Bootstrap.Voice);
            if (_disposed || generation != _generation)
            {
                return;
            }
        }
        RestoreWorld(bootstrap);
        SetPreparationStage("dropped weapons");
        if (bootstrap.DroppedWeapons != null)
        {
            for (int i = 0; i < bootstrap.DroppedWeapons.Count; i++)
            {
                DroppedWeaponSimulationState state = bootstrap.DroppedWeapons[i];
                GameObject model;
                if (state.IsThrowable)
                {
                    ThrowableWeaponDefinitionSO throwable = await _resources.LoadAsync<ThrowableWeaponDefinitionSO>(
                        state.ThrowableResourceId);
                    if (_disposed || generation != _generation) return;
                    if (!throwable) throw new InvalidOperationException(
                        "找不到掉落投掷物数据：" + state.ThrowableResourceId);
                    model = await _resources.LoadAsync<GameObject>(throwable.ModelResourceId);
                }
                else
                {
                    WeaponDefinitionSO weapon = await _resources.LoadAsync<WeaponDefinitionSO>(state.WeaponResourceId);
                    if (_disposed || generation != _generation) return;
                    if (!weapon) throw new InvalidOperationException("找不到掉落武器数据：" + state.WeaponResourceId);
                    model = await _resources.LoadAsync<GameObject>(weapon.Resources.WorldModelPrefabResourceId);
                }
                if (_disposed || generation != _generation) return;
                if (!model) throw new InvalidOperationException("找不到掉落装备模型资源。");
                DroppedEquipmentEntity entity = DroppedEquipmentEntity.RestoreSimulationState(state, _simulation, model);
                CacheReplayRenderers(entity.gameObject);
            }
        }
        SetPreparationStage("projectiles");
        if (bootstrap.Projectiles != null)
        {
            for (int i = 0; i < bootstrap.Projectiles.Count; i++)
            {
                WeaponProjectileSimulationState state = bootstrap.Projectiles[i];
                GameObject prefab = await _resources.LoadAsync<GameObject>(state.PrefabResourceId);
                if (_disposed || generation != _generation) return;
                if (!prefab) throw new InvalidOperationException("找不到回放弹丸资源：" + state.PrefabResourceId);
                WeaponProjectileCtrl projectile = WeaponProjectileCtrl.RestoreSimulationState(state, _simulation, prefab);
                CacheRegisteredObject(projectile.gameObject);
            }
        }
        SetPreparationStage("bomb");
        if (bootstrap.Bomb != null && _match && _match.Config != null)
        {
            GameObject rulesObject = new GameObject("回放爆破规则");
            SceneManager.MoveGameObjectToScene(rulesObject, _scene);
            BombRules rules = rulesObject.AddComponent<BombRules>();
            _bombRules = rules;
            rules.Configure(_match.Config.Registry, ResolveBombTeam);
            await rules.InitializeSimulationStateAsync(bootstrap.Bomb, _simulation);
            if (_disposed || generation != _generation)
            {
                return;
            }
        }
        GameObject lifecycleObject = new GameObject("回放比赛状态");
        SceneManager.MoveGameObjectToScene(lifecycleObject, _scene);
        _simulation.RegisterObject(GameplayMatchLifecycle.SimulationObjectId, lifecycleObject);
        _lifecycle = lifecycleObject.AddComponent<GameplayMatchLifecycle>();
        _lifecycle.Configure(bootstrap.Mode, _bombRules);
        _lifecycle.RestoreBootstrap(bootstrap);
        SetPreparationStage("presentation");
        CacheNativeComponents();
        Actor viewer = FindViewer();
        if (viewer != null && viewer.Info)
        {
            GameObject prefab = await _resources.LoadAsync<GameObject>(SignalViewUI.ResourceId);
            if (_disposed || generation != _generation)
            {
                return;
            }
            if (prefab)
            {
                GameObject instance = UnityEngine.Object.Instantiate(prefab, _stagingRoot.transform);
                instance.SetActive(false);
                instance.transform.SetParent(null, false);
                SceneManager.MoveGameObjectToScene(instance, _scene);
                instance.SetActive(true);
                _signalView = instance.GetComponent<SignalViewUI>();
                if (_signalView)
                {
                    await _signalView.ConfigureSimulationReplayAsync(viewer.Info, ViewCamera);
                    if (_disposed || generation != _generation)
                    {
                        return;
                    }
                    _signalView.ReplayPublished += HandleSignal;
                }
            }
        }
        SetPreparationStage("animation");
        SetNativeExecution(true);
        foreach (Actor actor in _actors.Values)
        {
            actor.Kinemation?.PrepareSimulationState();
        }
        SetNativeExecution(false);
        foreach (Actor actor in _actors.Values)
        {
            if (!actor.Kinemation)
            {
                continue;
            }
            await actor.Kinemation.RecoilPreparationTask;
            if (_disposed || generation != _generation)
            {
                return;
            }
        }
        SetNativeExecution(true);
        foreach (Actor actor in _actors.Values)
        {
            actor.Router?.RestoreInitialInputs(actor.Bootstrap.InitialInputs);
            actor.Movement?.RestoreSimulationState(actor.Bootstrap.Move);
            actor.Aim?.RestoreSimulationState(actor.Bootstrap.Aim);
            actor.Combat?.RestoreSimulationState(actor.Bootstrap.Combat);
            actor.Root.GetComponent<WeaponActionCtrl>()?.RestoreSimulationState(actor.Bootstrap.Action);
            actor.Root.GetComponent<PlayerAnimationCtrl>()?.RestoreSimulationState(actor.Bootstrap.Animation);
            actor.Kinemation?.RestoreSimulationState(actor.Bootstrap.Kinemation);
            actor.Camera?.RestoreSimulationState(actor.Bootstrap.Camera);
            FirstPersonCameraMotionCtrl motion = actor.Root.GetComponentInChildren<FirstPersonCameraMotionCtrl>(true);
            motion?.RestoreSimulationState(actor.Bootstrap.CameraMotion);
            if (actor.Life)
            {
                actor.Life.SetAutoRespawn(actor.Bootstrap.AutoRespawnEnabled);
                if (actor.Bootstrap.RespawnDelay >= 0f)
                {
                    actor.Life.SetRespawnDelayOverride(actor.Bootstrap.RespawnDelay);
                }
                PlayerSpawnZone spawnZone = ResolveSpawnZone(
                    actor.Bootstrap.SpawnZoneObjectId, actor.Bootstrap.Team);
                actor.Life.BindSpawnZone(spawnZone);
                actor.Life.RestoreSimulationState();
            }
        }
        if (bootstrap.PendingRespawns != null)
        {
            for (int i = 0; i < bootstrap.PendingRespawns.Count; i++)
            {
                MatchReplayRespawnRequestState request = bootstrap.PendingRespawns[i];
                if (request == null)
                {
                    continue;
                }
                if (!_actors.TryGetValue(request.ActorSlot, out Actor actor) || !actor.Life)
                {
                    throw new InvalidOperationException(
                        "回放待复活对象不存在：slot=" + request.ActorSlot);
                }

                PlayerSpawnZone spawnZone = ResolveSpawnZone(
                    request.ZoneObjectId, actor.Bootstrap.Team);
                if (!spawnZone)
                {
                    throw new InvalidOperationException(
                        "回放待复活区域不存在：" + request.ZoneObjectId);
                }
                if (!spawnZone.RestoreRespawnRequest(actor.Life, request.RemainingTime))
                {
                    throw new InvalidOperationException(
                        "回放待复活状态不一致：slot=" + request.ActorSlot +
                        "，zone=" + request.ZoneObjectId);
                }
            }
        }
        SetNativeExecution(false);
        Physics.SyncTransforms();
        _simulation.RestoreSpawnSequences(bootstrap.SpawnSequences);
        _simulation.RestoreContinuationSequences(bootstrap.ContinuationSequences);
        _simulation.RandomState = bootstrap.RandomState;
        _simulation.PresentationRandomState = bootstrap.PresentationRandomState;
        _simulation.IsBootstrapping = false;
        SetVisible(wasVisible);
    }

    private static Scene ResolveSourceScene(string sceneName, MatchManager match)
    {
        if (!string.IsNullOrWhiteSpace(sceneName))
        {
            Scene named = SceneManager.GetSceneByName(sceneName);
            if (named.IsValid() && named.isLoaded)
            {
                return named;
            }
        }
        if (match)
        {
            for (int i = 0; i < match.Roster.Count; i++)
            {
                MatchParticipant participant = match.Roster[i];
                if (participant != null && participant.Info)
                {
                    return participant.Info.gameObject.scene;
                }
            }
        }
        return SceneManager.GetActiveScene();
    }

    private void ConfigureInitialClock(MatchReplayBootstrap bootstrap)
    {
        if (bootstrap.Clock != null)
        {
            _simulation.SetClock(bootstrap.Clock);
            return;
        }
        for (int i = 0; i < _clip.Instructions.Count; i++)
        {
            MatchReplayInstruction instruction = _clip.Instructions[i];
            if (instruction.Stamp.Sequence >= bootstrap.Stamp.Sequence && instruction.Step != null)
            {
                GameplaySimulationStep step = instruction.Step;
                _simulation.SetClock(0f, 0f, step.TimeScale,
                    step.Time - step.DeltaTime, step.UnscaledTime - step.UnscaledDeltaTime);
                return;
            }
        }
    }

    private async Task ApplyParticipantChangeAsync(MatchParticipantChange change)
    {
        GameplaySimulationContext simulation = _simulation;
        if (simulation == null)
        {
            return;
        }
        simulation.IsRestoringRecordedState = true;
        try
        {
            if (!_actors.TryGetValue(change.Slot, out Actor actor) || !actor.Root)
            {
                return;
            }
            switch (change.Kind)
            {
                case MatchParticipantChangeKind.Health:
                    if (actor.Health && change.Health != null) actor.Health.RestoreSimulationState(change.Health);
                    break;
                case MatchParticipantChangeKind.Armor:
                    actor.Armor?.RestoreSimulationState(change.Armor, change.HasHelmet,
                        change.HelmetDurability > 0f ? change.HelmetDurability : -1f);
                    break;
                case MatchParticipantChangeKind.Weapons:
                    if (actor.Inventory)
                    {
                        if (!string.IsNullOrWhiteSpace(change.PrimaryWeaponResourceId) &&
                            !string.IsNullOrWhiteSpace(change.SidearmWeaponResourceId) &&
                            (actor.Inventory.PrimaryWeaponResourceId != change.PrimaryWeaponResourceId ||
                            actor.Inventory.GetWeaponResourceId(PlayerWeaponInventoryCtrl.SidearmSlot) != change.SidearmWeaponResourceId))
                            await actor.Inventory.ConfigureLoadoutAsync(change.PrimaryWeaponResourceId, change.SidearmWeaponResourceId);
                        else if (string.IsNullOrWhiteSpace(change.PrimaryWeaponResourceId) &&
                            !string.IsNullOrWhiteSpace(change.SidearmWeaponResourceId))
                            await actor.Inventory.ConfigureBombLoadoutAsync(change.SidearmWeaponResourceId);
                        if (change.HasBombSlot) actor.Inventory.AddBombSlot();
                        else if (actor.Inventory.HasBombSlot) await actor.Inventory.RemoveBombSlotAsync();
                        await actor.Inventory.InitializeSimulationSelectionAsync(change.CurrentWeaponIndex);
                        if (change.RespawnLoadout != null)
                        {
                            actor.Inventory.RestoreRespawnLoadout(change.RespawnLoadout);
                        }
                    }
                    break;
                case MatchParticipantChangeKind.Ammo:
                    actor.Combat?.RestoreAmmo(change.Ammo);
                    break;
                case MatchParticipantChangeKind.Throwables:
                    if (actor.Throwables) await actor.Throwables.RestoreInventoryAsync(change.Throwables);
                    break;
                case MatchParticipantChangeKind.Respawn:
                    if (actor.Life && actor.Life.IsDead && change.RespawnRemaining >= 0f)
                    {
                        PlayerSpawnZone zone = ResolveSpawnZone(change.SpawnZoneObjectId, actor.Bootstrap.Team);
                        actor.Life.SetAutoRespawn(change.AutoRespawnEnabled);
                        actor.Life.SetRespawnDelayOverride(change.RespawnDelay);
                        actor.Life.BindSpawnZone(zone);
                        zone?.RestoreRespawnRequest(actor.Life, change.RespawnRemaining);
                    }
                    else if (actor.Life && change.RespawnRemaining < 0f)
                    {
                        actor.Life.CancelScheduledRespawn();
                    }
                    break;
            }
        }
        finally
        {
            simulation.IsRestoringRecordedState = false;
        }
    }

    private void RestoreWorld(MatchReplayBootstrap bootstrap)
    {
        for (int i = 0; i < bootstrap.WorldObjects.Count; i++)
        {
            MatchReplayWorldBootstrap state = bootstrap.WorldObjects[i];
            GameObject instance = _simulation.ResolveRegisteredObject(state.ObjectId);
            if (!instance)
            {
                continue;
            }
            instance.transform.localPosition = state.LocalPosition;
            instance.transform.localRotation = state.LocalRotation;
            instance.transform.localScale = state.LocalScale;
            instance.SetActive(state.ActiveSelf);
            if (state.HasDoor && instance.TryGetComponent(out DoorRotationInteraction door))
            {
                door.RestoreSimulationState(state.Door);
            }
            if (state.HasHealth && instance.TryGetComponent(out CharacterHealth health))
            {
                if (state.HealthState != null)
                {
                    health.RestoreSimulationState(state.HealthState);
                }
                else
                {
                    health.InitializeSimulationState(state.MaxHealth, state.Health, state.IsAlive);
                }
            }
            if (state.HasRangeTarget && instance.TryGetComponent(out RangeTargetCtrl target))
            {
                target.RestoreSimulationState(state.RangeTarget, _simulation);
            }
        }
        if (bootstrap.Doors != null)
        {
            for (int i = 0; i < bootstrap.Doors.Count; i++)
            {
                MatchReplayDoorState state = bootstrap.Doors[i];
                GameObject instance = _simulation.ResolveRegisteredObject(state.ObjectId);
                if (instance && instance.TryGetComponent(out DoorRotationInteraction door))
                    door.RestoreSimulationState(state.State);
            }
        }
    }

    private void CloneWorld(MatchReplayBootstrap bootstrap)
    {
        if (bootstrap.UsesSceneMap)
        {
            GameObject[] sceneRoots = _sourceScene.GetRootGameObjects();
            for (int i = 0; i < sceneRoots.Length; i++)
            {
                GameObject originalRoot = sceneRoots[i];
                if (GameplaySimulation.IsExcludedWorldObject(originalRoot)) continue;
                GameObject cloneRoot = UnityEngine.Object.Instantiate(originalRoot, _stagingRoot.transform);
                RegisterWorldTreeByMapPath(originalRoot.transform, cloneRoot.transform);
                cloneRoot.transform.SetParent(null, true);
                SceneManager.MoveGameObjectToScene(cloneRoot, _scene);
                StripWorldBehaviours(cloneRoot);
                cloneRoot.SetActive(originalRoot.activeSelf);
                CacheReplayRenderers(cloneRoot);
            }
            return;
        }
        Dictionary<string, string> objectIds = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < bootstrap.WorldObjects.Count; i++)
        {
            MatchReplayWorldBootstrap state = bootstrap.WorldObjects[i];
            if (string.IsNullOrEmpty(state.SourcePath))
            {
                continue;
            }
            if (!objectIds.TryAdd(state.SourcePath, state.ObjectId))
            {
                objectIds[state.SourcePath] = string.Empty;
            }
        }
        GameObject[] roots = _sourceScene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject original = roots[i];
            if (GameplaySimulation.IsExcludedWorldObject(original) ||
                !objectIds.ContainsKey(MatchReplayWorldPath.Create(original.transform)))
            {
                continue;
            }
            GameObject clone = UnityEngine.Object.Instantiate(original, _stagingRoot.transform);
            clone.name = original.name;
            RegisterWorldTree(objectIds, original.transform, clone.transform);
            StripWorldBehaviours(clone);
            clone.SetActive(false);
            clone.transform.SetParent(null, true);
            SceneManager.MoveGameObjectToScene(clone, _scene);
            clone.SetActive(original.activeSelf);
            CacheReplayRenderers(clone);
        }
    }

    private void RegisterWorldTreeByMapPath(Transform original, Transform clone)
    {
        if (!original || !clone) return;
        if (GameplaySimulation.IsExcludedWorldObject(original.gameObject))
        {
            UnityEngine.Object.DestroyImmediate(clone.gameObject);
            return;
        }
        _simulation.RegisterObject(MatchReplayWorldPath.BuildNumericObjectId(original), clone.gameObject);
        for (int i = original.childCount - 1; i >= 0; i--)
        {
            if (i < clone.childCount)
                RegisterWorldTreeByMapPath(original.GetChild(i), clone.GetChild(i));
        }
    }

    private PlayerSpawnZone ResolveSpawnZone(string zoneObjectId, int team)
    {
        if (!string.IsNullOrEmpty(zoneObjectId))
        {
            GameObject zoneObject = _simulation.ResolveRegisteredObject(zoneObjectId);
            PlayerSpawnZone zone = zoneObject ? zoneObject.GetComponent<PlayerSpawnZone>() : null;
            if (zone)
            {
                return zone;
            }
        }
        GameObject[] roots = _scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            PlayerSpawnZone[] zones = roots[i].GetComponentsInChildren<PlayerSpawnZone>(true);
            for (int j = 0; j < zones.Length; j++)
            {
                PlayerSpawnZone zone = zones[j];
                if (zone && zone.Mode == PlayerSpawnZoneMode.Team && zone.Team == team)
                {
                    return zone;
                }
            }
        }
        return null;
    }

    private void RegisterWorldTree(IReadOnlyDictionary<string, string> objectIds, Transform original, Transform clone)
    {
        if (!original || !clone)
        {
            return;
        }
        if (GameplaySimulation.IsExcludedWorldObject(original.gameObject) ||
            !objectIds.TryGetValue(MatchReplayWorldPath.Create(original), out string objectId))
        {
            UnityEngine.Object.DestroyImmediate(clone.gameObject);
            return;
        }
        if (string.IsNullOrEmpty(objectId))
        {
            throw new InvalidOperationException("操作回放世界路径重复：" + MatchReplayWorldPath.Create(original));
        }
        _simulation.RegisterObject(objectId, clone.gameObject);
        Renderer[] renderers = original.GetComponents<Renderer>();
        for (int i = 0; i < renderers.Length; i++)
        {
            _sourceRenderers.Add(new RendererState
            {
                Renderer = renderers[i],
                ForceRenderingOff = renderers[i].forceRenderingOff
            });
        }
        for (int i = original.childCount - 1; i >= 0; i--)
        {
            RegisterWorldTree(objectIds, original.GetChild(i), clone.GetChild(i));
        }
    }

    private static void StripWorldBehaviours(GameObject clone)
    {
        MonoBehaviour[] behaviours = clone.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = behaviours.Length - 1; i >= 0; i--)
        {
            MonoBehaviour behaviour = behaviours[i];
            if (!behaviour || IsWorldBehaviour(behaviour))
            {
                continue;
            }
            UnityEngine.Object.DestroyImmediate(behaviour);
        }
        AudioSource[] sources = clone.GetComponentsInChildren<AudioSource>(true);
        for (int i = 0; i < sources.Length; i++)
        {
            sources[i].playOnAwake = false;
            sources[i].Stop();
        }
        Light[] lights = clone.GetComponentsInChildren<Light>(true);
        for (int i = 0; i < lights.Length; i++)
        {
            lights[i].enabled = false;
        }
        AudioListener[] listeners = clone.GetComponentsInChildren<AudioListener>(true);
        for (int i = 0; i < listeners.Length; i++)
        {
            listeners[i].enabled = false;
        }
    }

    private static bool IsWorldBehaviour(MonoBehaviour behaviour)
    {
        return behaviour is PlayerInfo || behaviour is DoorRotationInteraction || behaviour is WorldInteractable ||
            behaviour is RangeTargetCtrl || behaviour is CharacterHealth || behaviour is BodyHitbox ||
            behaviour is PlayerArmorCtrl || behaviour is BombSite || behaviour is BombEntity ||
            behaviour is PlayerSpawnZone ||
            behaviour is BombDefuseInteraction || behaviour is BombDefuseWireView ||
            behaviour is BombExplosionEffect;
    }

    private async Task BuildActorAsync(MatchReplayActorBootstrap bootstrap)
    {
        int generation = _generation;
        string resourceId = string.IsNullOrWhiteSpace(bootstrap.PrefabResourceId)
            ? "character.ai_player.prefab" : bootstrap.PrefabResourceId;
        GameObject prefab = await _resources.LoadAsync<GameObject>(resourceId);
        if (_disposed || generation != _generation)
        {
            return;
        }
        if (!prefab)
        {
            throw new InvalidOperationException("操作回放无法加载角色预制体：" + resourceId);
        }
        GameObject instance = UnityEngine.Object.Instantiate(prefab, _stagingRoot.transform);
        instance.SetActive(false);
        instance.transform.SetParent(null, false);
        SceneManager.MoveGameObjectToScene(instance, _scene);
        _simulation.RegisterActor(bootstrap.Slot, instance, bootstrap.Team);
        DisableActorInput(instance);
        if (instance.TryGetComponent(out WeaponAccessoryCtrl accessories))
        {
            accessories.ApplyEquipmentSnapshot(bootstrap.Accessories ?? new AccountAccessoryData());
        }
        instance.TryGetComponent(out PlayerGloveSkinCtrl gloveSkin);
        if (gloveSkin)
        {
            gloveSkin.ApplySkinSnapshot(bootstrap.GloveSkinResourceId);
        }
        instance.transform.SetPositionAndRotation(bootstrap.Position, bootstrap.Rotation);
        CacheReplayRenderers(instance);
        instance.SetActive(true);
        Actor actor = new Actor
        {
            Bootstrap = bootstrap,
            Root = instance,
            Info = instance.GetComponent<PlayerInfo>(),
            Health = instance.GetComponent<CharacterHealth>(),
            Armor = instance.GetComponent<PlayerArmorCtrl>(),
            Inventory = instance.GetComponent<PlayerWeaponInventoryCtrl>(),
            Combat = instance.GetComponent<WeaponCombatCtrl>(),
            Aim = instance.GetComponent<PlayerAimCtrl>(),
            Movement = instance.GetComponent<PlayerMoveCtrl>(),
            Endpoint = instance.GetComponent<PlayerViewEndpoint>(),
            Camera = instance.GetComponentInChildren<FirstPersonCameraCtrl>(true),
            Models = instance.GetComponent<PlayerCharacterModelCtrl>(),
            WeaponView = instance.GetComponent<PlayerWeaponViewCtrl>(),
            Throwables = instance.GetComponent<PlayerThrowableCtrl>(),
            Router = PlayerOperationRouter.GetOrAdd(instance),
            Life = instance.GetComponent<PlayerLifeCtrl>(),
            Kinemation = instance.GetComponent<PlayerKinemationViewCtrl>(),
            Kills = bootstrap.Kills,
            BombInteraction = instance.GetComponent<BombInteractCtrl>(),
            Melee = instance.GetComponent<PlayerMeleeCombatCtrl>(),
            Voice = instance.GetComponent<CombatVoiceCtrl>()
        };
        _actors[bootstrap.Slot] = actor;
        if (actor.Inventory)
        {
            actor.Inventory.ActiveSlotChanged += HandleWeaponChanged;
        }
        if (actor.Info)
        {
            actor.Info.SetPlayerName(bootstrap.PlayerName);
        }
        if (instance.TryGetComponent(out PlayerControlAuthorityCtrl authority))
        {
            authority.SetAuthority(PlayerControlAuthority.Replay);
        }
        if (instance.TryGetComponent(out PlayerLifeCtrl life))
        {
            life.SetAutoRespawn(false);
            life.CancelScheduledRespawn();
        }
        await Task.Yield();
        if (_disposed || generation != _generation)
        {
            return;
        }
        if (actor.Models && !string.IsNullOrWhiteSpace(bootstrap.ModelId))
        {
            await actor.Models.SwitchModelAsync(bootstrap.ModelId);
            if (_disposed || generation != _generation)
            {
                return;
            }
        }
        if (actor.Inventory)
        {
            if (!string.IsNullOrWhiteSpace(bootstrap.PrimaryWeaponResourceId) &&
                !string.IsNullOrWhiteSpace(bootstrap.SidearmWeaponResourceId))
            {
                await actor.Inventory.ConfigureLoadoutAsync(
                    bootstrap.PrimaryWeaponResourceId, bootstrap.SidearmWeaponResourceId);
                if (_disposed || generation != _generation)
                {
                    return;
                }
            }
            else if (!string.IsNullOrWhiteSpace(bootstrap.SidearmWeaponResourceId))
            {
                await actor.Inventory.ConfigureBombLoadoutAsync(bootstrap.SidearmWeaponResourceId);
                if (_disposed || generation != _generation)
                {
                    return;
                }
            }
            if (bootstrap.RespawnLoadout != null)
            {
                actor.Inventory.RestoreRespawnLoadout(bootstrap.RespawnLoadout);
            }
            if (bootstrap.HasBombSlot) actor.Inventory.AddBombSlot();
            await actor.Inventory.InitializeSimulationSelectionAsync(bootstrap.CurrentWeaponIndex);
            if (_disposed || generation != _generation)
            {
                return;
            }
        }
        if (actor.WeaponView)
        {
            await actor.WeaponView.ViewPreparationTask;
            if (_disposed || generation != _generation)
            {
                return;
            }
            instance.GetComponent<WeaponActionCtrl>()?.CancelCurrentAction(
                WeaponActionCancelReason.WeaponChanged, true);
        }
        if (accessories)
        {
            await accessories.PrepareCurrentPresentationAsync();
            if (_disposed || generation != _generation)
            {
                return;
            }
        }
        if (actor.Kinemation)
        {
            await actor.Kinemation.RecoilPreparationTask;
            if (_disposed || generation != _generation)
            {
                return;
            }
        }
        if (instance.TryGetComponent(out WeaponFeedbackCtrl feedback))
        {
            await feedback.PreparationTask;
            if (_disposed || generation != _generation)
            {
                return;
            }
        }
        if (instance.TryGetComponent(out BulletImpactCtrl impact))
        {
            await impact.PreparationTask;
            if (_disposed || generation != _generation)
            {
                return;
            }
        }
        SetActorControlsEnabled(instance);
        if (actor.Health)
        {
            if (bootstrap.HealthState != null)
            {
                actor.Health.RestoreSimulationState(bootstrap.HealthState);
            }
            else
            {
                actor.Health.InitializeSimulationState(bootstrap.MaxHealth, bootstrap.Health, bootstrap.IsAlive);
            }
        }
        if (instance.TryGetComponent(out PlayerSpawnProtectionCtrl protection))
        {
            protection.RestoreSimulationState(bootstrap.Protection);
        }
        if (actor.Armor)
        {
            actor.Armor.ClearEquipment();
            actor.Armor.Refill(bootstrap.Armor);
            actor.Armor.RestoreSimulationState(bootstrap.Armor, bootstrap.HasHelmet,
                bootstrap.HelmetDurability > 0f ? bootstrap.HelmetDurability : -1f);
        }
        if (actor.Throwables && bootstrap.Throwables != null)
        {
            await actor.Throwables.RestoreInventoryAsync(bootstrap.Throwables);
            if (_disposed || generation != _generation) return;
        }
        actor.Combat?.SetCurrentAmmo(bootstrap.MagazineAmmo, bootstrap.ReserveAmmo);
        if (actor.Camera)
        {
            if (bootstrap.Camera != null)
            {
                actor.Camera.RestoreSimulationState(bootstrap.Camera);
            }
            else
            {
                actor.Camera.SetThirdPerson(bootstrap.IsThirdPerson);
                actor.Camera.SetAimDirection(bootstrap.CameraRotation * Vector3.forward);
            }
        }
        if (actor.Router)
        {
            await actor.Router.PrepareAsync();
            if (_disposed || generation != _generation)
            {
                return;
            }
            actor.Router.Execute(new GameplayOperation
            {
                Kind = GameplayOperationKind.MovementLock,
                BoolValue = bootstrap.MovementLocked
            });
        }
        if (actor.Combat)
        {
            await actor.Combat.ProjectilePreparationTask;
            if (_disposed || generation != _generation)
            {
                return;
            }
        }
        if (actor.Melee)
        {
            await actor.Melee.PreparationTask;
            if (_disposed || generation != _generation)
            {
                return;
            }
        }
        if (actor.Endpoint)
        {
            if (bootstrap.Slot == _clip.HighlightSlot)
            {
                actor.Endpoint.AcquireSimulationObservation(this);
            }
            actor.Endpoint.SetCameraOutput(false);
        }
        if (actor.WeaponView)
        {
            actor.WeaponView.SetObservedPresentation(bootstrap.Slot == _clip.HighlightSlot);
        }
        if (gloveSkin)
        {
            await gloveSkin.PreparationTask;
            if (_disposed || generation != _generation) return;
        }
        CacheRegisteredObject(instance);
        ActorReady?.Invoke(bootstrap.Slot, instance);
    }

    private static void ApplyAccessoryEquipment(GameObject actor, string json)
    {
        if (!actor || !actor.TryGetComponent(out WeaponAccessoryCtrl accessories))
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidOperationException("操作回放的装扮数据为空。");
        }
        if (!AccountAccessoryData.TryReadJson(json, out AccountAccessoryData snapshot))
        {
            throw new InvalidOperationException("操作回放的装扮数据无效。");
        }
        accessories.ApplyEquipmentSnapshot(snapshot);
    }

    private static void DisableActorInput(GameObject instance)
    {
        MonoBehaviour[] behaviours = instance.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour behaviour = behaviours[i];
            if (behaviour is PlayerInputCtrl || behaviour is LobbyPlayerInputCtrl ||
                behaviour is AIPlayerCtrl || behaviour is LocalPlayerSpectatorCtrl ||
                behaviour is PlayerSignalCtrl || behaviour is BombEconomyPlayerCtrl ||
                behaviour is PlayerControlAuthorityApplier)
            {
                behaviour.enabled = false;
            }
        }
    }

    private static void SetActorControlsEnabled(GameObject instance)
    {
        Behaviour[] components = instance.GetComponentsInChildren<Behaviour>(true);
        for (int i = 0; i < components.Length; i++)
        {
            Behaviour component = components[i];
            if (component is PlayerActionCtrl || component is PlayerMoveCtrl ||
                component is PlayerAimCtrl || component is WeaponCombatCtrl ||
                component is WeaponActionCtrl || component is PlayerMeleeCombatCtrl ||
                component is PlayerAnimationCtrl || component is FirstPersonCameraCtrl ||
                component is FirstPersonCameraMotionCtrl)
            {
                component.enabled = true;
            }
            if (component is Camera || component is AudioListener)
            {
                component.enabled = false;
            }
        }
    }

    private void CacheNativeComponents()
    {
        _animators.Clear();
        _particles.Clear();
        GameObject[] roots = _scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            _animators.AddRange(roots[i].GetComponentsInChildren<Animator>(true));
            _particles.AddRange(roots[i].GetComponentsInChildren<ParticleSystem>(true));
        }
        for (int i = 0; i < _animators.Count; i++)
        {
            PrepareNativeAnimator(_animators[i]);
        }
        for (int i = 0; i < _particles.Count; i++)
        {
            if (_particles[i])
            {
                _particles[i].Pause(false);
            }
        }
    }

    private void CacheRegisteredObject(GameObject instance)
    {
        if (!instance || instance.scene != _scene)
        {
            return;
        }
        CacheReplayRenderers(instance);
        Animator[] animators = instance.GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < animators.Length; i++)
        {
            if (!_animators.Contains(animators[i]))
            {
                PrepareNativeAnimator(animators[i]);
                _animators.Add(animators[i]);
            }
        }
        ParticleSystem[] particles = instance.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particles.Length; i++)
        {
            if (!_particles.Contains(particles[i]))
            {
                _particles.Add(particles[i]);
                particles[i].Pause(false);
            }
        }
    }

    private void HandleWeaponChanged(int slot, string resourceId)
    {
        foreach (Actor actor in _actors.Values)
        {
            CacheRegisteredObject(actor.Root);
        }
    }

    private void SetNativeExecution(bool executing)
    {
        if (_executing == executing)
        {
            return;
        }
        for (int i = 0; i < _animators.Count; i++)
        {
            PrepareNativeAnimator(_animators[i]);
        }
        _executing = executing;
        if (!executing)
        {
            RefreshReplayRendererVisibility();
            for (int i = 0; i < _particles.Count; i++)
            {
                if (_particles[i] && _particles[i].gameObject.scene == _scene)
                {
                    _particles[i].Pause(false);
                }
            }
        }
    }

    private void PrepareNativeAnimator(Animator animator)
    {
        if (!animator || !animator.playableGraph.IsValid())
        {
            return;
        }
        PlayableGraph graph = animator.playableGraph;
        if (animator.gameObject.scene != _scene)
        {
            if (_animatorUpdateModes.TryGetValue(animator, out DirectorUpdateMode previousMode))
            {
                graph.SetTimeUpdateMode(previousMode);
                _animatorUpdateModes.Remove(animator);
            }
            return;
        }
        if (!_animatorUpdateModes.ContainsKey(animator))
        {
            _animatorUpdateModes.Add(animator, graph.GetTimeUpdateMode());
        }
        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
    }

    private void EvaluateNativeWorld()
    {
        if (_currentTick < 0 || _evaluatedTick == _currentTick || _simulation == null)
        {
            return;
        }
        _evaluatedTick = _currentTick;
        float deltaTime = Mathf.Max(0f, _tickDeltaTime);
        if (deltaTime <= 0f)
        {
            return;
        }
        if (_simulation.AuthoritativeActorStates)
        {
            WeaponProjectileCtrl.SimulatePresentation(_simulation);
        }
        _evaluatedAnimators.Clear();
        foreach (Actor actor in _actors.Values)
        {
            if (actor.Kinemation && actor.Kinemation.SimulationAnimator &&
                actor.Kinemation.gameObject.scene == _scene &&
                actor.Kinemation.SimulationAnimator.enabled &&
                actor.Kinemation.EvaluateSimulationAnimation(deltaTime))
            {
                _evaluatedAnimators.Add(actor.Kinemation.SimulationAnimator);
            }
        }
        for (int i = 0; i < _animators.Count; i++)
        {
            Animator animator = _animators[i];
            if (animator && animator.enabled && !_evaluatedAnimators.Contains(animator) &&
                animator.gameObject.scene == _scene &&
                animator.gameObject.activeInHierarchy && animator.runtimeAnimatorController)
            {
                animator.Update(deltaTime);
            }
        }
        for (int i = 0; i < _particles.Count; i++)
        {
            ParticleSystem particle = _particles[i];
            if (particle && particle.gameObject.scene == _scene && particle.gameObject.activeInHierarchy)
            {
                particle.Simulate(deltaTime, false, false, false);
                particle.Pause(false);
            }
        }
    }

    private void RefreshView()
    {
        Actor viewer = FindViewer();
        if (viewer == null || !viewer.Root || !_outputCamera)
        {
            return;
        }
        Camera source = viewer.Endpoint ? viewer.Endpoint.ViewCamera : null;
        if (source)
        {
            _outputCamera.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            _outputCamera.fieldOfView = source.fieldOfView;
            _outputCamera.nearClipPlane = source.nearClipPlane;
            _outputCamera.farClipPlane = source.farClipPlane;
            _outputCamera.cullingMask = source.cullingMask;
        }
        viewer.WeaponView?.SetObservedPresentation(true);
        _signalView?.SetReplayViewer(viewer.Info, ViewCamera);
    }

    private Actor FindViewer()
    {
        if (_clip != null && _actors.TryGetValue(_clip.HighlightSlot, out Actor viewer))
        {
            return viewer;
        }
        return null;
    }

    private void SetVisible(bool visible)
    {
        bool changed = _visible != visible;
        _visible = visible;
        RefreshReplayRendererVisibility();
        if (_simulation != null)
        {
            _simulation.PresentationSuppressed = !visible;
        }
        for (int i = 0; i < _sourceRenderers.Count; i++)
        {
            RendererState state = _sourceRenderers[i];
            if (state.Renderer && state.Renderer.gameObject.scene == _sourceScene)
            {
                state.Renderer.forceRenderingOff = visible || state.ForceRenderingOff;
            }
        }
        if (_signalView)
        {
            _signalView.gameObject.SetActive(visible);
        }
        ApplyViewOutput();
        if (changed)
        {
            foreach (Actor actor in _actors.Values)
            {
                if (!actor.Voice)
                {
                    continue;
                }
                if (visible)
                {
                    actor.Voice.ResumeSimulationPresentation();
                }
                else
                {
                    actor.Voice.StopSimulationPresentation();
                }
            }
        }
    }

    private void HandleDamage(DamageResult result)
    {
        if (result != null && result.Target && result.WasApplied)
        {
            _lastDamageByTarget[result.Target] = result;
        }
        if (_visible)
        {
            DamageResolved?.Invoke(result);
        }
        if (result == null || !result.WasKill || !result.Target)
        {
            return;
        }
        Actor viewer = FindViewer();
        Actor attacker = FindActor(result.Instigator);
        Actor victim = FindActor(result.Target.PlayerInfo);
        if (viewer == null || attacker == null || victim == null ||
            attacker == victim || !IsSolo() && attacker.Bootstrap.Team == victim.Bootstrap.Team)
        {
            return;
        }
        attacker.Kills++;
        int attackerTeam = _simulation.GetTeam(result.Instigator);
        if (!IsSolo() && attackerTeam >= 0 && attackerTeam == viewer.Bootstrap.Team ||
            result.Instigator.gameObject == viewer.Root)
        {
            _friendlyKills++;
        }
        else
        {
            _hostileKills++;
        }
    }

    private bool TryRecoverLegacyDeathDrop(string continuationId)
    {
        if (_clip == null || _clip.HasAuthoritativeActorStates || _bootstrap == null ||
            string.IsNullOrWhiteSpace(continuationId)) return false;
        string decoded = Uri.UnescapeDataString(continuationId);
        string[] parts = decoded.Split('|');
        if (parts.Length != 3 || parts[0].IndexOf("continuation.actor.", StringComparison.Ordinal) != 0 ||
            parts[1] != nameof(PlayerWeaponWorldInteractionCtrl) ||
            parts[2].IndexOf(nameof(PlayerWeaponWorldInteractionCtrl) + ".await.7.", StringComparison.Ordinal) < 0)
            return false;
        string actorPart = parts[0].Substring("continuation.".Length);
        if (actorPart.IndexOf("actor.", StringComparison.Ordinal) != 0 ||
            !int.TryParse(actorPart.Substring("actor.".Length), out int slot) ||
            !_actors.TryGetValue(slot, out Actor actor) ||
            !actor.Root || !actor.Health || !actor.Life || actor.Life.IsDead ||
            !actor.Inventory || string.IsNullOrWhiteSpace(actor.Inventory.PrimaryWeaponResourceId))
            return false;
        string[] idParts = parts[2].Split('.');
        if (idParts.Length == 0 || !long.TryParse(idParts[idParts.Length - 1], out long sequence))
            return false;
        string source = parts[0].Substring("continuation.".Length) + "|" + parts[1] + "|";
        long previousDeathDrops = GetBootstrapContinuationSequence(source +
            nameof(PlayerWeaponWorldInteractionCtrl) + ".await.4");
        if (sequence != previousDeathDrops + 1 ||
            !HasFutureContinuation(actorPart, parts[1], nameof(PlayerWeaponWorldInteractionCtrl) + ".await.4." + sequence) ||
            !HasFutureContinuation(actorPart, parts[1], "dropped_weapon.data." + sequence) ||
            !HasFutureContinuation(actorPart, parts[1], "dropped_weapon.model." + sequence) ||
            !HasFutureContinuation(actorPart, parts[1], nameof(PlayerWeaponWorldInteractionCtrl) + ".await.8." + sequence))
            return false;
        DamageResult previousHit = _lastDamageByTarget.TryGetValue(actor.Health, out DamageResult hit)
            ? hit : null;
        PlayerInfo instigator = previousHit != null && previousHit.Instigator != actor.Info
            ? previousHit.Instigator : null;
        DamageRequest request = new DamageRequest(actor.Health, actor.Health.CurrentHealth)
        {
            Instigator = instigator,
            SourceId = previousHit != null ? previousHit.SourceId : string.Empty,
            SourceName = previousHit != null ? previousHit.SourceName : string.Empty,
            SourceIconId = previousHit != null ? previousHit.SourceIconId : string.Empty,
            SourceWeaponCategory = previousHit != null ? previousHit.SourceWeaponCategory : null,
            BodyPart = previousHit != null ? previousHit.BodyPart : BodyPart.UpperBody,
            HitDistance = previousHit != null ? previousHit.HitDistance : 0f,
            HitDirection = previousHit != null ? previousHit.HitDirection : Vector3.zero,
            BypassArmor = true
        };
        request.HitPoint = previousHit != null && previousHit.HasHitPoint
            ? previousHit.HitPoint : actor.Root.transform.position + Vector3.up;
        CharacterHealthSimulationState state = actor.Health.CaptureSimulationState();
        state.CurrentHealth = 0f;
        state.IsDead = true;
        state.HasRecoveryTime = false;
        state.RecoveryTimeRemaining = 0f;
        float damage = actor.Health.CurrentHealth;
        actor.Health.ApplySimulationDamage(state, damage, true);
        GameplaySimulation.PublishDamage(new DamageResult(DamageOutcome.Kill, request,
            actor.Info, damage, damage, 0f, 0, previousHit != null ? previousHit.KillScore : 0));
        return actor.Life.IsDead;
    }

    private long GetBootstrapContinuationSequence(string source)
    {
        if (_bootstrap.ContinuationSequences == null) return 0;
        for (int i = 0; i < _bootstrap.ContinuationSequences.Count; i++)
        {
            GameplayContinuationSequence sequence = _bootstrap.ContinuationSequences[i];
            if (sequence != null && string.Equals(sequence.Source, source, StringComparison.Ordinal))
                return sequence.Sequence;
        }
        return 0;
    }

    private bool HasFutureContinuation(string actorId, string componentType, string channel)
    {
        string expected = "continuation." + Uri.EscapeDataString(actorId + "|" + componentType + "|" + channel);
        for (int i = _instructionIndex; i < _clip.Instructions.Count; i++)
        {
            MatchReplayInstruction instruction = _clip.Instructions[i];
            if (instruction.Kind == MatchReplayInstructionKind.AsyncContinuation &&
                string.Equals(instruction.ContinuationId, expected, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private int ResolveBombTeam(PlayerInfo player)
    {
        return _simulation != null ? _simulation.GetTeam(player) : -1;
    }

    private Actor FindActor(PlayerInfo player)
    {
        if (!player)
        {
            return null;
        }
        foreach (Actor actor in _actors.Values)
        {
            if (actor.Info == player)
            {
                return actor;
            }
        }
        return null;
    }

    private bool IsSolo()
    {
        if (_simulation != null)
        {
            return _simulation.Mode == ModeKind.Solo;
        }
        return _match && _match.Config != null && _match.Config.Mode &&
            _match.Config.Mode.Kind == ModeKind.Solo;
    }

    private bool UsesRoundScore()
    {
        return _match && _match.Config != null && _match.Config.Mode &&
            (_match.Config.Mode.Kind == ModeKind.Bomb ||
                _match.Config.Mode.WinCondition == WinConditionType.RoundWins);
    }

    private void HandleVoice(PlayerInfo speaker, string text, float duration, float distance)
    {
        Actor viewer = FindViewer();
        if (viewer == null || !viewer.Info || !speaker)
        {
            return;
        }
        bool own = viewer.Info == speaker;
        bool friendly = !IsSolo() && viewer.Bootstrap.Team >= 0 &&
            viewer.Bootstrap.Team == _simulation.GetTeam(speaker);
        if ((own || friendly) && (own || Vector3.Distance(
            viewer.Root.transform.position, speaker.transform.position) <= distance))
        {
            _subtitleSpeaker = speaker;
            _subtitleText = text;
            _subtitleExpiresAt = _simulation.Time + Mathf.Max(0f, duration);
            if (_visible)
            {
                VoicePublished?.Invoke(speaker, text, duration);
            }
        }
    }

    private void HandleSignal(SignalMessage message)
    {
        message.MatchCreatedAt = _time;
        if (_visible)
        {
            SignalPublished?.Invoke(message);
        }
    }

    private void SetPreparationStage(string stage)
    {
        PreparationStage = stage;
        _preparationStageClock.Restart();
    }

    private bool RequiresWorldRebuild(int bootstrapIndex)
    {
        if (bootstrapIndex < 0 || bootstrapIndex >= _clip.Bootstraps.Count ||
            _clip.Bootstraps[bootstrapIndex] == null)
        {
            throw new InvalidOperationException("操作回放起始世界索引无效。");
        }
        return _bootstrap == null || _bootstrap.Stamp.RoundIndex !=
            _clip.Bootstraps[bootstrapIndex].Stamp.RoundIndex;
    }

    private int FindBootstrap(double time)
    {
        int selected = -1;
        for (int i = 0; i < _clip.Bootstraps.Count; i++)
        {
            if (_clip.Bootstraps[i].Stamp.MatchTime <= time)
            {
                selected = i;
            }
        }
        return selected;
    }

    private int FindInstructionStart(long sequence)
    {
        for (int i = 0; i < _clip.Instructions.Count; i++)
        {
            if (_clip.Instructions[i].Stamp.Sequence >= sequence)
            {
                return i;
            }
        }
        return _clip.Instructions.Count;
    }

    private static bool IsInfrastructureStep(string targetId)
    {
        if (string.IsNullOrEmpty(targetId))
        {
            return false;
        }
        return targetId.EndsWith("|AIPlayerCtrl", StringComparison.Ordinal) ||
            targetId.EndsWith("|PlayerInputCtrl", StringComparison.Ordinal) ||
            targetId.EndsWith("|LobbyPlayerInputCtrl", StringComparison.Ordinal) ||
            targetId.EndsWith("|PlayerSignalCtrl", StringComparison.Ordinal) ||
            targetId.EndsWith("|MatchManager", StringComparison.Ordinal);
    }

    private void ReportMissingStep(GameplaySimulationStep step)
    {
        string key = step.TargetId + ":" + step.MethodName;
        if (_missingSteps.Add(key))
        {
            Debug.LogWarning("操作回放找不到功能步骤：" + key + "；" +
                _simulation.StepResolutionFailure + "；frame=" + step.FrameCount +
                "；instruction=" + _instructionIndex + "；matchTime=" + _time);
        }
    }

    private void CacheReplayRenderers(GameObject instance)
    {
        if (!instance || instance.scene != _scene)
        {
            return;
        }
        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            _replayRenderers.Add(renderers[i]);
        }
    }

    private void HandleCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (_visible || !_scene.IsValid() || !_scene.isLoaded)
        {
            return;
        }
        foreach (Renderer renderer in _replayRenderers)
        {
            if (renderer && renderer.gameObject.scene == _scene)
            {
                _hiddenRenderers[renderer] = renderer.forceRenderingOff;
                renderer.forceRenderingOff = true;
            }
        }
    }

    private void HandleCameraRendered(ScriptableRenderContext context, Camera camera)
    {
        RefreshReplayRendererVisibility();
    }

    private void RefreshReplayRendererVisibility()
    {
        foreach (KeyValuePair<Renderer, bool> pair in _hiddenRenderers)
        {
            if (pair.Key)
            {
                pair.Key.forceRenderingOff = pair.Value;
            }
        }
        _hiddenRenderers.Clear();
    }

    private void ReleaseWorld()
    {
        _bombRules = null;
        _lifecycle = null;
        if (_signalView)
        {
            _signalView.ReplayPublished -= HandleSignal;
            _signalView.gameObject.SetActive(false);
            _signalView = null;
        }
        foreach (Actor actor in _actors.Values)
        {
            if (actor.Endpoint)
            {
                actor.Endpoint.ReleaseObservation(this);
            }
            if (actor.Inventory)
            {
                actor.Inventory.ActiveSlotChanged -= HandleWeaponChanged;
            }
        }
        if (_scene.IsValid() && _scene.isLoaded)
        {
            GameObject[] roots = _scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                roots[i].SetActive(false);
            }
        }
        for (int i = 0; i < _sourceRenderers.Count; i++)
        {
            RendererState state = _sourceRenderers[i];
            if (state.Renderer)
            {
                state.Renderer.forceRenderingOff = state.ForceRenderingOff;
            }
        }
        _sourceRenderers.Clear();
        _hiddenRenderers.Clear();
        _replayRenderers.Clear();
        _actors.Clear();
        _animators.Clear();
        _particles.Clear();
        _evaluatedAnimators.Clear();
        foreach (KeyValuePair<Animator, DirectorUpdateMode> pair in _animatorUpdateModes)
        {
            if (pair.Key && pair.Key.playableGraph.IsValid())
            {
                pair.Key.playableGraph.SetTimeUpdateMode(pair.Value);
            }
        }
        _animatorUpdateModes.Clear();
        _subtitleSpeaker = null;
        _subtitleText = null;
        _subtitleExpiresAt = 0f;
        _executing = false;
        if (_simulation != null)
        {
            TacticalSignalMgr.Existing?.ClearSimulation(_simulation);
            _simulation.DamageResolved -= HandleDamage;
            _simulation.ObjectRegistered -= CacheRegisteredObject;
            _simulation.VoicePublished -= HandleVoice;
            GameplaySimulation.Unregister(_simulation);
            _simulation = null;
        }
        if (_scene.IsValid() && _scene.isLoaded)
        {
            SceneManager.UnloadSceneAsync(_scene);
        }
        _resources?.Dispose();
        _resources = null;
        _stagingRoot = null;
        _visible = false;
    }
}
