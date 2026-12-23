using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class AccessoryPlacementTests
    {
        private readonly List<UnityEngine.Object> _objects = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _objects.Count - 1; i >= 0; i--)
            {
                if (_objects[i])
                {
                    UnityEngine.Object.DestroyImmediate(_objects[i]);
                }
            }
            _objects.Clear();
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void SuspendedPlacement_DerivesCordFromRotatedScaledPassThrough(int variation)
        {
            ScriptableObject definition = CreateDefinition();
            Vector3 position = new Vector3(0.03f, -0.09f, 0.02f);
            Vector3 angles = variation == 0 ? Vector3.zero : new Vector3(27f, -33f, variation * 45f);
            Vector3 scale = variation == 2 ? new Vector3(0.7f, 1.6f, 0.35f) : Vector3.one;
            Vector3 cordPoint = new Vector3(0.012f, 0.025f, -0.008f);
            Invoke(definition, "SetPlacement", position, angles, scale, cordPoint);

            Vector3 expectedEnd = position + Quaternion.Euler(angles) * Vector3.Scale(scale, cordPoint);
            object cord = Read<object>(definition, "Cord");
            Vector3 storedEnd = Read<Vector3>(definition, "RestDirection") * Read<float>(cord, "Length");

            AssertVector(storedEnd, expectedEnd);
            AssertVector(Read<Vector3>(definition, "ModelPosition"), position);
            AssertVector(Read<Vector3>(definition, "ModelEulerAngles"), angles);
            AssertVector(Read<Vector3>(definition, "ModelScale"), scale);
            AssertVector(Read<Vector3>(definition, "CordPoint"), cordPoint);
        }

        [Test]
        public void MountingAPIOnlyExposesWeaponCordAttachments()
        {
            Assert.That(Type.GetType("AccessoryKind, Assembly-CSharp"), Is.Null);
            Assert.That(Type.GetType("AccessoryTargets, Assembly-CSharp"), Is.Null);
            Assert.That(Type.GetType("AccessoryCharacterPresentation, Assembly-CSharp"), Is.Null);
            Assert.That(Type.GetType("CharacterAccessoryCtrl, Assembly-CSharp"), Is.Null);
            Type definition = FindType("AccessoryDefinitionSO");
            Assert.That(definition.GetProperty("Kind"), Is.Null);
            Assert.That(definition.GetProperty("Targets"), Is.Null);
            Assert.That(definition.GetMethod("Supports"), Is.Null);
            Type binding = FindType("AccessoryMountBinding");
            Assert.That(binding.GetMethod("CreateWeapon"), Is.Not.Null);
            Assert.That(binding.GetMethod("CreateCharacter"), Is.Null);
            Assert.That(binding.GetMethod("CreateFirstPerson"), Is.Null);
            Assert.That(FindType("AccessoryMountPoint").GetProperty("Bone"), Is.Null);
            Assert.That(FindType("AccessoryDisplayCtrl").GetMethod("ShowEquipmentOnCharacterAsync"), Is.Null);
            Assert.That(FindType("AccessoryDisplayCtrl").GetMethod("ShowEquipmentOnFirstPersonAsync"), Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MountFrame_TransformAndInverseRoundTripWithPositiveScale(bool nonuniform)
        {
            Vector3 position = new Vector3(-3f, 7f, 2f);
            Quaternion rotation = Quaternion.Euler(37f, 119f, -28f);
            Vector3 scale = nonuniform ? new Vector3(0.5f, 2.3f, 1.4f) : Vector3.one * 1.8f;
            object frame = Activator.CreateInstance(FindType("AccessoryMountFrame"), position, rotation, scale);
            Vector3 localPoint = new Vector3(0.37f, -0.21f, 0.86f);

            Vector3 worldPoint = (Vector3)Invoke(frame, "TransformPoint", localPoint);
            Vector3 restored = (Vector3)Invoke(frame, "InverseTransformPoint", worldPoint);

            AssertVector(worldPoint, position + rotation * Vector3.Scale(scale, localPoint));
            AssertVector(restored, localPoint);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void WeaponFrame_NormalizedPointFollowsHostTranslationRotationAndScale(int variation)
        {
            Transform root = CreateWeapon();
            root.position = new Vector3(4f, 2f, -6f);
            root.rotation = Quaternion.Euler(12f, 58f, -19f);
            root.localScale = variation == 0 ? Vector3.one :
                variation == 1 ? Vector3.one * 1.8f : new Vector3(2f, 3f, 4f);
            Transform muzzle = CreateObject("Muzzle", root).transform;
            muzzle.localPosition = WeaponCenter + Vector3.right * 1.2f;
            object binding = CreateWeaponBinding(root, muzzle);
            object point = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            Vector3 normalizedPoint = new Vector3(0.2f, -0.3f, 0.4f);
            Invoke(point, "SetPose", normalizedPoint, Vector3.zero);

            object frame = Invoke(binding, "GetFrame", point);
            Vector3 actual = (Vector3)Invoke(frame, "TransformPoint", normalizedPoint);
            Quaternion canonicalRotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Vector3 canonicalSize = new Vector3(WeaponSize.z, WeaponSize.y, WeaponSize.x);
            Vector3 expectedLocal = WeaponCenter + canonicalRotation * Vector3.Scale(canonicalSize, normalizedPoint);

            AssertVector(actual, root.TransformPoint(expectedLocal), 0.00002f);
            Pose pose = (Pose)Invoke(binding, "GetPose", point);
            AssertVector(pose.position, actual);
            Assert.That(Quaternion.Angle(pose.rotation, root.rotation * canonicalRotation), Is.LessThan(0.01f));
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void WeaponFrame_MuzzleSelectsForwardSign(float muzzleSign)
        {
            Transform root = CreateWeapon();
            root.rotation = Quaternion.Euler(-15f, 63f, 18f);
            Transform muzzle = CreateObject("Muzzle", root).transform;
            muzzle.localPosition = WeaponCenter + Vector3.right * muzzleSign * 1.2f;
            object binding = CreateWeaponBinding(root, muzzle);
            object point = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            object frame = Invoke(binding, "GetFrame", point);

            Vector3 actualForward = Read<Quaternion>(frame, "Rotation") * Vector3.forward;

            Assert.That(Vector3.Angle(actualForward, root.rotation * Vector3.right * muzzleSign), Is.LessThan(0.01f));
        }

        [TestCase("AK", false)]
        [TestCase("AK", true)]
        [TestCase("PDW90", false)]
        [TestCase("PDW90", true)]
        [TestCase("M1911", false)]
        [TestCase("M1911", true)]
        [TestCase("Kar98k", false)]
        [TestCase("Kar98k", true)]
        public void RealWeaponFrame_AlignsWithBarrelAndSightDespiteImportedSkinnedBounds(string weaponName, bool scaledInflatedBounds)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Weapons/" + weaponName + ".prefab");
            Assert.That(prefab, Is.Not.Null, weaponName);
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            _objects.Add(instance);
            Component weaponView = instance.GetComponent(FindType("WeaponView"));
            Assert.That(weaponView, Is.Not.Null, weaponName + " 缺少正式 WeaponView");
            Animator weaponAnimator = Read<Animator>(weaponView, "WeaponAnimator");
            Assert.That(weaponAnimator && weaponAnimator.isActiveAndEnabled && weaponAnimator.runtimeAnimatorController,
                Is.True, weaponName + " WeaponView 未配置可初始化的武器 Animator");
            MethodInfo initializeIdle = FindType("PlayerWeaponViewCtrl").GetMethod("InitializeWeaponIdle",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(initializeIdle, Is.Not.Null, "正式武器 Idle 初始化入口不存在");
            initializeIdle.Invoke(null, new object[] { weaponAnimator });
            UnityEngine.Object weaponData = AssetDatabase.LoadMainAssetAtPath(
                "Assets/SO/Weapons/Data/" + weaponName + ".asset");
            Assert.That(weaponData, Is.Not.Null, weaponName + " 缺少正式枪械数据");
            string muzzlePath = Read<string>(Read<object>(weaponData, "Ik"), "MuzzlePointPath");
            Assert.That(string.IsNullOrWhiteSpace(muzzlePath), Is.False, weaponName + " 未配置枪口路径");
            Transform root = instance.transform;
            root.SetPositionAndRotation(new Vector3(-3f, 1.5f, 7f), Quaternion.Euler(23f, 81f, -17f));
            root.localScale = scaledInflatedBounds ? new Vector3(1.7f, 0.8f, 1.3f) : Vector3.one;
            Transform muzzle = root.Find(muzzlePath);
            Assert.That(muzzle, Is.Not.Null, weaponName + " 缺少正式枪口节点");
            List<Vector3> actualVertices = CaptureBakedWeaponVertices(root);
            Assert.That(actualVertices.Count, Is.GreaterThan(0), weaponName + " 缺少可检查的真实枪械几何");
            Bounds actual = new Bounds(actualVertices[0], Vector3.zero);
            for (int i = 1; i < actualVertices.Count; i++)
            {
                actual.Encapsulate(actualVertices[i]);
            }
            Assert.That(actual.size.z, Is.GreaterThan(actual.size.x), weaponName + " 实际枪管未沿模型前向展开");
            Assert.That(actual.size.z, Is.GreaterThan(actual.size.y), weaponName + " 实际枪管长轴与角色向上轴混淆");
            if (scaledInflatedBounds)
            {
                SkinnedMeshRenderer[] renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    renderers[i].localBounds = new Bounds(new Vector3(5f, 2f, -3f), new Vector3(50f, 80f, 1f));
                }
            }
            object binding = CreateWeaponBinding(root, muzzle);
            object mount = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            object frame = Invoke(binding, "GetFrame", mount);
            Quaternion rotation = Read<Quaternion>(frame, "Rotation");

            Assert.That(Vector3.Angle(rotation * Vector3.forward, muzzle.forward), Is.LessThan(0.1f),
                weaponName + " 附着坐标的前向必须沿枪管，而非错误导入包围盒的长轴");
            Assert.That(Vector3.Angle(rotation * Vector3.up, muzzle.up), Is.LessThan(0.1f),
                weaponName + " 附着坐标的向上必须沿瞄具方向");
            Vector3 frameSize = Read<Vector3>(frame, "Scale");
            Assert.That(frameSize.z, Is.EqualTo(actual.size.z * root.localScale.z).Within(0.01f),
                weaponName + " 标准化枪长应取实际几何且只应用一次宿主缩放");
        }

        [TestCase("A_W_Drake-12_Reload_Tac", false)]
        [TestCase("A_W_Drake-12_Reload_Tac", true)]
        [TestCase("A_W_Drake-12_Reload_Empty", false)]
        [TestCase("A_W_Drake-12_Reload_Empty", true)]
        public void DrakeReload_MountsFollowTheirAnimatedGunParts(string clipName, bool scaled)
        {
            GameObject weapon = CreateAssetInstance("Assets/Prefabs/Weapons/Drake-12.prefab");
            Animator animator = weapon.GetComponentInChildren<Animator>();
            FindType("PlayerWeaponViewCtrl").GetMethod("InitializeWeaponIdle", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { animator });
            Transform root = weapon.transform;
            root.SetPositionAndRotation(new Vector3(-3f, 1.5f, 7f), Quaternion.Euler(23f, 81f, -17f));
            root.localScale = scaled ? Vector3.one * 1.7f : Vector3.one;
            Transform barrel = root.Find("Model/Root/Barrel");
            Transform receiver = barrel.parent;
            Assert.That(barrel, Is.Not.Null);
            object binding = CreateWeaponBinding(root, root.Find("枪口"));
            ScriptableObject settings = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/SO/Accessories/SharedMountSettings.asset");
            var slots = (System.Collections.IEnumerable)Invoke(settings, "GetHostSlots", "drake-12");
            object muzzleMount = null;
            foreach (object slot in slots)
            {
                muzzleMount = Invoke(Read<object>(slot, "Point"), "Clone");
                break;
            }
            Assert.That(muzzleMount, Is.Not.Null);
            object stockMount = CreateMountPoint();
            Invoke(stockMount, "SetPose", new Vector3(0f, 0f, -0.45f), Vector3.zero);
            Pose muzzlePose = (Pose)Invoke(binding, "GetPose", muzzleMount);
            Pose stockPose = (Pose)Invoke(binding, "GetPose", stockMount);
            Vector3 muzzleLocal = barrel.InverseTransformPoint(muzzlePose.position);
            Quaternion muzzleRotation = Quaternion.Inverse(barrel.rotation) * muzzlePose.rotation;
            Vector3 stockLocal = receiver.InverseTransformPoint(stockPose.position);
            Quaternion stockRotation = Quaternion.Inverse(receiver.rotation) * stockPose.rotation;
            Quaternion initialBarrel = barrel.localRotation;
            AnimationClip clip = Array.Find(animator.runtimeAnimatorController.animationClips,
                candidate => candidate.name == clipName);
            Assert.That(clip, Is.Not.Null);
            float maximumAngle = 0f;
            for (int sample = 0; sample <= 40; sample++)
            {
                clip.SampleAnimation(animator.gameObject, clip.length * sample / 40f);
                maximumAngle = Mathf.Max(maximumAngle, Quaternion.Angle(initialBarrel, barrel.localRotation));
                Pose actualMuzzle = (Pose)Invoke(binding, "GetPose", muzzleMount);
                Pose actualStock = (Pose)Invoke(binding, "GetPose", stockMount);
                AssertVector(actualMuzzle.position, barrel.TransformPoint(muzzleLocal), 0.00005f);
                Assert.That(Quaternion.Angle(actualMuzzle.rotation, barrel.rotation * muzzleRotation), Is.LessThan(0.05f));
                AssertVector(actualStock.position, receiver.TransformPoint(stockLocal), 0.00005f);
                Assert.That(Quaternion.Angle(actualStock.rotation, receiver.rotation * stockRotation), Is.LessThan(0.05f));
            }
            Assert.That(maximumAngle, Is.GreaterThan(15f), "测试必须实际采到枪管折下的换弹动作");
            Invoke(muzzleMount, "SetPose", Read<Vector3>(stockMount, "Position"), Vector3.zero);
            AssertVector(((Pose)Invoke(binding, "GetPose", muzzleMount)).position,
                ((Pose)Invoke(binding, "GetPose", stockMount)).position, 0.00005f);
        }

        [TestCase("AK")]
        [TestCase("ASVal")]
        [TestCase("M1911")]
        [TestCase("Kar98k")]
        [TestCase("MPS5")]
        [TestCase("KXG12")]
        [TestCase("PDW90")]
        public void HiddenWeaponPreparation_UsesTheSameMountFrameAsVisibleIdle(string weaponName)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Weapons/" + weaponName + ".prefab");
            Assert.That(prefab, Is.Not.Null);
            GameObject visible = UnityEngine.Object.Instantiate(prefab);
            _objects.Add(visible);
            GameObject staging = CreateObject("HiddenWeaponStaging");
            staging.SetActive(false);
            GameObject hidden = UnityEngine.Object.Instantiate(prefab, staging.transform);
            object point = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            Invoke(point, "SetPose", new Vector3(-0.3f, 0.27f, -0.1f), Vector3.up * 275f);
            MethodInfo initializeIdle = FindType("PlayerWeaponViewCtrl").GetMethod("InitializeWeaponIdle",
                BindingFlags.Static | BindingFlags.NonPublic);
            foreach (GameObject model in new[] { visible, hidden })
            {
                model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                model.transform.localScale = Vector3.one;
                Component view = model.GetComponent(FindType("WeaponView"));
                initializeIdle.Invoke(null, new object[] { Read<Animator>(view, "WeaponAnimator") });
            }
            Pose expected = (Pose)Invoke(CreateWeaponBinding(visible.transform, null), "GetPose", point);
            object prepared = CreateWeaponBinding(hidden.transform, null);
            Pose beforeActivation = (Pose)Invoke(prepared, "GetPose", point);
            AssertVector(beforeActivation.position, expected.position);
            Assert.That(Quaternion.Angle(beforeActivation.rotation, expected.rotation), Is.LessThan(0.02f));
            staging.SetActive(true);
            Component hiddenView = hidden.GetComponent(FindType("WeaponView"));
            initializeIdle.Invoke(null, new object[] { Read<Animator>(hiddenView, "WeaponAnimator") });
            Pose visiblePose = (Pose)Invoke(CreateWeaponBinding(hidden.transform, null), "GetPose", point);
            AssertVector(visiblePose.position, beforeActivation.position);
            Assert.That(Quaternion.Angle(visiblePose.rotation, beforeActivation.rotation), Is.LessThan(0.02f));
        }

        [Test]
        public void WeaponBinding_IgnoresAttachmentRenderersAddedAfterInitialGeometryCapture()
        {
            Transform root = CreateWeapon();
            object binding = CreateWeaponBinding(root, null);
            object point = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            Invoke(point, "SetPose", new Vector3(0.1f, 0.25f, -0.3f), Vector3.up * 15f);
            object originalFrame = Invoke(binding, "GetFrame", point);
            Pose originalPose = (Pose)Invoke(binding, "GetPose", point);

            CreateMeshObject("AddedAccessory", root, new Bounds(Vector3.one * 20f, Vector3.one * 10f));
            object repeatedFrame = Invoke(binding, "GetFrame", point);
            Pose repeatedPose = (Pose)Invoke(binding, "GetPose", point);

            AssertVector(Read<Vector3>(repeatedFrame, "Position"), Read<Vector3>(originalFrame, "Position"));
            AssertVector(Read<Vector3>(repeatedFrame, "Scale"), Read<Vector3>(originalFrame, "Scale"));
            AssertVector(repeatedPose.position, originalPose.position);
            Assert.That(Quaternion.Angle(repeatedPose.rotation, originalPose.rotation), Is.LessThan(0.01f));
        }

        [Test]
        public void WeaponBinding_RebuildExcludesHiddenAttachmentGeometryPendingDestruction()
        {
            Transform root = CreateWeapon();
            object point = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            Invoke(point, "SetPose", new Vector3(0.1f, -0.2f, 0.3f), Vector3.zero);
            object original = Invoke(CreateWeaponBinding(root, null), "GetFrame", point);
            GameObject accessory = CreateObject("PreviousAccessory", root);
            accessory.AddComponent(FindType("AccessoryVisualCtrl"));
            CreateMeshObject("AccessoryGeometry", accessory.transform, new Bounds(Vector3.one * 30f, Vector3.one * 20f));
            accessory.SetActive(false);

            object rebuilt = Invoke(CreateWeaponBinding(root, null), "GetFrame", point);

            AssertVector(Read<Vector3>(rebuilt, "Position"), Read<Vector3>(original, "Position"));
            AssertVector(Read<Vector3>(rebuilt, "Scale"), Read<Vector3>(original, "Scale"));
            Assert.That(Quaternion.Angle(Read<Quaternion>(rebuilt, "Rotation"),
                Read<Quaternion>(original, "Rotation")), Is.LessThan(0.01f));
        }

        [Test]
        public void Binding_VisibilitySourceCanTrackBodyPolicyAndBeCleared()
        {
            Transform root = CreateWeapon();
            Renderer source = root.GetComponentInChildren<Renderer>();
            object binding = CreateWeaponBinding(root, null);
            Invoke(binding, "SetVisibilitySource", source);
            Assert.That(Read<bool>(binding, "IsVisible"), Is.True);
            source.forceRenderingOff = true;
            Assert.That(Read<bool>(binding, "IsVisible"), Is.False);
            Invoke(binding, "SetVisibilitySource", new object[] { null });
            Assert.That(Read<bool>(binding, "IsVisible"), Is.True);
        }

        [Test]
        public void SuspendedVisual_HidesWithHostAndRestoresPoseOnReappearance()
        {
            ScriptableObject definition = CreateDefinition();
            object settings = Read<object>(definition, "Cord");
            settings.GetType().GetProperty("Gravity").SetValue(settings, Vector3.zero);
            Transform host = CreateWeapon();
            object binding = CreateWeaponBinding(host, null);
            object mount = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            Transform anchor = CreateObject("ExternalVisual").transform;
            Transform model = CreateObject("Model", anchor).transform;
            Component cord = anchor.gameObject.AddComponent(FindType("TubePathRenderer"));
            Transform socket = CreateObject("Socket", anchor).transform;
            Component visual = anchor.gameObject.AddComponent(FindType("AccessoryVisualCtrl"));
            Invoke(visual, "Initialize", definition, model, anchor, cord);
            Invoke(visual, "BindSocket", socket);
            Invoke(visual, "BindMount", binding, mount);
            host.position += Vector3.right * 0.04f;
            Invoke(visual, "TickSimulation", 1f / 60f);
            host.gameObject.SetActive(false);

            Invoke(visual, "TickSimulation", 1f / 60f);

            Assert.That(model.gameObject.activeSelf, Is.False);
            Assert.That(Read<MeshRenderer>(cord, "MeshRenderer").enabled, Is.False);
            Assert.That(socket.gameObject.activeSelf, Is.False);
            host.position += Vector3.right * 0.5f;
            host.rotation = Quaternion.Euler(0f, 70f, 0f);
            host.gameObject.SetActive(true);
            Invoke(visual, "TickSimulation", 1f / 60f);

            float fixedLength = Read<float>(definition, "EffectiveCordExitLength");
            Vector3 expected = anchor.position + anchor.forward * fixedLength +
                anchor.rotation * Read<Vector3>(definition, "RestDirection") * (Read<float>(settings, "Length") - fixedLength);
            Assert.That(model.gameObject.activeSelf, Is.True);
            Assert.That(Read<MeshRenderer>(cord, "MeshRenderer").enabled, Is.True);
            Assert.That(socket.gameObject.activeSelf, Is.True);
            AssertVector(socket.position, anchor.position);
            Assert.That(Quaternion.Angle(socket.rotation, anchor.rotation), Is.LessThan(0.02f));
            AssertVector(model.TransformPoint(Read<Vector3>(definition, "CordPoint")), expected);
        }

        [Test]
        public void Display_HostDestructionClearsVisualAndDisposesResourceScope()
        {
            Transform host = CreateWeapon();
            object binding = CreateWeaponBinding(host, null);
            Component display = CreateObject("ExternalDisplay").AddComponent(FindType("AccessoryDisplayCtrl"));
            GameObject visual = CreateObject("LoadedVisual");
            GameObject managerObject = CreateObject("InactiveResourceOwner");
            managerObject.SetActive(false);
            Component manager = managerObject.AddComponent(FindType("ResourceMgr"));
            object resources = Activator.CreateInstance(FindType("ResourceScope"), new object[] { manager });
            SetField(display, "_binding", binding);
            SetField(display, "_visualRoot", visual);
            SetField(display, "_resources", resources);
            int version = (int)GetField(display, "_version");
            UnityEngine.Object.DestroyImmediate(host.gameObject);

            display.GetType().GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(display, null);

            Assert.That(Read<bool>(resources, "IsDisposed"), Is.True);
            Assert.That(GetField(display, "_resources"), Is.Null);
            Assert.That(GetField(display, "_binding"), Is.Null);
            Assert.That(GetField(display, "_visualRoot"), Is.Null);
            Assert.That((bool)visual, Is.False);
            Assert.That((int)GetField(display, "_version"), Is.EqualTo(version + 1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SuspendedVisual_AttachesCordToPassThroughUnderTransformedParent(bool nonuniformParentScale)
        {
            ScriptableObject definition = CreateDefinition();
            Invoke(definition, "SetPlacement", new Vector3(0.015f, -0.08f, 0.01f),
                new Vector3(12f, 43f, -19f), new Vector3(0.7f, 1.1f, 0.8f), new Vector3(0.01f, 0.025f, -0.015f));
            Transform host = CreateObject("Host").transform;
            host.position = new Vector3(1.5f, 0.8f, -2f);
            host.rotation = Quaternion.Euler(15f, 48f, 23f);
            host.localScale = nonuniformParentScale ? new Vector3(2f, 0.6f, 1.3f) : Vector3.one;
            Transform anchor = CreateObject("Anchor", host).transform;
            anchor.localPosition = new Vector3(0.2f, 0.3f, -0.1f);
            anchor.localRotation = Quaternion.Euler(5f, -35f, 12f);
            Transform model = CreateObject("Model", host).transform;
            Component cord = CreateObject("Cord", host).AddComponent(FindType("TubePathRenderer"));
            Component visual = CreateObject("Visual", host).AddComponent(FindType("AccessoryVisualCtrl"));

            Invoke(visual, "Initialize", definition, model, anchor, cord);
            object settings = Read<object>(definition, "Cord");
            float fixedLength = Read<float>(definition, "EffectiveCordExitLength");
            Vector3 expectedEnd = anchor.position + anchor.forward * fixedLength +
                Read<Vector3>(settings, "Gravity").normalized * (Read<float>(settings, "Length") - fixedLength);
            Vector3 cordPoint = Read<Vector3>(definition, "CordPoint");
            AssertVector(model.TransformPoint(cordPoint), expectedEnd, 0.00002f);

            for (int i = 0; i < 30; i++)
            {
                host.position += new Vector3(0.001f, 0f, -0.0005f);
                Invoke(visual, "TickSimulation", 1f / 60f);
            }

            Vector3 actualEnd = model.TransformPoint(cordPoint);
            AssertVector(actualEnd, anchor.position + anchor.forward * fixedLength +
                Read<Vector3>(settings, "Gravity").normalized * (Read<float>(settings, "Length") - fixedLength), 0.00002f);
            AssertVector(GetCordPosition(cord, 0), anchor.position, 0.00002f);
            AssertVector(GetCordPosition(cord, Read<int>(cord, "PositionCount") - 1), actualEnd, 0.00002f);
            Assert.That(Read<MeshRenderer>(cord, "MeshRenderer").enabled, Is.True);
        }

        [Test]
        public void SuspendedVisual_KeepsFixedSurfaceExitAndWorldGravityAfterHostRotation()
        {
            ScriptableObject definition = CreateDefinition();
            object settings = Read<object>(definition, "Cord");
            settings.GetType().GetProperty("Gravity").SetValue(settings, Vector3.left * 9.81f);
            Transform anchor = CreateObject("Anchor").transform;
            anchor.SetPositionAndRotation(new Vector3(1f, 2f, -3f), Quaternion.Euler(12f, 37f, 46f));
            Transform model = CreateObject("Model", anchor).transform;
            Transform socket = CreateObject("Socket", anchor).transform;
            Component cord = anchor.gameObject.AddComponent(FindType("TubePathRenderer"));
            Behaviour visual = (Behaviour)anchor.gameObject.AddComponent(FindType("AccessoryVisualCtrl"));
            Invoke(visual, "Initialize", definition, model, anchor, cord);
            Invoke(visual, "BindSocket", socket);

            for (int pose = 0; pose < 2; pose++)
            {
                float fixedLength = Read<float>(definition, "EffectiveCordExitLength");
                Vector3 exit = anchor.position + anchor.forward * fixedLength;
                Vector3 expectedEnd = exit + Vector3.left * (Read<float>(settings, "Length") - fixedLength);
                AssertVector(GetCordPosition(cord, 0), anchor.position);
                AssertVector(GetCordPosition(cord, 1), Vector3.Lerp(anchor.position, exit, 0.5f));
                AssertVector(GetCordPosition(cord, 2), exit);
                AssertVector(model.TransformPoint(Read<Vector3>(definition, "CordPoint")), expectedEnd);
                AssertVector(socket.position, anchor.position);
                Assert.That(Quaternion.Angle(socket.rotation, anchor.rotation), Is.LessThan(0.02f));
                Assert.That(socket.lossyScale.x, Is.EqualTo(Read<float>(definition, "SocketDiameter")).Within(0.000001f));
                anchor.rotation = Quaternion.Euler(-37f, 112f, -18f);
                Invoke(visual, "ResetPose");
            }

            visual.enabled = false;
            visual.GetType().GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(visual, null);
            Assert.That(Read<MeshRenderer>(cord, "MeshRenderer").enabled, Is.False);
            Assert.That(socket.gameObject.activeSelf, Is.False);
            visual.enabled = true;
            visual.GetType().GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(visual, null);
            Assert.That(Read<MeshRenderer>(cord, "MeshRenderer").enabled, Is.True);
            Assert.That(socket.gameObject.activeSelf, Is.True);
        }

        [Test]
        public void SuspendedVisual_ShortCordReservesFreeLengthAtGuideExit()
        {
            ScriptableObject definition = CreateDefinition();
            object settings = Read<object>(definition, "Cord");
            settings.GetType().GetProperty("Length").SetValue(settings, 0.005f);
            Transform anchor = CreateObject("Anchor").transform;
            Transform model = CreateObject("Model", anchor).transform;
            Transform socket = CreateObject("Socket", anchor).transform;
            Component cord = anchor.gameObject.AddComponent(FindType("TubePathRenderer"));
            Component visual = anchor.gameObject.AddComponent(FindType("AccessoryVisualCtrl"));
            Invoke(visual, "Initialize", definition, model, anchor, cord);
            Invoke(visual, "BindSocket", socket);
            Vector3 exit = Vector3.forward * 0.00175f;

            AssertVector(GetCordPosition(cord, 2), exit);
            AssertVector(model.position, exit + Vector3.down * 0.00325f);
            Assert.That(Read<float>(settings, "Length"), Is.EqualTo(0.005f).Within(0.000001f));
            Assert.That(socket.lossyScale.x, Is.LessThanOrEqualTo(0.00175f + 0.000001f));
            Invoke(visual, "TickSimulation", 0f);
            AssertVector(model.position, exit + Vector3.down * 0.00325f);
        }

        [Test]
        public void SuspendedVisual_PreviewEditsSocketScaleAndCordDirectionIndependently()
        {
            ScriptableObject definition = CreateDefinition();
            string originalData = EditorJsonUtility.ToJson(definition);
            Transform anchor = CreateObject("Anchor").transform;
            anchor.SetPositionAndRotation(new Vector3(-1f, 2f, 3f), Quaternion.Euler(12f, -37f, 26f));
            Transform model = CreateObject("Model", anchor).transform;
            Transform socket = CreateObject("Socket", anchor).transform;
            Component cord = anchor.gameObject.AddComponent(FindType("TubePathRenderer"));
            Component visual = anchor.gameObject.AddComponent(FindType("AccessoryVisualCtrl"));
            Invoke(visual, "Initialize", definition, model, anchor, cord);
            Invoke(visual, "BindSocket", socket);
            Vector3 scale = new Vector3(1.4f, 0.75f, 1.1f);
            Vector3 exitAngles = new Vector3(-25f, 55f, 0f);
            Invoke(visual, "ConfigureSocket", scale, exitAngles);
            Invoke(visual, "TickSimulation", 0f);

            Vector3 expectedDirection = anchor.rotation * Quaternion.Euler(exitAngles) * Vector3.forward;
            Assert.That(Vector3.Angle(GetCordPosition(cord, 2) - anchor.position, expectedDirection), Is.LessThan(0.05f));
            Assert.That(Quaternion.Angle(socket.rotation, anchor.rotation), Is.LessThan(0.02f));
            AssertVector(socket.lossyScale, scale * Read<float>(definition, "SocketDiameter"));
            Assert.That(EditorJsonUtility.ToJson(definition), Is.EqualTo(originalData));

            Vector3 originalDirection = GetCordPosition(cord, 2) - anchor.position;
            Invoke(visual, "ConfigureSocket", scale * 0.75f, exitAngles);
            Assert.That(Vector3.Angle(GetCordPosition(cord, 2) - anchor.position, originalDirection), Is.LessThan(0.05f));
            AssertVector(socket.lossyScale, scale * (Read<float>(definition, "SocketDiameter") * 0.75f));
            Assert.That(EditorJsonUtility.ToJson(definition), Is.EqualTo(originalData));
        }

        [Test]
        public void SuspendedVisual_BoundMountOwnsSocketScaleAndIndependentCordDirection()
        {
            ScriptableObject definition = CreateDefinition();
            string originalData = EditorJsonUtility.ToJson(definition);
            Transform host = CreateWeapon();
            object binding = CreateWeaponBinding(host, null);
            object mount = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            Invoke(mount, "SetPose", new Vector3(0.1f, 0.2f, -0.3f), new Vector3(15f, -25f, 30f));
            Vector3 scale = new Vector3(1.7f, 0.6f, 1.2f);
            Vector3 exitAngles = new Vector3(-35f, 40f, 20f);
            Invoke(mount, "SetSocketPose", scale, exitAngles);
            Transform anchor = CreateObject("ExternalVisual").transform;
            Transform model = CreateObject("Model", anchor).transform;
            Transform socket = CreateObject("Socket", anchor).transform;
            Component cord = anchor.gameObject.AddComponent(FindType("TubePathRenderer"));
            Component visual = anchor.gameObject.AddComponent(FindType("AccessoryVisualCtrl"));
            Invoke(visual, "Initialize", definition, model, anchor, cord);
            Invoke(visual, "BindSocket", socket);
            Invoke(visual, "BindMount", binding, mount);
            Invoke(visual, "ConfigureSocket", Vector3.one * 7f, new Vector3(80f, -30f, 45f));

            Vector3 expectedDirection = anchor.rotation * Quaternion.Euler(exitAngles) * Vector3.forward;
            Assert.That(Vector3.Angle(GetCordPosition(cord, 2) - anchor.position, expectedDirection), Is.LessThan(0.05f));
            Assert.That(Quaternion.Angle(socket.rotation, anchor.rotation), Is.LessThan(0.02f));
            AssertVector(socket.lossyScale, scale * Read<float>(definition, "SocketDiameter"));
            AssertVector(Read<Vector3>(mount, "SocketScale"), scale);
            AssertVector(Read<Vector3>(mount, "CordExitEulerAngles"), exitAngles);

            Vector3 changedAngles = new Vector3(10f, -45f, 0f);
            Invoke(mount, "SetSocketPose", scale, changedAngles);
            host.rotation = Quaternion.Euler(22f, 57f, -13f);
            Invoke(visual, "TickSimulation", 0f);
            expectedDirection = anchor.rotation * Quaternion.Euler(changedAngles) * Vector3.forward;
            Assert.That(Vector3.Angle(GetCordPosition(cord, 2) - anchor.position, expectedDirection), Is.LessThan(0.05f));
            Assert.That(Quaternion.Angle(socket.rotation, anchor.rotation), Is.LessThan(0.02f));
            AssertVector(socket.lossyScale, scale * Read<float>(definition, "SocketDiameter"));
            Assert.That(EditorJsonUtility.ToJson(definition), Is.EqualTo(originalData));
        }

        private static Vector3 GetCordPosition(Component cord, int index)
        {
            return (Vector3)Invoke(cord, "GetPosition", index);
        }

        private static Vector3 WeaponCenter
        {
            get
            {
                return new Vector3(0.7f, 0.2f, -0.1f);
            }
        }

        private static Vector3 WeaponSize
        {
            get
            {
                return new Vector3(2.4f, 0.65f, 0.35f);
            }
        }

        [TestCase(0.5f)]
        [TestCase(2f)]
        public void MountScaleChangesModelAroundAttachmentWithoutChangingCordOrDefinition(float multiplier)
        {
            ScriptableObject definition = CreateDefinition();
            Vector3 modelScale = new Vector3(0.8f, 1.3f, 0.9f);
            Vector3 offset = new Vector3(0.01f, -0.05f, 0.02f);
            Vector3 cordPoint = new Vector3(0.01f, 0.02f, 0.005f);
            Invoke(definition, "SetPlacement", offset, Vector3.zero, modelScale, cordPoint);
            string before = EditorJsonUtility.ToJson(definition);
            Transform anchor = CreateObject("Anchor").transform;
            anchor.position = new Vector3(3f, 2f, -1f);
            Transform model = CreateObject("Model").transform;
            Component cord = CreateObject("Cord").AddComponent(FindType("TubePathRenderer"));
            Component visual = CreateObject("Visual").AddComponent(FindType("AccessoryVisualCtrl"));
            Invoke(visual, "Initialize", definition, model, anchor, cord);
            object point = CreateMountPoint();
            Assert.That(Read<float>(point, "AccessoryScale"), Is.EqualTo(1f));
            Invoke(point, "SetAccessoryScale", multiplier);
            Invoke(visual, "BindMount", null, point);
            AssertVector(model.localScale, modelScale * multiplier);
            {
                Vector3 end = model.TransformPoint(cordPoint);
                AssertVector(end, GetCordPosition(cord, 23));
                Assert.That(Vector3.Distance(GetCordPosition(cord, 2), end),
                    Is.EqualTo(Read<float>(Read<object>(definition, "Cord"), "Length") -
                        Vector3.Distance(anchor.position, GetCordPosition(cord, 2))).Within(0.00001f));
            }
            Assert.That(EditorJsonUtility.ToJson(definition), Is.EqualTo(before));
            Assert.That(Read<float>(Invoke(point, "Clone"), "AccessoryScale"), Is.EqualTo(multiplier));
        }

        private ScriptableObject CreateDefinition()
        {
            return CreateAsset("AccessoryDefinitionSO");
        }

        private GameObject CreateAssetInstance(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            _objects.Add(instance);
            return instance;
        }

        private static object CreateMountPoint()
        {
            return Activator.CreateInstance(FindType("AccessoryMountPoint"));
        }

        private List<Vector3> CaptureBakedWeaponVertices(Transform root)
        {
            List<Vector3> vertices = new List<Vector3>();
            SkinnedMeshRenderer[] renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (!renderers[i].sharedMesh)
                {
                    continue;
                }
                Mesh baked = new Mesh();
                _objects.Add(baked);
                renderers[i].BakeMesh(baked, false);
                Vector3[] rendererVertices = baked.vertices;
                for (int j = 0; j < rendererVertices.Length; j++)
                {
                    vertices.Add(root.InverseTransformPoint(renderers[i].transform.TransformPoint(rendererVertices[j])));
                }
            }
            return vertices;
        }

        private ScriptableObject CreateAsset(string typeName)
        {
            ScriptableObject asset = ScriptableObject.CreateInstance(FindType(typeName));
            _objects.Add(asset);
            return asset;
        }

        private Transform CreateWeapon()
        {
            Transform root = CreateObject("Weapon").transform;
            CreateMeshObject("Geometry", root, new Bounds(WeaponCenter, WeaponSize));
            return root;
        }

        private void CreateMeshObject(string name, Transform parent, Bounds bounds)
        {
            GameObject geometry = CreateObject(name, parent);
            Mesh mesh = new Mesh();
            _objects.Add(mesh);
            Vector3[] vertices = new Vector3[8];
            for (int corner = 0; corner < vertices.Length; corner++)
            {
                Vector3 sign = new Vector3((corner & 1) == 0 ? -1f : 1f,
                    (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                vertices[corner] = bounds.center + Vector3.Scale(bounds.extents, sign);
            }
            mesh.vertices = vertices;
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.RecalculateBounds();
            geometry.AddComponent<MeshFilter>().sharedMesh = mesh;
            geometry.AddComponent<MeshRenderer>();
        }

        private GameObject CreateObject(string name, Transform parent = null)
        {
            GameObject gameObject = new GameObject(name);
            _objects.Add(gameObject);
            if (parent)
            {
                gameObject.transform.SetParent(parent, false);
            }
            return gameObject;
        }

        private static object CreateWeaponBinding(Transform root, Transform muzzle)
        {
            return FindType("AccessoryMountBinding").GetMethod("CreateWeapon", BindingFlags.Public | BindingFlags.Static)
                .Invoke(null, new object[] { root, muzzle });
        }

        private static void AssertVector(Vector3 actual, Vector3 expected, float tolerance = 0.00001f)
        {
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(tolerance),
                "Expected " + expected.ToString("F6") + ", actual " + actual.ToString("F6"));
        }

        private static T Read<T>(object target, string property)
        {
            return (T)target.GetType().GetProperty(property).GetValue(target);
        }

        private static object Invoke(object target, string method, params object[] arguments)
        {
            return target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public).Invoke(target, arguments);
        }

        private static void SetField(object target, string field, object value)
        {
            target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        private static object GetField(object target, string field)
        {
            return target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        }

        private static Type FindType(string name)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(name, false);
                if (type != null)
                {
                    return type;
                }
            }
            Assert.Fail("Missing type: " + name);
            return null;
        }
    }
}
