using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class AccountCareerStatisticsTests
    {
        private string _directory;
        private string _storageDirectory;
        private object _account;
        private object _previousStorage;
        private FieldInfo _storageField;
        private string _accountId;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "GunDemoCareerTests", Guid.NewGuid().ToString("N"));
            _storageDirectory = Path.Combine(_directory, "storage");
            Type accountType = RuntimeType("AccountDataService");
            _storageField = accountType.GetField("_storage", BindingFlags.Static | BindingFlags.NonPublic);
            _previousStorage = _storageField.GetValue(null);
            _storageField.SetValue(null, Activator.CreateInstance(RuntimeType("LocalAccountDataStorage"), _storageDirectory));
            _accountId = "career.test." + Guid.NewGuid().ToString("N");
            _account = ReloadAccount();
        }

        [TearDown]
        public void TearDown()
        {
            _storageField?.SetValue(null, _previousStorage);
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [Test]
        public void SettledMatchesAccumulateOnceAndSurviveHistoryTrimmingAndReload()
        {
            object first = Record("career.one", true, true, 12, 3, 5, 4, 6, 0);
            object second = Record("career.two", false, true, 5, 5, 2, 1, 2, 1);
            Assert.That(Save(first), Is.True);
            Assert.That(Save(second), Is.True);
            Assert.That(((IList)Property(_account, "MatchHistory")).Count, Is.EqualTo(1));
            Assert.That(Save(first), Is.True);
            object statistics = Property(_account, "CareerStatistics");
            Assert.That(Property(statistics, "TotalMatches"), Is.EqualTo(2));
            Assert.That(Property(statistics, "Wins"), Is.EqualTo(1));
            Assert.That(Property(statistics, "Losses"), Is.EqualTo(1));
            Assert.That(Property(statistics, "Kills"), Is.EqualTo(17));
            Assert.That(Property(statistics, "Deaths"), Is.EqualTo(8));
            Assert.That(Property(statistics, "Assists"), Is.EqualTo(7));
            Assert.That(Property(statistics, "HeadshotKills"), Is.EqualTo(5));
            Assert.That(Property(statistics, "HighlightCount"), Is.EqualTo(1));
            Assert.That(Property(statistics, "BestKillStreak"), Is.EqualTo(6));
            Assert.That(Property(statistics, "BestMatchKills"), Is.EqualTo(12));
            Assert.That((float)Property(statistics, "WinRate"), Is.EqualTo(.5f));
            Assert.That((float)Property(statistics, "HeadshotRate"), Is.EqualTo(5f / 17f).Within(.0001f));
            Assert.That((float)Property(statistics, "KillDeathRatio"), Is.EqualTo(17f / 8f));
            Assert.That((float)Property(statistics, "KillDeathAssistRatio"), Is.EqualTo(3f));
            Assert.That((float)Property(statistics, "AverageKills"), Is.EqualTo(8.5f));
            statistics.GetType().GetField("_kills", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(statistics, 999);
            Assert.That(Property(Property(_account, "CareerStatistics"), "Kills"), Is.EqualTo(17));
            object reloaded = Property(ReloadAccount(), "CareerStatistics");
            Assert.That(Property(reloaded, "TotalMatches"), Is.EqualTo(2));
            Assert.That(Property(reloaded, "Kills"), Is.EqualTo(17));
        }

        [Test]
        public void FailedSaveDoesNotAdvanceCareerOrHistory()
        {
            Assert.That(Save(Record("career.saved", true, true, 8, 2, 1, 3, 5, 0)), Is.True);
            Directory.Move(_storageDirectory, Path.Combine(_directory, "backup"));
            File.WriteAllText(_storageDirectory, "阻止创建存储目录");
            LogAssert.Expect(LogType.Error, new Regex("保存账户数据失败"));
            Assert.That(Save(Record("career.failed", false, true, 99, 1, 0, 20, 20, 0)), Is.False);
            object statistics = Property(_account, "CareerStatistics");
            Assert.That(Property(statistics, "TotalMatches"), Is.EqualTo(1));
            Assert.That(Property(statistics, "Kills"), Is.EqualTo(8));
            Assert.That(((IList)Property(_account, "MatchHistory")).Count, Is.EqualTo(1));
        }

        [Test]
        public void LegacyMigrationDoesNotInventHeadshotsAndRetainedHistoryCannotEraseCareer()
        {
            IList records = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(RuntimeType("MatchHistoryRecord")));
            records.Add(Record("career.legacy", true, false, 20, 10, 3, 0, 0, -1));
            Assert.That(_account.GetType().GetMethod("SetMatchHistory").Invoke(_account, new[] { records }), Is.True);
            object statistics = Property(_account, "CareerStatistics");
            Assert.That(Property(statistics, "Kills"), Is.EqualTo(20));
            Assert.That(Property(statistics, "HasDetailedStatistics"), Is.False);
            Assert.That(Property(statistics, "IncludesLegacyMatches"), Is.True);
            records.Clear();
            Assert.That(_account.GetType().GetMethod("SetMatchHistory").Invoke(_account, new[] { records }), Is.True);
            Assert.That(Save(Record("career.current", true, true, 10, 2, 4, 4, 5, 0)), Is.True);
            statistics = Property(_account, "CareerStatistics");
            Assert.That(Property(statistics, "TotalMatches"), Is.EqualTo(2));
            Assert.That(Property(statistics, "Kills"), Is.EqualTo(30));
            Assert.That(Property(statistics, "LongestWinStreak"), Is.EqualTo(2));
            Assert.That((float)Property(statistics, "HeadshotRate"), Is.EqualTo(.4f));
        }

        [Test]
        public void MatchKillCountersShareOneRecordPathAndDeathEndsKillStreak()
        {
            object slot = Activator.CreateInstance(RuntimeType("MatchSlotConfig"));
            Type participantType = RuntimeType("MatchParticipant");
            object participant = Activator.CreateInstance(participantType, BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { slot }, null);
            MethodInfo kill = participantType.GetMethod("RecordKill", BindingFlags.Instance | BindingFlags.NonPublic);
            kill.Invoke(participant, new object[] { 100, true });
            kill.Invoke(participant, new object[] { 100, true });
            participantType.GetMethod("AddDeath", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(participant, null);
            kill.Invoke(participant, new object[] { 100, false });
            Assert.That(Property(participant, "Kills"), Is.EqualTo(3));
            Assert.That(Property(participant, "HeadshotKills"), Is.EqualTo(2));
            Assert.That(Property(participant, "BestKillStreak"), Is.EqualTo(2));
            Assert.That(Property(participant, "Deaths"), Is.EqualTo(1));
        }

        [Test]
        public void SettledWeaponStatisticsAddProficiencyOnceAndSurviveReload()
        {
            string json = "{\"_matchId\":\"mastery.match\",\"_modeId\":\"mode.test\",\"_modeName\":\"测试模式\",\"_localSlot\":0,\"_players\":[{\"_slot\":0,\"_weaponStatistics\":[{\"WeaponId\":\"weapon.ak.data\",\"WeaponName\":\"AK\",\"SilhouetteResourceId\":\"weapon.ak.silhouette\",\"Category\":0,\"Kills\":2,\"Score\":400,\"StreakKills\":1,\"KillReasons\":[{\"Reason\":1,\"Count\":1}]}]}]}";
            object record = JsonUtility.FromJson(json, RuntimeType("MatchHistoryRecord"));

            Assert.That(Save(record), Is.True);
            Assert.That(Save(record), Is.True);

            IList weapons = (IList)Property(_account, "WeaponProficiencies");
            Assert.That(weapons.Count, Is.EqualTo(1));
            object weapon = weapons[0];
            Assert.That(FieldValue(weapon, "WeaponId"), Is.EqualTo("weapon.ak.data"));
            Assert.That(FieldValue(weapon, "Kills"), Is.EqualTo(2));
            Assert.That(FieldValue(weapon, "Score"), Is.EqualTo(400L));
            Assert.That(FieldValue(weapon, "StreakKills"), Is.EqualTo(1));
            Assert.That(FieldValue(weapon, "Experience"), Is.EqualTo(275L));
            Assert.That(Property(weapon, "Level"), Is.EqualTo(3));

            IList modes = (IList)Property(Property(_account, "CareerStatistics"), "ModeMatchCounts");
            Assert.That(modes.Count, Is.EqualTo(1));
            Assert.That(FieldValue(modes[0], "ModeId"), Is.EqualTo("mode.test"));
            Assert.That(FieldValue(modes[0], "Matches"), Is.EqualTo(1));

            object reloaded = ReloadAccount();
            IList persistedWeapons = (IList)Property(reloaded, "WeaponProficiencies");
            Assert.That(persistedWeapons.Count, Is.EqualTo(1));
            Assert.That(FieldValue(persistedWeapons[0], "Experience"), Is.EqualTo(275L));
        }

        [Test]
        public void WeaponProficiencyExperienceUsesLogarithmicCurveAcrossAllLevels()
        {
            Type type = RuntimeType("AccountWeaponProficiency");
            MethodInfo required = type.GetMethod("ExperienceRequiredForLevel");
            Assert.That((float)required.Invoke(null, new object[] { 1 }), Is.EqualTo(80f).Within(.001f));
            Assert.That(Mathf.RoundToInt((float)required.Invoke(null, new object[] { 2 })), Is.EqualTo(158));
            Assert.That(Mathf.RoundToInt((float)required.Invoke(null, new object[] { 15 })), Is.EqualTo(386));
            Assert.That(Mathf.RoundToInt((float)required.Invoke(null, new object[] { 16 })), Is.EqualTo(393));
            Assert.That((float)required.Invoke(null, new object[] { 100 }), Is.EqualTo(600f).Within(.001f));
            int earlyIncrease = Mathf.RoundToInt((float)required.Invoke(null, new object[] { 3 })) -
                Mathf.RoundToInt((float)required.Invoke(null, new object[] { 2 }));
            int lateIncrease = Mathf.RoundToInt((float)required.Invoke(null, new object[] { 100 })) -
                Mathf.RoundToInt((float)required.Invoke(null, new object[] { 99 }));
            Assert.That(lateIncrease, Is.LessThan(earlyIncrease));
        }

        [Test]
        public void WeaponProficiencyStopsAtLevelOneHundredWithAFullBar()
        {
            Type proficiencyType = RuntimeType("AccountWeaponProficiency");
            Type statisticsType = RuntimeType("WeaponMatchStatistics");
            int maximumLevel = (int)proficiencyType.GetField("MaximumLevel").GetRawConstantValue();
            long maximumExperience = (long)proficiencyType.GetMethod("GetLevelThreshold")
                .Invoke(null, new object[] { maximumLevel });
            object proficiency = Activator.CreateInstance(proficiencyType);
            proficiencyType.GetField("Experience").SetValue(proficiency, maximumExperience - 1);
            object match = Activator.CreateInstance(statisticsType);
            statisticsType.GetField("Kills").SetValue(match, 2);
            statisticsType.GetField("Score").SetValue(match, 600);
            MethodInfo addMatch = proficiencyType.GetMethod("AddMatch");

            addMatch.Invoke(proficiency, new[] { match });
            long cappedExperience = (long)FieldValue(proficiency, "Experience");
            addMatch.Invoke(proficiency, new[] { match });

            Assert.That(FieldValue(proficiency, "Experience"), Is.EqualTo(maximumExperience));
            Assert.That(Property(proficiency, "Level"), Is.EqualTo(maximumLevel));
            Assert.That(Property(proficiency, "ExperienceIntoLevel"),
                Is.EqualTo(Property(proficiency, "ExperienceForNextLevel")));
            Assert.That(FieldValue(proficiency, "Kills"), Is.EqualTo(4));
            Assert.That(FieldValue(proficiency, "Score"), Is.EqualTo(1200L));
            Assert.That(cappedExperience, Is.EqualTo(maximumExperience));
            object[] getLevelArgs = { long.MaxValue, null };
            Assert.That(proficiencyType.GetMethod("GetLevel").Invoke(null, getLevelArgs),
                Is.EqualTo(maximumLevel));
        }

        private bool Save(object record)
        {
            return (bool)_account.GetType().GetMethod("SettleMatch").Invoke(_account, new[] { record, (object)1 });
        }

        private object ReloadAccount()
        {
            return Activator.CreateInstance(RuntimeType("AccountDataService"), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { _accountId }, null);
        }

        private static object Record(string id, bool win, bool detailed, int kills, int deaths, int assists, int headshots, int streak, int highlight)
        {
            string json = "{\"_matchId\":\"" + id + "\",\"_outcome\":" + (win ? 1 : 0) + ",\"_localSlot\":0,\"_hasCareerDetails\":" +
                (detailed ? "true" : "false") + ",\"_highlightSlot\":" + highlight + ",\"_players\":[{\"_slot\":0,\"_kills\":" + kills +
                ",\"_deaths\":" + deaths + ",\"_assists\":" + assists + ",\"_headshotKills\":" + headshots + ",\"_bestKillStreak\":" + streak + ",\"_score\":1500}]}";
            return JsonUtility.FromJson(json, RuntimeType("MatchHistoryRecord"));
        }

        private static object Property(object value, string name)
        {
            return value.GetType().GetProperty(name).GetValue(value);
        }

        private static object FieldValue(object value, string name)
        {
            return value.GetType().GetField(name).GetValue(value);
        }

        private static Type RuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null);
            return type;
        }
    }
}
