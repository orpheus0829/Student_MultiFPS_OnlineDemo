using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class MatchHistoryServiceTests
    {
        private string _directory;
        private object _service;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(
                Path.GetTempPath(),
                "GunDemoMatchHistoryTests-" + Guid.NewGuid().ToString("N"));
            _service = Activator.CreateInstance(GetRuntimeType("MatchHistoryService"),
                _directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }

        [Test]
        public void RecordsAreIsolatedByAccountAndOldestArePruned()
        {
            Assert.That(AddRecord(_service, "account.a", MakeRecord("first"), 2), Is.True);
            Assert.That(AddRecord(_service, "account.a", MakeRecord("second"), 2), Is.True);
            Assert.That(AddRecord(_service, "account.a", MakeRecord("third"), 2), Is.True);
            Assert.That(AddRecord(_service, "account.b", MakeRecord("other"), 2), Is.True);

            object reloaded = Activator.CreateInstance(GetRuntimeType("MatchHistoryService"),
                _directory);
            IList accountA = GetRecords(reloaded, "account.a", 2);
            IList accountB = GetRecords(reloaded, "account.b", 2);
            Assert.That(accountA.Count, Is.EqualTo(2));
            Assert.That(GetMatchId(accountA[0]), Is.EqualTo("third"));
            Assert.That(GetMatchId(accountA[1]), Is.EqualTo("second"));
            Assert.That(accountB.Count, Is.EqualTo(1));
            Assert.That(GetMatchId(accountB[0]), Is.EqualTo("other"));

            Assert.That(GetRecords(reloaded, "account.a", 1).Count, Is.EqualTo(1));
            object loadedAgain = Activator.CreateInstance(
                GetRuntimeType("MatchHistoryService"), _directory);
            IList remaining = GetRecords(loadedAgain, "account.a", 2);
            Assert.That(remaining.Count, Is.EqualTo(1));
            Assert.That(GetMatchId(remaining[0]), Is.EqualTo("third"));
        }

        [Test]
        public void SameMatchIsNotWrittenTwice()
        {
            object record = MakeRecord("same-match");
            Assert.That(AddRecord(_service, "account.a", record, 3), Is.True);
            Assert.That(AddRecord(_service, "account.a", record, 3), Is.True);
            Assert.That(GetRecords(_service, "account.a", 3).Count, Is.EqualTo(1));
        }

        [Test]
        public void CompletedMatchPreservesFinalScoresAvatarMapAndSelectedLoadout()
        {
            ScriptableObject mode = ScriptableObject.CreateInstance(GetRuntimeType("ModeDefinitionSO"));
            ScriptableObject map = ScriptableObject.CreateInstance(GetRuntimeType("MapDefinitionSO"));
            try
            {
                SetField(mode, "_kind", Enum.Parse(GetRuntimeType("ModeKind"), "Custom"));
                SetField(mode, "_modeId", "mode.custom.bomb");
                SetField(mode, "_displayName", "自定义爆破");
                SetField(map, "_mapId", "map.test");
                SetField(map, "_displayName", "测试地图");
                SetField(map, "_previewResourceId", "map.test.preview");
                object local = MakeParticipant(4, 1, false, true, "avatar.custom");
                object bot = MakeParticipant(2, 0, true, false, "avatar.ignored");
                InvokeParticipant(local, "CaptureSelectedPrimaryWeapon", "weapon.ak.data");
                InvokeParticipant(bot, "CaptureSelectedPrimaryWeapon", "weapon.mp5.data");
                InvokeParticipant(local, "AddKill", 10);
                Type participantType = GetRuntimeType("MatchParticipant");
                IList roster = (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>)
                    .MakeGenericType(participantType));
                roster.Add(local);
                roster.Add(bot);
                object config = Activator.CreateInstance(GetRuntimeType("MatchConfig"),
                    new object[] { mode, null, map });
                object registry = config.GetType().GetProperty("Registry").GetValue(config);
                registry.GetType().GetMethod("Set", new[] { typeof(string), typeof(string) })
                    .Invoke(registry, new object[] { "rules.type", "bomb" });
                object record = Activator.CreateInstance(GetRuntimeType("MatchHistoryRecord"),
                    new object[] { config, roster, local, 1, 9, 8 });

                InvokeParticipant(local, "AddKill", 10);
                InvokeParticipant(local, "CaptureSelectedPrimaryWeapon", "weapon.changed.data");
                SetField(map, "_displayName", "已更改地图名");
                SetField(map, "_previewResourceId", "map.changed.preview");
                Assert.That(AddRecord(_service, "account.snapshot", record, 5), Is.True);
                object reloaded = Activator.CreateInstance(GetRuntimeType("MatchHistoryService"), _directory);
                object saved = GetRecords(reloaded, "account.snapshot", 5)[0];
                Assert.That(GetProperty(saved, "IsBomb"), Is.True);
                Assert.That(GetProperty(saved, "LocalTeam"), Is.EqualTo(1));
                Assert.That(GetProperty(saved, "HasScoreSnapshot"), Is.True);
                Assert.That(GetProperty(saved, "FriendlyScore"), Is.EqualTo(9));
                Assert.That(GetProperty(saved, "HostileScore"), Is.EqualTo(8));
                Assert.That(GetProperty(saved, "MapName"), Is.EqualTo("测试地图"));
                Assert.That(GetProperty(saved, "MapPreviewResourceId"), Is.EqualTo("map.test.preview"));
                IList players = (IList)GetProperty(saved, "Players");
                Assert.That(GetProperty(players[0], "AvatarId"), Is.EqualTo("avatar.custom"));
                Assert.That(GetProperty(players[0], "SelectedPrimaryWeaponResourceId"), Is.EqualTo("weapon.ak.data"));
                Assert.That(GetProperty(players[0], "Kills"), Is.EqualTo(1));
                Assert.That(GetProperty(players[1], "AvatarId"), Is.Empty);
                Assert.That(GetProperty(players[1], "ModelId"), Is.EqualTo("character.anbi"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mode);
                UnityEngine.Object.DestroyImmediate(map);
            }
        }

        [Test]
        public void LegacyBombHistoryKeepsUnknownRoundScoresAndFindsLocalTeam()
        {
            string json = @"{""_modeId"":""mode.bomb"",""_localSlot"":5,""_players"":[{""_slot"":5,""_team"":1,""_kills"":14}]}";
            object record = JsonUtility.FromJson(json, GetRuntimeType("MatchHistoryRecord"));
            Assert.That(GetProperty(record, "IsBomb"), Is.True);
            Assert.That(GetProperty(record, "LocalTeam"), Is.EqualTo(1));
            Assert.That(GetProperty(record, "HasScoreSnapshot"), Is.False);
            Assert.That(GetProperty(record, "FriendlyScore"), Is.Zero);
            Assert.That(GetProperty(record, "HostileScore"), Is.Zero);
        }

        [Test]
        public void SoloHistoryScoresUseLocalAndHighestOtherKillCountsForSnapshotsAndLegacyRecords()
        {
            ScriptableObject mode = ScriptableObject.CreateInstance(GetRuntimeType("ModeDefinitionSO"));
            try
            {
                SetField(mode, "_kind", Enum.Parse(GetRuntimeType("ModeKind"), "Solo"));
                SetField(mode, "_modeId", "mode.solo");
                SetField(mode, "_displayName", "个人战");
                object local = MakeParticipant(0, 0, false, true, string.Empty);
                object first = MakeParticipant(1, 1, true, false, string.Empty);
                object second = MakeParticipant(2, 2, true, false, string.Empty);
                InvokeParticipant(local, "AddKill", 1000);
                InvokeParticipant(local, "AddKill", 1000);
                InvokeParticipant(local, "AddKill", 1000);
                InvokeParticipant(local, "AddKill", 1000);
                InvokeParticipant(first, "AddKill", 1);
                InvokeParticipant(first, "AddKill", 1);
                InvokeParticipant(first, "AddKill", 1);
                InvokeParticipant(second, "AddKill", 1);
                InvokeParticipant(second, "AddKill", 1);
                Type participantType = GetRuntimeType("MatchParticipant");
                IList roster = (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(participantType));
                roster.Add(local);
                roster.Add(first);
                roster.Add(second);
                object config = Activator.CreateInstance(GetRuntimeType("MatchConfig"),
                    new object[] { mode, null, null });
                object registry = GetProperty(config, "Registry");
                registry.GetType().GetMethod("Set", new[] { typeof(string), typeof(string) })
                    .Invoke(registry, new object[] { "rules.type", "solo" });
                object snapshot = Activator.CreateInstance(GetRuntimeType("MatchHistoryRecord"),
                    new object[] { config, roster, local, 1, 999, 888 });
                Assert.That(GetProperty(snapshot, "FriendlyScore"), Is.EqualTo(4));
                Assert.That(GetProperty(snapshot, "HostileScore"), Is.EqualTo(3));
                string savedJson = JsonUtility.ToJson(snapshot);
                Assert.That(savedJson, Does.Contain("\"_friendlyScore\":4"));
                Assert.That(savedJson, Does.Contain("\"_hostileScore\":3"));

                string legacyJson = "{\"_modeId\":\"mode.solo\",\"_rulesType\":\"solo\",\"_localSlot\":0," +
                    "\"_players\":[{\"_slot\":0,\"_team\":0,\"_kills\":1}," +
                    "{\"_slot\":1,\"_team\":1,\"_kills\":3},{\"_slot\":2,\"_team\":2,\"_kills\":2}]}";
                object legacy = JsonUtility.FromJson(legacyJson, GetRuntimeType("MatchHistoryRecord"));
                Assert.That(GetProperty(legacy, "HasScoreSnapshot"), Is.False);
                Assert.That(GetProperty(legacy, "FriendlyScore"), Is.EqualTo(1));
                Assert.That(GetProperty(legacy, "HostileScore"), Is.EqualTo(3));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mode);
            }
        }

        private static object MakeParticipant(int slot, int team, bool ai, bool local, string avatar)
        {
            Type slotType = GetRuntimeType("MatchSlotConfig");
            object config = Activator.CreateInstance(slotType, new object[]
            {
                slot, team, ai ? "测试人机" : "测试玩家", ai, local, "character.anbi",
                Enum.Parse(GetRuntimeType("AIDifficulty"), "Normal"), string.Empty, null
            });
            slotType.GetMethod("SetAvatarId").Invoke(config, new object[] { avatar });
            return Activator.CreateInstance(GetRuntimeType("MatchParticipant"),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { config }, null);
        }

        private static void InvokeParticipant(object participant, string method, object value)
        {
            participant.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(participant, new[] { value });
        }

        private static void SetField(object owner, string field, object value)
        {
            owner.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(owner, value);
        }

        private static object GetProperty(object owner, string property)
        {
            return owner.GetType().GetProperty(property).GetValue(owner);
        }

        private static object MakeRecord(string id)
        {
            return JsonUtility.FromJson("{\"_matchId\":\"" + id + "\"}",
                GetRuntimeType("MatchHistoryRecord"));
        }

        private static bool AddRecord(object service, string accountId,
            object record, int maximumCount)
        {
            return (bool)service.GetType().GetMethod("AddRecord").Invoke(
                service, new[] { accountId, record, (object)maximumCount });
        }

        private static IList GetRecords(object service, string accountId,
            int maximumCount)
        {
            return (IList)service.GetType().GetMethod("GetRecords").Invoke(
                service, new object[] { accountId, maximumCount });
        }

        private static string GetMatchId(object record)
        {
            return (string)record.GetType().GetProperty("MatchId").GetValue(record);
        }

        private static Type GetRuntimeType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Assembly-CSharp 中缺少类型: " + typeName);
            return type;
        }
    }
}
