#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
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
        private const string HeadphoneCharmId = "character.accessory.headphone.data";
        private const string MedallionCharmId = "character.accessory.medallion.data";
        private const string C4CharmId = "character.accessory.c4_pocket.data";

        [UnityTest]
        public IEnumerator LocalHostCharmsTrackSavedWeaponBindingsRemovalAndPlanChanges()
        {
            yield return WaitForTask((Task)Call(_manager, "InitializeAsync"), "挂件资源初始化");
            Dictionary<string, int> baseline = WeaponReferences();
            object account = RuntimeType("AccountDataService").GetProperty("Current").GetValue(null);
            SaveCharm(account, "ak", HeadphoneCharmId);
            SaveCharm(account, "m1911", MedallionCharmId);
            SaveCharm(account, "svd", MedallionCharmId);
            SaveCharm(account, "viper-357", HeadphoneCharmId);
            ApplyRoomSnapshot(_accountId, _accountId,
                Participant(_accountId, true, Call(_profile, "CreateSnapshot")));
            _root.SetActive(true);
            yield return WaitForDisplay();
            AssertCharm(Property<GameObject>(_display, "PrimaryWeapon"), "ak", HeadphoneCharmId);
            AssertCharm(Property<GameObject>(_display, "SidearmWeapon"), "m1911", MedallionCharmId);

            SaveCharm(account, "ak", MedallionCharmId);
            SaveCharm(account, "m1911", null);
            yield return WaitForCharms(MedallionCharmId, null);
            AssertCharm(Property<GameObject>(_display, "PrimaryWeapon"), "ak", MedallionCharmId);
            AssertCharm(Property<GameObject>(_display, "SidearmWeapon"), "m1911", null);
            Assert.That(Call(_profile, "SetRegularPlan", 2, "weapon.viper-357.data", "weapon.svd.data", false), Is.True);
            Assert.That(Call(_profile, "SetActiveRegularPlan", 2, false), Is.True);
            yield return WaitForDisplay();
            AssertWeapon(Property<GameObject>(_display, "PrimaryWeapon"), _primaryPoint,
                "svd", "SVD", Quaternion.Euler(-90f, 90f, -90f));
            AssertWeapon(Property<GameObject>(_display, "SidearmWeapon"), _sidearmPoint,
                "viper-357", "Viper-357", Quaternion.identity);
            AssertCharm(Property<GameObject>(_display, "PrimaryWeapon"), "svd", MedallionCharmId);
            AssertCharm(Property<GameObject>(_display, "SidearmWeapon"), "viper-357", HeadphoneCharmId);

            ((Behaviour)_display).enabled = false;
            yield return null;
            yield return null;
            Assert.That(_primaryPoint.childCount, Is.Zero);
            Assert.That(_sidearmPoint.childCount, Is.Zero);
            Assert.That(WeaponReferences(), Is.EquivalentTo(baseline), "枪械和挂件引用都应在关闭后恢复。");
        }

        [UnityTest]
        public IEnumerator RemoteHostCharmsUseClonedSnapshotsAndReleasePendingLoadsOnDisable()
        {
            yield return WaitForTask((Task)Call(_manager, "InitializeAsync"), "远端挂件资源初始化");
            Dictionary<string, int> baseline = WeaponReferences();
            object account = RuntimeType("AccountDataService").GetProperty("Current").GetValue(null);
            SaveCharm(account, "ak", MedallionCharmId);
            SaveCharm(account, "m1911", HeadphoneCharmId);
            string hostId = "remote.lobby.charm.host";
            object equipment = Equipment("ak", HeadphoneCharmId, "m1911", MedallionCharmId);
            object host = Participant(hostId, false,
                Snapshot("weapon.m1911.data", "weapon.ak.data"), equipment);
            ((IList)Field(equipment, "Hosts")).Clear();
            object captured = Property<object>(host, "Accessories");
            Assert.That(((IList)Field(captured, "Hosts")).Count, Is.EqualTo(2));
            ((IList)Field(captured, "Hosts")).Clear();
            Assert.That(((IList)Field(Property<object>(host, "Accessories"), "Hosts")).Count, Is.EqualTo(2),
                "调用方不能修改房主快照内部挂件。");
            ApplyRoomSnapshot(hostId, _accountId,
                Participant(_accountId, true, Call(_profile, "CreateSnapshot")), host);
            _root.SetActive(true);
            yield return WaitForDisplay();
            GameObject primary = Property<GameObject>(_display, "PrimaryWeapon");
            GameObject sidearm = Property<GameObject>(_display, "SidearmWeapon");
            AssertCharm(primary, "ak", HeadphoneCharmId);
            AssertCharm(sidearm, "m1911", MedallionCharmId);

            SaveCharm(account, "ak", null);
            SaveCharm(account, "m1911", null);
            float observationEnds = Time.realtimeSinceStartup + 0.65f;
            while (Time.realtimeSinceStartup < observationEnds) yield return null;
            Assert.That(Property<GameObject>(_display, "PrimaryWeapon"), Is.SameAs(primary));
            Assert.That(Property<GameObject>(_display, "SidearmWeapon"), Is.SameAs(sidearm));
            AssertCharm(primary, "ak", HeadphoneCharmId);
            AssertCharm(sidearm, "m1911", MedallionCharmId);

            ApplyRoomSnapshot(hostId, _accountId,
                Participant(_accountId, true, Call(_profile, "CreateSnapshot")),
                Participant(hostId, false, Snapshot("weapon.m1911.data", "weapon.ak.data"),
                    Equipment("ak", MedallionCharmId, "m1911", null)));
            yield return WaitForDisplay();
            AssertCharm(Property<GameObject>(_display, "PrimaryWeapon"), "ak", MedallionCharmId);
            AssertCharm(Property<GameObject>(_display, "SidearmWeapon"), "m1911", null);

            HoldInitialization();
            ApplyRoomSnapshot(hostId, _accountId,
                Participant(_accountId, true, Call(_profile, "CreateSnapshot")),
                Participant(hostId, false, Snapshot("weapon.m1911.data", "weapon.pdw90.data"),
                    Equipment("pdw90", HeadphoneCharmId, "m1911", HeadphoneCharmId)));
            Task pending = Property<Task>(_display, "LoadingTask");
            _pending.Add(pending);
            Assert.That(pending.IsCompleted, Is.False, "必须覆盖仍在等待真实资源的请求。");
            ((Behaviour)_display).enabled = false;
            ReleaseInitialization();
            yield return WaitForTask(pending, "关闭后的枪械挂件加载收尾");
            yield return null;
            yield return null;
            Assert.That(Property<GameObject>(_display, "PrimaryWeapon"), Is.Null);
            Assert.That(Property<GameObject>(_display, "SidearmWeapon"), Is.Null);
            Assert.That(_primaryPoint.childCount, Is.Zero);
            Assert.That(_sidearmPoint.childCount, Is.Zero);
            Assert.That(_root.GetComponentsInChildren(RuntimeType("AccessoryDisplayCtrl"), true), Is.Empty);
            Assert.That(WeaponReferences(), Is.EquivalentTo(baseline), "迟到请求不能遗留枪械或挂件资源引用。");
        }

        [UnityTest]
        public IEnumerator DisplayCharmsSettleOnTheSupportBoxInsideTheirOwnPhysicsScenes()
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "承托展示武器的箱子";
            box.transform.SetParent(_root.transform, false);
            box.transform.position = new Vector3(500f, 20f, 500f);
            BoxCollider surface = box.GetComponent<BoxCollider>();
            surface.size = new Vector3(4f, 1f, 4f);
            box.GetComponent<MeshRenderer>().enabled = false;
            Component[] originalComponents = box.GetComponents<Component>();
            _primaryPoint.SetParent(box.transform, false);
            _primaryPoint.SetLocalPositionAndRotation(new Vector3(-0.6f, 0.56f, 0f), Quaternion.Euler(0f, 0f, 90f));
            _sidearmPoint.SetParent(box.transform, false);
            _sidearmPoint.SetLocalPositionAndRotation(new Vector3(0.6f, 0.56f, 0f), Quaternion.Euler(0f, 0f, 90f));
            object account = RuntimeType("AccountDataService").GetProperty("Current").GetValue(null);
            SaveCharm(account, "ak", C4CharmId);
            SaveCharm(account, "m1911", HeadphoneCharmId);
            ApplyRoomSnapshot(_accountId, _accountId,
                Participant(_accountId, true, Call(_profile, "CreateSnapshot")));
            _root.SetActive(true);
            yield return WaitForDisplay();
            GameObject primary = Property<GameObject>(_display, "PrimaryWeapon");
            GameObject sidearm = Property<GameObject>(_display, "SidearmWeapon");
            AssertCharm(primary, "ak", C4CharmId);
            AssertCharm(sidearm, "m1911", HeadphoneCharmId);
            Component[] visuals =
            {
                primary.GetComponentInChildren(RuntimeType("AccessoryVisualCtrl")),
                sidearm.GetComponentInChildren(RuntimeType("AccessoryVisualCtrl"))
            };
            Transform[] points = { _primaryPoint, _sidearmPoint };
            float surfaceTop = surface.transform.TransformPoint(surface.center + Vector3.up * surface.size.y * 0.5f).y;
            for (int i = 0; i < visuals.Length; i++)
            {
                Call(visuals[i], "TickSimulation", 1f / 60f);
                object tether = Field(visuals[i], "_physics");
                Rigidbody body = Property<Rigidbody>(tether, "Body");
                PhysicsScene physics = Property<PhysicsScene>(tether, "PhysicsScene");
                Assert.That(physics, Is.Not.EqualTo(Physics.defaultPhysicsScene));
                Assert.That(body.gameObject.scene.GetPhysicsScene(), Is.EqualTo(physics));
                Assert.That(Property<int>(tether, "ObstacleCount"), Is.GreaterThanOrEqualTo(2),
                    "枪械网格与承托箱都应存在独立碰撞代理。");
                Collider proxy = SupportProxy(tether, surface.transform);
                Assert.That(proxy, Is.Not.SameAs(surface));
                Assert.That(proxy.gameObject.scene.GetPhysicsScene(), Is.EqualTo(physics));
                Call(visuals[i], "ResetPose");
                BoxCollider payload = body.GetComponent<BoxCollider>();
                points[i].position += Vector3.up * (surfaceTop - 0.005f - ColliderBottom(payload, body));
                Call(visuals[i], "ResetPose");
                Assert.That(Penetration(payload, proxy), Is.GreaterThan(0.003f),
                    "初始悬垂姿态必须实际与箱面重叠，确保覆盖承托碰撞。");
            }

            float maximumSettledPenetration = 0f;
            for (int frame = 0; frame < 120; frame++)
            {
                foreach (Component visual in visuals)
                {
                    Call(visual, "TickSimulation", 1f / 60f);
                    if (frame >= 90)
                    {
                        object tether = Field(visual, "_physics");
                        Rigidbody body = Property<Rigidbody>(tether, "Body");
                        maximumSettledPenetration = Mathf.Max(maximumSettledPenetration,
                            Penetration(body.GetComponent<BoxCollider>(), SupportProxy(tether, surface.transform)));
                        Assert.That(ColliderBottom(body.GetComponent<BoxCollider>(), body),
                            Is.GreaterThanOrEqualTo(surfaceTop - 0.002f),
                            "挂件应停留在箱面之上，不能穿过箱体后脱离重叠检测。");
                    }
                }
                if (frame % 8 == 0) yield return null;
            }
            Assert.That(maximumSettledPenetration, Is.LessThan(0.002f),
                "稳定后的真实挂件本体不能穿入承托箱面。");
            Assert.That(surface.enabled, Is.True);
            Assert.That(surface.size, Is.EqualTo(new Vector3(4f, 1f, 4f)));
            Assert.That(box.GetComponents<Component>(), Is.EqualTo(originalComponents),
                "承托碰撞不能改写原箱子的组件。");
            Assert.That(box.GetComponent<Rigidbody>(), Is.Null);
            AssertWeapon(primary, _primaryPoint, "ak", "AK", Quaternion.Euler(-90f, 90f, -90f));
            AssertWeapon(sidearm, _sidearmPoint, "m1911", "M1911", Quaternion.identity);
        }

        private IEnumerator WaitForCharms(string primaryCharmId, string sidearmCharmId)
        {
            float deadline = Time.realtimeSinceStartup + 30f;
            while (Time.realtimeSinceStartup < deadline)
            {
                Task loading = Property<Task>(_display, "LoadingTask");
                if (loading.IsCompletedSuccessfully && Property<bool>(_display, "IsReady") &&
                    MatchesCharm(Property<GameObject>(_display, "PrimaryWeapon"), primaryCharmId) &&
                    MatchesCharm(Property<GameObject>(_display, "SidearmWeapon"), sidearmCharmId))
                {
                    yield return null;
                    yield break;
                }
                yield return null;
            }
            Assert.Fail("挂件保存后展示未通过自动刷新应用最新配置。");
        }

        private static object Participant(string id, bool local, object snapshot, object accessories)
        {
            return Activator.CreateInstance(RuntimeType("RoomParticipantState"),
                new object[] { id, id, local, null, string.Empty, snapshot, accessories });
        }

        private static object Equipment(params string[] hostAndCharmIds)
        {
            Assert.That(hostAndCharmIds.Length % 2, Is.Zero);
            object equipment = Activator.CreateInstance(RuntimeType("AccountAccessoryData"));
            IList hosts = (IList)Field(equipment, "Hosts");
            for (int i = 0; i < hostAndCharmIds.Length; i += 2)
            {
                object host = Activator.CreateInstance(RuntimeType("AccessoryHostEquipmentData"));
                SetField(host, "HostId", hostAndCharmIds[i]);
                if (!string.IsNullOrEmpty(hostAndCharmIds[i + 1]))
                {
                    ((IList)Field(host, "Bindings")).Add(CharmBinding(hostAndCharmIds[i], hostAndCharmIds[i + 1]));
                }
                hosts.Add(host);
            }
            return equipment;
        }

        private static object CharmBinding(string weaponId, string definitionId)
        {
            object binding = Activator.CreateInstance(RuntimeType("AccessoryEquipmentData"));
            SetField(binding, "BindingId", "display." + weaponId);
            SetField(binding, "DefinitionResourceId", definitionId);
            SetField(binding, "MountId", MountId(weaponId));
            return binding;
        }

        private static string MountId(string weaponId)
        {
            ScriptableObject settings = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/SO/Accessories/SharedMountSettings.asset");
            Assert.That(settings, Is.Not.Null);
            foreach (object slot in (IEnumerable)Call(settings, "GetHostSlots", weaponId))
            {
                if (slot != null && Property<bool>(Property<object>(slot, "Point"), "IsValid"))
                {
                    return Property<string>(slot, "Id");
                }
            }
            Assert.Fail("测试武器没有真实有效安装点：" + weaponId);
            return null;
        }

        private static void SaveCharm(object account, string weaponId, string definitionId)
        {
            IList bindings = (IList)Activator.CreateInstance(
                typeof(List<>).MakeGenericType(RuntimeType("AccessoryEquipmentData")));
            if (!string.IsNullOrEmpty(definitionId)) bindings.Add(CharmBinding(weaponId, definitionId));
            Assert.That(Call(account, "SetAccessoryHostBindings", weaponId, bindings), Is.True);
        }

        private static bool MatchesCharm(GameObject weapon, string definitionId)
        {
            if (!weapon) return false;
            Component[] displays = weapon.GetComponentsInChildren(RuntimeType("AccessoryDisplayCtrl"), true);
            if (string.IsNullOrEmpty(definitionId)) return displays.Length == 0;
            return displays.Length == 1 && (string)Field(displays[0], "_definitionResourceId") == definitionId &&
                Field(displays[0], "_visualRoot") is GameObject visual && visual && visual.activeInHierarchy;
        }

        private static Collider SupportProxy(object tether, Transform support)
        {
            foreach (object obstacle in (IList)Field(tether, "_obstacles"))
            {
                if (Field(obstacle, "Start") is Transform source && source == support)
                {
                    Collider proxy = (Collider)Field(obstacle, "Collider");
                    Assert.That(proxy, Is.TypeOf<BoxCollider>());
                    Assert.That(proxy.enabled, Is.True);
                    Assert.That(proxy.attachedRigidbody.isKinematic, Is.True);
                    return proxy;
                }
            }
            Assert.Fail("挂件的独立物理场景缺少承托箱代理。");
            return null;
        }

        private static float ColliderBottom(BoxCollider collider, Rigidbody body)
        {
            float bottom = float.PositiveInfinity;
            for (int i = 0; i < 8; i++)
            {
                Vector3 sign = new Vector3((i & 1) == 0 ? -1f : 1f,
                    (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                Vector3 corner = collider.center + Vector3.Scale(collider.size * 0.5f, sign);
                bottom = Mathf.Min(bottom, (body.position + body.rotation *
                    Vector3.Scale(body.transform.lossyScale, corner)).y);
            }
            return bottom;
        }

        private static float Penetration(Collider body, Collider proxy)
        {
            Rigidbody bodyMotion = body.attachedRigidbody;
            Rigidbody proxyMotion = proxy.attachedRigidbody;
            return Physics.ComputePenetration(body,
                bodyMotion ? bodyMotion.position : body.transform.position,
                bodyMotion ? bodyMotion.rotation : body.transform.rotation,
                proxy, proxyMotion ? proxyMotion.position : proxy.transform.position,
                proxyMotion ? proxyMotion.rotation : proxy.transform.rotation,
                out _, out float distance) ? distance : 0f;
        }

        private static void AssertCharm(GameObject weapon, string weaponId, string definitionId)
        {
            Assert.That(MatchesCharm(weapon, definitionId), Is.True, weaponId + "：" + definitionId);
            if (string.IsNullOrEmpty(definitionId)) return;
            Component display = weapon.GetComponentsInChildren(RuntimeType("AccessoryDisplayCtrl"), true)[0];
            Assert.That((string)Field(display, "_hostId"), Is.EqualTo(weaponId));
            Assert.That((string)Field(display, "_mountId"), Is.EqualTo(MountId(weaponId)));
            Assert.That(Property<Transform>(Field(display, "_binding"), "Root"), Is.SameAs(weapon.transform));
            GameObject visual = (GameObject)Field(display, "_visualRoot");
            Component controller = visual.GetComponent(RuntimeType("AccessoryVisualCtrl"));
            Assert.That(controller, Is.Not.Null);
            Assert.That(((Behaviour)controller).enabled, Is.True);
            Assert.That(visual.GetComponent(RuntimeType("TubePathRenderer")), Is.Not.Null);
            Assert.That(visual.GetComponentsInChildren<Renderer>().Length, Is.GreaterThan(0));
            Assert.That(visual.GetComponentsInChildren<Collider>(true), Is.Empty);
            Assert.That(visual.GetComponentsInChildren<Rigidbody>(true), Is.Empty);
        }
    }
}
#endif
