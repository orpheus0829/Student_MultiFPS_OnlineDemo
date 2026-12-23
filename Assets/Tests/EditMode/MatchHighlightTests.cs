using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq.Expressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class MatchHighlightTests
    {
        [TestCase("Assets/SO/Modes/Solo.asset")]
        [TestCase("Assets/SO/Modes/TeamDeathmatch.asset")]
        [TestCase("Assets/SO/Modes/Bomb.asset")]
        public void BuiltInMode_ContainsHighlightConfiguration(string assetPath)
        {
            UnityEngine.Object mode = AssetDatabase.LoadMainAssetAtPath(assetPath);
            Assert.That(mode, Is.Not.Null);

            SerializedProperty items = new SerializedObject(mode).FindProperty("_items");
            Assert.That(FindItem(items, "highlight.enabled"), Is.Not.Null);
            Assert.That(FindItem(items, "highlight.sampleRate"), Is.Not.Null);
            UnityEngine.Object heat = AssetDatabase.LoadMainAssetAtPath(
                "Assets/SO/Match/MatchHighlightHeat.asset");
            Assert.That(heat, Is.Not.Null);
            SerializedObject heatData = new SerializedObject(heat);
            Assert.That(heatData.FindProperty("_pistolKill"), Is.Not.Null);
            Assert.That(heatData.FindProperty("_throwableKill"), Is.Not.Null);
            Assert.That(FindItem(items, "highlight.score.pistol"), Is.Null);
        }

        [Test]
        public void Tracker_UsesComboBonus()
        {
            object tracker = CreateTracker();
            object killer = CreateParticipant(0, "测试玩家");
            object victim = CreateParticipant(1, "目标");

            Assert.That(RecordKill(tracker, killer, victim, 1d), Is.True);
            Assert.That(RecordKill(tracker, killer, victim, 2d), Is.True);

            object peak = GetProperty(tracker, "BestPeak");
            Assert.That(GetProperty<float>(peak, "Score"), Is.EqualTo(340f).Within(0.01f));
            Assert.That(GetProperty<int>(peak, "ComboCount"), Is.EqualTo(2));
            Assert.That(GetProperty<double>(peak, "PeakTime"), Is.EqualTo(2d));
        }

        [Test]
        public void Tracker_TwoThrowableKillsOutweighOnePistolKill()
        {
            object tracker = CreateTracker();
            object thrower = CreateParticipant(0, "投掷者");
            object gunner = CreateParticipant(1, "枪手");
            object victim = CreateParticipant(2, "目标");
            RecordKill(tracker, gunner, victim, 1d);
            RecordKill(tracker, thrower, victim, 1d, null, "Throwable");
            RecordKill(tracker, thrower, victim, 2d, null, "Throwable");
            object peak = GetProperty(tracker, "BestPeak");
            Assert.That(GetProperty<int>(peak, "ParticipantSlot"), Is.EqualTo(0));
            Assert.That(GetProperty<float>(peak, "Score"), Is.EqualTo(360f).Within(0.01f));
        }

        [Test]
        public void Tracker_DamageHeatUsesActualDamageIndependentlyOfTickCount()
        {
            object tracker = CreateTracker();
            object fire = CreateParticipant(0, "持续伤害");
            object single = CreateParticipant(1, "单次伤害");
            MethodInfo record = tracker.GetType().GetMethod("RecordDamage");
            for (int i = 0; i < 10; i++)
                record.Invoke(tracker, new object[] { fire, "fire", 1d, 10f, 1, null });
            record.Invoke(tracker, new object[] { single, "single", 1d, 100f, 1, null });
            Assert.That(GetCurrentScore(tracker, fire, 1d), Is.EqualTo(20f).Within(0.01f));
            Assert.That(GetCurrentScore(tracker, single, 1d), Is.EqualTo(20f).Within(0.01f));
        }

        [Test]
        public void Tracker_ReadsBodyKillAndEffectWeightsFromSharedData()
        {
            UnityEngine.Object source = AssetDatabase.LoadMainAssetAtPath(
                "Assets/SO/Match/MatchHighlightHeat.asset");
            UnityEngine.Object heat = UnityEngine.Object.Instantiate(source);
            try
            {
                SerializedObject values = new SerializedObject(heat);
                values.FindProperty("_pistolKill").floatValue = 111f;
                values.FindProperty("_upperBodyKillBonus").floatValue = 23f;
                values.FindProperty("_lowerBodyKillBonus").floatValue = 17f;
                values.FindProperty("_throwableEffect").floatValue = 47f;
                values.ApplyModifiedPropertiesWithoutUndo();
                object config = Activator.CreateInstance(GetRuntimeType("MatchHighlightConfig"),
                    new object[] { null, heat });
                object tracker = Activator.CreateInstance(GetRuntimeType("MatchHighlightTracker"), config);
                object upper = CreateParticipant(0, "上半身");
                object lower = CreateParticipant(1, "下半身");
                object support = CreateParticipant(2, "有效影响");
                object victim = CreateParticipant(3, "目标");
                RecordKill(tracker, upper, victim, 1d, null, "Pistol", "UpperBody");
                RecordKill(tracker, lower, victim, 1d, null, "Pistol", "LowerBody");
                tracker.GetType().GetMethod("RecordThrowableEffect").Invoke(tracker,
                    new object[] { support, "flash", 1d, 1, null });
                Assert.That(GetCurrentScore(tracker, upper, 1d), Is.EqualTo(134f));
                Assert.That(GetCurrentScore(tracker, lower, 1d), Is.EqualTo(128f));
                Assert.That(GetCurrentScore(tracker, support, 1d), Is.EqualTo(47f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(heat);
            }
        }

        [Test]
        public void Tracker_KeepsEveryPersonalPeakAndOnlyPromotesTheHighestGlobally()
        {
            object tracker = CreateTracker();
            object winner = CreateParticipant(0, "全场最佳");
            object other = CreateParticipant(1, "亮眼玩家");
            object victim = CreateParticipant(2, "目标");
            int globalChanges = 0;
            int personalChanges = 0;
            EventInfo globalEvent = tracker.GetType().GetEvent("PeakChanged");
            EventInfo personalEvent = tracker.GetType().GetEvent("PersonalPeakChanged");
            globalEvent.AddEventHandler(tracker, CreateEventListener(globalEvent.EventHandlerType,
                () => globalChanges++));
            personalEvent.AddEventHandler(tracker, CreateEventListener(personalEvent.EventHandlerType,
                () => personalChanges++));

            RecordKill(tracker, winner, victim, 1d);
            RecordKill(tracker, winner, victim, 2d);
            RecordKill(tracker, other, victim, 10d);

            IDictionary peaks = (IDictionary)GetProperty(tracker, "PersonalBestPeaks");
            Assert.That(peaks.Count, Is.EqualTo(2));
            Assert.That(GetProperty<float>(peaks[0], "Score"), Is.GreaterThan(
                GetProperty<float>(peaks[1], "Score")));
            Assert.That(GetProperty<int>(GetProperty(tracker, "BestPeak"), "ParticipantSlot"),
                Is.EqualTo(0));
            Assert.That(globalChanges, Is.EqualTo(2));
            Assert.That(personalChanges, Is.EqualTo(3));

            tracker.GetType().GetMethod("Reset").Invoke(tracker, null);
            Assert.That(peaks.Count, Is.Zero);
            Assert.That(GetProperty(tracker, "BestPeak"), Is.Null);
        }

        [Test]
        public void PersonalReplays_KeepDistinctOwnersKindsAndFallbackWithoutReplacingTheWinner()
        {
            object tracker = CreateTracker();
            object winner = CreateParticipant(0, "全场最佳");
            object other = CreateParticipant(1, "亮眼玩家");
            object quiet = CreateParticipant(2, "无击杀玩家");
            RecordKill(tracker, winner, quiet, 7d);
            RecordKill(tracker, winner, quiet, 8d);
            RecordKill(tracker, other, quiet, 12d);
            object config = Activator.CreateInstance(GetRuntimeType("MatchHighlightConfig"),
                new object[] { null });
            object recorder = Activator.CreateInstance(GetRuntimeType("MatchReplayRecorder"),
                new[] { config });
            Type recorderType = recorder.GetType();
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                IDictionary peaks = (IDictionary)GetProperty(tracker, "PersonalBestPeaks");
                foreach (object peak in peaks.Values)
                {
                    recorderType.GetMethod("SelectPersonalPeak").Invoke(recorder, new[] { peak });
                }
                SeedInputRecorder(recorder, 0, 20d);
                IList bootstraps = (IList)recorderType.GetField("_bootstraps", flags).GetValue(recorder);
                IList actors = (IList)bootstraps[0].GetType().GetField("Actors").GetValue(bootstraps[0]);
                object quietActor = Activator.CreateInstance(GetRuntimeType("MatchReplayActorBootstrap"));
                quietActor.GetType().GetField("Slot").SetValue(quietActor, 2);
                actors.Add(quietActor);
                IList instructions = (IList)recorderType.GetField("_instructions", flags).GetValue(recorder);
                instructions.Clear();
                instructions.Add(CreateOperationInstruction(0, 0d, 0L, "Input"));
                instructions.Add(CreateOperationInstruction(0, 8d, 1L, "Input"));
                instructions.Add(CreateOperationInstruction(1, 12d, 2L, "Input"));
                instructions.Add(CreateOperationInstruction(2, 20d, 3L, "Input"));
                IList roster = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(
                    GetRuntimeType("MatchParticipant")));
                roster.Add(winner);
                roster.Add(other);
                roster.Add(quiet);

                IDictionary clips = (IDictionary)recorderType.GetMethod("BuildPersonalClips")
                    .Invoke(recorder, new object[] { null, roster });
                Assert.That(clips.Count, Is.EqualTo(3));
                Assert.That(GetProperty<string>(clips[0], "Title"), Is.EqualTo("全场最佳"));
                Assert.That(GetProperty<string>(clips[1], "Title"), Is.EqualTo("亮眼表现"));
                Assert.That(GetProperty<string>(clips[2], "Title"), Is.EqualTo("亮眼表现"));
                for (int slot = 0; slot < 3; slot++)
                {
                    Assert.That(clips[slot].GetType().GetField("HighlightOwnerSlot")
                        .GetValue(clips[slot]), Is.EqualTo(slot));
                    Assert.That(GetProperty<bool>(clips[slot], "IsValid"), Is.True);
                }
                Assert.That(clips[0].GetType().GetField("StartTime").GetValue(clips[0]),
                    Is.EqualTo(2d));
                Assert.That(clips[1].GetType().GetField("StartTime").GetValue(clips[1]),
                    Is.EqualTo(6d));
                Assert.That(recorderType.GetField("_recording", flags).GetValue(recorder), Is.False);
                object best = recorderType.GetMethod("BuildClip").Invoke(recorder,
                    new object[] { null, roster });
                Assert.That(best.GetType().GetField("HighlightOwnerSlot").GetValue(best), Is.EqualTo(0));
            }
            finally
            {
                recorderType.GetMethod("Reset").Invoke(recorder, null);
            }
        }

        [Test]
        public void PostMatchReplaySelection_MarksTheBestPersonalReplayEvenWithoutKills()
        {
            object first = CreateParticipant(0, "第一位");
            object second = CreateParticipant(1, "第二位");
            second.GetType().GetField("_score", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(second, 50);
            object config = Activator.CreateInstance(GetRuntimeType("MatchHighlightConfig"),
                new object[] { null });
            object recorder = Activator.CreateInstance(GetRuntimeType("MatchReplayRecorder"),
                new[] { config });
            Type recorderType = recorder.GetType();
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                SeedInputRecorder(recorder, 0, 20d);
                IList bootstraps = (IList)recorderType.GetField("_bootstraps", flags).GetValue(recorder);
                IList actors = (IList)bootstraps[0].GetType().GetField("Actors").GetValue(bootstraps[0]);
                IList instructions = (IList)recorderType.GetField("_instructions", flags).GetValue(recorder);
                instructions.Clear();
                instructions.Add(CreateOperationInstruction(0, 0d, 0L, "Input"));
                instructions.Add(CreateOperationInstruction(0, 8d, 1L, "Input"));
                instructions.Add(CreateOperationInstruction(1, 20d, 2L, "Input"));
                for (int slot = 0; slot < 2; slot++)
                {
                    object actor = Activator.CreateInstance(GetRuntimeType("MatchReplayActorBootstrap"));
                    actor.GetType().GetField("Slot").SetValue(actor, slot);
                    actors.Add(actor);
                }

                IList roster = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(
                    GetRuntimeType("MatchParticipant")));
                roster.Add(first);
                roster.Add(second);
                IDictionary clips = (IDictionary)recorderType.GetMethod("BuildPersonalClips")
                    .Invoke(recorder, new object[] { null, roster });
                MethodInfo select = GetRuntimeType("MatchManager").GetMethod(
                    "SelectAndMarkPostMatchBestReplayClip", BindingFlags.Static | BindingFlags.NonPublic);

                object selected = select.Invoke(null, new object[] { null, clips, roster });
                Assert.That(GetProperty<int>(first, "Kills"), Is.Zero);
                Assert.That(GetProperty<int>(second, "Kills"), Is.Zero);
                Assert.That(clips.Count, Is.EqualTo(2));
                Assert.That(selected, Is.SameAs(clips[1]));
                Assert.That(GetProperty<string>(clips[0], "Title"), Is.EqualTo("亮眼表现"));
                Assert.That(GetProperty<string>(clips[1], "Title"), Is.EqualTo("全场最佳"));

                object bestPeak = Activator.CreateInstance(
                    GetRuntimeType("MatchHighlightPeak"),
                    new object[] { first, 100f, 18d, 17d, 1, 0, "weapon.test", false, null });
                selected = select.Invoke(null, new[] { bestPeak, clips, roster });
                Assert.That(selected, Is.SameAs(clips[0]));
                Assert.That(GetProperty<string>(clips[0], "Title"), Is.EqualTo("全场最佳"));
                Assert.That(GetProperty<string>(clips[1], "Title"), Is.EqualTo("亮眼表现"));
            }
            finally
            {
                recorderType.GetMethod("Reset").Invoke(recorder, null);
            }
        }

        [Test]
        public void PersonalReplayBootstrapPruning_PreservesEverySelectedRound()
        {
            object config = Activator.CreateInstance(GetRuntimeType("MatchHighlightConfig"),
                new object[] { null });
            object recorder = Activator.CreateInstance(GetRuntimeType("MatchReplayRecorder"),
                new[] { config });
            Type type = recorder.GetType();
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                Type peakType = GetRuntimeType("MatchHighlightPeak");
                object first = Activator.CreateInstance(peakType,
                    CreateParticipant(0, "第一人"), 300f, 25d, 24d, 2, 0, "weapon.test", false, null);
                object second = Activator.CreateInstance(peakType,
                    CreateParticipant(1, "第二人"), 100f, 55d, 54d, 1, 1, "weapon.test", false, null);
                type.GetMethod("SelectPersonalPeak").Invoke(recorder, new[] { first });
                type.GetMethod("SelectPersonalPeak").Invoke(recorder, new[] { second });
                IList bootstraps = (IList)type.GetField("_bootstraps", flags).GetValue(recorder);
                IList roundStarts = (IList)type.GetField("_roundStartBootstraps", flags).GetValue(recorder);
                for (int round = 0; round < 3; round++)
                {
                    object bootstrap = Activator.CreateInstance(GetRuntimeType("MatchReplayBootstrap"));
                    FieldInfo stampField = bootstrap.GetType().GetField("Stamp");
                    object stamp = stampField.GetValue(bootstrap);
                    stamp.GetType().GetField("RoundIndex").SetValue(stamp, round);
                    stampField.SetValue(bootstrap, stamp);
                    bootstraps.Add(bootstrap);
                    roundStarts.Add(false);
                }
                type.GetMethod("PruneUnusedBootstraps", flags).Invoke(recorder, null);
                Assert.That(bootstraps[0], Is.Not.Null);
                Assert.That(bootstraps[1], Is.Not.Null);
                Assert.That(bootstraps[2], Is.Null);
            }
            finally
            {
                type.GetMethod("Reset").Invoke(recorder, null);
            }
        }

        [Test]
        public void ReplayWindow_UsesABootstrapBeforeTheWholePreRoll()
        {
            object tracker = CreateTracker();
            object owner = CreateParticipant(0, "玩家");
            RecordKill(tracker, owner, CreateParticipant(1, "目标"), 22d);
            object config = Activator.CreateInstance(GetRuntimeType("MatchHighlightConfig"),
                new object[] { null });
            object recorder = Activator.CreateInstance(GetRuntimeType("MatchReplayRecorder"),
                new[] { config });
            Type type = recorder.GetType();
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                type.GetMethod("SelectPeak").Invoke(recorder, new[] { GetProperty(tracker, "BestPeak") });
                SeedInputRecorder(recorder, 0, 30d);
                IList bootstraps = (IList)type.GetField("_bootstraps", flags).GetValue(recorder);
                object checkpoint = Activator.CreateInstance(GetRuntimeType("MatchReplayBootstrap"));
                FieldInfo stampField = checkpoint.GetType().GetField("Stamp");
                object stamp = stampField.GetValue(checkpoint);
                stamp.GetType().GetField("MatchTime").SetValue(stamp, 20d);
                stampField.SetValue(checkpoint, stamp);
                bootstraps.Add(checkpoint);
                ((IList)type.GetField("_bootstrapInstructionIndices", flags).GetValue(recorder)).Add(1);
                ((IList)type.GetField("_roundStartBootstraps", flags).GetValue(recorder)).Add(false);
                IList instructions = (IList)type.GetField("_instructions", flags).GetValue(recorder);
                instructions.Clear();
                instructions.Add(CreateOperationInstruction(0, 0d, 0L, "Input"));
                instructions.Add(CreateOperationInstruction(0, 22d, 1L, "Input"));
                instructions.Add(CreateOperationInstruction(0, 30d, 2L, "Input"));

                object clip = type.GetMethod("BuildClip").Invoke(recorder, new object[] { null, null });
                Assert.That(clip.GetType().GetField("StartTime").GetValue(clip), Is.EqualTo(16d));
                IList clipBootstraps = (IList)clip.GetType().GetField("Bootstraps").GetValue(clip);
                Assert.That(clipBootstraps[0], Is.SameAs(bootstraps[0]));
            }
            finally
            {
                type.GetMethod("Reset").Invoke(recorder, null);
            }
        }

        [Test]
        public void ReplayRuleSettings_AreSerializableIndependentSnapshotsWithoutSceneAssetReferences()
        {
            UnityEngine.Object mode = AssetDatabase.LoadMainAssetAtPath("Assets/SO/Modes/TeamDeathmatch.asset");
            ScriptableObject map = ScriptableObject.CreateInstance(GetRuntimeType("MapDefinitionSO"));
            object config = Activator.CreateInstance(GetRuntimeType("MatchConfig"),
                new object[] { mode, null, map });
            object registry = GetProperty(config, "Registry");
            MethodInfo set = registry.GetType().GetMethod("Set", new[] { typeof(string), typeof(bool) });
            set.Invoke(registry, new object[] { "camera.allowThirdPerson", false });
            map.GetType().GetField("_sceneName", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(map, "ReplayTestScene");
            object tracker = CreateTracker();
            RecordKill(tracker, CreateParticipant(0, "玩家"), CreateParticipant(1, "目标"), 10d);
            object highlightConfig = Activator.CreateInstance(GetRuntimeType("MatchHighlightConfig"),
                new object[] { registry });
            object recorder = Activator.CreateInstance(GetRuntimeType("MatchReplayRecorder"),
                new[] { highlightConfig });
            try
            {
                recorder.GetType().GetMethod("SelectPeak").Invoke(recorder,
                    new[] { GetProperty(tracker, "BestPeak") });
                SeedInputRecorder(recorder, 0, 16d);
                object clip = recorder.GetType().GetMethod("BuildClip").Invoke(recorder,
                    new[] { config, null });
                set.Invoke(registry, new object[] { "camera.allowThirdPerson", true });
                string json = JsonUtility.ToJson(clip);
                Assert.That(json, Does.Not.Contain("instanceID"));
                object restored = JsonUtility.FromJson(json, clip.GetType());
                Assert.That(restored.GetType().GetField("SceneResourceId").GetValue(restored),
                    Is.EqualTo("scene.replaytestscene"));
                Assert.That(restored.GetType().GetField("ModeKind").GetValue(restored).ToString(),
                    Is.EqualTo("TeamDeathmatch"));
                IList settings = (IList)restored.GetType().GetField("RuleSettings").GetValue(restored);
                bool found = false;
                foreach (object item in settings)
                {
                    if (GetProperty<string>(item, "Key") != "camera.allowThirdPerson") continue;
                    Assert.That(GetProperty<bool>(item, "Flag"), Is.False);
                    found = true;
                }
                Assert.That(found, Is.True);
            }
            finally
            {
                recorder.GetType().GetMethod("Reset").Invoke(recorder, null);
                UnityEngine.Object.DestroyImmediate(map);
            }
        }

        [Test]
        public void PossessionRegistry_KeepsStatOwnerSeparateFromActor()
        {
            object owner = CreateParticipant(0, "本地玩家");
            object actor = CreateParticipant(1, "被附身 AI", true);
            object registry = Activator.CreateInstance(
                GetRuntimeType("MatchPossessionRegistry"));
            MethodInfo acquire = registry.GetType().GetMethod("TryAcquire");
            MethodInfo getOwner = registry.GetType().GetMethod("GetStatOwner");
            MethodInfo release = registry.GetType().GetMethod("ReleaseByActor");

            Assert.That((bool)acquire.Invoke(registry, new[] { owner, actor }), Is.True);
            Assert.That(getOwner.Invoke(registry, new[] { actor }), Is.SameAs(owner));
            Assert.That((bool)acquire.Invoke(registry, new[] { owner, actor }), Is.False);
            release.Invoke(registry, new[] { actor });
            Assert.That(getOwner.Invoke(registry, new[] { actor }), Is.SameAs(actor));
        }

        [Test]
        public void PossessedKill_AttributesPeakToOwnerAndReplayToActor()
        {
            object tracker = CreateTracker();
            object owner = CreateParticipant(0, "本地玩家");
            object actor = CreateParticipant(1, "被附身 AI", true);
            object victim = CreateParticipant(2, "目标");

            Assert.That(RecordKill(tracker, owner, victim, 1d, actor), Is.True);
            object peak = GetProperty(tracker, "BestPeak");
            Assert.That(GetProperty<int>(peak, "ParticipantSlot"), Is.EqualTo(0));
            Assert.That(GetProperty<int>(peak, "ActorSlot"), Is.EqualTo(1));
            Assert.That(GetProperty<string>(peak, "PlayerName"), Is.EqualTo("本地玩家"));
        }

        [Test]
        public void PossessedReplay_UsesActorOperationsAndOwnersFinalKda()
        {
            object tracker = CreateTracker();
            object owner = CreateParticipant(0, "本地玩家");
            object actor = CreateParticipant(1, "被附身 AI", true);
            object victim = CreateParticipant(2, "目标");
            RecordKill(tracker, owner, victim, 1d, actor);
            owner.GetType().GetMethod("AddKill",
                BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(owner, new object[] { 100 });
            object config = Activator.CreateInstance(
                GetRuntimeType("MatchHighlightConfig"), new object[] { null });
            object recorder = Activator.CreateInstance(
                GetRuntimeType("MatchReplayRecorder"), new[] { config });
            try
            {
                recorder.GetType().GetMethod("SelectPeak").Invoke(
                    recorder, new[] { GetProperty(tracker, "BestPeak") });
                SeedInputRecorder(recorder, 1, 2d);
                Type listType = typeof(System.Collections.Generic.List<>).MakeGenericType(
                    GetRuntimeType("MatchParticipant"));
                System.Collections.IList roster = (System.Collections.IList)
                    Activator.CreateInstance(listType);
                roster.Add(owner);
                roster.Add(actor);
                object clip = recorder.GetType().GetMethod("BuildClip").Invoke(
                    recorder, new object[] { null, roster });

                Assert.That(clip.GetType().GetField("HighlightSlot").GetValue(clip),
                    Is.EqualTo(1));
                Assert.That(clip.GetType().GetField("HighlightOwnerSlot").GetValue(clip),
                    Is.EqualTo(0));
                Assert.That(clip.GetType().GetField("HighlightPlayerName").GetValue(clip),
                    Is.EqualTo("本地玩家"));
                Assert.That(clip.GetType().GetField("Kind").GetValue(clip).ToString(),
                    Is.EqualTo("MatchBest"));
                Assert.That(clip.GetType().GetField("FinalKills").GetValue(clip),
                    Is.EqualTo(1));
                Assert.That(GetProperty<bool>(clip, "IsValid"), Is.True);
            }
            finally
            {
                recorder.GetType().GetMethod("Reset").Invoke(recorder, null);
            }
        }

        [Test]
        public void ReplayPreview_WaitsForTheTailAndKeepsRecordingAnIndependentSnapshot()
        {
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            object tracker = CreateTracker();
            object owner = CreateParticipant(0, "最佳玩家");
            RecordKill(tracker, owner, CreateParticipant(1, "目标"), 10d);
            object config = Activator.CreateInstance(GetRuntimeType("MatchHighlightConfig"), new object[] { null });
            object recorder = Activator.CreateInstance(GetRuntimeType("MatchReplayRecorder"), new[] { config });
            Type type = recorder.GetType();
            try
            {
                type.GetMethod("SelectPeak").Invoke(recorder, new[] { GetProperty(tracker, "BestPeak") });
                SeedInputRecorder(recorder, 0, 15d);
                FieldInfo recording = type.GetField("_recording", flags);
                recording.SetValue(recorder, true);
                MethodInfo preview = type.GetMethod("CreatePreviewClip");
                Assert.That(preview.Invoke(recorder, new object[] { null, null }), Is.Null,
                    "高光后半段还没录完时不能预制完整片段。");
                type.GetField("_lastTime", flags).SetValue(recorder, 16d);
                object clip = preview.Invoke(recorder, new object[] { null, null });
                Assert.That(clip, Is.Not.Null);
                Assert.That(recording.GetValue(recorder), Is.True);
                IList source = (IList)type.GetField("_instructions", flags).GetValue(recorder);
                IList snapshot = (IList)clip.GetType().GetField("Instructions").GetValue(clip);
                source.Add(CreateOperationInstruction(0, 17d, 2L, "Input"));
                Assert.That(snapshot.Count, Is.EqualTo(2));
                object final = type.GetMethod("BuildClip").Invoke(recorder, new object[] { null, null });
                foreach (string field in new[] { "HighlightSlot", "HighlightOwnerSlot", "PeakTime", "StartTime", "EndTime" })
                {
                    Assert.That(final.GetType().GetField(field).GetValue(final),
                        Is.EqualTo(clip.GetType().GetField(field).GetValue(clip)), field);
                }
                Assert.That(recording.GetValue(recorder), Is.False);
                Assert.That(((IList)final.GetType().GetField("Instructions").GetValue(final)).Count, Is.EqualTo(2));
            }
            finally
            {
                type.GetMethod("Reset").Invoke(recorder, null);
            }
        }

        [Test]
        public void AssistLedger_KeepsOwnerAfterPossessionEnds()
        {
            object tracker = Activator.CreateInstance(GetRuntimeType("AssistTracker"));
            object registry = Activator.CreateInstance(
                GetRuntimeType("MatchPossessionRegistry"));
            object owner = CreateParticipant(0, "本地玩家");
            object actor = CreateParticipant(1, "被附身 AI", true);
            object victim = CreateParticipant(2, "目标");
            object killer = CreateParticipant(3, "队友");
            registry.GetType().GetMethod("TryAcquire").Invoke(
                registry, new[] { owner, actor });
            object statOwner = registry.GetType().GetMethod("GetStatOwner").Invoke(
                registry, new[] { actor });
            tracker.GetType().GetMethod("RecordDamage").Invoke(
                tracker, new[] { statOwner, victim, (object)30f, (object)100f });
            registry.GetType().GetMethod("ReleaseByActor").Invoke(
                registry, new[] { actor });
            object assists = tracker.GetType().GetMethod("ResolveAssists").Invoke(
                tracker, new[] { killer, victim });
            Assert.That(((System.Collections.IList)assists)[0], Is.SameAs(owner));
        }

        [Test]
        public void PossessedBodyDeath_SeparatesDeathCountFromPhysicalAliveState()
        {
            object owner = CreateParticipant(0, "本地玩家");
            object actor = CreateParticipant(1, "被附身 AI", true);
            FieldInfo alive = owner.GetType().GetField("_isAlive",
                BindingFlags.Instance | BindingFlags.NonPublic);
            alive.SetValue(owner, true);
            alive.SetValue(actor, true);

            actor.GetType().GetMethod("MarkDead",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(actor, null);
            owner.GetType().GetMethod("AddDeath",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(owner, null);

            Assert.That(GetProperty<int>(owner, "Deaths"), Is.EqualTo(1));
            Assert.That(GetProperty<bool>(owner, "IsAlive"), Is.True);
            Assert.That(GetProperty<int>(actor, "Deaths"), Is.Zero);
            Assert.That(GetProperty<bool>(actor, "IsAlive"), Is.False);
        }

        [Test]
        public void Tracker_KeepsEarlierPeakWhenLaterScoreIsEqual()
        {
            object tracker = CreateTracker();
            object firstKiller = CreateParticipant(0, "先达到峰值");
            object secondKiller = CreateParticipant(2, "后达到峰值");
            object victim = CreateParticipant(1, "目标");

            RecordKill(tracker, firstKiller, victim, 1d);
            RecordKill(tracker, secondKiller, victim, 2d);

            object peak = GetProperty(tracker, "BestPeak");
            Assert.That(GetProperty<int>(peak, "ParticipantSlot"), Is.EqualTo(0));
            Assert.That(GetProperty<double>(peak, "PeakTime"), Is.EqualTo(1d));
        }

        [Test]
        public void Tracker_DisabledModeDoesNotProducePeak()
        {
            UnityEngine.Object mode = AssetDatabase.LoadMainAssetAtPath(
                "Assets/SO/Modes/Solo.asset");
            Type registryType = GetRuntimeType("ModeConfigRegistry");
            object registry = Activator.CreateInstance(
                registryType,
                new object[] { mode });
            registryType.GetMethod("Set", new[] { typeof(string), typeof(bool) })
                .Invoke(registry, new object[] { "highlight.enabled", false });
            Type configType = GetRuntimeType("MatchHighlightConfig");
            object config = Activator.CreateInstance(
                configType,
                new[] { registry });
            object tracker = Activator.CreateInstance(
                GetRuntimeType("MatchHighlightTracker"),
                new[] { config });

            bool recorded = RecordKill(
                tracker,
                CreateParticipant(0, "测试玩家"),
                CreateParticipant(1, "目标"),
                1d);

            Assert.That(recorded, Is.False);
            Assert.That(GetProperty(tracker, "BestPeak"), Is.Null);
        }

        [Test]
        public void Tracker_HoldsThenDecaysByConfiguredHalfLife()
        {
            object tracker = CreateTracker();
            object killer = CreateParticipant(0, "测试玩家");
            object victim = CreateParticipant(1, "目标");
            RecordKill(tracker, killer, victim, 0d);

            float held = GetCurrentScore(tracker, killer, 2d);
            float halved = GetCurrentScore(tracker, killer, 5d);

            Assert.That(held, Is.EqualTo(145f).Within(0.01f));
            Assert.That(halved, Is.EqualTo(72.5f).Within(0.01f));
        }

        [Test]
        public void Tracker_ResetsComboOutsideWindow()
        {
            object tracker = CreateTracker();
            object killer = CreateParticipant(0, "测试玩家");
            object victim = CreateParticipant(1, "目标");
            RecordKill(tracker, killer, victim, 0d);
            RecordKill(tracker, killer, victim, 6d);

            object peak = GetProperty(tracker, "BestPeak");
            Assert.That(GetProperty<int>(peak, "ComboCount"), Is.EqualTo(1));
        }

        [Test]
        public void ReplayConfig_UsesFixedTwelveSecondWindow()
        {
            Type configType = GetRuntimeType("MatchHighlightConfig");
            object config = Activator.CreateInstance(configType, new object[] { null });

            Assert.That(GetProperty<float>(config, "PreRollDuration"), Is.EqualTo(6f));
            Assert.That(GetProperty<float>(config, "PostRollDuration"), Is.EqualTo(6f));
            Assert.That(GetProperty<float>(config, "MaximumClipDuration"), Is.EqualTo(12f));
        }

        [Test]
        public void ReplaySchema_ContainsOrderedOperationsAndInitialState()
        {
            Type clipType = GetRuntimeType("MatchReplayClip");
            Assert.That((int)clipType.GetField("CurrentVersion").GetRawConstantValue(),
                Is.EqualTo(25));
            Assert.That(clipType.GetField("Bootstraps"), Is.Not.Null);
            Assert.That(clipType.GetField("Instructions"), Is.Not.Null);
            Type checkpoint = GetRuntimeType("MatchReplayBootstrap");
            Assert.That(checkpoint.GetField("ContinuationSequences"), Is.Not.Null);
            Assert.That(checkpoint.GetField("DroppedWeapons"), Is.Not.Null);
            Assert.That(checkpoint.GetField("Projectiles"), Is.Not.Null);
            Type instruction = GetRuntimeType("MatchReplayInstruction");
            Assert.That(instruction.GetField("Stamp"), Is.Not.Null);
            Assert.That(instruction.GetField("ActorSlot"), Is.Not.Null);
            Assert.That(instruction.GetField("Operation"), Is.Not.Null);
            Assert.That(instruction.GetField("Step"), Is.Not.Null);
            Type stamp = GetRuntimeType("MatchReplayTimestamp");
            foreach (string name in new[] { "MatchTime", "RoundIndex", "RoundTime", "Tick", "Sequence" })
            {
                Assert.That(stamp.GetField(name), Is.Not.Null);
            }
            Type bootstrap = GetRuntimeType("MatchReplayActorBootstrap");
            Assert.That(bootstrap.GetField("PrimaryWeaponResourceId"), Is.Not.Null);
            Assert.That(bootstrap.GetField("CameraRotation"), Is.Not.Null);
            Assert.That(bootstrap.GetField("Protection"), Is.Not.Null);
            Assert.That(clipType.GetField("HighlightOwnerSlot"), Is.Not.Null);
            Assert.That(clipType.GetField("FinalKills"), Is.Not.Null);
            Assert.That(clipType.GetField("FinalDeaths"), Is.Not.Null);
            Assert.That(clipType.GetField("FinalAssists"), Is.Not.Null);
            Assert.That(clipType.GetField("Frames"), Is.Null);
            Assert.That(clipType.GetField("Events"), Is.Null);
            Assert.That(Type.GetType("MatchReplayEvent, Assembly-CSharp"), Is.Null);
            Assert.That(Type.GetType("MatchReplaySignalFrame, Assembly-CSharp"), Is.Null);
        }

        [Test]
        public void SubtitleUi_ProvidesPostGameAndReplayGates()
        {
            Type subtitleType = GetRuntimeType("CombatVoiceSubtitleUI");
            Assert.That(subtitleType.GetMethod("SetPostMatchSuppressed"), Is.Not.Null);
            Assert.That(subtitleType.GetMethod("BeginReplayOverride"), Is.Not.Null);
            Assert.That(subtitleType.GetMethod("ShowReplay"), Is.Not.Null);
            Assert.That(subtitleType.GetMethod("EndReplayOverride"), Is.Not.Null);
        }

        [Test]
        public void VictoryPoseWeaponPool_ExcludesSidearmsSmgAndMelee()
        {
            Type categoryType = GetRuntimeType("WeaponCategory");
            MethodInfo method = GetRuntimeType("MatchPostGameStage").GetMethod(
                "IsVictoryLongGun",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(method, Is.Not.Null);

            Assert.That(InvokeCategoryFilter(method, categoryType, "AssaultRifle"), Is.True);
            Assert.That(InvokeCategoryFilter(method, categoryType, "SniperRifle"), Is.True);
            Assert.That(InvokeCategoryFilter(method, categoryType, "SubmachineGun"), Is.False);
            Assert.That(InvokeCategoryFilter(method, categoryType, "Pistol"), Is.False);
            Assert.That(InvokeCategoryFilter(method, categoryType, "Revolver"), Is.False);
            Assert.That(InvokeCategoryFilter(method, categoryType, "Melee"), Is.False);
        }

        [Test]
        public void SimulationSpawnIds_SeparateActorsChannelsAndPresentationObjects()
        {
            List<GameObject> objects = new List<GameObject>();
            Type contextType = GetRuntimeType("GameplaySimulationContext");
            object context = Activator.CreateInstance(contextType, new object[] { default(Scene), true, 42u });
            MethodInfo spawn = contextType.GetMethod("RegisterSpawn");
            GameObject first = new GameObject("SpawnOwner0");
            GameObject second = new GameObject("SpawnOwner1");
            objects.Add(first);
            objects.Add(second);
            contextType.GetMethod("RegisterActor").Invoke(context, new object[] { 0, first, 0 });
            contextType.GetMethod("RegisterActor").Invoke(context, new object[] { 1, second, 1 });
            try
            {
                string firstProjectile = RegisterTestSpawn(context, spawn, first.transform, "projectile", objects);
                for (int i = 0; i < 4; i++)
                {
                    GameObject presentation = new GameObject("Presentation" + i);
                    objects.Add(presentation);
                    contextType.GetMethod("RegisterPresentation").Invoke(context, new object[] { presentation });
                }
                string secondProjectile = RegisterTestSpawn(context, spawn, first.transform, "projectile", objects);
                string otherActorProjectile = RegisterTestSpawn(context, spawn, second.transform, "projectile", objects);
                string droppedWeapon = RegisterTestSpawn(context, spawn, first.transform, "dropped_weapon", objects);
                Assert.That(firstProjectile, Does.EndWith(".1"));
                Assert.That(secondProjectile, Is.EqualTo(firstProjectile.Substring(0, firstProjectile.Length - 1) + "2"));
                Assert.That(otherActorProjectile, Does.EndWith(".1"));
                Assert.That(droppedWeapon, Does.EndWith(".1"));
                Assert.That(new HashSet<string> { firstProjectile, secondProjectile, otherActorProjectile, droppedWeapon }.Count, Is.EqualTo(4));
                Assert.That(((IList)contextType.GetMethod("CaptureSpawnSequences").Invoke(context, null)).Count, Is.EqualTo(3));
            }
            finally
            {
                foreach (GameObject instance in objects) UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void SimulationSpawnIds_RestoreCapturedChannelSequences()
        {
            List<GameObject> objects = new List<GameObject>();
            Type contextType = GetRuntimeType("GameplaySimulationContext");
            object context = Activator.CreateInstance(contextType, new object[] { default(Scene), true, 42u });
            MethodInfo spawn = contextType.GetMethod("RegisterSpawn");
            GameObject owner = new GameObject("SpawnSequenceOwner");
            objects.Add(owner);
            contextType.GetMethod("RegisterActor").Invoke(context, new object[] { 7, owner, 0 });
            try
            {
                RegisterTestSpawn(context, spawn, owner.transform, "projectile", objects);
                RegisterTestSpawn(context, spawn, owner.transform, "dropped_weapon", objects);
                object snapshot = contextType.GetMethod("CaptureSpawnSequences").Invoke(context, null);
                string expectedProjectile = RegisterTestSpawn(context, spawn, owner.transform, "projectile", objects);
                string expectedWeapon = RegisterTestSpawn(context, spawn, owner.transform, "dropped_weapon", objects);
                RegisterTestSpawn(context, spawn, owner.transform, "other_channel", objects);
                contextType.GetMethod("RestoreSpawnSequences").Invoke(context, new[] { snapshot });
                Assert.That(RegisterTestSpawn(context, spawn, owner.transform, "projectile", objects), Is.EqualTo(expectedProjectile));
                Assert.That(RegisterTestSpawn(context, spawn, owner.transform, "dropped_weapon", objects), Is.EqualTo(expectedWeapon));
                Assert.That(RegisterTestSpawn(context, spawn, owner.transform, "other_channel", objects), Does.EndWith(".1"));
            }
            finally
            {
                foreach (GameObject instance in objects) UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void SimulationClock_PreservesRecordedSubstepAndFrameIdentity()
        {
            Type stepType = GetRuntimeType("GameplaySimulationStep");
            object step = Activator.CreateInstance(stepType);
            stepType.GetField("DeltaTime").SetValue(step, 0.0125f);
            stepType.GetField("UnscaledDeltaTime").SetValue(step, 0.025f);
            stepType.GetField("TimeScale").SetValue(step, 0.5f);
            stepType.GetField("Time").SetValue(step, 123.25d);
            stepType.GetField("UnscaledTime").SetValue(step, 246.5d);
            stepType.GetField("FrameCount").SetValue(step, 450);
            object restored = JsonUtility.FromJson(JsonUtility.ToJson(step), stepType);
            Type contextType = GetRuntimeType("GameplaySimulationContext");
            object context = Activator.CreateInstance(contextType, new object[] { default(Scene), true, 42u });
            contextType.GetMethod("SetClock", new[] { stepType }).Invoke(context, new[] { restored });
            Assert.That(contextType.GetProperty("DeltaTime").GetValue(context), Is.EqualTo(0.0125f));
            Assert.That(contextType.GetProperty("UnscaledDeltaTime").GetValue(context), Is.EqualTo(0.025f));
            Assert.That(contextType.GetProperty("TimeScale").GetValue(context), Is.EqualTo(0.5f));
            Assert.That(contextType.GetProperty("Time").GetValue(context), Is.EqualTo(123.25f));
            Assert.That(contextType.GetProperty("UnscaledTime").GetValue(context), Is.EqualTo(246.5f));
            Assert.That(contextType.GetProperty("FrameCount").GetValue(context), Is.EqualTo(450));
        }

        [Test]
        public void ReplayOperations_PreserveRespawnClockOrderAndPoseThroughSerialization()
        {
            object first = CreateOperationInstruction(0, 9.5d, 12L, "Respawn");
            object second = CreateOperationInstruction(0, 9.5d, 13L, "Input");
            object operation = first.GetType().GetField("Operation").GetValue(first);
            operation.GetType().GetField("Origin").SetValue(operation, new Vector3(10f, 2f, 4f));
            operation.GetType().GetField("Direction").SetValue(operation, new Vector3(0f, 90f, 0f));
            operation.GetType().GetField("IntValue").SetValue(operation, 1);
            first.GetType().GetField("Operation").SetValue(first, operation);
            object restored = JsonUtility.FromJson(JsonUtility.ToJson(first), first.GetType());
            object stamp = restored.GetType().GetField("Stamp").GetValue(restored);
            Assert.That(stamp.GetType().GetField("MatchTime").GetValue(stamp), Is.EqualTo(9.5d));
            Assert.That(stamp.GetType().GetField("Sequence").GetValue(stamp), Is.EqualTo(12L));
            object nextStamp = second.GetType().GetField("Stamp").GetValue(second);
            Assert.That((long)nextStamp.GetType().GetField("Sequence").GetValue(nextStamp), Is.GreaterThan(12L));
            Assert.That(restored.GetType().GetField("ActorSlot").GetValue(restored), Is.EqualTo(0));
            object restoredOperation = restored.GetType().GetField("Operation").GetValue(restored);
            Assert.That(restoredOperation.GetType().GetField("Kind").GetValue(restoredOperation).ToString(), Is.EqualTo("Respawn"));
            Assert.That(restoredOperation.GetType().GetField("Origin").GetValue(restoredOperation), Is.EqualTo(new Vector3(10f, 2f, 4f)));
            Assert.That(restoredOperation.GetType().GetField("Direction").GetValue(restoredOperation), Is.EqualTo(new Vector3(0f, 90f, 0f)));
            Assert.That(restoredOperation.GetType().GetField("IntValue").GetValue(restoredOperation), Is.EqualTo(1));
        }

        [Test]
        public void SimulationRandom_RepeatsEveryPelletWithoutChangingUnityRandom()
        {
            Type contextType = GetRuntimeType("GameplaySimulationContext");
            object first = Activator.CreateInstance(contextType, new object[] { default(Scene), false, 918273u });
            object replay = Activator.CreateInstance(contextType, new object[] { default(Scene), true, 918273u });
            MethodInfo spread = contextType.GetMethod("InsideUnitCircle");
            UnityEngine.Random.State previous = UnityEngine.Random.state;
            UnityEngine.Random.InitState(121);
            UnityEngine.Random.State before = UnityEngine.Random.state;
            float expectedNext = UnityEngine.Random.value;
            UnityEngine.Random.state = before;
            Vector2[] pellets = new Vector2[8];
            try
            {
                for (int i = 0; i < pellets.Length; i++)
                {
                    pellets[i] = (Vector2)spread.Invoke(first, null);
                    Assert.That(spread.Invoke(replay, null), Is.EqualTo(pellets[i]));
                }
                Assert.That(pellets[1], Is.Not.EqualTo(pellets[0]), "每颗弹必须继续推进独立随机序列。");
                Assert.That(UnityEngine.Random.value, Is.EqualTo(expectedNext));
                Assert.That(contextType.GetProperty("RandomState").GetValue(replay), Is.EqualTo(contextType.GetProperty("RandomState").GetValue(first)));
            }
            finally
            {
                UnityEngine.Random.state = previous;
            }
        }

        [UnityTest]
        public IEnumerator AsyncContinuations_ReplayCommitsAtRecordedReleaseForEarlyLateFaultAndBootstrapTasks()
        {
            object liveContext;
            GameObject liveOwner;
            Scene liveScene = CreateContinuationScene(false, out liveContext, out liveOwner);
            object replayContext = null;
            GameObject replayOwner = null;
            Scene replayScene = default;
            List<string> ids = new List<string>();
            liveContext.GetType().GetEvent("AsyncContinuationRecorded").AddEventHandler(liveContext, (Action<string>)ids.Add);
            try
            {
                TaskCompletionSource<int> livePreparation = new TaskCompletionSource<int>();
                Task<int> liveCommit = StartSimulationAwait(liveOwner.transform, livePreparation.Task, "early");
                Assert.That(liveCommit.IsCompleted, Is.False);
                Assert.That(ids, Is.Empty);
                livePreparation.SetResult(17);
                float deadline = Time.realtimeSinceStartup + 2f;
                while (!liveCommit.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(liveCommit.IsCompletedSuccessfully && liveCommit.Result == 17, Is.True);
                Assert.That(ids.Count, Is.EqualTo(1));
                replayScene = CreateContinuationScene(true, out replayContext, out replayOwner);
                SetSimulationClock(replayContext, 20d);
                float committedAt = -1f;
                Task<int> early = StartSimulationAwait(replayOwner.transform, Task.FromResult(17), "early",
                    value => committedAt = (float)replayContext.GetType().GetProperty("Time").GetValue(replayContext));
                Assert.That(early.IsCompleted, Is.False, "冷热资源提前准备好也必须等原续体时刻。");
                SetSimulationClock(replayContext, 30d);
                Task<bool> release = ReleaseContinuation(replayContext, ids[0]);
                while (!release.IsCompleted) yield return null;
                Assert.That(release.Result, Is.True);
                Assert.That(early.Result, Is.EqualTo(17));
                Assert.That(committedAt, Is.EqualTo(30f));

                Task<int> liveLate = StartSimulationAwait(liveOwner.transform, Task.FromResult(23), "late");
                deadline = Time.realtimeSinceStartup + 2f;
                while (!liveLate.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(liveLate.IsCompletedSuccessfully && liveLate.Result == 23, Is.True);
                TaskCompletionSource<int> latePreparation = new TaskCompletionSource<int>();
                Task<int> late = StartSimulationAwait(replayOwner.transform, latePreparation.Task, "late",
                    value => committedAt = (float)replayContext.GetType().GetProperty("Time").GetValue(replayContext));
                release = ReleaseContinuation(replayContext, ids[1], () => SetSimulationClock(replayContext, 40d));
                Assert.That(release.IsCompleted, Is.False, "资源未准备好时不能跨过历史续体。");
                SetSimulationClock(replayContext, 900d);
                latePreparation.SetResult(23);
                deadline = Time.realtimeSinceStartup + 2f;
                while (!release.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(release.IsCompletedSuccessfully && release.Result, Is.True);
                Assert.That(late.Result, Is.EqualTo(23));
                Assert.That(committedAt, Is.EqualTo(40f), "资源晚到也须恢复原模拟时钟再进入业务续体。");

                Task<int> liveFault = StartSimulationAwait(liveOwner.transform, Task.FromException<int>(new InvalidOperationException("expected")), "fault");
                deadline = Time.realtimeSinceStartup + 2f;
                while (!liveFault.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(liveFault.IsFaulted, Is.True);
                Task<int> replayFault = StartSimulationAwait(replayOwner.transform, Task.FromException<int>(new InvalidOperationException("expected")), "fault");
                Assert.That(replayFault.IsCompleted, Is.False);
                release = ReleaseContinuation(replayContext, ids[2]);
                while (!release.IsCompleted) yield return null;
                Assert.That(release.Result, Is.True);
                Assert.That(replayFault.IsFaulted, Is.True);
                Assert.That(replayFault.Exception.InnerException.Message, Is.EqualTo("expected"));

                replayContext.GetType().GetProperty("IsBootstrapping").SetValue(replayContext, true);
                Assert.That(StartSimulationAwait(replayOwner.transform, Task.FromResult(99), "bootstrap").Result, Is.EqualTo(99));
                replayContext.GetType().GetProperty("IsBootstrapping").SetValue(replayContext, false);
                Task<int> liveCancel = StartSimulationAwait(liveOwner.transform, Task.FromResult(31), "cancel");
                deadline = Time.realtimeSinceStartup + 2f;
                while (!liveCancel.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(liveCancel.IsCompletedSuccessfully && liveCancel.Result == 31, Is.True);
                TaskCompletionSource<int> cancelledPreparation = new TaskCompletionSource<int>();
                int abandoned = 0;
                bool cancelledCommitted = false;
                Task<int> cancelled = StartSimulationAwait(replayOwner.transform, cancelledPreparation.Task, "cancel",
                    value => cancelledCommitted = true, value => abandoned += value);
                GetRuntimeType("GameplaySimulation").GetMethod("Unregister").Invoke(null, new[] { replayContext });
                release = ReleaseContinuation(replayContext, ids[3]);
                Assert.That(release.Result, Is.False);
                Assert.That(cancelled.IsCompleted, Is.False);
                cancelledPreparation.SetResult(31);
                deadline = Time.realtimeSinceStartup + 2f;
                while (!cancelled.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(cancelled.IsFaulted, Is.True);
                Assert.That(cancelled.Exception.InnerException, Is.TypeOf<OperationCanceledException>());
                Assert.That(cancelledCommitted, Is.False, "退出回放后不得继续提交异步业务。");
                Assert.That(abandoned, Is.EqualTo(31), "放弃的已加载资源必须只归还一次。");
            }
            finally
            {
                CloseContinuationScene(liveScene, liveContext, liveOwner);
                if (replayScene.IsValid()) CloseContinuationScene(replayScene, replayContext, replayOwner);
            }
        }

        [Test]
        public void ReplayMovementLock_DoesNotReleaseLifecycleOwnerLocks()
        {
            object context;
            GameObject actor;
            Scene scene = CreateContinuationScene(true, out context, out actor);
            try
            {
                Component movement = actor.AddComponent(GetRuntimeType("PlayerMoveCtrl"));
                object router = GetRuntimeType("PlayerOperationRouter").GetMethod("GetOrAdd").Invoke(null, new object[] { actor });
                MethodInfo setLock = movement.GetType().GetMethod("SetExternalLock", new[] { typeof(object), typeof(bool) });
                object lifeOwner = new object();
                setLock.Invoke(movement, new object[] { lifeOwner, true });
                object operation = Activator.CreateInstance(GetRuntimeType("GameplayOperation"));
                operation.GetType().GetField("Kind").SetValue(operation, Enum.Parse(GetRuntimeType("GameplayOperationKind"), "MovementLock"));
                operation.GetType().GetField("BoolValue").SetValue(operation, true);
                router.GetType().GetMethod("Execute").Invoke(router, new[] { operation });
                operation.GetType().GetField("BoolValue").SetValue(operation, false);
                router.GetType().GetMethod("Execute").Invoke(router, new[] { operation });
                Assert.That(movement.GetType().GetProperty("IsExternallyLocked").GetValue(movement), Is.True);
                setLock.Invoke(movement, new object[] { lifeOwner, false });
                Assert.That(movement.GetType().GetProperty("IsExternallyLocked").GetValue(movement), Is.False);
            }
            finally
            {
                CloseContinuationScene(scene, context, actor);
            }
        }

        [Test]
        public void CombatVoiceRandom_UsesRestorableActorStateWithoutGlobalRandom()
        {
            Type profileType = GetRuntimeType("CombatVoiceSO");
            ScriptableObject profile = ScriptableObject.CreateInstance(profileType);
            Type groupType = GetRuntimeType("CombatVoiceGroup");
            object group = Activator.CreateInstance(groupType);
            object cue = Enum.Parse(GetRuntimeType("CombatVoiceCue"), "Hurt");
            groupType.GetField("_cue", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(group, cue);
            groupType.GetField("_chance", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(group, 1f);
            Type lineType = GetRuntimeType("CombatVoiceLine");
            Array lines = Array.CreateInstance(lineType, 3);
            for (int i = 0; i < 3; i++) lines.SetValue(Activator.CreateInstance(lineType, "line" + i, string.Empty), i);
            groupType.GetField("_lines", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(group, lines);
            Array groups = Array.CreateInstance(groupType, 1);
            groups.SetValue(group, 0);
            profileType.GetField("_groups", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(profile, groups);
            UnityEngine.Random.State previous = UnityEngine.Random.state;
            try
            {
                MethodInfo pick = profileType.GetMethod("TryPickLine");
                uint firstState = 123u;
                uint replayState = 123u;
                for (int i = 0; i < 20; i++)
                {
                    object[] firstArgs = { cue, firstState, null };
                    Assert.That(pick.Invoke(profile, firstArgs), Is.True);
                    firstState = (uint)firstArgs[1];
                    UnityEngine.Random.InitState(41 + i);
                    float expectedGlobal = UnityEngine.Random.value;
                    UnityEngine.Random.InitState(41 + i);
                    object[] replayArgs = { cue, replayState, null };
                    Assert.That(pick.Invoke(profile, replayArgs), Is.True);
                    replayState = (uint)replayArgs[1];
                    Assert.That(replayArgs[2], Is.SameAs(firstArgs[2]));
                    Assert.That(replayState, Is.EqualTo(firstState));
                    Assert.That(UnityEngine.Random.value, Is.EqualTo(expectedGlobal));
                }
            }
            finally
            {
                UnityEngine.Random.state = previous;
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void InitialInputs_RestoreHeldStateWithoutExecutingAnotherFireCommand()
        {
            object context;
            GameObject actor;
            Scene scene = CreateContinuationScene(true, out context, out actor);
            try
            {
                actor.AddComponent<CharacterController>();
                Component movement = actor.AddComponent(GetRuntimeType("PlayerMoveCtrl"));
                Component aim = actor.AddComponent(GetRuntimeType("PlayerAimCtrl"));
                movement.GetType().GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(movement, null);
                Component combat = actor.AddComponent(GetRuntimeType("WeaponCombatCtrl"));
                Component action = actor.AddComponent(GetRuntimeType("PlayerActionCtrl"));
                object router = GetRuntimeType("PlayerOperationRouter").GetMethod("GetOrAdd").Invoke(null, new object[] { actor });
                movement.GetType().GetMethod("SetMoveInput").Invoke(movement, new object[] { new Vector2(0.3f, 0.8f) });
                movement.GetType().GetMethod("SetSprintInput").Invoke(movement, new object[] { true });
                object started = Enum.Parse(GetRuntimeType("PlayerInputPhase"), "Started");
                aim.GetType().GetMethod("ReceiveAimInput").Invoke(aim, new[] { started });
                combat.GetType().GetField("_isFireHeld", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(combat, true);
                combat.GetType().GetField("_nextShotTime", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(combat, 123f);
                IList inputs = (IList)router.GetType().GetMethod("CaptureInitialInputs").Invoke(router, null);
                Assert.That(inputs.Count, Is.EqualTo(4));
                foreach (object operation in inputs)
                {
                    string input = operation.GetType().GetField("Action").GetValue(operation).ToString();
                    string phase = operation.GetType().GetField("Phase").GetValue(operation).ToString();
                    Assert.That(phase, Is.EqualTo(input == "Move" ? "Performed" : "Started"));
                }
                movement.GetType().GetMethod("SetMoveInput").Invoke(movement, new object[] { Vector2.zero });
                movement.GetType().GetMethod("SetSprintInput").Invoke(movement, new object[] { false });
                aim.GetType().GetMethod("ReceiveAimInput").Invoke(aim,
                    new[] { Enum.Parse(GetRuntimeType("PlayerInputPhase"), "Canceled") });
                router.GetType().GetMethod("RestoreInitialInputs").Invoke(router, new object[] { inputs });
                Assert.That(movement.GetType().GetProperty("MoveInput").GetValue(movement), Is.EqualTo(new Vector2(0.3f, 0.8f)));
                Assert.That(movement.GetType().GetProperty("IsSprintRequested").GetValue(movement), Is.True);
                Assert.That(aim.GetType().GetProperty("IsAimInputHeld").GetValue(aim), Is.True);
                Assert.That(action.GetType().GetProperty("IsFiring").GetValue(action), Is.True);
                Assert.That(combat.GetType().GetProperty("IsFireHeld").GetValue(combat), Is.True);
                Assert.That(combat.GetType().GetProperty("NextShotTime").GetValue(combat), Is.EqualTo(123f));
            }
            finally
            {
                CloseContinuationScene(scene, context, actor);
            }
        }

        [Test]
        public void CameraBootstrap_RestoresLookAndForcedStateWithoutTurningBody()
        {
            object context;
            GameObject actor;
            Scene scene = CreateContinuationScene(true, out context, out actor);
            try
            {
                Component camera = CreateSimulationCamera(actor);
                Type cameraType = camera.GetType();
                actor.transform.rotation = Quaternion.Euler(0f, 143f, 0f);
                camera.transform.localPosition = new Vector3(0f, 1.3f, 0f);
                camera.transform.localRotation = Quaternion.Euler(-17f, -63f, 0f);
                cameraType.GetField("_yaw", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(camera, 80f);
                cameraType.GetField("_pitch", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(camera, -17f);
                cameraType.GetField("_isThirdPerson", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(camera, true);
                cameraType.GetField("_lookInput", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(camera, new Vector2(2f, -4f));
                cameraType.GetMethod("BeginForcedPitch").Invoke(camera, new object[] { 55f, 12f });
                cameraType.GetMethod("BeginForcedHeightDrop").Invoke(camera, new object[] { 0.3f, 9f });
                cameraType.GetField("_lookInput", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(camera, new Vector2(2f, -4f));
                object captured = cameraType.GetMethod("CaptureSimulationState").Invoke(camera, null);
                object stored = JsonUtility.FromJson(JsonUtility.ToJson(captured), captured.GetType());
                Quaternion body = actor.transform.rotation;
                Quaternion view = camera.transform.rotation;
                cameraType.GetMethod("EndForcedPitchImmediate").Invoke(camera, null);
                cameraType.GetMethod("EndForcedHeightDropImmediate").Invoke(camera, null);
                cameraType.GetField("_isThirdPerson", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(camera, false);
                actor.transform.rotation = body;
                camera.transform.localPosition = Vector3.zero;
                camera.transform.localRotation = Quaternion.identity;
                cameraType.GetMethod("RestoreSimulationState").Invoke(camera, new[] { stored });
                Assert.That(Quaternion.Angle(actor.transform.rotation, body), Is.LessThan(0.001f));
                Assert.That(Quaternion.Angle(camera.transform.rotation, view), Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(camera.transform.localPosition, new Vector3(0f, 1.3f, 0f)), Is.LessThan(0.00001f));
                object restored = cameraType.GetMethod("CaptureSimulationState").Invoke(camera, null);
                Assert.That(JsonUtility.ToJson(restored), Is.EqualTo(JsonUtility.ToJson(captured)));
            }
            finally
            {
                CloseContinuationScene(scene, context, actor);
            }
        }

        [Test]
        public void ReplayCameraControl_UsesRecordedStateWhileLiveCameraAuthorityChanges()
        {
            object context;
            GameObject actor;
            Scene scene = CreateContinuationScene(true, out context, out actor);
            object modal = new object();
            Type authorityType = GetRuntimeType("CameraControlAuthority");
            Component camera = null;
            try
            {
                camera = CreateSimulationCamera(actor);
                Type cameraType = camera.GetType();
                cameraType.GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(camera, null);
                object router = GetRuntimeType("PlayerOperationRouter").GetMethod("GetOrAdd").Invoke(null, new object[] { actor });
                authorityType.GetMethod("Acquire").Invoke(null, new[] { modal });
                object state = cameraType.GetMethod("CaptureSimulationState").Invoke(camera, null);
                Assert.That(state.GetType().GetField("IsExternallyControlled").GetValue(state), Is.False);
                object operation = Activator.CreateInstance(GetRuntimeType("GameplayOperation"));
                operation.GetType().GetField("Kind").SetValue(operation, Enum.Parse(GetRuntimeType("GameplayOperationKind"), "CameraControl"));
                operation.GetType().GetField("BoolValue").SetValue(operation, true);
                router.GetType().GetMethod("Execute").Invoke(router, new[] { operation });
                authorityType.GetMethod("Release").Invoke(null, new[] { modal });
                state = cameraType.GetMethod("CaptureSimulationState").Invoke(camera, null);
                Assert.That(state.GetType().GetField("IsExternallyControlled").GetValue(state), Is.True);
                SetSimulationClock(context, 1d);
                Assert.That(context.GetType().GetMethod("ExecuteStep").Invoke(context,
                    new object[] { "actor.0/0|FirstPersonCameraCtrl", "LateUpdate" }), Is.True);
                state = cameraType.GetMethod("CaptureSimulationState").Invoke(camera, null);
                Assert.That(state.GetType().GetField("WasControlled").GetValue(state), Is.True);
                operation.GetType().GetField("BoolValue").SetValue(operation, false);
                router.GetType().GetMethod("Execute").Invoke(router, new[] { operation });
                state = cameraType.GetMethod("CaptureSimulationState").Invoke(camera, null);
                Assert.That(state.GetType().GetField("IsExternallyControlled").GetValue(state), Is.False);
            }
            finally
            {
                authorityType.GetMethod("Release").Invoke(null, new[] { modal });
                if (camera) camera.GetType().GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(camera, null);
                CloseContinuationScene(scene, context, actor);
            }
        }

        [Test]
        public void ReplayWorldResolution_DoesNotAliasMissingSourceObjectsToActorsOrServices()
        {
            object context;
            GameObject actor;
            Scene scene = CreateContinuationScene(true, out context, out actor);
            GameObject service = new GameObject("ReplayPhysics");
            GameObject clonedWorld = new GameObject("ExplicitWorldClone");
            SceneManager.MoveGameObjectToScene(service, scene);
            SceneManager.MoveGameObjectToScene(clonedWorld, scene);
            try
            {
                MethodInfo register = context.GetType().GetMethod("RegisterObject");
                MethodInfo resolve = context.GetType().GetMethod("ResolveObject");
                MethodInfo resolveRegistered = context.GetType().GetMethod("ResolveRegisteredObject");
                register.Invoke(context, new object[] { "service.physics", service });
                register.Invoke(context, new object[] { "world/10000", clonedWorld });
                foreach (GameObject root in new[] { actor, service })
                {
                    string missingId = "world/" + root.transform.GetSiblingIndex();
                    Assert.That(resolve.Invoke(context, new object[] { missingId }), Is.Null);
                    Assert.That(resolveRegistered.Invoke(context, new object[] { missingId }), Is.Null);
                }
                Assert.That(resolve.Invoke(context, new object[] { "actor.0" }), Is.SameAs(actor));
                Assert.That(resolve.Invoke(context, new object[] { "service.physics" }), Is.SameAs(service));
                Assert.That(resolve.Invoke(context, new object[] { "world/10000" }), Is.SameAs(clonedWorld));
                Assert.That(context.GetType().GetMethod("GetObjectId").Invoke(context, new object[] { actor }),
                    Is.EqualTo("actor.0"));
                Assert.That(context.GetType().GetMethod("GetObjectId").Invoke(context, new object[] { service }),
                    Is.EqualTo("service.physics"));
            }
            finally
            {
                CloseContinuationScene(scene, context, actor);
            }
        }

        [Test]
        public void PooledSimulationObject_ReplacesRecordedStepIdentityOnRespawn()
        {
            object context;
            GameObject actor;
            Scene scene = CreateContinuationScene(false, out context, out actor);
            GameObject projectile = new GameObject("PooledProjectile");
            SceneManager.MoveGameObjectToScene(projectile, scene);
            try
            {
                Component behaviour = projectile.AddComponent(GetRuntimeType("WeaponProjectileCtrl"));
                MethodInfo spawn = context.GetType().GetMethod("RegisterSpawn");
                MethodInfo record = context.GetType().GetMethod("RecordStep");
                MethodInfo resolve = context.GetType().GetMethod("ResolveObject");
                string first = (string)spawn.Invoke(context, new object[] { projectile, actor.transform, "projectile" });
                record.Invoke(context, new object[] { behaviour, "Update" });
                IDictionary targets = (IDictionary)context.GetType().GetField("_stepTargetIds",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(context);
                Assert.That(targets[behaviour], Is.EqualTo(first + "|WeaponProjectileCtrl"));
                string second = (string)spawn.Invoke(context, new object[] { projectile, actor.transform, "projectile" });
                record.Invoke(context, new object[] { behaviour, "Update" });
                Assert.That(second, Is.Not.EqualTo(first));
                Assert.That(targets[behaviour], Is.EqualTo(second + "|WeaponProjectileCtrl"));
                Assert.That(resolve.Invoke(context, new object[] { first }), Is.Null);
                Assert.That(resolve.Invoke(context, new object[] { second }), Is.SameAs(projectile));
            }
            finally
            {
                CloseContinuationScene(scene, context, actor);
            }
        }

        private static Component CreateSimulationCamera(GameObject actor)
        {
            Component input = actor.AddComponent(GetRuntimeType("PlayerInputCtrl"));
            GameObject pivot = new GameObject("ReplayCamera");
            pivot.transform.SetParent(actor.transform, false);
            Type cameraType = GetRuntimeType("FirstPersonCameraCtrl");
            Component camera = pivot.AddComponent(cameraType);
            cameraType.GetField("_inputCtrl", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(camera, input);
            cameraType.GetField("_yawRoot", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(camera, actor.transform);
            cameraType.GetField("_pitchPivot", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(camera, pivot.transform);
            cameraType.GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(camera, null);
            return camera;
        }

        [Test]
        public void CombatVoiceState_RestoresRelativeClockQueueCooldownAndCurrentSubtitle()
        {
            object sourceContext;
            GameObject source;
            Scene sourceScene = CreateContinuationScene(true, out sourceContext, out source);
            object replayContext = null;
            GameObject replay = null;
            Scene replayScene = default;
            ScriptableObject profile = ScriptableObject.CreateInstance(GetRuntimeType("CombatVoiceSO"));
            try
            {
                Type voiceType = GetRuntimeType("CombatVoiceCtrl");
                Type lineType = GetRuntimeType("CombatVoiceLine");
                source.AddComponent(GetRuntimeType("PlayerInfo"));
                Component voice = source.AddComponent(voiceType);
                voiceType.GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(voice, null);
                voiceType.GetMethod("SetVoiceProfile").Invoke(voice, new object[] { profile });
                SetSimulationClock(sourceContext, 100d);
                voiceType.GetField("_randomState", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(voice, 735u);
                voiceType.GetField("_killStreak", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(voice, 2);
                voiceType.GetField("_lastKillTime", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(voice, 97f);
                voiceType.GetField("_nextAutomaticVoiceTime", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(voice, 106f);
                voiceType.GetField("_voiceBusyUntil", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(voice, 104f);
                voiceType.GetField("_playingDuration", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(voice, 10f);
                object playing = Activator.CreateInstance(lineType, "正在播放", string.Empty);
                voiceType.GetField("_playingLine", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(voice, playing);
                object queue = voiceType.GetField("_audioQueue", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(voice);
                queue.GetType().GetMethod("Enqueue").Invoke(queue, new[] { Activator.CreateInstance(lineType, "下一句", string.Empty) });
                object captured = voiceType.GetMethod("CaptureSimulationState").Invoke(voice, null);
                object stored = JsonUtility.FromJson(JsonUtility.ToJson(captured), captured.GetType());

                replayScene = CreateContinuationScene(true, out replayContext, out replay);
                SetSimulationClock(replayContext, 500d);
                replayContext.GetType().GetProperty("IsBootstrapping").SetValue(replayContext, true);
                replay.AddComponent(GetRuntimeType("PlayerInfo"));
                Component restoredVoice = replay.AddComponent(voiceType);
                voiceType.GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(restoredVoice, null);
                voiceType.GetMethod("SetVoiceProfile").Invoke(restoredVoice, new object[] { profile });
                VoicePublicationProbe subtitle = new VoicePublicationProbe();
                EventInfo published = replayContext.GetType().GetEvent("VoicePublished");
                ParameterInfo[] signature = published.EventHandlerType.GetMethod("Invoke").GetParameters();
                ParameterExpression[] parameters = new ParameterExpression[signature.Length];
                for (int i = 0; i < parameters.Length; i++)
                {
                    parameters[i] = Expression.Parameter(signature[i].ParameterType);
                }
                Delegate listener = Expression.Lambda(published.EventHandlerType,
                    Expression.Call(Expression.Constant(subtitle), nameof(VoicePublicationProbe.Receive), null,
                        Expression.Convert(parameters[0], typeof(object)), parameters[1], parameters[2], parameters[3]),
                    parameters).Compile();
                published.AddEventHandler(replayContext, listener);
                Task restoring = (Task)voiceType.GetMethod("RestoreSimulationStateAsync").Invoke(restoredVoice, new[] { stored });
                Assert.That(restoring.IsCompletedSuccessfully, Is.True);
                object restored = voiceType.GetMethod("CaptureSimulationState").Invoke(restoredVoice, null);
                foreach (string field in new[] { "RandomState", "KillStreak", "LastKillElapsed", "AutomaticCooldownRemaining", "BusyRemaining", "PlayingDuration", "HasPlayingLine", "HasLoadingLine" })
                    Assert.That(restored.GetType().GetField(field).GetValue(restored),
                        Is.EqualTo(captured.GetType().GetField(field).GetValue(captured)), field);
                Assert.That(voiceType.GetField("_lastKillTime", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(restoredVoice), Is.EqualTo(497f));
                Assert.That(voiceType.GetField("_nextAutomaticVoiceTime", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(restoredVoice), Is.EqualTo(506f));
                Assert.That(((IList)restored.GetType().GetField("Queue").GetValue(restored)).Count, Is.EqualTo(1));
                Assert.That(subtitle.Text, Is.EqualTo("正在播放"));
                Assert.That(subtitle.Duration, Is.EqualTo(4f));
                Assert.That(subtitle.Count, Is.EqualTo(1));
            }
            finally
            {
                CloseContinuationScene(sourceScene, sourceContext, source);
                if (replayScene.IsValid()) CloseContinuationScene(replayScene, replayContext, replay);
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        private sealed class VoicePublicationProbe
        {
            public string Text;
            public float Duration;
            public int Count;

            public void Receive(object speaker, string text, float duration, float distance)
            {
                Text = text;
                Duration = duration;
                Count++;
            }
        }

        [Test]
        public void CombatBootstrap_UsesWeaponIdentityAndRestoresHeldFireWithoutShooting()
        {
            GameObject source = new GameObject("SourceCombat");
            GameObject replay = new GameObject("ReplayCombat");
            UnityEngine.Object first = UnityEngine.Object.Instantiate(AssetDatabase.LoadMainAssetAtPath("Assets/SO/Weapons/Data/AK.asset"));
            UnityEngine.Object second = UnityEngine.Object.Instantiate(AssetDatabase.LoadMainAssetAtPath("Assets/SO/Weapons/Data/M1911.asset"));
            try
            {
                Type combatType = GetRuntimeType("WeaponCombatCtrl");
                Component sourceCombat = source.AddComponent(combatType);
                Component replayCombat = replay.AddComponent(combatType);
                MethodInfo getAmmo = combatType.GetMethod("GetOrCreateAmmoState", BindingFlags.Instance | BindingFlags.NonPublic);
                UnityEngine.Object[] originals =
                {
                    AssetDatabase.LoadMainAssetAtPath("Assets/SO/Weapons/Data/AK.asset"),
                    AssetDatabase.LoadMainAssetAtPath("Assets/SO/Weapons/Data/M1911.asset")
                };
                for (int i = 0; i < originals.Length; i++)
                {
                    combatType.GetField("_weaponData", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(sourceCombat, originals[i]);
                    combatType.GetField("_ammoState", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(sourceCombat,
                        getAmmo.Invoke(sourceCombat, new object[] { originals[i] }));
                    combatType.GetMethod("SetCurrentAmmo").Invoke(sourceCombat, new object[] { i == 0 ? 7 : 4, i == 0 ? 33 : 21 });
                }
                combatType.GetField("_isFireHeld", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(sourceCombat, true);
                combatType.GetField("_nextShotTime", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(sourceCombat, 24f);
                object state = combatType.GetMethod("CaptureSimulationState").Invoke(sourceCombat, null);
                state = JsonUtility.FromJson(JsonUtility.ToJson(state), state.GetType());
                combatType.GetField("_weaponData", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(replayCombat, second);
                int shots = 0;
                EventInfo shotFired = combatType.GetEvent("ShotFired");
                shotFired.AddEventHandler(replayCombat, CreateEventListener(shotFired.EventHandlerType, () => shots++));
                combatType.GetMethod("RestoreSimulationState").Invoke(replayCombat, new[] { state });
                Assert.That(shots, Is.Zero);
                Assert.That(combatType.GetProperty("IsFireHeld").GetValue(replayCombat), Is.True);
                Assert.That(combatType.GetProperty("NextShotTime").GetValue(replayCombat), Is.EqualTo(24f));
                Assert.That(combatType.GetProperty("MagazineAmmo").GetValue(replayCombat), Is.EqualTo(4));
                Assert.That(combatType.GetProperty("ReserveAmmo").GetValue(replayCombat), Is.EqualTo(21));
                object[] ammoArgs = { first, 0, 0 };
                Assert.That(combatType.GetMethod("TryGetAmmo").Invoke(replayCombat, ammoArgs), Is.True);
                Assert.That(ammoArgs[1], Is.EqualTo(7));
                Assert.That(ammoArgs[2], Is.EqualTo(33));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(replay);
                UnityEngine.Object.DestroyImmediate(first);
                UnityEngine.Object.DestroyImmediate(second);
            }
        }

        [TestCase("Reload")]
        [TestCase("Fire")]
        public void ActionBootstrap_DoesNotRepeatConsumedAmmoOrFireMarkers(string actionName)
        {
            GameObject source = new GameObject("SourceAction");
            GameObject replay = new GameObject("ReplayAction");
            try
            {
                Type actionType = GetRuntimeType("WeaponActionCtrl");
                Component sourceAction = source.AddComponent(actionType);
                Component replayAction = replay.AddComponent(actionType);
                UnityEngine.Object actionSet = AssetDatabase.LoadMainAssetAtPath("Assets/SO/Weapons/Actions/AK.asset");
                object[] actionArgs = { Enum.Parse(GetRuntimeType("WeaponActionType"), actionName), null };
                Assert.That(actionSet.GetType().GetMethod("TryGetAction").Invoke(actionSet, actionArgs), Is.True);
                object definition = actionArgs[1];
                actionType.GetField("_currentActionSet", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(sourceAction, actionSet);
                actionType.GetField("_currentActionSet", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(replayAction, actionSet);
                actionType.GetMethod("BeginAction", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(sourceAction, new[] { definition, (object)false });
                MethodInfo tick = actionType.GetMethod("TickAction", BindingFlags.Instance | BindingFlags.NonPublic);
                float duration = (float)definition.GetType().GetProperty("Duration").GetValue(definition);
                if (actionName == "Reload") tick.Invoke(sourceAction, new object[] { duration * 0.8f });
                object state = actionType.GetMethod("CaptureSimulationState").Invoke(sourceAction, null);
                state = JsonUtility.FromJson(JsonUtility.ToJson(state), state.GetType());
                int markers = 0;
                EventInfo markerReached = actionType.GetEvent("MarkerReached");
                markerReached.AddEventHandler(replayAction, CreateEventListener(markerReached.EventHandlerType, () => markers++));
                actionType.GetMethod("RestoreSimulationState").Invoke(replayAction, new[] { state });
                tick.Invoke(replayAction, new object[] { duration });
                Assert.That(markers, Is.Zero, "bootstrap前已提交的弹药/射击事件不能再次提交。");
                Assert.That(actionType.GetProperty("IsBusy").GetValue(replayAction), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(replay);
            }
        }

        [Test]
        public void MatchLifecycle_UsesRecordedScaledStepsAndFreezesAfterRoundEnd()
        {
            object context;
            GameObject owner;
            Scene scene = CreateContinuationScene(true, out context, out owner);
            try
            {
                Type lifecycleType = GetRuntimeType("GameplayMatchLifecycle");
                Component lifecycle = owner.AddComponent(lifecycleType);
                context.GetType().GetMethod("RegisterObject").Invoke(context,
                    new object[] { "service.match", owner });
                lifecycleType.GetMethod("Configure").Invoke(lifecycle,
                    new[] { Enum.Parse(GetRuntimeType("ModeKind"), "TeamDeathmatch"), null });
                object state = Activator.CreateInstance(GetRuntimeType("GameplayMatchLifecycleState"));
                state.GetType().GetField("State").SetValue(state,
                    Enum.Parse(GetRuntimeType("MatchState"), "InRound"));
                state.GetType().GetField("RoundIndex").SetValue(state, 3);
                state.GetType().GetField("RuleTimeRemaining").SetValue(state, 10f);
                state.GetType().GetField("HasTimeLimit").SetValue(state, true);
                lifecycleType.GetMethod("RestoreState").Invoke(lifecycle, new[] { state });
                Assert.That(GetProperty<bool>(context, "IsPlayable"), Is.True);
                MethodInfo clock = context.GetType().GetMethod("SetClock", new[]
                {
                    typeof(float), typeof(float), typeof(float), typeof(double), typeof(double)
                });
                clock.Invoke(context, new object[] { 0.25f, 2f, 0.125f, 100d, 800d });
                lifecycleType.GetMethod("Tick").Invoke(lifecycle, null);
                Assert.That(GetProperty<float>(lifecycle, "RoundTimeRemaining"), Is.EqualTo(10f));
                MethodInfo execute = context.GetType().GetMethod("ExecuteStep");
                Assert.That(execute.Invoke(context,
                    new object[] { "service.match|GameplayMatchLifecycle", "Tick" }), Is.EqualTo(true));
                Assert.That(GetProperty<float>(lifecycle, "RoundTimeRemaining"), Is.EqualTo(9.75f));
                state.GetType().GetField("State").SetValue(state,
                    Enum.Parse(GetRuntimeType("MatchState"), "RoundOver"));
                state.GetType().GetField("RuleTimeRemaining").SetValue(state, 9.75f);
                state.GetType().GetField("FriendlyScore").SetValue(state, 2);
                state.GetType().GetField("CompletedRoundCount").SetValue(state, 3);
                state.GetType().GetField("WinningTeam").SetValue(state, 1);
                object stored = JsonUtility.FromJson(JsonUtility.ToJson(state), state.GetType());
                lifecycleType.GetMethod("ApplyState").Invoke(lifecycle, new[] { stored });
                stored.GetType().GetField("RuleTimeRemaining").SetValue(stored, 1f);
                clock.Invoke(context, new object[] { 5f, 20f, 0.25f, 105d, 820d });
                execute.Invoke(context, new object[] { "service.match|GameplayMatchLifecycle", "Tick" });
                Assert.That(GetProperty<float>(lifecycle, "RoundTimeRemaining"), Is.EqualTo(9.75f));
                Assert.That(GetProperty<bool>(context, "IsPlayable"), Is.False);
                Assert.That(GetProperty<int>(context, "RoundIndex"), Is.EqualTo(3));
                Assert.That(GetProperty<int>(lifecycle, "FriendlyScore"), Is.EqualTo(2));
                Assert.That(GetProperty<int>(lifecycle, "CompletedRoundCount"), Is.EqualTo(3));
                Assert.That(GetProperty<int>(lifecycle, "WinningTeam"), Is.EqualTo(1));
            }
            finally
            {
                CloseContinuationScene(scene, context, owner);
            }
        }

        private static Delegate CreateEventListener(Type delegateType, Action action)
        {
            ParameterInfo[] signature = delegateType.GetMethod("Invoke").GetParameters();
            ParameterExpression[] parameters = new ParameterExpression[signature.Length];
            for (int i = 0; i < signature.Length; i++) parameters[i] = Expression.Parameter(signature[i].ParameterType);
            return Expression.Lambda(delegateType, Expression.Invoke(Expression.Constant(action)), parameters).Compile();
        }

        private static Scene CreateContinuationScene(bool replay, out object context, out GameObject actor)
        {
            Scene scene = EditorSceneManager.NewPreviewScene();
            actor = new GameObject("ContinuationOwner");
            SceneManager.MoveGameObjectToScene(actor, scene);
            context = Activator.CreateInstance(GetRuntimeType("GameplaySimulationContext"), scene, replay, 456u);
            context.GetType().GetMethod("RegisterActor").Invoke(context, new object[] { 0, actor, 0 });
            GetRuntimeType("GameplaySimulation").GetMethod("Register").Invoke(null, new[] { context });
            return scene;
        }

        private static void CloseContinuationScene(Scene scene, object context, GameObject actor)
        {
            GetRuntimeType("GameplaySimulation").GetMethod("Unregister").Invoke(null, new[] { context });
            if (actor) UnityEngine.Object.DestroyImmediate(actor);
            EditorSceneManager.ClosePreviewScene(scene);
        }

        private static void SetSimulationClock(object context, double time)
        {
            context.GetType().GetMethod("SetClock", new[] { typeof(float), typeof(float), typeof(float), typeof(double), typeof(double) })
                .Invoke(context, new object[] { 0.02f, 0.02f, 1f, time, time });
        }

        private static Task<bool> ReleaseContinuation(object context, string id, Action beforeResume = null)
        {
            return (Task<bool>)context.GetType().GetMethod("ReleaseAsyncContinuationAsync").Invoke(context, new object[] { id, beforeResume });
        }

        private static Task<int> StartSimulationAwait(Component owner, Task<int> preparation, string channel,
            Action<int> committed = null, Action<int> abandon = null)
        {
            MethodInfo generic = null;
            foreach (MethodInfo candidate in GetRuntimeType("GameplaySimulation").GetMethods())
                if (candidate.Name == "AwaitAsync" && candidate.IsGenericMethodDefinition) generic = candidate;
            Assert.That(generic, Is.Not.Null);
            object awaiter = generic.MakeGenericMethod(typeof(int)).Invoke(null, new object[] { owner, preparation, channel, abandon });
            TaskCompletionSource<int> completion = new TaskCompletionSource<int>();
            Action resume = () =>
            {
                try
                {
                    int result = (int)awaiter.GetType().GetMethod("GetResult").Invoke(awaiter, null);
                    committed?.Invoke(result);
                    completion.SetResult(result);
                }
                catch (TargetInvocationException exception)
                {
                    completion.SetException(exception.InnerException);
                }
            };
            if ((bool)awaiter.GetType().GetProperty("IsCompleted").GetValue(awaiter)) resume();
            else awaiter.GetType().GetMethod("OnCompleted").Invoke(awaiter, new object[] { resume });
            return completion.Task;
        }

        private static string RegisterTestSpawn(object context, MethodInfo spawn, Component owner, string channel, List<GameObject> objects)
        {
            GameObject instance = new GameObject(channel);
            objects.Add(instance);
            return (string)spawn.Invoke(context, new object[] { instance, owner, channel });
        }

        private static object CreateOperationInstruction(int slot, double time, long sequence, string kind)
        {
            object stamp = Activator.CreateInstance(GetRuntimeType("MatchReplayTimestamp"));
            stamp.GetType().GetField("MatchTime").SetValue(stamp, time);
            stamp.GetType().GetField("RoundTime").SetValue(stamp, time);
            stamp.GetType().GetField("Sequence").SetValue(stamp, sequence);
            object operation = Activator.CreateInstance(GetRuntimeType("GameplayOperation"));
            operation.GetType().GetField("Kind").SetValue(operation, Enum.Parse(GetRuntimeType("GameplayOperationKind"), kind));
            object instruction = Activator.CreateInstance(GetRuntimeType("MatchReplayInstruction"));
            instruction.GetType().GetField("Stamp").SetValue(instruction, stamp);
            instruction.GetType().GetField("Kind").SetValue(instruction, Enum.Parse(GetRuntimeType("MatchReplayInstructionKind"), "Operation"));
            instruction.GetType().GetField("ActorSlot").SetValue(instruction, slot);
            instruction.GetType().GetField("Operation").SetValue(instruction, operation);
            return instruction;
        }

        private static void SeedInputRecorder(object recorder, int actorSlot, double end)
        {
            object bootstrap = Activator.CreateInstance(GetRuntimeType("MatchReplayBootstrap"));
            ((IList)recorder.GetType().GetField("_bootstraps", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(recorder)).Add(bootstrap);
            ((IList)recorder.GetType().GetField("_bootstrapInstructionIndices", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(recorder)).Add(0);
            ((IList)recorder.GetType().GetField("_roundStartBootstraps", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(recorder)).Add(true);
            IList instructions = (IList)recorder.GetType().GetField("_instructions", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(recorder);
            instructions.Add(CreateOperationInstruction(actorSlot, 0d, 0L, "Input"));
            instructions.Add(CreateOperationInstruction(actorSlot, end, 1L, "Input"));
            recorder.GetType().GetField("_lastTime", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(recorder, end);
        }

        private static SerializedProperty FindItem(SerializedProperty items, string key)
        {
            for (int index = 0; index < items.arraySize; index++)
            {
                SerializedProperty item = items.GetArrayElementAtIndex(index);
                if (item.FindPropertyRelative("_key").stringValue == key)
                {
                    return item;
                }
            }
            return null;
        }

        private static bool InvokeCategoryFilter(
            MethodInfo method,
            Type categoryType,
            string value)
        {
            return (bool)method.Invoke(null, new[] { Enum.Parse(categoryType, value) });
        }

        private static object CreateTracker()
        {
            Type configType = GetRuntimeType("MatchHighlightConfig");
            object config = Activator.CreateInstance(configType, new object[] { null });
            return Activator.CreateInstance(GetRuntimeType("MatchHighlightTracker"), config);
        }

        private static object CreateParticipant(
            int slot, string playerName, bool isAI = false)
        {
            Type slotType = GetRuntimeType("MatchSlotConfig");
            Type difficultyType = GetRuntimeType("AIDifficulty");
            object difficulty = Enum.Parse(difficultyType, "Normal");
            object slotConfig = Activator.CreateInstance(
                slotType,
                new object[]
                {
                    slot, 0, playerName, isAI, false, string.Empty,
                    difficulty, string.Empty, null
                });
            Type participantType = GetRuntimeType("MatchParticipant");
            ConstructorInfo constructor = participantType.GetConstructor(
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { slotType },
                null);
            Assert.That(constructor, Is.Not.Null);
            return constructor.Invoke(new[] { slotConfig });
        }

        private static bool RecordKill(
            object tracker,
            object killer,
            object victim,
            double occurredAt,
            object actor = null,
            string categoryName = "Pistol",
            string bodyPartName = null)
        {
            Type categoryType = GetRuntimeType("WeaponCategory");
            object pistol = Enum.Parse(categoryType, categoryName);
            Type nullableCategory = typeof(Nullable<>).MakeGenericType(categoryType);
            Type eventType = GetRuntimeType("KillAwardedEvent");
            Type[] signature = actor == null ? new[]
            {
                GetRuntimeType("MatchParticipant"),
                GetRuntimeType("MatchParticipant"),
                typeof(string),
                typeof(string),
                typeof(bool),
                nullableCategory,
                typeof(float),
                typeof(double),
                typeof(int)
            } : new[]
            {
                GetRuntimeType("MatchParticipant"),
                GetRuntimeType("MatchParticipant"),
                typeof(string),
                typeof(string),
                typeof(bool),
                nullableCategory,
                typeof(float),
                typeof(double),
                typeof(int),
                GetRuntimeType("MatchParticipant")
            };
            ConstructorInfo constructor = eventType.GetConstructor(signature);
            Assert.That(constructor, Is.Not.Null);
            object[] args = actor == null ? new object[]
            {
                killer, victim, "weapon.test.pistol", "测试手枪", false,
                pistol, 8f, occurredAt, 0
            } : new object[]
            {
                killer, victim, "weapon.test.pistol", "测试手枪", false,
                pistol, 8f, occurredAt, 0, actor
            };
            object killEvent = constructor.Invoke(args);
            if (bodyPartName != null)
            {
                object bodyPart = Enum.Parse(GetRuntimeType("BodyPart"), bodyPartName);
                return (bool)tracker.GetType().GetMethod("RecordResolvedKill").Invoke(
                    tracker, new[] { killEvent, bodyPart });
            }
            return (bool)tracker.GetType().GetMethod("RecordKill").Invoke(
                tracker,
                new[] { killEvent });
        }

        private static float GetCurrentScore(object tracker, object participant, double time)
        {
            return (float)tracker.GetType().GetMethod("GetCurrentScore").Invoke(
                tracker,
                new[] { participant, (object)time });
        }

        private static T GetProperty<T>(object target, string propertyName)
        {
            return (T)GetProperty(target, propertyName);
        }

        private static object GetProperty(object target, string propertyName)
        {
            return target.GetType().GetProperty(propertyName).GetValue(target);
        }

        private static Type GetRuntimeType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Assembly-CSharp 中缺少类型: " + typeName);
            return type;
        }
    }
}
