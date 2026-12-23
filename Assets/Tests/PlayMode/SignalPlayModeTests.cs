using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace GunDemo.Tests
{
    public sealed class SignalPlayModeTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<Component> _infos = new List<Component>();
        private Behaviour _match;
        private object _previousConfig;
        private object _previousState;
        private bool _previousEnabled;
        private ScriptableObject _mode;
        private Scene _scene;
        private UnityEngine.Object _catalog;

        [SetUp]
        public void SetUp()
        {
            _scene = SceneManager.CreateScene("SignalTest_" + Guid.NewGuid().ToString("N"));
            _catalog = AssetDatabase.LoadMainAssetAtPath("Assets/SO/Signals/SignalCatalog.asset");
            _match = (Behaviour)TypeOf("MatchManager").GetProperty("Instance").GetValue(null);
            _previousConfig = Field(_match, "_config");
            _previousState = Field(_match, "_state");
            _previousEnabled = _match.enabled;
            _match.enabled = false;
            _mode = ScriptableObject.CreateInstance(TypeOf("ModeDefinitionSO"));
            Set(_mode, "_kind", Enum.Parse(TypeOf("ModeKind"), "TeamDeathmatch"));
            Set(_match, "_config", Activator.CreateInstance(TypeOf("MatchConfig"), new object[] { _mode, null, null }));
            Set(_match, "_state", Enum.Parse(TypeOf("MatchState"), "InRound"));
        }

        [TearDown]
        public void TearDown()
        {
            IDictionary participants = (IDictionary)Field(_match, "_participantsByInfo");
            foreach (Component info in _infos)
            {
                participants.Remove(info);
            }
            _infos.Clear();
            foreach (GameObject item in _objects)
            {
                if (item) UnityEngine.Object.DestroyImmediate(item);
            }
            _objects.Clear();
            Set(_match, "_config", _previousConfig);
            Set(_match, "_state", _previousState);
            _match.enabled = _previousEnabled;
            UnityEngine.Object.DestroyImmediate(_mode);
            SceneManager.UnloadSceneAsync(_scene);
        }

        [Test]
        public void QuickRecognitionUsesExistingWheelOptionsWithTolerancePriorityAndOcclusion()
        {
            Component sender = Actor(0, new Vector3(1900f, 1900f, 1900f));
            Component enemy = Actor(1, sender.transform.position + new Vector3(0.6f, 0f, 8f));
            GameObject bomb = NewObject("C4", sender.transform.position + Vector3.forward * 5f);
            bomb.AddComponent<BoxCollider>();
            bomb.AddComponent(TypeOf("BombEntity"));
            bomb.GetComponent<Rigidbody>().isKinematic = true;
            GameObject gun = NewObject("DroppedGun", sender.transform.position + Vector3.forward * 3f);
            gun.AddComponent<BoxCollider>();
            gun.AddComponent(TypeOf("DroppedEquipmentEntity"));
            Physics.SyncTransforms();
            Ray ray = new Ray(sender.transform.position, Vector3.forward);
            Assert.That(QuickId(sender, ray), Is.EqualTo("enemy"), "稍偏离准心的敌人须优先于近处C4和枪械");
            enemy.gameObject.SetActive(false);
            Physics.SyncTransforms();
            Assert.That(QuickId(sender, ray), Is.EqualTo("bomb"));
            bomb.SetActive(false);
            Physics.SyncTransforms();
            Assert.That(QuickId(sender, ray), Is.EqualTo("weapon"));
            gun.SetActive(false);
            enemy.gameObject.SetActive(true);
            GameObject wall = NewObject("Wall", sender.transform.position + Vector3.forward * 4f);
            wall.AddComponent<BoxCollider>().size = new Vector3(5f, 5f, 0.2f);
            Physics.SyncTransforms();
            Assert.That(QuickId(sender, ray), Is.EqualTo("location"), "不能隔墙识别尚未看见的敌人");
            object enemyDefinition = _catalog.GetType().GetMethod("Find").Invoke(_catalog, new object[] { "enemy" });
            object target = TypeOf("SignalTargetResolver").GetMethod("Resolve").Invoke(null,
                new object[] { sender, ray, enemyDefinition });
            Assert.That((bool)target.GetType().GetField("Recognized").GetValue(target), Is.False);
            Assert.That((string)enemyDefinition.GetType().GetProperty("FallbackIconResourceId").GetValue(enemyDefinition),
                Is.EqualTo("ui.signal.icon.unknown"));
        }

        [Test]
        public void TeamPermissionsRejectEnemiesUnknownPlayersAndSoloOpponents()
        {
            Component sender = Actor(0, Vector3.one * 2100f);
            Component friend = Actor(0, sender.transform.position + Vector3.right * 4f);
            Component enemy = Actor(1, sender.transform.position + Vector3.left * 4f);
            MethodInfo observe = TypeOf("SignalTargetResolver").GetMethod("CanObserve");
            Assert.That(observe.Invoke(null, new object[] { sender, sender }), Is.True);
            Assert.That(observe.Invoke(null, new object[] { sender, friend }), Is.True);
            Assert.That(observe.Invoke(null, new object[] { sender, enemy }), Is.False);
            Set(_mode, "_kind", Enum.Parse(TypeOf("ModeKind"), "Solo"));
            Assert.That(observe.Invoke(null, new object[] { sender, friend }), Is.False);
            Assert.That(observe.Invoke(null, new object[] { sender, sender }), Is.True);
        }

        [Test]
        public void SignalInputIsRebindableAndCannotSwitchToToggle()
        {
            object signal = Enum.Parse(TypeOf("GJInputAction"), "Signal");
            Assert.That(TypeOf("InputMgr").GetMethod("CanChangeActivationMode").Invoke(null, new[] { signal }), Is.False);
            object inputCatalog = AssetDatabase.LoadMainAssetAtPath("Assets/SO/Input/InputActionCatalog.asset");
            object data = inputCatalog.GetType().GetMethod("Find").Invoke(inputCatalog, new[] { signal });
            Assert.That(data, Is.Not.Null);
            Assert.That(data.GetType().GetProperty("ActivationMode").GetValue(data).ToString(), Is.EqualTo("Hold"));
            object quick = Enum.Parse(TypeOf("GJInputAction"), "QuickSignal");
            object quickData = inputCatalog.GetType().GetMethod("Find").Invoke(inputCatalog, new[] { quick });
            Assert.That(quickData.GetType().GetProperty("ActivationMode").GetValue(quickData).ToString(), Is.EqualTo("Press"));
            IEnumerable bindings = (IEnumerable)data.GetType().GetProperty("Bindings").GetValue(data);
            IEnumerable quickBindings = (IEnumerable)quickData.GetType().GetProperty("Bindings").GetValue(quickData);
            IEnumerator first = bindings.GetEnumerator();
            IEnumerator second = quickBindings.GetEnumerator();
            Assert.That(first.MoveNext() && second.MoveNext(), Is.True);
            Assert.That(first.Current.GetType().GetProperty("Path").GetValue(first.Current),
                Is.Not.EqualTo(second.Current.GetType().GetProperty("Path").GetValue(second.Current)));
        }

        [Test]
        public void EnemyRecognitionIncludesRangeTargetsAndDamageableObjectsButRejectsProtectedFriendlyAndDeadTargets()
        {
            Component sender = Actor(0, Vector3.one * 2600f);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Gameplay/RangeTarget.prefab");
            GameObject rangeTarget = UnityEngine.Object.Instantiate(prefab);
            SceneManager.MoveGameObjectToScene(rangeTarget, _scene);
            _objects.Add(rangeTarget);
            rangeTarget.transform.position = sender.transform.position + Vector3.forward * 8f;
            ((Behaviour)rangeTarget.GetComponent(TypeOf("RangeTargetCtrl"))).enabled = false;
            Physics.SyncTransforms();
            Collider targetCollider = rangeTarget.GetComponentInChildren<Collider>();
            Ray ray = new Ray(new Vector3(sender.transform.position.x, targetCollider.bounds.center.y,
                sender.transform.position.z), Vector3.forward);
            Assert.That(QuickId(sender, ray), Is.EqualTo("enemy"), "真实靶子不需要注册为比赛参与者");
            rangeTarget.SetActive(false);
            GameObject prop = NewObject("DamageableProp", ray.GetPoint(8f));
            Component health = prop.AddComponent(TypeOf("CharacterHealth"));
            prop.AddComponent<SphereCollider>().radius = 0.25f;
            Physics.SyncTransforms();
            Assert.That(QuickId(sender, ray), Is.EqualTo("enemy"), "不依赖PlayerInfo的受伤物体也可识别");
            Component protection = prop.AddComponent(TypeOf("PlayerSpawnProtectionCtrl"));
            Set(protection, "_isProtected", true);
            Assert.That(QuickId(sender, ray), Is.EqualTo("location"));
            Set(protection, "_isProtected", false);
            TypeOf("CombatDamage").GetMethod("Kill", new[] { TypeOf("CharacterHealth"), TypeOf("PlayerInfo") })
                .Invoke(null, new object[] { health, sender });
            Assert.That(QuickId(sender, ray), Is.EqualTo("location"));
            prop.SetActive(false);
            Actor(0, ray.GetPoint(8f));
            Physics.SyncTransforms();
            Assert.That(QuickId(sender, ray), Is.EqualTo("location"), "同队目标不能标成敌人");
        }

        [UnityTest]
        public IEnumerator RecognizedWeaponNoticeIncludesNameAndMarkerFollowsUntilTargetDisappears()
        {
            Component sender = Actor(0, Vector3.one * 2800f);
            GameObject gun = NewObject("PDW90", sender.transform.position + Vector3.forward * 6f);
            gun.AddComponent<BoxCollider>();
            Component entity = gun.AddComponent(TypeOf("DroppedEquipmentEntity"));
            Set(entity, "_weaponResourceId", "weapon.pdw90.data");
            Physics.SyncTransforms();
            object manager = SignalManager();
            IList messages = (IList)Field(manager, "_messages");
            int previous = messages.Count;
            bool sent = (bool)manager.GetType().GetMethod("TrySend").Invoke(manager,
                new object[] { _catalog, sender, new Ray(sender.transform.position, Vector3.forward), null });
            Assert.That(sent, Is.True);
            float deadline = Time.realtimeSinceStartup + 12f;
            while (messages.Count == previous && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(messages.Count, Is.GreaterThan(previous));
            object message = messages[messages.Count - 1];
            Assert.That(message.GetType().GetProperty("Notice").GetValue(message).ToString(), Does.Contain("PDW90"));
            Assert.That(message.GetType().GetProperty("IconResourceId").GetValue(message), Is.EqualTo("weapon.pdw90.silhouette"));
            Vector3 before = (Vector3)message.GetType().GetProperty("Position").GetValue(message);
            gun.transform.position += Vector3.right * 3f;
            yield return null;
            Vector3 after = (Vector3)message.GetType().GetProperty("Position").GetValue(message);
            Assert.That(Vector3.Distance(after, before + Vector3.right * 3f), Is.LessThan(0.01f));
            gun.SetActive(false);
            yield return null;
            gun.transform.position += Vector3.right * 5f;
            gun.SetActive(true);
            yield return null;
            Assert.That(message.GetType().GetProperty("Position").GetValue(message), Is.EqualTo(after));
        }

        [UnityTest]
        public IEnumerator EnemyMarkerFollowsMovementAndKeepsLastPositionAfterDeath()
        {
            Component sender = Actor(0, Vector3.one * 2900f);
            Component enemy = Actor(1, sender.transform.position + Vector3.forward * 7f);
            Physics.SyncTransforms();
            object manager = SignalManager();
            bool sent = (bool)manager.GetType().GetMethod("TrySend").Invoke(manager,
                new object[] { _catalog, sender, new Ray(sender.transform.position, Vector3.forward), "enemy" });
            Assert.That(sent, Is.True);
            IList messages = (IList)Field(manager, "_messages");
            object message = messages[messages.Count - 1];
            Vector3 before = (Vector3)message.GetType().GetProperty("Position").GetValue(message);
            enemy.transform.position += Vector3.right * 4f;
            yield return null;
            Vector3 after = (Vector3)message.GetType().GetProperty("Position").GetValue(message);
            Assert.That(Vector3.Distance(after, before + Vector3.right * 4f), Is.LessThan(0.01f));
            TypeOf("CombatDamage").GetMethod("Kill", new[] { TypeOf("CharacterHealth"), TypeOf("PlayerInfo") })
                .Invoke(null, new object[] { enemy.GetComponent(TypeOf("CharacterHealth")), sender });
            yield return null;
            enemy.transform.position += Vector3.right * 10f;
            yield return null;
            Assert.That(message.GetType().GetProperty("Position").GetValue(message), Is.EqualTo(after));
        }

        [UnityTest]
        public IEnumerator OnlyLocalAuthorityLoadsSignalViewAndTransferReleasesIt()
        {
            Component sender = Actor(0, Vector3.one * 3000f);
            GameObject actor = sender.gameObject;
            actor.SetActive(false);
            Component authority = actor.AddComponent(TypeOf("PlayerControlAuthorityCtrl"));
            Set(authority, "_initialAuthority", Enum.Parse(TypeOf("PlayerControlAuthority"), "AI"));
            Behaviour input = (Behaviour)actor.AddComponent(TypeOf("PlayerInputCtrl"));
            input.enabled = false;
            Component signal = actor.AddComponent(TypeOf("PlayerSignalCtrl"));
            actor.SetActive(true);
            yield return null;
            yield return null;
            Assert.That(Field(signal, "_resources"), Is.Null, "AI不能按尚未初始化的默认控制权创建本地界面");
            Assert.That(Field(signal, "_view"), Is.Null);
            input.enabled = true;
            authority.GetType().GetMethod("SetAuthority").Invoke(authority,
                new[] { Enum.Parse(TypeOf("PlayerControlAuthority"), "LocalPlayer") });
            float deadline = Time.realtimeSinceStartup + 12f;
            while (Field(signal, "_view") == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Field(signal, "_view"), Is.Not.Null);
            authority.GetType().GetMethod("SetAuthority").Invoke(authority,
                new[] { Enum.Parse(TypeOf("PlayerControlAuthority"), "AI") });
            Assert.That(Field(signal, "_view"), Is.Null);
            Assert.That(Field(signal, "_resources"), Is.Null);
            Assert.That(Field(signal, "_cameraAcquired"), Is.False);
        }

        [UnityTest]
        public IEnumerator WheelOpensWithoutCursorAndReleasesCameraOnCancel()
        {
            Component sender = Actor(0, Vector3.one * 2400f);
            GameObject actor = sender.gameObject;
            actor.SetActive(false);
            actor.AddComponent(TypeOf("PlayerControlAuthorityCtrl"));
            actor.AddComponent(TypeOf("PlayerInputCtrl"));
            Component signal = actor.AddComponent(TypeOf("PlayerSignalCtrl"));
            actor.SetActive(true);
            CursorLockMode previousLock = Cursor.lockState;
            bool previousVisible = Cursor.visible;
            try
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                float deadline = Time.realtimeSinceStartup + 12f;
                while (Field(signal, "_view") == null && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.That(Field(signal, "_view"), Is.Not.Null);
                object manager = SignalManager();
                IList messages = (IList)Field(manager, "_messages");
                int countBefore = messages.Count;
                object command = Activator.CreateInstance(TypeOf("PlayerInputCommand"), new object[]
                {
                    Enum.Parse(TypeOf("GJInputAction"), "Signal"),
                    Enum.Parse(TypeOf("PlayerInputPhase"), "Started"), Vector2.zero
                });
                signal.GetType().GetMethod("Receive", Private).Invoke(signal, new[] { command });
                object release = Activator.CreateInstance(TypeOf("PlayerInputCommand"), new object[]
                {
                    Enum.Parse(TypeOf("GJInputAction"), "Signal"),
                    Enum.Parse(TypeOf("PlayerInputPhase"), "Canceled"), Vector2.zero
                });
                signal.GetType().GetMethod("Receive", Private).Invoke(signal, new[] { release });
                Assert.That(messages.Count, Is.EqualTo(countBefore), "轻点轮盘键不能偷偷发快捷信号");
                signal.GetType().GetMethod("Receive", Private).Invoke(signal, new[] { command });
                Set(signal, "_pressedAt", Time.unscaledTime - 1f);
                yield return null;
                Assert.That(signal.GetType().GetProperty("IsWheelOpen").GetValue(signal), Is.True);
                Assert.That(Cursor.visible, Is.False);
                Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.Locked));
                yield return new WaitForSecondsRealtime(0.2f);
                Canvas.ForceUpdateCanvases();
                Component view = (Component)Field(signal, "_view");
                foreach (Component slice in view.GetComponentsInChildren(TypeOf("RadialSliceGraphic"), false))
                {
                    Assert.That(slice.GetComponent<CanvasRenderer>(), Is.Not.Null);
                    Mesh mesh = slice.GetComponent<CanvasRenderer>().GetMesh();
                    Assert.That(mesh, Is.Not.Null);
                    Assert.That(mesh.vertexCount, Is.GreaterThan(3));
                    Assert.That(mesh.triangles.Length, Is.GreaterThan(3));
                }
                signal.GetType().GetMethod("Cancel").Invoke(signal, null);
                Assert.That(signal.GetType().GetProperty("IsWheelOpen").GetValue(signal), Is.False);
                Assert.That(Field(signal, "_cameraAcquired"), Is.False);
            }
            finally
            {
                signal.GetType().GetMethod("Cancel").Invoke(signal, null);
                Cursor.lockState = previousLock;
                Cursor.visible = previousVisible;
            }
        }

        [UnityTest]
        public IEnumerator ReplayRecordsResolvedSignalOperationsBeforeClipCuts()
        {
            Component sender = Actor(0, Vector3.one * 3100f);
            Component enemy = Actor(1, sender.transform.position + Vector3.forward * 7f);
            IDictionary participants = (IDictionary)Field(_match, "_participantsByInfo");
            IList roster = (IList)Field(_match, "_roster");
            object[] previousRoster = new object[roster.Count];
            roster.CopyTo(previousRoster, 0);
            roster.Clear();
            roster.Add(participants[sender]);
            roster.Add(participants[enemy]);
            object config = Activator.CreateInstance(TypeOf("MatchHighlightConfig"), new object[] { null });
            object recorder = Activator.CreateInstance(TypeOf("MatchReplayRecorder"), new[] { config });
            object previousTime = Field(_match, "_matchTimelineTime");
            Set(_match, "_matchTimelineTime", 100d);
            try
            {
                recorder.GetType().GetMethod("BeginRound").Invoke(recorder, new object[] { _match });
                Component router = (Component)TypeOf("PlayerOperationRouter").GetMethod("GetOrAdd").Invoke(null, new object[] { sender.gameObject });
                Physics.SyncTransforms();
                router.GetType().GetMethod("SubmitSignal").Invoke(router,
                    new object[] { _catalog, new Ray(sender.transform.position, Vector3.forward), null });
                IList instructions = (IList)Field(recorder, "_instructions");
                Assert.That(instructions.Count, Is.EqualTo(2));
                object signal = PublicField(instructions[1], "Operation");
                Assert.That(PublicField(signal, "Kind").ToString(), Is.EqualTo("Signal"));
                Assert.That(PublicField(signal, "ResourceId"), Is.EqualTo("enemy"), "快捷识别只录最终已有选项。");
                Assert.That(PublicField(instructions[1], "ActorSlot"), Is.EqualTo(500));
                object stamp = PublicField(instructions[1], "Stamp");
                Assert.That(PublicField(stamp, "MatchTime"), Is.EqualTo(100d));
                Set(_match, "_matchTimelineTime", 100.2d);
                router.GetType().GetMethod("SubmitAimDirection").Invoke(router, new object[] { Vector3.right });
                Assert.That((long)PublicField(PublicField(instructions[2], "Stamp"), "Sequence"), Is.GreaterThan((long)PublicField(stamp, "Sequence")));
                Set(_match, "_matchTimelineTime", 106.2d);
                recorder.GetType().GetMethod("Tick").Invoke(recorder, new object[] { 106.2d, roster, _match });
                object peak = Activator.CreateInstance(TypeOf("MatchHighlightPeak"), new object[]
                {
                    participants[sender], 100f, 106.1d, 106.1d, 1, 0, "weapon.ak", false, null
                });
                recorder.GetType().GetMethod("SelectPeak").Invoke(recorder, new[] { peak });
                object clip = recorder.GetType().GetMethod("BuildClip").Invoke(recorder,
                    new object[] { Field(_match, "_config"), roster });
                Assert.That(clip, Is.Not.Null);
                Assert.That((double)PublicField(clip, "StartTime"), Is.EqualTo(100.1d).Within(0.001d));
                object restored = JsonUtility.FromJson(JsonUtility.ToJson(clip), TypeOf("MatchReplayClip"));
                IList restoredInstructions = (IList)PublicField(restored, "Instructions");
                Assert.That(restoredInstructions.Count, Is.EqualTo(3));
                Assert.That(PublicField(PublicField(restoredInstructions[1], "Operation"), "ResourceId"), Is.EqualTo("enemy"));
                Assert.That((double)PublicField(PublicField(restoredInstructions[1], "Stamp"), "MatchTime"), Is.LessThan((double)PublicField(restored, "StartTime")), "切入前的信号操作必须保留供隐藏预演。");
                Assert.That(restored.GetType().GetField("Frames"), Is.Null);
                Assert.That(restored.GetType().GetField("Events"), Is.Null);
                yield return null;
            }
            finally
            {
                recorder.GetType().GetMethod("Reset").Invoke(recorder, null);
                Set(_match, "_matchTimelineTime", previousTime);
                roster.Clear();
                foreach (object participant in previousRoster) roster.Add(participant);
            }
        }

        [UnityTest]
        public IEnumerator ReplaySignalsFollowSimulatedTargetsAndRespectTeamClockAndCleanup()
        {
            Set(_match, "_state", Enum.Parse(TypeOf("MatchState"), "MatchOver"));
            Vector3 origin = new Vector3(3200f, 3200f, 3200f);
            Component sender = Actor(0, origin);
            Component friend = Actor(0, origin + Vector3.left * 2f);
            Component enemy = Actor(1, origin + Vector3.forward * 10f);
            object simulation = Activator.CreateInstance(TypeOf("GameplaySimulationContext"), _scene, true, 123u);
            PropertyInfo replayMode = simulation.GetType().GetProperty("Mode");
            replayMode.SetValue(simulation, Enum.Parse(TypeOf("ModeKind"), "TeamDeathmatch"));
            TypeOf("GameplaySimulation").GetMethod("Register").Invoke(null, new[] { simulation });
            simulation.GetType().GetMethod("RegisterActor").Invoke(simulation, new object[] { 500, sender.gameObject, 0 });
            simulation.GetType().GetMethod("RegisterActor").Invoke(simulation, new object[] { 501, friend.gameObject, 0 });
            simulation.GetType().GetMethod("RegisterActor").Invoke(simulation, new object[] { 502, enemy.gameObject, 1 });
            MethodInfo clock = simulation.GetType().GetMethod("SetClock", new[] { typeof(float), typeof(float), typeof(float), typeof(double), typeof(double) });
            clock.Invoke(simulation, new object[] { 0.02f, 0.02f, 1f, 10d, 10d });
            object manager = SignalManager();
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/Signals/SignalView.prefab");
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            _objects.Add(instance);
            Component view = instance.GetComponent(TypeOf("SignalViewUI"));
            Camera camera = NewObject("SignalReplayCamera", origin).AddComponent<Camera>();
            camera.enabled = false;
            try
            {
                Task loading = (Task)view.GetType().GetMethod("ConfigureSimulationReplayAsync").Invoke(view, new object[] { friend, camera });
                float deadline = Time.realtimeSinceStartup + 12f;
                while (!loading.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(loading.IsCompletedSuccessfully, Is.True, loading.Exception?.ToString());
                Physics.SyncTransforms();
                Assert.That(manager.GetType().GetMethod("TrySend").Invoke(manager, new object[]
                    { _catalog, sender, new Ray(origin, Vector3.forward), "enemy" }), Is.True);
                IList messages = (IList)Field(manager, "_messages");
                object message = messages[messages.Count - 1];
                long sequence = (long)message.GetType().GetProperty("Sequence").GetValue(message);
                Vector3 initial = (Vector3)message.GetType().GetProperty("Position").GetValue(message);
                enemy.transform.position += Vector3.right * 2f;
                clock.Invoke(simulation, new object[] { 0.02f, 0.02f, 1f, 12d, 12d });
                manager.GetType().GetMethod("RefreshSimulation").Invoke(manager, new[] { simulation });
                MethodInfo refresh = view.GetType().GetMethod("LateUpdate", Private);
                refresh.Invoke(view, null);
                IDictionary markers = (IDictionary)Field(view, "_markers");
                Assert.That(markers.Count, Is.EqualTo(1), "赛后现场状态不能屏蔽回放域信号。");
                Assert.That(message.GetType().GetProperty("Position").GetValue(message), Is.EqualTo(initial + Vector3.right * 2f));
                Component marker = (Component)markers[sequence];
                CanvasGroup group = (CanvasGroup)Field(marker, "_group");
                Assert.That(group.alpha, Is.EqualTo(1f));
                RectTransform line = (RectTransform)Field(marker, "_line");
                RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)line.parent,
                    camera.WorldToScreenPoint(initial + Vector3.right * 2f), null, out Vector2 expected);
                Assert.That(Vector2.Distance(line.anchoredPosition, expected), Is.LessThan(0.01f));
                float duration = (float)message.GetType().GetProperty("Duration").GetValue(message);
                clock.Invoke(simulation, new object[] { 0.02f, 0.02f, 1f, 10d + duration + 0.3d, 10d + duration + 0.3d });
                refresh.Invoke(view, null);
                Assert.That(group.alpha, Is.EqualTo(0.5f).Within(0.01f));
                view.GetType().GetMethod("SetReplayViewer").Invoke(view, new object[] { enemy, camera });
                refresh.Invoke(view, null);
                Assert.That(markers.Count, Is.Zero, "敌方标记不得泄漏。");
                view.GetType().GetMethod("SetReplayViewer").Invoke(view, new object[] { sender, camera });
                refresh.Invoke(view, null);
                Assert.That(markers.Count, Is.EqualTo(1), "发起者可见自身信号。");
                replayMode.SetValue(simulation, Enum.Parse(TypeOf("ModeKind"), "Solo"));
                refresh.Invoke(view, null);
                Assert.That(markers.Count, Is.EqualTo(1), "个人战回放发起者仍可见自身信号。");
                view.GetType().GetMethod("SetReplayViewer").Invoke(view, new object[] { friend, camera });
                refresh.Invoke(view, null);
                Assert.That(markers.Count, Is.Zero, "个人战回放同队号的其他人不能看到信号。");
                replayMode.SetValue(simulation, Enum.Parse(TypeOf("ModeKind"), "TeamDeathmatch"));
                refresh.Invoke(view, null);
                Assert.That(markers.Count, Is.EqualTo(1), "恢复团队模式后队友可见信号。");
                simulation.GetType().GetProperty("RoundIndex").SetValue(simulation, 1);
                refresh.Invoke(view, null);
                Assert.That(markers.Count, Is.Zero, "信号不能跨回合显示。");
                object resources = Field(view, "_resources");
                UnityEngine.Object.DestroyImmediate(instance);
                Assert.That(resources.GetType().GetProperty("IsDisposed").GetValue(resources), Is.True);
            }
            finally
            {
                manager.GetType().GetMethod("ClearSimulation").Invoke(manager, new[] { simulation });
                TypeOf("GameplaySimulation").GetMethod("Unregister").Invoke(null, new[] { simulation });
            }
        }

        [UnityTest]
        public IEnumerator ReplayNoticesUseReplayTimeWithoutChangingLiveChatHistory()
        {
            GameObject environment = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Gameplay/PlayerRequiredEnvironment.prefab");
            Component template = environment.GetComponentInChildren(TypeOf("GameplayChatUI"), true);
            GameObject instance = UnityEngine.Object.Instantiate(template.gameObject);
            _objects.Add(instance);
            instance.SetActive(true);
            Component chat = instance.GetComponent(TypeOf("GameplayChatUI"));
            string context = (string)Field(chat, "_context");
            MethodInfo records = TypeOf("LocalChatService").GetMethod("GetRecords");
            IList history = (IList)records.Invoke(null, new object[] { context });
            int countBefore = history.Count;
            chat.GetType().GetMethod("BeginReplayOverride").Invoke(chat, null);
            chat.GetType().GetMethod("ShowReplaySignalNotice").Invoke(chat,
                new object[] { "[队友]标记了一个枪械：PDW90", 10d });
            chat.GetType().GetMethod("ApplyReplayTime").Invoke(chat, new object[] { 12d });
            Assert.That(((CanvasGroup)Field(chat, "_historyGroup")).alpha, Is.EqualTo(1f));
            Assert.That(((IList)Field(chat, "_replayEntries")).Count, Is.EqualTo(1));
            Assert.That(((IList)records.Invoke(null, new object[] { context })).Count, Is.EqualTo(countBefore));
            chat.GetType().GetMethod("ApplyReplayTime").Invoke(chat, new object[] { 15.5d });
            Assert.That(((CanvasGroup)Field(chat, "_historyGroup")).alpha, Is.EqualTo(0.5f).Within(0.01f));
            yield return null;
            chat.GetType().GetMethod("EndReplayOverride").Invoke(chat, null);
            Assert.That(Field(chat, "_replayOverride"), Is.False);
            Assert.That(((IList)Field(chat, "_replayEntries")).Count, Is.Zero);
            Assert.That(((IList)records.Invoke(null, new object[] { context })).Count, Is.EqualTo(countBefore));
        }

        [Test]
        public void WheelHasNoIntroTextAndCatalogReferencesOnlyReactionAssets()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/Signals/SignalView.prefab");
            foreach (Transform node in prefab.GetComponentsInChildren<Transform>(true))
            {
                Assert.That(node.name, Is.Not.EqualTo("当前选项"));
                Assert.That(node.name, Is.Not.EqualTo("操作提示"));
            }
            HashSet<Type> types = new HashSet<Type>();
            IEnumerable signals = (IEnumerable)_catalog.GetType().GetProperty("Signals").GetValue(_catalog);
            foreach (object signal in signals)
            {
                IEnumerable reactions = (IEnumerable)signal.GetType().GetProperty("Reactions").GetValue(signal);
                int count = 0;
                foreach (UnityEngine.Object reaction in reactions)
                {
                    Assert.That(reaction, Is.InstanceOf<ScriptableObject>());
                    Assert.That(TypeOf("ISignalReaction").IsInstanceOfType(reaction), Is.True);
                    Assert.That(AssetDatabase.GetAssetPath(reaction), Does.StartWith("Assets/SO/Signals/Reactions/"));
                    types.Add(reaction.GetType());
                    count++;
                }
                Assert.That(count, Is.GreaterThan(0));
            }
            Assert.That(types.Count, Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator SignalledEnemyProvidesDistantMovingIntelWithoutVisibilityOrBlindFireAndExpires()
        {
            Component sender = Actor(0, Vector3.one * 4100f);
            Component friend = Actor(0, sender.transform.position + Vector3.back * 160f);
            Component enemy = Actor(1, sender.transform.position + Vector3.forward * 8f);
            Physics.SyncTransforms();
            object manager = SignalManager();
            Assert.That(manager.GetType().GetMethod("TrySend").Invoke(manager, new object[]
                { _catalog, sender, new Ray(sender.transform.position, Vector3.forward), "enemy" }), Is.True);
            IList messages = (IList)Field(manager, "_messages");
            object message = messages[messages.Count - 1];
            object world = CreateSignalWorld(friend);
            object memory = Activator.CreateInstance(TypeOf("AISignalDecisionMemory"), friend, friend.transform, world);
            object patch = CreateSignalPatch(message, "EnemyIntel", enemy.GetComponent(TypeOf("CharacterHealth")), 0.3f);
            memory.GetType().GetMethod("Receive").Invoke(memory, new[] { patch });
            memory.GetType().GetMethod("Tick").Invoke(memory, null);
            world.GetType().GetMethod("Sense").Invoke(world, null);
            object target = world.GetType().GetProperty("CurrentTarget").GetValue(world);
            Assert.That(target, Is.Not.Null);
            Assert.That(PublicField(target, "Actor"), Is.EqualTo(enemy.GetComponent(TypeOf("CharacterHealth"))));
            Assert.That(PublicField(target, "Visible"), Is.False);
            Assert.That(PublicField(target, "IsSignalOnly"), Is.True);
            enemy.transform.position += Vector3.right * 9f;
            manager.GetType().GetMethod("RefreshTarget", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new[] { message });
            memory.GetType().GetMethod("Tick").Invoke(memory, null);
            Assert.That(Vector3.Distance((Vector3)PublicField(target, "LastKnownPosition"), enemy.transform.position),
                Is.LessThan(0.01f));
            object profile = TypeOf("AIDifficultyProfile").GetMethod("Create").Invoke(null,
                new[] { Enum.Parse(TypeOf("AIDifficulty"), "Normal") });
            object behaviors = Activator.CreateInstance(TypeOf("AIBehaviors"));
            object intent = behaviors.GetType().GetMethod("Build").Invoke(behaviors, new object[]
                { Enum.Parse(TypeOf("AIBehaviorId"), "Investigate"), world, friend.transform, profile,
                    friend.transform.position, Vector3.zero, Vector3.zero, false, 0, null });
            Assert.That(PublicField(intent, "Fire"), Is.False);
            Assert.That(PublicField(intent, "HasMoveDestination"), Is.True);
            float deadline = Time.realtimeSinceStartup + 0.4f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            memory.GetType().GetMethod("Tick").Invoke(memory, null);
            Assert.That(memory.GetType().GetProperty("Count").GetValue(memory), Is.EqualTo(0));
            Assert.That(world.GetType().GetProperty("CurrentTarget").GetValue(world), Is.Null);
        }

        [Test]
        public void PointOrdersHoldAimRespectThreatsCriticalObjectivesAndRoundChanges()
        {
            Component sender = Actor(0, Vector3.one * 4300f);
            Component friend = Actor(0, sender.transform.position + Vector3.right * 4f);
            object world = CreateSignalWorld(friend);
            object memory = Activator.CreateInstance(TypeOf("AISignalDecisionMemory"), friend, friend.transform, world);
            object message = CreateSignalMessage(sender, "defend", sender.transform.position);
            object patch = CreateSignalPatch(message, "Defend", null, 6f);
            memory.GetType().GetMethod("Receive").Invoke(memory, new[] { patch });
            memory.GetType().GetMethod("Tick").Invoke(memory, null);
            MethodInfo apply = memory.GetType().GetMethod("ApplyIntent");
            object intent = Activator.CreateInstance(TypeOf("AIIntent"));
            object[] args = { intent, null };
            Assert.That(apply.Invoke(memory, args), Is.True);
            intent = args[0];
            Assert.That(PublicField(intent, "Aim"), Is.True);
            Assert.That(PublicField(intent, "Fire"), Is.False);
            Assert.That(PublicField(intent, "HasLookPosition"), Is.True);
            Assert.That(PublicField(intent, "HasMoveDestination"), Is.False, "无可达导航时只关注，不盲走");
            object objective = Activator.CreateInstance(TypeOf("AIObjective"), new object[]
                { Vector3.zero, Enum.Parse(TypeOf("AIObjectiveKind"), "Bomb"), 2f, true, true, true });
            args = new[] { Activator.CreateInstance(TypeOf("AIIntent")), objective };
            Assert.That(apply.Invoke(memory, args), Is.False, "不能覆盖拆包等强制目标");
            object threat = Activator.CreateInstance(TypeOf("AITrackedTarget"));
            PublicSet(threat, "Visible", true);
            PublicSet(intent, "Target", threat);
            args = new[] { intent, null };
            Assert.That(apply.Invoke(memory, args), Is.False, "眼前交火优先于地点信号");
            PublicSet(intent, "Target", null);
            PublicSet(intent, "Behavior", Enum.Parse(TypeOf("AIBehaviorId"), "Retreat"));
            args = new[] { intent, null };
            Assert.That(apply.Invoke(memory, args), Is.False);
            int round = (int)Field(_match, "_roundIndex");
            try
            {
                Set(_match, "_roundIndex", round + 1);
                memory.GetType().GetMethod("Tick").Invoke(memory, null);
                Assert.That(memory.GetType().GetProperty("Count").GetValue(memory), Is.EqualTo(0));
            }
            finally
            {
                Set(_match, "_roundIndex", round);
            }
        }

        [Test]
        public void SignalIntelIsSeparateFromPersonalMemoryAndCannotBeResharedWithoutPermissions()
        {
            Component sender = Actor(0, Vector3.one * 4400f);
            Component friend = Actor(0, sender.transform.position + Vector3.back * 160f);
            Component enemy = Actor(1, sender.transform.position + Vector3.forward * 8f);
            object world = CreateSignalWorld(friend);
            object known = Activator.CreateInstance(TypeOf("AITrackedTarget"));
            Component enemyHealth = enemy.GetComponent(TypeOf("CharacterHealth"));
            Vector3 personalPosition = enemy.transform.position + Vector3.left * 10f;
            PublicSet(known, "Actor", enemyHealth);
            PublicSet(known, "LastKnownPosition", personalPosition);
            PublicSet(known, "Confidence", 1f);
            world.GetType().GetMethod("ReceiveSharedTarget").Invoke(world, new[] { known, (object)1f });
            object memory = Activator.CreateInstance(TypeOf("AISignalDecisionMemory"), friend, friend.transform, world);
            object message = CreateSignalMessage(sender, "enemy", enemy.transform.position);
            memory.GetType().GetMethod("Receive").Invoke(memory,
                new[] { CreateSignalPatch(message, "EnemyIntel", enemyHealth, 6f) });
            memory.GetType().GetMethod("Tick").Invoke(memory, null);
            world.GetType().GetMethod("Sense").Invoke(world, null);
            object signalTarget = world.GetType().GetProperty("CurrentTarget").GetValue(world);
            Assert.That(PublicField(signalTarget, "IsSignalOnly"), Is.True);
            Assert.That(PublicField(signalTarget, "LastKnownPosition"), Is.EqualTo(enemy.transform.position));
            object otherWorld = CreateSignalWorld(friend);
            otherWorld.GetType().GetMethod("ReceiveSharedTarget").Invoke(otherWorld,
                new[] { signalTarget, (object)1f });
            otherWorld.GetType().GetMethod("Sense").Invoke(otherWorld, null);
            Assert.That(otherWorld.GetType().GetProperty("CurrentTarget").GetValue(otherWorld), Is.Null);
            memory.GetType().GetMethod("Clear").Invoke(memory, null);
            Set(world, "_nextSenseTime", 0f);
            world.GetType().GetMethod("Sense").Invoke(world, null);
            object remembered = world.GetType().GetProperty("CurrentTarget").GetValue(world);
            Assert.That(remembered, Is.Not.Null);
            Assert.That(PublicField(remembered, "IsSignalOnly"), Is.False);
            Assert.That(PublicField(remembered, "LastKnownPosition"), Is.EqualTo(personalPosition));
        }

        [Test]
        public void LivePublicationDistributesToFriendlyAiWithoutUiAndAuthorityTransferClearsOrders()
        {
            Component sender = Actor(0, Vector3.one * 4500f);
            Component friend = CreateSignalAi(0, sender.transform.position + Vector3.right * 5f);
            Component enemy = CreateSignalAi(1, sender.transform.position + Vector3.left * 5f);
            Assert.That(friend.GetType().GetProperty("CanReceiveSignals").GetValue(friend), Is.True);
            object manager = SignalManager();
            Assert.That(manager.GetType().GetMethod("TrySend").Invoke(manager, new object[]
                { _catalog, sender, new Ray(sender.transform.position, Vector3.forward), "defend" }), Is.True);
            Assert.That(friend.GetType().GetProperty("SignalDecisionCount").GetValue(friend), Is.EqualTo(1));
            Assert.That(enemy.GetType().GetProperty("SignalDecisionCount").GetValue(enemy), Is.EqualTo(0));
            Component authority = friend.GetComponent(TypeOf("PlayerControlAuthorityCtrl"));
            authority.GetType().GetMethod("SetAuthority").Invoke(authority,
                new[] { Enum.Parse(TypeOf("PlayerControlAuthority"), "RemotePlayer") });
            Assert.That(friend.GetType().GetProperty("CanReceiveSignals").GetValue(friend), Is.False);
            Assert.That(friend.GetType().GetProperty("SignalDecisionCount").GetValue(friend), Is.EqualTo(0));
            authority.GetType().GetMethod("SetAuthority").Invoke(authority,
                new[] { Enum.Parse(TypeOf("PlayerControlAuthority"), "AI") });
            Assert.That(friend.GetType().GetProperty("SignalDecisionCount").GetValue(friend), Is.EqualTo(0));
        }

        [Test]
        public void AttackAndDefenseChooseReachablePointsAndDefenseHoldsAimOnArrival()
        {
            Vector3 center = new Vector3(4800f, 0f, 4800f);
            List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one),
                    size = new Vector3(48f, 0.2f, 48f),
                    area = 0
                }
            };
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(center, new Vector3(60f, 10f, 60f)), Vector3.zero, Quaternion.identity);
            Assert.That(data, Is.Not.Null);
            NavMeshDataInstance instance = NavMesh.AddNavMeshData(data);
            try
            {
                Assert.That(NavMesh.SamplePosition(center + Vector3.left * 12f,
                    out NavMeshHit start, 2f, NavMesh.AllAreas), Is.True);
                Component sender = Actor(0, start.position + Vector3.back * 2f);
                Component friend = Actor(0, start.position);
                object world = CreateSignalWorld(friend);
                object memory = Activator.CreateInstance(TypeOf("AISignalDecisionMemory"), friend, friend.transform, world);
                object message = CreateSignalMessage(sender, "defend", center + Vector3.right * 8f);
                memory.GetType().GetMethod("Receive").Invoke(memory,
                    new[] { CreateSignalPatch(message, "Defend", null, 6f) });
                MethodInfo apply = memory.GetType().GetMethod("ApplyIntent");
                object[] args = { Activator.CreateInstance(TypeOf("AIIntent")), null };
                Assert.That(apply.Invoke(memory, args), Is.True);
                Assert.That(PublicField(args[0], "HasMoveDestination"), Is.True);
                Assert.That(PublicField(args[0], "Fire"), Is.False);
                Assert.That(PublicField(args[0], "Sprint"), Is.False);
                Vector3 destination = (Vector3)PublicField(args[0], "MoveDestination");
                Assert.That(Vector3.Distance(destination, center + Vector3.right * 8f), Is.LessThan(4f));
                friend.transform.position = destination;
                args = new object[] { Activator.CreateInstance(TypeOf("AIIntent")), null };
                Assert.That(apply.Invoke(memory, args), Is.True);
                Assert.That(PublicField(args[0], "HasMoveDestination"), Is.False);
                Assert.That(PublicField(args[0], "Aim"), Is.True);
                Assert.That(PublicField(args[0], "HasLookPosition"), Is.True);
                memory.GetType().GetMethod("Clear").Invoke(memory, null);
                friend.transform.position = start.position;
                memory.GetType().GetMethod("Receive").Invoke(memory,
                    new[] { CreateSignalPatch(message, "Attack", null, 6f) });
                args = new object[] { Activator.CreateInstance(TypeOf("AIIntent")), null };
                Assert.That(apply.Invoke(memory, args), Is.True);
                Assert.That(PublicField(args[0], "HasMoveDestination"), Is.True);
                Assert.That(PublicField(args[0], "Sprint"), Is.True);
            }
            finally
            {
                instance.Remove();
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        private Component CreateSignalAi(int team, Vector3 position)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Characters/IdleAIPlayer.prefab");
            GameObject actor = UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity);
            SceneManager.MoveGameObjectToScene(actor, _scene);
            _objects.Add(actor);
            Component info = actor.GetComponent(TypeOf("PlayerInfo"));
            RegisterSignalParticipant(info, team);
            return actor.GetComponent(TypeOf("AIPlayerCtrl"));
        }

        private object CreateSignalWorld(Component receiver)
        {
            object profile = TypeOf("AIDifficultyProfile").GetMethod("Create").Invoke(null,
                new[] { Enum.Parse(TypeOf("AIDifficulty"), "Normal") });
            return Activator.CreateInstance(TypeOf("AIWorldModel"),
                receiver.GetComponent(TypeOf("CharacterHealth")), receiver.transform, (LayerMask)~0, profile);
        }

        private object CreateSignalMessage(Component sender, string id, Vector3 position)
        {
            object message = Activator.CreateInstance(TypeOf("SignalMessage"));
            message.GetType().GetProperty("Sender").SetValue(message, sender);
            message.GetType().GetProperty("SenderTeam").SetValue(message, 0);
            message.GetType().GetProperty("RoundIndex").SetValue(message, Field(_match, "_roundIndex"));
            message.GetType().GetProperty("SignalId").SetValue(message, id);
            message.GetType().GetProperty("Position").SetValue(message, position);
            message.GetType().GetProperty("CreatedAt").SetValue(message, Time.unscaledTime);
            message.GetType().GetProperty("Duration").SetValue(message, 6f);
            return message;
        }

        private object CreateSignalPatch(object message, string kind, Component enemy, float duration)
        {
            return Activator.CreateInstance(TypeOf("SignalDecisionPatch"), new object[]
                { message, Enum.Parse(TypeOf("SignalDecisionKind"), kind), duration, 60, 0f, 1.2f, 3f, enemy, 0.85f });
        }

        private void RegisterSignalParticipant(Component info, int team)
        {
            object slot = Activator.CreateInstance(TypeOf("MatchSlotConfig"));
            Set(slot, "_slot", _infos.Count + 500);
            Set(slot, "_team", team);
            Set(slot, "_modelId", "character.anbi");
            object participant = Activator.CreateInstance(TypeOf("MatchParticipant"),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { slot }, null);
            TypeOf("MatchParticipant").GetMethod("Bind", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(
                participant, new object[] { info, info.GetComponent(TypeOf("CharacterHealth")) });
            ((IDictionary)Field(_match, "_participantsByInfo")).Add(info, participant);
            _infos.Add(info);
        }

        private static object PublicField(object target, string name)
        {
            return target.GetType().GetField(name).GetValue(target);
        }

        private static void PublicSet(object target, string name, object value)
        {
            target.GetType().GetField(name).SetValue(target, value);
        }

        private string QuickId(Component sender, Ray ray)
        {
            object[] args = { _catalog, sender, ray, null };
            object definition = TypeOf("SignalTargetResolver").GetMethod("ResolveQuick").Invoke(null, args);
            Assert.That(definition, Is.Not.Null);
            Assert.That(definition.GetType().GetProperty("ShowInWheel").GetValue(definition), Is.True);
            return (string)definition.GetType().GetProperty("Id").GetValue(definition);
        }

        private Component Actor(int team, Vector3 position)
        {
            GameObject actor = NewObject("SignalActor", position);
            Component info = actor.AddComponent(TypeOf("PlayerInfo"));
            actor.AddComponent(TypeOf("CharacterHealth"));
            actor.AddComponent<SphereCollider>().radius = 0.25f;
            object slot = Activator.CreateInstance(TypeOf("MatchSlotConfig"));
            Set(slot, "_slot", _infos.Count + 500);
            Set(slot, "_team", team);
            Set(slot, "_modelId", "character.anbi");
            object participant = Activator.CreateInstance(TypeOf("MatchParticipant"),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { slot }, null);
            TypeOf("MatchParticipant").GetMethod("Bind", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(
                participant, new object[] { info, actor.GetComponent(TypeOf("CharacterHealth")) });
            ((IDictionary)Field(_match, "_participantsByInfo")).Add(info, participant);
            _infos.Add(info);
            return info;
        }

        private GameObject NewObject(string name, Vector3 position)
        {
            GameObject result = new GameObject(name);
            SceneManager.MoveGameObjectToScene(result, _scene);
            result.transform.position = position;
            _objects.Add(result);
            return result;
        }

        private static Type TypeOf(string name)
        {
            return Type.GetType(name + ", Assembly-CSharp", true);
        }

        private static object SignalManager()
        {
            return TypeOf("TacticalSignalMgr").GetProperty("instance",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy).GetValue(null);
        }

        private static object Field(object target, string name)
        {
            return target.GetType().GetField(name, Private).GetValue(target);
        }

        private static void Set(object target, string name, object value)
        {
            target.GetType().GetField(name, Private).SetValue(target, value);
        }
    }
}
