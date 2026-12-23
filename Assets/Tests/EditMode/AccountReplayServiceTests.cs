using System;
using System.Collections;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class AccountReplayServiceTests
    {
        private string _directory;
        private object _service;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(),
                "GunDemoReplayTests", Guid.NewGuid().ToString("N"));
            _service = NewService();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [Test]
        public void CompressedClipRoundTripsIndependentlyOfAccountSettings()
        {
            object clip = CreateClip();
            object record = CreateRecord("match.1", 0, 1);
            Assert.That(Save("account.a", record, clip), Is.True);
            _service = NewService();
            Assert.That(TryLoad("account.a", "match.1.replay", out object restored), Is.True);
            Assert.That(JsonUtility.ToJson(restored), Is.EqualTo(JsonUtility.ToJson(clip)));
            IList records = Records("account.a");
            Assert.That(records.Count, Is.EqualTo(1));
            Assert.That(Get(records[0], "Duration"), Is.EqualTo(4f));
            Assert.That(Get(records[0], "ModelId"), Is.EqualTo("character.ellen"));
            Assert.That(Directory.GetFiles(_directory, "*.replay.gz", SearchOption.AllDirectories).Length,
                Is.EqualTo(1));
        }

        [Test]
        public void LegacyImpactPresentationMigratesWithoutChangingGameplayOrSavedBytes()
        {
            object clip = CreateClip();
            IList instructions = (IList)Get(clip, "Instructions");
            object impactStep = Activator.CreateInstance(RuntimeType("MatchReplayInstruction"));
            object step = Activator.CreateInstance(RuntimeType("GameplaySimulationStep"));
            Set(step, "TargetId", "actor.5|BulletImpactCtrl");
            Set(step, "MethodName", "Update");
            Set(impactStep, "Step", step);
            instructions.Add(impactStep);
            object visualContinuation = Activator.CreateInstance(RuntimeType("MatchReplayInstruction"));
            Set(visualContinuation, "Kind", Enum.ToObject(RuntimeType("MatchReplayInstructionKind"), 3));
            Set(visualContinuation, "ContinuationId", "continuation.actor.5%7CBulletImpactCtrl%7CBulletImpactCtrl.await.12.45");
            instructions.Add(visualContinuation);
            object gameplayContinuation = Activator.CreateInstance(RuntimeType("MatchReplayInstruction"));
            Set(gameplayContinuation, "Kind", Get(visualContinuation, "Kind"));
            Set(gameplayContinuation, "ContinuationId", "continuation.actor.5%7CWeaponActionCtrl%7CWeaponActionCtrl.await.1.45");
            instructions.Add(gameplayContinuation);
            string expectedGameplay = JsonUtility.ToJson(gameplayContinuation);
            Assert.That(Save("account.a", CreateRecord("match.legacy", 0, 0), clip), Is.True);
            string path = Directory.GetFiles(_directory, "*.replay.gz", SearchOption.AllDirectories)[0];
            string document;
            using (FileStream file = File.OpenRead(path))
            using (GZipStream compressed = new GZipStream(file, CompressionMode.Decompress))
            using (StreamReader reader = new StreamReader(compressed)) document = reader.ReadToEnd();
            document = document.Replace("\"Version\":25", "\"Version\":22");
            using (FileStream file = File.Create(path))
            using (GZipStream compressed = new GZipStream(file, CompressionMode.Compress))
            using (StreamWriter writer = new StreamWriter(compressed)) writer.Write(document);
            byte[] original = File.ReadAllBytes(path);
            Assert.That(TryLoad("account.a", "match.legacy.replay", out object restored), Is.True);
            Assert.That(Get(restored, "Version"), Is.EqualTo(25));
            IList retained = (IList)Get(restored, "Instructions");
            Assert.That(retained.Count, Is.EqualTo(3));
            Assert.That(JsonUtility.ToJson(retained[2]), Is.EqualTo(expectedGameplay));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
            string upgraded = JsonUtility.ToJson(restored);
            Assert.That((bool)restored.GetType().GetMethod("TryUpgradeForPlayback").Invoke(restored, null), Is.True);
            Assert.That(JsonUtility.ToJson(restored), Is.EqualTo(upgraded));
        }

        [Test]
        public void CapacityEvictsOldestPersonalPerformanceBeforeAnyMatchBest()
        {
            Assert.That(Save("account.a", CreateRecord("best.old", 0, 0), CreateClip()), Is.True);
            for (int i = 1; i <= 5; i++)
                Assert.That(Save("account.a", CreateRecord("personal." + i, 1, i), CreateClip()), Is.True);
            IList records = Records("account.a");
            Assert.That(records.Count, Is.EqualTo(5));
            Assert.That(Get(records[0], "MatchId"), Is.EqualTo("personal.5"));
            Assert.That(TryLoad("account.a", "best.old.replay", out _), Is.True);
            Assert.That(TryLoad("account.a", "personal.1.replay", out _), Is.False);
            Assert.That(Directory.GetFiles(_directory, "*.replay.gz", SearchOption.AllDirectories).Length,
                Is.EqualTo(5));
        }

        [Test]
        public void FiveMatchBestsRejectLowerPriorityAndReplaceOldestWithNewMatchBest()
        {
            for (int i = 0; i < 5; i++)
                Assert.That(Save("account.a", CreateRecord("best." + i, 0, i), CreateClip()), Is.True);
            string indexPath = Directory.GetFiles(_directory, "index.json", SearchOption.AllDirectories)[0];
            string originalIndex = File.ReadAllText(indexPath);
            Assert.That(Save("account.a", CreateRecord("personal.new", 1, 5), CreateClip()), Is.True);
            Assert.That(File.ReadAllText(indexPath), Is.EqualTo(originalIndex));
            Assert.That(TryLoad("account.a", "personal.new.replay", out _), Is.False);
            Assert.That(Save("account.a", CreateRecord("best.new", 0, 6), CreateClip()), Is.True);
            Assert.That(TryLoad("account.a", "best.0.replay", out _), Is.False);
            Assert.That(TryLoad("account.a", "best.new.replay", out _), Is.True);
            Assert.That(Records("account.a").Count, Is.EqualTo(5));
            Assert.That(Directory.GetFiles(_directory, "*.replay.gz", SearchOption.AllDirectories).Length,
                Is.EqualTo(5));
        }

        [Test]
        public void DuplicateSettlementIsIdempotentAndReturnedRecordsAreSnapshots()
        {
            object record = CreateRecord("match.1", 1, 0);
            Assert.That(Save("account.a", record, CreateClip()), Is.True);
            Set(record, "ModeName", "caller mutated");
            object duplicate = CreateRecord("match.1", 0, 1);
            Set(duplicate, "ReplayId", "different.replay");
            Assert.That(Save("account.a", duplicate, CreateClip()), Is.True);
            IList records = Records("account.a");
            Assert.That(records.Count, Is.EqualTo(1));
            Assert.That(Get(records[0], "ModeName"), Is.EqualTo("团队竞技"));
            Set(records[0], "ModeName", "reader mutated");
            Assert.That(Get(Records("account.a")[0], "ModeName"), Is.EqualTo("团队竞技"));
            Assert.That(TryLoad("account.a", "different.replay", out _), Is.False);
            Assert.That(Directory.GetFiles(_directory, "*.replay.gz", SearchOption.AllDirectories).Length,
                Is.EqualTo(1));
        }

        [Test]
        public void AccountArchivesAreIsolatedEvenWithIdenticalReplayIds()
        {
            object firstClip = CreateClip();
            object secondClip = CreateClip();
            Set(firstClip, "HighlightPlayerName", "first");
            Set(secondClip, "HighlightPlayerName", "second");
            Assert.That(Save("../../account.a", CreateRecord("match.1", 0, 0), firstClip), Is.True);
            Assert.That(Save("account.b", CreateRecord("match.1", 1, 0), secondClip), Is.True);
            Assert.That(TryLoad("../../account.a", "match.1.replay", out object firstRestored), Is.True);
            Assert.That(TryLoad("account.b", "match.1.replay", out object secondRestored), Is.True);
            Assert.That(Get(firstRestored, "HighlightPlayerName"), Is.EqualTo("first"));
            Assert.That(Get(secondRestored, "HighlightPlayerName"), Is.EqualTo("second"));
            Assert.That(Records("account.c").Count, Is.Zero);
            Assert.That(Directory.GetDirectories(_directory).Length, Is.EqualTo(2));
        }

        [Test]
        public void FailedIndexCommitLeavesPreviousReplayAndRemovesUncommittedClip()
        {
            Assert.That(Save("account.a", CreateRecord("match.1", 0, 0), CreateClip()), Is.True);
            string indexPath = Directory.GetFiles(_directory, "index.json", SearchOption.AllDirectories)[0];
            string originalIndex = File.ReadAllText(indexPath);
            Directory.CreateDirectory(indexPath + ".tmp");
            LogAssert.Expect(LogType.Warning, new Regex("保存最佳回放目录失败"));
            Assert.That(Save("account.a", CreateRecord("match.2", 1, 1), CreateClip()), Is.False);
            Assert.That(File.ReadAllText(indexPath), Is.EqualTo(originalIndex));
            Assert.That(TryLoad("account.a", "match.1.replay", out _), Is.True);
            Assert.That(TryLoad("account.a", "match.2.replay", out _), Is.False);
            Assert.That(Directory.GetFiles(_directory, "*.replay.gz", SearchOption.AllDirectories).Length,
                Is.EqualTo(1));
        }

        [Test]
        public void CorruptOrForeignIndexCannotBeOverwrittenByNewSettlement()
        {
            Assert.That(Save("account.a", CreateRecord("match.1", 0, 0), CreateClip()), Is.True);
            string indexPath = Directory.GetFiles(_directory, "index.json", SearchOption.AllDirectories)[0];
            string corrupt = File.ReadAllText(indexPath).Replace("account.a", "account.b");
            File.WriteAllText(indexPath, corrupt);
            LogAssert.Expect(LogType.Warning, "最佳回放目录内容无效，已保留原文件。");
            Assert.That(Save("account.a", CreateRecord("match.2", 1, 1), CreateClip()), Is.False);
            Assert.That(File.ReadAllText(indexPath), Is.EqualTo(corrupt));
            Assert.That(Directory.GetFiles(_directory, "*.replay.gz", SearchOption.AllDirectories).Length,
                Is.EqualTo(1));
        }

        [Test]
        public void InvalidOrMismatchedClipIsRejectedWithoutCreatingFiles()
        {
            object record = CreateRecord("match.1", 0, 0);
            object clip = CreateClip();
            Set(clip, "Version", -1);
            Assert.That(Save("account.a", record, clip), Is.False);
            clip = CreateClip();
            Set(clip, "MapId", "map.other");
            Assert.That(Save("account.a", record, clip), Is.False);
            Assert.That(Directory.Exists(_directory), Is.False);
        }

        [Test]
        public void CorruptClipFailsWithoutRemovingTheArchiveOrIndex()
        {
            Assert.That(Save("account.a", CreateRecord("match.1", 0, 0), CreateClip()), Is.True);
            string clipPath = Directory.GetFiles(_directory, "*.replay.gz", SearchOption.AllDirectories)[0];
            byte[] invalid = { 1, 2, 3, 4, 5, 6 };
            File.WriteAllBytes(clipPath, invalid);
            LogAssert.Expect(LogType.Warning, new Regex("读取最佳回放失败"));
            Assert.That(TryLoad("account.a", "match.1.replay", out _), Is.False);
            Assert.That(File.ReadAllBytes(clipPath), Is.EqualTo(invalid));
            Assert.That(Records("account.a").Count, Is.EqualTo(1));
        }

        [Test]
        public async Task BackgroundSaveAndLoadKeepTheCompleteClipAndMetadataSnapshot()
        {
            object record = CreateRecord("match.async", 0, 0);
            object clip = CreateClip();
            Task save = (Task)_service.GetType().GetMethod("SaveReplayAsync").Invoke(_service,
                new[] { "account.a", record, clip });
            Set(record, "ModeName", "caller mutated after save began");
            await save;
            Assert.That(save.GetType().GetProperty("Result").GetValue(save), Is.True);
            Task load = (Task)_service.GetType().GetMethod("LoadClipAsync").Invoke(_service,
                new object[] { "account.a", "match.async.replay" });
            await load;
            object restored = load.GetType().GetProperty("Result").GetValue(load);
            Assert.That(JsonUtility.ToJson(restored), Is.EqualTo(JsonUtility.ToJson(clip)));
            Assert.That(Get(Records("account.a")[0], "ModeName"), Is.EqualTo("团队竞技"));
        }

        [Test]
        public void DownloadedVideoKeepsItsOriginalPathAfterDefaultDirectoryChanges()
        {
            string path = SeedDownloadedReplay();
            const string preference = "GunDemo.Replays.VideoDirectory";
            bool hadPreference = PlayerPrefs.HasKey(preference);
            string previous = PlayerPrefs.GetString(preference);
            try
            {
                PlayerPrefs.SetString(preference, Path.Combine(_directory, "new downloads"));
                _service = NewService();
                Assert.That(DownloadedPath(), Is.EqualTo(Path.GetFullPath(path)));
                Assert.That(Get(Records("account.a")[0], "DownloadedVideoPath"),
                    Is.EqualTo(Path.GetFullPath(path)));
            }
            finally
            {
                if (hadPreference) PlayerPrefs.SetString(preference, previous);
                else PlayerPrefs.DeleteKey(preference);
            }
        }

        [Test]
        public void ExternallyDeletedVideoBecomesUndownloadedWithoutRemovingReplay()
        {
            string path = SeedDownloadedReplay();
            File.Delete(path);
            Assert.That(DownloadedPath(), Is.Empty);
            _service = NewService();
            Assert.That(Get(Records("account.a")[0], "DownloadedVideoPath"), Is.Empty);
            Assert.That(TryLoad("account.a", "match.video.replay", out _), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RemovingReplayWithoutVideoDeletesOnlyItsAccountIndexEntryAndClip(bool videoRemovedExternally)
        {
            if (videoRemovedExternally) File.Delete(SeedDownloadedReplay());
            else Assert.That(Save("account.a", CreateRecord("match.video", 1, 0), CreateClip()), Is.True);
            Assert.That(Save("account.a", CreateRecord("match.keep", 0, 1), CreateClip()), Is.True);
            Assert.That(Save("account.b", CreateRecord("match.video", 0, 0), CreateClip()), Is.True);
            Assert.That(RemoveDownloadedReplay(), Is.True);
            _service = NewService();
            IList records = Records("account.a");
            Assert.That(records.Count, Is.EqualTo(1));
            Assert.That(Get(records[0], "ReplayId"), Is.EqualTo("match.keep.replay"));
            Assert.That(TryLoad("account.a", "match.video.replay", out _), Is.False);
            Assert.That(TryLoad("account.a", "match.keep.replay", out _), Is.True);
            Assert.That(TryLoad("account.b", "match.video.replay", out _), Is.True);
            Assert.That(Directory.GetFiles(_directory, "*.replay.gz",
                SearchOption.AllDirectories).Length, Is.EqualTo(2));
        }

        [Test]
        public void RemovingDownloadedReplayDeletesVideoIndexEntryAndClip()
        {
            string path = SeedDownloadedReplay();
            Assert.That(RemoveDownloadedReplay(), Is.True);
            Assert.That(File.Exists(path), Is.False);
            _service = NewService();
            Assert.That(Records("account.a").Count, Is.Zero);
            Assert.That(TryLoad("account.a", "match.video.replay", out _), Is.False);
            Assert.That(Directory.GetFiles(_directory, "*.replay.gz",
                SearchOption.AllDirectories), Is.Empty);
        }

        [Test]
        public void LockedVideoLeavesTheReplayAndClipAvailableForRetry()
        {
            string path = SeedDownloadedReplay();
            using (FileStream locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                LogAssert.Expect(LogType.Warning, new Regex("无法删除回放文件"));
                Assert.That(RemoveDownloadedReplay(), Is.False);
            }
            Assert.That(File.Exists(path), Is.True);
            Assert.That(Records("account.a").Count, Is.EqualTo(1));
            Assert.That(TryLoad("account.a", "match.video.replay", out _), Is.True);
            Assert.That(RemoveDownloadedReplay(), Is.True);
        }

        [Test]
        public void LockedClipLeavesBothFilesAndTheRecordAvailableForRetry()
        {
            string path = SeedDownloadedReplay();
            string clipPath = Directory.GetFiles(_directory, "*.replay.gz",
                SearchOption.AllDirectories)[0];
            using (FileStream locked = new FileStream(clipPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                LogAssert.Expect(LogType.Warning, new Regex("无法删除回放文件"));
                Assert.That(RemoveDownloadedReplay(), Is.False);
            }
            Assert.That(File.Exists(path), Is.True);
            Assert.That(Records("account.a").Count, Is.EqualTo(1));
            Assert.That(TryLoad("account.a", "match.video.replay", out _), Is.True);
        }

        [Test]
        public void FailedDeletionIndexCommitLeavesBothFilesAndOriginalIndex()
        {
            string path = SeedDownloadedReplay();
            string indexPath = Directory.GetFiles(_directory, "index.json",
                SearchOption.AllDirectories)[0];
            string original = File.ReadAllText(indexPath);
            Directory.CreateDirectory(indexPath + ".tmp");
            LogAssert.Expect(LogType.Warning, new Regex("保存最佳回放目录失败"));
            Assert.That(RemoveDownloadedReplay(), Is.False);
            Assert.That(File.Exists(path), Is.True);
            Assert.That(File.ReadAllText(indexPath), Is.EqualTo(original));
            Assert.That(TryLoad("account.a", "match.video.replay", out _), Is.True);
        }

        [Test]
        public void DownloadRegistrationRejectsMissingFilesAndOtherAccounts()
        {
            string path = SeedDownloadedReplay();
            Assert.That((bool)_service.GetType().GetMethod("SetDownloadedVideoPath").Invoke(_service,
                new object[] { "account.a", "match.video.replay", path + ".missing.avi" }), Is.False);
            Assert.That((bool)_service.GetType().GetMethod("SetDownloadedVideoPath").Invoke(_service,
                new object[] { "account.b", "match.video.replay", path }), Is.False);
            object[] args = { "account.b", "match.video.replay", null };
            Assert.That((bool)_service.GetType().GetMethod("RemoveReplay").Invoke(_service, args), Is.False);
            Assert.That(File.Exists(path), Is.True);
            Assert.That(DownloadedPath(), Is.EqualTo(Path.GetFullPath(path)));
        }

        private string SeedDownloadedReplay()
        {
            Assert.That(Save("account.a", CreateRecord("match.video", 0, 0), CreateClip()), Is.True);
            string directory = Path.Combine(_directory, "旧下载 目录");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "test replay.avi");
            File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4 });
            Assert.That((bool)_service.GetType().GetMethod("SetDownloadedVideoPath").Invoke(_service,
                new object[] { "account.a", "match.video.replay", path }), Is.True);
            return path;
        }

        private string DownloadedPath()
        {
            return (string)_service.GetType().GetMethod("GetDownloadedVideoPath").Invoke(_service,
                new object[] { "account.a", "match.video.replay" });
        }

        private bool RemoveDownloadedReplay()
        {
            object[] args = { "account.a", "match.video.replay", null };
            return (bool)_service.GetType().GetMethod("RemoveReplay").Invoke(_service, args);
        }

        private object NewService()
        {
            return Activator.CreateInstance(RuntimeType("AccountReplayService"), _directory);
        }

        private bool Save(string account, object record, object clip)
        {
            Set(clip, "Kind", Get(record, "Kind"));
            return (bool)_service.GetType().GetMethod("SaveReplay").Invoke(_service,
                new[] { account, record, clip });
        }

        private IList Records(string account)
        {
            return (IList)_service.GetType().GetMethod("GetRecords").Invoke(_service,
                new object[] { account });
        }

        private bool TryLoad(string account, string replayId, out object clip)
        {
            object[] args = { account, replayId, null };
            bool result = (bool)_service.GetType().GetMethod("TryLoadClip").Invoke(_service, args);
            clip = args[2];
            return result;
        }

        private static object CreateRecord(string match, int kind, int day)
        {
            object record = Activator.CreateInstance(RuntimeType("AccountReplayRecord"));
            Set(record, "ReplayId", match + ".replay");
            Set(record, "MatchId", match);
            Set(record, "CreatedAtUtc", new DateTime(2026, 12, 1, 0, 0, 0,
                DateTimeKind.Utc).AddDays(day).ToString("O"));
            Set(record, "ModeId", "mode.tdm");
            Set(record, "ModeName", "团队竞技");
            Set(record, "MapId", "map.test");
            Set(record, "MapName", "测试地图");
            Set(record, "MapPreviewResourceId", "map.test.preview");
            Set(record, "ModelId", "character.ellen");
            Set(record, "Kind", Enum.ToObject(RuntimeType("MatchReplayKind"), kind));
            return record;
        }

        private static object CreateClip()
        {
            object clip = Activator.CreateInstance(RuntimeType("MatchReplayClip"));
            Set(clip, "ModeId", "mode.tdm");
            Set(clip, "MapId", "map.test");
            Set(clip, "HighlightSlot", 2);
            Set(clip, "HighlightOwnerSlot", 2);
            Set(clip, "HighlightPlayerName", "测试玩家");
            Set(clip, "StartTime", 121.125d);
            Set(clip, "PeakTime", 123.25d);
            Set(clip, "EndTime", 125.125d);
            object bootstrap = Activator.CreateInstance(RuntimeType("MatchReplayBootstrap"));
            Set(bootstrap, "SceneName", "TestScene");
            ((IList)Get(clip, "Bootstraps")).Add(bootstrap);
            IList instructions = (IList)Get(clip, "Instructions");
            for (int i = 0; i < 2; i++)
            {
                object instruction = Activator.CreateInstance(RuntimeType("MatchReplayInstruction"));
                object stamp = Get(instruction, "Stamp");
                Set(stamp, "MatchTime", 121.125d + i);
                Set(stamp, "RoundTime", 21.0625d + i);
                Set(stamp, "Sequence", (1L << 54) + i);
                Set(instruction, "Stamp", stamp);
                Set(instruction, "Kind", Enum.ToObject(RuntimeType("MatchReplayInstructionKind"), 0));
                object clock = Activator.CreateInstance(RuntimeType("GameplaySimulationStep"));
                Set(clock, "TargetId", "actor.2");
                Set(clock, "MethodName", "Update");
                Set(clock, "DeltaTime", 1f / 60f);
                Set(clock, "Time", 121.125d + i);
                Set(instruction, "Step", clock);
                instructions.Add(instruction);
            }
            return clip;
        }

        private static object Get(object target, string name)
        {
            return target.GetType().GetField(name).GetValue(target);
        }

        private static void Set(object target, string name, object value)
        {
            target.GetType().GetField(name).SetValue(target, value);
        }

        private static Type RuntimeType(string name)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(name);
                if (type != null) return type;
            }
            Assert.Fail("运行时类型不存在：" + name);
            return null;
        }
    }
}
