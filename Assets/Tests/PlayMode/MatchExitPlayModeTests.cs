using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class MatchExitPlayModeTests
    {
        [UnityTest]
        public IEnumerator LeavingAnActiveMatch_SettlesLocalLossOnce()
        {
            Type matchType = GetRuntimeType("MatchManager");
            Type accountType = GetRuntimeType("AccountDataService");
            Component manager = matchType.GetProperty("Current").GetValue(null) as Component;
            GameObject managerHost = null;
            FieldInfo storageField = accountType.GetField("_storage", BindingFlags.Static | BindingFlags.NonPublic);
            object previousStorage = storageField.GetValue(null);
            string directory = Path.Combine(Path.GetTempPath(), "GunDemoMatchExitTests-" + Guid.NewGuid().ToString("N"));
            string accountId = "match.exit." + Guid.NewGuid().ToString("N");
            object previousAccountId = accountType.GetProperty("ActiveAccountId").GetValue(null);
            ScriptableObject mode = null;

            try
            {
                storageField.SetValue(null, Activator.CreateInstance(
                    GetRuntimeType("LocalAccountDataStorage"), directory));
                if (!manager)
                {
                    managerHost = new GameObject("主动退出结算测试比赛管理器");
                    manager = managerHost.AddComponent(matchType);
                }

                mode = ScriptableObject.CreateInstance(GetRuntimeType("ModeDefinitionSO"));
                ConfigureMode(mode);
                ConfigureMatchForSettlement(manager, mode, accountId);
                MethodInfo leaving = matchType.GetMethod("HandleSceneReplacementStarting",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                leaving.Invoke(manager, null);

                Task task = matchType.GetProperty("MatchHistorySaveTask").GetValue(manager) as Task;
                while (task != null && !task.IsCompleted)
                {
                    yield return null;
                }

                object account = accountType.GetMethod("ForAccount").Invoke(null, new object[] { accountId });
                object statistics = accountType.GetProperty("CareerStatistics").GetValue(account);
                Assert.That(statistics.GetType().GetProperty("TotalMatches").GetValue(statistics), Is.EqualTo(1));
                Assert.That(statistics.GetType().GetProperty("Losses").GetValue(statistics), Is.EqualTo(1));
                Assert.That(statistics.GetType().GetProperty("Kills").GetValue(statistics), Is.EqualTo(0));
                Assert.That(((IList)accountType.GetProperty("MatchHistory").GetValue(account)).Count, Is.EqualTo(1));
            }
            finally
            {
                if (manager) matchType.GetMethod("StopMatch").Invoke(manager, null);
                if (managerHost) UnityEngine.Object.DestroyImmediate(managerHost);
                if (mode) UnityEngine.Object.DestroyImmediate(mode);
                storageField.SetValue(null, previousStorage);
                accountType.GetMethod("SetActiveAccountId").Invoke(null, new[] { previousAccountId });
                ((IDictionary)accountType.GetField("Accounts", BindingFlags.Static | BindingFlags.NonPublic)
                    .GetValue(null)).Remove(accountId);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [UnityTest]
        public IEnumerator FinishedMatchThenLeavingScene_DoesNotSettleTwice()
        {
            Type matchType = GetRuntimeType("MatchManager");
            Type accountType = GetRuntimeType("AccountDataService");
            Component manager = matchType.GetProperty("Current").GetValue(null) as Component;
            GameObject managerHost = null;
            FieldInfo storageField = accountType.GetField("_storage", BindingFlags.Static | BindingFlags.NonPublic);
            object previousStorage = storageField.GetValue(null);
            string directory = Path.Combine(Path.GetTempPath(), "GunDemoMatchFinishTests-" + Guid.NewGuid().ToString("N"));
            string accountId = "match.finish." + Guid.NewGuid().ToString("N");
            object previousAccountId = accountType.GetProperty("ActiveAccountId").GetValue(null);
            ScriptableObject mode = null;

            try
            {
                storageField.SetValue(null, Activator.CreateInstance(
                    GetRuntimeType("LocalAccountDataStorage"), directory));
                if (!manager)
                {
                    managerHost = new GameObject("正常结算幂等测试比赛管理器");
                    manager = managerHost.AddComponent(matchType);
                }

                mode = ScriptableObject.CreateInstance(GetRuntimeType("ModeDefinitionSO"));
                ConfigureMode(mode);
                ConfigureMatchForSettlement(manager, mode, accountId);
                matchType.GetMethod("FinishMatch").Invoke(manager, new object[] { 0 });
                matchType.GetMethod("HandleSceneReplacementStarting",
                    BindingFlags.Instance | BindingFlags.NonPublic).Invoke(manager, null);

                Task task = matchType.GetProperty("MatchHistorySaveTask").GetValue(manager) as Task;
                while (task != null && !task.IsCompleted)
                {
                    yield return null;
                }

                object account = accountType.GetMethod("ForAccount").Invoke(null, new object[] { accountId });
                object statistics = accountType.GetProperty("CareerStatistics").GetValue(account);
                Assert.That(statistics.GetType().GetProperty("TotalMatches").GetValue(statistics), Is.EqualTo(1));
                Assert.That(statistics.GetType().GetProperty("Wins").GetValue(statistics), Is.EqualTo(1));
                Assert.That(statistics.GetType().GetProperty("Losses").GetValue(statistics), Is.EqualTo(0));
                Assert.That(((IList)accountType.GetProperty("MatchHistory").GetValue(account)).Count, Is.EqualTo(1));
            }
            finally
            {
                if (manager) matchType.GetMethod("StopMatch").Invoke(manager, null);
                if (managerHost) UnityEngine.Object.DestroyImmediate(managerHost);
                if (mode) UnityEngine.Object.DestroyImmediate(mode);
                storageField.SetValue(null, previousStorage);
                accountType.GetMethod("SetActiveAccountId").Invoke(null, new[] { previousAccountId });
                ((IDictionary)accountType.GetField("Accounts", BindingFlags.Static | BindingFlags.NonPublic)
                    .GetValue(null)).Remove(accountId);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [UnityTest]
        public IEnumerator FinishedMatch_SavesOnlyTheLocalPersonalReplayToTheCapturedAccount()
        {
            Type matchType = GetRuntimeType("MatchManager");
            Type accountType = GetRuntimeType("AccountDataService");
            Component manager = matchType.GetProperty("Current").GetValue(null) as Component;
            GameObject managerHost = null;
            FieldInfo storageField = accountType.GetField("_storage", BindingFlags.Static | BindingFlags.NonPublic);
            object previousStorage = storageField.GetValue(null);
            object previousReplayService = null;
            string directory = Path.Combine(Path.GetTempPath(), "GunDemoPersonalReplay-" + Guid.NewGuid().ToString("N"));
            string accountId = "replay.owner." + Guid.NewGuid().ToString("N");
            string switchedAccountId = "replay.switched." + Guid.NewGuid().ToString("N");
            object previousAccountId = accountType.GetProperty("ActiveAccountId").GetValue(null);
            ScriptableObject mode = null;
            ScriptableObject map = null;
            try
            {
                storageField.SetValue(null, Activator.CreateInstance(
                    GetRuntimeType("LocalAccountDataStorage"), Path.Combine(directory, "accounts")));
                if (!manager)
                {
                    managerHost = new GameObject("个人回放结算测试管理器");
                    manager = managerHost.AddComponent(matchType);
                }
                previousReplayService = GetField(matchType, "_accountReplayService").GetValue(manager);
                object service = Activator.CreateInstance(GetRuntimeType("AccountReplayService"),
                    Path.Combine(directory, "replays"));
                SetField(matchType, manager, "_accountReplayService", service);
                mode = ScriptableObject.CreateInstance(GetRuntimeType("ModeDefinitionSO"));
                ConfigureMode(mode);
                ConfigureMatchForSettlement(manager, mode, accountId);
                object config = matchType.GetProperty("Config").GetValue(manager);
                map = ScriptableObject.CreateInstance(GetRuntimeType("MapDefinitionSO"));
                map.GetType().GetField("_mapId", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(map, "map.replay.test");
                config.GetType().GetField("_map", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(config, map);
                object clip = CreatePersonalReplayClip("mode.test.settlement", "map.replay.test");
                ((IDictionary)GetField(matchType, "_personalReplayClips").GetValue(manager)).Add(0, clip);
                SetField(matchType, manager, "_state", Enum.Parse(GetRuntimeType("MatchState"), "MatchOver"));
                accountType.GetMethod("SetActiveAccountId").Invoke(null, new object[] { switchedAccountId });

                matchType.GetMethod("SettleLocalMatch", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(manager, new object[] { 1 });
                Task task = (Task)matchType.GetProperty("MatchHistorySaveTask").GetValue(manager);
                while (!task.IsCompleted) yield return null;
                Assert.That(task.IsFaulted, Is.False);
                IList records = (IList)service.GetType().GetMethod("GetRecords")
                    .Invoke(service, new object[] { accountId });
                Assert.That(records.Count, Is.EqualTo(1));
                Assert.That(records[0].GetType().GetField("Kind").GetValue(records[0]).ToString(),
                    Is.EqualTo("PersonalBest"));
                Assert.That(((IList)service.GetType().GetMethod("GetRecords")
                    .Invoke(service, new object[] { switchedAccountId })).Count, Is.Zero);
                object account = accountType.GetMethod("ForAccount").Invoke(null, new object[] { accountId });
                IList history = (IList)accountType.GetProperty("MatchHistory").GetValue(account);
                Assert.That(records[0].GetType().GetField("MatchId").GetValue(records[0]),
                    Is.EqualTo(history[0].GetType().GetProperty("MatchId").GetValue(history[0])));
                object[] load = { accountId, records[0].GetType().GetField("ReplayId").GetValue(records[0]), null };
                Assert.That(service.GetType().GetMethod("TryLoadClip").Invoke(service, load), Is.True);
                Assert.That(JsonUtility.ToJson(load[2]), Is.EqualTo(JsonUtility.ToJson(clip)));
            }
            finally
            {
                if (manager)
                {
                    matchType.GetMethod("StopMatch").Invoke(manager, null);
                    SetField(matchType, manager, "_accountReplayService", previousReplayService);
                }
                if (managerHost) UnityEngine.Object.DestroyImmediate(managerHost);
                if (mode) UnityEngine.Object.DestroyImmediate(mode);
                if (map) UnityEngine.Object.DestroyImmediate(map);
                storageField.SetValue(null, previousStorage);
                accountType.GetMethod("SetActiveAccountId").Invoke(null, new[] { previousAccountId });
                IDictionary accounts = (IDictionary)accountType.GetField("Accounts", BindingFlags.Static | BindingFlags.NonPublic)
                    .GetValue(null);
                accounts.Remove(accountId);
                accounts.Remove(switchedAccountId);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [Test]
        public void SavedReplayConfiguration_OnlyBuildsMetadataAndDoesNotStartOrSettleAMatch()
        {
            Type matchType = GetRuntimeType("MatchManager");
            Component manager = matchType.GetProperty("Current").GetValue(null) as Component;
            GameObject managerHost = null;
            ScriptableObject mode = null;
            try
            {
                if (!manager)
                {
                    managerHost = new GameObject("历史回放元数据测试管理器");
                    manager = managerHost.AddComponent(matchType);
                }
                mode = ScriptableObject.CreateInstance(GetRuntimeType("ModeDefinitionSO"));
                ConfigureMode(mode);
                ConfigureMatchForSettlement(manager, mode, "replay.metadata.test");
                object config = matchType.GetProperty("Config").GetValue(manager);
                matchType.GetMethod("ConfigureSavedReplay").Invoke(manager, new[] { config });
                Assert.That(matchType.GetProperty("State").GetValue(manager).ToString(), Is.EqualTo("Idle"));
                Assert.That(((IList)matchType.GetProperty("Roster").GetValue(manager)).Count, Is.EqualTo(2));
                Assert.That(matchType.GetProperty("Rules").GetValue(manager), Is.Null);
                Assert.That(GetField(matchType, "_highlightTracker").GetValue(manager), Is.Null);
                Assert.That(GetField(matchType, "_replayRecorder").GetValue(manager), Is.Null);
                Assert.That(matchType.GetProperty("MatchHistorySaveTask").GetValue(manager), Is.Null);
                Assert.That(((IDictionary)matchType.GetProperty("PersonalReplayClips").GetValue(manager)).Count, Is.Zero);
            }
            finally
            {
                if (manager) matchType.GetMethod("StopMatch").Invoke(manager, null);
                if (managerHost) UnityEngine.Object.DestroyImmediate(managerHost);
                if (mode) UnityEngine.Object.DestroyImmediate(mode);
            }
        }

        private static object CreatePersonalReplayClip(string modeId, string mapId)
        {
            object clip = Activator.CreateInstance(GetRuntimeType("MatchReplayClip"));
            Type type = clip.GetType();
            type.GetField("ModeId").SetValue(clip, modeId);
            type.GetField("MapId").SetValue(clip, mapId);
            type.GetField("HighlightSlot").SetValue(clip, 0);
            type.GetField("HighlightOwnerSlot").SetValue(clip, 0);
            type.GetField("Kind").SetValue(clip, Enum.Parse(GetRuntimeType("MatchReplayKind"), "PersonalBest"));
            type.GetField("EndTime").SetValue(clip, 2d);
            ((IList)type.GetField("Bootstraps").GetValue(clip)).Add(
                Activator.CreateInstance(GetRuntimeType("MatchReplayBootstrap")));
            IList instructions = (IList)type.GetField("Instructions").GetValue(clip);
            for (int i = 0; i < 2; i++)
            {
                object instruction = Activator.CreateInstance(GetRuntimeType("MatchReplayInstruction"));
                FieldInfo stampField = instruction.GetType().GetField("Stamp");
                object stamp = stampField.GetValue(instruction);
                stamp.GetType().GetField("MatchTime").SetValue(stamp, (double)i);
                stamp.GetType().GetField("Sequence").SetValue(stamp, (long)i);
                stampField.SetValue(instruction, stamp);
                instructions.Add(instruction);
            }
            return clip;
        }

        [Test]
        public void SceneReplacement_ClearsMatchAndRestoresFinalScoreboardBeforeUnload()
        {
            Type matchType = GetRuntimeType("MatchManager");
            Type stateType = GetRuntimeType("MatchState");
            Type scoreboardType = GetRuntimeType("ScoreboardUI");
            Type transitionType = GetRuntimeType("SceneTransitionService");
            Type tacticalType = GetRuntimeType("AITacticalCoordinator");
            Component existingManager = matchType.GetProperty("Current").GetValue(null) as Component;
            Component manager = existingManager;
            GameObject managerHost = null;
            GameObject scoreboardHost = null;
            GameObject resultRoot = null;
            GameObject oldActor = null;

            try
            {
                if (!manager)
                {
                    managerHost = new GameObject("退出测试比赛管理器");
                    manager = managerHost.AddComponent(matchType);
                }

                FieldInfo stateField = GetField(matchType, "_state");
                FieldInfo sceneHandleField = GetField(matchType, "_matchSceneHandle");
                Assert.That(stateField.GetValue(manager).ToString(), Is.EqualTo("Idle"));
                stateField.SetValue(manager, Enum.Parse(stateType, "MatchOver"));
                int activeHandle = SceneManager.GetActiveScene().handle;
                sceneHandleField.SetValue(manager, activeHandle);
                oldActor = new GameObject("旧场景被暂停的角色组件");
                Camera oldActorCamera = oldActor.AddComponent<Camera>();
                oldActorCamera.enabled = false;
                GetField(matchType, "_postMatchGameplaySuspended").SetValue(manager, true);
                IList suspended = GetField(matchType, "_postMatchSuspendedBehaviours")
                    .GetValue(manager) as IList;
                Assert.That(suspended, Is.Not.Null);
                suspended.Add(oldActorCamera);
                MethodInfo ensureBombPlan = tacticalType.GetMethod("EnsureBombPlan");
                MethodInfo getBombPlan = tacticalType.GetMethod("GetBombPlan");
                tacticalType.GetMethod("ClearMatchPlans").Invoke(null, null);
                ensureBombPlan.Invoke(null, new object[] { 1, 1, 0.1f, true });
                Assert.That(getBombPlan.Invoke(null, new object[] { 1 }).ToString(),
                    Is.EqualTo("Eco"));

                scoreboardHost = new GameObject("退出测试战绩板");
                scoreboardHost.SetActive(false);
                GameObject panel = new GameObject("Tab 战绩页");
                panel.transform.SetParent(scoreboardHost.transform);
                GameObject top = new GameObject("顶部比分");
                top.transform.SetParent(scoreboardHost.transform);
                Type labelType = Type.GetType("TMPro.TextMeshProUGUI, Unity.TextMeshPro");
                Assert.That(labelType, Is.Not.Null);
                Component label = new GameObject("比分文字").AddComponent(labelType);
                label.transform.SetParent(top.transform);

                Component scoreboard = scoreboardHost.AddComponent(scoreboardType);
                SetField(scoreboardType, scoreboard, "_panel", panel);
                SetField(scoreboardType, scoreboard, "_topScorePanel", top);
                SetField(scoreboardType, scoreboard, "_friendlyScoreText", label);
                SetField(scoreboardType, scoreboard, "_hostileScoreText", label);
                SetField(scoreboardType, scoreboard, "_scoreCaptionText", label);
                SetField(scoreboardType, scoreboard, "_roundProgressText", label);
                SetField(scoreboardType, scoreboard, "_roundTimerText", label);
                scoreboardHost.SetActive(true);

                resultRoot = new GameObject("退出测试结算页");
                scoreboardType.GetMethod("BeginReplayOverride").Invoke(scoreboard, null);
                scoreboardType.GetMethod("SetPostMatchParent").Invoke(scoreboard,
                    new object[] { resultRoot.transform });
                scoreboardType.GetMethod("SetPostMatchVisible").Invoke(scoreboard,
                    new object[] { true });
                Assert.That(panel.transform.parent, Is.EqualTo(resultRoot.transform));
                Assert.That(panel.activeSelf, Is.True);
                Assert.That(top.activeSelf, Is.True);

                MethodInfo notify = transitionType.GetMethod("NotifySceneReplacementStarting",
                    BindingFlags.Static | BindingFlags.NonPublic);
                Assert.That(notify, Is.Not.Null);
                notify.Invoke(null, null);

                Assert.That(matchType.GetProperty("State").GetValue(manager).ToString(),
                    Is.EqualTo("Idle"));
                Assert.That(sceneHandleField.GetValue(manager), Is.EqualTo(-1));
                Assert.That(getBombPlan.Invoke(null, new object[] { 1 }).ToString(),
                    Is.EqualTo("Default"), "新比赛不能继承上一场爆破战术缓存。");
                Assert.That(oldActorCamera.enabled, Is.False,
                    "场景退出不能重新启用旧角色已暂停的行为。");
                Assert.That(panel.transform.parent, Is.EqualTo(scoreboardHost.transform),
                    "旧场景卸载前必须把 Tab 页从结算页收回。");
                Assert.That(panel.activeSelf, Is.False);
                Assert.That(top.activeSelf, Is.False);
                scoreboardType.GetMethod("SetPostMatchCinematic").Invoke(scoreboard,
                    new object[] { false });
                Assert.That(top.activeSelf, Is.False,
                    "赛后舞台 OnDisable 不得把 Idle 比分重新打开。");
            }
            finally
            {
                if (manager) matchType.GetMethod("StopMatch").Invoke(manager, null);
                if (scoreboardHost) UnityEngine.Object.DestroyImmediate(scoreboardHost);
                if (resultRoot) UnityEngine.Object.DestroyImmediate(resultRoot);
                if (oldActor) UnityEngine.Object.DestroyImmediate(oldActor);
                if (managerHost) UnityEngine.Object.DestroyImmediate(managerHost);
            }
        }

        [Test]
        public void ActiveSceneFallback_ClearsMatchWhenPreviousSceneIsNotMatchScene()
        {
            Type matchType = GetRuntimeType("MatchManager");
            Type stateType = GetRuntimeType("MatchState");
            Component existingManager = matchType.GetProperty("Current").GetValue(null) as Component;
            Component manager = existingManager;
            GameObject managerHost = null;

            try
            {
                if (!manager)
                {
                    managerHost = new GameObject("场景兜底测试管理器");
                    manager = managerHost.AddComponent(matchType);
                }

                FieldInfo stateField = GetField(matchType, "_state");
                FieldInfo sceneHandleField = GetField(matchType, "_matchSceneHandle");
                Assert.That(stateField.GetValue(manager).ToString(), Is.EqualTo("Idle"));
                stateField.SetValue(manager, Enum.Parse(stateType, "InRound"));
                sceneHandleField.SetValue(manager, int.MaxValue);

                MethodInfo handle = matchType.GetMethod("HandleActiveSceneChanged",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(handle, Is.Not.Null);
                handle.Invoke(manager, new object[] { default(Scene), default(Scene) });

                Assert.That(matchType.GetProperty("State").GetValue(manager).ToString(),
                    Is.EqualTo("Idle"));
                Assert.That(sceneHandleField.GetValue(manager), Is.EqualTo(-1));
            }
            finally
            {
                if (manager) matchType.GetMethod("StopMatch").Invoke(manager, null);
                if (managerHost) UnityEngine.Object.DestroyImmediate(managerHost);
            }
        }

        private static Type GetRuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Assembly-CSharp 中缺少类型: " + name);
            return type;
        }

        private static FieldInfo GetField(Type type, string name)
        {
            FieldInfo field = type.GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "缺少字段: " + name);
            return field;
        }

        private static void SetField(Type type, Component owner, string name, object value)
        {
            GetField(type, name).SetValue(owner, value);
        }

        private static void ConfigureMode(ScriptableObject mode)
        {
            Type modeType = GetRuntimeType("ModeDefinitionSO");
            modeType.GetMethod("ConfigureBuiltIn").Invoke(mode, new object[]
            {
                Enum.Parse(GetRuntimeType("ModeKind"), "TeamDeathmatch"),
                "mode.test.settlement",
                "结算测试",
                2,
                1,
                true,
                0f,
                Enum.Parse(GetRuntimeType("WinConditionType"), "Score"),
                10,
                0f,
                string.Empty,
                string.Empty,
                null
            });
        }

        private static void ConfigureMatchForSettlement(Component manager, ScriptableObject mode, string accountId)
        {
            Type managerType = manager.GetType();
            Type slotType = GetRuntimeType("MatchSlotConfig");
            Type participantType = GetRuntimeType("MatchParticipant");
            Type difficultyType = GetRuntimeType("AIDifficulty");
            object localSlot = Activator.CreateInstance(slotType, new object[]
            {
                0, 0, "本地玩家", false, true, string.Empty,
                Enum.Parse(difficultyType, "Normal"), string.Empty, null
            });
            object opponentSlot = Activator.CreateInstance(slotType, new object[]
            {
                1, 1, "对手", true, false, string.Empty,
                Enum.Parse(difficultyType, "Normal"), string.Empty, null
            });
            Type configType = GetRuntimeType("MatchConfig");
            object slots = Array.CreateInstance(slotType, 2);
            ((Array)slots).SetValue(localSlot, 0);
            ((Array)slots).SetValue(opponentSlot, 1);
            object config = Activator.CreateInstance(configType, new object[] { mode, slots, null });
            IList roster = (IList)GetField(managerType, "_roster").GetValue(manager);
            roster.Clear();
            roster.Add(Activator.CreateInstance(participantType,
                BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { localSlot }, null));
            roster.Add(Activator.CreateInstance(participantType,
                BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { opponentSlot }, null));
            SetField(managerType, manager, "_config", config);
            SetField(managerType, manager, "_historyAccountId", accountId);
            SetField(managerType, manager, "_state", Enum.Parse(GetRuntimeType("MatchState"), "InRound"));
            SetField(managerType, manager, "_matchSceneHandle", 1);
            SetField(managerType, manager, "_localMatchSettled", false);
            SetField(managerType, manager, "_matchHistorySaveTask", null);
            ((IDictionary)GetField(managerType, "_teamScores").GetValue(manager)).Clear();
            ((IDictionary)GetField(managerType, "_teamRoundWins").GetValue(manager)).Clear();
        }
    }
}
