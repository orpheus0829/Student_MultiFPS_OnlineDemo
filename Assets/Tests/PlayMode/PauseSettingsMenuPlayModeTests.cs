using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace GunDemo.Tests
{
    public sealed class PauseSettingsMenuPlayModeTests
    {
        [UnityTest]
        public IEnumerator ExternalSettingsReturnsToOwningModalWithoutOpeningPausePage()
        {
            Type menuType = GetRuntimeType("PauseSettingsMenuUI");
            Type bootstrapType = GetRuntimeType("PauseSettingsMenuBootstrap");
            Type modalType = GetRuntimeType("GameplayModalSession");
            Type cameraType = GetRuntimeType("CameraControlAuthority");
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            GameObject player = new GameObject("开始界面设置测试玩家");
            object ownerModal = Activator.CreateInstance(modalType, new object[] { this, player });
            Component menu = null;
            Keyboard keyboard = null;
            InputAction settingsAction = null;
            string previousOverride = null;
            bool wasEnabled = false;
            int closedCount = 0;
            CursorLockMode previousLock = Cursor.lockState;
            bool previousVisible = Cursor.visible;
            try
            {
                Task firstLoad = (Task)bootstrapType.GetMethod("GetOrCreateMenuAsync").Invoke(null, null);
                Task secondLoad = (Task)bootstrapType.GetMethod("GetOrCreateMenuAsync").Invoke(null, null);
                while (!firstLoad.IsCompleted || !secondLoad.IsCompleted) yield return null;
                Assert.That(firstLoad.IsFaulted, Is.False);
                Assert.That(secondLoad.IsFaulted, Is.False);
                menu = firstLoad.GetType().GetProperty("Result").GetValue(firstLoad) as Component;
                Assert.That(menu, Is.Not.Null);
                Assert.That(secondLoad.GetType().GetProperty("Result").GetValue(secondLoad), Is.SameAs(menu));
                Assert.That((bool)menuType.GetProperty("IsOpen").GetValue(menu), Is.False);

                object input = GetRuntimeType("InputMgr").GetProperty("instance",
                    BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
                object action = Enum.Parse(GetRuntimeType("GJInputAction"), "Settings");
                settingsAction = (InputAction)input.GetType().GetMethod("GetAction").Invoke(input, new[] { action });
                previousOverride = settingsAction.bindings[0].overridePath;
                wasEnabled = settingsAction.enabled;
                modalType.GetMethod("Acquire").Invoke(ownerModal, null);
                bool opened = (bool)menuType.GetMethod("OpenSettings").Invoke(menu,
                    new object[] { player, (Action)(() => closedCount++) });
                Assert.That(opened, Is.True);
                Assert.That((bool)menuType.GetProperty("IsOpen").GetValue(menu), Is.True);
                Assert.That(((GameObject)menuType.GetField("_settingsPage", fields).GetValue(menu)).activeSelf,
                    Is.True);
                Assert.That(((GameObject)menuType.GetField("_pausePage", fields).GetValue(menu)).activeSelf,
                    Is.False);

                Assert.That(menuType.GetField("_bindings", fields).GetValue(menu),
                    Is.SameAs(input.GetType().GetProperty("BindingService").GetValue(input)));
                object audio = GetRuntimeType("AudioMgr").GetProperty("instance",
                    BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
                object channel = Enum.Parse(GetRuntimeType("GJAudioVolumeChannel"), "Master");
                float volume = (float)audio.GetType().GetMethod("GetVolume").Invoke(audio, new[] { channel });
                Assert.That(((Slider)menuType.GetField("_masterSlider", fields).GetValue(menu)).value,
                    Is.EqualTo(volume).Within(0.0001f));
                yield return null;

                settingsAction.ApplyBindingOverride(0, "<Keyboard>/escape");
                settingsAction.Enable();
                keyboard = InputSystem.AddDevice<Keyboard>();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                InputSystem.Update();
                Assert.That(settingsAction.WasPressedThisFrame(), Is.True);
                menuType.GetMethod("Update", fields).Invoke(menu, null);

                Assert.That((bool)menuType.GetProperty("IsOpen").GetValue(menu), Is.False);
                Assert.That(closedCount, Is.EqualTo(1));
                Assert.That((bool)modalType.GetProperty("IsAnyActive").GetValue(null), Is.True);
                Assert.That((bool)cameraType.GetProperty("IsControlled").GetValue(null), Is.True);
                Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
                Assert.That(Cursor.visible, Is.True);
                Assert.That((bool)menuType.GetMethod("CanOpen", fields).Invoke(menu, null), Is.False);
                menuType.GetMethod("Update", fields).Invoke(menu, null);
                Assert.That((bool)menuType.GetProperty("IsOpen").GetValue(menu), Is.False);
            }
            finally
            {
                if (settingsAction != null)
                {
                    if (previousOverride == null) settingsAction.RemoveBindingOverride(0);
                    else settingsAction.ApplyBindingOverride(0, previousOverride);
                    if (!wasEnabled) settingsAction.Disable();
                }
                if (keyboard != null) InputSystem.RemoveDevice(keyboard);
                if (menu) menuType.GetMethod("Close", fields).Invoke(menu, null);
                modalType.GetMethod("Release").Invoke(ownerModal, null);
                UnityEngine.Object.Destroy(player);
                Cursor.lockState = previousLock;
                Cursor.visible = previousVisible;
            }
            yield return null;
        }

        [Test]
        public void SpectatorSwitchInput_IgnoresOpenModalMenu()
        {
            GameObject player = new GameObject("观战输入测试玩家");
            GameObject spectatorHost = new GameObject("观战输入测试");
            spectatorHost.SetActive(false);
            Type modalType = GetRuntimeType("GameplayModalSession");
            Type spectatorType = GetRuntimeType("LocalPlayerSpectatorCtrl");
            object modal = null;
            try
            {
                Component spectator = spectatorHost.AddComponent(spectatorType);
                FieldInfo moveHeld = spectatorType.GetField("_moveHeld",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo switchInput = spectatorType.GetMethod(
                    "HandleSpectatorSwitchInput",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(moveHeld, Is.Not.Null);
                Assert.That(switchInput, Is.Not.Null);

                modal = Activator.CreateInstance(modalType, new object[] { this, player });
                modalType.GetMethod("Acquire").Invoke(modal, null);
                moveHeld.SetValue(spectator, true);
                switchInput.Invoke(spectator, null);
                Assert.That((bool)moveHeld.GetValue(spectator), Is.False,
                    "设置菜单打开时，观战输入不应继续消费移动键。");
            }
            finally
            {
                if (modal != null) modalType.GetMethod("Release").Invoke(modal, null);
                UnityEngine.Object.DestroyImmediate(spectatorHost);
                UnityEngine.Object.DestroyImmediate(player);
            }
        }

        [UnityTest]
        public IEnumerator SettingsCanOpenDuringMatchPresentationAndRespawnButNotFinalResult()
        {
            Scene originalScene = SceneManager.GetActiveScene();
            Scene testScene = SceneManager.CreateScene("BattleFieldSettingsMenuTest");
            CursorLockMode originalLockMode = Cursor.lockState;
            bool originalCursorVisible = Cursor.visible;
            GameObject menuHost = null;
            GameObject player = null;
            GameObject postGameHost = null;
            GameObject matchHost = null;
            Component manager = null;
            FieldInfo stateField = null;
            object originalState = null;
            Type modalType = null;
            object modal = null;

            try
            {
                Assert.That(SceneManager.SetActiveScene(testScene), Is.True);

                Type menuType = GetRuntimeType("PauseSettingsMenuUI");
                Type matchType = GetRuntimeType("MatchManager");
                Type postGameType = GetRuntimeType("MatchPostGameUI");
                Type healthType = GetRuntimeType("CharacterHealth");
                Type stateType = GetRuntimeType("MatchState");

                player = new GameObject("设置菜单测试玩家");
                player.AddComponent(GetRuntimeType("PlayerControlAuthorityCtrl"));
                Component health = player.AddComponent(healthType);

                menuHost = new GameObject("设置菜单条件测试");
                menuHost.SetActive(false);
                Component menu = menuHost.AddComponent(menuType);
                MethodInfo canOpen = menuType.GetMethod(
                    "CanOpen", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(canOpen, Is.Not.Null);

                postGameHost = new GameObject("赛后展示条件测试");
                Component postGame = postGameHost.AddComponent(postGameType);
                GameObject resultRoot = new GameObject("最终结算测试根节点");
                resultRoot.transform.SetParent(postGameHost.transform);
                resultRoot.SetActive(false);
                postGameType.GetField("_resultRoot",
                    BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(postGame, resultRoot);
                menuType.GetField("_postGameUi",
                    BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(menu, postGame);

                manager = matchType.GetProperty("Current",
                    BindingFlags.Static | BindingFlags.Public).GetValue(null) as Component;
                if (!manager)
                {
                    matchHost = new GameObject("设置菜单测试比赛管理器");
                    manager = matchHost.AddComponent(matchType);
                }
                stateField = matchType.GetField("_state",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(stateField, Is.Not.Null);
                originalState = stateField.GetValue(manager);
                stateField.SetValue(manager, Enum.Parse(stateType, "MatchOver"));

                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                yield return null;

                Assert.That((bool)canOpen.Invoke(menu, null), Is.True,
                    "MatchOver 的队伍／个人 Pose 阶段仍应能打开设置。");

                GameObject replayHud = new GameObject("回放 HUD 测试根节点");
                replayHud.transform.SetParent(postGameHost.transform);
                CanvasGroup replayGroup = replayHud.AddComponent<CanvasGroup>();
                postGameType.GetField("_replayHud",
                    BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(postGame, replayGroup);
                postGameType.GetMethod("SetReplayHud").Invoke(postGame, new object[] { true });
                Assert.That((bool)canOpen.Invoke(menu, null), Is.True,
                    "MatchOver 的回放阶段仍应能打开设置。");

                resultRoot.SetActive(true);
                Assert.That((bool)canOpen.Invoke(menu, null), Is.False,
                    "最终结算会接管鼠标和界面，不应再打开设置。");

                modalType = GetRuntimeType("GameplayModalSession");
                modal = Activator.CreateInstance(modalType, new object[] { menu, player });
                modalType.GetMethod("Acquire").Invoke(modal, null);
                menuType.GetField("_modal", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(menu, modal);
                menuType.GetField("_open", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(menu, true);
                menuType.GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(menu, null);
                Assert.That((bool)menuType.GetProperty("IsOpen").GetValue(menu), Is.False,
                    "演出进入最终结算时，已打开的设置应自动关闭。");

                resultRoot.SetActive(false);
                stateField.SetValue(manager, Enum.Parse(stateType, "InRound"));
                yield return null;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;

                healthType.GetField("_isDead", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(health, true);
                Assert.That((bool)canOpen.Invoke(menu, null), Is.True,
                    "本地玩家死亡、等待复活时仍应能打开设置。");

                healthType.GetMethod("ResetHealth").Invoke(health, null);
                Assert.That((bool)canOpen.Invoke(menu, null), Is.True,
                    "复活后仍应能打开设置。");
            }
            finally
            {
                if (modal != null)
                {
                    modalType.GetMethod("Release").Invoke(modal, null);
                }
                SceneManager.SetActiveScene(originalScene);
                if (stateField != null && manager && originalState != null)
                {
                    stateField.SetValue(manager, originalState);
                }
                Cursor.lockState = originalLockMode;
                Cursor.visible = originalCursorVisible;
                if (menuHost) UnityEngine.Object.Destroy(menuHost);
                if (player) UnityEngine.Object.Destroy(player);
                if (postGameHost) UnityEngine.Object.Destroy(postGameHost);
                if (matchHost) UnityEngine.Object.Destroy(matchHost);
                SceneManager.UnloadSceneAsync(testScene);
            }
            yield return null;
        }

        private static Type GetRuntimeType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Assembly-CSharp 中缺少类型: " + typeName);
            return type;
        }
    }
}
