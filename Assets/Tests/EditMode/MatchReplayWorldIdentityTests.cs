using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GunDemo.Tests
{
    public sealed class MatchReplayWorldIdentityTests
    {
        private Scene _source;
        private Scene _replay;
        private object _context;

        [SetUp]
        public void SetUp()
        {
            _source = EditorSceneManager.NewPreviewScene();
            _replay = EditorSceneManager.NewPreviewScene();
            _context = Activator.CreateInstance(RuntimeType("GameplaySimulationContext"), _replay, true, 456u);
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.ClosePreviewScene(_replay);
            EditorSceneManager.ClosePreviewScene(_source);
        }

        [Test]
        public async Task LinearReplayCrossesSameRoundCheckpointsWithoutReplacingItsWorld()
        {
            Type bootstrapType = RuntimeType("MatchReplayBootstrap");
            object clip = Activator.CreateInstance(RuntimeType("MatchReplayClip"));
            IList bootstraps = (IList)clip.GetType().GetField("Bootstraps").GetValue(clip);
            for (int i = 0; i < 3; i++)
            {
                object bootstrap = Activator.CreateInstance(bootstrapType);
                object stamp = bootstrapType.GetField("Stamp").GetValue(bootstrap);
                stamp.GetType().GetField("RoundIndex").SetValue(stamp, i == 2 ? 3 : 2);
                stamp.GetType().GetField("MatchTime").SetValue(stamp, i * 5d);
                stamp.GetType().GetField("Tick").SetValue(stamp, (long)i);
                bootstrapType.GetField("Stamp").SetValue(bootstrap, stamp);
                bootstraps.Add(bootstrap);
            }
            clip.GetType().GetField("EndTime").SetValue(clip, 15d);
            IList instructions = (IList)clip.GetType().GetField("Instructions").GetValue(clip);
            for (int i = 0; i < 2; i++)
            {
                object instruction = Activator.CreateInstance(RuntimeType("MatchReplayInstruction"));
                Type type = instruction.GetType();
                type.GetField("Kind").SetValue(instruction, Enum.Parse(RuntimeType("MatchReplayInstructionKind"), "Bootstrap"));
                type.GetField("BootstrapIndex").SetValue(instruction, i);
                type.GetField("Stamp").SetValue(instruction, bootstrapType.GetField("Stamp").GetValue(bootstraps[i]));
                instructions.Add(instruction);
            }
            Type runnerType = RuntimeType("MatchInputReplayRunner");
            object runner = Activator.CreateInstance(runnerType);
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            runnerType.GetField("_clip", fields).SetValue(runner, clip);
            runnerType.GetField("_bootstrap", fields).SetValue(runner, bootstraps[0]);
            runnerType.GetField("_bootstrapIndex", fields).SetValue(runner, 0);
            runnerType.GetField("_simulation", fields).SetValue(runner, _context);
            runnerType.GetField("_scene", fields).SetValue(runner, _replay);
            await (Task)runnerType.GetMethod("AdvanceToAsync").Invoke(runner, new object[] { 6d });
            Assert.That(runnerType.GetField("_simulation", fields).GetValue(runner), Is.SameAs(_context));
            Assert.That(runnerType.GetProperty("WorldBuildCount").GetValue(runner), Is.EqualTo(0));
            Assert.That(runnerType.GetField("_instructionIndex", fields).GetValue(runner), Is.EqualTo(2));
            Assert.That(runnerType.GetMethod("RequiresWorldRebuild", fields).Invoke(runner, new object[] { 2 }), Is.EqualTo(true));
        }

        [Test]
        public void ReplayResolution_UsesLongestExplicitAncestorWithoutGuessingWorldRoots()
        {
            GameObject root = CreateObject("ExplicitRoot", _replay);
            GameObject child = CreateObject("Child", _replay, root.transform);
            Register("world/3", root);
            Assert.That(Resolve("world/33/0"), Is.Null);
            Assert.That(Resolve("world/30/0"), Is.Null);

            Register("world/33", root);
            Assert.That(Resolve("world/33/0|Transform"), Is.SameAs(child));

            CreateObject("Sibling", _replay, root.transform);
            GameObject fallbackBranch = CreateObject("FallbackBranch", _replay, root.transform);
            CreateObject("FallbackZero", _replay, fallbackBranch.transform);
            CreateObject("FallbackOne", _replay, fallbackBranch.transform);
            GameObject detached = CreateObject("DetachedRecordedBranch", _replay);
            GameObject leaf = CreateObject("Leaf", _replay, detached.transform);
            Register("world/33/2", detached);
            Assert.That(Resolve("world/33/2/0"), Is.SameAs(leaf));
            Assert.That(Resolve("world/33/2/1"), Is.Null);
            Assert.That(Resolve("world/33/2/invalid"), Is.Null);
            Assert.That(Resolve("world/33/2/-1"), Is.Null);
            Assert.That(Resolve("world/330/0"), Is.Null);
        }

        [Test]
        public void WorldPaths_EscapeNamesAndIgnoreExcludedDuplicateRootsAndChildren()
        {
            const string rootName = "世界/区:100%";
            const string childName = "门/:雪";
            GameObject firstRoot = CreateObject(rootName, _source);
            GameObject secondRoot = CreateObject(rootName, _source);
            GameObject firstChild = CreateObject(childName, _source, secondRoot.transform);
            GameObject secondChild = CreateObject(childName, _source, secondRoot.transform);
            string rootPath = PathOf(secondRoot);
            string childPath = PathOf(secondChild);
            Assert.That(rootPath, Is.Not.EqualTo(PathOf(firstRoot)));
            Assert.That(childPath, Is.Not.EqualTo(PathOf(firstChild)));
            Assert.That(rootPath, Does.Contain("%2F").And.Contain("%3A").And.Contain("%25"));
            Assert.That(rootPath.Split('/').Length, Is.EqualTo(1));
            Assert.That(childPath.Split('/').Length, Is.EqualTo(2));

            GameObject actor = CreateObject(rootName, _source);
            actor.AddComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            actor.transform.SetSiblingIndex(0);
            GameObject bomb = CreateObject(rootName, _source);
            bomb.AddComponent<SphereCollider>();
            bomb.AddComponent<Rigidbody>();
            bomb.AddComponent(RuntimeType("BombEntity"));
            bomb.transform.SetSiblingIndex(0);
            GameObject excludedChild = CreateObject(childName, _source, secondRoot.transform);
            excludedChild.AddComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            excludedChild.transform.SetSiblingIndex(0);
            Assert.That(PathOf(secondRoot), Is.EqualTo(rootPath));
            Assert.That(PathOf(secondChild), Is.EqualTo(childPath));
            Assert.That(PathOf(actor), Is.Empty);
            Assert.That(PathOf(bomb), Is.Empty);
            Assert.That(PathOf(excludedChild), Is.Empty);
        }

        [Test]
        public void CloneWorld_RestoresRecordedIdsAfterRootAndChildIndicesChange()
        {
            const string rootName = "World/Root:0";
            GameObject firstRoot = CreateObject(rootName, _source);
            GameObject secondRoot = CreateObject(rootName, _source);
            GameObject firstChild = CreateObject("Door/:0", _source, secondRoot.transform);
            GameObject secondChild = CreateObject("Door/:0", _source, secondRoot.transform);
            int recordedIndex = secondRoot.transform.GetSiblingIndex();
            string rootId = "world/" + recordedIndex;
            object bootstrap = Activator.CreateInstance(RuntimeType("MatchReplayBootstrap"));
            AddWorldState(bootstrap, firstRoot, "world/" + firstRoot.transform.GetSiblingIndex());
            AddWorldState(bootstrap, secondRoot, rootId);
            AddWorldState(bootstrap, firstChild, rootId + "/0");
            AddWorldState(bootstrap, secondChild, rootId + "/1");

            GameObject actor = CreateObject(rootName, _source);
            actor.AddComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            actor.transform.SetSiblingIndex(0);
            GameObject excludedChild = CreateObject("Door/:0", _source, secondRoot.transform);
            excludedChild.AddComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            excludedChild.transform.SetSiblingIndex(0);
            CreateObject("UnrecordedRoot", _source);
            CreateObject("UnrecordedChild", _source, secondRoot.transform);
            Assert.That(secondRoot.transform.GetSiblingIndex(), Is.Not.EqualTo(recordedIndex));

            GameObject staging = CreateObject("ReplayStaging", _replay);
            staging.SetActive(false);
            Type runnerType = RuntimeType("MatchInputReplayRunner");
            object runner = Activator.CreateInstance(runnerType);
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            runnerType.GetField("_sourceScene", fields).SetValue(runner, _source);
            runnerType.GetField("_scene", fields).SetValue(runner, _replay);
            runnerType.GetField("_simulation", fields).SetValue(runner, _context);
            runnerType.GetField("_stagingRoot", fields).SetValue(runner, staging);
            runnerType.GetMethod("CloneWorld", fields).Invoke(runner, new[] { bootstrap });

            GameObject clone = Resolve(rootId);
            GameObject childClone = Resolve(rootId + "/1");
            Assert.That(clone, Is.Not.Null.And.Not.SameAs(secondRoot));
            Assert.That(childClone, Is.Not.Null.And.Not.SameAs(secondChild));
            Assert.That(clone.scene, Is.EqualTo(_replay));
            Assert.That(childClone.transform.parent, Is.SameAs(clone.transform));
            Assert.That(childClone.transform.GetSiblingIndex(), Is.EqualTo(1));
            Assert.That(clone.transform.childCount, Is.EqualTo(2));
            Assert.That(_replay.GetRootGameObjects().Length, Is.EqualTo(3));
        }

        [Test]
        public void CaptureWorld_ExcludesTransientImpactVisualsAndTheirChildren()
        {
            GameObject root = CreateObject("Props", _source);
            GameObject wall = CreateObject("Wall", _source, root.transform);
            foreach (string type in new[] { "BulletImpactVisual", "BloodMistVisual" })
            {
                GameObject visual = CreateObject(type, _source, wall.transform);
                visual.AddComponent(RuntimeType(type));
                CreateObject("VisualChild", _source, visual.transform);
                Assert.That(PathOf(visual), Is.Empty);
            }
            object recorder = Activator.CreateInstance(RuntimeType("MatchReplayRecorder"), new object[] { null });
            recorder.GetType().GetField("_simulation", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(recorder, _context);
            object bootstrap = Activator.CreateInstance(RuntimeType("MatchReplayBootstrap"));
            recorder.GetType().GetMethod("CaptureWorld", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(recorder, new object[] { root.transform, bootstrap });
            IList states = (IList)bootstrap.GetType().GetField("WorldObjects").GetValue(bootstrap);
            Assert.That(states.Count, Is.EqualTo(2));
            Assert.That(states[0].GetType().GetField("SourcePath").GetValue(states[0]), Is.EqualTo(PathOf(root)));
            Assert.That(states[1].GetType().GetField("SourcePath").GetValue(states[1]), Is.EqualTo(PathOf(wall)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CloneWorld_OldDuplicateTransientPathsDoNotBlockMapRecovery(bool sourceContainsImpact)
        {
            GameObject root = CreateObject("Props", _source);
            GameObject wall = CreateObject("Wall", _source, root.transform);
            object bootstrap = Activator.CreateInstance(RuntimeType("MatchReplayBootstrap"));
            AddWorldState(bootstrap, root, "world/0");
            AddWorldState(bootstrap, wall, "world/0/0");
            string oldImpactPath = PathOf(wall) + "/BulletImpactDecal%28Clone%29:0";
            if (sourceContainsImpact)
            {
                GameObject impact = CreateObject("BulletImpactDecal(Clone)", _source, wall.transform);
                impact.AddComponent(RuntimeType("BulletImpactVisual"));
            }
            IList states = (IList)bootstrap.GetType().GetField("WorldObjects").GetValue(bootstrap);
            foreach (string id in new[] { "world/0/0/1", "world/0/0/2" })
            {
                object state = Activator.CreateInstance(RuntimeType("MatchReplayWorldBootstrap"));
                state.GetType().GetField("ObjectId").SetValue(state, id);
                state.GetType().GetField("SourcePath").SetValue(state, oldImpactPath);
                states.Add(state);
            }
            InvokeCloneWorld(bootstrap);
            Assert.That(Resolve("world/0"), Is.Not.Null);
            Assert.That(Resolve("world/0/0"), Is.Not.Null);
            Assert.That(Resolve("world/0/0").transform.childCount, Is.Zero);
        }

        [Test]
        public void CloneWorld_StillRejectsAmbiguousPersistentMapPaths()
        {
            GameObject root = CreateObject("Props", _source);
            object bootstrap = Activator.CreateInstance(RuntimeType("MatchReplayBootstrap"));
            AddWorldState(bootstrap, root, "world/0");
            AddWorldState(bootstrap, root, "world/1");
            TargetInvocationException exception = Assert.Throws<TargetInvocationException>(() => InvokeCloneWorld(bootstrap));
            Assert.That(exception.InnerException, Is.TypeOf<InvalidOperationException>());
            Assert.That(exception.InnerException.Message, Does.Contain(PathOf(root)));
        }

        private void InvokeCloneWorld(object bootstrap)
        {
            GameObject staging = CreateObject("ReplayStaging", _replay);
            staging.SetActive(false);
            Type runnerType = RuntimeType("MatchInputReplayRunner");
            object runner = Activator.CreateInstance(runnerType);
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            runnerType.GetField("_sourceScene", fields).SetValue(runner, _source);
            runnerType.GetField("_scene", fields).SetValue(runner, _replay);
            runnerType.GetField("_simulation", fields).SetValue(runner, _context);
            runnerType.GetField("_stagingRoot", fields).SetValue(runner, staging);
            runnerType.GetMethod("CloneWorld", fields).Invoke(runner, new[] { bootstrap });
        }

        private static GameObject CreateObject(string name, Scene scene, Transform parent = null)
        {
            GameObject instance = new GameObject(name);
            SceneManager.MoveGameObjectToScene(instance, scene);
            if (parent)
            {
                instance.transform.SetParent(parent, false);
            }
            return instance;
        }

        private static string PathOf(GameObject instance)
        {
            return (string)RuntimeType("MatchReplayWorldPath").GetMethod("Create")
                .Invoke(null, new object[] { instance.transform });
        }

        private static void AddWorldState(object bootstrap, GameObject instance, string objectId)
        {
            object state = Activator.CreateInstance(RuntimeType("MatchReplayWorldBootstrap"));
            state.GetType().GetField("ObjectId").SetValue(state, objectId);
            state.GetType().GetField("SourcePath").SetValue(state, PathOf(instance));
            ((IList)bootstrap.GetType().GetField("WorldObjects").GetValue(bootstrap)).Add(state);
        }

        private void Register(string id, GameObject instance)
        {
            _context.GetType().GetMethod("RegisterObject").Invoke(_context, new object[] { id, instance });
        }

        private GameObject Resolve(string id)
        {
            return (GameObject)_context.GetType().GetMethod("ResolveObject")
                .Invoke(_context, new object[] { id });
        }

        private static Type RuntimeType(string name)
        {
            return Type.GetType(name + ", Assembly-CSharp", true);
        }
    }
}
