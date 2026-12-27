using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Profiling;

public sealed class MatchReplayRecorder
{
    private static readonly ProfilerMarker AnchorMarker = new ProfilerMarker("GunDemo.MatchReplay.CaptureAnchor");
    private static readonly ProfilerMarker ClipMarker = new ProfilerMarker("GunDemo.MatchReplay.CreateClip");
    private const double MotionAnchorInterval = 5d;
    private const double AnchorRetryInterval = 0.5d;
    private readonly MatchHighlightConfig _config;
    private readonly MatchReplayInstructionStream _instructions = new MatchReplayInstructionStream();
    private readonly List<MatchReplayBootstrap> _bootstraps = new List<MatchReplayBootstrap>();
    private readonly List<int> _bootstrapInstructionIndices = new List<int>();
    private readonly List<bool> _roundStartBootstraps = new List<bool>();
    private readonly Dictionary<int, MatchReplayBootstrap> _clipOrigins = new Dictionary<int, MatchReplayBootstrap>();
    private readonly Dictionary<int, MatchHighlightPeak> _personalPeaks =
        new Dictionary<int, MatchHighlightPeak>();
    private readonly Dictionary<GameObject, MatchParticipant> _operationParticipants =
        new Dictionary<GameObject, MatchParticipant>();
    private readonly GameplaySimulationStep _clockStep = new GameplaySimulationStep();
    private GameplaySimulationContext _simulation;
    private MatchManager _manager;
    private MatchHighlightPeak _candidatePeak;
    private double _roundStartedAt;
    private double _nextAnchorTime;
    private double _lastTime;
    private long _sequence;
    private int _firstFrame;
    private bool _recording;
    private GameplaySimulationPhysicsDriver _physicsDriver;

    public MatchReplayRecorder(MatchHighlightConfig config)
    {
        _config = config ?? new MatchHighlightConfig(null);
    }

    public void Tick(double matchTime)
    {
        _lastTime = matchTime;
        if (!_recording || !_manager || _manager.State != MatchState.InRound || matchTime < _nextAnchorTime)
            return;

        _nextAnchorTime = matchTime + AnchorRetryInterval;
        if (_simulation.HasPendingAsyncContinuations || ThrowableEffectBase.HasActiveEffects(_simulation.Scene) ||
            DroppedEquipmentEntity.HasPendingDetonations(_simulation.Scene) ||
            WeaponProjectileCtrl.HasActiveProjectiles(_simulation)) return;
        foreach (GameObject actor in _simulation.Actors)
        {
            if (!actor || actor.TryGetComponent(out PlayerThrowableCtrl throwing) && throwing.IsThrowing ||
                actor.TryGetComponent(out PlayerThrowableStatusCtrl status) && status.IsAffected ||
                actor.TryGetComponent(out PlayerWeaponWorldInteractionCtrl interaction) && interaction.IsWeaponPickupLocked)
                return;
        }
        CaptureAnchor(_manager, false);
    }

