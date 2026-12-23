#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace GunDemo.Tests
{
    public sealed partial class WeaponCharmTabletPlayModeTests
    {
        [UnityTest]
        public IEnumerator SettingsInputCollapsesGloveWeaponListWithoutClosingTablet()
        {
            yield return CreateTablet();
            Call(_tablet, "Open", _actor);
            yield return WaitForTask(Property<Task>(_tablet, "LoadingTask"));
            yield return WaitForTabletReady();
            Call(_tablet, "SetGloveMode", true);
            yield return WaitForGloveMode(_tablet, true);
            Call(_tablet, "SelectGlove", "character.glove.neon_green.data");
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            Assert.That((bool)Field(_tablet, "_listExpanded"), Is.True);

            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            InputAction action = null;
            string previousOverride = null;
            bool wasEnabled = false;
            try
            {
                object input = RuntimeType("InputMgr").GetProperty("instance",
                    BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
                Type actionType = RuntimeType("GJInputAction");
                object settings = Enum.Parse(actionType, "Settings");
                action = (InputAction)input.GetType().GetMethod("GetAction").Invoke(input, new[] { settings });
                previousOverride = action.bindings[0].overridePath;
                wasEnabled = action.enabled;
                action.ApplyBindingOverride(0, "<Keyboard>/escape");
                action.Enable();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                InputSystem.Update();
                Assert.That(action.WasPressedThisFrame(), Is.True);
                _tablet.GetType().GetMethod("Update", Private).Invoke(_tablet, null);

                Assert.That((bool)Field(_tablet, "_listExpanded"), Is.False);
                Assert.That(Property<bool>(Field(_tablet, "_presentation"), "IsOpen"), Is.True);
                Assert.That(Property<bool>(_tablet, "IsGloveMode"), Is.True);
                Assert.That(Property<bool>(_tablet, "HasUnsavedChanges"), Is.False);
                Assert.That(Property<string>(_account, "GloveSkinResourceId"),
                    Is.EqualTo("character.glove.default.data"));
            }
            finally
            {
                if (action != null)
                {
                    if (previousOverride == null) action.RemoveBindingOverride(0);
                    else action.ApplyBindingOverride(0, previousOverride);
                    if (!wasEnabled) action.Disable();
                }
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator GloveModeLoadsInHeaderAndResetsCalloutOnEveryModeSwitch()
        {
            yield return CreateTablet();
            Call(_tablet, "Open", _actor);
            yield return WaitForTask(Property<Task>(_tablet, "LoadingTask"));
            yield return WaitForTabletReady();
            Call(_tablet, "SetGloveMode", true);
            Assert.That(Property<bool>(Field(_tablet, "_presentation"), "IsTransitioning"), Is.True);
            Assert.That(((GameObject)Field(_tablet, "_equippedCallout")).activeSelf, Is.False);
            yield return WaitForGloveMode(_tablet, true);
            Assert.That(Property<string>(Field(_tablet, "_title"), "text"), Is.EqualTo("饰品[手套]"));
            IList cards = (IList)Field(_tablet, "_gloveCards");
            Assert.That(cards.Count, Is.EqualTo(7));
            foreach (object card in cards)
            {
                Image image = (Image)Field(card, "_silhouette");
                Assert.That(image.sprite, Is.Not.Null);
                Assert.That(image.color, Is.EqualTo(Color.white));
            }
            IList weapons = (IList)Field(_tablet, "_gloveWeaponCards");
            Assert.That(Property<string>(_tablet, "SelectedGloveWeaponResourceId"),
                Is.EqualTo(Property<string>(weapons[0], "ResourceId")));
            RectTransform toggle = ((Component)Field(_tablet, "_modeSwitchButton")).transform as RectTransform;
            RectTransform actions = ((GameObject)Field(_tablet, "_actionBar")).transform as RectTransform;
            Assert.That(actions.parent, Is.SameAs(toggle.parent));
            Assert.That(actions.anchoredPosition.y, Is.EqualTo(toggle.anchoredPosition.y).Within(0.1f));
            string original = Property<string>(_account, "GloveSkinResourceId");
            Call(_tablet, "SelectGlove", "character.glove.neon_green.data");
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            Assert.That(Property<bool>(_tablet, "HasUnsavedChanges"), Is.True);
            Assert.That(Property<string>(_account, "GloveSkinResourceId"), Is.EqualTo(original));
            yield return WaitForLayout();
            Assert.That(Property<string>(Field(_tablet, "_equippedDescription"), "text"), Is.Not.Empty);
            Call(_tablet, "SetGloveMode", false);
            Assert.That(Property<string>(Field(_tablet, "_equippedDescription"), "text"), Is.Empty);
            Assert.That(Property<string>(Field(_tablet, "_equippedName"), "text"), Is.Empty);
            Assert.That(((GameObject)Field(_tablet, "_equippedCallout")).activeSelf, Is.False);
            Assert.That(((Button)Field(_tablet, "_saveButton")).gameObject.activeSelf, Is.False);
            yield return WaitForGloveMode(_tablet, false);
            Assert.That((bool)Field(_tablet, "_listExpanded"), Is.False);
            Assert.That((bool)Field(_tablet, "_calloutVisible"), Is.False);
            Assert.That(Property<bool>(_tablet, "HasUnsavedChanges"), Is.False);
            Assert.That(Property<string>(_account, "GloveSkinResourceId"), Is.EqualTo(original));
            Call(_tablet, "SetGloveMode", true);
            yield return WaitForGloveMode(_tablet, true);
            Call(_tablet, "SelectGlove", "character.glove.bluewhite.data");
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            Call(_tablet, "SaveChanges");
            Assert.That(Property<string>(_account, "GloveSkinResourceId"), Is.EqualTo("character.glove.bluewhite.data"));
            Assert.That(Property<bool>(_tablet, "HasUnsavedChanges"), Is.False);
            Call(_tablet, "SelectGlove", "character.glove.neon_green.data");
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            Call(_tablet, "Back");
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            Assert.That(Property<string>(_tablet, "SelectedGloveResourceId"), Is.EqualTo("character.glove.bluewhite.data"));
            Assert.That(Property<bool>(_tablet, "HasUnsavedChanges"), Is.False);
        }

        [UnityTest]
        public IEnumerator GlovePreviewInterruptsActionsAndFiresOneCompleteMagazineWithoutPlayerChanges()
        {
            yield return CreateTablet();
            Call(_tablet, "Open", _actor);
            yield return WaitForTask(Property<Task>(_tablet, "LoadingTask"));
            yield return WaitForTabletReady();
            Call(_tablet, "SetGloveMode", true);
            yield return WaitForGloveMode(_tablet, true);
            object preview = Field(_tablet, "_glovePreview");
            Quaternion actorRotation = _actor.transform.rotation;
            IList weapons = (IList)Field(_tablet, "_gloveWeaponCards");
            foreach (object card in weapons)
            {
                Call(_tablet, "SelectGloveWeapon", Property<string>(card, "ResourceId"));
                yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
                Assert.That(Property<bool>(preview, "IsReady"), Is.True);
                Assert.That(Property<string>(Field(_tablet, "_status"), "text"), Is.Empty);
                Camera camera = (Camera)Field(preview, "_camera");
                Assert.That(camera.fieldOfView, Is.EqualTo(80f).Within(0.01f));
                Assert.That(camera.transform.localPosition, Is.EqualTo(Vector3.zero));
                Assert.That(camera.transform.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(camera.projectionMatrix.m02, Is.EqualTo((float)Field(preview, "_horizontalOffset")).Within(0.001f));
                GameObject flash = (GameObject)Field(preview, "_muzzleFlash");
                Assert.That(flash, Is.Not.Null);
                ParticleSystem[] particles = (ParticleSystem[])Field(preview, "_muzzleParticles");
                Assert.That(particles, Is.Not.Empty);
                Assert.That(flash.transform.parent, Is.SameAs(Property<Transform>(preview, "WeaponRoot")
                    .Find(Property<string>(Property<object>(Field(preview, "_definition"), "Ik"), "MuzzlePointPath"))));
                foreach (ParticleSystem particle in particles)
                {
                    Assert.That(particle.main.useUnscaledTime, Is.True);
                }
                Call(_tablet, "PreviewReload");
                Assert.That(Property<object>(preview, "CurrentAction").ToString(), Is.EqualTo("Reload").Or.EqualTo("PerRoundStart"));
                Call(_tablet, "PreviewEmptyReload");
                Assert.That(Property<object>(preview, "CurrentAction").ToString(), Is.EqualTo("EmptyReload").Or.EqualTo("PerRoundStart"));
                Animator arms = (Animator)Field(preview, "_arms");
                Assert.That(arms.IsInTransition(0), Is.False);
                Call(_tablet, "PreviewFire");
                Assert.That(Property<bool>(preview, "IsFiring"), Is.True);
                Assert.That(Property<int>(preview, "ShotsFired"), Is.EqualTo(1));
                Assert.That(flash.activeSelf, Is.True);
                Assert.That(particles[0].isPlaying, Is.True);
                bool emitted = particles[0].particleCount > 0;
                bool recoiled = Quaternion.Angle(camera.transform.localRotation, Quaternion.identity) > 0.1f;
                for (int frame = 0; frame < 3 && (!emitted || !recoiled); frame++)
                {
                    yield return null;
                    emitted = particles[0].particleCount > 0;
                    recoiled |= Quaternion.Angle(camera.transform.localRotation, Quaternion.identity) > 0.1f;
                }
                Assert.That(emitted, Is.True, "开火预览的枪口粒子必须实际产生可渲染粒子。");
                Assert.That(recoiled, Is.True, "开火预览相机必须随武器后坐力运动。");
                Transform rig = (Transform)Field(preview, "_rig");
                Assert.That(Vector3.Distance(rig.localPosition, Vector3.zero) +
                    Quaternion.Angle(rig.localRotation, Quaternion.identity),
                    Is.GreaterThan(0.005f), "开火预览枪身必须独立于相机后坐。");
                Call(_tablet, "PreviewReload");
                Assert.That(Property<bool>(preview, "IsFiring"), Is.False);
            }
            Call(_tablet, "SelectGloveWeapon", "weapon.m1911.data");
            yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
            int capacity = Property<int>(Property<object>(Field(preview, "_definition"), "Ammo"), "MagazineCapacity");
            float previousScale = Time.timeScale;
            try
            {
                Time.timeScale = 0f;
                Call(_tablet, "PreviewFire");
                float deadline = Time.realtimeSinceStartup + 15f;
                while (Property<bool>(preview, "IsFiring") && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.That(Property<bool>(preview, "IsFiring"), Is.False);
                Assert.That(Property<int>(preview, "ShotsFired"), Is.EqualTo(capacity));
            }
            finally
            {
                Time.timeScale = previousScale;
            }
            Assert.That(_actor.transform.rotation, Is.EqualTo(actorRotation));
            Assert.That(Property<string>(_account, "GloveSkinResourceId"), Is.EqualTo("character.glove.default.data"));
        }

        [UnityTest]
        public IEnumerator GloveInstancesKeepOwnersAndCamerasSeparateAndReleaseAllResources()
        {
            yield return CreateTablet();
            _baseline = SnapshotReferences();
            Call(_tablet, "Open", _actor);
            yield return WaitForTask(Property<Task>(_tablet, "LoadingTask"));
            yield return WaitForTabletReady();
            string otherAccountId = "glove.other." + Guid.NewGuid().ToString("N");
            object otherAccount = RuntimeType("AccountDataService").GetMethod("ForAccount").Invoke(null, new object[] { otherAccountId });
            GameObject secondHost = null;
            try
            {
                Task<GameObject> instantiate = (Task<GameObject>)_manager.GetType().GetMethod("InstantiateAsync",
                    new[] { typeof(string), typeof(Transform), typeof(bool) }).Invoke(_manager, new object[] { PrefabId, null, false });
                yield return WaitForTask(instantiate);
                secondHost = instantiate.Result;
                Component second = secondHost.GetComponent(RuntimeType("WeaponCharmTabletUI"));
                Call(second, "OpenForAccount", _actor, otherAccount);
                yield return WaitForTask(Property<Task>(second, "LoadingTask"));
                float deadline = Time.realtimeSinceStartup + 5f;
                while (Property<bool>(Field(second, "_presentation"), "IsTransitioning") && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                GameObject firstStage = (GameObject)Field(_preview, "_stageRoot");
                GameObject secondStage = (GameObject)Field(Field(second, "_preview"), "_stageRoot");
                Assert.That(Vector3.Distance(firstStage.transform.position, secondStage.transform.position), Is.GreaterThan(100f));
                Call(_tablet, "SetGloveMode", true);
                Call(second, "SetGloveMode", true);
                yield return WaitForGloveMode(_tablet, true);
                yield return WaitForGloveMode(second, true);
                object firstPreview = Field(_tablet, "_glovePreview");
                object secondPreview = Field(second, "_glovePreview");
                Camera firstCamera = (Camera)Field(firstPreview, "_camera");
                Transform secondWeapon = Property<Transform>(secondPreview, "WeaponRoot");
                Vector3 point = firstCamera.WorldToViewportPoint(secondWeapon.position);
                Assert.That(point.x < 0f || point.x > 1f || point.y < 0f || point.y > 1f ||
                    point.z < firstCamera.nearClipPlane || point.z > firstCamera.farClipPlane, Is.True);
                Call(_tablet, "SelectGlove", "character.glove.neon_green.data");
                Call(second, "SelectGlove", "character.glove.bluewhite.data");
                yield return WaitForTask(Property<Task>(_tablet, "PreviewTask"));
                yield return WaitForTask(Property<Task>(second, "PreviewTask"));
                Call(second, "SaveChanges");
                Assert.That(Property<string>(otherAccount, "GloveSkinResourceId"), Is.EqualTo("character.glove.bluewhite.data"));
                Assert.That(Property<string>(_account, "GloveSkinResourceId"), Is.EqualTo("character.glove.default.data"));
                Assert.That(Property<bool>(_tablet, "HasUnsavedChanges"), Is.True);
                object conflicting = Activator.CreateInstance(RuntimeType("GloveSkinEditSession"), _account);
                Call(conflicting, "Select", "character.glove.bluewhite.data");
                Call(_tablet, "SaveChanges");
                Assert.That(Call(conflicting, "TrySave"), Is.False);
                Assert.That(Property<string>(_account, "GloveSkinResourceId"), Is.EqualTo("character.glove.neon_green.data"));
                Call(second, "CloseImmediately");
                yield return null;
            }
            finally
            {
                if (secondHost)
                {
                    Call(_manager, "ReleaseInstance", secondHost);
                }
                AccountCache().Remove(otherAccountId);
            }
            Call(_tablet, "CloseImmediately");
            yield return WaitForClosed();
            AssertSessionReleased();
        }

        private static IEnumerator WaitForGloveMode(Component tablet, bool gloves)
        {
            float deadline = Time.realtimeSinceStartup + 10f;
            while ((Property<bool>(Field(tablet, "_presentation"), "IsTransitioning") ||
                Property<bool>(tablet, "IsGloveMode") != gloves) && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(Property<bool>(tablet, "IsGloveMode"), Is.EqualTo(gloves));
            yield return WaitForTask(Property<Task>(tablet, "PreviewTask"));
        }
    }
}
#endif
