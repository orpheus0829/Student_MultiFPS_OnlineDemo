#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace GunDemo.Tests
{
    public sealed partial class LobbyStartScreenPlayModeTests
    {
        private Component _weaponDisplay;
        private object _entryResourceManager;
        private Task _entryPreviousInitialization;
        private Task _entryWeaponTask;
        private TaskCompletionSource<bool> _entryResourceGate;
        private TaskCompletionSource<bool> _entryCharacterGate;

        [UnityTest]
        public IEnumerator FirstEntryWaitsForCharacterAndWeaponsThenFinishesCoverBeforeMenuInput()
        {
            yield return AssertEntryLoadingSequence(false);
        }

        [UnityTest]
        public IEnumerator ReturningEntryWaitsForCharacterAndWeaponsThenUnlocksWithoutStartMenu()
        {
            yield return AssertEntryLoadingSequence(true);
        }

        private IEnumerator AssertEntryLoadingSequence(bool returning)
        {
            CreateScreenPlayer();
            Component model = _player.GetComponent(RuntimeType("LobbyCharacterModelCtrl"));
            yield return WaitUntil(() => Property<Task>(model, "InitialModelLoad").IsCompleted &&
                Property<string>(model, "CurrentModelId") == SavedModelId, 20f,
                "加载遮罩测试的真实保存角色未准备完成。");
            _entryResourceManager = RuntimeType("ResourceMgr").GetProperty("instance",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy).GetValue(null);
            Task initialization = (Task)Call(_entryResourceManager, "InitializeAsync");
            yield return WaitUntil(() => initialization.IsCompleted, 20f, "资源系统初始化未完成。");
            Assert.That(initialization.IsCompletedSuccessfully, Is.True);
            _entryCharacterGate = new TaskCompletionSource<bool>();
            model.GetType().GetField("<InitialModelLoad>k__BackingField", Private)
                .SetValue(model, _entryCharacterGate.Task);
            _entryPreviousInitialization = (Task)Field(_entryResourceManager, "_initializationTask");
            _entryResourceGate = new TaskCompletionSource<bool>();
            SetField(_entryResourceManager, "_initializationTask", _entryResourceGate.Task);
            CreateWeaponDisplay();
            _entryWeaponTask = Property<Task>(_weaponDisplay, "LoadingTask");
            Assert.That(_entryWeaponTask.IsCompleted, Is.False, "必须实际阻塞两把枪的资源加载。");
            RuntimeType("LobbyStartScreen").GetField("_shownThisSession", StaticPrivate).SetValue(null, returning);
            yield return CreateScreenHost(screen => EnsureEntryLoadingView(screen), false);
            Component view = (Component)Field(_screen, "_entryLoadingView");
            Assert.That(Property<bool>(_screen, "IsEntryLoading"), Is.True, "Awake 必须立即进入加载状态。");
            Assert.That(view.gameObject.activeInHierarchy, Is.True, "第一帧就必须显示遮罩。");
            Assert.That(((GameObject)Field(view, "_blackCover")).activeInHierarchy, Is.True);
            Assert.That(((RectTransform)Field(view, "_movingMask")).anchoredPosition.y, Is.EqualTo(0f).Within(0.001f));
            Assert.That(StaticProperty<bool>("GameplayModalSession", "IsAnyActive"), Is.True);
            Assert.That(StaticProperty<bool>("CameraControlAuthority", "IsControlled"), Is.True);
            yield return null;
            AssertEntryWaiting();
            Assert.That(Property<Task>(model, "InitialModelLoad").IsCompleted, Is.False);

            if (returning)
            {
                ReleaseEntryResourceGate();
                yield return WaitUntil(() => Property<bool>(_weaponDisplay, "IsReady"), 20f,
                    "返回大厅测试的真实两把枪未加载完成。");
                Assert.That(Property<Task>(model, "InitialModelLoad").IsCompleted, Is.False);
                AssertEntryWaiting();
                _entryCharacterGate.TrySetResult(true);
            }
            else
            {
                _entryCharacterGate.TrySetResult(true);
                yield return null;
                yield return null;
                AssertEntryWaiting();
                Assert.That(Property<Task>(model, "InitialModelLoad").IsCompletedSuccessfully, Is.True);
                Assert.That(Property<bool>(_weaponDisplay, "IsLoadingComplete"), Is.False);
                Assert.That(Property<GameObject>(_weaponDisplay, "PrimaryWeapon"), Is.Null);
                Assert.That(Property<GameObject>(_weaponDisplay, "SidearmWeapon"), Is.Null);
                ReleaseEntryResourceGate();
            }
            yield return WaitUntil(() => Property<bool>(_screen, "IsEntryReady"), 20f,
                "角色和两把枪加载结束后没有开始遮罩退场。");
            Assert.That(_entryWeaponTask.IsCompletedSuccessfully, Is.True);
            Assert.That(Property<bool>(_weaponDisplay, "IsReady"), Is.True);
            Assert.That(Property<GameObject>(_weaponDisplay, "PrimaryWeapon"), Is.Not.Null);
            Assert.That(Property<GameObject>(_weaponDisplay, "SidearmWeapon"), Is.Not.Null);
            Assert.That(Property<bool>(_screen, "IsEntryLoading"), Is.True, "内容完成后仍须等待遮罩退场。");
            Assert.That(view.gameObject.activeInHierarchy, Is.True);
            Assert.That(((GameObject)Field(view, "_blackCover")).activeSelf, Is.False);
            RectTransform mask = (RectTransform)Field(view, "_movingMask");
            Assert.That(mask.gameObject.activeInHierarchy, Is.True);
            Assert.That(mask.localScale, Is.EqualTo(new Vector3(1f, -1f, 1f)));
            Assert.That(Property<bool>(_player.GetComponent(RuntimeType("LobbyPlayerInputCtrl")),
                "IsGameplayInputBlocked"), Is.True, "退场动画期间仍须锁定大厅输入。");
            Assert.That(((CanvasGroup)Field(_screen, "_menuGroup")).interactable, Is.False);
            Call(_screen, "BeginGame");
            Assert.That(Property<bool>(_screen, "IsTransitioning"), Is.False, "遮罩退场时不能穿透开始按钮。");
            float firstY = mask.anchoredPosition.y;
            yield return null;
            Assert.That(Property<bool>(_screen, "IsEntryLoading"), Is.True);
            Assert.That(mask.anchoredPosition.y, Is.LessThanOrEqualTo(firstY));
            yield return WaitUntil(() => !Property<bool>(_screen, "IsEntryLoading"), 5f,
                "加载遮罩下拉动画未结束。");
            Assert.That(view.gameObject.activeSelf, Is.False);
            Assert.That(Property<bool>(_screen, "IsEntryReady"), Is.True);
            if (returning)
            {
                AssertRestored();
                Assert.That(Property<bool>(_screen, "IsReady"), Is.False);
            }
            else
            {
                Assert.That(Property<bool>(_screen, "IsOpen"), Is.True);
                Assert.That(Property<bool>(_screen, "IsReady"), Is.True);
                Assert.That(((CanvasGroup)Field(_screen, "_menuGroup")).interactable, Is.True);
                AssertPresentationLocked();
            }
        }

        private void AssertEntryWaiting()
        {
            Assert.That(Property<bool>(_screen, "IsEntryReady"), Is.False);
            Assert.That(Property<bool>(_screen, "IsEntryLoading"), Is.True);
            Assert.That(Property<bool>(_player.GetComponent(RuntimeType("LobbyPlayerInputCtrl")),
                "IsGameplayInputBlocked"), Is.True);
            Assert.That(((CanvasGroup)Field(_screen, "_menuGroup")).interactable, Is.False);
        }

        private void CreateWeaponDisplay()
        {
            if (_weaponDisplay) return;
            GameObject host = Own(new GameObject("大厅加载测试武器展示"));
            host.SetActive(false);
            Transform primary = new GameObject("主武器展示位置").transform;
            primary.SetParent(host.transform, false);
            Transform sidearm = new GameObject("副武器展示位置").transform;
            sidearm.SetParent(host.transform, false);
            sidearm.localPosition = Vector3.right;
            _weaponDisplay = host.AddComponent(RuntimeType("LobbyLoadoutWeaponDisplay"));
            SetField(_weaponDisplay, "_primaryWeaponPoint", primary);
            SetField(_weaponDisplay, "_sidearmWeaponPoint", sidearm);
            host.SetActive(true);
        }

        private void EnsureEntryLoadingView(Component screen)
        {
            Component view = (Component)Field(screen, "_entryLoadingView");
            if (!view)
            {
                GameObject host = Own(UnityEngine.Object.Instantiate(
                    LoadPrefab("Assets/Prefabs/UI/SceneLoading/SceneTransition.prefab"), screen.transform, false));
                view = host.GetComponent(RuntimeType("SceneTransitionView"));
                SetField(screen, "_entryLoadingView", view);
            }
            SetField(view, "_leaveDuration", 0.8f);
        }

        private void ReleaseEntryResourceGate()
        {
            if (_entryResourceGate == null) return;
            SetField(_entryResourceManager, "_initializationTask", _entryPreviousInitialization);
            _entryResourceGate.TrySetResult(true);
            _entryResourceGate = null;
        }

        private void ReleaseEntryLoadingGates()
        {
            _entryCharacterGate?.TrySetResult(true);
            _entryCharacterGate = null;
            ReleaseEntryResourceGate();
            _entryResourceManager = null;
            _entryPreviousInitialization = null;
            _entryWeaponTask = null;
        }
    }
}
#endif