    public void BeginRound(MatchManager manager)
    {
        if (!_config.Enabled || !manager || manager.Config == null ||
            !manager.Config.Mode || manager.Roster.Count == 0)
        {
            return;
        }

        StopSubscriptions();
        _manager = manager;
        _lastTime = manager.MatchTimelineTime;
        _roundStartedAt = _lastTime;
        PruneUnusedBootstraps();
        if (_bootstraps.Count == 0)
        {
            _firstFrame = Time.frameCount;
        }
        PlayerInfo firstActor = null;
        for (int i = 0; i < manager.Roster.Count; i++)
        {
            MatchParticipant participant = manager.Roster[i];
            if (participant != null && participant.Info && participant.Health)
            {
                firstActor = participant.Info;
                break;
            }
        }
        if (!firstActor)
        {
            return;
        }
        Scene scene = firstActor.gameObject.scene;
        uint seed = unchecked((uint)(manager.RoundIndex + 1) * 2654435761u);
        _simulation = new GameplaySimulationContext(scene, false, seed);
        _simulation.UsesSceneMap = true;
        _simulation.RoundIndex = manager.RoundIndex;
        _simulation.AuthoritativeActorStates = true;
        _simulation.Mode = manager.Config.Mode.Kind;
        _simulation.IsPlayable = manager.State == MatchState.InRound;
        GameplaySimulation.Register(_simulation);
        _simulation.RegisterObject(GameplayMatchLifecycle.SimulationObjectId,
            manager.SimulationLifecycle.gameObject);
        if (!_physicsDriver)
        {
            GameObject driver = new GameObject("对局模拟物理时钟");
            SceneManager.MoveGameObjectToScene(driver, scene);
            _physicsDriver = driver.AddComponent<GameplaySimulationPhysicsDriver>();
        }
        _simulation.RegisterObject("service.physics", _physicsDriver.gameObject);
        GameplayMatchLifecycleState lifecycle = manager.CaptureLifecycleState();
        manager.SimulationLifecycle.RestoreState(lifecycle);
        foreach (MatchParticipant participant in manager.Roster)
        {
            if (participant != null && participant.Info && participant.Health)
                _simulation.RegisterActor(participant.Slot, participant.Info.gameObject, participant.Team);
        }
        CaptureAnchor(manager, true);
        manager.ParticipantStateChanged += HandleParticipantChange;
        _simulation.StepRecorded += HandleStep;
        _simulation.OperationRecorded += HandleOperation;
        _simulation.AsyncContinuationRecorded += HandleAsyncContinuation;
        _recording = true;
    }

    private void CaptureAnchor(MatchManager manager, bool roundStart)
    {
        using (AnchorMarker.Auto())
        {
            GameplayMatchLifecycleState lifecycle = manager.CaptureLifecycleState();
            MatchReplayBootstrap bootstrap = new MatchReplayBootstrap
            {
                DroppedWeaponLifetimeSeconds = _simulation.DroppedWeaponLifetimeSeconds,
                Stamp = CreateTimestamp(),
                Clock = CaptureClockCopy(),
                SceneName = _simulation.Scene.name,
                UsesSceneMap = true,
                ParticipantEventCount = _instructions.ParticipantEvents.Count,
                Mode = manager.Config.Mode.Kind,
                RandomState = _simulation.RandomState,
                PresentationRandomState = _simulation.PresentationRandomState,
                MatchState = manager.State,
                FriendlyScore = lifecycle.FriendlyScore,
                HostileScore = lifecycle.HostileScore,
                FriendlyTeam = manager.LocalTeam,
                CompletedRoundCount = manager.CompletedRoundCount,
                TotalRoundCount = manager.TotalRoundCount,
                RoundTimeRemaining = manager.RoundTimeRemaining,
                RuleTimeRemaining = lifecycle.RuleTimeRemaining,
                HasTimeLimit = lifecycle.HasTimeLimit
            };
            for (int i = 0; i < manager.Roster.Count; i++)
            {
                MatchParticipant participant = manager.Roster[i];
                if (participant == null || !participant.Info || !participant.Health)
                {
                    continue;
                }
                MatchReplayActorBootstrap actor = roundStart
                    ? CaptureActor(participant) : CaptureMotion(participant);
                bootstrap.Actors.Add(actor);
                if (!roundStart || !participant.Info.TryGetComponent(out PlayerLifeCtrl life) ||
                    !life.HasScheduledRespawn) continue;
                bootstrap.PendingRespawns.Add(new MatchReplayRespawnRequestState
                {
                    ActorSlot = participant.Slot,
                    ZoneObjectId = actor.SpawnZoneObjectId,
                    QueueOrder = life.SpawnZone.GetRespawnQueueOrder(life),
                    RemainingTime = life.RespawnRemaining
                });
            }
            bootstrap.PendingRespawns.Sort((a, b) => a.QueueOrder.CompareTo(b.QueueOrder));
            MatchReplayWorldPath.CaptureDoors(_simulation, bootstrap);
            bootstrap.Bomb = MatchReplayBombBootstrap.Capture(manager.BombRuntime, _simulation);
            bootstrap.SpawnSequences = _simulation.CaptureSpawnSequences();
            bootstrap.ContinuationSequences = _simulation.CaptureContinuationSequences();
            if (roundStart)
            {
                bootstrap.DroppedWeapons = DroppedEquipmentEntity.CaptureSimulationStates(_simulation);
                bootstrap.Projectiles = WeaponProjectileCtrl.CaptureSimulationStates(_simulation);
            }
            _bootstraps.Add(bootstrap);
            _bootstrapInstructionIndices.Add(_instructions.Count);
            _roundStartBootstraps.Add(roundStart);
            _instructions.AddBootstrap(bootstrap.Stamp, _bootstraps.Count - 1, bootstrap.Clock);
            _nextAnchorTime = _lastTime + MotionAnchorInterval;
        }
    }

