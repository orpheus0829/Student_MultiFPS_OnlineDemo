using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;

namespace GunDemo.Tests
{
    public sealed class CombatImpactAndCollisionPlayModeTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<object> _infos = new List<object>();
        private Behaviour _manager;
        private bool _managerEnabled;
        private object _config;
        private object _state;
        private ScriptableObject _mode;
        private Scene _testScene;

        [SetUp]
        public void SetUp()
        {
            _testScene = SceneManager.CreateScene("ImpactCollisionTest_" + Guid.NewGuid().ToString("N"));
            _manager = (Behaviour)RuntimeType("MatchManager").GetProperty("Instance").GetValue(null);
            _managerEnabled = _manager.enabled;
            _manager.enabled = false;
            _config = Field(_manager, "_config");
            _state = Field(_manager, "_state");
            _mode = ScriptableObject.CreateInstance(RuntimeType("ModeDefinitionSO"));
            SetField(_mode, "_kind", Enum.Parse(RuntimeType("ModeKind"), "TeamDeathmatch"));
            SetField(_manager, "_config", Activator.CreateInstance(RuntimeType("MatchConfig"),
                new object[] { _mode, null, null }));
            SetField(_manager, "_state", Enum.Parse(RuntimeType("MatchState"), "InRound"));
        }

        [TearDown]
        public void TearDown()
        {
            IDictionary participants = (IDictionary)Field(_manager, "_participantsByInfo");
            foreach (object info in _infos) participants.Remove(info);
            _infos.Clear();
            foreach (GameObject item in _objects)
            {
                if (item) UnityEngine.Object.DestroyImmediate(item);
            }
            _objects.Clear();
            SetField(_manager, "_config", _config);
            SetField(_manager, "_state", _state);
            _manager.enabled = _managerEnabled;
            if (_mode) UnityEngine.Object.DestroyImmediate(_mode);
            SceneManager.UnloadSceneAsync(_testScene);
        }

        [Test]
        public void DeadBootstrapRespawnsThroughRecordedOperationsBeforeGrantingSpawnProtection()
        {
            Type gameplay = RuntimeType("GameplaySimulation");
            object simulation = Activator.CreateInstance(RuntimeType("GameplaySimulationContext"),
                _testScene, true, 902u);
            gameplay.GetMethod("Register").Invoke(null, new[] { simulation });
            try
            {
                GameObject actor = CreateActor(-1, Vector3.zero);
                actor.SetActive(false);
                Behaviour input = (Behaviour)actor.AddComponent(RuntimeType("PlayerInputCtrl"));
                input.enabled = false;
                Behaviour movement = (Behaviour)actor.AddComponent(RuntimeType("PlayerMoveCtrl"));
                GameObject cameraObject = NewObject("ReplayCamera");
                cameraObject.transform.SetParent(actor.transform, false);
                Camera view = cameraObject.AddComponent<Camera>();
                view.enabled = false;
                Behaviour camera = (Behaviour)cameraObject.AddComponent(RuntimeType("FirstPersonCameraCtrl"));
                SetField(camera, "_inputCtrl", input);
                Component protection = actor.AddComponent(RuntimeType("PlayerSpawnProtectionCtrl"));
                Component life = actor.AddComponent(RuntimeType("PlayerLifeCtrl"));
                actor.SetActive(true);
                life.GetType().GetMethod("SetAutoRespawn").Invoke(life, new object[] { false });
                simulation.GetType().GetMethod("RegisterActor").Invoke(simulation, new object[] { 0, actor, 0 });
                Component health = actor.GetComponent(RuntimeType("CharacterHealth"));
                health.GetType().GetMethod("InitializeSimulationState").Invoke(health, new object[] { 100f, 0f, false });
                Assert.That(life.GetType().GetProperty("IsDead").GetValue(life), Is.EqualTo(false));
                life.GetType().GetMethod("RestoreSimulationState").Invoke(life, null);
                Assert.That(life.GetType().GetProperty("IsDead").GetValue(life), Is.EqualTo(true));
                Assert.That(movement.enabled, Is.False);
                Assert.That(camera.enabled, Is.False);
                Assert.That(actor.GetComponent<CharacterController>().enabled, Is.False);
                Assert.That(life.GetType().GetProperty("HasScheduledRespawn").GetValue(life), Is.EqualTo(false));

                object router = RuntimeType("PlayerOperationRouter").GetMethod("GetOrAdd")
                    .Invoke(null, new object[] { actor });
                object operation = Activator.CreateInstance(RuntimeType("GameplayOperation"));
                Type operationType = operation.GetType();
                Type kind = RuntimeType("GameplayOperationKind");
                Vector3 spawn = new Vector3(7f, 2f, -4f);
                operationType.GetField("Kind").SetValue(operation, Enum.Parse(kind, "Respawn"));
                operationType.GetField("Origin").SetValue(operation, spawn);
                operationType.GetField("Direction").SetValue(operation, Vector3.up * 90f);
                router.GetType().GetMethod("Execute").Invoke(router, new[] { operation });
                Assert.That(health.GetType().GetProperty("IsDead").GetValue(health), Is.EqualTo(false));
                Assert.That(life.GetType().GetProperty("IsDead").GetValue(life), Is.EqualTo(false));
                Assert.That(Vector3.Distance(actor.transform.position, spawn), Is.LessThan(0.001f));
                Assert.That(movement.enabled, Is.True);
                Assert.That(camera.enabled, Is.True);
                Assert.That(view.transform.parent, Is.SameAs(actor.transform));
                Assert.That(actor.GetComponent<CharacterController>().enabled, Is.True);
                Assert.That(actor.transform.Find("Head").GetComponent<Collider>().enabled, Is.True);

                GameObject zoneObject = NewObject("ReplaySpawnZone");
                Component zone = zoneObject.AddComponent(RuntimeType("PlayerSpawnZone"));
                ((Behaviour)zone).enabled = false;
                GameObject visual = NewObject("ProtectionVisualPrefab");
                SetField(zone, "_spawnProtectionVisualPrefab", visual);
                simulation.GetType().GetMethod("RegisterObject").Invoke(simulation, new object[] { "world/5/12", zoneObject });
                object state = Activator.CreateInstance(RuntimeType("MatchReplaySpawnProtection"));
                state.GetType().GetField("Enabled").SetValue(state, true);
                state.GetType().GetField("ZoneId").SetValue(state, "world/5/12");
                state.GetType().GetField("Duration").SetValue(state, 5f);
                state.GetType().GetField("RemainingTime").SetValue(state, 3f);
                operationType.GetField("Kind").SetValue(operation, Enum.Parse(kind, "SpawnProtection"));
                operationType.GetField("Protection").SetValue(operation, state);
                router.GetType().GetMethod("Execute").Invoke(router, new[] { operation });
                Assert.That(protection.GetType().GetProperty("IsProtected").GetValue(protection), Is.EqualTo(true));
                Assert.That(protection.GetType().GetProperty("SourceZone").GetValue(protection), Is.SameAs(zone));
                Assert.That(protection.GetType().GetProperty("VisualInstance").GetValue(protection), Is.Not.Null);
            }
            finally
            {
                gameplay.GetMethod("Unregister").Invoke(null, new[] { simulation });
            }
        }

