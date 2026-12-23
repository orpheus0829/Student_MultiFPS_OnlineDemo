#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed partial class WeaponCharmTabletPlayModeTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const string PrefabPath = "Assets/Prefabs/UI/Accessories/WeaponCharmTablet.prefab";
        private const string PrefabId = "ui.weapon_charm.tablet";
        private readonly List<Task> _pending = new List<Task>();
        private object _manager;
        private Component _tablet;
        private Component _preview;
        private GameObject _host;
        private GameObject _actor;
        private FieldInfo _initialization;
        private Task _previousInitialization;
        private TaskCompletionSource<bool> _gate;
        private CursorLockMode _previousLockState;
        private bool _previousCursorVisible;
        private bool _previousModalState;
        private bool _previousCameraControl;
        private Dictionary<string, int> _baseline;
        private object _account;
        private object _testStorage;
        private object _previousStorage;
        private FieldInfo _storageField;
        private string _previousAccountId;
        private string _accountId;
        private string _accountDirectory;

        [SetUp]
        public void SetUp()
        {
            _previousLockState = Cursor.lockState;
            _previousCursorVisible = Cursor.visible;
            Type accountType = RuntimeType("AccountDataService");
            _previousAccountId = (string)accountType.GetProperty("ActiveAccountId").GetValue(null);
            _storageField = accountType.GetField("_storage", BindingFlags.NonPublic | BindingFlags.Static);
            _previousStorage = _storageField.GetValue(null);
            _accountDirectory = Path.Combine(Path.GetTempPath(), "GunDemoCharmTabletTests", Guid.NewGuid().ToString("N"));
            _testStorage = Activator.CreateInstance(RuntimeType("LocalAccountDataStorage"), _accountDirectory);
            _storageField.SetValue(null, _testStorage);
            _accountId = "charm.tablet.test." + Guid.NewGuid().ToString("N");
            _account = accountType.GetMethod("ForAccount").Invoke(null, new object[] { _accountId });
            accountType.GetMethod("SetActiveAccountId").Invoke(null, new object[] { _accountId });
            _previousModalState = StaticProperty<bool>("GameplayModalSession", "IsAnyActive");
            _previousCameraControl = StaticProperty<bool>("CameraControlAuthority", "IsControlled");
            _manager = RuntimeType("ResourceMgr").GetProperty("instance",
                BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
            _baseline = null;
            _actor = new GameObject("挂饰平板测试玩家");
            _actor.transform.rotation = Quaternion.Euler(0f, 35f, 0f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            try
            {
                ReleaseGate();
                if (_tablet)
                {
                    Call(_tablet, "CloseImmediately");
                }
                if (_host)
                {
                    Call(_manager, "ReleaseInstance", _host);
                    if (_host)
                    {
                        UnityEngine.Object.DestroyImmediate(_host);
                    }
                }
                float deadline = Time.realtimeSinceStartup + 30f;
                while (HasPendingTasks() && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                _pending.Clear();
                if (_actor)
                {
                    UnityEngine.Object.DestroyImmediate(_actor);
                }
            }
            finally
            {
                try
                {
                    _storageField.SetValue(null, _previousStorage);
                    RuntimeType("AccountDataService").GetMethod("SetActiveAccountId")
                        .Invoke(null, new object[] { _previousAccountId });
                    AccountCache().Remove(_accountId);
                    if (Directory.Exists(_accountDirectory))
                    {
                        Directory.Delete(_accountDirectory, true);
                    }
                }
                finally
                {
                    Cursor.lockState = _previousLockState;
                    Cursor.visible = _previousCursorVisible;
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator OfficialTabletListsSelectableWeaponsAndDragRotatesOnlyThePreview()
        {
            yield return CreateTablet();
            Call(_tablet, "Open", _actor);
            yield return WaitForTask(Property<Task>(_tablet, "LoadingTask"));

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Component prefabTablet = prefab.GetComponent(RuntimeType("WeaponCharmTabletUI"));
            string[] configuredAccessoryIds = (string[])Field(prefabTablet, "_accessoryResourceIds");
            HashSet<string> expectedAccessoryIds = new HashSet<string>(configuredAccessoryIds, StringComparer.Ordinal);
            Assert.That(expectedAccessoryIds.Count, Is.EqualTo(configuredAccessoryIds.Length),
                "正式平板挂件数据列表不能重复登记。");
            Assert.That((string[])Field(_tablet, "_accessoryResourceIds"), Is.EquivalentTo(configuredAccessoryIds));
            IDictionary loadedAccessories = (IDictionary)Field(_tablet, "_accessories");
            Assert.That(loadedAccessories.Keys, Is.EquivalentTo(expectedAccessoryIds));
            List<string> accessoryCardIds = new List<string>();
            IList accessoryCards = (IList)Field(_tablet, "_accessoryCards");
            foreach (object card in accessoryCards)
            {
                string resourceId = Property<string>(card, "ResourceId");
                accessoryCardIds.Add(resourceId);
                if (string.IsNullOrEmpty(resourceId))
                {
                    Assert.That(Property<string>(Field(card, "_nameText"), "text"), Is.EqualTo("无"));
                    continue;
                }
                Assert.That(Property<string>(loadedAccessories[resourceId], "SilhouetteResourceId"), Is.Not.Empty);
                object silhouette = Field(card, "_silhouette");
                Assert.That(Property<Sprite>(silhouette, "sprite"), Is.Not.Null,
                    resourceId + "的剪影必须在 LoadingTask 结束前加载。");
                Assert.That(Property<bool>(silhouette, "enabled"), Is.True);
                Assert.That(Property<Color>(silhouette, "color"),
                    Is.EqualTo((bool)Field(card, "_isSelected") ? Color.black : Color.white));
            }
            expectedAccessoryIds.Add(string.Empty);
            Assert.That(accessoryCardIds, Is.EquivalentTo(expectedAccessoryIds),
                "挂件列表必须包含无选项及正式配置的全部挂件。");
            Assert.That(accessoryCards.Count, Is.EqualTo(configuredAccessoryIds.Length + 1));

            UnityEngine.Object catalog = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
                "Assets/SO/Weapons/Catalog/WeaponCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            IList cards = (IList)Field(_tablet, "_cards");
            HashSet<string> expectedIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in (IEnumerable)Property<object>(catalog, "WeaponResourceIds"))
            {
                if ((bool)Call(catalog, "IsSelectableResourceId", id))
                {
                    expectedIds.Add(id);
                }
            }
            List<string> actualIds = new List<string>();
            foreach (object card in cards)
            {
                actualIds.Add(Property<string>(card, "ResourceId"));
                Assert.That(Property<Sprite>(Field(card, "_silhouette"), "sprite"), Is.Not.Null);
                Assert.That(Property<string>(Field(card, "_nameText"), "text"), Is.Not.Empty);
            }
            Assert.That(actualIds, Is.EquivalentTo(expectedIds));
            Assert.That(cards.Count, Is.GreaterThan(1));
            Assert.That(Property<string>(Field(_tablet, "_status"), "text"), Is.Empty);
            Assert.That(StaticProperty<bool>("GameplayModalSession", "IsAnyActive"), Is.True);
            Assert.That(StaticProperty<bool>("CameraControlAuthority", "IsControlled"), Is.True);

            string selectedId = Property<string>(cards[1], "ResourceId");
            Call(_tablet, "SelectWeapon", selectedId);
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            AssertPreviewMatches(selectedId);
            foreach (object card in cards)
            {
                Color actual = Property<Color>(Field(card, "_background"), "color");
                Color expected = (Color)Field(card,
                    Property<string>(card, "ResourceId") == selectedId ? "_selectedColor" : "_normalColor");
                Assert.That(actual, Is.EqualTo(expected));
            }

            object presentation = Field(_tablet, "_presentation");
            GameObject loadingOverlay = (GameObject)Field(presentation, "_loadingOverlay");
            float openDeadline = Time.realtimeSinceStartup + 5f;
            while ((Property<bool>(presentation, "IsTransitioning") || loadingOverlay.activeInHierarchy) &&
                Time.realtimeSinceStartup < openDeadline)
            {
                yield return null;
            }
            Assert.That(Property<bool>(presentation, "IsTransitioning"), Is.False);
            Assert.That(loadingOverlay.activeInHierarchy, Is.False, "挂点点击前平板加载遮罩必须退出。");
            yield return null;
            Canvas.ForceUpdateCanvases();
            yield return null;
            AssertFullLcdPreview(presentation);
            ClickThroughGraphicRaycaster((Component)cards[0], true);
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            Assert.That(Property<string>(_tablet, "SelectedResourceId"),
                Is.EqualTo(Property<string>(cards[0], "ResourceId")));
            ClickThroughGraphicRaycaster((Component)cards[1], true);
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            Assert.That(Property<string>(_tablet, "SelectedResourceId"), Is.EqualTo(selectedId));
            yield return null;
            IList mountButtons = (IList)Field(_tablet, "_mountButtons");
            IDictionary spheres = (IDictionary)Field(_preview, "_mountSpheres");
            Assert.That(mountButtons.Count, Is.GreaterThan(0));
            Assert.That(spheres.Count, Is.EqualTo(mountButtons.Count));
            foreach (DictionaryEntry item in spheres)
            {
                GameObject sphere = (GameObject)Field(item.Value, "Root");
                Assert.That(sphere.activeInHierarchy, Is.True);
                Assert.That(sphere.layer, Is.EqualTo(31));
                Assert.That(sphere.GetComponentsInChildren<Collider>(true), Is.Empty);
                Renderer[] renderers = sphere.GetComponentsInChildren<Renderer>(true);
                Assert.That(renderers, Is.Not.Empty);
                foreach (Renderer renderer in renderers)
                {
                    Assert.That(renderer.enabled, Is.True);
                    Assert.That(renderer.sharedMaterial, Is.Not.Null);
                    Assert.That(renderer.bounds.size.sqrMagnitude, Is.GreaterThan(0f));
                }
            }
            Component mountButton = (Component)mountButtons[0];
            ClickThroughGraphicRaycaster(mountButton);
            Assert.That(Property<string>(_tablet, "SelectedMountId"),
                Is.EqualTo(Property<string>(mountButton, "MountId")));
            Assert.That((bool)Field(_tablet, "_listExpanded"), Is.True);
            RectTransform accessoryList = (RectTransform)Field(_tablet, "_accessoryListRoot");
            Assert.That(accessoryList.gameObject.activeSelf, Is.True);
            float expandDeadline = Time.realtimeSinceStartup + 1f;
            while ((float)Field(_tablet, "_listProgress") < 1f && Time.realtimeSinceStartup < expandDeadline)
            {
                yield return null;
            }
            Assert.That(accessoryList.anchoredPosition.x, Is.EqualTo(0f).Within(0.01f));
            AssertListColumnGap(presentation, accessoryList);
            Call(_tablet, "Back");
            float collapseDeadline = Time.realtimeSinceStartup + 1f;
            while (accessoryList.gameObject.activeSelf && Time.realtimeSinceStartup < collapseDeadline)
            {
                yield return null;
            }
            Assert.That(accessoryList.gameObject.activeSelf, Is.False);
            Assert.That(Property<string>(_tablet, "SelectedMountId"), Is.Null);
            Assert.That((bool)Field(_tablet, "_listExpanded"), Is.False);
            Assert.That(Property<bool>(presentation, "IsOpen"), Is.True);
            yield return null;

            Transform turntable = (Transform)Field(_preview, "_turntable");
            Quaternion initialRotation = turntable.localRotation;
            Quaternion initialWorldRotation = turntable.rotation;
            Quaternion actorRotation = _actor.transform.rotation;
            Camera camera = (Camera)Field(_preview, "_previewCamera");
            Vector3 cameraPosition = camera.transform.position;
            Quaternion cameraRotation = camera.transform.rotation;
            float nearClip = camera.nearClipPlane;
            float farClip = camera.farClipPlane;
            Vector3 pivotViewport = camera.WorldToViewportPoint(turntable.position);
            Transform weaponRoot = Property<Transform>(_preview, "WeaponRoot");
            Vector3 turntablePosition = turntable.position;
            Vector3 meshCenter = ((Bounds)Field(_preview, "_weaponBounds")).center;
            Assert.That(meshCenter.magnitude, Is.LessThan(0.001f), "枪械网格必须以展示台为旋转中心。");
            Vector3 centeredPointInWeapon = weaponRoot.InverseTransformPoint(turntable.TransformPoint(meshCenter));
            Vector3 weaponLocalPosition = weaponRoot.localPosition;
            AssertPreviewGeometry(selectedId);
            Type eventType = Type.GetType("UnityEngine.EventSystems.PointerEventData, UnityEngine.UI");
            Assert.That(eventType, Is.Not.Null);
            object drag = Activator.CreateInstance(eventType, new object[] { null });
            Vector2 dragDelta = new Vector2(125f, -55f);
            float dragSpeed = (float)Field(_preview, "_dragSpeed");
            eventType.GetProperty("delta").SetValue(drag, dragDelta);
            Call(_preview, "OnBeginDrag", drag);
            Call(_preview, "OnDrag", drag);
            Assert.That(Quaternion.Angle(turntable.localRotation, initialRotation), Is.GreaterThan(5f));
            Quaternion expectedRotation = Quaternion.AngleAxis(dragDelta.y * dragSpeed, camera.transform.right) *
                Quaternion.AngleAxis(-dragDelta.x * dragSpeed, camera.transform.up) * initialWorldRotation;
            Assert.That(Quaternion.Angle(turntable.rotation, expectedRotation), Is.LessThan(0.05f),
                "拖拽应沿相机屏幕轴以鼠标同方向旋转枪械。");
            Assert.That(Quaternion.Angle(_actor.transform.rotation, actorRotation), Is.LessThan(0.001f));

            dragDelta = new Vector2(40f, 0f);
            eventType.GetProperty("delta").SetValue(drag, dragDelta);
            float totalRotation = 0f;
            for (int i = 0; i < 36; i++)
            {
                Quaternion previousRotation = turntable.localRotation;
                expectedRotation = Quaternion.AngleAxis(dragDelta.y * dragSpeed, camera.transform.right) *
                    Quaternion.AngleAxis(-dragDelta.x * dragSpeed, camera.transform.up) * turntable.rotation;
                Call(_preview, "OnDrag", drag);
                Assert.That(Quaternion.Angle(turntable.rotation, expectedRotation), Is.LessThan(0.05f),
                    "连续拖拽应始终沿相机屏幕轴同方向旋转枪械。");
                totalRotation += Quaternion.Angle(previousRotation, turntable.localRotation);
                yield return null;
                Assert.That(Vector3.Distance(turntable.position, turntablePosition), Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(weaponRoot.localPosition, weaponLocalPosition), Is.LessThan(0.001f));
                Vector3 rotatedCenter = weaponRoot.TransformPoint(centeredPointInWeapon);
                Assert.That(Vector3.Distance(rotatedCenter, turntablePosition), Is.LessThan(0.002f));
                Vector3 viewportCenter = camera.WorldToViewportPoint(rotatedCenter);
                Assert.That(Vector3.Distance(viewportCenter, pivotViewport), Is.LessThan(0.002f),
                    "拖拽旋转不能移动枪械中心在屏幕上的位置。");
                Assert.That(Vector3.Distance(camera.transform.position, cameraPosition), Is.LessThan(0.001f),
                    "拖拽旋转不能移动预览相机或改变观察距离。");
                Assert.That(Quaternion.Angle(camera.transform.rotation, cameraRotation), Is.LessThan(0.001f));
                Assert.That(camera.nearClipPlane, Is.EqualTo(nearClip).Within(0.0001f));
                Assert.That(camera.farClipPlane, Is.EqualTo(farClip).Within(0.0001f));
            }
            Assert.That(totalRotation, Is.GreaterThanOrEqualTo(360f));

            GameObject stage = (GameObject)Field(_preview, "_stageRoot");
            Assert.That(stage.transform.parent, Is.Null);
            Assert.That(Vector3.Distance(stage.transform.position, Vector3.one * 5000f), Is.LessThan(0.01f));
            Assert.That(camera.cullingMask, Is.EqualTo(1 << 31));
            Assert.That(camera.targetTexture, Is.Not.Null);
            Assert.That(Property<Texture>(Field(_preview, "_image"), "texture"), Is.SameAs(camera.targetTexture));
        }

        [UnityTest]
        public IEnumerator DynamicFramingKeepsAllSelectableWeaponsVisibleWhenPreviewHeightChanges()
        {
            const string replacementId = "character.accessory.medallion.data";
            UnityEngine.Object catalog = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
                "Assets/SO/Weapons/Catalog/WeaponCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            List<string> weaponIds = new List<string>();
            foreach (string resourceId in (IEnumerable)Property<object>(catalog, "WeaponResourceIds"))
            {
                if ((bool)Call(catalog, "IsSelectableResourceId", resourceId))
                {
                    weaponIds.Add(resourceId);
                }
            }
            Assert.That(weaponIds, Is.Not.Empty);
            yield return CreateTablet();
            Call(_tablet, "Open", _actor);
            yield return WaitForTask(Property<Task>(_tablet, "LoadingTask"));

            foreach (string weaponId in weaponIds)
            {
                Call(_tablet, "SelectWeapon", weaponId);
                yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
                Assert.That(Property<string>(_tablet, "SelectedResourceId"), Is.EqualTo(weaponId));
                AssertPreviewGeometry(weaponId);

                string hostId = weaponId.Substring("weapon.".Length, weaponId.Length - "weapon.".Length - ".data".Length);
                string mountId = FirstMountId(hostId);
                Call(_tablet, "SelectMount", mountId);
                Call(_tablet, "SelectAccessory", string.Empty);
                yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
                yield return WaitForLayout();
                RectTransform image = (RectTransform)Field(_preview, "_framingArea");
                float emptyHeight = image.rect.height;
                AssertPreviewGeometry(weaponId);

                Call(_tablet, "SelectAccessory", replacementId);
                yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
                yield return WaitForLayout();
                float reducedHeight = image.rect.height;
                Assert.That(reducedHeight, Is.LessThan(emptyHeight - 0.5f),
                    weaponId + "显示挂件简介后，预览区域应缩短。");
                AssertPreviewGeometry(weaponId);

                Call(_tablet, "SelectAccessory", string.Empty);
                yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
                yield return WaitForLayout();
                Assert.That(image.rect.height, Is.EqualTo(emptyHeight).Within(0.5f),
                    weaponId + "移除挂件简介后，预览区域高度应恢复。");
                AssertPreviewGeometry(weaponId);
            }
        }

        private IEnumerator WaitForLayout()
        {
            float deadline = Time.realtimeSinceStartup + 2f;
            while (!LayoutAnimationsAreSettled() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(LayoutAnimationsAreSettled(), Is.True, "挂件列表和简介动画应在检查最终布局前完成。");
            for (int i = 0; i < 3; i++)
            {
                yield return null;
            }
            Canvas.ForceUpdateCanvases();
            yield return null;
        }

        private bool LayoutAnimationsAreSettled()
        {
            float listTarget = (bool)Field(_tablet, "_listExpanded") ? 1f : 0f;
            float calloutTarget = (bool)Field(_tablet, "_calloutVisible") ? 1f : 0f;
            return Mathf.Abs((float)Field(_tablet, "_listProgress") - listTarget) < 0.0001f &&
                Mathf.Abs((float)Field(_tablet, "_calloutProgress") - calloutTarget) < 0.0001f;
        }

        private void AssertListColumnGap(object presentation, RectTransform accessoryList)
        {
            RectTransform screen = Property<RectTransform>(presentation, "ScreenContentRoot");
            RectTransform weaponList = null;
            foreach (RectTransform rect in _host.GetComponentsInChildren<RectTransform>(true))
            {
                if (rect.name == "WeaponList")
                {
                    weaponList = rect;
                    break;
                }
            }
            Assert.That(weaponList, Is.Not.Null);
            float weaponRight = screen.InverseTransformPoint(weaponList.TransformPoint(
                new Vector3(weaponList.rect.xMax, weaponList.rect.center.y, 0f))).x;
            float accessoryLeft = screen.InverseTransformPoint(accessoryList.TransformPoint(
                new Vector3(accessoryList.rect.xMin, accessoryList.rect.center.y, 0f))).x;
            Assert.That(accessoryLeft - weaponRight, Is.EqualTo(4f).Within(0.5f),
                "枪械与挂件两列应以紧邻的四像素间隙排列。");
        }

        private IEnumerator WaitForTabletReady()
        {
            object presentation = Field(_tablet, "_presentation");
            GameObject overlay = (GameObject)Field(presentation, "_loadingOverlay");
            float deadline = Time.realtimeSinceStartup + 5f;
            while ((overlay.activeInHierarchy || Field(presentation, "_motionRoutine") != null ||
                Property<bool>(presentation, "IsTransitioning")) && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(overlay.activeInHierarchy, Is.False, "操作前加载遮罩必须退出。");
            Assert.That(Field(presentation, "_motionRoutine"), Is.Null, "操作前平板展开动画必须结束。");
            Assert.That(Property<bool>(presentation, "IsTransitioning"), Is.False);
        }

        private void AssertPreviewGeometry(string weaponId)
        {
            Camera camera = (Camera)Field(_preview, "_previewCamera");
            Transform weaponRoot = Property<Transform>(_preview, "WeaponRoot");
            Assert.That(weaponRoot, Is.Not.Null);
            List<Vector3> points = CollectMeshPoints(weaponRoot);
            Assert.That(points.Count, Is.GreaterThan(0), weaponId + "必须有可测量的枪械网格。");
            RectTransform framingArea = (RectTransform)Field(_preview, "_framingArea");
            RectTransform image = (RectTransform)((Component)Field(_preview, "_image")).transform;
            Vector3[] corners = new Vector3[4];
            framingArea.GetWorldCorners(corners);
            Vector2 min = Vector2.one * float.PositiveInfinity;
            Vector2 max = Vector2.one * float.NegativeInfinity;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 local = image.InverseTransformPoint(corners[i]);
                Vector2 normalized = new Vector2((local.x - image.rect.xMin) / image.rect.width,
                    (local.y - image.rect.yMin) / image.rect.height);
                min = Vector2.Min(min, normalized);
                max = Vector2.Max(max, normalized);
            }
            Rect viewportArea = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            Assert.That(viewportArea.width, Is.GreaterThan(0f));
            Assert.That(viewportArea.height, Is.GreaterThan(0f));
            Rect occupiedArea = AssertPointsWithinViewport(camera, points, viewportArea, weaponId + "枪械网格");
            IList accessoryDisplays = (IList)Field(_preview, "_accessoryDisplays");
            foreach (Component display in accessoryDisplays)
            {
                List<Vector3> accessoryPoints = CollectMeshPoints(display.transform);
                Assert.That(accessoryPoints.Count, Is.GreaterThan(0), weaponId + "挂件必须有可测量的网格。");
                AssertPointsWithinViewport(camera, accessoryPoints, new Rect(0f, 0f, 1f, 1f), weaponId + "挂件网格");
            }
            if (accessoryDisplays.Count == 0)
            {
                float width = occupiedArea.width / viewportArea.width;
                float height = occupiedArea.height / viewportArea.height;
                Assert.That(Mathf.Max(width, height), Is.GreaterThan(0.88f),
                    weaponId + "无挂件时动态取景应让枪械在至少一个轴向占据主要取景区域。");
            }
        }

        private static Rect AssertPointsWithinViewport(Camera camera, List<Vector3> points, Rect area, string label)
        {
            Vector2 min = Vector2.one * float.PositiveInfinity;
            Vector2 max = Vector2.one * float.NegativeInfinity;
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 viewport = camera.WorldToViewportPoint(points[i]);
                Assert.That(viewport.z, Is.GreaterThan(camera.nearClipPlane), label + "不能越过近裁剪面。");
                Assert.That(viewport.z, Is.LessThan(camera.farClipPlane), label + "不能越过远裁剪面。");
                Assert.That(viewport.x, Is.InRange(area.xMin - 0.01f, area.xMax + 0.01f), label + "必须完整位于水平区域内。");
                Assert.That(viewport.y, Is.InRange(area.yMin - 0.01f, area.yMax + 0.01f), label + "必须完整位于垂直区域内。");
                min = Vector2.Min(min, new Vector2(viewport.x, viewport.y));
                max = Vector2.Max(max, new Vector2(viewport.x, viewport.y));
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private void AssertFullLcdPreview(object presentation)
        {
            RectTransform screen = Property<RectTransform>(presentation, "ScreenContentRoot");
            RectTransform image = (RectTransform)((Component)Field(_preview, "_image")).transform;
            Assert.That(image.parent, Is.SameAs(screen));
            Assert.That(image.GetSiblingIndex(), Is.EqualTo(0), "预览渲染图必须位于所有操作界面的下方。");
            Assert.That(image.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(image.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(image.offsetMin.magnitude, Is.LessThan(0.01f));
            Assert.That(image.offsetMax.magnitude, Is.LessThan(0.01f));
            Vector3[] screenCorners = new Vector3[4];
            Vector3[] imageCorners = new Vector3[4];
            screen.GetWorldCorners(screenCorners);
            image.GetWorldCorners(imageCorners);
            for (int i = 0; i < screenCorners.Length; i++)
            {
                Assert.That(Vector3.Distance(screenCorners[i], imageCorners[i]), Is.LessThan(0.01f));
            }
            Camera camera = (Camera)Field(_preview, "_previewCamera");
            Assert.That(camera.backgroundColor, Is.EqualTo(Color.black));
            Transform screenBackground = null;
            foreach (Transform child in _host.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == "ScreenBackground")
                {
                    screenBackground = child;
                    break;
                }
            }
            Assert.That(screenBackground, Is.Not.Null);
            Type imageType = Type.GetType("UnityEngine.UI.Image, UnityEngine.UI");
            Assert.That(imageType, Is.Not.Null);
            Component background = screenBackground.GetComponent(imageType);
            Assert.That(background, Is.Not.Null);
            Assert.That(Property<Color>(background, "color"), Is.EqualTo(Color.black));
        }

        private static List<Vector3> CollectMeshPoints(Transform root)
        {
            List<Vector3> points = new List<Vector3>();
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
                {
                    continue;
                }
                if (renderer is SkinnedMeshRenderer skinned && skinned.sharedMesh)
                {
                    Mesh baked = new Mesh();
                    try
                    {
                        skinned.BakeMesh(baked, false);
                        CollectSurfacePoints(baked, renderer.transform, points);
                    }
                    finally
                    {
                        UnityEngine.Object.Destroy(baked);
                    }
                    continue;
                }
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh)
                {
                    continue;
                }
                CollectSurfacePoints(filter.sharedMesh, filter.transform, points);
            }
            return points;
        }

        private static void CollectSurfacePoints(Mesh mesh, Transform transform, List<Vector3> points)
        {
            using (Mesh.MeshDataArray meshes = MeshUtility.AcquireReadOnlyMeshData(mesh))
            using (NativeArray<Vector3> vertices = new NativeArray<Vector3>(meshes[0].vertexCount, Allocator.Temp))
            {
                Mesh.MeshData meshData = meshes[0];
                meshData.GetVertices(vertices);
                HashSet<int> surfaceVertices = new HashSet<int>();
                for (int submesh = 0; submesh < meshData.subMeshCount; submesh++)
                {
                    UnityEngine.Rendering.SubMeshDescriptor descriptor = meshData.GetSubMesh(submesh);
                    if (descriptor.topology != MeshTopology.Triangles)
                    {
                        continue;
                    }
                    using (NativeArray<int> indices = new NativeArray<int>(descriptor.indexCount, Allocator.Temp))
                    {
                        meshData.GetIndices(indices, submesh);
                        for (int i = 0; i + 2 < indices.Length; i += 3)
                        {
                            int first = indices[i];
                            int second = indices[i + 1];
                            int third = indices[i + 2];
                            Vector3 edgeA = vertices[second] - vertices[first];
                            Vector3 edgeB = vertices[third] - vertices[first];
                            if (Vector3.Cross(edgeA, edgeB).sqrMagnitude <= 1e-16f)
                            {
                                continue;
                            }
                            surfaceVertices.Add(first);
                            surfaceVertices.Add(second);
                            surfaceVertices.Add(third);
                        }
                    }
                }
                foreach (int index in surfaceVertices)
                {
                    points.Add(transform.TransformPoint(vertices[index]));
                }
            }
        }

        [UnityTest]
        public IEnumerator RapidSelectionsKeepTheLastWeaponAndClosingReleasesPendingPreview()
        {
            yield return CreateTablet();
            Call(_tablet, "Open", _actor);
            yield return WaitForTask(Property<Task>(_tablet, "LoadingTask"));
            IList cards = (IList)Field(_tablet, "_cards");
            Assert.That(cards.Count, Is.GreaterThan(2));
            string firstId = Property<string>(cards[1], "ResourceId");
            string lastId = Property<string>(cards[2], "ResourceId");
            yield return HoldResourceLoads();
            Call(_tablet, "SelectWeapon", firstId);
            Task firstLoad = Property<Task>(_tablet, "PreviewTask");
            _pending.Add(firstLoad);
            Call(_tablet, "SelectWeapon", lastId);
            Task lastLoad = Property<Task>(_tablet, "PreviewTask");
            _pending.Add(lastLoad);
            Assert.That(lastLoad.IsCompleted, Is.False);
            ReleaseGate();
            yield return WaitForTask(firstLoad);
            yield return WaitForTask(lastLoad);
            AssertPreviewMatches(lastId);

            GameObject stage = (GameObject)Field(_preview, "_stageRoot");
            RenderTexture texture = (RenderTexture)Field(_preview, "_texture");
            Assert.That(texture, Is.Not.Null);
            yield return HoldResourceLoads();
            Call(_tablet, "SelectWeapon", firstId);
            Task pendingPreview = Property<Task>(_tablet, "PreviewTask");
            _pending.Add(pendingPreview);
            Assert.That(pendingPreview.IsCompleted, Is.False);
            Call(_tablet, "Close");
            ReleaseGate();
            yield return WaitForTask(pendingPreview);
            yield return WaitForClosed();
            Assert.That(!stage, Is.True, "关闭平板后独立展示台必须销毁。");
            Assert.That(!texture, Is.True, "关闭平板后旧预览纹理必须销毁。");
            AssertSessionReleased();
        }

        [UnityTest]
        public IEnumerator ClosingDuringCatalogLoadDoesNotResurrectTheModalOrDetachedStage()
        {
            yield return CreateTablet();
            yield return HoldResourceLoads();
            Call(_tablet, "Open", _actor);
            Task loading = Property<Task>(_tablet, "LoadingTask");
            _pending.Add(loading);
            GameObject stage = (GameObject)Field(_preview, "_stageRoot");
            Assert.That(loading.IsCompleted, Is.False);
            Assert.That(StaticProperty<bool>("GameplayModalSession", "IsAnyActive"), Is.True);
            Call(_tablet, "CloseImmediately");
            ReleaseGate();
            yield return WaitForTask(loading);
            yield return WaitForClosed();
            Assert.That(!stage, Is.True, "加载中关闭也必须销毁展示台，不能在加载完成后重建。");
            AssertSessionReleased();
        }

        [UnityTest]
        public IEnumerator EquippedCalloutSlidesAsAGroupAndCanReverseWithoutLeavingCanceledContent()
        {
            const string firstId = "character.accessory.medallion.data";
            const string reopenedId = "character.accessory.c4_pocket.data";
            yield return CreateTablet();
            Call(_tablet, "Open", _actor);
            yield return WaitForTask(Property<Task>(_tablet, "LoadingTask"));
            Call(_tablet, "SelectWeapon", "weapon.ak.data");
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            Call(_tablet, "SelectMount", FirstMountId("ak"));
            Call(_tablet, "SelectAccessory", string.Empty);
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            yield return WaitForTabletReady();
            yield return WaitForLayout();

            GameObject root = (GameObject)Field(_tablet, "_equippedCallout");
            RectTransform callout = (RectTransform)root.transform;
            RectTransform panel = (RectTransform)Field(_tablet, "_previewPanel");
            RectTransform framingArea = (RectTransform)Field(_preview, "_framingArea");
            Component description = (Component)Field(_tablet, "_equippedDescription");
            Component name = (Component)Field(_tablet, "_equippedName");
            RectTransform rule = (RectTransform)Field(_tablet, "_equippedRule");
            Assert.That(root.activeSelf, Is.False);
            float emptyHeight = framingArea.rect.height;

            Call(_tablet, "SelectAccessory", firstId);
            _pending.Add(Property<Task>(_tablet, "PreviewTask"));
            Assert.That(root.activeSelf, Is.True, "入场开始时应先保留简介层级供动画显示。");
            Assert.That((bool)Field(_tablet, "_calloutVisible"), Is.True);
            Assert.That((float)Field(_tablet, "_calloutProgress"), Is.LessThan(1f));
            Vector3 startPosition = panel.InverseTransformPoint(callout.position);
            Vector3 startRule = panel.InverseTransformPoint(rule.position);
            Vector3 startName = panel.InverseTransformPoint(name.transform.position);
            Vector3 startDescription = panel.InverseTransformPoint(description.transform.position);
            float deadline = Time.realtimeSinceStartup + 2f;
            while ((float)Field(_tablet, "_calloutProgress") < 0.45f && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            float entryProgress = (float)Field(_tablet, "_calloutProgress");
            Assert.That(entryProgress, Is.InRange(0.45f, 0.9999f), "应能观察到入场中途的简介。");
            Vector3 entryPosition = panel.InverseTransformPoint(callout.position);
            float upwardTravel = entryPosition.y - startPosition.y;
            Assert.That(upwardTravel, Is.GreaterThan(1f), "简介整体应从下向上弹入。");
            Assert.That(entryPosition.x, Is.EqualTo(startPosition.x).Within(0.01f));
            Assert.That(panel.InverseTransformPoint(rule.position).y - startRule.y,
                Is.EqualTo(upwardTravel).Within(0.1f), "黄线应随整个简介共同上移。");
            Assert.That(panel.InverseTransformPoint(name.transform.position).y - startName.y,
                Is.EqualTo(upwardTravel).Within(0.1f), "名称应随整个简介共同上移。");
            Assert.That(panel.InverseTransformPoint(description.transform.position).y - startDescription.y,
                Is.EqualTo(upwardTravel).Within(0.1f), "正文应随整个简介共同上移。");
            Assert.That(framingArea.rect.height, Is.LessThan(emptyHeight));
            string retainedDescription = Property<string>(description, "text");
            Assert.That(retainedDescription, Is.Not.Empty);
            float intermediateHeight = framingArea.rect.height;

            Call(_tablet, "SelectAccessory", string.Empty);
            _pending.Add(Property<Task>(_tablet, "PreviewTask"));
            Assert.That((bool)Field(_tablet, "_calloutVisible"), Is.False);
            Assert.That(root.activeSelf, Is.True, "取消入场时不能立即隐藏简介。");
            Assert.That(Property<string>(description, "text"), Is.EqualTo(retainedDescription),
                "退出完成前应保留原简介正文。");
            deadline = Time.realtimeSinceStartup + 2f;
            while ((float)Field(_tablet, "_calloutProgress") >= entryProgress && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(panel.InverseTransformPoint(callout.position).y, Is.LessThan(entryPosition.y),
                "中途取消应向下收起。");
            Assert.That(framingArea.rect.height, Is.GreaterThan(intermediateHeight));
            yield return WaitForLayout();
            Assert.That(root.activeSelf, Is.False, "退出完成后才应隐藏简介。");
            Assert.That(Property<string>(description, "text"), Is.Empty);
            Assert.That((float)Field(_tablet, "_calloutProgress"), Is.Zero);
            Assert.That(framingArea.rect.height, Is.EqualTo(emptyHeight).Within(0.5f));

            Call(_tablet, "SelectAccessory", firstId);
            _pending.Add(Property<Task>(_tablet, "PreviewTask"));
            yield return null;
            Call(_tablet, "SelectAccessory", string.Empty);
            _pending.Add(Property<Task>(_tablet, "PreviewTask"));
            Call(_tablet, "SelectAccessory", reopenedId);
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            yield return WaitForLayout();
            Assert.That(root.activeSelf, Is.True);
            Assert.That((bool)Field(_tablet, "_calloutVisible"), Is.True);
            Assert.That((float)Field(_tablet, "_calloutProgress"), Is.EqualTo(1f));
            AssertAccessorySelection(reopenedId);
            object reopenedDefinition = ((IDictionary)Field(_tablet, "_accessories"))[reopenedId];
            Assert.That(Property<string>(description, "text"), Is.EqualTo(Property<string>(reopenedDefinition, "Description")));
            Assert.That(Property<string>(name, "text"), Is.EqualTo(Property<string>(reopenedDefinition, "DisplayName")));
            Vector3 stablePosition = callout.anchoredPosition;
            yield return null;
            yield return null;
            Assert.That(root.activeSelf, Is.True, "取消后重开的简介不能被旧退出状态再次隐藏。");
            Assert.That(Vector3.Distance(callout.anchoredPosition, stablePosition), Is.LessThan(0.01f));

            Call(_tablet, "SelectAccessory", string.Empty);
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            yield return WaitForLayout();
            Assert.That(root.activeSelf, Is.False);
            Assert.That(Property<string>(description, "text"), Is.Empty);
        }

        [UnityTest]
        public IEnumerator CharmDraftSupportsNoneAndRevertingWithoutChangingTheAccountOrStorage()
        {
            const string originalId = "character.accessory.c4_pocket.data";
            const string replacementId = "character.accessory.medallion.data";
            string mountId = FirstMountId("ak");
            SeedEquipment("ak", mountId, originalId);
            string originalAccount = JsonUtility.ToJson(Property<object>(_account, "Accessories"));
            string originalStorage = ReadStoredAccount();
            yield return CreateTablet();
            Call(_tablet, "Open", _actor);
            yield return WaitForTask(Property<Task>(_tablet, "LoadingTask"));
            Call(_tablet, "SelectWeapon", "weapon.ak.data");
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            Call(_tablet, "SelectMount", mountId);
            Assert.That(Property<string>(_tablet, "SelectedMountId"), Is.EqualTo(mountId));
            IList choices = (IList)Field(_tablet, "_accessoryCards");
            Assert.That(choices.Count, Is.GreaterThan(1));
            Assert.That(Property<string>(choices[0], "ResourceId"), Is.Empty);
            Assert.That(Property<string>(Field(choices[0], "_nameText"), "text"), Is.EqualTo("无"));
            AssertAccessorySelection(originalId);

            yield return WaitForTabletReady();
            yield return WaitForLayout();
            ClickThroughGraphicRaycaster((Component)choices[0], true);
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            yield return WaitForLayout();
            RectTransform previewImage = (RectTransform)Field(_preview, "_framingArea");
            RectTransform equippedRule = (RectTransform)Field(_tablet, "_equippedRule");
            float emptyImageHeight = previewImage.rect.height;
            float emptyRuleY = equippedRule.offsetMin.y;
            object description = Field(_tablet, "_equippedDescription");
            Assert.That(Property<string>(description, "text"), Is.Empty);

            Call(_tablet, "SelectAccessory", replacementId);
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            yield return WaitForLayout();
            Assert.That(Property<bool>(_tablet, "HasUnsavedChanges"), Is.True);
            AssertAccessorySelection(replacementId);
            Component saveButton = (Component)Field(_tablet, "_saveButton");
            Assert.That(saveButton.gameObject.activeSelf, Is.True);
            object definition = ((IDictionary)Field(_tablet, "_accessories"))[replacementId];
            Assert.That(Property<string>(description, "text"), Is.EqualTo(Property<string>(definition, "Description")));
            Assert.That(Property<int>(description, "maxVisibleLines"), Is.EqualTo(3));
            Assert.That(Property<object>(description, "overflowMode").ToString(), Is.EqualTo("Ellipsis"));
            Assert.That(Property<object>(description, "horizontalAlignment").ToString(), Is.EqualTo("Left"));
            RectTransform descriptionRect = (RectTransform)((Component)description).transform;
            Assert.That(descriptionRect.anchorMin.x, Is.EqualTo(0.6f).Within(0.001f));
            Assert.That(descriptionRect.anchorMax.x, Is.EqualTo(1f).Within(0.001f));
            object textInfo = Property<object>(description, "textInfo");
            int descriptionLineCount = Mathf.Clamp((int)Field(textInfo, "lineCount"), 1, 3);
            Assert.That(previewImage.rect.height, Is.LessThan(emptyImageHeight),
                "显示挂件简介时，枪械预览可见高度应缩小。");
            Assert.That(equippedRule.offsetMin.y, Is.GreaterThan(emptyRuleY));
            float descriptionLineHeight = (float)Field(_tablet, "_descriptionLineHeight");
            Assert.That(emptyImageHeight - previewImage.rect.height,
                Is.EqualTo(104f + descriptionLineCount * descriptionLineHeight).Within(1f),
                "首次显示挂件简介时应同时保留底部操作区和简介高度。");
            Assert.That(equippedRule.offsetMin.y - emptyRuleY,
                Is.EqualTo(descriptionLineCount * descriptionLineHeight + 8f).Within(1f));
            RectTransform saveRect = (RectTransform)saveButton.transform;
            RectTransform previewPanel = (RectTransform)Field(_tablet, "_previewPanel");
            Vector3 saveCenter = previewPanel.InverseTransformPoint(saveRect.TransformPoint(saveRect.rect.center));
            Vector3 saveRight = previewPanel.InverseTransformPoint(saveRect.TransformPoint(
                new Vector3(saveRect.rect.xMax, saveRect.rect.center.y, 0f)));
            Vector3 descriptionLeft = previewPanel.InverseTransformPoint(descriptionRect.TransformPoint(
                new Vector3(descriptionRect.rect.xMin, descriptionRect.rect.center.y, 0f)));
            Vector3 descriptionCenter = previewPanel.InverseTransformPoint(descriptionRect.TransformPoint(descriptionRect.rect.center));
            Vector3 ruleBottom = previewPanel.InverseTransformPoint(equippedRule.TransformPoint(
                new Vector3(equippedRule.rect.center.x, equippedRule.rect.yMin, 0f)));
            Assert.That(saveRight.x, Is.EqualTo(descriptionLeft.x - 12f).Within(0.1f),
                "保存按钮应贴在简介左侧并保留十二像素间距。");
            Assert.That(saveCenter.y, Is.EqualTo(descriptionCenter.y).Within(0.1f),
                "保存按钮应与简介纵向居中。");
            Vector3 descriptionTopWorld = descriptionRect.TransformPoint(
                new Vector3(descriptionRect.rect.center.x, descriptionRect.rect.yMax, 0f));
            Vector3 ruleBottomWorld = equippedRule.TransformPoint(
                new Vector3(equippedRule.rect.center.x, equippedRule.rect.yMin, 0f));
            Assert.That(descriptionTopWorld.y, Is.LessThan(ruleBottomWorld.y), "挂件简介顶部应在黄线下方。");
            Vector3 descriptionTop = previewPanel.InverseTransformPoint(descriptionTopWorld);
            Assert.That(descriptionTop.y, Is.LessThan(ruleBottom.y), "挂件简介顶部应在黄线下方。");
            Call(_tablet, "SelectAccessory", string.Empty);
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            yield return WaitForLayout();
            AssertAccessorySelection(string.Empty);
            Assert.That(Property<string>(description, "text"), Is.Empty);
            Assert.That(previewImage.rect.height, Is.EqualTo(emptyImageHeight).Within(0.5f),
                "移除挂件简介后，枪械预览应恢复原有高度。");
            Assert.That(equippedRule.offsetMin.y, Is.EqualTo(emptyRuleY).Within(0.1f));
            Assert.That((IList)Field(_preview, "_accessoryDisplays"), Is.Empty);
            Assert.That(Property<bool>(_tablet, "HasUnsavedChanges"), Is.True);
            Assert.That(saveButton.gameObject.activeSelf, Is.True, "卸下挂件后仍应能保存更改。");
            Vector3 emptySaveCenter = previewPanel.InverseTransformPoint(saveRect.TransformPoint(saveRect.rect.center));
            Assert.That(emptySaveCenter.x, Is.EqualTo(previewPanel.rect.center.x).Within(0.1f));
            Assert.That(emptySaveCenter.y, Is.EqualTo(previewPanel.rect.yMin + 36f).Within(0.1f),
                "没有简介时保存按钮应回到预览底部中央。");
            Call(_tablet, "SelectAccessory", originalId);
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            Assert.That(Property<bool>(_tablet, "HasUnsavedChanges"), Is.False);
            Assert.That(((Component)Field(_tablet, "_saveButton")).gameObject.activeSelf, Is.False);

            Call(_tablet, "SelectAccessory", replacementId);
            _pending.Add(Property<Task>(_tablet, "PreviewTask"));
            Call(_tablet, "SelectWeapon", "weapon.m1911.data");
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            Assert.That(Property<bool>(_tablet, "HasUnsavedChanges"), Is.False);
            Call(_tablet, "SelectWeapon", "weapon.ak.data");
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            Call(_tablet, "SelectMount", mountId);
            AssertAccessorySelection(originalId);
            Call(_tablet, "SelectAccessory", replacementId);
            _pending.Add(Property<Task>(_tablet, "PreviewTask"));
            Call(_tablet, "Back");
            Assert.That(Property<bool>(_tablet, "HasUnsavedChanges"), Is.False);
            RectTransform accessoryList = (RectTransform)Field(_tablet, "_accessoryListRoot");
            float collapseDeadline = Time.realtimeSinceStartup + 1f;
            while (accessoryList.gameObject.activeSelf && Time.realtimeSinceStartup < collapseDeadline)
            {
                yield return null;
            }
            Assert.That(accessoryList.anchoredPosition.x, Is.LessThan(0f));
            Assert.That(accessoryList.gameObject.activeSelf, Is.False);
            Assert.That(JsonUtility.ToJson(Property<object>(_account, "Accessories")), Is.EqualTo(originalAccount));
            Assert.That(ReadStoredAccount(), Is.EqualTo(originalStorage));
            Call(_tablet, "SelectMount", mountId);
            Call(_tablet, "SelectAccessory", replacementId);
            Task canceledPreview = Property<Task>(_tablet, "PreviewTask");
            _pending.Add(canceledPreview);
            Call(_tablet, "CloseImmediately");
            yield return WaitForTask(canceledPreview);
            yield return WaitForClosed();
            Assert.That(JsonUtility.ToJson(Property<object>(_account, "Accessories")), Is.EqualTo(originalAccount));
            Assert.That(ReadStoredAccount(), Is.EqualTo(originalStorage));
        }

        [UnityTest]
        public IEnumerator SavingCharmOrNonePersistsOnlyTheSelectedWeaponAndSurvivesReopening()
        {
            const string originalId = "character.accessory.c4_pocket.data";
            const string replacementId = "character.accessory.medallion.data";
            string mountId = FirstMountId("ak");
            SeedEquipment("ak", mountId, originalId);
            SeedEquipment("m1911", FirstMountId("m1911"), originalId);
            yield return CreateTablet();
            Call(_tablet, "Open", _actor);
            yield return WaitForTask(Property<Task>(_tablet, "LoadingTask"));
            Call(_tablet, "SelectWeapon", "weapon.ak.data");
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            Call(_tablet, "SelectMount", mountId);
            Call(_tablet, "SelectAccessory", replacementId);
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            yield return WaitForTabletReady();
            yield return WaitForLayout();
            ClickThroughGraphicRaycaster((Component)Field(_tablet, "_saveButton"), true);
            Assert.That(Property<bool>(_tablet, "HasUnsavedChanges"), Is.False);
            AssertEquipped("ak", replacementId);
            AssertEquipped("m1911", originalId);
            Call(_tablet, "CloseImmediately");
            yield return WaitForClosed();

            AccountCache().Remove(_accountId);
            _account = RuntimeType("AccountDataService").GetMethod("ForAccount")
                .Invoke(null, new object[] { _accountId });
            AssertEquipped("ak", replacementId);
            yield return CreateTablet();
            Call(_tablet, "Open", _actor);
            yield return WaitForTask(Property<Task>(_tablet, "LoadingTask"));
            Call(_tablet, "SelectWeapon", "weapon.ak.data");
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            Call(_tablet, "SelectMount", mountId);
            AssertAccessorySelection(replacementId);
            Call(_tablet, "SelectAccessory", string.Empty);
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            yield return WaitForTabletReady();
            yield return WaitForLayout();
            ClickThroughGraphicRaycaster((Component)Field(_tablet, "_saveButton"), true);
            Assert.That(Property<bool>(_tablet, "HasUnsavedChanges"), Is.False);
            AssertEquipped("ak", string.Empty);
            AssertEquipped("m1911", originalId);
            Call(_tablet, "CloseImmediately");
            yield return WaitForClosed();
            AccountCache().Remove(_accountId);
            _account = RuntimeType("AccountDataService").GetMethod("ForAccount")
                .Invoke(null, new object[] { _accountId });
            AssertEquipped("ak", string.Empty);
            AssertEquipped("m1911", originalId);
        }

        private static string FirstMountId(string hostId)
        {
            UnityEngine.Object settings = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
                "Assets/SO/Accessories/SharedMountSettings.asset");
            Assert.That(settings, Is.Not.Null);
            IList mounts = (IList)Call(settings, "GetHostSlots", hostId);
            Assert.That(mounts.Count, Is.GreaterThan(0));
            return Property<string>(mounts[0], "Id");
        }

        private static void ClickThroughGraphicRaycaster(Component hotspot, bool allowDescendantHits = false)
        {
            Type eventSystemType = Type.GetType("UnityEngine.EventSystems.EventSystem, UnityEngine.UI");
            Type eventDataType = Type.GetType("UnityEngine.EventSystems.PointerEventData, UnityEngine.UI");
            Type resultType = Type.GetType("UnityEngine.EventSystems.RaycastResult, UnityEngine.UI");
            Type executeType = Type.GetType("UnityEngine.EventSystems.ExecuteEvents, UnityEngine.UI");
            Type handlerType = Type.GetType("UnityEngine.EventSystems.IPointerClickHandler, UnityEngine.UI");
            Assert.That(eventSystemType, Is.Not.Null);
            Assert.That(eventDataType, Is.Not.Null);
            Assert.That(resultType, Is.Not.Null);
            Assert.That(executeType, Is.Not.Null);
            Assert.That(handlerType, Is.Not.Null);
            object eventSystem = eventSystemType.GetProperty("current").GetValue(null);
            Assert.That(eventSystem, Is.Not.Null);
            object pointer = Activator.CreateInstance(eventDataType, eventSystem);
            Canvas canvas = hotspot.GetComponentInParent<Canvas>();
            Assert.That(canvas, Is.Not.Null);
            Camera eventCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            RectTransform rect = (RectTransform)hotspot.transform;
            Vector2 screenPosition = RectTransformUtility.WorldToScreenPoint(eventCamera,
                rect.TransformPoint(rect.rect.center));
            eventDataType.GetProperty("position").SetValue(pointer, screenPosition);
            eventDataType.GetProperty("pointerId").SetValue(pointer, -1);
            IList hits = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(resultType));
            eventSystemType.GetMethod("RaycastAll").Invoke(eventSystem, new object[] { pointer, hits });
            Assert.That(hits.Count, Is.GreaterThan(0), "操作区域必须被真实 UI 射线命中。");
            GameObject firstHit = Property<GameObject>(hits[0], "gameObject");
            Assert.That(firstHit == hotspot.gameObject ||
                (allowDescendantHits && firstHit.transform.IsChildOf(hotspot.transform)), Is.True,
                "操作控件必须是 UI 射线首个命中，不能被预览画面或其他面板遮挡。");
            Assert.That(Field(hits[0], "module").GetType().FullName,
                Is.EqualTo("UnityEngine.UI.GraphicRaycaster"));
            eventDataType.GetProperty("pointerCurrentRaycast").SetValue(pointer, hits[0]);
            object clickHandler = executeType.GetProperty("pointerClickHandler").GetValue(null);
            bool handled = (bool)executeType.GetMethod("Execute").MakeGenericMethod(handlerType)
                .Invoke(null, new[] { (object)hotspot.gameObject, pointer, clickHandler });
            Assert.That(handled, Is.True, "UI 点击必须由正式操作组件接收。");
        }

        private void SeedEquipment(string hostId, string mountId, string definitionId)
        {
            Type bindingType = RuntimeType("AccessoryEquipmentData");
            object binding = Activator.CreateInstance(bindingType);
            bindingType.GetField("BindingId").SetValue(binding, "test." + mountId);
            bindingType.GetField("MountId").SetValue(binding, mountId);
            bindingType.GetField("DefinitionResourceId").SetValue(binding, definitionId);
            IList bindings = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(bindingType));
            bindings.Add(binding);
            Assert.That(Call(_account, "SetAccessoryHostBindings", hostId, bindings), Is.True);
        }

        private void AssertEquipped(string hostId, string expectedResourceId)
        {
            IList equipment = (IList)Call(Property<object>(_account, "Accessories"), "GetEffectiveBindings", hostId);
            if (string.IsNullOrEmpty(expectedResourceId))
            {
                Assert.That(equipment, Is.Empty);
                return;
            }
            Assert.That(equipment.Count, Is.EqualTo(1));
            Assert.That(Field(equipment[0], "DefinitionResourceId"), Is.EqualTo(expectedResourceId));
        }

        private void AssertAccessorySelection(string resourceId)
        {
            int selected = 0;
            foreach (object card in (IList)Field(_tablet, "_accessoryCards"))
            {
                bool matches = Property<string>(card, "ResourceId") == resourceId;
                Assert.That((bool)Field(card, "_isSelected"), Is.EqualTo(matches));
                if (!string.IsNullOrEmpty(Property<string>(card, "ResourceId")))
                {
                    object silhouette = Field(card, "_silhouette");
                    Assert.That(Property<Sprite>(silhouette, "sprite"), Is.Not.Null);
                    Assert.That(Property<bool>(silhouette, "enabled"), Is.True);
                    Assert.That(Property<Color>(silhouette, "color"), Is.EqualTo(matches ? Color.black : Color.white));
                }
                if (matches)
                {
                    selected++;
                    Assert.That(Property<Color>(Field(card, "_background"), "color"), Is.EqualTo(Color.white));
                }
            }
            Assert.That(selected, Is.EqualTo(1));
        }

        private string ReadStoredAccount()
        {
            object[] arguments = { _accountId, null };
            Assert.That(_testStorage.GetType().GetMethod("TryRead").Invoke(_testStorage, arguments), Is.True);
            return (string)arguments[1];
        }

        private static IDictionary AccountCache()
        {
            return (IDictionary)RuntimeType("AccountDataService").GetField("Accounts",
                BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        }

        private IEnumerator CreateTablet()
        {
            if (_baseline == null)
            {
                yield return null;
                yield return null;
                UnityEngine.Object[] controllers = Resources.FindObjectsOfTypeAll(RuntimeType("WeaponAccessoryCtrl"));
                for (int i = 0; i < controllers.Length; i++)
                {
                    Behaviour controller = controllers[i] as Behaviour;
                    if (controller && controller.isActiveAndEnabled && controller.gameObject.scene.IsValid() &&
                        controller.gameObject.scene.isLoaded)
                    {
                        yield return WaitForTask((Task)Call(controller, "PrepareCurrentPresentationAsync"));
                    }
                }
                yield return null;
                _baseline = SnapshotReferences();
            }
            Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), Is.Not.Null);
            Task<GameObject> instantiate = (Task<GameObject>)_manager.GetType().GetMethod("InstantiateAsync",
                new[] { typeof(string), typeof(Transform), typeof(bool) }).Invoke(_manager,
                new object[] { PrefabId, null, false });
            yield return WaitForTask(instantiate);
            _host = instantiate.Result;
            Assert.That(_host, Is.Not.Null);
            _tablet = _host.GetComponent(RuntimeType("WeaponCharmTabletUI"));
            Assert.That(_tablet, Is.Not.Null);
            _preview = (Component)Field(_tablet, "_preview");
            Assert.That(_preview, Is.Not.Null);
        }

        private IEnumerator HoldResourceLoads()
        {
            _initialization = _manager.GetType().GetField("_initializationTask", Private);
            Assert.That(_initialization, Is.Not.Null);
            _previousInitialization = (Task)_initialization.GetValue(_manager);
            if (_previousInitialization != null)
            {
                yield return WaitForTask(_previousInitialization);
            }
            _gate = new TaskCompletionSource<bool>();
            _initialization.SetValue(_manager, _gate.Task);
        }

        private void ReleaseGate()
        {
            if (_gate == null)
            {
                return;
            }
            _initialization.SetValue(_manager, _previousInitialization);
            _gate.TrySetResult(true);
            _gate = null;
        }

        private void AssertPreviewMatches(string resourceId)
        {
            Assert.That(Property<string>(_tablet, "SelectedResourceId"), Is.EqualTo(resourceId));
            Transform weapon = Property<Transform>(_preview, "WeaponRoot");
            Assert.That(weapon, Is.Not.Null);
            IDictionary definitions = (IDictionary)Field(_tablet, "_weapons");
            string modelId = Property<string>(Property<object>(definitions[resourceId], "Resources"),
                "WorldModelPrefabResourceId");
            object[] arguments = { modelId, null };
            bool loaded = (bool)_manager.GetType().GetMethod("TryGetLoaded").MakeGenericMethod(typeof(GameObject))
                .Invoke(_manager, arguments);
            Assert.That(loaded, Is.True);
            Assert.That(weapon.name, Does.StartWith(((GameObject)arguments[1]).name));
            Assert.That(weapon.parent, Is.SameAs(Field(_preview, "_turntable")));
            Assert.That(Property<string>(Field(_tablet, "_status"), "text"), Is.Empty);
        }

        private void AssertSessionReleased()
        {
            Assert.That(StaticProperty<bool>("GameplayModalSession", "IsAnyActive"), Is.EqualTo(_previousModalState));
            Assert.That(StaticProperty<bool>("CameraControlAuthority", "IsControlled"), Is.EqualTo(_previousCameraControl));
            Dictionary<string, int> current = SnapshotReferences();
            List<string> leaks = DescribeNewReferenceLeaks(_baseline, current);
            Assert.That(leaks, Is.Empty,
                "关闭后不能残留新增加的目录、剪影、模型或平板资源引用。\n" + string.Join("\n", leaks));
        }

        private static List<string> DescribeNewReferenceLeaks(Dictionary<string, int> before,
            Dictionary<string, int> after)
        {
            List<string> differences = new List<string>();
            foreach (KeyValuePair<string, int> item in after)
            {
                before.TryGetValue(item.Key, out int previous);
                if (item.Value > previous)
                {
                    differences.Add(item.Key + ": 基线 " + previous + "，关闭后 " + item.Value +
                        "，新增引用 " + (item.Value - previous));
                }
            }
            return differences;
        }

        private Dictionary<string, int> SnapshotReferences()
        {
            Dictionary<string, int> snapshot = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (DictionaryEntry item in (IDictionary)Field(_manager, "_resources"))
            {
                string id = Property<string>(item.Key, "ResourceId");
                if (!id.StartsWith("weapon.", StringComparison.Ordinal) &&
                    !id.StartsWith("character.accessory.", StringComparison.Ordinal) &&
                    !id.StartsWith("effect.weapon.", StringComparison.Ordinal) &&
                    !id.StartsWith("character.glove.", StringComparison.Ordinal) && id != PrefabId)
                {
                    continue;
                }
                Type resourceType = Property<Type>(item.Key, "ResourceType");
                snapshot.Add(id + "|" + resourceType.FullName, (int)Field(item.Value, "ReferenceCount"));
            }
            return snapshot;
        }

        private IEnumerator WaitForClosed()
        {
            float deadline = Time.realtimeSinceStartup + 10f;
            while (_host && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(!_host, Is.True, "关闭平板超时。");
            yield return null;
        }

        private static IEnumerator WaitForTask(Task task)
        {
            Assert.That(task, Is.Not.Null);
            float deadline = Time.realtimeSinceStartup + 30f;
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(task.IsCompleted, Is.True, "挂饰平板异步任务超时。");
            Assert.That(task.IsFaulted, Is.False, task.Exception == null ? string.Empty : task.Exception.ToString());
            Assert.That(task.IsCanceled, Is.False);
        }

        private bool HasPendingTasks()
        {
            for (int i = 0; i < _pending.Count; i++)
            {
                if (!_pending[i].IsCompleted)
                {
                    return true;
                }
            }
            return false;
        }

        private static object Call(object owner, string method, params object[] arguments)
        {
            MethodInfo target = owner.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public);
            Assert.That(target, Is.Not.Null, method);
            return target.Invoke(owner, arguments);
        }

        private static object Field(object owner, string name)
        {
            FieldInfo field = owner.GetType().GetField(name, Private | BindingFlags.Public);
            Assert.That(field, Is.Not.Null, name);
            return field.GetValue(owner);
        }

        private static T Property<T>(object owner, string name)
        {
            PropertyInfo property = owner.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            Assert.That(property, Is.Not.Null, name);
            return (T)property.GetValue(owner);
        }

        private static T StaticProperty<T>(string type, string name)
        {
            return (T)RuntimeType(type).GetProperty(name, BindingFlags.Public | BindingFlags.Static).GetValue(null);
        }

        private static Type RuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, name);
            return type;
        }
    }
}
#endif