    public void SelectPeak(MatchHighlightPeak peak)
    {
        if (_config.Enabled && peak != null)
        {
            _candidatePeak = peak;
            _personalPeaks[peak.ParticipantSlot] = peak;
            PruneUnusedBootstraps();
        }
    }

    public void SelectPersonalPeak(MatchHighlightPeak peak)
    {
        if (!_config.Enabled || peak == null ||
            (_personalPeaks.TryGetValue(peak.ParticipantSlot, out MatchHighlightPeak previous) &&
            peak.Score <= previous.Score))
        {
            return;
        }

        _personalPeaks[peak.ParticipantSlot] = peak;
        if (_candidatePeak == null || peak.Score > _candidatePeak.Score)
        {
            _candidatePeak = peak;
        }
        PruneUnusedBootstraps();
    }

    private void PruneUnusedBootstraps()
    {
        HashSet<int> selectedRounds = new HashSet<int>();
        foreach (MatchHighlightPeak peak in _personalPeaks.Values)
        {
            selectedRounds.Add(peak.RoundIndex);
        }
        int currentRound = _manager ? _manager.RoundIndex : -1;
        for (int i = 0; i < _bootstraps.Count; i++)
        {
            MatchReplayBootstrap bootstrap = _bootstraps[i];
            if (bootstrap == null || _roundStartBootstraps[i] ||
                selectedRounds.Contains(bootstrap.Stamp.RoundIndex) ||
                bootstrap.Stamp.RoundIndex == currentRound)
            {
                continue;
            }
            _clipOrigins.Remove(i);
            _bootstraps[i] = null;
        }
    }

    public void SuspendRound()
    {
        _recording = false;
        StopSubscriptions();
    }

    public void RecordLifecycle(GameplayMatchLifecycleState state)
    {
        if (!_recording || !_manager || state == null)
        {
            return;
        }
        _instructions.AddLifecycle(CreateTimestamp(), state, CaptureClock());
    }

    public MatchReplayClip BuildClip(MatchConfig matchConfig, IReadOnlyList<MatchParticipant> roster)
    {
        MatchReplayClip clip = CreateClip(matchConfig, roster, _candidatePeak);
        FinishRecording();
        return clip;
    }

    public IReadOnlyDictionary<int, MatchReplayClip> BuildPersonalClips(
        MatchConfig matchConfig, IReadOnlyList<MatchParticipant> roster)
    {
        Dictionary<int, MatchReplayClip> clips = new Dictionary<int, MatchReplayClip>();
        foreach (KeyValuePair<int, MatchHighlightPeak> entry in _personalPeaks)
        {
            MatchReplayClip clip = CreateClip(matchConfig, roster, entry.Value);
            if (clip != null && clip.IsValid)
            {
                clips.Add(entry.Key, clip);
            }
        }

        if (roster != null)
        {
            for (int i = 0; i < roster.Count; i++)
            {
                MatchParticipant participant = roster[i];
                if (participant == null || clips.ContainsKey(participant.Slot))
                {
                    continue;
                }

                MatchReplayClip clip = CreateClip(matchConfig, roster, CreateFallbackPeak(participant));
                if (clip != null && clip.IsValid)
                {
                    clips.Add(participant.Slot, clip);
                }
            }
        }

        FinishRecording();
        return clips;
    }

