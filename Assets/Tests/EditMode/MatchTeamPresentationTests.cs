using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class MatchTeamPresentationTests
    {
        private GameObject _managerObject;
        private object _manager;
        private System.Type _managerType;

        [SetUp]
        public void SetUp()
        {
            _managerObject = new GameObject("MatchTeamPresentationTests_Manager");
            _managerType = GetRuntimeType("MatchManager");
            _manager = _managerObject.AddComponent(_managerType);

            Object bomb = AssetDatabase.LoadMainAssetAtPath(
                "Assets/SO/Modes/Bomb.asset");
            Assert.That(bomb, Is.Not.Null);

            System.Type slotType = GetRuntimeType("MatchSlotConfig");
            System.Array slots = System.Array.CreateInstance(slotType, 3);
            slots.SetValue(CreateSlot(slotType, 0, 0, "红方玩家", false, false), 0);
            slots.SetValue(CreateSlot(slotType, 1, 1, "本地玩家", false, true), 1);
            slots.SetValue(CreateSlot(slotType, 2, 1, "蓝方队友", true, false), 2);

            System.Type configType = GetRuntimeType("MatchConfig");
            object config = System.Activator.CreateInstance(
                configType,
                new object[] { bomb, slots, null });

            SetPrivateField(_manager, "_config", config);
            object rosterConfig = configType.GetProperty("Slots").GetValue(config);
            InvokePrivate(_manager, "BuildRoster", rosterConfig);
        }

        [TearDown]
        public void TearDown()
        {
            if (_managerObject)
            {
                Object.DestroyImmediate(_managerObject);
            }
        }

        [Test]
        public void LocalTeamOne_IsAlwaysTheFriendlyBlueSide()
        {
            Assert.That(GetProperty<int>(_manager, "LocalTeam"), Is.EqualTo(1));
            Assert.That(IsFriendlyToLocal(1), Is.True);
            Assert.That(IsFriendlyToLocal(2), Is.True);
            Assert.That(IsFriendlyToLocal(0), Is.False);
        }

        [Test]
        public void AliveCountAndTopScoreUseTheSameFriendlyTeamMapping()
        {
            GetTeamValues("_teamScores")[0] = 3;
            GetTeamValues("_teamScores")[1] = 8;
            GetTeamValues("_teamRoundWins")[0] = 2;
            GetTeamValues("_teamRoundWins")[1] = 5;

            Assert.That(Invoke<int>(_manager, "GetFriendlyTeamScore"), Is.EqualTo(8));
            Assert.That(Invoke<int>(_manager, "GetHostileTeamScore"), Is.EqualTo(3));
            Assert.That(Invoke<int>(_manager, "GetFriendlyTeamRoundWins"), Is.EqualTo(5));
            Assert.That(Invoke<int>(_manager, "GetHostileTeamRoundWins"), Is.EqualTo(2));
        }

        [TestCase(6, 3, 7, 9)]
        [TestCase(4, 7, 5, 11)]
        public void BombTopScore_ShowsRedCurrentTargetForLiveAndReplayRounds(
            int regulationHalf, int overtimeHalf, int regulationTarget, int overtimeTarget)
        {
            object config = _managerType.GetProperty("Config").GetValue(_manager);
            object registry = config.GetType().GetProperty("Registry").GetValue(config);
            MethodInfo setInt = registry.GetType().GetMethod("Set",
                new[] { typeof(string), typeof(int) });
            setInt.Invoke(registry, new object[] { "bomb.regulationHalfRounds", regulationHalf });
            setInt.Invoke(registry, new object[] { "bomb.overtimeHalfRounds", overtimeHalf });
            _managerType.GetMethod("InitializeRoundStructure",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_manager, null);

            GameObject host = new GameObject("爆破顶部目标分数测试");
            host.SetActive(false);
            try
            {
                GameObject top = new GameObject("顶部比分");
                top.transform.SetParent(host.transform);
                System.Type labelType = System.Type.GetType(
                    "TMPro.TextMeshProUGUI, Unity.TextMeshPro", true);
                Component label = new GameObject("回合进度").AddComponent(labelType);
                label.transform.SetParent(top.transform);
                object scoreboard = host.AddComponent(GetRuntimeType("ScoreboardUI"));
                SetPrivateField(scoreboard, "_manager", _manager);
                SetPrivateField(scoreboard, "_topScorePanel", top);
                SetPrivateField(scoreboard, "_friendlyScoreText", label);
                SetPrivateField(scoreboard, "_hostileScoreText", label);
                SetPrivateField(scoreboard, "_scoreCaptionText", label);
                SetPrivateField(scoreboard, "_roundProgressText", label);
                PropertyInfo text = labelType.GetProperty("text");

                MethodInfo setTop = scoreboard.GetType().GetMethod("SetTopScores",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                setTop.Invoke(scoreboard, new object[] { 0, 0, "爆破" });
                Assert.That(text.GetValue(label), Does.StartWith("0/" + regulationHalf * 2));
                Assert.That(text.GetValue(label), Does.Contain(
                    "<color=#FF3330>" + regulationTarget + "</color>"));

                int overtimeTotal = regulationHalf * 2 + overtimeHalf * 2;
                SetPrivateField(_manager, "_totalRoundCount", overtimeTotal);
                setTop.Invoke(scoreboard, new object[] { regulationHalf, regulationHalf, "爆破" });
                Assert.That(text.GetValue(label), Does.Contain(
                    "<color=#FF3330>" + overtimeTarget + "</color>"));

                SetPrivateField(_manager, "_totalRoundCount", regulationHalf * 2);
                object frame = System.Activator.CreateInstance(GetRuntimeType("MatchReplayFrame"));
                frame.GetType().GetField("TotalRoundCount").SetValue(frame, overtimeTotal);
                frame.GetType().GetField("CompletedRoundCount").SetValue(frame, regulationHalf * 2);
                scoreboard.GetType().GetMethod("BeginReplayOverride").Invoke(scoreboard, null);
                scoreboard.GetType().GetMethod("ApplyReplaySnapshot")
                    .Invoke(scoreboard, new[] { frame });
                Assert.That(text.GetValue(label), Does.StartWith(
                    regulationHalf * 2 + "/" + overtimeTotal));
                Assert.That(text.GetValue(label), Does.Contain(
                    "<color=#FF3330>" + overtimeTarget + "</color>"),
                    "历史回放必须按当时的加时状态显示目标，不能读取当前管理器的常规赛阶段。");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        private Dictionary<int, int> GetTeamValues(string fieldName)
        {
            FieldInfo field = _managerType.GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            return (Dictionary<int, int>)field.GetValue(_manager);
        }

        private bool IsFriendlyToLocal(int slot)
        {
            object participant = _managerType.GetMethod("GetParticipantBySlot")
                .Invoke(_manager, new object[] { slot });
            return (bool)_managerType.GetMethod("IsFriendlyToLocal")
                .Invoke(_manager, new[] { participant });
        }

        private static object CreateSlot(
            System.Type slotType,
            int slot,
            int team,
            string name,
            bool isAi,
            bool isLocal)
        {
            System.Type difficultyType = GetRuntimeType("AIDifficulty");
            object normal = System.Enum.Parse(difficultyType, "Normal");
            return System.Activator.CreateInstance(
                slotType,
                new object[]
                {
                    slot, team, name, isAi, isLocal, string.Empty,
                    normal, string.Empty, null
                });
        }

        private static T GetProperty<T>(object target, string propertyName)
        {
            return (T)target.GetType().GetProperty(propertyName).GetValue(target);
        }

        private static T Invoke<T>(object target, string methodName)
        {
            return (T)target.GetType().GetMethod(methodName).Invoke(target, null);
        }

        private static System.Type GetRuntimeType(string typeName)
        {
            System.Type type = System.Type.GetType(typeName + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Assembly-CSharp 中缺少类型: " + typeName);
            return type;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            field.SetValue(target, value);
        }

        private static void InvokePrivate(object target, string methodName, object argument)
        {
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            method.Invoke(target, new[] { argument });
        }
    }
}
