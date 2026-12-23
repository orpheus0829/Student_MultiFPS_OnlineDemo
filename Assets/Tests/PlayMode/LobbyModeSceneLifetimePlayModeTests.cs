using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class LobbyModeSceneLifetimePlayModeTests
    {
        [UnityTest]
        public IEnumerator NewLobbySceneClearsShootingRangeMode()
        {
            Type interactionType = Type.GetType(
                "LobbyCombatModeInteraction, Assembly-CSharp");
            Assert.That(interactionType, Is.Not.Null);
            FieldInfo activeMode = interactionType.GetField(
                "_activeMode", BindingFlags.Static | BindingFlags.NonPublic);
            FieldInfo modeSceneHandle = interactionType.GetField(
                "_modeSceneHandle", BindingFlags.Static | BindingFlags.NonPublic);
            FieldInfo modeUiInstance = interactionType.GetField(
                "_modeUiInstance", BindingFlags.Static | BindingFlags.NonPublic);
            FieldInfo switching = interactionType.GetField(
                "_switching", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(activeMode, Is.Not.Null);
            Assert.That(modeSceneHandle, Is.Not.Null);
            Assert.That(modeUiInstance, Is.Not.Null);
            Assert.That(switching, Is.Not.Null);

            Scene originalScene = SceneManager.GetActiveScene();
            Scene replacementScene = SceneManager.CreateScene("LobbyModeLifetimeTest");
            int originalHandle = originalScene.handle;
            int replacementHandle = replacementScene.handle;
            object previousMode = activeMode.GetValue(null);
            int previousSceneHandle = (int)modeSceneHandle.GetValue(null);
            object previousUi = modeUiInstance.GetValue(null);
            bool previousSwitching = (bool)switching.GetValue(null);
            try
            {
                activeMode.SetValue(null, Enum.Parse(activeMode.FieldType, "ShootingRange"));
                modeSceneHandle.SetValue(null, originalHandle);
                Assert.That(SceneManager.SetActiveScene(replacementScene), Is.True);
                GameObject interaction = new GameObject("新大厅模式交互测试");
                interaction.AddComponent(interactionType);
                yield return null;

                Assert.That(activeMode.GetValue(null).ToString(), Is.EqualTo("Lobby"),
                    "新大厅不能沿用上一份大厅的靶场模式。");
                Assert.That((int)modeSceneHandle.GetValue(null),
                    Is.EqualTo(replacementHandle));

                activeMode.SetValue(null, Enum.Parse(activeMode.FieldType, "ShootingRange"));
                Assert.That(SceneManager.SetActiveScene(originalScene), Is.True);
                AsyncOperation unload = SceneManager.UnloadSceneAsync(replacementScene);
                Assert.That(unload, Is.Not.Null);
                yield return unload;
                Assert.That(activeMode.GetValue(null).ToString(), Is.EqualTo("Lobby"),
                    "场景卸载后不能留住靶场模式的静态状态。");
                Assert.That((int)modeSceneHandle.GetValue(null), Is.EqualTo(-1));
            }
            finally
            {
                SceneManager.SetActiveScene(originalScene);
                if (replacementScene.isLoaded)
                {
                    SceneManager.UnloadSceneAsync(replacementScene);
                }
                activeMode.SetValue(null, previousMode);
                modeSceneHandle.SetValue(null, previousSceneHandle);
                modeUiInstance.SetValue(null, previousUi);
                switching.SetValue(null, previousSwitching);
            }
        }
    }
}
