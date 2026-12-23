#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed partial class LobbyLoadoutWeaponDisplayPlayModeTests
    {
        private const BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private readonly List<Task> _pending = new List<Task>();
        private Scene _scene;
        private GameObject _root;
        private Component _display;
        private Component _room;
        private Transform _primaryPoint;
        private Transform _sidearmPoint;
        private object _manager;
        private object _profile;
        private object _previousProfile;
        private object _previousStorage;
        private string _previousAccountId;
        private string _accountId;
        private string _directory;
        private Task _previousInitialization;
        private TaskCompletionSource<bool> _initializationGate;

        [SetUp]
        public void SetUp()
        {
            _pending.Clear();
            Type accounts = RuntimeType("AccountDataService");
            _previousAccountId = (string)accounts.GetProperty("ActiveAccountId").GetValue(null);
            _previousStorage = accounts.GetField("_storage", StaticMembers).GetValue(null);
            _previousProfile = RuntimeType("PlayerLoadoutProfileService").GetField("_instance", StaticMembers).GetValue(null);
            _directory = Path.Combine(Path.GetTempPath(), "GunDemoLobbyWeaponDisplay", Guid.NewGuid().ToString("N"));
            accounts.GetField("_storage", StaticMembers).SetValue(null,
                Activator.CreateInstance(RuntimeType("LocalAccountDataStorage"), _directory));
            _accountId = "lobby.weapon.display." + Guid.NewGuid().ToString("N");
            accounts.GetMethod("SetActiveAccountId").Invoke(null, new object[] { _accountId });
            _profile = RuntimeType("PlayerLoadoutProfileService").GetProperty("Instance").GetValue(null);
            _manager = RuntimeType("ResourceMgr").GetProperty("instance",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy).GetValue(null);
            _scene = SceneManager.CreateScene("LobbyWeaponDisplay_" + Guid.NewGuid().ToString("N"));
            _root = new GameObject("大厅团竞武器展示测试");
            _root.SetActive(false);
            SceneManager.MoveGameObjectToScene(_root, _scene);
            _primaryPoint = new GameObject("主武器挂点").transform;
            _primaryPoint.SetParent(_root.transform, false);
            _primaryPoint.SetLocalPositionAndRotation(new Vector3(3f, 2f, 1f), Quaternion.Euler(17f, 39f, 11f));
            _sidearmPoint = new GameObject("副武器挂点").transform;
            _sidearmPoint.SetParent(_root.transform, false);
            _sidearmPoint.SetLocalPositionAndRotation(new Vector3(-2f, 1f, 4f), Quaternion.Euler(23f, 71f, -9f));
            _room = _root.AddComponent(RuntimeType("RoomSessionCtrl"));
            _display = _root.AddComponent(RuntimeType("LobbyLoadoutWeaponDisplay"));
            SetField(_display, "_primaryWeaponPoint", _primaryPoint);
            SetField(_display, "_sidearmWeaponPoint", _sidearmPoint);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ReleaseInitialization();
            if (_root) UnityEngine.Object.DestroyImmediate(_root);
            float deadline = Time.realtimeSinceStartup + 30f;
            while (_pending.Exists(task => !task.IsCompleted) && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            _pending.Clear();
            if (_scene.IsValid() && _scene.isLoaded)
            {
                yield return SceneManager.UnloadSceneAsync(_scene);
            }
            Type accounts = RuntimeType("AccountDataService");
            accounts.GetField("_storage", StaticMembers).SetValue(null, _previousStorage);
            accounts.GetMethod("SetActiveAccountId").Invoke(null, new object[] { _previousAccountId });
            RuntimeType("PlayerLoadoutProfileService").GetField("_instance", StaticMembers).SetValue(null, _previousProfile);
            ((IDictionary)accounts.GetField("Accounts", StaticMembers).GetValue(null)).Remove(_accountId);
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
            _initializationGate = null;
            _previousInitialization = null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator LocalHostTracksActiveTeamLoadoutAndKeepsAuthoredMounts()
        {
            ApplyRoomSnapshot(_accountId, _accountId,
                Participant(_accountId, true, Call(_profile, "CreateSnapshot")));
            Vector3 primaryPosition = _primaryPoint.localPosition;
            Quaternion primaryRotation = _primaryPoint.localRotation;
            Vector3 sidearmPosition = _sidearmPoint.localPosition;
            Quaternion sidearmRotation = _sidearmPoint.localRotation;
            _root.SetActive(true);
            yield return WaitForDisplay();
            GameObject firstPrimary = Property<GameObject>(_display, "PrimaryWeapon");
            GameObject firstSidearm = Property<GameObject>(_display, "SidearmWeapon");
            AssertWeapon(firstPrimary, _primaryPoint, "ak", "AK", Quaternion.Euler(-90f, 90f, -90f));
            AssertWeapon(firstSidearm, _sidearmPoint, "m1911", "M1911", Quaternion.identity);

            Assert.That(Call(_profile, "SetRegularPlan", 2, "weapon.viper-357.data", "weapon.svd.data", false), Is.True);
            Assert.That(Call(_profile, "SetActiveRegularPlan", 2, false), Is.True);
            yield return WaitForDisplay();
            Assert.That(firstPrimary == null, Is.True, "更换启用方案后应释放旧主武器。");
            Assert.That(firstSidearm == null, Is.True, "更换启用方案后应释放旧副武器。");
            AssertWeapon(Property<GameObject>(_display, "PrimaryWeapon"), _primaryPoint,
                "svd", "SVD", Quaternion.Euler(-90f, 90f, -90f));
            AssertWeapon(Property<GameObject>(_display, "SidearmWeapon"), _sidearmPoint,
                "viper-357", "Viper-357", Quaternion.identity);
            Assert.That(_primaryPoint.localPosition, Is.EqualTo(primaryPosition));
            Assert.That(Quaternion.Angle(_primaryPoint.localRotation, primaryRotation), Is.LessThan(0.01f));
            Assert.That(_sidearmPoint.localPosition, Is.EqualTo(sidearmPosition));
            Assert.That(Quaternion.Angle(_sidearmPoint.localRotation, sidearmRotation), Is.LessThan(0.01f));

            _primaryPoint.SetPositionAndRotation(new Vector3(13f, 7f, -4f), Quaternion.Euler(44f, 123f, 8f));
            _sidearmPoint.SetPositionAndRotation(new Vector3(-8f, 3f, 5f), Quaternion.Euler(-22f, 82f, 19f));
            yield return null;
            GameObject primary = Property<GameObject>(_display, "PrimaryWeapon");
            GameObject sidearm = Property<GameObject>(_display, "SidearmWeapon");
            Assert.That(Vector3.Distance(primary.transform.position, _primaryPoint.position), Is.LessThan(0.0001f));
            Assert.That(Vector3.Distance(sidearm.transform.position, _sidearmPoint.position), Is.LessThan(0.0001f));
            Assert.That(Quaternion.Angle(primary.transform.rotation,
                _primaryPoint.rotation * Quaternion.Euler(-90f, 90f, -90f)), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(sidearm.transform.rotation, _sidearmPoint.rotation), Is.LessThan(0.01f));
        }

        [UnityTest]
        public IEnumerator RemoteHostUsesItsSnapshotHidesKar98kAmmoAndReleasesPendingLoads()
        {
            yield return WaitForTask((Task)Call(_manager, "InitializeAsync"), "资源初始化");
            Dictionary<string, int> baseline = WeaponReferences();
            string remoteId = "remote.lobby.host";
            ApplyRoomSnapshot(remoteId, _accountId,
                Participant(_accountId, true, Call(_profile, "CreateSnapshot")),
                Participant(remoteId, false, Snapshot("weapon.m1911.data", "weapon.kar98k.data")));
            _root.SetActive(true);
            yield return WaitForDisplay();
            GameObject kar98k = Property<GameObject>(_display, "PrimaryWeapon");
            AssertWeapon(kar98k, _primaryPoint, "kar98k", "Kar98k", Quaternion.identity);
            int cartridges = 0;
            foreach (Transform child in kar98k.GetComponentsInChildren<Transform>(true))
            {
                if (!child.name.StartsWith("Cartridge", StringComparison.OrdinalIgnoreCase)) continue;
                cartridges++;
                Assert.That(child.gameObject.activeInHierarchy, Is.False, child.name);
                Assert.That(child.localScale, Is.EqualTo(Vector3.zero), child.name);
            }
            Assert.That(cartridges, Is.GreaterThan(0), "必须实际覆盖 98k 的弹药节点。");
            foreach (Component visibility in kar98k.GetComponentsInChildren(RuntimeType("WeaponBoneVisibilityCtrl"), true))
            {
                foreach (string name in new[] { "_defaultHiddenBones", "_eventBones" })
                {
                    foreach (Transform bone in (IList)Field(visibility, name))
                    {
                        if (bone) Assert.That(bone.localScale, Is.EqualTo(Vector3.zero), bone.name);
                    }
                }
            }
            Assert.That(Call(_profile, "SetRegularPlan", 1, "weapon.viper-357.data", "weapon.as-val.data", false), Is.True);
            yield return null;
            yield return null;
            Assert.That(Property<GameObject>(_display, "PrimaryWeapon"), Is.SameAs(kar98k),
                "本地账户修改不能替换远端大厅主人的展示。");

            HoldInitialization();
            ApplyRoomSnapshot(remoteId, _accountId,
                Participant(_accountId, true, Call(_profile, "CreateSnapshot")),
                Participant(remoteId, false, Snapshot("weapon.viper-357.data", "weapon.pdw90.data")));
            Task pending = Property<Task>(_display, "LoadingTask");
            _pending.Add(pending);
            Assert.That(pending.IsCompleted, Is.False, "必须在真实等待资源时关闭展示。");
            ((Behaviour)_display).enabled = false;
            ReleaseInitialization();
            yield return WaitForTask(pending, "关闭后的异步加载收尾");
            yield return null;
            Assert.That(Property<GameObject>(_display, "PrimaryWeapon"), Is.Null);
            Assert.That(Property<GameObject>(_display, "SidearmWeapon"), Is.Null);
            Assert.That(_primaryPoint.childCount, Is.Zero);
            Assert.That(_sidearmPoint.childCount, Is.Zero);
            Assert.That(WeaponReferences(), Is.EquivalentTo(baseline), "关闭后所有展示资源引用应回到原值。");
            foreach (DictionaryEntry entry in (IDictionary)Field(_manager, "_instances"))
            {
                if (entry.Key is GameObject instance && instance)
                {
                    Assert.That(instance.transform.IsChildOf(_root.transform), Is.False, "不能遗留已关闭的枪械实例。");
                }
            }
        }

        private void ApplyRoomSnapshot(string hostId, string localId, params object[] participants)
        {
            Array entries = Array.CreateInstance(RuntimeType("RoomParticipantState"), participants.Length);
            for (int i = 0; i < participants.Length; i++) entries.SetValue(participants[i], i);
            Call(_room, "ApplyExternalSnapshot", entries, hostId, localId);
        }

        private static object Participant(string id, bool local, object snapshot)
        {
            return Activator.CreateInstance(RuntimeType("RoomParticipantState"),
                new object[] { id, id, local, null, string.Empty, snapshot });
        }

        private static object Snapshot(string sidearm, string primary)
        {
            return Activator.CreateInstance(RuntimeType("PlayerLoadoutSnapshot"),
                new object[] { null, null, null, null, sidearm, primary });
        }

        private static void AssertWeapon(GameObject weapon, Transform point, string id,
            string prefabName, Quaternion rotation)
        {
            Assert.That(weapon, Is.Not.Null, id);
            Assert.That(weapon.transform.parent, Is.SameAs(point), id);
            Assert.That(weapon.transform.localPosition, Is.EqualTo(Vector3.zero), id);
            Assert.That(Quaternion.Angle(weapon.transform.localRotation, rotation), Is.LessThan(0.01f), id);
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Weapons/" + prefabName + ".prefab");
            Assert.That(source, Is.Not.Null);
            Assert.That(weapon.transform.localScale, Is.EqualTo(source.transform.localScale), "展示不能改变枪械模型比例。");
            Assert.That(weapon.GetComponentsInChildren<Renderer>().Length, Is.GreaterThan(0), id);
            foreach (MonoBehaviour script in weapon.GetComponentsInChildren<MonoBehaviour>(true))
            {
                string type = script.GetType().Name;
                if (type == "AccessoryDisplayCtrl" || type == "AccessoryVisualCtrl" || type == "TubePathRenderer")
                {
                    Assert.That(script.enabled, Is.True, type);
                }
                else
                {
                    Assert.That(script.enabled, Is.False, type);
                }
            }
            foreach (Collider collider in weapon.GetComponentsInChildren<Collider>(true))
            {
                Assert.That(collider.enabled, Is.False, collider.name);
            }
            foreach (Rigidbody body in weapon.GetComponentsInChildren<Rigidbody>(true))
            {
                Assert.That(body.isKinematic, Is.True, body.name);
                Assert.That(body.useGravity, Is.False, body.name);
                Assert.That(body.detectCollisions, Is.False, body.name);
            }
            foreach (Animator animator in weapon.GetComponentsInChildren<Animator>(true))
            {
                Assert.That(animator.enabled, Is.False, animator.name);
            }
            foreach (AudioSource audio in weapon.GetComponentsInChildren<AudioSource>(true))
            {
                Assert.That(audio.enabled, Is.False, audio.name);
                Assert.That(audio.isPlaying, Is.False, audio.name);
            }
            foreach (ParticleSystem particles in weapon.GetComponentsInChildren<ParticleSystem>(true))
            {
                Assert.That(particles.isPlaying, Is.False, particles.name);
            }
        }

        private IEnumerator WaitForDisplay()
        {
            yield return WaitForTask(Property<Task>(_display, "LoadingTask"), "大厅武器展示加载");
            yield return null;
        }

        private IEnumerator WaitForTask(Task task, string context)
        {
            Assert.That(task, Is.Not.Null, context);
            _pending.Add(task);
            float deadline = Time.realtimeSinceStartup + 30f;
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(task.IsCompletedSuccessfully, Is.True, context + "：" + task.Exception);
        }

        private Dictionary<string, int> WeaponReferences()
        {
            Dictionary<string, int> result = new Dictionary<string, int>();
            foreach (DictionaryEntry entry in (IDictionary)Field(_manager, "_resources"))
            {
                string resourceId = Property<string>(entry.Key, "ResourceId");
                if (!resourceId.StartsWith("weapon.", StringComparison.Ordinal) &&
                    !resourceId.StartsWith("character.accessory.", StringComparison.Ordinal)) continue;
                string key = resourceId + "|" + Property<Type>(entry.Key, "ResourceType").FullName;
                result.Add(key, (int)Field(entry.Value, "ReferenceCount"));
            }
            return result;
        }

        private void HoldInitialization()
        {
            FieldInfo field = _manager.GetType().GetField("_initializationTask", InstanceMembers);
            _previousInitialization = (Task)field.GetValue(_manager);
            _initializationGate = new TaskCompletionSource<bool>();
            field.SetValue(_manager, _initializationGate.Task);
        }

        private void ReleaseInitialization()
        {
            if (_initializationGate == null) return;
            _manager.GetType().GetField("_initializationTask", InstanceMembers).SetValue(_manager, _previousInitialization);
            TaskCompletionSource<bool> gate = _initializationGate;
            _initializationGate = null;
            gate.TrySetResult(true);
        }

        private static object Call(object owner, string name, params object[] arguments)
        {
            return owner.GetType().GetMethod(name).Invoke(owner, arguments);
        }

        private static object Field(object owner, string name)
        {
            return owner.GetType().GetField(name, InstanceMembers).GetValue(owner);
        }

        private static void SetField(object owner, string name, object value)
        {
            owner.GetType().GetField(name, InstanceMembers).SetValue(owner, value);
        }

        private static T Property<T>(object owner, string name)
        {
            return (T)owner.GetType().GetProperty(name).GetValue(owner);
        }

        private static Type RuntimeType(string name)
        {
            return Type.GetType(name + ", Assembly-CSharp", true);
        }
    }
}
#endif
