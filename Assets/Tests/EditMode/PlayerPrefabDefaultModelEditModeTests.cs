using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class PlayerPrefabDefaultModelEditModeTests
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Characters/Player.prefab";
        private const string AiPrefabPath = "Assets/Prefabs/Characters/IdleAIPlayer.prefab";
        private const string DefaultModelId = "character.anbi";
        private const string WindowSourcePath = "Scripts/Player/Editor/CombatDebugWindow.cs";
        private const string LauncherSourcePath = "Scripts/Match/Editor/MatchDebugLauncher.cs";

        private static readonly string[] ForbiddenDebugWriteTokens =
        {
            "EditorPrefs",
            "PlayerPrefs",
            "SerializedObject",
            "PrefabUtility",
            "SaveAssets",
            "CreateAsset",
            "SetDirty",
            "ApplyModifiedProperties",
            "Undo.RecordObject",
            "File.Write",
            "CombatDebugDefaultModel"
        };

        private static readonly string ResultLogPath = Path.GetFullPath(
            Path.Combine(Application.dataPath, "..", "Temp", "AgentReports",
                "spec003-editmode-results.txt"));

        [TearDown]
        public void RecordResult()
        {
            string directory = Path.GetDirectoryName(ResultLogPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
            string status = "PASS " + TestContext.CurrentContext.Test.Name;
            if (TestContext.CurrentContext.Result.Outcome.Status != NUnit.Framework.Interfaces.TestStatus.Passed)
            {
                status = "FAIL " + TestContext.CurrentContext.Test.Name + " | " +
                    TestContext.CurrentContext.Result.Message.Replace('\n', ' ').Replace('\r', ' ');
            }
            File.AppendAllText(ResultLogPath, status + Environment.NewLine);
        }

        [Test]
        public void PlayerPrefab_InitialModelId_EqualsDefaultAnbi()
        {
            AssertPrefabInitialModelId(PlayerPrefabPath);
        }

        [Test]
        public void IdleAIPlayer_EffectiveInitialModelId_EqualsAnbi()
        {
            AssertPrefabInitialModelId(AiPrefabPath);
        }

        [Test]
        public void CombatDebugWindow_DoesNotWritePersistentStateOrPrefs()
        {
            string source = ReadSource(WindowSourcePath);
            AssertSourceExcludes(source, WindowSourcePath, ForbiddenDebugWriteTokens);
        }

        [Test]
        public void MatchDebugLauncher_DoesNotWritePersistentStateOrPrefs()
        {
            string source = ReadSource(LauncherSourcePath);
            AssertSourceExcludes(source, LauncherSourcePath, ForbiddenDebugWriteTokens);
        }

        [Test]
        public void CombatDebugWindow_UsesOneWayRuntimeLookupOnly()
        {
            string source = ReadSource(WindowSourcePath);
            Assert.That(source.IndexOf("FindObjectsByType", StringComparison.Ordinal),
                Is.GreaterThanOrEqualTo(0), "战斗调试窗口应通过 FindObjectsByType 单向查找运行实例");
            Assert.That(source.IndexOf("MatchManager.Current", StringComparison.Ordinal),
                Is.GreaterThanOrEqualTo(0), "战斗调试窗口应通过 MatchManager.Current 读取当前对局");
            Assert.That(source.IndexOf("EditorApplication.playModeStateChanged", StringComparison.Ordinal),
                Is.GreaterThanOrEqualTo(0), "战斗调试窗口应在 Play Mode 切换时刷新");
        }

        private static void AssertPrefabInitialModelId(string prefabPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.That(prefab, Is.Not.Null, prefabPath + " 不存在");
            Type modelType = Type.GetType("PlayerCharacterModelCtrl, Assembly-CSharp");
            Assert.That(modelType, Is.Not.Null, "缺少 PlayerCharacterModelCtrl 类型");
            Component models = prefab.GetComponentInChildren(modelType, true) as Component;
            Assert.That(models, Is.Not.Null, prefabPath + " 缺少 PlayerCharacterModelCtrl");
            SerializedObject serialized = new SerializedObject(models);
            SerializedProperty initialModel = serialized.FindProperty("_initialModelId");
            Assert.That(initialModel, Is.Not.Null, "缺少 _initialModelId 字段");
            Assert.That(initialModel.stringValue, Is.EqualTo(DefaultModelId),
                prefabPath + " 生效初始模型是 " + initialModel.stringValue +
                "，不是 " + DefaultModelId);
        }

        private static string ReadSource(string relativePath)
        {
            string path = FullPath(relativePath);
            Assert.That(File.Exists(path), Is.True, path + " 不存在");
            return File.ReadAllText(path);
        }

        private static string FullPath(string assetRelativePath)
        {
            Assert.That(assetRelativePath.StartsWith("Assets/", StringComparison.Ordinal),
                Is.False, "传入路径不应再带 Assets/ 前缀：" + assetRelativePath);
            return Path.Combine(Application.dataPath, assetRelativePath);
        }

        private static void AssertSourceExcludes(
            string source, string sourcePath, string[] forbiddenTokens)
        {
            for (int i = 0; i < forbiddenTokens.Length; i++)
            {
                Assert.That(source.IndexOf(forbiddenTokens[i], StringComparison.Ordinal),
                    Is.LessThan(0),
                    sourcePath + " 不应出现 " + forbiddenTokens[i]);
            }
        }
    }
}
