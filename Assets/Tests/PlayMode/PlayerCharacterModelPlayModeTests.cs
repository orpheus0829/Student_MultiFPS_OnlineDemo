using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class PlayerCharacterModelPlayModeTests
    {
        [Serializable]
        private sealed class ReplayMetrics
        {
            public string WeaponId;
            public int InstructionCount;
            public int OperationCount;
            public int ContinuationCount;
            public int SerializedBytes;
            public double WorldPreparationMilliseconds;
            public double HiddenPreRollMilliseconds;
            public double AdvanceMilliseconds;
            public int MissingSteps;
            public int MissingContinuations;
        }

        [Serializable]
        private sealed class ReplayMetricsReport
        {
            public List<ReplayMetrics> Weapons = new List<ReplayMetrics>();
        }

        [Serializable]
        private sealed class ReplayProjectileRecord
        {
            public string Event;
            public string Id;
            public string PreviousId;
            public string Scene;
            public int InstanceId;
            public int Frame;
            public double SimulationTime;
            public Vector3 Origin;
            public Vector3 Direction;
            public Vector3 Position;
            public Vector3 ActorPosition;
            public Quaternion ActorRotation;
            public Vector3 CameraPosition;
            public Quaternion CameraRotation;
            public bool Active;
            public bool IsFlying;
            public bool TracerEnabled;
            public float TracerFadeRemaining;
            public float ParticleTime;
            public bool ParticleStopped;
        }

        [Serializable]
        private sealed class ReplayProjectileReport
        {
            public List<ReplayProjectileRecord> Source = new List<ReplayProjectileRecord>();
            public List<ReplayProjectileRecord> Replay = new List<ReplayProjectileRecord>();
        }

        private sealed class ReplayProjectileProbe : IDisposable
        {
            private sealed class EventBinding
            {
                public object Owner;
                public EventInfo Event;
                public Delegate Listener;
            }

            private readonly List<ReplayProjectileRecord> _records;
            private readonly List<EventBinding> _bindings = new List<EventBinding>();
            private readonly Dictionary<int, string> _previousIds = new Dictionary<int, string>();
            private readonly HashSet<int> _projectiles = new HashSet<int>();
            private GameObject _actor;
            private Camera _camera;
            private object _simulation;

            public ReplayProjectileProbe(List<ReplayProjectileRecord> records)
            {
                _records = records;
            }

            public void Attach(GameObject actor)
            {
                _actor = actor;
                _simulation = Type.GetType("GameplaySimulation, Assembly-CSharp", true)
                    .GetMethod("GetContext", new[] { typeof(GameObject) }).Invoke(null, new object[] { actor });
                Component camera = actor.GetComponentInChildren(
                    Type.GetType("FirstPersonCameraCtrl, Assembly-CSharp", true), true);
                _camera = camera ? (Camera)camera.GetType().GetProperty("ViewCamera").GetValue(camera) : null;
                Component combat = actor.GetComponent(Type.GetType("WeaponCombatCtrl, Assembly-CSharp", true));
                Bind(combat, "ProjectileLaunched", ReceiveShot);
                Bind(_simulation, "ObjectRegistered", ReceiveRegistration);
            }

            public void Dispose()
            {
                foreach (EventBinding binding in _bindings)
                {
                    binding.Event.RemoveEventHandler(binding.Owner, binding.Listener);
                }
                _bindings.Clear();
            }

            private void Bind(object owner, string eventName, Action<object[]> receive)
            {
                EventInfo eventInfo = owner.GetType().GetEvent(eventName);
                ParameterInfo[] signature = eventInfo.EventHandlerType.GetMethod("Invoke").GetParameters();
                ParameterExpression[] parameters = new ParameterExpression[signature.Length];
                Expression[] arguments = new Expression[signature.Length];
                for (int i = 0; i < signature.Length; i++)
                {
                    parameters[i] = Expression.Parameter(signature[i].ParameterType);
                    arguments[i] = Expression.Convert(parameters[i], typeof(object));
                }
                Delegate listener = Expression.Lambda(eventInfo.EventHandlerType,
                    Expression.Invoke(Expression.Constant(receive),
                        Expression.NewArrayInit(typeof(object), arguments)), parameters).Compile();
                eventInfo.AddEventHandler(owner, listener);
                _bindings.Add(new EventBinding { Owner = owner, Event = eventInfo, Listener = listener });
            }

            private void ReceiveRegistration(object[] arguments)
            {
                GameObject instance = (GameObject)arguments[0];
                Component projectile = instance.GetComponent(Type.GetType("WeaponProjectileCtrl, Assembly-CSharp", true));
                if (!projectile)
                {
                    return;
                }
                ReplayProjectileRecord record = Record("spawn", projectile, default(Ray));
                int id = projectile.GetInstanceID();
                if (_previousIds.TryGetValue(id, out string previous))
                {
                    record.PreviousId = previous;
                }
                _previousIds[id] = record.Id;
                if (_projectiles.Add(id))
                {
                    Bind(projectile, "FlightFinished", ReceiveFinish);
                }
            }

            private void ReceiveShot(object[] arguments)
            {
                Record("shot", (Component)arguments[1], (Ray)arguments[2]);
            }

            private void ReceiveFinish(object[] arguments)
            {
                Component projectile = (Component)arguments[0];
                object context = Type.GetType("GameplaySimulation, Assembly-CSharp", true)
                    .GetMethod("GetContext", new[] { typeof(GameObject) })
                    .Invoke(null, new object[] { projectile.gameObject });
                if (context == _simulation)
                {
                    Record("finish", projectile, default(Ray));
                }
            }

            private ReplayProjectileRecord Record(string eventName, Component projectile, Ray ray)
            {
                ReplayProjectileRecord record = new ReplayProjectileRecord
                {
                    Event = eventName,
                    Id = projectile ? (string)_simulation.GetType().GetMethod("GetObjectId")
                        .Invoke(_simulation, new object[] { projectile.gameObject }) : string.Empty,
                    Scene = projectile ? projectile.gameObject.scene.name : _actor.scene.name,
                    InstanceId = projectile ? projectile.GetInstanceID() : 0,
                    Frame = (int)_simulation.GetType().GetProperty("FrameCount").GetValue(_simulation),
                    SimulationTime = Convert.ToDouble(_simulation.GetType().GetProperty("Time").GetValue(_simulation)),
                    Origin = ray.origin,
                    Direction = ray.direction,
                    Position = projectile ? projectile.transform.position : Vector3.zero,
                    ActorPosition = _actor.transform.position,
                    ActorRotation = _actor.transform.rotation,
                    CameraPosition = _camera ? _camera.transform.position : Vector3.zero,
                    CameraRotation = _camera ? _camera.transform.rotation : Quaternion.identity
                };
                if (projectile)
                {
                    BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
                    LineRenderer tracer = (LineRenderer)projectile.GetType().GetField("_tracer", fields).GetValue(projectile);
                    ParticleSystem particle = projectile.GetComponentInChildren<ParticleSystem>(true);
                    record.Active = projectile.gameObject.activeInHierarchy;
                    record.IsFlying = (bool)projectile.GetType().GetField("_isFlying", fields).GetValue(projectile);
                    record.TracerEnabled = tracer && tracer.enabled;
                    record.TracerFadeRemaining = (float)projectile.GetType().GetField("_tracerFadeRemaining", fields).GetValue(projectile);
                    record.ParticleTime = particle ? particle.time : 0f;
                    record.ParticleStopped = particle && particle.isStopped;
                }
                _records.Add(record);
                return record;
            }
        }

        [TearDown]
        public void RestoreFrameTiming()
        {
            Time.captureFramerate = 0;
            ProjectPlayModeSmokeTests.RestoreMatchProgressionAfterWeaponTests();
        }

        [UnityTest]
        public IEnumerator PendingExplicitWeaponLoadPreventsPrefabDefaultFromStarting()
        {
            yield return AssertExplicitWeaponLoadSurvivesFirstStart(true);
        }

        [UnityTest]
        public IEnumerator CommittedExplicitWeaponLoadPreventsPrefabDefaultFromStarting()
        {
            yield return AssertExplicitWeaponLoadSurvivesFirstStart(false);
        }

        private static IEnumerator AssertExplicitWeaponLoadSurvivesFirstStart(bool keepPendingThroughStart)
        {
            Type resourceType = Type.GetType("ResourceMgr, Assembly-CSharp", true);
            object resources = resourceType.GetProperty("instance",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy).GetValue(null);
            IDisposable scope = (IDisposable)Activator.CreateInstance(
                Type.GetType("ResourceScope, Assembly-CSharp", true), resources);
            FieldInfo initialization = resourceType.GetField("_initializationTask",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Task previousInitialization = null;
            TaskCompletionSource<bool> initializationGate = null;
            GameObject actor = null;
            Scene scene = SceneManager.CreateScene("ExplicitWeaponStartup_" + Guid.NewGuid().ToString("N"));
            try
            {
                Task<GameObject> prefab = (Task<GameObject>)scope.GetType().GetMethod("LoadAsync")
                    .MakeGenericMethod(typeof(GameObject)).Invoke(scope,
                        new object[] { "character.ai_player.prefab" });
                float deadline = Time.realtimeSinceStartup + 30f;
                while (!prefab.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(prefab.IsCompletedSuccessfully && prefab.Result, Is.True,
                    "正式 AI 预制体必须准备完成。");
                actor = UnityEngine.Object.Instantiate(prefab.Result, Vector3.one * 3500f, Quaternion.identity);
                SceneManager.MoveGameObjectToScene(actor, scene);
                foreach (string driver in new[] { "PlayerControlAuthorityApplier", "AIPlayerCtrl", "PlayerInputCtrl" })
                {
                    Behaviour behaviour = actor.GetComponent(Type.GetType(driver + ", Assembly-CSharp", true)) as Behaviour;
                    if (behaviour) behaviour.enabled = false;
                }
                foreach (Camera camera in actor.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
                foreach (AudioListener listener in actor.GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
                Behaviour action = (Behaviour)actor.GetComponent(
                    Type.GetType("WeaponActionCtrl, Assembly-CSharp", true));
                Assert.That(action.GetType().GetProperty("StartingWeaponResourceId").GetValue(action),
                    Is.EqualTo("weapon.ak.data"), "回归依赖正式预制体的默认 AK 与显式 M1911 不同。");
                if (keepPendingThroughStart)
                {
                    previousInitialization = (Task)initialization.GetValue(resources);
                    initializationGate = new TaskCompletionSource<bool>();
                    initialization.SetValue(resources, initializationGate.Task);
                }
                else
                {
                    action.enabled = false;
                }
                Task<bool> load = (Task<bool>)action.GetType().GetMethod("LoadWeaponAsync")
                    .Invoke(action, new object[] { "weapon.m1911.data" });
                if (keepPendingThroughStart)
                {
                    Assert.That(load.IsCompleted, Is.False, "显式加载必须跨过第一次 Start 保持未完成。");
                    yield return null;
                    yield return null;
                    initialization.SetValue(resources, previousInitialization);
                    initializationGate.SetResult(true);
                }
                deadline = Time.realtimeSinceStartup + 30f;
                while (!load.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(load.IsCompletedSuccessfully, Is.True, load.Exception?.ToString());
                Assert.That(load.Result, Is.True, "显式装备加载不能被预制体默认装备抢占。");
                if (!keepPendingThroughStart) action.enabled = true;
                for (int frame = 0; frame < 3; frame++) yield return null;
                yield return WaitForReplayResources(action);
                object current = action.GetType().GetProperty("CurrentWeaponData").GetValue(action);
                Assert.That(current, Is.Not.Null);
                object basic = current.GetType().GetProperty("Basic").GetValue(current);
                Assert.That(basic.GetType().GetProperty("WeaponId").GetValue(basic), Is.EqualTo("m1911"),
                    "首次 Start 后必须保留明确指定的武器。");
            }
            finally
            {
                if (initializationGate != null)
                {
                    initialization.SetValue(resources, previousInitialization);
                    initializationGate.TrySetResult(true);
                }
                if (actor) UnityEngine.Object.DestroyImmediate(actor);
                scope.Dispose();
                if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
            }
        }

        [UnityTest]
        public IEnumerator UnobservedAiKeepsFirstPersonWeaponPoseForReplay()
        {
            Time.captureFramerate = 60;
            yield return ProjectPlayModeSmokeTests.LoadValidationSceneAsync();
            yield return null;
            ProjectPlayModeSmokeTests.DisablePostGameCinematicsForWeaponTests();
            DisableSceneAI();
            GameObject localPlayer = GameObject.FindWithTag("Player");
            Assert.That(localPlayer, Is.Not.Null);
            Type resourceType = Type.GetType("ResourceMgr, Assembly-CSharp", true);
            object resources = resourceType.GetProperty("instance",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy).GetValue(null);
            MethodInfo loadPrefab = resourceType.GetMethod("LoadAsync").MakeGenericMethod(typeof(GameObject));
            Task<GameObject> prefabLoad = (Task<GameObject>)loadPrefab.Invoke(
                resources, new object[] { "character.ai_player.prefab" });
            float prefabDeadline = Time.realtimeSinceStartup + 30f;
            while (!prefabLoad.IsCompleted && Time.realtimeSinceStartup < prefabDeadline) yield return null;
            Assert.That(prefabLoad.IsCompletedSuccessfully && prefabLoad.Result, Is.True,
                "真实 AI 预制体资源未准备完成。");
            GameObject sourceActor = UnityEngine.Object.Instantiate(prefabLoad.Result,
                localPlayer.transform.position + Vector3.right * 3f, localPlayer.transform.rotation);
            Behaviour actor = (Behaviour)sourceActor.GetComponent(
                Type.GetType("AIPlayerCtrl, Assembly-CSharp", true));
            Assert.That(actor, Is.Not.Null);
            ReplayMetricsReport report = new ReplayMetricsReport();
            try
            {
                localPlayer.SetActive(false);
                Type authorityType = Type.GetType("PlayerControlAuthorityCtrl, Assembly-CSharp");
                Component authority = actor.GetComponent(authorityType);
                authorityType.GetMethod("SetAuthority").Invoke(authority, new[] {
                    Enum.Parse(Type.GetType("PlayerControlAuthority, Assembly-CSharp"), "AI") });
                DisableSceneAI();
                yield return null;
                yield return WaitForReplayResources(actor);
                Behaviour kinemation = (Behaviour)actor.GetComponent(
                    Type.GetType("PlayerKinemationViewCtrl, Assembly-CSharp"));
                Assert.That(kinemation.enabled, Is.True, "未观战 AI 也必须计算第一人称程序化姿态");
                Type actionType = Type.GetType("WeaponActionCtrl, Assembly-CSharp");
                Type viewType = Type.GetType("PlayerWeaponViewCtrl, Assembly-CSharp");
                Component action = actor.GetComponent(actionType);
                Component view = actor.GetComponent(viewType);
                MethodInfo observe = viewType.GetMethod("SetObservedPresentation");
                Assert.That(observe, Is.Not.Null);
                PropertyInfo weaponProperty = viewType.GetProperty("FirstPersonWeapon");
                foreach (string weaponId in new[] { "pdw90", "ak", "m1911" })
                {
                    observe.Invoke(view, new object[] { true });
                    Component inventory = actor.GetComponent(Type.GetType("PlayerWeaponInventoryCtrl, Assembly-CSharp"));
                    Task<bool> configuration = (Task<bool>)inventory.GetType().GetMethod("ConfigureLoadoutAsync").Invoke(
                        inventory, new object[] { weaponId == "m1911" ? "weapon.ak.data" : "weapon." + weaponId + ".data", "weapon.m1911.data" });
                    while (!configuration.IsCompleted) yield return null;
                    Assert.That(configuration.IsCompletedSuccessfully && configuration.Result, Is.True, weaponId);
                    Task<bool> task = (Task<bool>)inventory.GetType().GetMethod("InitializeSimulationSelectionAsync").Invoke(
                        inventory, new object[] { weaponId == "m1911" ? 1 : 0 });
                    float deadline = Time.realtimeSinceStartup + 20f;
                    while (!task.IsCompleted && Time.realtimeSinceStartup < deadline)
                        yield return null;
                    Assert.That(task.IsCompletedSuccessfully && task.Result, Is.True, weaponId);
                    deadline = Time.realtimeSinceStartup + 15f;
                    while ((actionType.GetProperty("CurrentAction").GetValue(action) != null ||
                        !(weaponProperty.GetValue(view) as GameObject)) &&
                        Time.realtimeSinceStartup < deadline)
                        yield return null;
                    for (int i = 0; i < 15; i++) yield return null;
                    GameObject weapon = (GameObject)weaponProperty.GetValue(view);
                    Animator animator = weapon.GetComponentInChildren<Animator>(true);
                    Assert.That(animator, Is.Not.Null, weaponId);
                    Transform muzzle = (Transform)viewType.GetProperty("MuzzlePoint").GetValue(view);
                    Camera camera = actor.GetComponentInChildren<Camera>(true);
                    Assert.That(Vector3.Angle(camera.transform.forward, muzzle.forward), Is.LessThan(20f),
                        weaponId + " 未观战 AI 的枪口偏离第一人称视线");
                    Quaternion observedRotation = animator.transform.localRotation;
                    Vector3 observedPosition = animator.transform.localPosition;
                    observe.Invoke(view, new object[] { false });
                    for (int i = 0; i < 15; i++) yield return null;
                    Assert.That(Quaternion.Angle(observedRotation, animator.transform.localRotation),
                        Is.LessThan(1f), weaponId + " 隐藏第一人称后枪械骨架被重置");
                    Assert.That(Vector3.Distance(observedPosition, animator.transform.localPosition),
                        Is.LessThan(0.001f), weaponId + " 隐藏第一人称后枪械位置被重置");
                    Assert.That(animator.isActiveAndEnabled, Is.True,
                        weaponId + " 未观战 AI 的第一人称动画必须持续供回放采样");
                    foreach (Renderer renderer in weapon.GetComponentsInChildren<Renderer>(true))
                        Assert.That(renderer.forceRenderingOff || !renderer.enabled, Is.True,
                            weaponId + " 未观战 AI 的第一人称模型不能渲染");
                    yield return AssertReplayWeaponMatchesSource(actor, view, weaponId, report);
                }
            }
            finally
            {
                if (sourceActor)
                {
                    sourceActor.SetActive(false);
                    UnityEngine.Object.Destroy(sourceActor);
                }
                if (localPlayer) localPlayer.SetActive(true);
                foreach (MethodInfo method in resourceType.GetMethods())
                {
                    if (method.Name == "Release" && method.IsGenericMethodDefinition)
                    {
                        method.MakeGenericMethod(typeof(GameObject)).Invoke(resources,
                            new object[] { "character.ai_player.prefab" });
                        break;
                    }
                }
                string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "AgentReports"));
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, "input-replay-weapons.json"),
                    JsonUtility.ToJson(report, true), new UTF8Encoding(false));
            }
        }

        private static IEnumerator AssertReplayWeaponMatchesSource(
            Component actor, Component view, string weaponId, ReplayMetricsReport report)
        {
            BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            Type recorderType = Type.GetType("MatchReplayRecorder, Assembly-CSharp", true);
            Type managerType = Type.GetType("MatchManager, Assembly-CSharp", true);
            object match = managerType.GetProperty("Instance").GetValue(null);
            IList roster = (IList)managerType.GetField("_roster", privateInstance).GetValue(match);
            IDictionary participants = (IDictionary)managerType.GetField("_participantsByInfo", privateInstance).GetValue(match);
            object[] previousRoster = new object[roster.Count];
            roster.CopyTo(previousRoster, 0);
            Component info = actor.GetComponent(Type.GetType("PlayerInfo, Assembly-CSharp", true));
            object previousParticipant = participants[info];
            object previousState = managerType.GetField("_state", privateInstance).GetValue(match);
            object previousTime = managerType.GetField("_matchTimelineTime", privateInstance).GetValue(match);
            FieldInfo matchConfigField = managerType.GetField("_config", privateInstance);
            object previousConfig = matchConfigField.GetValue(match);
            Type slotType = Type.GetType("MatchSlotConfig, Assembly-CSharp", true);
            object slot = Activator.CreateInstance(slotType, new object[] {
                0, 0, "回放测试 AI", true, false, string.Empty,
                Enum.Parse(Type.GetType("AIDifficulty, Assembly-CSharp", true), "Normal"), string.Empty, null });
            Type participantType = Type.GetType("MatchParticipant, Assembly-CSharp", true);
            object participant = Activator.CreateInstance(participantType, privateInstance, null, new[] { slot }, null);
            ScriptableObject mode = ScriptableObject.CreateInstance(
                Type.GetType("ModeDefinitionSO, Assembly-CSharp", true));
            mode.GetType().GetField("_kind", privateInstance).SetValue(mode,
                Enum.Parse(Type.GetType("ModeKind, Assembly-CSharp", true), "TeamDeathmatch"));
            Array slots = Array.CreateInstance(slotType, 1);
            slots.SetValue(slot, 0);
            object matchConfig = Activator.CreateInstance(Type.GetType("MatchConfig, Assembly-CSharp", true),
                new object[] { mode, slots, null });
            matchConfigField.SetValue(match, matchConfig);
            participantType.GetMethod("Bind", privateInstance).Invoke(participant, new object[] {
                info, actor.GetComponent(Type.GetType("CharacterHealth, Assembly-CSharp", true)) });
            roster.Clear();
            roster.Add(participant);
            participants[info] = participant;
            managerType.GetField("_state", privateInstance).SetValue(match,
                Enum.Parse(Type.GetType("MatchState, Assembly-CSharp", true), "InRound"));
            managerType.GetField("_matchTimelineTime", privateInstance).SetValue(match, 0d);
            object config = Activator.CreateInstance(Type.GetType("MatchHighlightConfig, Assembly-CSharp", true), new object[] { null });
            object recorder = Activator.CreateInstance(recorderType, new[] { config });
            object runner = null;
            ReplayProjectileReport projectileReport = new ReplayProjectileReport();
            ReplayProjectileProbe sourceProbe = new ReplayProjectileProbe(projectileReport.Source);
            ReplayProjectileProbe replayProbe = new ReplayProjectileProbe(projectileReport.Replay);
            string screenshotDirectory = Path.GetFullPath(Path.Combine(Application.dataPath,
                "..", "Temp", "AgentReports", "input-replay", weaponId));
            Directory.CreateDirectory(screenshotDirectory);
            bool sourceSuspended = false;
            GameObject outputObject = new GameObject("InputReplayTestOutput");
            Camera output = outputObject.AddComponent<Camera>();
            output.enabled = false;
            try
            {
                yield return WaitForReplayResources(actor);
                recorderType.GetMethod("BeginRound").Invoke(recorder, new[] { match });
                sourceProbe.Attach(actor.gameObject);
                Component router = (Component)Type.GetType("PlayerOperationRouter, Assembly-CSharp", true)
                    .GetMethod("GetOrAdd").Invoke(null, new object[] { actor.gameObject });
                Type commandType = Type.GetType("PlayerInputCommand, Assembly-CSharp", true);
                Type actionType = Type.GetType("GJInputAction, Assembly-CSharp", true);
                Type phaseType = Type.GetType("PlayerInputPhase, Assembly-CSharp", true);
                MethodInfo send = router.GetType().GetMethod("SubmitInput");
                Component sourceCombat = actor.GetComponent(Type.GetType("WeaponCombatCtrl, Assembly-CSharp", true));
                int initialAmmo = (int)sourceCombat.GetType().GetProperty("MagazineAmmo").GetValue(sourceCombat);
                for (int frame = 0; frame < 360; frame++)
                {
                    double time = frame / 60d;
                    managerType.GetField("_matchTimelineTime", privateInstance).SetValue(match, time);
                    string inputAction = frame == 40 ? "Reload" :
                        frame == 90 || frame == 120 ? "Aim" :
                        frame == 160 || frame == 190 ? "Move" : "Fire";
                    if (frame == 10 || frame == 20 || frame == 40 || frame == 90 ||
                        frame == 120 || frame == 270 || frame == 290 || frame == 160 || frame == 190)
                    {
                        bool released = frame == 20 || frame == 120 || frame == 290 || frame == 190;
                        Vector2 value = frame == 160 ? new Vector2(0.25f, 0.5f) : Vector2.zero;
                        object command = Activator.CreateInstance(commandType, new object[] {
                            Enum.Parse(actionType, inputAction), Enum.Parse(phaseType,
                                released ? "Canceled" : inputAction == "Move" ? "Performed" : "Started"), value });
                        send.Invoke(router, new[] { command });
                    }
                    yield return null;
                }
                managerType.GetField("_matchTimelineTime", privateInstance).SetValue(match, 6d);
                recorderType.GetMethod("Tick").Invoke(recorder, new object[] { 6d, roster, match });
                object peak = Activator.CreateInstance(Type.GetType("MatchHighlightPeak, Assembly-CSharp", true), new object[] {
                    participant, 100f, 4d, 4d, 1, 0, "weapon." + weaponId + ".data", false, null });
                recorderType.GetMethod("SelectPeak").Invoke(recorder, new[] { peak });
                object clip = recorderType.GetMethod("BuildClip").Invoke(recorder, new object[] { matchConfig, roster });
                Assert.That(clip, Is.Not.Null, weaponId);
                clip.GetType().GetField("StartTime").SetValue(clip, 3d);
                File.WriteAllText(Path.Combine(screenshotDirectory, "clip.json"),
                    JsonUtility.ToJson(clip, true), new UTF8Encoding(false));
                IList instructions = (IList)clip.GetType().GetField("Instructions").GetValue(clip);
                Assert.That(instructions.Count, Is.GreaterThan(120), "真实功能帧必须进入输入回放。");
                GameObject sourceWeapon = (GameObject)view.GetType().GetProperty("FirstPersonWeapon").GetValue(view);
                Transform sourceBone = sourceWeapon.GetComponentInChildren<SkinnedMeshRenderer>(true).rootBone;
                Camera sourceCamera = actor.GetComponentInChildren(Type.GetType("FirstPersonCameraCtrl, Assembly-CSharp", true), true)
                    .GetType().GetProperty("ViewCamera").GetValue(actor.GetComponentInChildren(Type.GetType("FirstPersonCameraCtrl, Assembly-CSharp", true), true)) as Camera;
                string bonePath = (string)Type.GetType("PlayerPresentationFacade, Assembly-CSharp", true).GetMethod("CalculatePath")
                    .Invoke(null, new object[] { sourceBone, sourceWeapon.transform });
                Quaternion expectedRotation = Quaternion.Inverse(sourceCamera.transform.rotation) * sourceBone.rotation;
                int expectedAmmo = (int)sourceCombat.GetType().GetProperty("MagazineAmmo").GetValue(sourceCombat);
                Assert.That(expectedAmmo, Is.LessThan(initialAmmo), weaponId + " 源射击输入未消耗弹药。");
                Vector3 expectedPosition = actor.transform.position;
                ReplayMetrics metrics = new ReplayMetrics
                {
                    WeaponId = weaponId,
                    InstructionCount = instructions.Count,
                    SerializedBytes = Encoding.UTF8.GetByteCount(JsonUtility.ToJson(clip))
                };
                foreach (object instruction in instructions)
                {
                    string kind = instruction.GetType().GetField("Kind").GetValue(instruction).ToString();
                    if (kind == "Operation") metrics.OperationCount++;
                    if (kind == "AsyncContinuation") metrics.ContinuationCount++;
                }
                report.Weapons.Add(metrics);
                recorderType.GetMethod("Reset").Invoke(recorder, null);
                actor.gameObject.SetActive(false);
                sourceSuspended = true;
                Type runnerType = Type.GetType("MatchInputReplayRunner, Assembly-CSharp", true);
                runner = Activator.CreateInstance(runnerType);
                Action<int, GameObject> actorReady = delegate(int slotIndex, GameObject readyActor)
                {
                    replayProbe.Attach(readyActor);
                };
                runnerType.GetEvent("ActorReady").AddEventHandler(runner, actorReady);
                Task prepare = (Task)runnerType.GetMethod("PrepareAsync").Invoke(runner, new object[] { clip, match, output });
                float deadline = Time.realtimeSinceStartup + 40f;
                while (!prepare.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(prepare.IsCompletedSuccessfully, Is.True, prepare.Exception?.ToString());
                metrics.WorldPreparationMilliseconds = (double)runnerType.GetProperty("WorldPreparationMilliseconds").GetValue(runner);
                metrics.HiddenPreRollMilliseconds = (double)runnerType.GetProperty("HiddenPreRollMilliseconds").GetValue(runner);
                Camera preparedCamera = (Camera)runnerType.GetProperty("ViewCamera").GetValue(runner);
                Assert.That(preparedCamera.enabled, Is.False, "准备完成不能提前输出回放画面或语音。");
                object preparedSimulation = runnerType.GetProperty("Simulation").GetValue(runner);
                GameObject preparedActor = (GameObject)preparedSimulation.GetType().GetMethod("TryGetActor", new[] { typeof(int) })
                    .Invoke(preparedSimulation, new object[] { 0 });
                object laterClip = Activator.CreateInstance(clip.GetType());
                foreach (FieldInfo field in clip.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
                {
                    field.SetValue(laterClip, field.GetValue(clip));
                }
                clip.GetType().GetField("StartTime").SetValue(laterClip, 4d);
                clip.GetType().GetField("PeakTime").SetValue(laterClip, 5d);
                Task continuePreparation = (Task)runnerType.GetMethod("PrepareAsync").Invoke(runner,
                    new object[] { laterClip, match, output });
                deadline = Time.realtimeSinceStartup + 20f;
                while (!continuePreparation.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(continuePreparation.IsCompletedSuccessfully, Is.True, continuePreparation.Exception?.ToString());
                Assert.That(runnerType.GetProperty("Simulation").GetValue(runner), Is.SameAs(preparedSimulation),
                    "候选更新应沿用同一回放世界继续计算。");
                Assert.That(preparedSimulation.GetType().GetMethod("TryGetActor", new[] { typeof(int) })
                    .Invoke(preparedSimulation, new object[] { 0 }), Is.SameAs(preparedActor));
                Assert.That((double)runnerType.GetProperty("Time").GetValue(runner), Is.GreaterThanOrEqualTo(4d));
                Assert.That(preparedCamera.enabled, Is.False, "更新候选不能提前开播。");
                GameObject rendererProbe = new GameObject("后台渲染隔离探针");
                rendererProbe.transform.SetParent(preparedActor.transform, false);
                LineRenderer rendererState = rendererProbe.AddComponent<LineRenderer>();
                rendererState.enabled = true;
                runnerType.GetMethod("HandleCameraRendering", privateInstance).Invoke(runner,
                    new object[] { default(ScriptableRenderContext), preparedCamera });
                foreach (Renderer renderer in preparedActor.GetComponentsInChildren<Renderer>(true))
                {
                    Assert.That(renderer.forceRenderingOff, Is.True, "后台回放模型不能穿入赛后展示画面。");
                }
                Assert.That(rendererState.enabled, Is.True, "隔离渲染不能改变依赖Renderer.enabled的特效生命周期。");
                runnerType.GetMethod("HandleCameraRendered", privateInstance).Invoke(runner,
                    new object[] { default(ScriptableRenderContext), preparedCamera });
                Assert.That(rendererState.forceRenderingOff, Is.False, "隐藏应只作用于本次相机渲染。");
                UnityEngine.Object.DestroyImmediate(rendererProbe);
                runnerType.GetMethod("ActivateView").Invoke(runner, null);
                Assert.That(preparedCamera.enabled, Is.True, "显式开播才启用真实角色相机。");
                System.Diagnostics.Stopwatch advanceWatch = System.Diagnostics.Stopwatch.StartNew();
                Task advance = (Task)runnerType.GetMethod("AdvanceToAsync").Invoke(runner, new object[] { 6d });
                deadline = Time.realtimeSinceStartup + 30f;
                while (!advance.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(advance.IsCompletedSuccessfully, Is.True, advance.Exception?.ToString());
                metrics.AdvanceMilliseconds = advanceWatch.Elapsed.TotalMilliseconds;
                metrics.MissingSteps = (int)runnerType.GetProperty("MissingStepCount").GetValue(runner);
                metrics.MissingContinuations = (int)runnerType.GetProperty("MissingContinuationCount").GetValue(runner);
                File.WriteAllText(Path.Combine(screenshotDirectory, "metrics.json"),
                    JsonUtility.ToJson(metrics, true), new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(screenshotDirectory, "projectiles.json"),
                    JsonUtility.ToJson(projectileReport, true), new UTF8Encoding(false));
                WriteProjectileDifferences(projectileReport, Path.Combine(screenshotDirectory, "projectile-differences.txt"));
                TestContext.WriteLine(JsonUtility.ToJson(metrics));
                Assert.That(metrics.MissingSteps, Is.EqualTo(0));
                Assert.That(metrics.MissingContinuations, Is.EqualTo(0));
                AssertProjectileReplayMatchesSource(projectileReport, weaponId);
                object simulation = runnerType.GetProperty("Simulation").GetValue(runner);
                GameObject replayActor = (GameObject)simulation.GetType().GetMethod("TryGetActor", new[] { typeof(int) }).Invoke(simulation, new object[] { 0 });
                Assert.That(replayActor, Is.Not.Null);
                Assert.That(Vector3.Distance(expectedPosition, replayActor.transform.position),
                    Is.LessThan(0.02f), weaponId + " 同操作重演移动轨迹不同。");
                foreach (string driver in new[] { "PlayerInputCtrl", "AIPlayerCtrl", "PlayerSignalCtrl", "PlayerControlAuthorityApplier" })
                {
                    Behaviour behaviour = replayActor.GetComponent(Type.GetType(driver + ", Assembly-CSharp", true)) as Behaviour;
                    Assert.That(!behaviour || !behaviour.enabled, Is.True, driver + " 回放中不能产生新输入。");
                }
                Component replayView = replayActor.GetComponent(view.GetType());
                GameObject replayWeapon = (GameObject)view.GetType().GetProperty("FirstPersonWeapon").GetValue(replayView);
                Assert.That(replayWeapon, Is.Not.Null, weaponId);
                Transform replayBone = bonePath == "." ? replayWeapon.transform : replayWeapon.transform.Find(bonePath);
                Assert.That(replayBone, Is.Not.Null, weaponId);
                Camera replayCamera = (Camera)runnerType.GetProperty("ViewCamera").GetValue(runner);
                Quaternion replayRotation = Quaternion.Inverse(replayCamera.transform.rotation) * replayBone.rotation;
                Assert.That(Quaternion.Angle(expectedRotation, replayRotation), Is.LessThan(5f), weaponId + " 同操作重演的枪械方向不同。");
                Transform replayMuzzle = (Transform)view.GetType().GetProperty("MuzzlePoint").GetValue(replayView);
                Assert.That(Vector3.Angle(replayCamera.transform.forward, replayMuzzle.forward), Is.LessThan(20f), weaponId + " 回放枪口不能竖起。");
                Component replayCombat = replayActor.GetComponent(sourceCombat.GetType());
                Assert.That(replayCombat.GetType().GetProperty("MagazineAmmo").GetValue(replayCombat), Is.EqualTo(expectedAmmo), "射击输入应由功能脚本实际消耗相同弹药。");
                Assert.That(runnerType.GetProperty("ExecutedInstructionCount").GetValue(runner), Is.EqualTo(instructions.Count - 1));
                CaptureReplayCamera(replayCamera, Path.Combine(screenshotDirectory, "replay.png"));
            }
            finally
            {
                sourceProbe.Dispose();
                replayProbe.Dispose();
                File.WriteAllText(Path.Combine(screenshotDirectory, "projectiles.json"),
                    JsonUtility.ToJson(projectileReport, true), new UTF8Encoding(false));
                WriteProjectileDifferences(projectileReport, Path.Combine(screenshotDirectory, "projectile-differences.txt"));
                (runner as IDisposable)?.Dispose();
                recorderType.GetMethod("Reset").Invoke(recorder, null);
                if (sourceSuspended && actor) actor.gameObject.SetActive(true);
                roster.Clear();
                foreach (object existing in previousRoster) roster.Add(existing);
                if (previousParticipant == null) participants.Remove(info);
                else participants[info] = previousParticipant;
                managerType.GetField("_state", privateInstance).SetValue(match, previousState);
                managerType.GetField("_matchTimelineTime", privateInstance).SetValue(match, previousTime);
                matchConfigField.SetValue(match, previousConfig);
                UnityEngine.Object.Destroy(mode);
                UnityEngine.Object.Destroy(outputObject);
            }
        }

        private static void AssertProjectileReplayMatchesSource(ReplayProjectileReport report, string weaponId)
        {
            List<ReplayProjectileRecord> sourceShots = report.Source.FindAll(record => record.Event == "shot");
            List<ReplayProjectileRecord> replayShots = report.Replay.FindAll(record => record.Event == "shot");
            Assert.That(sourceShots.Count, Is.GreaterThan(0), weaponId);
            Assert.That(replayShots.Count, Is.EqualTo(sourceShots.Count), weaponId + " 发射数量不同。");
            for (int i = 0; i < sourceShots.Count; i++)
            {
                ReplayProjectileRecord source = sourceShots[i];
                ReplayProjectileRecord replay = replayShots[i];
                string shot = weaponId + " 第" + (i + 1) + "发";
                Assert.That(replay.Id, Is.EqualTo(source.Id), shot);
                Assert.That(replay.Frame, Is.EqualTo(source.Frame), shot + " 发射帧不同。");
                Assert.That(Vector3.Distance(source.Origin, replay.Origin), Is.LessThan(0.002f),
                    shot + " 枪口位置不同。");
                Assert.That(Vector3.Angle(source.Direction, replay.Direction), Is.LessThan(0.05f),
                    shot + " 发射方向不同。");
                ReplayProjectileRecord sourceFinish = report.Source.Find(record =>
                    record.Event == "finish" && record.Id == source.Id);
                ReplayProjectileRecord replayFinish = report.Replay.Find(record =>
                    record.Event == "finish" && record.Id == replay.Id);
                Assert.That(replayFinish == null, Is.EqualTo(sourceFinish == null), shot + " 落点记录不同。");
                if (sourceFinish != null)
                {
                    Assert.That(replayFinish.Frame, Is.EqualTo(sourceFinish.Frame), shot + " 命中帧不同。");
                    Assert.That(Vector3.Distance(sourceFinish.Position, replayFinish.Position),
                        Is.LessThan(0.002f), shot + " 落点位置不同。");
                }
            }
        }

        private static void WriteProjectileDifferences(ReplayProjectileReport report, string path)
        {
            List<ReplayProjectileRecord> source = report.Source.FindAll(IsProjectileShot);
            List<ReplayProjectileRecord> replay = report.Replay.FindAll(IsProjectileShot);
            StringBuilder text = new StringBuilder();
            text.AppendLine("Source shots: " + source.Count + "; replay shots: " + replay.Count);
            for (int i = 0; i < Math.Min(source.Count, replay.Count); i++)
            {
                ReplayProjectileRecord expected = source[i];
                ReplayProjectileRecord actual = replay[i];
                text.AppendLine("Shot " + i + ": " + expected.Id + " / " + actual.Id +
                    "; frame " + expected.Frame + " / " + actual.Frame +
                    "; origin delta " + Vector3.Distance(expected.Origin, actual.Origin) +
                    "; direction angle " + Vector3.Angle(expected.Direction, actual.Direction) +
                    "; actor delta " + Vector3.Distance(expected.ActorPosition, actual.ActorPosition) +
                    "; camera delta " + Vector3.Distance(expected.CameraPosition, actual.CameraPosition) +
                    "; camera angle " + Quaternion.Angle(expected.CameraRotation, actual.CameraRotation));
            }
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        }

        private static bool IsProjectileShot(ReplayProjectileRecord record)
        {
            return record.Event == "shot";
        }

        private static IEnumerator WaitForReplayResources(Component actor)
        {
            string[,] resources =
            {
                { "PlayerWeaponViewCtrl", "ViewPreparationTask" },
                { "WeaponCombatCtrl", "ProjectilePreparationTask" },
                { "WeaponFeedbackCtrl", "PreparationTask" },
                { "BulletImpactCtrl", "PreparationTask" },
                { "PlayerMeleeCombatCtrl", "PreparationTask" },
                { "PlayerKinemationViewCtrl", "RecoilPreparationTask" },
                { "CombatVoiceCtrl", "VoicePreparationTask" }
            };
            Component models = actor.GetComponent(Type.GetType("PlayerCharacterModelCtrl, Assembly-CSharp", true));
            float deadline = Time.realtimeSinceStartup + 40f;
            while (true)
            {
                bool ready = !models || !(bool)models.GetType().GetProperty("IsSwitching").GetValue(models);
                for (int i = 0; i < resources.GetLength(0); i++)
                {
                    Component component = actor.GetComponent(Type.GetType(resources[i, 0] + ", Assembly-CSharp", true));
                    if (!component) continue;
                    Task task = (Task)component.GetType().GetProperty(resources[i, 1]).GetValue(component);
                    if (task.IsCompleted)
                        Assert.That(task.IsCompletedSuccessfully, Is.True, resources[i, 0] + ": " + task.Exception);
                    ready &= task.IsCompleted;
                }
                if (ready) yield break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "角色回放所需资源准备超时。");
                yield return null;
            }
        }

        private static void CaptureReplayCamera(Camera camera, string path)
        {
            RenderTexture target = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            Texture2D pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            try
            {
                if (GraphicsSettings.currentRenderPipeline)
                {
                    RenderPipeline.SubmitRenderRequest(camera,
                        new RenderPipeline.StandardRequest { destination = target });
                }
                else
                {
                    camera.targetTexture = target;
                    camera.Render();
                }
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0f, 0f, 1280f, 720f), 0, 0);
                pixels.Apply(false);
                File.WriteAllBytes(path, pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previousActive;
                camera.targetTexture = previousTarget;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(pixels);
            }
        }

        [UnityTest]
        public IEnumerator AutomaticFireKeepsRightHandStableRelativeToWeapon()
        {
            Time.captureFramerate = 60;
            yield return ProjectPlayModeSmokeTests.LoadValidationSceneAsync();
            yield return null;
            ProjectPlayModeSmokeTests.DisablePostGameCinematicsForWeaponTests();
            DisableSceneAI();

            Type inputType = Type.GetType("PlayerInputCtrl, Assembly-CSharp");
            Type actionType = Type.GetType("WeaponActionCtrl, Assembly-CSharp");
            Type combatType = Type.GetType("WeaponCombatCtrl, Assembly-CSharp");
            Type kinemationType = Type.GetType("PlayerKinemationViewCtrl, Assembly-CSharp");
            Type weaponViewType = Type.GetType("PlayerWeaponViewCtrl, Assembly-CSharp");
            Type phaseType = Type.GetType("PlayerInputPhase, Assembly-CSharp");
            Type fireModeType = Type.GetType("WeaponFireMode, Assembly-CSharp");
            Assert.That(inputType, Is.Not.Null);
            Assert.That(actionType, Is.Not.Null);
            Assert.That(combatType, Is.Not.Null);
            Assert.That(kinemationType, Is.Not.Null);
            Assert.That(weaponViewType, Is.Not.Null);
            Assert.That(phaseType, Is.Not.Null);
            Assert.That(fireModeType, Is.Not.Null);

            Behaviour input = null;
            foreach (UnityEngine.Object candidate in UnityEngine.Object.FindObjectsByType(
                inputType, FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (candidate is Behaviour behaviour && behaviour.enabled)
                {
                    input = behaviour;
                    break;
                }
            }
            Assert.That(input, Is.Not.Null, "正式场景缺少本地玩家输入控制器");
            Component action = input.GetComponent(actionType);
            Component combat = input.GetComponent(combatType);
            Component kinemation = input.GetComponent(kinemationType);
            Component weaponView = input.GetComponent(weaponViewType);
            Assert.That(action, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(kinemation, Is.Not.Null);
            Assert.That(weaponView, Is.Not.Null);
            input.enabled = false;

            MethodInfo loadWeapon = actionType.GetMethod("LoadWeaponAsync");
            MethodInfo receiveFire = combatType.GetMethod("ReceiveFireInput");
            MethodInfo setFireMode = combatType.GetMethod("TrySetFireMode");
            MethodInfo tryReload = combatType.GetMethod("TryReload");
            PropertyInfo currentAction = actionType.GetProperty("CurrentAction");
            PropertyInfo currentWeapon = actionType.GetProperty("CurrentWeaponData");
            PropertyInfo firstPersonGun = weaponViewType.GetProperty("FirstPersonWeapon");
            PropertyInfo thirdPersonGun = weaponViewType.GetProperty("ThirdPersonWeapon");
            PropertyInfo actionProgress = actionType.GetProperty("Progress");
            PropertyInfo magazineAmmo = combatType.GetProperty("MagazineAmmo");
            object started = Enum.Parse(phaseType, "Started");
            object canceled = Enum.Parse(phaseType, "Canceled");
            object automatic = Enum.Parse(fireModeType, "Automatic");
            FieldInfo weaponBoneField = kinemationType.GetField(
                "_weaponBone", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo rightArmField = kinemationType.GetField(
                "_rightArm", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo lockWeightField = kinemationType.GetField(
                "_rightHandLockWeight", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo currentIkWeightField = kinemationType.GetField(
                "_currentIkWeight", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(weaponBoneField, Is.Not.Null);
            Assert.That(rightArmField, Is.Not.Null);
            Assert.That(lockWeightField, Is.Not.Null);
            Assert.That(currentIkWeightField, Is.Not.Null);

            string[] weapons = { "weapon.ak.data", "weapon.pdw90.data" };
            foreach (string weapon in weapons)
            {
                Task<bool> task = loadWeapon.Invoke(action, new object[] { weapon }) as Task<bool>;
                Assert.That(task, Is.Not.Null);
                float deadline = Time.realtimeSinceStartup + 12f;
                while (!task.IsCompleted && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.That(task.IsCompletedSuccessfully && task.Result, Is.True,
                    weapon + " 加载失败");
                deadline = Time.realtimeSinceStartup + 6f;
                while (currentAction.GetValue(action) != null &&
                    Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                deadline = Time.realtimeSinceStartup + 15f;
                while ((firstPersonGun.GetValue(weaponView) as GameObject == null ||
                    thirdPersonGun.GetValue(weaponView) as GameObject == null ||
                    GetField(kinemation, "_configuredWeaponData") != currentWeapon.GetValue(action) ||
                    (float)currentIkWeightField.GetValue(kinemation) < 0.9999f) &&
                    Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.That(GetField(kinemation, "_configuredWeaponData"),
                    Is.SameAs(currentWeapon.GetValue(action)),
                    weapon + " 新枪表现配置未完成");
                Assert.That((float)currentIkWeightField.GetValue(kinemation),
                    Is.EqualTo(1f).Within(0.0001f), weapon + " 新枪 IK 尚未就绪");
                for (int frame = 0; frame < 45; frame++)
                {
                    yield return null;
                }
                Assert.That((bool)setFireMode.Invoke(combat, new[] { automatic }), Is.True,
                    weapon + " 无法切换到全自动");

                Transform weaponBone = weaponBoneField.GetValue(kinemation) as Transform;
                object rightArm = rightArmField.GetValue(kinemation);
                Transform hand = rightArm.GetType().GetField("tip").GetValue(rightArm) as Transform;
                Assert.That(weaponBone && hand, Is.True, weapon + " 缺少右手或枪骨");
                GetRelativePose(weaponBone, hand, out Vector3 previousPosition,
                    out Quaternion previousRotation);
                int ammoBefore = (int)magazineAmmo.GetValue(combat);
                receiveFire.Invoke(combat, new[] { started });

                float maximumStepPosition = 0f;
                float maximumStepRotation = 0f;
                for (int frame = 0; frame < 360; frame++)
                {
                    yield return new WaitForEndOfFrame();
                    GetRelativePose(weaponBone, hand, out Vector3 position,
                        out Quaternion rotation);
                    maximumStepPosition = Mathf.Max(maximumStepPosition,
                        Vector3.Distance(previousPosition, position));
                    maximumStepRotation = Mathf.Max(maximumStepRotation,
                        Quaternion.Angle(previousRotation, rotation));
                    previousPosition = position;
                    previousRotation = rotation;
                    if (frame >= 2)
                    {
                        Assert.That((float)lockWeightField.GetValue(kinemation),
                            Is.EqualTo(1f).Within(0.0001f),
                            weapon + " 连射期间右手锁定权重没有保持为 1");
                    }
                    if (ammoBefore - (int)magazineAmmo.GetValue(combat) >= 12)
                    {
                        break;
                    }
                }
                int shots = ammoBefore - (int)magazineAmmo.GetValue(combat);
                Assert.That(shots, Is.GreaterThanOrEqualTo(12),
                    weapon + " 连射不足 12 发，无法形成有效验收");
                Assert.That(maximumStepPosition, Is.LessThanOrEqualTo(0.001f),
                    weapon + " 右手相对枪骨单帧跳变 " +
                    (maximumStepPosition * 1000f).ToString("F3") + "mm");
                Assert.That(maximumStepRotation, Is.LessThanOrEqualTo(1f),
                    weapon + " 右手相对枪骨单帧跳变 " +
                    maximumStepRotation.ToString("F3") + "°");

                receiveFire.Invoke(combat, new[] { canceled });
                float previousWeight = (float)lockWeightField.GetValue(kinemation);
                deadline = Time.realtimeSinceStartup + 3f;
                while (previousWeight > 0.0001f &&
                    Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    float weight = (float)lockWeightField.GetValue(kinemation);
                    Assert.That(weight, Is.LessThanOrEqualTo(previousWeight + 0.0001f),
                        weapon + " 停火后右手锁定权重反向增加");
                    previousWeight = weight;
                }
                Assert.That(previousWeight, Is.EqualTo(0f).Within(0.0001f),
                    weapon + " 停火后仍未退出右手锁定");

                bool akReload = weapon == "weapon.ak.data";
                if (akReload)
                {
                    Type moveType = Type.GetType("PlayerMoveCtrl, Assembly-CSharp");
                    Behaviour move = input.GetComponent(moveType) as Behaviour;
                    FieldInfo sprintField = moveType.GetField(
                        "_isSprinting", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.That(move, Is.Not.Null);
                    Assert.That(sprintField, Is.Not.Null);
                    bool moveWasEnabled = move.enabled;
                    bool wasSprinting = (bool)sprintField.GetValue(move);
                    GetRelativePose(weaponBone, hand, out Vector3 sprintGripPosition,
                        out Quaternion sprintGripRotation);
                    move.enabled = false;
                    sprintField.SetValue(move, true);
                    yield return null;
                    float maximumSprintGripPositionError = 0f;
                    float maximumSprintGripRotationError = 0f;
                    for (int frame = 0; frame < 30; frame++)
                    {
                        yield return new WaitForEndOfFrame();
                        GetRelativePose(weaponBone, hand, out Vector3 position,
                            out Quaternion rotation);
                        maximumSprintGripPositionError = Mathf.Max(
                            maximumSprintGripPositionError,
                            Vector3.Distance(sprintGripPosition, position));
                        maximumSprintGripRotationError = Mathf.Max(
                            maximumSprintGripRotationError,
                            Quaternion.Angle(sprintGripRotation, rotation));
                        Assert.That((float)lockWeightField.GetValue(kinemation),
                            Is.EqualTo(1f).Within(0.0001f),
                            weapon + " 疾跑期间右手没有保持后握把锁定");
                    }
                    sprintField.SetValue(move, wasSprinting);
                    move.enabled = moveWasEnabled;
                    Assert.That(maximumSprintGripPositionError, Is.LessThanOrEqualTo(0.001f),
                        weapon + " 疾跑时右手离开后握把 " +
                        (maximumSprintGripPositionError * 1000f).ToString("F3") + "mm");
                    Assert.That(maximumSprintGripRotationError, Is.LessThanOrEqualTo(1f),
                        weapon + " 疾跑时右手相对后握把旋转 " +
                        maximumSprintGripRotationError.ToString("F3") + "°");
                    for (int frame = 0; frame < 12; frame++)
                    {
                        yield return null;
                    }
                }
                Animator handAnimator = hand.GetComponentInParent<Animator>();
                Assert.That(handAnimator, Is.Not.Null, weapon + " 右手缺少第一人称 Animator");
                List<Vector3> reloadHandPositions = new List<Vector3>();
                List<Quaternion> reloadHandRotations = new List<Quaternion>();
                List<float> reloadSampleProgress = new List<float>();
                reloadHandPositions.Add(
                    handAnimator.transform.InverseTransformPoint(hand.position));
                reloadHandRotations.Add(
                    Quaternion.Inverse(handAnimator.transform.rotation) * hand.rotation);
                reloadSampleProgress.Add(-1f);
                GetRelativePose(weaponBone, hand, out Vector3 reloadGripPosition,
                    out Quaternion reloadGripRotation);
                float maximumReloadGripPositionError = 0f;
                float maximumReloadGripRotationError = 0f;

                Assert.That((bool)tryReload.Invoke(combat, null), Is.True,
                    weapon + " 有空余弹位却无法开始换弹");
                object startedReloadAction = currentAction.GetValue(action);
                Assert.That(startedReloadAction, Is.Not.Null,
                    weapon + " TryReload 返回成功却没有进入换弹动作");
                Assert.That(startedReloadAction.GetType().GetProperty("ActionType")
                        .GetValue(startedReloadAction).ToString(),
                    Does.Contain("Reload"), weapon + " 没有进入 Reload 动作");
                yield return null;
                float previousReloadIk =
                    (float)currentIkWeightField.GetValue(kinemation);
                int reloadFrames = 0;
                deadline = Time.realtimeSinceStartup + 45f;
                while (currentAction.GetValue(action) != null &&
                    Time.realtimeSinceStartup < deadline)
                {
                    yield return new WaitForEndOfFrame();
                    reloadFrames++;
                    reloadHandPositions.Add(
                        handAnimator.transform.InverseTransformPoint(hand.position));
                    reloadHandRotations.Add(
                        Quaternion.Inverse(handAnimator.transform.rotation) * hand.rotation);
                    object activeReloadAction = currentAction.GetValue(action);
                    reloadSampleProgress.Add(activeReloadAction != null
                        ? (float)actionProgress.GetValue(action)
                        : -2f);
                    if (activeReloadAction == null)
                    {
                        break;
                    }

                    float reloadIk =
                        (float)currentIkWeightField.GetValue(kinemation);
                    if (akReload)
                    {
                        Assert.That(reloadIk,
                            Is.LessThanOrEqualTo(previousReloadIk + 0.0001f),
                            weapon + " 换弹进入阶段 IK 权重反向增加");
                        if (reloadFrames >= 8)
                        {
                            Assert.That(reloadIk, Is.EqualTo(0f).Within(0.0001f),
                                weapon + " 换弹 CrossFade 后程序 IK 仍在抢写手腕");
                        }
                        Assert.That((float)lockWeightField.GetValue(kinemation),
                            Is.EqualTo(1f).Within(0.0001f),
                            weapon + " 换弹期间右手没有保持后握把锁定");
                        GetRelativePose(weaponBone, hand, out Vector3 gripPosition,
                            out Quaternion gripRotation);
                        maximumReloadGripPositionError = Mathf.Max(
                            maximumReloadGripPositionError,
                            Vector3.Distance(reloadGripPosition, gripPosition));
                        maximumReloadGripRotationError = Mathf.Max(
                            maximumReloadGripRotationError,
                            Quaternion.Angle(reloadGripRotation, gripRotation));
                    }
                    else
                    {
                        Assert.That(reloadIk, Is.EqualTo(1f).Within(0.0001f),
                            weapon + " 正常换弹不应被 AK 专项保护改变");
                    }
                    previousReloadIk = reloadIk;
                }
                Assert.That(reloadHandPositions.Count, Is.GreaterThan(10),
                    weapon + " 换弹动作没有形成有效采样");
                Assert.That(currentAction.GetValue(action), Is.Null,
                    weapon + " 换弹动作超时");
                float previousRestoreIk =
                    (float)currentIkWeightField.GetValue(kinemation);
                int restoreFrames = 0;
                while (previousRestoreIk < 1f - 0.0001f &&
                    restoreFrames++ < 120)
                {
                    yield return new WaitForEndOfFrame();
                    reloadHandPositions.Add(
                        handAnimator.transform.InverseTransformPoint(hand.position));
                    reloadHandRotations.Add(
                        Quaternion.Inverse(handAnimator.transform.rotation) * hand.rotation);
                    reloadSampleProgress.Add(-3f);
                    float restoreIk =
                        (float)currentIkWeightField.GetValue(kinemation);
                    Assert.That(restoreIk,
                        Is.GreaterThanOrEqualTo(previousRestoreIk - 0.0001f),
                        weapon + " 换弹结束后 IK 权重没有单调恢复");
                    previousRestoreIk = restoreIk;
                }
                Assert.That(previousRestoreIk, Is.EqualTo(1f).Within(0.0001f),
                    weapon + " 换弹完成后程序 IK 没有恢复；表现启用=" +
                    ((Behaviour)kinemation).enabled + "，配置完成=" +
                    GetField(kinemation, "_hasWeaponConfigured") + "，当前动作=" +
                    currentAction.GetValue(action) + "，时间倍率=" + Time.timeScale +
                    "，帧时=" + Time.deltaTime + "，Animator 图有效=" +
                    handAnimator.playableGraph.IsValid() + "，Animator 启用=" +
                    handAnimator.isActiveAndEnabled + "，角色物体激活=" +
                    ((Component)kinemation).gameObject.activeInHierarchy +
                    "，程序图就绪=" + GetField(kinemation, "_isReady") +
                    "，健康死亡=" + input.GetComponent(
                        Type.GetType("CharacterHealth, Assembly-CSharp"))
                        .GetType().GetProperty("IsDead")?.GetValue(
                            input.GetComponent(Type.GetType("CharacterHealth, Assembly-CSharp"))) +
                    "，手部 Animator=" + handAnimator.name);
                if (akReload)
                {
                    Assert.That(maximumReloadGripPositionError, Is.LessThanOrEqualTo(0.001f),
                        weapon + " 换弹时右手离开后握把 " +
                        (maximumReloadGripPositionError * 1000f).ToString("F3") + "mm");
                    Assert.That(maximumReloadGripRotationError, Is.LessThanOrEqualTo(1f),
                        weapon + " 换弹时右手相对后握把旋转 " +
                        maximumReloadGripRotationError.ToString("F3") + "°");
                }

                float maximumPositionSecondDifference = 0f;
                float maximumRotationStepChange = 0f;
                int maximumPositionFrame = -1;
                int maximumRotationFrame = -1;
                for (int frame = 2; frame < reloadHandPositions.Count; frame++)
                {
                    Vector3 previousStep = reloadHandPositions[frame - 1] -
                        reloadHandPositions[frame - 2];
                    Vector3 currentStep = reloadHandPositions[frame] -
                        reloadHandPositions[frame - 1];
                    float positionSecondDifference =
                        Vector3.Distance(previousStep, currentStep);
                    if (positionSecondDifference > maximumPositionSecondDifference)
                    {
                        maximumPositionSecondDifference = positionSecondDifference;
                        maximumPositionFrame = frame;
                    }
                    Quaternion previousRotationStep = Quaternion.Inverse(
                        reloadHandRotations[frame - 2]) * reloadHandRotations[frame - 1];
                    Quaternion currentRotationStep = Quaternion.Inverse(
                        reloadHandRotations[frame - 1]) * reloadHandRotations[frame];
                    float rotationStepChange =
                        Quaternion.Angle(previousRotationStep, currentRotationStep);
                    if (rotationStepChange > maximumRotationStepChange)
                    {
                        maximumRotationStepChange = rotationStepChange;
                        maximumRotationFrame = frame;
                    }
                }
                Assert.That(maximumPositionSecondDifference, Is.LessThanOrEqualTo(0.01f),
                    weapon + " 换弹右手出现高频位置抽动：" +
                    (maximumPositionSecondDifference * 1000f).ToString("F2") +
                    "mm/frame²，样本帧=" + maximumPositionFrame +
                    "，动作进度=" + reloadSampleProgress[maximumPositionFrame].ToString("F3") +
                    "，换弹采样帧=" + reloadFrames +
                    "，总采样帧=" + reloadHandPositions.Count +
                    "，P-2=" + reloadHandPositions[maximumPositionFrame - 2].ToString("F4") +
                    "，P-1=" + reloadHandPositions[maximumPositionFrame - 1].ToString("F4") +
                    "，P=" + reloadHandPositions[maximumPositionFrame].ToString("F4"));
                Assert.That(maximumRotationStepChange, Is.LessThanOrEqualTo(10f),
                    weapon + " 换弹右手出现高频旋转抽动：" +
                    maximumRotationStepChange.ToString("F2") +
                    "°/frame²，样本帧=" + maximumRotationFrame);
            }
            Time.captureFramerate = 0;
        }

        [UnityTest]
        public IEnumerator LocalPlayerCanSwitchEveryCharacterAndReturnToAnbi()
        {
            yield return ProjectPlayModeSmokeTests.LoadValidationSceneAsync();
            yield return null;

            DisableSceneAI();

            Type inputType = Type.GetType("PlayerInputCtrl, Assembly-CSharp");
            Type modelType = Type.GetType("PlayerCharacterModelCtrl, Assembly-CSharp");
            Assert.That(inputType, Is.Not.Null);
            Assert.That(modelType, Is.Not.Null);
            UnityEngine.Object[] inputs = UnityEngine.Object.FindObjectsByType(
                inputType, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            Component model = null;
            for (int i = 0; i < inputs.Length; i++)
            {
                if (inputs[i] is Behaviour input && input.enabled)
                {
                    model = input.GetComponent(modelType);
                    break;
                }
            }
            Assert.That(model, Is.Not.Null);

            Type kinemationType = Type.GetType("PlayerKinemationViewCtrl, Assembly-CSharp");
            Assert.That(kinemationType, Is.Not.Null);
            Component kinemation = model.GetComponent(kinemationType);
            Assert.That(kinemation, Is.Not.Null);

            Type weaponType = Type.GetType("PlayerWeaponViewCtrl, Assembly-CSharp");
            Assert.That(weaponType, Is.Not.Null);
            Component weaponView = model.GetComponent(weaponType);
            Assert.That(weaponView, Is.Not.Null);
            PropertyInfo firstGunProperty = weaponType.GetProperty("FirstPersonWeapon");
            PropertyInfo thirdGunProperty = weaponType.GetProperty("ThirdPersonWeapon");
            float readyDeadline = Time.realtimeSinceStartup + 20f;
            while ((!(firstGunProperty.GetValue(weaponView) as GameObject) ||
                (bool)modelType.GetProperty("IsSwitching").GetValue(model)) &&
                Time.realtimeSinceStartup < readyDeadline)
            {
                yield return null;
            }
            Assert.That(firstGunProperty.GetValue(weaponView) as GameObject, Is.Not.Null,
                "必须先等第一人称武器真正加载完，再测试模型切换。");

            SkinnedMeshRenderer arms = GetField(model, "_armsRenderer") as SkinnedMeshRenderer;
            Assert.That(arms, Is.Not.Null);
            Dictionary<string, Vector3> originalBoneScales = new Dictionary<string, Vector3>();
            Component firstView = GetField(model, "_firstPersonView") as Component;
            Animator firstAnimator = firstView.GetType().GetProperty("CharacterAnimator")
                .GetValue(firstView) as Animator;
            foreach (Transform bone in firstAnimator.GetComponentsInChildren<Transform>(true))
            {
                Assert.That(bone, Is.Not.Null);
                originalBoneScales[bone.name] = bone.lossyScale;
            }
            Component thirdView = GetField(model, "_thirdPersonView") as Component;
            Assert.That(thirdView, Is.Not.Null);
            Vector3 playerScale = model.transform.lossyScale;

            MethodInfo switchMethod = modelType.GetMethod("SwitchModelAsync");
            PropertyInfo currentModel = modelType.GetProperty("CurrentModelId");
            Assert.That(modelType.GetProperty("ModelCount").GetValue(model), Is.EqualTo(4),
                "退位后的雅不能继续占据玩家可选角色位");
            Task<bool> retiredSwitch = switchMethod.Invoke(model,
                new object[] { "character.miyabi" }) as Task<bool>;
            Assert.That(retiredSwitch, Is.Not.Null);
            Assert.That(retiredSwitch.IsCompleted, Is.True);
            Assert.That(retiredSwitch.Result, Is.False, "退位角色不能通过公开切换入口重新启用");
            string[] ids = {
                "character.ellen", "character.zhuyuan",
                "character.belle", "character.anbi"
            };
            foreach (string id in ids)
            {
                Task<bool> switchTask = switchMethod.Invoke(model, new object[] { id }) as Task<bool>;
                Assert.That(switchTask, Is.Not.Null, id);
                float deadline = Time.realtimeSinceStartup + 15f;
                while (!switchTask.IsCompleted && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.That(switchTask.IsCompleted, Is.True, id + " 切换超时");
                Assert.That(switchTask.IsFaulted, Is.False, id);
                Assert.That(switchTask.Result, Is.True, id);
                Assert.That(currentModel.GetValue(model) as string, Is.EqualTo(id));
                yield return null;

                GameObject firstGun = firstGunProperty.GetValue(weaponView) as GameObject;
                GameObject thirdGun = thirdGunProperty.GetValue(weaponView) as GameObject;
                Assert.That(firstGun, Is.Not.Null, id + " 缺少第一人称武器");
                Assert.That(firstGun.activeInHierarchy, Is.True, id + " 第一人称武器被隐藏");
                Assert.That(thirdGun, Is.Not.Null, id + " 缺少第三人称武器");
                Transform weaponRoot = thirdView.GetType().GetProperty("WeaponRoot")
                    .GetValue(thirdView) as Transform;
                AssertScaleNear(weaponRoot.lossyScale, playerScale, id + " 武器挂点缩放");
                Assert.That(thirdGun.transform.lossyScale.magnitude / playerScale.magnitude,
                    Is.InRange(0.1f, 5f), id + " 武器被骨骼的厘米单位放大");

                Animator body = thirdView.GetType().GetProperty("CharacterAnimator")
                    .GetValue(thirdView) as Animator;
                Assert.That(body, Is.Not.Null, id);
                Assert.That(body.isHuman && body.enabled && body.gameObject.activeInHierarchy,
                    Is.True, id + " 第三人称骨架没有正常参与动画");
                Assert.That(body.runtimeAnimatorController, Is.Not.Null, id);
                if (id == "character.anbi")
                {
                    Assert.That(body.transform, Is.SameAs(model.transform),
                        "默认安比必须保留玩家本体上的权威 Animator");
                }
                else
                {
                    Assert.That(body.transform.IsChildOf(thirdView.transform), Is.True,
                        id + " 新模型应跟随第三人称表现根节点的滑铲偏移");
                }
                Assert.That(body.applyRootMotion, Is.False,
                    id + " 角色外观不能独立于玩家移动组件累计 Root Motion");
                Assert.That(body.cullingMode, Is.EqualTo(AnimatorCullingMode.AlwaysAnimate),
                    id + " 离屏时仍需更新武器、命中框及骨骼");
                if (id == "character.zhuyuan")
                {
                    foreach (Transform bone in body.GetComponentsInChildren<Transform>(true))
                    {
                        if (bone.name == "つま先.L" || bone.name == "つま先.R")
                        {
                            HumanBodyBones foot = bone.name.EndsWith(".L")
                                ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot;
                            Assert.That(bone.parent, Is.SameAs(body.GetBoneTransform(foot)),
                                "朱鸢脚趾蒙皮必须随D链脚踝，不能留在未驱动的普通腿链；源父=" +
                                bone.parent.name + "，Animator脚=" +
                                body.GetBoneTransform(foot).name + "，Animator脚趾=" +
                                (body.GetBoneTransform(foot == HumanBodyBones.LeftFoot
                                    ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes)
                                    ? body.GetBoneTransform(foot == HumanBodyBones.LeftFoot
                                        ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes).name
                                    : "未映射"));
                            Assert.That(Vector3.Distance(bone.position, bone.parent.position),
                                Is.InRange(0.05f * Mathf.Abs(playerScale.y),
                                    0.25f * Mathf.Abs(playerScale.y)), "朱鸢鞋长异常");
                        }
                    }
                }
                Vector3 bodyRestPosition = body.transform.localPosition;
                Quaternion bodyRestRotation = body.transform.localRotation;
                body.Play("Sprint", 0, 0f);
                for (int frame = 0; frame < 120; frame++)
                {
                    body.Update(1f / 60f);
                }
                Assert.That(Vector3.Distance(body.transform.localPosition, bodyRestPosition),
                    Is.LessThan(0.001f), id + " 疾跑动画使外观根节点累计偏移");
                Assert.That(Quaternion.Angle(body.transform.localRotation, bodyRestRotation),
                    Is.LessThan(0.1f), id + " 疾跑动画使外观根节点独立旋转");
                body.Play("Idle", 0, 0f);
                body.Update(0f);
                Assert.That(body.humanScale, Is.InRange(0.5f, 1.3f),
                    id + " Avatar 的人形尺寸异常，可能在导入时破坏了骨架单位");
                Transform head = body.GetBoneTransform(HumanBodyBones.Head);
                Transform hips = body.GetBoneTransform(HumanBodyBones.Hips);
                Transform leftFoot = body.GetBoneTransform(HumanBodyBones.LeftFoot);
                Transform rightFoot = body.GetBoneTransform(HumanBodyBones.RightFoot);
                Assert.That(head && hips && leftFoot && rightFoot, Is.True, id + " 缺少人体关键骨骼");
                float heightScale = Mathf.Max(0.001f, Mathf.Abs(playerScale.y));
                float headAboveHips = Vector3.Dot(head.position - hips.position, model.transform.up) / heightScale;
                float hipsAboveFeet = Vector3.Dot(hips.position - (leftFoot.position + rightFoot.position) * 0.5f,
                    model.transform.up) / heightScale;
                Assert.That(headAboveHips, Is.InRange(0.2f, 1.3f), id + " 头部与胯部顺序或比例异常");
                Assert.That(hipsAboveFeet, Is.InRange(0.25f, 1.4f), id + " 腿部比例或落地朝向异常");
                Type gripType = Type.GetType("PlayerThirdPersonGripCtrl, Assembly-CSharp");
                Assert.That(gripType, Is.Not.Null);
                Component grip = model.GetComponent(gripType);
                Assert.That(grip, Is.Not.Null, id + " 缺少第三人称支撑手贴合");
                Type actionType = Type.GetType("WeaponActionCtrl, Assembly-CSharp");
                Component action = model.GetComponent(actionType);
                PropertyInfo currentAction = actionType.GetProperty("CurrentAction");
                float actionDeadline = Time.realtimeSinceStartup + 3f;
                while (currentAction.GetValue(action) != null &&
                    Time.realtimeSinceStartup < actionDeadline)
                {
                    yield return null;
                }
                Assert.That(currentAction.GetValue(action), Is.Null,
                    id + " 等待基础持枪姿势超时");
                yield return new WaitForEndOfFrame();
                if (id != "character.anbi")
                {
                    AssertFirstPersonFingerSafety(kinemation, id);
                }
                Transform sourceHand = GetField(grip, "_sourceHand") as Transform;
                Transform supportHand = body.GetBoneTransform(HumanBodyBones.LeftHand);
                Assert.That(sourceHand && supportHand, Is.True);
                float gunDistance = GetRendererDistance(thirdGun, supportHand.position);
                Assert.That(gunDistance, Is.LessThan(0.35f * heightScale),
                    id + " 支撑手疑似完全脱离武器");
                body.Play("Idle", 0, 0f);
                body.Update(0f);
                Quaternion animatedWrist = supportHand.rotation;
                MethodInfo updateGrip = gripType.GetMethod("LateUpdate",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                updateGrip.Invoke(grip, null);
                if (string.IsNullOrWhiteSpace(GetLeftHandIkPointPath(action)))
                {
                    Assert.That(Quaternion.Angle(animatedWrist, supportHand.rotation),
                        Is.LessThan(1f), id + " 旧回退枪左腕被第一人称掌面轴强行扭转");
                }
                yield return VerifySprintGripAndWeaponChange(model, grip, body,
                    weaponView, firstGunProperty, thirdGunProperty, action,
                    currentAction, heightScale, id);
                Assert.That(arms.sharedMesh, Is.Not.Null, id);
                Assert.That(arms.bones.Length, Is.EqualTo(arms.sharedMesh.bindposes.Length), id);
                foreach (Transform bone in arms.bones)
                {
                    Assert.That(bone, Is.Not.Null, id + " 手臂存在空骨骼");
                    Assert.That(originalBoneScales.ContainsKey(bone.name), Is.True, id + " " + bone.name);
                    AssertScaleNear(bone.lossyScale, originalBoneScales[bone.name],
                        id + " 第一人称骨骼 " + bone.name);
                }

                Type hitboxType = Type.GetType("BodyHitbox, Assembly-CSharp");
                Component[] hitboxes = model.GetComponentsInChildren(hitboxType, true);
                Assert.That(hitboxes.Length, Is.GreaterThan(0), id);
                foreach (Component hitbox in hitboxes)
                {
                    Collider shape = hitbox.GetComponent<Collider>();
                    Assert.That(shape, Is.Not.Null, id);
                    AssertColliderSize(shape, playerScale, id + " 命中框");
                }
                Component ragdoll = GetField(model, "_ragdoll") as Component;
                IList corpseShapes = GetField(ragdoll, "_colliders") as IList;
                Assert.That(corpseShapes.Count, Is.GreaterThan(0), id);
                foreach (Collider shape in corpseShapes)
                {
                    AssertColliderSize(shape, playerScale, id + " 布娃娃碰撞体");
                }
            }
        }

        private static object GetField(Component component, string name)
        {
            return component.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(component);
        }

        private static void GetRelativePose(
            Transform parent,
            Transform child,
            out Vector3 position,
            out Quaternion rotation)
        {
            position = parent.InverseTransformPoint(child.position);
            rotation = Quaternion.Inverse(parent.rotation) * child.rotation;
        }

        private static void DisableSceneAI()
        {
            Type aiType = Type.GetType("AIPlayerCtrl, Assembly-CSharp");
            if (aiType == null)
            {
                return;
            }
            UnityEngine.Object[] agents = UnityEngine.Object.FindObjectsByType(
                aiType, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < agents.Length; i++)
            {
                if (agents[i] is Behaviour behaviour)
                {
                    behaviour.enabled = false;
                }
            }
        }

        private static void AssertFirstPersonFingerSafety(Component kinemation, string context)
        {
            Transform[] bones = GetField(kinemation, "_rightFingerBones") as Transform[];
            Quaternion[] bindRotations =
                GetField(kinemation, "_rightFingerBindRotations") as Quaternion[];
            Vector3[] bindPositions =
                GetField(kinemation, "_rightFingerBindPositions") as Vector3[];
            Vector3[] bindScales = GetField(kinemation, "_rightFingerBindScales") as Vector3[];
            Assert.That(bones, Is.Not.Null, context + " 缺少第一人称右指约束");
            Assert.That(bones.Length, Is.EqualTo(15), context + " 右指骨数量错误");

            float[] swingLimits = { 40f, 50f, 35f };
            float[] twistLimits = { 8f, 5f, 5f };
            for (int i = 0; i < bones.Length; i++)
            {
                Assert.That(bones[i], Is.Not.Null, context + " 缺少右指骨索引 " + i);
                Assert.That(Vector3.Distance(bones[i].localPosition, bindPositions[i]),
                    Is.LessThanOrEqualTo(0.0001f),
                    context + " " + bones[i].name + " 骨长被动画拉伸");
                Assert.That(Vector3.Distance(bones[i].localScale, bindScales[i]),
                    Is.LessThanOrEqualTo(0.0001f),
                    context + " " + bones[i].name + " 被缩放拉伸");

                Quaternion delta = Quaternion.Inverse(bindRotations[i]) * bones[i].localRotation;
                GetSwingTwist(delta, Vector3.right, out float swing, out float twist);
                int joint = i % 3;
                Assert.That(swing, Is.LessThanOrEqualTo(swingLimits[joint] + 0.5f),
                    context + " " + bones[i].name + " 过度弯曲 " + swing.ToString("F2") + "°");
                Assert.That(Mathf.Abs(twist), Is.LessThanOrEqualTo(twistLimits[joint] + 0.5f),
                    context + " " + bones[i].name + " 轴向扭转 " + twist.ToString("F2") + "°");
            }
        }

        private static void GetSwingTwist(
            Quaternion rotation,
            Vector3 twistAxis,
            out float swingAngle,
            out float signedTwist)
        {
            Vector3 vector = new Vector3(rotation.x, rotation.y, rotation.z);
            Vector3 projected = Vector3.Project(vector, twistAxis);
            Quaternion twist = new Quaternion(projected.x, projected.y, projected.z, rotation.w);
            float magnitude = Mathf.Sqrt(
                twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w);
            twist = magnitude > 0.00001f
                ? new Quaternion(
                    twist.x / magnitude,
                    twist.y / magnitude,
                    twist.z / magnitude,
                    twist.w / magnitude)
                : Quaternion.identity;
            Quaternion swing = rotation * Quaternion.Inverse(twist);
            swingAngle = Quaternion.Angle(Quaternion.identity, swing);
            signedTwist = 2f * Mathf.Atan2(
                Vector3.Dot(new Vector3(twist.x, twist.y, twist.z), twistAxis),
                twist.w) * Mathf.Rad2Deg;
            signedTwist = Mathf.DeltaAngle(0f, signedTwist);
        }

        private static string GetLeftHandIkPointPath(Component action)
        {
            PropertyInfo currentWeapon = action.GetType().GetProperty("CurrentWeaponData");
            Assert.That(currentWeapon, Is.Not.Null, "WeaponActionCtrl 缺少 CurrentWeaponData");
            object weaponData = currentWeapon.GetValue(action);
            Assert.That(weaponData, Is.Not.Null, "当前武器数据为空，无法判定锚点来源");
            object ikData = weaponData.GetType().GetProperty("Ik").GetValue(weaponData);
            Assert.That(ikData, Is.Not.Null, "当前武器缺少 Ik 数据");
            object path = ikData.GetType().GetProperty("LeftHandIkPointPath").GetValue(ikData);
            return path as string ?? string.Empty;
        }

        private static IEnumerator VerifySprintGripAndWeaponChange(Component player,
            Component grip, Animator body, Component weaponView, PropertyInfo firstGunProperty,
            PropertyInfo thirdGunProperty, Component action, PropertyInfo currentAction,
            float heightScale, string id)
        {
            Type moveType = Type.GetType("PlayerMoveCtrl, Assembly-CSharp");
            Behaviour move = player.GetComponent(moveType) as Behaviour;
            FieldInfo sprint = moveType.GetField("_isSprinting",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo updateGrip = grip.GetType().GetMethod("LateUpdate",
                BindingFlags.Instance | BindingFlags.NonPublic);
            bool wasEnabled = move.enabled;
            bool wasSprinting = (bool)sprint.GetValue(move);
            Type inputType = Type.GetType("PlayerInputCtrl, Assembly-CSharp");
            Behaviour input = player.GetComponent(inputType) as Behaviour;
            bool inputEnabled = input.enabled;
            input.enabled = false;
            move.enabled = false;
            sprint.SetValue(move, true);
            try
            {
                GameObject originalGun = firstGunProperty.GetValue(weaponView) as GameObject;
                body.Play("Sprint", 0, 0.35f);
                body.Update(0f);
                updateGrip.Invoke(grip, null);
                Transform hand = body.GetBoneTransform(HumanBodyBones.LeftHand);
                GameObject thirdGun = thirdGunProperty.GetValue(weaponView) as GameObject;
                Assert.That(GetRendererDistance(thirdGun, hand.position),
                    Is.LessThan(0.35f * heightScale), id + " 疾跑时左手疑似完全脱离武器");

                Type inventoryType = Type.GetType("PlayerWeaponInventoryCtrl, Assembly-CSharp");
                Component inventory = player.GetComponent(inventoryType);
                Assert.That((bool)inventoryType.GetMethod("TryCycle").Invoke(inventory,
                    new object[] { 1 }), Is.True, id + " 持续疾跑切枪未启动");
                float deadline = Time.realtimeSinceStartup + 15f;
                while ((firstGunProperty.GetValue(weaponView) as GameObject == originalGun ||
                    currentAction.GetValue(action) != null) && Time.realtimeSinceStartup < deadline)
                {
                    sprint.SetValue(move, true);
                    yield return null;
                }
                Assert.That(firstGunProperty.GetValue(weaponView) as GameObject,
                    Is.Not.SameAs(originalGun), id + " 持续疾跑切枪超时");
                Assert.That(currentAction.GetValue(action), Is.Null, id + " 切枪动作未结束");
                body.Play("Sprint", 0, 0.35f);
                body.Update(0f);
                updateGrip.Invoke(grip, null);
                thirdGun = thirdGunProperty.GetValue(weaponView) as GameObject;
                Assert.That(GetRendererDistance(thirdGun, hand.position),
                    Is.LessThan(0.35f * heightScale), id + " 持续疾跑换枪后左手疑似完全脱离武器");
            }
            finally
            {
                sprint.SetValue(move, wasSprinting);
                move.enabled = wasEnabled;
                input.enabled = inputEnabled;
            }
        }

        private static float GetRendererDistance(GameObject root, Vector3 point)
        {
            float nearest = float.PositiveInfinity;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer renderer in renderers)
            {
                nearest = Mathf.Min(nearest,
                    Vector3.Distance(point, renderer.bounds.ClosestPoint(point)));
            }
            return nearest;
        }

        private static void AssertScaleNear(Vector3 actual, Vector3 expected, string message)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(Mathf.Abs(expected.x) * 0.02f + 0.001f), message);
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(Mathf.Abs(expected.y) * 0.02f + 0.001f), message);
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(Mathf.Abs(expected.z) * 0.02f + 0.001f), message);
        }

        private static void AssertColliderSize(Collider shape, Vector3 playerScale, string message)
        {
            Vector3 localSize;
            if (shape is SphereCollider sphere)
            {
                localSize = Vector3.one * sphere.radius * 2f;
            }
            else if (shape is CapsuleCollider capsule)
            {
                localSize = Vector3.one * capsule.radius * 2f;
                localSize[capsule.direction] = capsule.height;
            }
            else if (shape is BoxCollider box)
            {
                localSize = box.size;
            }
            else
            {
                Assert.Fail(message + " 不支持的碰撞体类型 " + shape.GetType().Name);
                return;
            }

            Vector3 worldSize = Vector3.Scale(localSize, shape.transform.lossyScale);
            float relativeSize = worldSize.magnitude / Mathf.Max(0.001f, playerScale.magnitude);
            Assert.That(relativeSize, Is.InRange(0.005f, 3f), message + " 尺寸不合理（含禁用碰撞体）");
        }
    }
}
