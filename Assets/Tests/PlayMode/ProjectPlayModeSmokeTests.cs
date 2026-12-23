using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace GunDemo.Tests
{
    public sealed class MatchSceneLifetimePlayModeTests
    {
        [UnityTest]
        public IEnumerator ClosingModalConsumesOpeningInputForTheSameFrame()
        {
            Type modalType = FindRuntimeType("GameplayModalSession");
            object modal = Activator.CreateInstance(modalType, new object[] { new object(), null });
            PropertyInfo occupied = modalType.GetProperty("IsAnyActiveOrReleasedThisFrame",
                BindingFlags.Static | BindingFlags.Public);
            Assert.That(occupied, Is.Not.Null);
            try
            {
                modalType.GetMethod("Acquire").Invoke(modal, null);
                Assert.That((bool)occupied.GetValue(null), Is.True);
                modalType.GetMethod("Release").Invoke(modal, null);
                Assert.That((bool)occupied.GetValue(null), Is.True);
                yield return null;
                Assert.That((bool)occupied.GetValue(null), Is.False);
            }
            finally
            {
                modalType.GetMethod("Release").Invoke(modal, null);
            }
        }

        [UnityTest]
        public IEnumerator LeavingMatchSceneClearsPersistentMatchState()
        {
            Type managerType = FindRuntimeType("MatchManager");
            MonoBehaviour manager = (MonoBehaviour)managerType.GetProperty("Instance",
                BindingFlags.Static | BindingFlags.Public).GetValue(null);
            Scene original = SceneManager.GetActiveScene();
            Scene destination = SceneManager.CreateScene("MatchLifetimeDestination");
            FieldInfo sceneHandle = managerType.GetField("_matchSceneHandle",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo state = managerType.GetField("_state",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo config = managerType.GetField("_config",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo scores = managerType.GetField("_teamScores",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(sceneHandle, Is.Not.Null);
            Assert.That(state, Is.Not.Null);
            Assert.That(config, Is.Not.Null);
            Assert.That(scores, Is.Not.Null);
            ScriptableObject mode = ScriptableObject.CreateInstance(
                FindRuntimeType("ModeDefinitionSO"));

            try
            {
                sceneHandle.SetValue(manager, (int)original.handle);
                state.SetValue(manager, Enum.Parse(FindRuntimeType("MatchState"), "Preparing"));
                config.SetValue(manager, Activator.CreateInstance(FindRuntimeType("MatchConfig"),
                    new object[] { mode, null, null }));
                var teamScores = (Dictionary<int, int>)scores.GetValue(manager);
                teamScores[1] = 7;
                Assert.That(SceneManager.SetActiveScene(destination), Is.True);
                Assert.That(state.GetValue(manager).ToString(), Is.EqualTo("Idle"));
                Assert.That(config.GetValue(manager), Is.Null);
                Assert.That(teamScores, Is.Empty);
                Assert.That((int)sceneHandle.GetValue(manager), Is.EqualTo(-1));
            }
            finally
            {
                SceneManager.SetActiveScene(original);
                managerType.GetMethod("StopMatch").Invoke(manager, null);
                SceneManager.UnloadSceneAsync(destination);
                UnityEngine.Object.Destroy(mode);
            }
            yield return null;
        }

        private static Type FindRuntimeType(string typeName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(typeName);
                if (type != null) return type;
            }
            throw new InvalidOperationException("Missing runtime type: " + typeName);
        }
    }

    public sealed class ProjectPlayModeSmokeTests
    {
        private static Behaviour _isolatedMatchManager;
        private static bool _isolatedMatchManagerWasEnabled;
        [UnityTest]
        public IEnumerator ActiveSceneCanAdvanceOneFrame()
        {
            yield return null;

            Scene scene = SceneManager.GetActiveScene();
            Assert.That(scene.IsValid(), Is.True, "PlayMode 中没有有效的活动场景");
            Assert.That(scene.isLoaded, Is.True, "PlayMode 活动场景没有完成加载");
        }

        [UnityTest]
        public IEnumerator CameraCanSwitchToThirdPersonAndBack()
        {
            yield return LoadValidationSceneAsync();

            GameObject player = GameObject.FindWithTag("Player");
            Assert.That(player, Is.Not.Null);
            Component cameraControl = player.GetComponentInChildren(
                GetRuntimeType("FirstPersonCameraCtrl"), true);
            Assert.That(cameraControl, Is.Not.Null);
            Camera viewCamera = cameraControl.GetComponent<Camera>();
            Assert.That(viewCamera, Is.Not.Null);
            MethodInfo setView = cameraControl.GetType().GetMethod("SetThirdPerson");
            Assert.That(setView, Is.Not.Null);
            Assert.That(viewCamera.cullingMask & (1 << 8), Is.Not.Zero,
                "第一人称相机必须看见其他玩家所在的第三人称层");

            try
            {
                setView.Invoke(cameraControl, new object[] { true });
                yield return null;
                Assert.That(GetProperty<bool>(cameraControl, "IsThirdPerson"), Is.True);
                Assert.That(viewCamera.cullingMask & (1 << 8), Is.Not.Zero);
                Assert.That(viewCamera.cullingMask & (1 << 9), Is.Zero);
            }
            finally
            {
                setView.Invoke(cameraControl, new object[] { false });
            }
            Assert.That(viewCamera.cullingMask & (1 << 8), Is.Not.Zero);
        }

        [UnityTest]
        public IEnumerator WeaponInventoryCyclesAfterHolsterAndEquip()
        {
            yield return LoadValidationSceneAsync();
            yield return new WaitForSeconds(1f);

            GameObject player = GameObject.FindWithTag("Player");
            Assert.That(player, Is.Not.Null, "场景中找不到玩家");

            Component inventory = player.GetComponent(GetRuntimeType("PlayerWeaponInventoryCtrl"));
            Component weaponActions = player.GetComponent(GetRuntimeType("WeaponActionCtrl"));
            Assert.That(inventory, Is.Not.Null, "玩家缺少枪械栏");
            Assert.That(weaponActions, Is.Not.Null, "玩家缺少枪械动作组件");

            int startingIndex = GetProperty<int>(inventory, "CurrentIndex");
            bool accepted = Invoke<bool>(inventory, "TryCycle", 1);
            Assert.That(accepted, Is.True, "枪械栏没有接受滚轮切换");
            Assert.That(GetProperty<bool>(inventory, "IsSwitching"), Is.True);

            float timeout = Time.realtimeSinceStartup + 6f;
            while (GetProperty<bool>(inventory, "IsSwitching") &&
                Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(GetProperty<bool>(inventory, "IsSwitching"), Is.False,
                "收枪、换枪、掏枪流程超时");
            Assert.That(GetProperty<int>(inventory, "CurrentIndex"), Is.Not.EqualTo(startingIndex));

            object weaponData = GetProperty<object>(weaponActions, "CurrentWeaponData");
            Assert.That(weaponData, Is.Not.Null, "切换后没有当前枪械数据");
            object basic = GetProperty<object>(weaponData, "Basic");
            Assert.That(GetProperty<string>(basic, "WeaponId"), Is.EqualTo("m1911"));
        }

        [UnityTest]
        public IEnumerator EveryEquippedFirstPersonWeaponBecomesVisible()
        {
            yield return LoadValidationSceneAsync();

            GameObject player = GameObject.FindWithTag("Player");
            Assert.That(player, Is.Not.Null);
            Component inventory = player.GetComponent(GetRuntimeType("PlayerWeaponInventoryCtrl"));
            Component view = player.GetComponent(GetRuntimeType("PlayerWeaponViewCtrl"));
            Component kinemation = player.GetComponent(GetRuntimeType("PlayerKinemationViewCtrl"));
            Component feedback = player.GetComponent(GetRuntimeType("WeaponFeedbackCtrl"));
            Assert.That(inventory, Is.Not.Null);
            Assert.That(view, Is.Not.Null);

            float prepareDeadline = Time.realtimeSinceStartup + 15f;
            while (!GetProperty<GameObject>(view, "FirstPersonWeapon") && Time.realtimeSinceStartup < prepareDeadline)
            {
                yield return null;
            }

            int count = GetProperty<int>(inventory, "ConfiguredWeaponCount");
            for (int slot = 0; slot < count; slot++)
            {
                if (slot > 0)
                {
                    Assert.That(Invoke<bool>(inventory, "TryCycle", 1), Is.True);
                    float deadline = Time.realtimeSinceStartup + 8f;
                    while (GetProperty<bool>(inventory, "IsSwitching") &&
                        Time.realtimeSinceStartup < deadline)
                    {
                        yield return null;
                    }
                    Assert.That(GetProperty<bool>(inventory, "IsSwitching"), Is.False,
                        "切换第 " + slot + " 把枪超时");
                }

                yield return null;
                GameObject weapon = GetProperty<GameObject>(view, "FirstPersonWeapon");
                Assert.That(weapon, Is.Not.Null, "第 " + slot + " 把枪没有第一人称实例");
                Renderer[] renderers = weapon.GetComponentsInChildren<Renderer>(true);
                Assert.That(renderers.Length, Is.GreaterThan(0), weapon.name + " 没有渲染器");
                bool visible = false;
                foreach (Renderer renderer in renderers)
                {
                    visible |= renderer.enabled && !renderer.forceRenderingOff &&
                        renderer.gameObject.activeInHierarchy;
                }
                Assert.That(visible, Is.True,
                    weapon.name + " 的渲染器仍全部隐藏；configured=" +
                    GetField<bool>(kinemation, "_hasWeaponConfigured") +
                    " pending=" + GetField<bool>(kinemation, "_showWeaponNextFrame") +
                    " frame=" + GetField<int>(kinemation, "_showWeaponFrame") +
                    " now=" + Time.frameCount);

                float flashDeadline = Time.realtimeSinceStartup + 2f;
                while ((!GetField<GameObject>(feedback, "_firstPersonMuzzleFlash") ||
                    !GetField<GameObject>(feedback, "_thirdPersonMuzzleFlash")) &&
                    Time.realtimeSinceStartup < flashDeadline)
                {
                    yield return null;
                }
                GameObject firstFlash = GetField<GameObject>(feedback, "_firstPersonMuzzleFlash");
                GameObject thirdFlash = GetField<GameObject>(feedback, "_thirdPersonMuzzleFlash");
                Assert.That(firstFlash, Is.Not.Null, weapon.name + " 缺少第一人称火花");
                Assert.That(thirdFlash, Is.Not.Null, weapon.name + " 缺少第三人称火花");
                Assert.That(firstFlash.transform.parent,
                    Is.EqualTo(GetProperty<Transform>(view, "MuzzlePoint")),
                    weapon.name + " 的第一人称火花没有绑定枪口");
                Assert.That(firstFlash.transform.localPosition.sqrMagnitude,
                    Is.LessThan(0.000001f), weapon.name + " 的火花偏离枪口节点");

                MethodInfo playFlash = feedback.GetType().GetMethod("PlayMuzzleFlash",
                    BindingFlags.Instance | BindingFlags.NonPublic,
                    null, Type.EmptyTypes, null);
                Assert.That(playFlash, Is.Not.Null);
                playFlash.Invoke(feedback, null);
                Assert.That(firstFlash.activeSelf, Is.True);
                Assert.That(thirdFlash.activeSelf, Is.False,
                    weapon.name + " 在第一人称同时播放了第三人称火花");
            }
        }

        [UnityTest]
        public IEnumerator AkPdw90AndM1911NeverOverlapInEitherWeaponRoot()
        {
            yield return LoadValidationSceneAsync();

            GameObject player = GameObject.FindWithTag("Player");
            Assert.That(player, Is.Not.Null);
            Component actions = player.GetComponent(GetRuntimeType("WeaponActionCtrl"));
            Component view = player.GetComponent(GetRuntimeType("PlayerWeaponViewCtrl"));
            Assert.That(actions, Is.Not.Null);
            Assert.That(view, Is.Not.Null);

            string[] resources =
            {
                "weapon.ak.data",
                "weapon.pdw90.data",
                "weapon.m1911.data"
            };
            string[] weaponIds = { "ak", "pdw90", "m1911" };
            for (int index = 0; index < resources.Length; index++)
            {
                Task<bool> load = Invoke<Task<bool>>(
                    actions, "LoadWeaponAsync", resources[index]);
                float deadline = Time.realtimeSinceStartup + 8f;
                while (!load.IsCompleted && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.That(load.IsCompletedSuccessfully && load.Result, Is.True,
                    resources[index] + " 数据加载失败");

                GameObject firstPersonWeapon = null;
                GameObject thirdPersonWeapon = null;
                deadline = Time.realtimeSinceStartup + 8f;
                while (Time.realtimeSinceStartup < deadline)
                {
                    firstPersonWeapon = GetProperty<GameObject>(view, "FirstPersonWeapon");
                    thirdPersonWeapon = GetProperty<GameObject>(view, "ThirdPersonWeapon");
                    Task preparation = GetProperty<Task>(view, "ViewPreparationTask");
                    object weaponData = GetProperty<object>(actions, "CurrentWeaponData");
                    object basic = weaponData != null
                        ? GetProperty<object>(weaponData, "Basic") : null;
                    string currentId = basic != null
                        ? GetProperty<string>(basic, "WeaponId") : string.Empty;
                    if (firstPersonWeapon && thirdPersonWeapon &&
                        preparation.IsCompletedSuccessfully && currentId == weaponIds[index])
                    {
                        break;
                    }
                    yield return null;
                }
                yield return null;

                Assert.That(firstPersonWeapon, Is.Not.Null,
                    weaponIds[index] + " 缺少第一人称模型");
                Assert.That(thirdPersonWeapon, Is.Not.Null,
                    weaponIds[index] + " 缺少第三人称模型");
                AssertOnlyOwnedWeaponRemains(firstPersonWeapon, weaponIds[index] + " 第一人称");
                AssertOnlyOwnedWeaponRemains(thirdPersonWeapon, weaponIds[index] + " 第三人称");
            }
        }

        [UnityTest]
        public IEnumerator AiFirstPersonHandsAndWeaponsAreNeverRenderable()
        {
            LoadValidationScene();
            yield return null;

            Type aiType = GetRuntimeType("AIPlayerCtrl");
            Type animationType = GetRuntimeType("PlayerAnimationCtrl");
            Type spawnZoneType = GetRuntimeType("PlayerSpawnZone");
            UnityEngine.Object[] spawnZones = UnityEngine.Object.FindObjectsByType(
                spawnZoneType, FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (UnityEngine.Object spawnZoneObject in spawnZones)
            {
                Component spawnZone = (Component)spawnZoneObject;
                object mode = GetProperty<object>(spawnZone, "Mode");
                if (string.Equals(mode.ToString(), "Ai", StringComparison.Ordinal))
                {
                    spawnZone.gameObject.SetActive(true);
                }
            }
            UnityEngine.Object[] aiObjects = Array.Empty<UnityEngine.Object>();
            float aiDeadline = Time.realtimeSinceStartup + 10f;
            while (aiObjects.Length == 0 && Time.realtimeSinceStartup < aiDeadline)
            {
                yield return null;
                aiObjects = UnityEngine.Object.FindObjectsByType(
                    aiType, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            }
            Assert.That(aiObjects.Length, Is.GreaterThan(0), "正式场景没有生成 AI");
            foreach (UnityEngine.Object aiObject in aiObjects)
            {
                Behaviour ai = (Behaviour)aiObject;
                if (!ai.enabled)
                {
                    continue;
                }

                Component animation = ai.GetComponent(animationType);
                Assert.That(animation, Is.Not.Null, ai.name + " 缺少动画控制器");
                Component firstPersonView =
                    (Component)GetProperty<object>(animation, "FirstPersonView");
                Renderer[] renderers = firstPersonView.GetComponentsInChildren<Renderer>(true);
                Assert.That(renderers.Length, Is.GreaterThan(0),
                    ai.name + " 缺少第一人称手臂/武器 Renderer");
                foreach (Renderer renderer in renderers)
                {
                    Assert.That(renderer.forceRenderingOff, Is.True,
                        ai.name + " 的第一人称模型仍可被本地 Layer 9 相机绘制：" +
                        renderer.transform.name);
                }
            }
        }

        [UnityTest]
        public IEnumerator SpawnedAiStandsOnGroundInIdlePose()
        {
            yield return LoadValidationSceneAsync(true);
            Type spawnZoneType = GetRuntimeType("PlayerSpawnZone");
            UnityEngine.Object[] spawnZones = UnityEngine.Object.FindObjectsByType(
                spawnZoneType, FindObjectsInactive.Include, FindObjectsSortMode.None);
            var expectedAiByZone = new Dictionary<Component, int>();
            foreach (UnityEngine.Object spawnZoneObject in spawnZones)
            {
                Component spawnZone = (Component)spawnZoneObject;
                if (string.Equals(GetProperty<object>(spawnZone, "Mode").ToString(),
                    "Ai", StringComparison.Ordinal))
                {
                    spawnZone.gameObject.SetActive(true);
                    if (string.Equals(GetProperty<object>(spawnZone, "ControlMode").ToString(),
                        "TestLocal", StringComparison.Ordinal))
                    {
                        expectedAiByZone.Add(spawnZone, GetField<int>(spawnZone, "_aiCount"));
                    }
                }
            }
            Type aiType = GetRuntimeType("AIPlayerCtrl");
            float spawnDeadline = Time.realtimeSinceStartup + 20f;
            int stableFrames = 0;
            while (Time.realtimeSinceStartup < spawnDeadline && stableFrames < 2)
            {
                bool ready = expectedAiByZone.Count > 0;
                foreach (KeyValuePair<Component, int> zone in expectedAiByZone)
                {
                    IDictionary living = GetField<IDictionary>(zone.Key, "_living");
                    ready &= living.Count >= zone.Value;
                }
                UnityEngine.Object[] spawnedAi = UnityEngine.Object.FindObjectsByType(
                    aiType, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                foreach (UnityEngine.Object aiObject in spawnedAi)
                {
                    if (aiObject is Behaviour aiBehaviour && aiBehaviour.enabled)
                    {
                        aiBehaviour.enabled = false;
                        ready = false;
                    }
                }
                stableFrames = ready ? stableFrames + 1 : 0;
                yield return null;
            }
            Assert.That(stableFrames, Is.GreaterThanOrEqualTo(2),
                "AI 异步出生与控制权 Start 未在时限内稳定完成。");
            yield return new WaitForSeconds(2f);

            UnityEngine.Object[] lives = UnityEngine.Object.FindObjectsByType(
                GetRuntimeType("PlayerLifeCtrl"),
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            int checkedCount = 0;
            foreach (UnityEngine.Object lifeObject in lives)
            {
                Component life = (Component)lifeObject;
                Behaviour ai = life.GetComponent(aiType) as Behaviour;
                if (!ai)
                {
                    continue;
                }

                Component animation = life.GetComponent(GetRuntimeType("PlayerAnimationCtrl"));
                Assert.That(animation, Is.Not.Null);
                object thirdPersonView = GetProperty<object>(animation, "ThirdPersonView");
                Animator animator = GetProperty<Animator>(thirdPersonView, "CharacterAnimator");
                Assert.That(animator, Is.Not.Null);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), Is.True,
                    life.name + " 没有播放玩家共用的 Idle 状态");
                Transform leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                Transform rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                Transform leftToes = animator.GetBoneTransform(HumanBodyBones.LeftToes);
                Transform rightToes = animator.GetBoneTransform(HumanBodyBones.RightToes);
                float footY = leftToes && rightToes
                    ? Mathf.Min(leftToes.position.y, rightToes.position.y)
                    : Mathf.Min(leftFoot.position.y, rightFoot.position.y);
                RaycastHit[] hits = Physics.RaycastAll(
                    new Vector3(life.transform.position.x, footY + 0.5f,
                        life.transform.position.z),
                    Vector3.down, 2f, ~0,
                    QueryTriggerInteraction.Ignore);
                bool hitGround = false;
                float groundY = 0f;
                foreach (RaycastHit hit in hits)
                {
                    if (hit.collider.GetComponentInParent(GetRuntimeType("CharacterHealth")))
                    {
                        continue;
                    }
                    groundY = hit.point.y;
                    hitGround = true;
                    break;
                }
                Assert.That(hitGround, Is.True, life.name + " 脚下没有地面");
                Assert.That(Mathf.Abs(footY - groundY), Is.LessThan(0.28f),
                    life.name + " 脚底离地 " + (footY - groundY) + " 米");
                checkedCount++;
            }

            Assert.That(checkedCount, Is.GreaterThan(0), "场景没有可检查的 AI 玩家");
        }

        public static IEnumerator LoadValidationSceneAsync(bool allowTestAi = false)
        {
#if UNITY_EDITOR
            bool loaded = false;
            void HandleLoaded(Scene scene, LoadSceneMode mode)
            {
                if (scene.path != "Assets/A_Scenes/example.unity") return;
                loaded = true;
                if (allowTestAi) return;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Component zone in root.GetComponentsInChildren(GetRuntimeType("PlayerSpawnZone"), true))
                    {
                        zone.GetType().GetMethod("SuspendTestMode").Invoke(zone, null);
                    }
                }
            }
            SceneManager.sceneLoaded += HandleLoaded;
            try
            {
                LoadValidationScene();
                float deadline = Time.realtimeSinceStartup + 30f;
                while (!loaded && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(loaded, Is.True, "验收场景未完成加载");
            }
            finally
            {
                SceneManager.sceneLoaded -= HandleLoaded;
            }
            yield return null;
#else
            AsyncOperation load = SceneManager.LoadSceneAsync("example", LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null);
            yield return load;
#endif
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("example"));
        }

        public static void DisablePostGameCinematicsForWeaponTests()
        {
            Type matchType = GetRuntimeType("MatchManager");
            UnityEngine.Object[] matches = UnityEngine.Object.FindObjectsByType(
                matchType, FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (matches.Length > 0 && matches[0] is Behaviour manager)
            {
                _isolatedMatchManager = manager;
                _isolatedMatchManagerWasEnabled = manager.enabled;
                manager.enabled = false;
            }
            Type stageType = GetRuntimeType("MatchPostGameStage");
            UnityEngine.Object[] stages = UnityEngine.Object.FindObjectsByType(
                stageType, FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < stages.Length; i++)
            {
                if (stages[i] is Behaviour stage)
                {
                    stage.enabled = false;
                }
            }
            Time.timeScale = 1f;
        }

        public static void RestoreMatchProgressionAfterWeaponTests()
        {
            if (_isolatedMatchManager)
            {
                _isolatedMatchManager.enabled = _isolatedMatchManagerWasEnabled;
            }
            _isolatedMatchManager = null;
            Time.timeScale = 1f;
        }

        private static void LoadValidationScene()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode("Assets/A_Scenes/example.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene("example");
#endif
        }

        private static Type GetRuntimeType(string typeName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(typeName);
                if (type != null)
                {
                    return type;
                }
            }

            Assert.Fail("找不到运行时类型 " + typeName);
            return null;
        }

        private static T GetProperty<T>(object target, string propertyName)
        {
            PropertyInfo property = target.GetType().GetProperty(
                propertyName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.That(property, Is.Not.Null, target.GetType().Name + " 缺少属性 " + propertyName);
            return (T)property.GetValue(target);
        }

        private static T GetField<T>(object target, string fieldName)
        {
            FieldInfo field = target.GetType().GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, target.GetType().Name + " 缺少字段 " + fieldName);
            return (T)field.GetValue(target);
        }

        private static T Invoke<T>(object target, string methodName, params object[] arguments)
        {
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, target.GetType().Name + " 缺少方法 " + methodName);
            return (T)method.Invoke(target, arguments);
        }

        private static void AssertOnlyOwnedWeaponRemains(GameObject ownedWeapon, string context)
        {
            Transform root = ownedWeapon.transform.parent;
            Assert.That(root, Is.Not.Null, context + " 没有武器挂点");
            int weaponCount = 0;
            for (int index = 0; index < root.childCount; index++)
            {
                Transform child = root.GetChild(index);
                if (child.name == "武器加载暂存")
                {
                    continue;
                }

                weaponCount++;
                Assert.That(child.gameObject, Is.SameAs(ownedWeapon),
                    context + " 挂点残留了未受控制器拥有的重合模型 " + child.name);
            }
            Assert.That(weaponCount, Is.EqualTo(1), context + " 挂点的活动枪械数量不为 1");
        }
    }
}