    private MatchHighlightPeak CreateFallbackPeak(MatchParticipant participant)
    {
        for (int i = 0; i < _bootstraps.Count; i++)
        {
            MatchReplayBootstrap bootstrap = _bootstraps[i];
            if (bootstrap == null || bootstrap.Stamp.MatchTime >= _lastTime)
            {
                continue;
            }

            for (int actorIndex = 0; actorIndex < bootstrap.Actors.Count; actorIndex++)
            {
                if (bootstrap.Actors[actorIndex].Slot != participant.Slot)
                {
                    continue;
                }

                double peakTime = Math.Min(_lastTime,
                    bootstrap.Stamp.MatchTime + _config.PreRollDuration);
                return new MatchHighlightPeak(participant, 0f, peakTime,
                    bootstrap.Stamp.MatchTime, 0, bootstrap.Stamp.RoundIndex, string.Empty, false);
            }
        }
        return null;
    }

    private void FinishRecording()
    {
        _recording = false;
        StopSubscriptions();
        if (_physicsDriver)
        {
            UnityEngine.Object.Destroy(_physicsDriver.gameObject);
            _physicsDriver = null;
        }
    }

    public MatchReplayClip CreatePreviewClip(MatchConfig matchConfig, IReadOnlyList<MatchParticipant> roster)
    {
        if (_candidatePeak == null || _lastTime < _candidatePeak.PeakTime + _config.PostRollDuration)
        {
            return null;
        }
        return CreateClip(matchConfig, roster, _candidatePeak);
    }

    private MatchReplayClip CreateClip(MatchConfig matchConfig,
        IReadOnlyList<MatchParticipant> roster, MatchHighlightPeak peak)
    {
        if (!_config.Enabled || peak == null || _bootstraps.Count == 0 ||
            _instructions.Count < 2)
        {
            return null;
        }
        using var measurement = ClipMarker.Auto();
        double start = Math.Max(0d, Math.Min(
            peak.PeakTime - _config.PreRollDuration,
            peak.FirstEventTime));
        double end = Math.Min(_lastTime, peak.PeakTime + _config.PostRollDuration);
        start = Math.Max(start, end - _config.MaximumClipDuration);
        int originIndex = -1;
        for (int i = 0; i < _bootstraps.Count; i++)
        {
            MatchReplayBootstrap candidate = _bootstraps[i];
            if (candidate == null || candidate.Stamp.RoundIndex != peak.RoundIndex ||
                candidate.Stamp.MatchTime > peak.PeakTime)
            {
                continue;
            }
            if (originIndex < 0 || candidate.Stamp.MatchTime <= start)
            {
                originIndex = i;
            }
        }
        if (originIndex < 0)
        {
            return null;
        }
        MatchReplayBootstrap origin = _bootstraps[originIndex];
        start = Math.Max(start, origin.Stamp.MatchTime);
        if (end <= start)
        {
            return null;
        }
        List<MatchReplayBootstrap> clipBootstraps = new List<MatchReplayBootstrap>();
        Dictionary<int, int> bootstrapIndices = new Dictionary<int, int>();
        for (int i = originIndex; i < _bootstraps.Count; i++)
        {
            MatchReplayBootstrap candidate = _bootstraps[i];
            if (candidate == null)
            {
                continue;
            }
            if (candidate.Stamp.MatchTime > end)
            {
                break;
            }
            if (i != originIndex && !_roundStartBootstraps[i]) continue;
            bootstrapIndices.Add(i, clipBootstraps.Count);
            clipBootstraps.Add(GetClipOrigin(i));
        }
        MatchReplayClip clip = new MatchReplayClip
        {
            HasAuthoritativeActorStates = true,
            ModeId = matchConfig != null && matchConfig.Mode ? matchConfig.Mode.ModeId : string.Empty,
            MapId = matchConfig != null && matchConfig.Map ? matchConfig.Map.MapId : string.Empty,
            SceneResourceId = "scene." + ((matchConfig != null && matchConfig.Map
                ? matchConfig.Map.SceneName : origin.SceneName) ?? string.Empty).ToLowerInvariant(),
            ModeKind = matchConfig != null && matchConfig.Mode ? matchConfig.Mode.Kind : origin.Mode,
            Kind = _candidatePeak != null && peak.ParticipantSlot == _candidatePeak.ParticipantSlot
                ? MatchReplayKind.MatchBest : MatchReplayKind.PersonalBest,
            HighlightSlot = peak.ActorSlot,
            HighlightOwnerSlot = peak.ParticipantSlot,
            HighlightPlayerName = peak.PlayerName,
            HighlightScore = peak.Score,
            StartTime = start,
            PeakTime = peak.PeakTime,
            EndTime = end,
            Bootstraps = clipBootstraps,
            Instructions = _instructions.CreateWindow(
                _bootstrapInstructionIndices[originIndex], end, bootstrapIndices)
        };
        if (matchConfig != null)
        {
            IReadOnlyList<ModeConfigItem> settings = matchConfig.Registry.Items;
            for (int i = 0; i < settings.Count; i++)
            {
                clip.RuleSettings.Add(new ModeConfigItem(settings[i], false));
            }
        }
        if (roster != null)
        {
            for (int i = 0; i < roster.Count; i++)
            {
                MatchParticipant participant = roster[i];
                if (participant == null || participant.Slot != clip.HighlightOwnerSlot)
                {
                    continue;
                }
                clip.FinalKills = participant.Kills;
                clip.FinalDeaths = participant.Deaths;
                clip.FinalAssists = participant.Assists;
                break;
            }
        }
        return clip;
    }

