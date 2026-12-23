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
    public sealed class AccountAccessoryPlayModeTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;
        private const string MedallionId = "character.accessory.medallion.data";
        private const string HeadphoneId = "character.accessory.headphone.data";
        private readonly List<string> _accountIds = new List<string>();
        private readonly List<Task> _pending = new List<Task>();
        private Scene _scene;
        private GameObject _root;
        private GameObject _actor;
        private Component _model;
        private Component _controller;
        private Component _weapons;
        private object _manager;
        private object _account;
        private object _previousStorage;
        private string _previousAccountId;
        private string _directory;
        private FieldInfo _storageField;
        private Task _previousInitialization;
        private TaskCompletionSource<bool> _initializationGate;
        private ScriptableObject _testMountSettings;
        private string _testMountResourceId;
        private object _testMountKey;
        private object _testMountRecord;
        private object _previousMountRecord;

        [SetUp]
        public void SetUp()
        {
            Type service = RuntimeType("AccountDataService");
            _previousAccountId = (string)service.GetProperty("ActiveAccountId").GetValue(null);
            _storageField = service.GetField("_storage", StaticPrivate);
            _previousStorage = _storageField.GetValue(null);
            _directory = Path.Combine(Path.GetTempPath(), "GunDemoAccountAccessoryPlayMode", Guid.NewGuid().ToString("N"));
            _storageField.SetValue(null, Activator.CreateInstance(RuntimeType("LocalAccountDataStorage"), _directory));
            _account = CreateAccount();
            SetActiveAccount(Property<string>(_account, "AccountId"));
            _scene = SceneManager.CreateScene("AccountAccessory_" + Guid.NewGuid().ToString("N"));
            _root = new GameObject("账户挂件表现测试");
            _root.SetActive(false);
            SceneManager.MoveGameObjectToScene(_root, _scene);
            _manager = RuntimeType("ResourceMgr").GetProperty("instance",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy).GetValue(null);
            CreateTestMountSettings();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ReleaseInitializationGate();
            if (_root)
            {
                UnityEngine.Object.DestroyImmediate(_root);
            }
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
            if (_storageField != null)
            {
                _storageField.SetValue(null, _previousStorage);
            }
            if (!string.IsNullOrEmpty(_previousAccountId))
            {
                SetActiveAccount(_previousAccountId);
            }
            IDictionary accounts = (IDictionary)RuntimeType("AccountDataService").GetField("Accounts", StaticPrivate).GetValue(null);
            foreach (string accountId in _accountIds)
            {
                accounts.Remove(accountId);
            }
            _accountIds.Clear();
            if (!string.IsNullOrEmpty(_directory) && Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
            if (_testMountRecord != null)
            {
                int remainingReferences = (int)Field(_testMountRecord, "ReferenceCount");
                ((IDictionary)Field(_manager, "_resources")).Remove(_testMountKey);
                if (_previousMountRecord != null)
                {
                    ((IDictionary)Field(_manager, "_resources")).Add(_testMountKey, _previousMountRecord);
                    _previousMountRecord = null;
                }
                UnityEngine.Object.DestroyImmediate(_testMountSettings);
                _testMountSettings = null;
                _testMountRecord = null;
                _testMountKey = null;
                _testMountResourceId = null;
                Assert.That(remainingReferences, Is.EqualTo(1), "挂件清理后只能保留测试固定的配置引用。");
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator WeaponBindingsFollowModelAndWeaponChangesAndRefreshWithoutRestart()
        {
            int baseline = AccessoryReferenceCount();
            SetBindings(_account, CreateBinding("weapon", HeadphoneId));
            CreateActor("LocalPlayer", true, true);
            yield return LoadWeapon("weapon.ak.data");
            yield return WaitForSettled();
            Assert.That(Property<string>(_controller, "AccountId"), Is.EqualTo(Property<string>(_account, "AccountId")));
            AssertEquipment(HeadphoneId);
            AssertBindingsMatchCurrentModels();
            GameObject firstGun = Property<GameObject>(_weapons, "FirstPersonWeapon");
            Task<bool> switchModel = (Task<bool>)Call(_model, "SwitchModelAsync", "character.belle");
            yield return WaitForTask(switchModel, "切换角色后保持武器挂件");
            Assert.That(switchModel.Result, Is.True);
            yield return WaitForSettled();
            AssertEquipment(HeadphoneId);
            yield return LoadWeapon("weapon.pdw90.data");
            yield return WaitForSettled();
            Assert.That(Property<GameObject>(_weapons, "FirstPersonWeapon"), Is.Not.SameAs(firstGun));
            AssertEquipment(HeadphoneId);
            AssertBindingsMatchCurrentModels();
            SetBindings(_account, CreateBinding("weapon", MedallionId));
            yield return WaitForSettled();
            AssertEquipment(MedallionId);
            Component first = (Component)Field(FindEquipment("weapon"), "Primary");
            Component third = (Component)Field(FindEquipment("weapon"), "Secondary");
            Renderer source = (Renderer)Field(Field(first, "_binding"), "_visibilitySource");
            source.forceRenderingOff = true;
            yield return null;
            yield return null;
            AssertVisible(first, false);
            AssertVisible(third, true);
            source.forceRenderingOff = false;
            yield return null;
            yield return null;
            AssertVisible(first, true);
            SetBindings(_account);
            yield return WaitForSettled();
            AssertNoAccessories();
            Assert.That(AccessoryReferenceCount(), Is.EqualTo(baseline));
        }

        [UnityTest]
        public IEnumerator CameraHidesOnlyTheThirdPersonBodyAndWeaponAcrossViewAndModelChanges()
        {
            SetBindings(_account, CreateBinding("weapon", MedallionId));
            CreateActor("LocalPlayer", true, true);
            yield return LoadWeapon("weapon.ak.data");
            yield return WaitForSettled();
            Component camera = _actor.GetComponentInChildren(RuntimeType("FirstPersonCameraCtrl"), true);
            Assert.That(camera, Is.Not.Null);
            ((Behaviour)camera).enabled = true;
            yield return WaitForSettled();
            AssertCameraVisibility(false);

            Call(camera, "SetThirdPerson", true);
            yield return WaitForSettled();
            AssertCameraVisibility(true);
            Call(camera, "SetThirdPerson", false);
            yield return WaitForSettled();
            AssertCameraVisibility(false);

            yield return LoadWeapon("weapon.pdw90.data");
            yield return WaitForSettled();
            AssertCameraVisibility(false);
            Task<bool> switchModel = (Task<bool>)Call(_model, "SwitchModelAsync", "character.belle");
            yield return WaitForTask(switchModel, "第一人称切换角色");
            Assert.That(switchModel.Result, Is.True);
            yield return WaitForSettled();
            AssertCameraVisibility(false);
            Call(camera, "SetThirdPerson", true);
            yield return WaitForSettled();
            AssertCameraVisibility(true);

            Call(camera, "SetThirdPersonAllowed", false);
            Assert.That(Property<bool>(camera, "IsThirdPerson"), Is.False,
                "场次关闭第三人称后应立即切回第一人称");
            Call(camera, "SetThirdPerson", true);
            yield return WaitForSettled();
            Assert.That(Property<bool>(camera, "IsThirdPerson"), Is.False,
                "场次关闭第三人称时，相机切换请求不应生效");
            AssertCameraVisibility(false);

            Call(camera, "SetThirdPersonAllowed", true);
            Call(camera, "SetThirdPerson", true);
            yield return WaitForSettled();
            AssertCameraVisibility(true);
        }

        [UnityTest]
        public IEnumerator PickupsPublishWeaponViewsWithTheCurrentAccountsAccessoriesAlreadyAttached()
        {
            SetHostBindings(_account, "ak", CreateBinding("weapon", HeadphoneId));
            SetHostBindings(_account, "m1911", CreateBinding("weapon", MedallionId));
            CreateActor("LocalPlayer", true, true);
            yield return null;
            Component interaction = _actor.GetComponent(RuntimeType("PlayerWeaponWorldInteractionCtrl"));
            string[] weapons = { "ak", "m1911", "ak" };
            string[] definitions = { HeadphoneId, MedallionId, HeadphoneId };
            for (int i = 0; i < weapons.Length; i++)
            {
                Task<bool> pickup = (Task<bool>)Call(interaction, "TryAcquireWeaponAsync", "weapon." + weapons[i] + ".data", -1, -1);
                yield return WaitForTask(pickup, "拾取" + weapons[i]);
                Assert.That(pickup.Result, Is.True);
                Task prepared = Property<Task>(_weapons, "ViewPreparationTask");
                while (!prepared.IsCompleted)
                {
                    GameObject first = Property<GameObject>(_weapons, "FirstPersonWeapon");
                    GameObject third = Property<GameObject>(_weapons, "ThirdPersonWeapon");
                    if ((first && first.activeInHierarchy) || (third && third.activeInHierarchy))
                    {
                        AssertPublishedWeaponAccessories(definitions[i]);
                    }
                    yield return null;
                }
                yield return WaitForTask(prepared, "出枪前装配");
                AssertPublishedWeaponAccessories(definitions[i]);
                Assert.That(Property<GameObject>(_weapons, "FirstPersonWeapon").activeInHierarchy, Is.True);
                Assert.That(Property<GameObject>(_weapons, "ThirdPersonWeapon").activeInHierarchy, Is.True);
            }
            SetAuthority(_actor.GetComponent(RuntimeType("PlayerControlAuthorityCtrl")), "AI");
            yield return WaitForSettled();
            AssertNoAccessories();
        }

        [UnityTest]
        public IEnumerator DifferentWeaponsUseTheirOwnMountPoseForBothViews()
        {
            object slot = AddTestSlot("独立武器挂点", Vector3.zero);
            string slotId = Property<string>(slot, "Id");
            string[] hosts = { "ak", "m1911" };
            for (int index = 0; index < hosts.Length; index++)
            {
                object point = Call(Property<object>(slot, "Point"), "Clone");
                Call(point, "SetPose", Vector3.one * (index == 0 ? 0.03f : -0.04f), Vector3.up * index * 17f);
                Assert.That(Call(_testMountSettings, "SaveHostPoint", hosts[index], slotId, point), Is.True);
            }
            object equipment = CreateBinding("weapon", HeadphoneId);
            SetField(equipment, "MountId", slotId);
            SetBindings(_account, equipment);
            string savedAccount = JsonUtility.ToJson(Property<object>(_account, "Accessories"));
            CreateActor("LocalPlayer", true, true);
            for (int pass = 0; pass < 3; pass++)
            {
                string hostId = hosts[pass % hosts.Length];
                yield return LoadWeapon("weapon." + hostId + ".data");
                yield return WaitForSettled();
                object savedSlot = Call(_testMountSettings, "FindHostSlot", hostId, slotId);
                foreach (string view in new[] { "Primary", "Secondary" })
                {
                    Component display = (Component)Field(FindEquipment("weapon"), view);
                    Assert.That(Field(display, "_hostId"), Is.EqualTo(hostId));
                    AssertSharedMount(display, savedSlot);
                }
                Assert.That(JsonUtility.ToJson(Property<object>(_account, "Accessories")), Is.EqualTo(savedAccount));
            }
        }

        [UnityTest]
        public IEnumerator HostEquipmentFollowsWeaponsAndExplicitEmptyOverridesStayEmpty()
        {
            SetHostBindings(_account, "ak", CreateBinding("weapon", HeadphoneId));
            SetHostBindings(_account, "pdw90", CreateBinding("weapon", MedallionId));
            CreateActor("LocalPlayer", true, true);
            yield return LoadWeapon("weapon.ak.data");
            yield return WaitForSettled();
            AssertEquipment(HeadphoneId);
            yield return LoadWeapon("weapon.pdw90.data");
            yield return WaitForSettled();
            AssertEquipment(MedallionId);
            SetBindings(_account, CreateBinding("legacy", HeadphoneId));
            SetHostBindings(_account, "pdw90");
            yield return WaitForSettled();
            Assert.That(((IList)Field(_controller, "_visuals")), Is.Empty);
            Component authority = _actor.GetComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            SetAuthority(authority, "AI");
            yield return WaitForSettled();
            AssertNoAccessories();
            SetAuthority(authority, "LocalPlayer");
            yield return WaitForSettled();
            Assert.That(((IList)Field(_controller, "_visuals")), Is.Empty);
            yield return LoadWeapon("weapon.ak.data");
            yield return WaitForSettled();
            AssertEquipment(HeadphoneId);
            Assert.That(Call(_account, "ClearAccessories"), Is.True);
            yield return WaitForSettled();
            AssertNoAccessories();
        }

        [UnityTest]
        public IEnumerator AIHasNoCharmsAndPossessionUsesOnlyTheControllingAccount()
        {
            SetBindings(_account, CreateBinding("weapon", MedallionId));
            object secondAccount = CreateAccount();
            SetHostBindings(secondAccount, "ak", CreateBinding("weapon", HeadphoneId));
            CreateActor("AI", true);
            yield return LoadWeapon("weapon.ak.data");
            yield return WaitForSettled();
            AssertNoAccessories();
            int baseline = AccessoryReferenceCount();
            Component authority = _actor.GetComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            SetAuthority(authority, "LocalPlayer");
            yield return WaitForSettled();
            AssertEquipment(MedallionId);
            SetActiveAccount(Property<string>(secondAccount, "AccountId"));
            yield return WaitForSettled();
            Assert.That(Property<string>(_controller, "AccountId"), Is.EqualTo(Property<string>(secondAccount, "AccountId")));
            AssertEquipment(HeadphoneId);
            SetAuthority(authority, "AI");
            yield return WaitForSettled();
            Assert.That(Property<string>(_controller, "AccountId"), Is.Empty);
            AssertNoAccessories();
            Assert.That(AccessoryReferenceCount(), Is.EqualTo(baseline));
            Assert.That(((IList)Field(Property<object>(_account, "Accessories"), "Bindings")).Count, Is.EqualTo(1));
            Assert.That(((IList)Field(Property<object>(secondAccount, "Accessories"), "Hosts")).Count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator RemovedOrClearedAccountEquipmentCannotReappearAfterPendingLoadsFinish()
        {
            CreateActor("LocalPlayer", true);
            yield return LoadWeapon("weapon.ak.data");
            Call(_controller, "UseLocalAccount");
            yield return WaitForTask((Task)Call(_manager, "InitializeAsync"), "资源管理器初始化");
            yield return WaitForSettled();
            int baseline = AccessoryReferenceCount();

            HoldInitialization();
            SetBindings(_account, CreateBinding("weapon", MedallionId));
            yield return null;
            yield return null;
            Task removed = Property<Task>(_controller, "PreparationTask");
            _pending.Add(removed);
            Assert.That(removed.IsCompleted, Is.False, "必须实际阻塞挂件资源加载后再移除。");
            SetBindings(_account);
            yield return null;
            yield return null;
            ReleaseInitializationGate();
            yield return WaitForTask(removed, "已移除装备的旧加载收尾");
            yield return WaitForSettled();
            AssertNoAccessories();
            Assert.That(AccessoryReferenceCount(), Is.EqualTo(baseline));

            HoldInitialization();
            SetBindings(_account, CreateBinding("weapon", HeadphoneId));
            yield return null;
            yield return null;
            Task cleared = Property<Task>(_controller, "PreparationTask");
            _pending.Add(cleared);
            Assert.That(cleared.IsCompleted, Is.False);
            Call(_controller, "Clear");
            ReleaseInitializationGate();
            yield return WaitForTask(cleared, "主动清空后的旧加载收尾");
            yield return WaitForSettled();
            AssertNoAccessories();
            Assert.That(AccessoryReferenceCount(), Is.EqualTo(baseline));
        }

        [UnityTest]
        public IEnumerator MultipleMountIdsCreateIndependentCharmsOnBothWeaponViews()
        {
            object leftSlot = AddTestSlot("左侧挂点", new Vector3(0.08f, 0.02f, -0.03f));
            object rightSlot = AddTestSlot("右侧挂点", new Vector3(-0.07f, 0.04f, 0.05f));
            object left = CreateBinding("left", HeadphoneId);
            object right = CreateBinding("right", MedallionId);
            SetField(left, "MountId", Property<string>(leftSlot, "Id"));
            SetField(right, "MountId", Property<string>(rightSlot, "Id"));
            SetBindings(_account, left, right);
            CreateActor("LocalPlayer", true, true);
            yield return LoadWeapon("weapon.ak.data");
            yield return WaitForSettled();
            Assert.That(((IList)Field(_controller, "_visuals")).Count, Is.EqualTo(2));
            Assert.That(_actor.GetComponentsInChildren(RuntimeType("AccessoryVisualCtrl"), true).Length, Is.EqualTo(4));
            object[] slots = { leftSlot, rightSlot };
            string[] ids = { "left", "right" };
            for (int index = 0; index < ids.Length; index++)
            {
                foreach (string view in new[] { "Primary", "Secondary" })
                {
                    Component display = (Component)Field(FindEquipment(ids[index]), view);
                    AssertSharedMount(display, slots[index]);
                    AssertVisible(display, true);
                }
            }
        }

        [UnityTest]
        public IEnumerator RemovedOrForeignWeaponMountCannotFallBackToAnotherPoint()
        {
            object removed = AddTestSlot("将删除的点", Vector3.one * 0.05f);
            AddTestSlot("备用点", Vector3.one * -0.04f);
            object foreign = Call(_testMountSettings, "AddHostSlot", "m1911", "其他武器专属点");
            object equipment = CreateBinding("weapon", HeadphoneId);
            SetField(equipment, "MountId", Property<string>(removed, "Id"));
            CreateActor("LocalPlayer", true, true);
            yield return LoadWeapon("weapon.ak.data");
            yield return WaitForSettled();
            Component display = CreateTestDisplay("失效点显示");
            Call(display, "SetHostIdentity", "ak");
            GameObject weapon = Property<GameObject>(_weapons, "FirstPersonWeapon");
            Task<bool> initial = (Task<bool>)Call(display, "ShowEquipmentOnWeaponAsync", equipment,
                weapon.transform, Property<Transform>(_weapons, "MuzzlePoint"), null);
            yield return WaitForTask(initial, "删除前加载指定点");
            Assert.That(initial.Result, Is.True);
            AssertSharedMount(display, removed);
            Assert.That((bool)Call(_testMountSettings, "RemoveSlot", Property<string>(removed, "Id")), Is.True);
            foreach (string id in new[] { Property<string>(removed, "Id"), Property<string>(foreign, "Id") })
            {
                SetField(equipment, "MountId", id);
                LogAssert.Expect(LogType.Error, "挂件显示失败：武器挂点不存在或绳子材质缺失。");
                Task<bool> rejected = (Task<bool>)Call(display, "ShowEquipmentOnWeaponAsync", equipment,
                    weapon.transform, Property<Transform>(_weapons, "MuzzlePoint"), null);
                yield return WaitForTask(rejected, "拒绝失效挂点");
                Assert.That(rejected.Result, Is.False);
                Assert.That(Field(display, "_visualRoot"), Is.Null);
                Assert.That(Field(display, "_resources"), Is.Null);
            }
        }

        private void CreateTestMountSettings()
        {
            if (_testMountSettings)
            {
                return;
            }
            ScriptableObject source = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/SO/Accessories/SharedMountSettings.asset");
            Assert.That(source, Is.Not.Null);
            _testMountSettings = UnityEngine.Object.Instantiate(source);
            ((IList)Field(_testMountSettings, "_hosts")).Clear();
            _testMountResourceId = (string)RuntimeType("AccessoryMountSettingsSO").GetField("DefaultResourceId").GetRawConstantValue();
            Type keyType = _manager.GetType().GetNestedType("ResourceKey", BindingFlags.NonPublic);
            Type recordType = _manager.GetType().GetNestedType("ResourceRecord", BindingFlags.NonPublic);
            _testMountKey = Activator.CreateInstance(keyType, new object[] { _testMountResourceId, RuntimeType("AccessoryMountSettingsSO") });
            _testMountRecord = Activator.CreateInstance(recordType, true);
            SetField(_testMountRecord, "Task", Task.FromResult<UnityEngine.Object>(_testMountSettings));
            SetField(_testMountRecord, "ReferenceCount", 1);
            IDictionary records = (IDictionary)Field(_manager, "_resources");
            _previousMountRecord = records.Contains(_testMountKey) ? records[_testMountKey] : null;
            records[_testMountKey] = _testMountRecord;
        }

        private object AddTestSlot(string name, Vector3 position)
        {
            object slot = Call(_testMountSettings, "AddSlot", name);
            Call(Property<object>(slot, "Point"), "SetPose", position, Vector3.up * 17f);
            return slot;
        }

        private Component CreateTestDisplay(string name)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(_actor.transform, false);
            Component display = root.AddComponent(RuntimeType("AccessoryDisplayCtrl"));
            return display;
        }

        private static void AssertSharedMount(Component display, object slot)
        {
            GameObject root = (GameObject)Field(display, "_visualRoot");
            Assert.That(root, Is.Not.Null);
            Component visual = root.GetComponent(RuntimeType("AccessoryVisualCtrl"));
            object mount = Field(visual, "_mount");
            object expected = Property<object>(slot, "Point");
            Assert.That(mount, Is.Not.SameAs(expected));
            Assert.That(Property<Vector3>(mount, "Position"), Is.EqualTo(Property<Vector3>(expected, "Position")));
            Assert.That(Property<Vector3>(mount, "EulerAngles"), Is.EqualTo(Property<Vector3>(expected, "EulerAngles")));
            Assert.That(Property<Vector3>(mount, "SocketScale"), Is.EqualTo(Property<Vector3>(expected, "SocketScale")));
            Assert.That(Property<Vector3>(mount, "CordExitEulerAngles"), Is.EqualTo(Property<Vector3>(expected, "CordExitEulerAngles")));
            Call(visual, "ResetPose");
            Transform anchor = (Transform)Field(visual, "_anchor");
            Pose pose = (Pose)Call(Field(display, "_binding"), "GetPose", expected);
            Assert.That(Vector3.Distance(anchor.position, pose.position), Is.LessThan(0.0001f));
            Assert.That(Quaternion.Angle(anchor.rotation, pose.rotation), Is.LessThan(0.01f));
        }

        [UnityTest]
        public IEnumerator GloveSkinFollowsTheOwningAccountAcrossCharactersAndPossession()
        {
            const string skinId = "character.glove.bluewhite.data";
            Assert.That(Call(_account, "SetGloveSkin", skinId), Is.True);
            CreateActor("LocalPlayer", false);
            Component gloves = _actor.GetComponent(RuntimeType("PlayerGloveSkinCtrl"));
            Assert.That(gloves, Is.Not.Null);
            ((Behaviour)gloves).enabled = true;
            yield return WaitForTask(Property<Task>(gloves, "PreparationTask"), "账户手套");
            Material expected = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resource/Characters/Gloves/Materials/BlueWhite.mat");
            Material original = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resource/Animations/FirstPerson/Arms/Materials/M_Glove_Anime.mat");
            int count = Property<int>(_model, "ModelCount");
            for (int i = 0; i < count; i++)
            {
                string modelId = (string)Call(_model, "GetModelId", i);
                Task<bool> switchTask = (Task<bool>)Call(_model, "SwitchModelAsync", modelId);
                yield return WaitForTask(switchTask, modelId);
                Assert.That(switchTask.Result, Is.True);
                SkinnedMeshRenderer renderer = (SkinnedMeshRenderer)Call(_model, "GetCurrentArmsRenderer");
                Assert.That(renderer.sharedMaterial, Is.SameAs(expected), modelId);
                yield return null;
                Assert.That(original.GetTexture("_BaseMap"), Is.Null, "更换手套不能改写默认材质。");
            }
            Component authority = _actor.GetComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            SetAuthority(authority, "AI");
            yield return WaitForTask(Property<Task>(gloves, "PreparationTask"), "所有者手套");
            SkinnedMeshRenderer arms = (SkinnedMeshRenderer)Call(_model, "GetCurrentArmsRenderer");
            Assert.That(arms.sharedMaterial, Is.SameAs(expected), "控制权改变不能改变身体所属账户。");
            SetAuthority(authority, "LocalPlayer");
            yield return WaitForTask(Property<Task>(gloves, "PreparationTask"), "附身手套");
            Assert.That(arms.sharedMaterial, Is.SameAs(expected));
            ((Behaviour)gloves).enabled = false;
            Assert.That(arms.sharedMaterial, Is.SameAs(original));
            ((Behaviour)gloves).enabled = true;
            yield return WaitForTask(Property<Task>(gloves, "PreparationTask"), "重新启用手套");
            Assert.That(arms.sharedMaterial, Is.SameAs(expected));
            object otherAccount = CreateAccount();
            Call(gloves, "BindOwnerAccount", Property<string>(otherAccount, "AccountId"));
            yield return WaitForTask(Property<Task>(gloves, "PreparationTask"), "其他账户手套");
            Assert.That(arms.sharedMaterial, Is.SameAs(original), "夺舍目标使用目标账户配置。");
            Assert.That(Call(otherAccount, "SetGloveSkin", skinId), Is.True);
            yield return null;
            yield return WaitForTask(Property<Task>(gloves, "PreparationTask"), "目标账户更新手套");
            Assert.That(arms.sharedMaterial, Is.SameAs(expected));
            Call(gloves, "BindOwnerAccount", (object)null);
            SetAuthority(authority, "AI");
            SetAuthority(authority, "LocalPlayer");
            yield return WaitForTask(Property<Task>(gloves, "PreparationTask"), "AI 被附身后的手套");
            Assert.That(arms.sharedMaterial, Is.SameAs(original), "AI 被附身后不能覆盖为操控者的手套。");
            GameObject aiPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Characters/IdleAIPlayer.prefab");
            using (SerializedObject settings = new SerializedObject(aiPrefab.GetComponent(RuntimeType("PlayerGloveSkinCtrl"))))
            {
                Assert.That(settings.FindProperty("_useLocalAccount").boolValue, Is.False);
            }
            Call(gloves, "ApplySkinSnapshot", skinId);
            yield return WaitForTask(Property<Task>(gloves, "PreparationTask"), "回放手套快照");
            Assert.That(Call(_account, "SetGloveSkin", "character.glove.default.data"), Is.True);
            yield return null;
            Assert.That(arms.sharedMaterial, Is.SameAs(expected), "回放快照不能跟随当前账户变化。");
            Call(gloves, "ApplySkinSnapshot", (object)null);
            yield return WaitForTask(Property<Task>(gloves, "PreparationTask"), "旧回放默认手套");
            Assert.That(arms.sharedMaterial, Is.SameAs(original));
        }

        private void CreateActor(string authorityName, bool enableWeapons, bool automatic = false)
        {
            _root.SetActive(false);
            const string modelTypeName = "PlayerCharacterModelCtrl";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Characters/Player.prefab");
            Assert.That(prefab, Is.Not.Null);
            _actor = UnityEngine.Object.Instantiate(prefab, _root.transform);
            _actor.transform.position = new Vector3(3200f, 300f, 3200f);
            Component authority = _actor.GetComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            Assert.That(authority, Is.Not.Null);
            SetField(authority, "_initialAuthority", Enum.Parse(RuntimeType("PlayerControlAuthority"), authorityName));
            foreach (Behaviour behaviour in _actor.GetComponentsInChildren<Behaviour>(true))
            {
                if (!(behaviour is Animator) && behaviour.GetType().Name != modelTypeName)
                {
                    behaviour.enabled = false;
                }
            }
            _root.SetActive(true);
            foreach (Renderer renderer in _actor.GetComponentsInChildren<Renderer>(true))
            {
                renderer.forceRenderingOff = false;
            }
            _model = _actor.GetComponent(RuntimeType(modelTypeName));
            Assert.That(Property<bool>(_model, "IsBodyReady"), Is.True);
            SkinnedMeshRenderer skin = (SkinnedMeshRenderer)Call(_model, "GetCurrentArmsRenderer");
            skin.enabled = true;
            skin.gameObject.SetActive(true);
            _weapons = _actor.GetComponent(RuntimeType("PlayerWeaponViewCtrl"));
            if (enableWeapons)
            {
                ((Behaviour)_weapons).enabled = true;
            }
            _controller = _actor.GetComponent(RuntimeType("WeaponAccessoryCtrl"));
            if (!_controller)
            {
                _controller = _actor.AddComponent(RuntimeType("WeaponAccessoryCtrl"));
            }
            if (!automatic)
            {
                Call(_controller, "Clear");
            }
            ((Behaviour)_controller).enabled = true;
        }

        private IEnumerator LoadWeapon(string resourceId)
        {
            Component actions = _actor.GetComponent(RuntimeType("WeaponActionCtrl"));
            Task<bool> task = (Task<bool>)Call(actions, "LoadWeaponAsync", resourceId);
            yield return WaitForTask(task, resourceId);
            Assert.That(task.Result, Is.True);
            yield return WaitForTask(Property<Task>(_weapons, "ViewPreparationTask"), "双视角枪械表现");
            Assert.That(Property<GameObject>(_weapons, "FirstPersonWeapon"), Is.Not.Null);
            Assert.That(Property<GameObject>(_weapons, "ThirdPersonWeapon"), Is.Not.Null);
        }

        private IEnumerator WaitForSettled()
        {
            yield return null;
            yield return null;
            yield return WaitForTask(Property<Task>(_controller, "PreparationTask"), "账户挂件表现");
            yield return null;
            yield return null;
            yield return WaitForTask(Property<Task>(_controller, "PreparationTask"), "账户挂件最终绑定");
        }

        private void AssertEquipment(string definitionId)
        {
            IList visuals = (IList)Field(_controller, "_visuals");
            Assert.That(visuals.Count, Is.EqualTo(1));
            Assert.That(_actor.GetComponentsInChildren(RuntimeType("AccessoryVisualCtrl"), true).Length, Is.EqualTo(2));
            HashSet<GameObject> roots = new HashSet<GameObject>();
            foreach (object visual in visuals)
            {
                Assert.That(Field(Field(visual, "Equipment"), "DefinitionResourceId"), Is.EqualTo(definitionId));
                foreach (string field in new[] { "Primary", "Secondary" })
                {
                    Component display = (Component)Field(visual, field);
                    GameObject root = (GameObject)Field(display, "_visualRoot");
                    Assert.That(root, Is.Not.Null);
                    Assert.That(roots.Add(root), Is.True);
                    object definition = Field(root.GetComponent(RuntimeType("AccessoryVisualCtrl")), "_definition");
                    AssertOwnedInstance(Property<string>(definition, "PrefabResourceId"), root.transform);
                    AssertOwnedInstance(Property<string>(definition, "SocketPrefabResourceId"), root.transform);
                }
            }
        }

        private void AssertBindingsMatchCurrentModels()
        {
            object weapon = FindEquipment("weapon");
            Assert.That(Field(Field(Field(weapon, "Primary"), "_binding"), "_root"),
                Is.SameAs(Property<GameObject>(_weapons, "FirstPersonWeapon").transform));
            Assert.That(Field(Field(Field(weapon, "Secondary"), "_binding"), "_root"),
                Is.SameAs(Property<GameObject>(_weapons, "ThirdPersonWeapon").transform));
        }

        private object FindEquipment(string bindingId)
        {
            foreach (object visual in (IList)Field(_controller, "_visuals"))
            {
                if ((string)Field(Field(visual, "Equipment"), "BindingId") == bindingId)
                {
                    return visual;
                }
            }
            Assert.Fail("缺少装备槽：" + bindingId);
            return null;
        }

        private void AssertOwnedInstance(string resourceId, Transform root)
        {
            foreach (DictionaryEntry entry in (IDictionary)Field(_manager, "_instances"))
            {
                if ((string)entry.Value == resourceId && entry.Key is GameObject instance && instance && instance.transform.IsChildOf(root))
                {
                    return;
                }
            }
            Assert.Fail("挂件必须通过 ResourceMgr 加载并登记实例所有权：" + resourceId);
        }

        private void AssertNoAccessories()
        {
            Assert.That(((IList)Field(_controller, "_visuals")).Count, Is.Zero);
            Assert.That(((IList)Field(Call(_controller, "CaptureEquipment"), "Bindings")).Count, Is.Zero);
            Assert.That(_actor.GetComponentsInChildren(RuntimeType("AccessoryVisualCtrl"), true).Length, Is.Zero);
            foreach (DictionaryEntry entry in (IDictionary)Field(_manager, "_instances"))
            {
                if (((string)entry.Value).StartsWith("character.accessory.", StringComparison.Ordinal) &&
                    entry.Key is GameObject instance && instance)
                {
                    Assert.That(instance.transform.IsChildOf(_actor.transform), Is.False, "清空后不能遗留模型或底座实例。");
                }
            }
        }

        private void AssertCameraVisibility(bool thirdPerson)
        {
            Renderer[] bodyRenderers = (Renderer[])Call(_model, "GetCurrentBodyRenderers");
            Assert.That(bodyRenderers.Length, Is.GreaterThan(0));
            foreach (Renderer renderer in bodyRenderers)
            {
                Assert.That(renderer.forceRenderingOff, Is.EqualTo(!thirdPerson), renderer.name);
            }
            foreach (Renderer renderer in Property<GameObject>(_weapons, "FirstPersonWeapon").GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(renderer.forceRenderingOff, Is.EqualTo(thirdPerson), renderer.name);
            }
            foreach (Renderer renderer in Property<GameObject>(_weapons, "ThirdPersonWeapon").GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(renderer.forceRenderingOff, Is.EqualTo(!thirdPerson), renderer.name);
            }
            AssertVisible((Component)Field(FindEquipment("weapon"), "Primary"), !thirdPerson);
            AssertVisible((Component)Field(FindEquipment("weapon"), "Secondary"), thirdPerson);
        }

        private static void AssertVisible(Component display, bool expected)
        {
            GameObject root = (GameObject)Field(display, "_visualRoot");
            Component visual = root.GetComponent(RuntimeType("AccessoryVisualCtrl"));
            Transform model = (Transform)Field(visual, "_model");
            Assert.That(model.gameObject.activeInHierarchy, Is.EqualTo(expected));
            if (expected)
            {
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
                {
                    Assert.That(renderer.forceRenderingOff, Is.False, "挂件不能被身体显隐逻辑强制隐藏：" + renderer.name);
                }
            }
            Transform socket = (Transform)Field(visual, "_socket");
            if (socket)
            {
                Assert.That(socket.gameObject.activeInHierarchy, Is.EqualTo(expected));
            }
            {
                Component cord = (Component)Field(visual, "_cord");
                Assert.That(Property<MeshRenderer>(cord, "MeshRenderer").enabled, Is.EqualTo(expected));
            }
        }

        private void AssertPublishedWeaponAccessories(string definitionId)
        {
            object visual = FindEquipment("weapon");
            Assert.That(visual, Is.Not.Null);
            Assert.That(Field(Field(visual, "Equipment"), "DefinitionResourceId"), Is.EqualTo(definitionId));
            foreach (string field in new[] { "Primary", "Secondary" })
            {
                Component display = (Component)Field(visual, field);
                Assert.That(display, Is.Not.Null);
                Assert.That((GameObject)Field(display, "_visualRoot"), Is.Not.Null, "枪显示时不能还在等待加载挂件。");
                GameObject weapon = Property<GameObject>(_weapons, field == "Primary" ? "FirstPersonWeapon" : "ThirdPersonWeapon");
                Assert.That(Property<Transform>(Field(display, "_binding"), "Root"), Is.SameAs(weapon.transform));
                if (weapon.activeInHierarchy)
                {
                    object binding = Field(display, "_binding");
                    object point = Activator.CreateInstance(RuntimeType("AccessoryMountPoint"));
                    object current = RuntimeType("AccessoryMountBinding").GetMethod("CreateWeapon").Invoke(null,
                        new object[] { weapon.transform, field == "Primary" ? Property<Transform>(_weapons, "MuzzlePoint") :
                            Property<Transform>(_weapons, "ThirdPersonMuzzlePoint") });
                    object preparedFrame = Call(binding, "GetFrame", point);
                    object visibleFrame = Call(current, "GetFrame", point);
                    Assert.That(Vector3.Distance(Property<Vector3>(preparedFrame, "Position"),
                        Property<Vector3>(visibleFrame, "Position")), Is.LessThan(0.001f), "隐藏装配时的挂点原点必须与出枪后相同。");
                    Assert.That(Quaternion.Angle(Property<Quaternion>(preparedFrame, "Rotation"),
                        Property<Quaternion>(visibleFrame, "Rotation")), Is.LessThan(0.1f), "出枪不能让已装配挂点发生坐标轴错位。");
                }
            }
        }

        private object CreateAccount()
        {
            string accountId = "accessory.playmode." + Guid.NewGuid().ToString("N");
            _accountIds.Add(accountId);
            return RuntimeType("AccountDataService").GetMethod("ForAccount").Invoke(null, new object[] { accountId });
        }

        private static void SetActiveAccount(string accountId)
        {
            RuntimeType("AccountDataService").GetMethod("SetActiveAccountId").Invoke(null, new object[] { accountId });
        }

        private static object CreateBinding(string id, string definitionId)
        {
            object binding = Activator.CreateInstance(RuntimeType("AccessoryEquipmentData"));
            SetField(binding, "BindingId", id);
            SetField(binding, "DefinitionResourceId", definitionId);
            return binding;
        }

        private static void SetBindings(object account, params object[] entries)
        {
            IList bindings = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(RuntimeType("AccessoryEquipmentData")));
            foreach (object entry in entries)
            {
                bindings.Add(entry);
            }
            Assert.That((bool)Call(account, "SetAccessoryBindings", bindings), Is.True);
        }

        private static void SetHostBindings(object account, string hostId, params object[] entries)
        {
            IList bindings = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(RuntimeType("AccessoryEquipmentData")));
            foreach (object entry in entries)
            {
                bindings.Add(entry);
            }
            Assert.That((bool)Call(account, "SetAccessoryHostBindings", hostId, bindings), Is.True);
        }

        private static void SetAuthority(Component authority, string name)
        {
            Call(authority, "SetAuthority", Enum.Parse(RuntimeType("PlayerControlAuthority"), name));
        }

        private int AccessoryReferenceCount()
        {
            int total = 0;
            foreach (DictionaryEntry record in (IDictionary)Field(_manager, "_resources"))
            {
                if (Property<string>(record.Key, "ResourceId").StartsWith("character.accessory.", StringComparison.Ordinal))
                {
                    total += (int)Field(record.Value, "ReferenceCount");
                }
            }
            return total;
        }

        private void HoldInitialization()
        {
            FieldInfo field = _manager.GetType().GetField("_initializationTask", Private);
            _previousInitialization = (Task)field.GetValue(_manager);
            _initializationGate = new TaskCompletionSource<bool>();
            field.SetValue(_manager, _initializationGate.Task);
        }

        private void ReleaseInitializationGate()
        {
            if (_initializationGate == null)
            {
                return;
            }
            _manager.GetType().GetField("_initializationTask", Private).SetValue(_manager, _previousInitialization);
            TaskCompletionSource<bool> gate = _initializationGate;
            _initializationGate = null;
            gate.TrySetResult(true);
        }

        private IEnumerator WaitForTask(Task task, string context)
        {
            _pending.Add(task);
            float deadline = Time.realtimeSinceStartup + 30f;
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(task.IsCompletedSuccessfully, Is.True, context + "：" + task.Exception);
        }

        private static object Field(object owner, string name)
        {
            FieldInfo field = owner.GetType().GetField(name, Private | BindingFlags.Public);
            Assert.That(field, Is.Not.Null, owner.GetType().Name + "." + name);
            return field.GetValue(owner);
        }

        private static void SetField(object owner, string name, object value)
        {
            owner.GetType().GetField(name, Private | BindingFlags.Public).SetValue(owner, value);
        }

        private static T Property<T>(object owner, string name)
        {
            return (T)owner.GetType().GetProperty(name).GetValue(owner);
        }

        private static object Call(object owner, string name, params object[] arguments)
        {
            return owner.GetType().GetMethod(name).Invoke(owner, arguments);
        }

        private static Type RuntimeType(string name)
        {
            return Type.GetType(name + ", Assembly-CSharp", true);
        }
    }
}
#endif