        [Test]
        public void HealthBootstrapsPreserveRecoveryPolicyAndRemainingDelayAcrossSimulationClocks()
        {
            Scene replayScene = SceneManager.CreateScene("HealthReplay_" + Guid.NewGuid().ToString("N"),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            Type simulationType = RuntimeType("GameplaySimulationContext");
            Type gameplay = RuntimeType("GameplaySimulation");
            object sourceSimulation = Activator.CreateInstance(simulationType, _testScene, false, 846u);
            object replaySimulation = Activator.CreateInstance(simulationType, replayScene, true, 847u);
            gameplay.GetMethod("Register").Invoke(null, new[] { sourceSimulation });
            gameplay.GetMethod("Register").Invoke(null, new[] { replaySimulation });
            try
            {
                Component source = NewObject("HealthSource").AddComponent(RuntimeType("CharacterHealth"));
                source.GetType().GetMethod("SetMaximumHealth").Invoke(source, new object[] { 200f, true });
                source.GetType().GetMethod("SetRecoveryEnabled").Invoke(source, new object[] { false });
                RuntimeType("CombatDamage").GetMethod("Apply", new[]
                {
                    RuntimeType("CharacterHealth"), typeof(float), RuntimeType("PlayerInfo")
                }).Invoke(null, new object[] { source, 75f, null });
                object disabledState = source.GetType().GetMethod("CaptureSimulationState").Invoke(source, null);
                source.GetType().GetMethod("SetRecoveryEnabled").Invoke(source, new object[] { true });
                SetField(source, "_nextRecoveryTime", Time.time + 1.75f);
                object pendingState = source.GetType().GetMethod("CaptureSimulationState").Invoke(source, null);
                Assert.That((float)pendingState.GetType().GetField("RecoveryTimeRemaining").GetValue(pendingState),
                    Is.EqualTo(1.75f).Within(0.001f));
                MethodInfo clock = simulationType.GetMethod("SetClock", new[]
                {
                    typeof(float), typeof(float), typeof(float), typeof(double), typeof(double)
                });
                int slot = 900;
                foreach (string bootstrapName in new[] { "MatchReplayActorBootstrap", "MatchReplayWorldBootstrap" })
                {
                    Type bootstrapType = RuntimeType(bootstrapName);
                    object bootstrap = Activator.CreateInstance(bootstrapType);
                    FieldInfo healthState = bootstrapType.GetField("HealthState");
                    GameObject target = NewObject(bootstrapName);
                    SceneManager.MoveGameObjectToScene(target, replayScene);
                    Component health = target.AddComponent(RuntimeType("CharacterHealth"));
                    string objectId;
                    if (bootstrapName == "MatchReplayActorBootstrap")
                    {
                        replaySimulation.GetType().GetMethod("RegisterActor").Invoke(replaySimulation,
                            new object[] { slot, target, 0 });
                        objectId = "actor." + slot;
                    }
                    else
                    {
                        objectId = "world.health";
                        replaySimulation.GetType().GetMethod("RegisterObject").Invoke(replaySimulation,
                            new object[] { objectId, target });
                    }
                    MethodInfo restore = health.GetType().GetMethod("RestoreSimulationState");
                    healthState.SetValue(bootstrap, disabledState);
                    object roundTrip = JsonUtility.FromJson(JsonUtility.ToJson(bootstrap), bootstrapType);
                    clock.Invoke(replaySimulation, new object[] { 0.25f, 0.25f, 1f, 200d, 200d });
                    restore.Invoke(health, new[] { healthState.GetValue(roundTrip) });
                    Assert.That(health.GetType().GetProperty("RecoveryEnabled").GetValue(health), Is.EqualTo(false));
                    Assert.That(health.GetType().GetProperty("MaxHealth").GetValue(health), Is.EqualTo(200f));
                    clock.Invoke(replaySimulation, new object[] { 1f, 1f, 1f, 220d, 220d });
                    Assert.That(simulationType.GetMethod("ExecuteStep").Invoke(replaySimulation,
                        new object[] { objectId + "|CharacterHealth", "Update" }), Is.EqualTo(true));
                    Assert.That(health.GetType().GetProperty("CurrentHealth").GetValue(health), Is.EqualTo(125f),
                        bootstrapName + " 关闭回血必须跨时钟保持，不能默认开启。");
                    healthState.SetValue(bootstrap, pendingState);
                    roundTrip = JsonUtility.FromJson(JsonUtility.ToJson(bootstrap), bootstrapType);
                    clock.Invoke(replaySimulation, new object[] { 0.25f, 0.25f, 1f, 300d, 300d });
                    restore.Invoke(health, new[] { healthState.GetValue(roundTrip) });
                    Assert.That(health.GetType().GetProperty("RecoveryEnabled").GetValue(health), Is.EqualTo(true));
                    clock.Invoke(replaySimulation, new object[] { 0.25f, 0.25f, 1f, 301.5d, 301.5d });
                    simulationType.GetMethod("ExecuteStep").Invoke(replaySimulation,
                        new object[] { objectId + "|CharacterHealth", "Update" });
                    Assert.That(health.GetType().GetProperty("CurrentHealth").GetValue(health), Is.EqualTo(125f),
                        "剩余延迟结束前不能提前恢复。");
                    clock.Invoke(replaySimulation, new object[] { 0.25f, 0.25f, 1f, 301.75d, 301.75d });
                    simulationType.GetMethod("ExecuteStep").Invoke(replaySimulation,
                        new object[] { objectId + "|CharacterHealth", "Update" });
                    Assert.That((float)health.GetType().GetProperty("CurrentHealth").GetValue(health),
                        Is.GreaterThan(125f), "应只等待剩余1.75秒，不能重新等待完整回血延迟。");
                    slot++;
                }
            }
            finally
            {
                gameplay.GetMethod("Unregister").Invoke(null, new[] { sourceSimulation });
                gameplay.GetMethod("Unregister").Invoke(null, new[] { replaySimulation });
                foreach (GameObject item in _objects)
                {
                    if (item && item.scene == replayScene) UnityEngine.Object.DestroyImmediate(item);
                }
                SceneManager.UnloadSceneAsync(replayScene);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SimulationQueriesObserveEveryColliderMoveWithinOneFrame(bool useLocalPhysics)
        {
            bool previousAutoSync = Physics.autoSyncTransforms;
            Scene queryScene = _testScene;
            GameObject owner = null;
            GameObject target = null;
            try
            {
                Physics.autoSyncTransforms = false;
                if (useLocalPhysics)
                {
                    queryScene = SceneManager.CreateScene("TransformQueryReplay_" + Guid.NewGuid().ToString("N"),
                        new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                }
                owner = NewObject("TransformQueryOwner");
                target = NewObject("TransformQueryTarget");
                if (useLocalPhysics)
                {
                    SceneManager.MoveGameObjectToScene(owner, queryScene);
                    SceneManager.MoveGameObjectToScene(target, queryScene);
                }
                Vector3 origin = new Vector3(2800f, 2800f, 2800f);
                target.transform.position = origin + Vector3.left * 20f;
                target.layer = 31;
                BoxCollider collider = target.AddComponent<BoxCollider>();
                MethodInfo raycast = RuntimeType("GameplaySimulationPhysics").GetMethod("Raycast", new[]
                {
                    typeof(Component), typeof(Vector3), typeof(Vector3), typeof(RaycastHit).MakeByRefType(),
                    typeof(float), typeof(int), typeof(QueryTriggerInteraction)
                });
                Assert.That(raycast, Is.Not.Null);
                Vector3[] offsets =
                {
                    new Vector3(0f, 0f, 4f),
                    new Vector3(3f, 0f, 6f),
                    new Vector3(-2f, 0f, 3f),
                    new Vector3(0f, 0f, 8f)
                };
                int frame = Time.frameCount;
                foreach (Vector3 offset in offsets)
                {
                    target.transform.position = origin + offset;
                    Vector3 rayOrigin = origin + Vector3.right * offset.x;
                    object[] arguments =
                    {
                        owner.transform, rayOrigin, Vector3.forward, default(RaycastHit),
                        12f, 1 << target.layer, QueryTriggerInteraction.Ignore
                    };
                    Assert.That((bool)raycast.Invoke(null, arguments), Is.True,
                        "同帧移动后必须立即命中最新位置，localPhysics=" + useLocalPhysics);
                    RaycastHit hit = (RaycastHit)arguments[3];
                    Assert.That(hit.collider, Is.EqualTo(collider));
                    Assert.That(hit.distance, Is.EqualTo(offset.z - 0.5f).Within(0.001f),
                        "命中距离必须来自本次移动后的形状。");
                    target.transform.position += Vector3.right * 2f;
                    arguments[3] = default(RaycastHit);
                    Assert.That((bool)raycast.Invoke(null, arguments), Is.False,
                        "同帧再次移走目标后不能命中旧位置。");
                    Assert.That(Time.frameCount, Is.EqualTo(frame));
                    Assert.That(Physics.autoSyncTransforms, Is.False,
                        "物理查询不能修改全局自动同步配置。");
                }
            }
            finally
            {
                Physics.autoSyncTransforms = previousAutoSync;
                if (owner) UnityEngine.Object.DestroyImmediate(owner);
                if (target) UnityEngine.Object.DestroyImmediate(target);
                if (useLocalPhysics && queryScene.IsValid() && queryScene != _testScene)
                {
                    SceneManager.UnloadSceneAsync(queryScene);
                }
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CharacterMovementObservesColliderChangesWithinOneFrame(bool useLocalPhysics)
        {
            bool previousAutoSync = Physics.autoSyncTransforms;
            Scene movementScene = _testScene;
            GameObject actor = null;
            GameObject blocker = null;
            try
            {
                Physics.autoSyncTransforms = false;
                if (useLocalPhysics)
                {
                    movementScene = SceneManager.CreateScene("CharacterMoveReplay_" + Guid.NewGuid().ToString("N"),
                        new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                }
                actor = NewObject("CharacterMoveOwner");
                blocker = NewObject("CharacterMoveBlocker");
                if (useLocalPhysics)
                {
                    SceneManager.MoveGameObjectToScene(actor, movementScene);
                    SceneManager.MoveGameObjectToScene(blocker, movementScene);
                }
                Vector3 origin = new Vector3(3200f, 3200f, 3200f);
                actor.transform.position = origin;
                CharacterController controller = actor.AddComponent<CharacterController>();
                controller.radius = 0.3f;
                controller.height = 1.8f;
                controller.center = Vector3.up * 0.9f;
                controller.skinWidth = 0.08f;
                controller.minMoveDistance = 0.001f;
                Behaviour movement = (Behaviour)actor.AddComponent(RuntimeType("PlayerMoveCtrl"));
                movement.enabled = false;
                SetField(movement, "_characterController", controller);
                blocker.transform.position = origin + Vector3.up * 0.9f + Vector3.forward * 20f;
                BoxCollider obstacle = blocker.AddComponent<BoxCollider>();
                obstacle.size = new Vector3(4f, 4f, 0.2f);
                MethodInfo move = RuntimeType("PlayerMoveCtrl").GetMethod("MoveCharacter", PrivateInstance);
                Assert.That(move, Is.Not.Null);
                Physics.SyncTransforms();
                int frame = Time.frameCount;
                blocker.transform.position = origin + Vector3.up * 0.9f + Vector3.forward * 1.2f;
                move.Invoke(movement, new object[] { Vector3.forward * 3f });
                Assert.That(controller.collisionFlags & CollisionFlags.Sides, Is.EqualTo(CollisionFlags.Sides),
                    "移动必须立即撞到同帧移入的新障碍，localPhysics=" + useLocalPhysics);
                Assert.That(actor.transform.position.z - origin.z, Is.InRange(0.55f, 1.1f),
                    "角色不能穿过新位置的障碍。");
                Assert.That(Time.frameCount, Is.EqualTo(frame));
                Assert.That(Physics.autoSyncTransforms, Is.False,
                    "角色移动不能修改全局自动同步配置。");
                Vector3 blockedPosition = actor.transform.position;
                blocker.transform.position = origin + Vector3.up * 0.9f + Vector3.forward * 20f;
                move.Invoke(movement, new object[] { Vector3.forward * 3f });
                Assert.That(actor.transform.position.z - blockedPosition.z, Is.EqualTo(3f).Within(0.01f),
                    "同帧移走障碍后不能继续被旧位置挡住。");
                Assert.That(Time.frameCount, Is.EqualTo(frame));
                Assert.That(Physics.autoSyncTransforms, Is.False);
            }
            finally
            {
                Physics.autoSyncTransforms = previousAutoSync;
                if (actor) UnityEngine.Object.DestroyImmediate(actor);
                if (blocker) UnityEngine.Object.DestroyImmediate(blocker);
                if (useLocalPhysics && movementScene.IsValid() && movementScene != _testScene)
                {
                    SceneManager.UnloadSceneAsync(movementScene);
                }
            }
        }

        [Test]
        public void TeammatesPassThroughWhileEnemiesAndWorldStillBlock()
        {
            GameObject player = CreateActor(0, new Vector3(1300f, 1300f, 1300f));
            GameObject teammate = CreateActor(0, player.transform.position + Vector3.right);
            GameObject enemy = CreateActor(1, player.transform.position + Vector3.right * 3f);
            GameObject unknown = CreateActor(-1, player.transform.position + Vector3.back * 3f);
            RefreshAll();
            CharacterController first = player.GetComponent<CharacterController>();
            CharacterController friend = teammate.GetComponent<CharacterController>();
            CharacterController hostile = enemy.GetComponent<CharacterController>();
            Assert.That(Physics.GetIgnoreCollision(first, friend), Is.True);
            Assert.That(Physics.GetIgnoreCollision(first, hostile), Is.False);
            Assert.That(Physics.GetIgnoreCollision(friend, hostile), Is.False);
            Assert.That(Physics.GetIgnoreCollision(first, unknown.GetComponent<CharacterController>()), Is.False);

            Vector3 origin = player.transform.position;
            Physics.SyncTransforms();
            for (int i = 0; i < 40; i++) first.Move(Vector3.right * 0.1f);
            Assert.That(player.transform.position.x - origin.x, Is.InRange(1.5f, 2.6f),
                "应穿过队友并被敌人挡住");

            hostile.enabled = false;
            GameObject wall = NewObject("CollisionTestWall");
            wall.transform.position = origin + Vector3.right * 4f;
            BoxCollider box = wall.AddComponent<BoxCollider>();
            box.size = new Vector3(0.2f, 4f, 4f);
            Physics.SyncTransforms();
            for (int i = 0; i < 30; i++) first.Move(Vector3.right * 0.1f);
            Assert.That(player.transform.position.x - origin.x, Is.InRange(3f, 3.9f),
                "忽略队友不能影响地图碰撞");

            Collider head = teammate.transform.Find("Head").GetComponent<Collider>();
            Physics.SyncTransforms();
            Assert.That(head.Raycast(new Ray(head.bounds.center - Vector3.forward,
                Vector3.forward), out RaycastHit _, 2f), Is.True,
                "队友头部命中体积仍须可被射线命中");
        }

        [Test]
        public void CollisionRelationsRestoreAfterTeamModeAndControllerChanges()
        {
            GameObject first = CreateActor(0, Vector3.one * 1500f);
            GameObject second = CreateActor(0, first.transform.position + Vector3.right);
            CharacterController firstController = first.GetComponent<CharacterController>();
            CharacterController secondController = second.GetComponent<CharacterController>();
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.True);
            secondController.enabled = false;
            secondController.enabled = true;
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.True);

            BindTeam(second, 1);
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.False);
            BindTeam(second, 0);
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.True);
            SetField(_mode, "_kind", Enum.Parse(RuntimeType("ModeKind"), "Solo"));
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.False,
                "个人战不能因默认队号相同而互相穿过");
            SetField(_mode, "_kind", Enum.Parse(RuntimeType("ModeKind"), "Bomb"));
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.True);
            Behaviour collision = (Behaviour)first.GetComponent(RuntimeType("PlayerCollisionCtrl"));
            collision.enabled = false;
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.False);
            collision.enabled = true;
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.True);
            SetField(_manager, "_state", Enum.Parse(RuntimeType("MatchState"), "Idle"));
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.False);
        }

        [Test]
        public void ReplayCollisionRelationsRespectRecordedModeAndTeams()
        {
            Scene scene = SceneManager.CreateScene("CollisionReplay_" + Guid.NewGuid().ToString("N"),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            object simulation = Activator.CreateInstance(RuntimeType("GameplaySimulationContext"),
                scene, true, 412u);
            RuntimeType("GameplaySimulation").GetMethod("Register").Invoke(null, new[] { simulation });
            try
            {
                Vector3 origin = Vector3.one * 1900f;
                GameObject player = CreateActor(-1, origin);
                GameObject sameTeam = CreateActor(-1, origin + Vector3.right);
                GameObject otherTeam = CreateActor(-1, origin + Vector3.right * 3f);
                foreach (GameObject actor in new[] { player, sameTeam, otherTeam })
                {
                    SceneManager.MoveGameObjectToScene(actor, scene);
                }
                MethodInfo register = simulation.GetType().GetMethod("RegisterActor");
                register.Invoke(simulation, new object[] { 0, player, 0 });
                register.Invoke(simulation, new object[] { 1, sameTeam, 0 });
                register.Invoke(simulation, new object[] { 2, otherTeam, 1 });
                simulation.GetType().GetProperty("Mode").SetValue(simulation,
                    Enum.Parse(RuntimeType("ModeKind"), "Solo"));
                CharacterController first = player.GetComponent<CharacterController>();
                CharacterController same = sameTeam.GetComponent<CharacterController>();
                CharacterController other = otherTeam.GetComponent<CharacterController>();
                RefreshAll();
                Assert.That(Physics.GetIgnoreCollision(first, same), Is.False,
                    "个人战回放中默认队号相同的对手仍须有碰撞。");
                Assert.That(Physics.GetIgnoreCollision(first, other), Is.False);
                Physics.SyncTransforms();
                for (int i = 0; i < 40; i++) first.Move(Vector3.right * 0.1f);
                Assert.That(player.transform.position.x - origin.x, Is.InRange(0.1f, 0.7f),
                    "个人战回放必须被最近的对手挡住。");

                first.enabled = false;
                player.transform.position = origin;
                first.enabled = true;
                simulation.GetType().GetProperty("Mode").SetValue(simulation,
                    Enum.Parse(RuntimeType("ModeKind"), "TeamDeathmatch"));
                RefreshAll();
                Assert.That(Physics.GetIgnoreCollision(first, same), Is.True);
                Assert.That(Physics.GetIgnoreCollision(first, other), Is.False);
                Physics.SyncTransforms();
                for (int i = 0; i < 40; i++) first.Move(Vector3.right * 0.1f);
                Assert.That(player.transform.position.x - origin.x, Is.InRange(1.5f, 2.6f),
                    "团队战回放应穿过队友并被敌人挡住。");
            }
            finally
            {
                RuntimeType("GameplaySimulation").GetMethod("Unregister").Invoke(null, new[] { simulation });
                foreach (GameObject item in _objects)
                {
                    if (item && item.scene == scene) UnityEngine.Object.DestroyImmediate(item);
                }
                SceneManager.UnloadSceneAsync(scene);
            }
        }

        [Test]
        public void LiveAndReplayDamageRespectSoloAndTeamRelations()
        {
            Scene scene = SceneManager.CreateScene("DamageReplay_" + Guid.NewGuid().ToString("N"),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            object simulation = Activator.CreateInstance(RuntimeType("GameplaySimulationContext"),
                scene, true, 852u);
            RuntimeType("GameplaySimulation").GetMethod("Register").Invoke(null, new[] { simulation });
            try
            {
                Vector3 origin = Vector3.one * 2100f;
                GameObject livePlayer = CreateActor(0, origin);
                GameObject liveSame = CreateActor(0, origin + Vector3.right);
                GameObject liveOther = CreateActor(1, origin + Vector3.right * 2f);
                GameObject replayPlayer = CreateActor(-1, origin);
                GameObject replaySame = CreateActor(-1, origin + Vector3.right);
                GameObject replayOther = CreateActor(-1, origin + Vector3.right * 2f);
                foreach (GameObject actor in new[] { replayPlayer, replaySame, replayOther })
                {
                    SceneManager.MoveGameObjectToScene(actor, scene);
                }
                MethodInfo register = simulation.GetType().GetMethod("RegisterActor");
                register.Invoke(simulation, new object[] { 0, replayPlayer, 0 });
                register.Invoke(simulation, new object[] { 1, replaySame, 0 });
                register.Invoke(simulation, new object[] { 2, replayOther, 1 });
                MethodInfo canDamage = RuntimeType("CombatDamage").GetMethod("CanDamage");
                MethodInfo apply = RuntimeType("CombatDamage").GetMethod("Apply", new[]
                {
                    RuntimeType("CharacterHealth"), typeof(float), RuntimeType("PlayerInfo")
                });
                Component liveInfo = livePlayer.GetComponent(RuntimeType("PlayerInfo"));
                Component replayInfo = replayPlayer.GetComponent(RuntimeType("PlayerInfo"));
                Component liveHealth = liveSame.GetComponent(RuntimeType("CharacterHealth"));
                Component replayHealth = replaySame.GetComponent(RuntimeType("CharacterHealth"));
                foreach (string modeName in new[] { "Solo", "TeamDeathmatch", "Bomb", "Custom" })
                {
                    object mode = Enum.Parse(RuntimeType("ModeKind"), modeName);
                    SetField(_mode, "_kind", mode);
                    simulation.GetType().GetProperty("Mode").SetValue(simulation, mode);
                    bool solo = modeName == "Solo";
                    Assert.That(_manager.GetType().GetMethod("IsEnemy").Invoke(_manager,
                        new object[] { liveInfo, liveSame.GetComponent(RuntimeType("PlayerInfo")) }),
                        Is.EqualTo(solo), modeName + " 实战同队号敌我关系错误。");
                    Assert.That(_manager.GetType().GetMethod("IsEnemy").Invoke(_manager,
                        new object[] { liveInfo, liveOther.GetComponent(RuntimeType("PlayerInfo")) }), Is.True);
                    Assert.That(canDamage.Invoke(null, new object[] { liveHealth, liveInfo }),
                        Is.EqualTo(solo), modeName + " 实战伤害规则错误。");
                    Assert.That(canDamage.Invoke(null, new object[] { replayHealth, replayInfo }),
                        Is.EqualTo(solo), modeName + " 回放伤害规则错误。");
                    Assert.That(canDamage.Invoke(null, new object[]
                    {
                        replayOther.GetComponent(RuntimeType("CharacterHealth")), replayInfo
                    }), Is.True, modeName + " 不同队号对手须可伤害。");
                    object liveResult = apply.Invoke(null, new object[] { liveHealth, 1f, liveInfo });
                    object replayResult = apply.Invoke(null, new object[] { replayHealth, 1f, replayInfo });
                    Assert.That(liveResult.GetType().GetProperty("WasApplied").GetValue(liveResult), Is.EqualTo(solo));
                    Assert.That(replayResult.GetType().GetProperty("WasApplied").GetValue(replayResult), Is.EqualTo(solo));
                    float healthBefore = (float)liveHealth.GetType().GetProperty("CurrentHealth").GetValue(liveHealth);
                    object crossWorldResult = apply.Invoke(null, new object[] { liveHealth, 1f, replayInfo });
                    Assert.That(crossWorldResult.GetType().GetProperty("WasApplied").GetValue(crossWorldResult), Is.False);
                    Assert.That(liveHealth.GetType().GetProperty("CurrentHealth").GetValue(liveHealth),
                        Is.EqualTo(healthBefore), "切换模式不能允许回放伤害实战对象。");
                }
            }
            finally
            {
                RuntimeType("GameplaySimulation").GetMethod("Unregister").Invoke(null, new[] { simulation });
                foreach (GameObject item in _objects)
                {
                    if (item && item.scene == scene) UnityEngine.Object.DestroyImmediate(item);
                }
                SceneManager.UnloadSceneAsync(scene);
            }
        }

        [Test]
        public void ReplayVoiceVisibilityRespectsSoloAndTeamRelations()
        {
            object simulation = Activator.CreateInstance(RuntimeType("GameplaySimulationContext"),
                _testScene, true, 758u);
            RuntimeType("GameplaySimulation").GetMethod("Register").Invoke(null, new[] { simulation });
            ScriptableObject profile = ScriptableObject.CreateInstance(RuntimeType("CombatVoiceSO"));
            try
            {
                GameObject player = CreateActor(-1, Vector3.one * 2300f);
                GameObject same = CreateActor(-1, player.transform.position + Vector3.right);
                GameObject other = CreateActor(-1, player.transform.position + Vector3.right * 2f);
                MethodInfo register = simulation.GetType().GetMethod("RegisterActor");
                register.Invoke(simulation, new object[] { 0, player, 0 });
                register.Invoke(simulation, new object[] { 1, same, 0 });
                register.Invoke(simulation, new object[] { 2, other, 1 });
                Component listener = player.GetComponent(RuntimeType("PlayerInfo"));
                List<Component> voices = new List<Component>();
                foreach (GameObject actor in new[] { player, same, other })
                {
                    Component voice = actor.AddComponent(RuntimeType("CombatVoiceCtrl"));
                    voice.GetType().GetMethod("SetVoiceProfile").Invoke(voice, new object[] { profile });
                    voice.GetType().GetMethod("SetSimulationListener").Invoke(voice, new object[] { listener });
                    voices.Add(voice);
                }
                MethodInfo canHear = RuntimeType("CombatVoiceCtrl").GetMethod("CanLocalHearVoice", PrivateInstance);
                MethodInfo canObserve = RuntimeType("SignalTargetResolver").GetMethod("CanObserve");
                Component sameInfo = same.GetComponent(RuntimeType("PlayerInfo"));
                Component otherInfo = other.GetComponent(RuntimeType("PlayerInfo"));
                simulation.GetType().GetProperty("Mode").SetValue(simulation,
                    Enum.Parse(RuntimeType("ModeKind"), "TeamDeathmatch"));
                Assert.That(canHear.Invoke(voices[0], null), Is.True);
                Assert.That(canHear.Invoke(voices[1], null), Is.True);
                Assert.That(canHear.Invoke(voices[2], null), Is.False);
                Assert.That(canObserve.Invoke(null, new object[] { listener, listener }), Is.True);
                Assert.That(canObserve.Invoke(null, new object[] { sameInfo, listener }), Is.True);
                Assert.That(canObserve.Invoke(null, new object[] { otherInfo, listener }), Is.False);
                simulation.GetType().GetProperty("Mode").SetValue(simulation,
                    Enum.Parse(RuntimeType("ModeKind"), "Solo"));
                Assert.That(canHear.Invoke(voices[0], null), Is.True, "个人战回放应听到自己。");
                Assert.That(canHear.Invoke(voices[1], null), Is.False, "个人战同默认队号对手不能被误当队友。");
                Assert.That(canHear.Invoke(voices[2], null), Is.False);
                Assert.That(canObserve.Invoke(null, new object[] { listener, listener }), Is.True);
                Assert.That(canObserve.Invoke(null, new object[] { sameInfo, listener }), Is.False);
                Assert.That(canObserve.Invoke(null, new object[] { otherInfo, listener }), Is.False);
                simulation.GetType().GetProperty("PresentationSuppressed").SetValue(simulation, true);
                Assert.That(canHear.Invoke(voices[0], null), Is.False, "隐藏预演不能输出自身语音。");
            }
            finally
            {
                RuntimeType("GameplaySimulation").GetMethod("Unregister").Invoke(null, new[] { simulation });
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        [UnityTest]
        public IEnumerator ImpactLoadingAndDifferentDecalCountsDoNotCreateGameplayContinuations()
        {
            Type simulationType = RuntimeType("GameplaySimulationContext");
            Type gameplay = RuntimeType("GameplaySimulation");
            foreach (bool replay in new[] { false, true })
            {
                object simulation = Activator.CreateInstance(simulationType, _testScene, replay, 778u);
                gameplay.GetMethod("Register").Invoke(null, new[] { simulation });
                List<string> continuations = new List<string>();
                Action<string> recordContinuation = continuations.Add;
                simulationType.GetEvent("AsyncContinuationRecorded").AddEventHandler(simulation, recordContinuation);
                int recordedSteps = 0;
                Action<object> recordStep = value => recordedSteps++;
                EventInfo stepEvent = simulationType.GetEvent("StepRecorded");
                stepEvent.AddEventHandler(simulation, Delegate.CreateDelegate(
                    stepEvent.EventHandlerType, recordStep.Target, recordStep.Method));
                GameObject host = NewObject(replay ? "ReplayImpactPresentation" : "RecordedImpactPresentation");
                Component impact = null;
                try
                {
                    simulationType.GetMethod("RegisterActor").Invoke(simulation, new object[] { 17, host, 0 });
                    impact = host.AddComponent(RuntimeType("BulletImpactCtrl"));
                    Task preparation = (Task)impact.GetType().GetProperty("PreparationTask").GetValue(impact);
                    float deadline = Time.realtimeSinceStartup + 20f;
                    while (!preparation.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.That(preparation.IsCompletedSuccessfully, Is.True);
                    GameObject wall = NewObject("ImpactWall");
                    wall.transform.position = new Vector3(2700f, 2700f, 2700f);
                    BoxCollider collider = wall.AddComponent<BoxCollider>();
                    Physics.SyncTransforms();
                    Assert.That(collider.Raycast(new Ray(wall.transform.position - Vector3.forward * 3f,
                        Vector3.forward), out RaycastHit hit, 5f), Is.True);
                    int count = replay ? 3 : 11;
                    for (int i = 0; i < count; i++) impact.GetType().GetMethod("ShowImpact").Invoke(impact, new object[] { hit });
                    deadline = Time.realtimeSinceStartup + 5f;
                    ICollection decals = (ICollection)Field(impact, "_decals");
                    while (decals.Count < count && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.That(decals.Count, Is.EqualTo(count));
                    impact.GetType().GetMethod("Update", PrivateInstance).Invoke(impact, null);
                    Assert.That(continuations, Is.Empty);
                    Assert.That(recordedSteps, Is.Zero);
                    Assert.That(simulationType.GetProperty("HasPendingAsyncContinuations").GetValue(simulation), Is.False);
                }
                finally
                {
                    if (impact) ((Behaviour)impact).enabled = false;
                    gameplay.GetMethod("Unregister").Invoke(null, new[] { simulation });
                }
            }
        }

        [UnityTest]
        public IEnumerator ProjectileBloodMistUsesAppliedDamageAndReplaysAtSameSize()
        {
            GameObject shooter = CreateActor(0, Vector3.one * 1700f);
            GameObject victim = CreateActor(1, shooter.transform.position + Vector3.forward * 3f);
            Component impact = shooter.AddComponent(RuntimeType("BulletImpactCtrl"));
            Task load = (Task)Field(impact, "_loadTask");
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!load.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(load.IsCompletedSuccessfully, Is.True);
            GameObject projectileObject = NewObject("BloodMistProjectileTest");
            Component projectile = projectileObject.AddComponent(RuntimeType("WeaponProjectileCtrl"));
            ScriptableObject weapon = ScriptableObject.CreateInstance(RuntimeType("WeaponDefinitionSO"));
            object simulation = null;
            Scene replayScene = default;
            try
            {
                projectile.GetType().GetMethod("Initialize").Invoke(projectile, new object[] {
                    weapon, shooter.GetComponent(RuntimeType("PlayerInfo")), shooter.transform,
                    impact, (LayerMask)0, Vector3.forward });
                Component targetHealth = victim.GetComponent(RuntimeType("CharacterHealth"));
                Component head = victim.transform.Find("Head").GetComponent<Collider>();
                Vector3 hitPoint = head.transform.position - Vector3.forward * 0.13f;
                MethodInfo resolve = projectile.GetType().GetMethod("ResolveCharacterHit", PrivateInstance);
                resolve.Invoke(projectile, new object[] { head, hitPoint });
                Assert.That((float)targetHealth.GetType().GetProperty("CurrentHealth").GetValue(targetHealth), Is.LessThan(100f));
                deadline = Time.realtimeSinceStartup + 2f;
                BloodMistInstance(impact, out Component mist);
                while (!mist && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    BloodMistInstance(impact, out mist);
                }
                Assert.That(mist, Is.Not.Null);
                AssertBloodMistPrefabScale(mist, impact);
                Assert.That(Vector3.Distance(mist.transform.position, hitPoint), Is.LessThan(0.001f));
                ParticleSystem particle = mist.GetComponentInChildren<ParticleSystem>();
                Assert.That(particle.main.startColor.color.r, Is.GreaterThan(particle.main.startColor.color.g * 10f));
                Assert.That(particle.main.loop, Is.False);
                particle.Simulate(0.07f, true, true, true);
                Assert.That(particle.particleCount, Is.GreaterThan(0));
                Assert.That(particle.GetComponent<ParticleSystemRenderer>().sharedMaterial.shader.isSupported, Is.True);
                particle.Play(true);

                deadline = Time.realtimeSinceStartup + 2f;
                while (mist && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    BloodMistInstance(impact, out mist);
                }
                Assert.That(mist, Is.Null, "血雾结束后须释放实例");
                BindTeam(victim, 0);
                resolve.Invoke(projectile, new object[] { head, hitPoint });
                yield return null;
                BloodMistInstance(impact, out mist);
                Assert.That(mist, Is.Null, "屏蔽的队友伤害不能生成血雾");
                BindTeam(victim, 1);
                Component protection = victim.AddComponent(RuntimeType("PlayerSpawnProtectionCtrl"));
                SetField(protection, "_isProtected", true);
                SetField(protection, "_expiresAt", float.PositiveInfinity);
                resolve.Invoke(projectile, new object[] { head, hitPoint });
                yield return null;
                BloodMistInstance(impact, out mist);
                Assert.That(mist, Is.Null, "出生保护不能生成血雾");
                protection.GetType().GetMethod("Revoke").Invoke(protection, null);

                float liveHealth = (float)targetHealth.GetType().GetProperty("CurrentHealth").GetValue(targetHealth);
                IDictionary participants = (IDictionary)Field(_manager, "_participantsByInfo");
                object liveParticipant = participants[shooter.GetComponent(RuntimeType("PlayerInfo"))];
                int liveKills = (int)liveParticipant.GetType().GetProperty("Kills").GetValue(liveParticipant);
                int liveScore = (int)liveParticipant.GetType().GetProperty("Score").GetValue(liveParticipant);
                replayScene = SceneManager.CreateScene("ImpactReplay_" + Guid.NewGuid().ToString("N"),
                    new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                simulation = Activator.CreateInstance(RuntimeType("GameplaySimulationContext"), replayScene, true, 321u);
                simulation.GetType().GetProperty("Mode").SetValue(simulation,
                    Enum.Parse(RuntimeType("ModeKind"), "TeamDeathmatch"));
                simulation.GetType().GetProperty("IsBootstrapping").SetValue(simulation, true);
                RuntimeType("GameplaySimulation").GetMethod("Register").Invoke(null, new[] { simulation });
                GameObject replayShooter = CreateActor(-1, shooter.transform.position);
                GameObject replayFriend = CreateActor(-1, shooter.transform.position + Vector3.right);
                GameObject replayVictim = CreateActor(-1, victim.transform.position);
                foreach (GameObject replayActor in new[] { replayShooter, replayFriend, replayVictim })
                    SceneManager.MoveGameObjectToScene(replayActor, replayScene);
                MethodInfo register = simulation.GetType().GetMethod("RegisterActor");
                register.Invoke(simulation, new object[] { 0, replayShooter, 0 });
                register.Invoke(simulation, new object[] { 1, replayFriend, 0 });
                register.Invoke(simulation, new object[] { 2, replayVictim, 1 });
                Component replayImpact = replayShooter.AddComponent(RuntimeType("BulletImpactCtrl"));
                Task replayLoad = (Task)Field(replayImpact, "_loadTask");
                deadline = Time.realtimeSinceStartup + 20f;
                while (!replayLoad.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(replayLoad.IsCompletedSuccessfully, Is.True);
                RefreshAll();
                Assert.That(Physics.GetIgnoreCollision(replayShooter.GetComponent<CharacterController>(), replayFriend.GetComponent<CharacterController>()), Is.True);
                Assert.That(Physics.GetIgnoreCollision(replayShooter.GetComponent<CharacterController>(), replayVictim.GetComponent<CharacterController>()), Is.False);
                Assert.That(Physics.GetIgnoreCollision(replayShooter.GetComponent<CharacterController>(), shooter.GetComponent<CharacterController>()), Is.False, "两个模拟域不能创建跨域忽略碰撞关系。");
                GameObject replayProjectileObject = NewObject("SimulatedBloodMistProjectile");
                Component replayProjectile = replayProjectileObject.AddComponent(RuntimeType("WeaponProjectileCtrl"));
                replayProjectile.GetType().GetMethod("Initialize").Invoke(replayProjectile, new object[] {
                    weapon, replayShooter.GetComponent(RuntimeType("PlayerInfo")), replayShooter.transform,
                    replayImpact, (LayerMask)0, Vector3.forward });
                Collider replayHead = replayVictim.transform.Find("Head").GetComponent<Collider>();
                resolve.Invoke(replayProjectile, new object[] { replayHead, hitPoint });
                Component replayHealth = replayVictim.GetComponent(RuntimeType("CharacterHealth"));
                Assert.That((float)replayHealth.GetType().GetProperty("CurrentHealth").GetValue(replayHealth), Is.LessThan(100f), "重演必须实际走伤害功能。");
                deadline = Time.realtimeSinceStartup + 2f;
                BloodMistInstance(replayImpact, out Component replayMist);
                while (!replayMist && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    BloodMistInstance(replayImpact, out replayMist);
                }
                Assert.That(replayMist, Is.Not.Null, "回放伤害应自然产生血雾。");
                Assert.That(replayMist.gameObject.scene, Is.EqualTo(replayScene));
                AssertBloodMistPrefabScale(replayMist, impact);
                Assert.That(Vector3.Distance(replayMist.transform.position, hitPoint), Is.LessThan(0.001f));
                resolve.Invoke(replayProjectile, new object[] { head, hitPoint });
                Assert.That(targetHealth.GetType().GetProperty("CurrentHealth").GetValue(targetHealth), Is.EqualTo(liveHealth), "回放弹丸不能伤害实战角色。");
                Assert.That(liveParticipant.GetType().GetProperty("Kills").GetValue(liveParticipant), Is.EqualTo(liveKills));
                Assert.That(liveParticipant.GetType().GetProperty("Score").GetValue(liveParticipant), Is.EqualTo(liveScore));
                ((Behaviour)replayImpact).enabled = false;
                Assert.That((int)Field(replayImpact, "_bloodMists").GetType().GetProperty("Count").GetValue(Field(replayImpact, "_bloodMists")), Is.Zero);
                ((Behaviour)impact).enabled = false;
                Assert.That((int)Field(impact, "_bloodMists").GetType().GetProperty("Count").GetValue(Field(impact, "_bloodMists")), Is.Zero);
            }
            finally
            {
                if (simulation != null) RuntimeType("GameplaySimulation").GetMethod("Unregister").Invoke(null, new[] { simulation });
                if (replayScene.IsValid())
                {
                    foreach (GameObject item in _objects)
                        if (item && item.scene == replayScene) UnityEngine.Object.DestroyImmediate(item);
                    SceneManager.UnloadSceneAsync(replayScene);
                }
                UnityEngine.Object.DestroyImmediate(weapon);
            }
        }

        [UnityTest]
        public IEnumerator GenericDamageUsesKnownPositionOnceAndIgnoresObjectScale()
        {
            GameObject host = NewObject("ImpactPresenter");
            Component impact = host.AddComponent(RuntimeType("BulletImpactCtrl"));
            GameObject secondHost = NewObject("SecondImpactPresenter");
            Component secondImpact = secondHost.AddComponent(RuntimeType("BulletImpactCtrl"));
            Task load = (Task)Field(impact, "_loadTask");
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!load.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(load.IsCompletedSuccessfully, Is.True);
            GameObject target = NewObject("GenericDamageable");
            target.transform.localScale = Vector3.one * 30f;
            Component health = target.AddComponent(RuntimeType("CharacterHealth"));
            MethodInfo apply = RuntimeType("CombatDamage").GetMethod("Apply", new[] { RuntimeType("DamageRequest") });
            object request = Activator.CreateInstance(RuntimeType("DamageRequest"), new object[] { health, 1f });
            object result = apply.Invoke(null, new[] { request });
            Assert.That((bool)result.GetType().GetProperty("HasHitPoint").GetValue(result), Is.False);
            BloodMistInstance(impact, out Component mist);
            Assert.That(mist, Is.Null);
            SetProperty(request, "HitPoint", Vector3.zero);
            object copied = Activator.CreateInstance(RuntimeType("DamageRequest"), new[] { request });
            Assert.That((bool)copied.GetType().GetProperty("HasHitPoint").GetValue(copied), Is.True);
            apply.Invoke(null, new[] { copied });
            deadline = Time.realtimeSinceStartup + 2f;
            BloodMistInstance(impact, out mist);
            while (!mist && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                BloodMistInstance(impact, out mist);
            }
            Assert.That(mist, Is.Not.Null, "没有武器来源和头部的受伤物体也应生成血雾");
            Assert.That(mist.transform.position, Is.EqualTo(Vector3.zero), "世界原点是有效命中位置");
            AssertBloodMistPrefabScale(mist, impact);
            BloodMistInstance(secondImpact, out Component duplicate);
            Assert.That(duplicate, Is.Null, "多个玩家不能重复响应同一伤害生成血雾");
        }

        [Test]
        public void MatchLifecycleEndsOnlyItsOwnWorldAndStopsPlantedBomb()
        {
            Scene replayScene = SceneManager.CreateScene("LifecycleReplay_" + Guid.NewGuid().ToString("N"),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            object simulation = Activator.CreateInstance(RuntimeType("GameplaySimulationContext"),
                replayScene, true, 901u);
            RuntimeType("GameplaySimulation").GetMethod("Register").Invoke(null, new[] { simulation });
            try
            {
                GameObject liveDrop = NewObject("LiveLifecycleDrop");
                liveDrop.AddComponent(RuntimeType("DroppedEquipmentEntity"));
                GameObject replayDrop = NewObject("ReplayLifecycleDrop");
                SceneManager.MoveGameObjectToScene(replayDrop, replayScene);
                replayDrop.AddComponent(RuntimeType("DroppedEquipmentEntity"));
                GameObject service = NewObject("ReplayLifecycle");
                SceneManager.MoveGameObjectToScene(service, replayScene);
                Component lifecycle = service.AddComponent(RuntimeType("GameplayMatchLifecycle"));
                Component bombRules = service.AddComponent(RuntimeType("BombRules"));
                GameObject bombObject = NewObject("ReplayLifecycleBomb");
                SceneManager.MoveGameObjectToScene(bombObject, replayScene);
                bombObject.AddComponent<BoxCollider>();
                Component bomb = bombObject.AddComponent(RuntimeType("BombEntity"));
                SetField(bomb, "_state", Enum.Parse(RuntimeType("BombEntityState"), "Planted"));
                SetField(bomb, "_fuseRemaining", 7f);
                SetField(bomb, "_fuseRunning", true);
                SetField(bombRules, "_bomb", bomb);
                SetField(bombRules, "_roundActive", true);
                SetField(bombRules, "_roundPrepared", true);
                simulation.GetType().GetMethod("RegisterObject").Invoke(simulation,
                    new object[] { "service.match", service });
                lifecycle.GetType().GetMethod("Configure").Invoke(lifecycle,
                    new[] { Enum.Parse(RuntimeType("ModeKind"), "Bomb"), bombRules });
                object state = Activator.CreateInstance(RuntimeType("GameplayMatchLifecycleState"));
                state.GetType().GetField("State").SetValue(state,
                    Enum.Parse(RuntimeType("MatchState"), "InRound"));
                state.GetType().GetField("RuleTimeRemaining").SetValue(state, 30f);
                state.GetType().GetField("HasTimeLimit").SetValue(state, true);
                lifecycle.GetType().GetMethod("RestoreState").Invoke(lifecycle, new[] { state });
                simulation.GetType().GetMethod("SetClock", new[]
                {
                    typeof(float), typeof(float), typeof(float), typeof(double), typeof(double)
                }).Invoke(simulation, new object[] { 0.2f, 2f, 0.1f, 50d, 500d });
                simulation.GetType().GetMethod("ExecuteStep").Invoke(simulation,
                    new object[] { "service.match|GameplayMatchLifecycle", "Tick" });
                Assert.That(lifecycle.GetType().GetProperty("RuleTimeRemaining").GetValue(lifecycle), Is.EqualTo(30f));
                Assert.That(lifecycle.GetType().GetProperty("RoundTimeRemaining").GetValue(lifecycle), Is.EqualTo(7f));
                state.GetType().GetField("State").SetValue(state,
                    Enum.Parse(RuntimeType("MatchState"), "RoundOver"));
                state.GetType().GetField("FriendlyScore").SetValue(state, 1);
                state.GetType().GetField("CompletedRoundCount").SetValue(state, 1);
                lifecycle.GetType().GetMethod("ApplyState").Invoke(lifecycle, new[] { state });
                Assert.That(replayDrop.activeSelf, Is.False);
                Assert.That(liveDrop.activeSelf, Is.True, "回放收尾不能清除实战掉枪。");
                Assert.That(simulation.GetType().GetProperty("IsPlayable").GetValue(simulation), Is.EqualTo(false));
                Assert.That(Field(bombRules, "_roundActive"), Is.EqualTo(false));
                Assert.That(Field(bombRules, "_roundPrepared"), Is.EqualTo(false));
                Assert.That(Field(bomb, "_fuseRunning"), Is.EqualTo(false));
                state.GetType().GetField("State").SetValue(state,
                    Enum.Parse(RuntimeType("MatchState"), "MatchOver"));
                lifecycle.GetType().GetMethod("ApplyState").Invoke(lifecycle, new[] { state });
                Assert.That(bombRules.GetType().GetProperty("Bomb").GetValue(bombRules), Is.Null);
                Assert.That(liveDrop.activeSelf, Is.True);
            }
            finally
            {
                RuntimeType("GameplaySimulation").GetMethod("Unregister").Invoke(null, new[] { simulation });
                foreach (GameObject item in _objects)
                {
                    if (item && item.scene == replayScene) UnityEngine.Object.DestroyImmediate(item);
                }
                SceneManager.UnloadSceneAsync(replayScene);
            }
        }

        [Test]
        public void RecordedDamageOwnsHealthArmorAndDeathDespiteDifferentLiveHits()
        {
            Type simulationType = RuntimeType("GameplaySimulationContext");
            Type gameplay = RuntimeType("GameplaySimulation");
            object simulation = Activator.CreateInstance(simulationType, _testScene, true, 948u);
            simulationType.GetProperty("AuthoritativeActorStates").SetValue(simulation, true);
            gameplay.GetMethod("Register").Invoke(null, new[] { simulation });
            try
            {
                GameObject shooter = NewObject("RecordedShooter");
                Component info = shooter.AddComponent(RuntimeType("PlayerInfo"));
                GameObject victim = NewObject("RecordedVictim");
                victim.AddComponent(RuntimeType("PlayerInfo"));
                Component health = victim.AddComponent(RuntimeType("CharacterHealth"));
                Component armor = victim.AddComponent(RuntimeType("PlayerArmorCtrl"));
                Component life = victim.AddComponent(RuntimeType("PlayerLifeCtrl"));
                life.GetType().GetMethod("SetAutoRespawn").Invoke(life, new object[] { false });
                simulationType.GetMethod("RegisterActor").Invoke(simulation, new object[] { 1, shooter, 0 });
                simulationType.GetMethod("RegisterActor").Invoke(simulation, new object[] { 5, victim, 1 });
                int deaths = 0;
                health.GetType().GetEvent("Died").AddEventHandler(health, (Action)(() => deaths++));
                MethodInfo liveDamage = RuntimeType("CombatDamage").GetMethod("Apply", new[]
                { RuntimeType("CharacterHealth"), typeof(float), RuntimeType("PlayerInfo") });
                liveDamage.Invoke(null, new object[] { health, 9999f, info });
                Assert.That(health.GetType().GetProperty("CurrentHealth").GetValue(health), Is.EqualTo(100f));
                object state = Activator.CreateInstance(RuntimeType("CombatDamageSimulationState"));
                object snapshot = health.GetType().GetMethod("CaptureSimulationState").Invoke(health, null);
                Action<object, string, object> set = (target, name, value) => target.GetType().GetField(name).SetValue(target, value);
                set(snapshot, "CurrentHealth", 60f);
                set(state, "TargetId", "actor.5");
                set(state, "InstigatorId", "actor.1");
                set(state, "Outcome", Enum.Parse(RuntimeType("DamageOutcome"), "Hit"));
                set(state, "Health", snapshot);
                set(state, "AppliedDamage", 40f);
                set(state, "RemainingHealth", 60f);
                set(state, "HasArmor", true);
                set(state, "Armor", 25f);
                set(state, "HasHelmet", true);
                MethodInfo restore = RuntimeType("CombatDamage").GetMethod("RestoreSimulationState");
                restore.Invoke(null, new[] { simulation, state });
                Assert.That(health.GetType().GetProperty("CurrentHealth").GetValue(health), Is.EqualTo(60f));
                Assert.That(armor.GetType().GetProperty("Armor").GetValue(armor), Is.EqualTo(25f));
                Assert.That(life.GetType().GetProperty("IsDead").GetValue(life), Is.False);
                liveDamage.Invoke(null, new object[] { health, 9999f, info });
                Assert.That(health.GetType().GetProperty("CurrentHealth").GetValue(health), Is.EqualTo(60f));
                set(snapshot, "CurrentHealth", 0f);
                set(snapshot, "IsDead", true);
                set(state, "Outcome", Enum.Parse(RuntimeType("DamageOutcome"), "Kill"));
                set(state, "AppliedDamage", 60f);
                set(state, "RemainingHealth", 0f);
                set(state, "Armor", 0f);
                restore.Invoke(null, new[] { simulation, state });
                Assert.That(health.GetType().GetProperty("CurrentHealth").GetValue(health), Is.EqualTo(0f));
                Assert.That(life.GetType().GetProperty("IsDead").GetValue(life), Is.True);
                Assert.That(deaths, Is.EqualTo(1));
                liveDamage.Invoke(null, new object[] { health, 9999f, info });
                Assert.That(deaths, Is.EqualTo(1));
            }
            finally
            {
                gameplay.GetMethod("Unregister").Invoke(null, new[] { simulation });
            }
        }
        private void AssertBloodMistPrefabScale(Component mist, Component impact)
        {
            Vector3 expected = BloodMistPrefab(impact).transform.localScale;
            Assert.That(Vector3.Distance(mist.transform.localScale, expected),
                Is.LessThanOrEqualTo(Mathf.Max(0.000001f, expected.magnitude * 0.00001f)),
                "血雾实例须保留预制体尺寸，允许重设父节点时的浮点舍入。");
        }

        private GameObject CreateActor(int team, Vector3 position)
        {
            GameObject actor = NewObject("CollisionActor");
            actor.transform.position = position;
            actor.AddComponent(RuntimeType("PlayerInfo"));
            actor.AddComponent(RuntimeType("CharacterHealth"));
            CharacterController controller = actor.AddComponent<CharacterController>();
            controller.radius = 0.3f;
            controller.height = 1.8f;
            GameObject head = new GameObject("Head");
            head.transform.SetParent(actor.transform, false);
            head.transform.localPosition = Vector3.up * 0.7f;
            SphereCollider collider = head.AddComponent<SphereCollider>();
            collider.radius = 0.13f;
            collider.isTrigger = true;
            Component hitbox = head.AddComponent(RuntimeType("BodyHitbox"));
            SetField(hitbox, "_bodyPart", Enum.Parse(RuntimeType("BodyPart"), "Head"));
            actor.AddComponent(RuntimeType("PlayerCollisionCtrl"));
            if (team >= 0) BindTeam(actor, team);
            return actor;
        }

        private void BindTeam(GameObject actor, int team)
        {
            Component info = actor.GetComponent(RuntimeType("PlayerInfo"));
            object slot = Activator.CreateInstance(RuntimeType("MatchSlotConfig"));
            SetField(slot, "_team", team);
            SetField(slot, "_isAI", true);
            object participant = Activator.CreateInstance(RuntimeType("MatchParticipant"),
                PrivateInstance, null, new[] { slot }, null);
            participant.GetType().GetMethod("Bind", PrivateInstance).Invoke(participant,
                new object[] { info, actor.GetComponent(RuntimeType("CharacterHealth")) });
            ((IDictionary)Field(_manager, "_participantsByInfo"))[info] = participant;
            if (!_infos.Contains(info)) _infos.Add(info);
        }

        private void RefreshAll()
        {
            foreach (GameObject actor in _objects)
            {
                Component collision = actor.GetComponent(RuntimeType("PlayerCollisionCtrl"));
                if (collision) collision.GetType().GetMethod("RefreshCollisions").Invoke(collision, null);
            }
        }

        private GameObject NewObject(string name)
        {
            GameObject instance = new GameObject(name);
            SceneManager.MoveGameObjectToScene(instance, _testScene);
            _objects.Add(instance);
            return instance;
        }

        private static void BloodMistInstance(Component impact, out Component instance)
        {
            instance = null;
            foreach (object item in (IEnumerable)Field(impact, "_bloodMists"))
            {
                if (item is Component component && component) instance = component;
            }
        }

        private static Type RuntimeType(string name)
        {
            return Type.GetType(name + ", Assembly-CSharp", true);
        }

        private static GameObject BloodMistPrefab(Component impact)
        {
            object resources = Field(impact, "_resourceMgr");
            MethodInfo getLoaded = resources.GetType().GetMethod("TryGetLoaded").MakeGenericMethod(typeof(GameObject));
            object[] arguments = { "effect.impact.blood_mist", null };
            Assert.That((bool)getLoaded.Invoke(resources, arguments), Is.True);
            return (GameObject)arguments[1];
        }

        private static object Field(object instance, string name)
        {
            return instance.GetType().GetField(name, PrivateInstance).GetValue(instance);
        }

        private static void SetField(object instance, string name, object value)
        {
            instance.GetType().GetField(name, PrivateInstance).SetValue(instance, value);
        }

        private static void SetProperty(object instance, string name, object value)
        {
            instance.GetType().GetProperty(name).SetValue(instance, value);
        }
    }
}