    private MatchReplayBootstrap GetClipOrigin(int index)
    {
        if (_roundStartBootstraps[index]) return _bootstraps[index];
        if (_clipOrigins.TryGetValue(index, out MatchReplayBootstrap ready)) return ready;
        int first = index;
        while (first > 0 && !_roundStartBootstraps[first]) first--;
        MatchReplayBootstrap origin = MatchReplayParticipantTimeline.Materialize(
            _bootstraps[first], _bootstraps[index], _instructions.ParticipantEvents);
        _clipOrigins.Add(index, origin);
        return origin;
    }

    public void Reset()
    {
        StopSubscriptions();
        if (_physicsDriver)
        {
            UnityEngine.Object.Destroy(_physicsDriver.gameObject);
            _physicsDriver = null;
        }
        _instructions.Clear();
        _clipOrigins.Clear();
        _bootstraps.Clear();
        _bootstrapInstructionIndices.Clear();
        _roundStartBootstraps.Clear();
        _personalPeaks.Clear();
        _candidatePeak = null;
        _manager = null;
        _sequence = 0;
        _recording = false;
    }

    private void HandleParticipantChange(MatchParticipantChange change)
    {
        if (!_recording || !_manager || _manager.State == MatchState.MatchOver) return;
        _instructions.AddParticipantChange(CreateTimestamp(), change, CaptureClock());
    }

    private void StopSubscriptions()
    {
        _operationParticipants.Clear();
        if (_manager) _manager.ParticipantStateChanged -= HandleParticipantChange;
        if (_simulation == null)
        {
            return;
        }
        _simulation.StepRecorded -= HandleStep;
        _simulation.OperationRecorded -= HandleOperation;
        _simulation.AsyncContinuationRecorded -= HandleAsyncContinuation;
        GameplaySimulation.Unregister(_simulation);
        _simulation = null;
    }

    private void HandleStep(GameplaySimulationStep step)
    {
        if (!_recording || !_manager || _manager.State == MatchState.MatchOver)
        {
            return;
        }
        _instructions.AddStep(CreateTimestamp(), step);
    }

    private void HandleOperation(GameObject source, GameplayOperation operation)
    {
        if (!_recording || !_manager || !source || _manager.State == MatchState.MatchOver)
        {
            return;
        }
        if (operation.Kind == GameplayOperationKind.DamageState)
        {
            _instructions.AddOperation(CreateTimestamp(), -1, operation, CaptureClock());
            return;
        }
        MatchParticipant participant = ResolveOperationParticipant(source);
        if (participant == null)
        {
            return;
        }
        _instructions.AddOperation(CreateTimestamp(), participant.Slot, operation, CaptureClock());
    }

    private MatchParticipant ResolveOperationParticipant(GameObject source)
    {
        if (!source || !_manager)
        {
            return null;
        }
        if (_operationParticipants.TryGetValue(source, out MatchParticipant cached) &&
            cached != null && cached.Info && cached.Info.gameObject == source)
        {
            return cached;
        }
        PlayerInfo info = source.GetComponentInParent<PlayerInfo>();
        MatchParticipant participant = info ? _manager.GetParticipant(info) : null;
        if (participant != null)
        {
            _operationParticipants[source] = participant;
        }
        return participant;
    }

    private void HandleAsyncContinuation(string id)
    {
        if (!_recording || !_manager || _manager.State == MatchState.MatchOver)
        {
            return;
        }
        _instructions.AddContinuation(CreateTimestamp(), id, CaptureClock());
    }

    private MatchReplayTimestamp CreateTimestamp()
    {
        double time = _manager ? _manager.MatchTimelineTime : _lastTime;
        return new MatchReplayTimestamp
        {
            MatchTime = time,
            RoundIndex = _manager ? _manager.RoundIndex : 0,
            RoundTime = Math.Max(0d, time - _roundStartedAt),
            Tick = Time.frameCount - _firstFrame,
            Sequence = _sequence++
        };
    }

    private GameplaySimulationStep CaptureClock()
    {
        return FillClock(_clockStep);
    }

    private static GameplaySimulationStep CaptureClockCopy()
    {
        return FillClock(new GameplaySimulationStep());
    }

    private static GameplaySimulationStep FillClock(GameplaySimulationStep step)
    {
        step.FrameCount = Time.frameCount;
        step.DeltaTime = Time.deltaTime;
        step.UnscaledDeltaTime = Time.unscaledDeltaTime;
        step.TimeScale = Time.timeScale;
        step.Time = Time.timeAsDouble;
        step.UnscaledTime = Time.unscaledTimeAsDouble;
        return step;
    }

    private static MatchReplayActorBootstrap CaptureActor(MatchParticipant participant)
    {
        GameObject actor = participant.Info.gameObject;
        MatchReplayActorBootstrap initial = CaptureMotion(participant);
        if (actor.TryGetComponent(out PlayerWeaponInventoryCtrl inventory))
        {
            initial.PrimaryWeaponResourceId = inventory.GetWeaponResourceId(0);
            initial.SidearmWeaponResourceId = inventory.GetWeaponResourceId(1);
            initial.CurrentWeaponIndex = inventory.CurrentWeaponIndex;
            initial.HasBombSlot = inventory.HasBombSlot;
            initial.RespawnLoadout = inventory.CaptureRespawnLoadout();
        }
        if (actor.TryGetComponent(out WeaponCombatCtrl combat))
        {
            initial.CurrentWeaponId = combat.CurrentWeaponId;
            initial.Combat = combat.CaptureSimulationState();
            initial.MagazineAmmo = combat.MagazineAmmo;
            initial.ReserveAmmo = combat.ReserveAmmo;
        }
        if (actor.TryGetComponent(out PlayerArmorCtrl armor))
        {
            initial.Armor = armor.Armor;
            initial.HasHelmet = armor.HasHelmet;
            initial.HelmetDurability = armor.HelmetDurability;
        }
        if (actor.TryGetComponent(out PlayerThrowableCtrl throwables))
            initial.Throwables = throwables.CaptureInventory();
        if (actor.TryGetComponent(out PlayerLifeCtrl life))
        {
            initial.AutoRespawnEnabled = life.AutoRespawnEnabled;
            initial.RespawnDelay = life.RespawnDelay;
            initial.SpawnZoneObjectId = life.SpawnZone
                ? GameplaySimulation.GetObjectId(life.SpawnZone.gameObject) : string.Empty;
        }
        initial.Health = participant.Health.CurrentHealth;
        initial.MaxHealth = participant.Health.MaxHealth;
        initial.HealthState = participant.Health.CaptureSimulationState();
        initial.IsAlive = !participant.Health.IsDead;
        return initial;
    }

    private static MatchReplayActorBootstrap CaptureMotion(MatchParticipant participant)
    {
        GameObject actor = participant.Info.gameObject;
        actor.TryGetComponent(out PlayerCharacterModelCtrl model);
        actor.TryGetComponent(out WeaponCombatCtrl combat);
        actor.TryGetComponent(out PlayerSpawnProtectionCtrl protection);
        actor.TryGetComponent(out CombatVoiceCtrl voice);
        actor.TryGetComponent(out PlayerMoveCtrl move);
        actor.TryGetComponent(out PlayerAimCtrl aim);
        actor.TryGetComponent(out WeaponActionCtrl action);
        actor.TryGetComponent(out PlayerAnimationCtrl animation);
        actor.TryGetComponent(out PlayerKinemationViewCtrl kinemation);
        actor.TryGetComponent(out WeaponAccessoryCtrl accessories);
        actor.TryGetComponent(out PlayerGloveSkinCtrl gloves);
        actor.TryGetComponent(out PlayerLifeCtrl life);
        FirstPersonCameraCtrl camera = actor.GetComponentInChildren<FirstPersonCameraCtrl>(true);
        return new MatchReplayActorBootstrap
        {
            Slot = participant.Slot,
            Team = participant.Team,
            Score = participant.Score,
            Kills = participant.Kills,
            PrefabResourceId = participant.IsAI ? "character.ai_player.prefab" : "character.player.prefab",
            PlayerName = participant.Info.PlayerName,
            ModelId = model ? model.CurrentModelId : participant.ConfiguredModelId,
            Accessories = accessories ? accessories.CaptureEquipment() : new AccountAccessoryData(),
            GloveSkinResourceId = gloves ? gloves.SkinResourceId : GloveSkinDefinitionSO.DefaultResourceId,
            Position = actor.transform.position,
            Rotation = actor.transform.rotation,
            CameraRotation = camera ? camera.transform.rotation : actor.transform.rotation,
            Camera = camera ? camera.CaptureSimulationState() : null,
            CameraMotion = camera && camera.TryGetComponent(out FirstPersonCameraMotionCtrl cameraMotion)
                ? cameraMotion.CaptureSimulationState() : null,
            SpawnZonePosition = life && life.SpawnZone ? life.SpawnZone.transform.position : Vector3.zero,
            SpawnZoneRotation = life && life.SpawnZone ? life.SpawnZone.transform.rotation : Quaternion.identity,
            IsThirdPerson = camera && camera.IsThirdPerson,
            MovementLocked = move && move.IsExternallyLocked,
            InitialInputs = PlayerOperationRouter.GetOrAdd(actor).CaptureInitialInputs().ToArray(),
            Move = move ? move.CaptureSimulationState() : null,
            Aim = aim ? aim.CaptureSimulationState() : null,
            Combat = combat ? combat.CaptureActionState() : null,
            Action = action ? action.CaptureSimulationState() : null,
            Animation = animation ? animation.CaptureSimulationState() : null,
            Kinemation = kinemation ? kinemation.CaptureSimulationState() : null,
            Protection = protection ? protection.CaptureSimulationState() : null,
            Voice = voice ? voice.CaptureSimulationState() : null
        };
    }
}
