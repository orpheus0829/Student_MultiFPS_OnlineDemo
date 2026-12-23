using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GunDemo.Tests
{
    public sealed class MatchPostGameContentTests
    {
        private const string StagePath =
            "Assets/Prefabs/Match/PostGame/赛后展示点.prefab";
        private const string ReplayTracerPath =
            "Assets/Prefabs/Effects/Weapons/HovlBulletTracer.prefab";

        [Test]
        public void CharacterPortraitResolutionIgnoresTheSelectedProfileAvatar()
        {
            Type avatarCatalogType = Type.GetType("PlayerAvatarCatalogSO, Assembly-CSharp", true);
            Type characterCatalogType = Type.GetType("MatchReplayPortraitCatalogSO, Assembly-CSharp", true);
            Type avatarEntryType = Type.GetType("PlayerAvatarEntry, Assembly-CSharp", true);
            Type characterEntryType = Type.GetType("MatchReplayPortraitEntry, Assembly-CSharp", true);
            UnityEngine.Object catalog = ScriptableObject.CreateInstance(avatarCatalogType);
            UnityEngine.Object characterCatalog = ScriptableObject.CreateInstance(characterCatalogType);
            try
            {
                BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                object avatarEntry = Activator.CreateInstance(avatarEntryType);
                avatarEntryType.GetField("_avatarId", flags).SetValue(avatarEntry, "avatar.custom");
                avatarEntryType.GetField("_spriteResourceId", flags).SetValue(avatarEntry, "avatar.custom.sprite");
                Array avatarEntries = Array.CreateInstance(avatarEntryType, 1);
                avatarEntries.SetValue(avatarEntry, 0);
                avatarCatalogType.GetField("_entries", flags).SetValue(catalog, avatarEntries);

                object characterEntry = Activator.CreateInstance(characterEntryType);
                characterEntryType.GetField("_modelId", flags).SetValue(characterEntry, "character.test");
                characterEntryType.GetField("_portraitResourceId", flags).SetValue(characterEntry, "character.test.portrait");
                Array characterEntries = Array.CreateInstance(characterEntryType, 1);
                characterEntries.SetValue(characterEntry, 0);
                characterCatalogType.GetField("_entries", flags).SetValue(characterCatalog, characterEntries);
                avatarCatalogType.GetField("_characterPortraits", flags)
                    .SetValue(catalog, characterCatalog);

                Assert.That(avatarCatalogType.GetMethod("FindResourceId")
                    .Invoke(catalog, new object[] { "avatar.custom", "character.test", false }),
                    Is.EqualTo("avatar.custom.sprite"));
                Assert.That(avatarCatalogType.GetMethod("FindCharacterResourceId")
                    .Invoke(catalog, new object[] { "character.test" }),
                    Is.EqualTo("character.test.portrait"));
                Assert.That(avatarCatalogType.GetMethod("FindResourceId")
                    .Invoke(catalog, new object[] { "avatar.custom", "character.test", true }),
                    Is.EqualTo("character.test.portrait"));
            }
            finally
            {
                Object.DestroyImmediate(catalog);
                Object.DestroyImmediate(characterCatalog);
            }
        }

        [TestCase(true, 160L, 200L)]
        [TestCase(false, 160L, 160L)]
        public void SummaryUsesSavedExperienceDeltaInsteadOfRecalculatingRewards(bool saved, long previous, long expected)
        {
            Type recordType = Type.GetType("MatchHistoryRecord, Assembly-CSharp", true);
            Type weaponType = Type.GetType("AccountWeaponProficiency, Assembly-CSharp", true);
            Type summaryType = Type.GetType("MatchPostGameSummary, Assembly-CSharp", true);
            string json = "{\"_localSlot\":1,\"_players\":[{\"_slot\":1,\"_kills\":8,\"_deaths\":3,\"_assists\":2,\"_weaponStatistics\":[{\"WeaponId\":\"weapon.ak.data\",\"Kills\":8},{\"WeaponId\":\"weapon.kolibri.data\",\"Kills\":2}]}]}";
            object record = JsonUtility.FromJson(json, recordType);
            Array before = Array.CreateInstance(weaponType, 1);
            Array after = Array.CreateInstance(weaponType, 1);
            before.SetValue(JsonUtility.FromJson("{\"WeaponId\":\"weapon.ak.data\",\"Experience\":" + previous + "}", weaponType), 0);
            after.SetValue(JsonUtility.FromJson("{\"WeaponId\":\"weapon.ak.data\",\"Experience\":200}", weaponType), 0);
            object summary = Activator.CreateInstance(summaryType, new object[] { "preview", record, before, after, saved });
            object[] rewards = ((IEnumerable)summaryType.GetProperty("Weapons").GetValue(summary)).Cast<object>().ToArray();
            Assert.That(rewards.Length, Is.EqualTo(1));
            Assert.That(rewards[0].GetType().GetProperty("PreviousExperience").GetValue(rewards[0]), Is.EqualTo(previous));
            Assert.That(rewards[0].GetType().GetProperty("CurrentExperience").GetValue(rewards[0]), Is.EqualTo(expected));
            Assert.That(rewards[0].GetType().GetProperty("GainedExperience").GetValue(rewards[0]), Is.EqualTo(expected - previous));
            Assert.That(summaryType.GetProperty("Kills").GetValue(summary), Is.EqualTo(8));
            Assert.That(summaryType.GetProperty("Deaths").GetValue(summary), Is.EqualTo(3));
            Assert.That(summaryType.GetProperty("Assists").GetValue(summary), Is.EqualTo(2));
        }

        [Test]
        public void PostMatchScoreboardStartsHiddenRespondsToCommandsAndRestoresItsParent()
        {
            Type boardType = Type.GetType("ScoreboardUI, Assembly-CSharp", true);
            Type commandType = Type.GetType("PlayerInputCommand, Assembly-CSharp", true);
            Type actionType = Type.GetType("GJInputAction, Assembly-CSharp", true);
            Type phaseType = Type.GetType("PlayerInputPhase, Assembly-CSharp", true);
            GameObject root = new GameObject("PostMatchScoreboardTest");
            root.SetActive(false);
            try
            {
                Component board = root.AddComponent(boardType);
                GameObject panel = new GameObject("Panel", typeof(RectTransform));
                panel.transform.SetParent(root.transform, false);
                GameObject destination = new GameObject("Result", typeof(RectTransform));
                destination.transform.SetParent(root.transform, false);
                BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                boardType.GetField("_panel", flags).SetValue(board, panel);
                MethodInfo command = boardType.GetMethod("HandleCommand", flags);
                object started = Activator.CreateInstance(commandType, new object[]
                    { Enum.Parse(actionType, "Scoreboard"), Enum.Parse(phaseType, "Started"), Vector2.zero });
                object canceled = Activator.CreateInstance(commandType, new object[]
                    { Enum.Parse(actionType, "Scoreboard"), Enum.Parse(phaseType, "Canceled"), Vector2.zero });
                boardType.GetMethod("SetPostMatchCinematic").Invoke(board, new object[] { true });
                command.Invoke(board, new[] { started });
                Assert.That(panel.activeSelf, Is.False);
                boardType.GetMethod("EnablePostMatchScoreboard").Invoke(board, new object[] { destination.transform });
                Assert.That(panel.activeSelf, Is.False);
                Assert.That(panel.transform.parent, Is.EqualTo(destination.transform));
                command.Invoke(board, new[] { started });
                Assert.That(panel.activeSelf, Is.True);
                command.Invoke(board, new[] { canceled });
                Assert.That(panel.activeSelf, Is.False);
                boardType.GetMethod("SetPostMatchVisible").Invoke(board, new object[] { false });
                Assert.That(panel.transform.parent, Is.EqualTo(root.transform));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void VictoryTitleDoesNotStartBuildingTheReplayWorld()
        {
            GameObject stageObject = new GameObject("DeferredReplayStage");
            GameObject matchObject = new GameObject("DeferredReplayMatch");
            GameObject resourceObject = new GameObject("DeferredReplayResources");
            stageObject.SetActive(false);
            matchObject.SetActive(false);
            resourceObject.SetActive(false);
            IEnumerator sequence = null;
            Component stage = null;
            Type stageType = Type.GetType("MatchPostGameStage, Assembly-CSharp", true);
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Type resourceType = Type.GetType("ResourceMgr, Assembly-CSharp", true);
            FieldInfo resourceInstance = resourceType.BaseType.GetField("_instance",
                BindingFlags.Static | BindingFlags.NonPublic);
            object previousResources = resourceInstance.GetValue(null);
            try
            {
                resourceInstance.SetValue(null, resourceObject.AddComponent(resourceType));
                Type matchType = Type.GetType("MatchManager, Assembly-CSharp", true);
                Type clipType = Type.GetType("MatchReplayClip, Assembly-CSharp", true);
                Type bootstrapType = Type.GetType("MatchReplayBootstrap, Assembly-CSharp", true);
                Type instructionType = Type.GetType("MatchReplayInstruction, Assembly-CSharp", true);
                stage = stageObject.AddComponent(stageType);
                Component match = matchObject.AddComponent(matchType);
                object clip = Activator.CreateInstance(clipType);
                clipType.GetField("HighlightSlot").SetValue(clip, 0);
                clipType.GetField("HighlightOwnerSlot").SetValue(clip, 0);
                clipType.GetField("StartTime").SetValue(clip, 1d);
                clipType.GetField("EndTime").SetValue(clip, 2d);
                ((IList)clipType.GetField("Bootstraps").GetValue(clip))
                    .Add(Activator.CreateInstance(bootstrapType));
                IList instructions = (IList)clipType.GetField("Instructions").GetValue(clip);
                instructions.Add(Activator.CreateInstance(instructionType));
                instructions.Add(Activator.CreateInstance(instructionType));
                Assert.That(clipType.GetProperty("IsValid").GetValue(clip), Is.True);
                stageType.GetField("_match", flags).SetValue(stage, match);
                matchType.GetField("_bestReplayClip", flags).SetValue(match, clip);
                sequence = (IEnumerator)stageType.GetMethod("RunSequence", flags)
                    .Invoke(stage, new object[] { 0 });
                Assert.That(sequence.MoveNext(), Is.True);
                Assert.That(sequence.Current, Is.TypeOf<WaitForSecondsRealtime>());
                Assert.That(stageType.GetField("_slowMotionActive", flags).GetValue(stage), Is.True);
                Assert.That(stageType.GetField("_preparedClip", flags).GetValue(stage), Is.Null);
                Assert.That(stageType.GetField("_replayPreparation", flags).GetValue(stage), Is.Null);
            }
            finally
            {
                (sequence as IDisposable)?.Dispose();
                if (stage)
                {
                    stageType.GetMethod("EndSlowMotion", flags).Invoke(stage, null);
                    stageType.GetMethod("ReleaseReplayPreparation", flags).Invoke(stage, null);
                    (stageType.GetField("_visualResources", flags).GetValue(stage) as IDisposable)?.Dispose();
                }
                resourceInstance.SetValue(null, previousResources);
                Object.DestroyImmediate(stageObject);
                Object.DestroyImmediate(matchObject);
                Object.DestroyImmediate(resourceObject);
            }
        }

        [TestCase("PersonalBest", "亮眼表现：")]
        [TestCase("MatchBest", "全场最佳：")]
        public void ReplayKind_UpdatesBothThePoseAndPlaybackCaptions(string kind, string caption)
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(StagePath);
            try
            {
                Type uiType = Type.GetType("MatchPostGameUI, Assembly-CSharp", true);
                Type kindType = Type.GetType("MatchReplayKind, Assembly-CSharp", true);
                Component ui = contents.GetComponentInChildren(uiType, true);
                Assert.That(ui, Is.Not.Null);
                BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                Component poseCaption = (Component)uiType.GetField("_highlightCaption", flags)
                    .GetValue(ui);
                Component playbackCaption = (Component)uiType.GetField("_replayCaption", flags)
                    .GetValue(ui);
                Assert.That(poseCaption, Is.Not.Null);
                Assert.That(playbackCaption, Is.Not.Null);
                uiType.GetMethod("SetHighlightTitle", new[]
                {
                    typeof(string), typeof(bool), kindType
                }).Invoke(ui, new[] { "测试玩家", (object)true, Enum.Parse(kindType, kind) });
                Assert.That(poseCaption.GetType().GetProperty("text").GetValue(poseCaption),
                    Is.EqualTo(caption));
                Assert.That(playbackCaption.GetType().GetProperty("text").GetValue(playbackCaption),
                    Is.EqualTo(caption));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        [Test]
        public void SavedReplayVisibility_SuppressesModelsLoadedAfterPreparationAndRestoresThem()
        {
            GameObject stageObject = new GameObject("SavedReplayVisibilityStage");
            GameObject actorObject = new GameObject("SavedReplaySourceActor");
            stageObject.SetActive(false);
            actorObject.SetActive(false);
            try
            {
                Type stageType = Type.GetType("MatchPostGameStage, Assembly-CSharp", true);
                Type playerType = Type.GetType("PlayerInfo, Assembly-CSharp", true);
                Component stage = stageObject.AddComponent(stageType);
                Component player = actorObject.AddComponent(playerType);
                BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                stageType.GetField("_savedReplayActive", flags).SetValue(stage, true);
                stageType.GetField("_savedReplayLocalActor", flags).SetValue(stage, player);
                MethodInfo suppress = stageType.GetMethod("SuppressLiveParticipantVisuals", flags);
                MethodInfo restore = stageType.GetMethod("RestoreLiveParticipantVisuals", flags);
                Renderer original = actorObject.AddComponent<MeshRenderer>();
                suppress.Invoke(stage, null);
                Assert.That(original.forceRenderingOff, Is.True);
                GameObject lateModel = new GameObject("LateLoadedModel", typeof(MeshRenderer));
                lateModel.transform.SetParent(actorObject.transform);
                Renderer lateRenderer = lateModel.GetComponent<Renderer>();
                Assert.That(lateRenderer.forceRenderingOff, Is.False);
                suppress.Invoke(stage, null);
                Assert.That(lateRenderer.forceRenderingOff, Is.True);
                restore.Invoke(stage, null);
                Assert.That(original.forceRenderingOff, Is.False);
                Assert.That(lateRenderer.forceRenderingOff, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(stageObject);
                Object.DestroyImmediate(actorObject);
            }
        }

        [Test]
        public void ProjectileReplayStep_MovesTheSharedProjectileAndDrawsItsAuthoredTrail()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ReplayTracerPath);
            Assert.That(prefab, Is.Not.Null);
            GameObject instance = Object.Instantiate(prefab);
            instance.transform.position = Vector3.one * 19000f;
            Type contextType = Type.GetType("GameplaySimulationContext, Assembly-CSharp", true);
            object context = Activator.CreateInstance(contextType, instance.scene, true, 42u);
            Type simulationType = Type.GetType("GameplaySimulation, Assembly-CSharp", true);
            simulationType.GetMethod("Register").Invoke(null, new[] { context });
            ScriptableObject weapon = ScriptableObject.CreateInstance(Type.GetType("WeaponDefinitionSO, Assembly-CSharp", true));
            try
            {
                Type projectileType = Type.GetType("WeaponProjectileCtrl, Assembly-CSharp", true);
                Component projectile = instance.GetComponent(projectileType);
                Assert.That(projectile, Is.Not.Null);
                if (!instance.GetComponent<LineRenderer>())
                    projectileType.GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(projectile, null);
                object damage = weapon.GetType().GetProperty("Damage").GetValue(weapon);
                damage.GetType().GetField("_projectileSpeed", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(damage, 100f);
                damage.GetType().GetField("_maximumHitRange", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(damage, 20f);
                projectileType.GetMethod("Initialize").Invoke(projectile,
                    new object[] { weapon, null, null, null, (LayerMask)0, Vector3.forward });
                contextType.GetMethod("RegisterObject").Invoke(context, new object[] { "test.projectile", instance });
                contextType.GetMethod("SetClock", new[] { typeof(float), typeof(float), typeof(float), typeof(double), typeof(double) })
                    .Invoke(context, new object[] { 0.05f, 0.05f, 1f, 2d, 2d });
                Vector3 origin = instance.transform.position;
                projectileType.GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(projectile, null);
                Assert.That(instance.transform.position, Is.EqualTo(origin), "自然Update不能推进回放功能。");
                bool executed = (bool)contextType.GetMethod("ExecuteStep").Invoke(context,
                    new object[] { "test.projectile|" + projectileType.FullName, "Update" });
                Assert.That(executed, Is.True);
                Assert.That(instance.transform.position, Is.EqualTo(origin + Vector3.forward * 5f));
                LineRenderer tracer = instance.GetComponent<LineRenderer>();
                Assert.That(tracer, Is.Not.Null);
                Assert.That(tracer.enabled, Is.True);
                Assert.That(tracer.GetPosition(0), Is.Not.EqualTo(tracer.GetPosition(2)));
                Assert.That(projectileType.GetField("_isFlying", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(projectile), Is.True);
            }
            finally
            {
                simulationType.GetMethod("Unregister").Invoke(null, new[] { context });
                Object.DestroyImmediate(instance);
                Object.DestroyImmediate(weapon);
            }
        }

        [Test]
        public void ReplayKillFeed_ColorsRecordedSelfAndEnemyNames()
        {
            Type feedType = Type.GetType("KillFeedUI, Assembly-CSharp");
            Type messageType = Type.GetType("KillFeedMessage, Assembly-CSharp");
            Type relationType = Type.GetType("KillFeedNameRelation, Assembly-CSharp");
            Assert.That(feedType, Is.Not.Null);
            Assert.That(messageType, Is.Not.Null);
            Assert.That(relationType, Is.Not.Null);

            GameObject host = new GameObject("ReplayKillFeedTest");
            try
            {
                Component feed = host.AddComponent(feedType);
                object message = Activator.CreateInstance(messageType, new object[]
                {
                    "本地玩家", "敌人", "ak", false,
                    Enum.Parse(relationType, "Self"),
                    Enum.Parse(relationType, "Hostile")
                });
                MethodInfo build = feedType.GetMethod("BuildContent",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(build, Is.Not.Null);
                string content = (string)build.Invoke(feed, new[] { message });
                Assert.That(content, Does.Contain("[</color>"));
                Assert.That(content, Does.Contain("本地玩家</color>"));
                Assert.That(content, Does.Contain("敌人</color>"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void PostMatchGameplaySuspension_StopsInFlightProjectiles()
        {
            Type managerType = Type.GetType("MatchManager, Assembly-CSharp");
            Type projectileType = Type.GetType("WeaponProjectileCtrl, Assembly-CSharp");
            Type stateType = Type.GetType("MatchState, Assembly-CSharp");
            Assert.That(managerType, Is.Not.Null);
            Assert.That(projectileType, Is.Not.Null);
            Assert.That(stateType, Is.Not.Null);

            GameObject managerObject = new GameObject("PostMatchSuspensionTest_Manager");
            GameObject projectileObject = new GameObject("PostMatchSuspensionTest_Projectile");
            try
            {
                Component manager = managerObject.AddComponent(managerType);
                projectileObject.AddComponent(projectileType);
                managerType.GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(manager, Enum.Parse(stateType, "MatchOver"));
                managerType.GetMethod("SuspendLiveGameplayForPostMatch")
                    .Invoke(manager, null);
                Assert.That(projectileObject.activeSelf, Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(projectileObject);
                UnityEngine.Object.DestroyImmediate(managerObject);
            }
        }

        [Test]
        public void FinalScoreboard_HidesDeathPresentationWithoutRemovingTheDeathCount()
        {
            Type rowType = Type.GetType("ScoreboardPlayerRowUI, Assembly-CSharp", true);
            GameObject root = new GameObject("FinalScoreboardTest");
            try
            {
                Component row = root.AddComponent(rowType);
                Image icon = new GameObject("DeathIcon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                Image overlay = new GameObject("DeathOverlay", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                Type textType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(assembly => assembly.GetType("TMPro.TextMeshProUGUI"))
                    .First(type => type != null);
                Component deaths = new GameObject("DeathCount", typeof(RectTransform)).AddComponent(textType);
                icon.transform.SetParent(root.transform);
                overlay.transform.SetParent(root.transform);
                deaths.transform.SetParent(root.transform);
                BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                rowType.GetField("_deadIcon", flags).SetValue(row, icon);
                rowType.GetField("_deadOverlay", flags).SetValue(row, overlay);
                rowType.GetField("_deathsText", flags).SetValue(row, deaths);
                object[] values = { 1, "测试玩家", 8, 4, 2, 1000, true, false, false, false, true };
                rowType.GetMethod("Bind").Invoke(row, values);
                Assert.That(icon.gameObject.activeSelf && overlay.gameObject.activeSelf, Is.True);
                values[10] = false;
                rowType.GetMethod("Bind").Invoke(row, values);
                Assert.That(icon.gameObject.activeSelf || overlay.gameObject.activeSelf, Is.False);
                Assert.That(textType.GetProperty("text").GetValue(deaths), Is.EqualTo("4"));
                Assert.That(deaths.gameObject.activeSelf, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void StagePrefab_KeepsAuthoredHierarchyAndRequiredReferences()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StagePath);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.transform.Find("胜利队伍展示/五人90度弧形站位"), Is.Not.Null);
            Assert.That(prefab.transform.Find("全场最佳登场/最佳角色固定站位"), Is.Not.Null);
            Assert.That(prefab.transform.Find("历史第一人称回放"), Is.Not.Null);
            Assert.That(prefab.transform.Find("历史第一人称回放/回放镜头"), Is.Not.Null);
            Assert.That(prefab.transform.Find("历史第一人称回放/回放替身世界"), Is.Null);
            Assert.That(prefab.transform.Find("赛后UI/全场最佳标题"), Is.Not.Null);
            Assert.That(
                prefab.transform.Find("赛后UI/回放顶部遮罩/下边缘分界线"),
                Is.Not.Null);
            Assert.That(
                prefab.transform.Find("赛后UI/最终结算/结算按钮层/确认返回大厅"),
                Is.Not.Null);
            Assert.That(prefab.transform.Find("快速黑屏层/快速黑屏"), Is.Not.Null);
            Assert.That(prefab.transform.Find("重生白闪层/重生白闪"), Is.Not.Null);
            Assert.That(prefab.GetComponentsInChildren<Camera>(true).Length, Is.EqualTo(4));
            Assert.That(prefab.GetComponentsInChildren<Collider>(true), Is.Empty);

            Component stage = prefab.GetComponents<Component>()
                .FirstOrDefault(component => component &&
                    component.GetType().Name == "MatchPostGameStage");
            Assert.That(stage, Is.Not.Null);
            SerializedObject serialized = new SerializedObject(stage);
            Assert.That(serialized.FindProperty("_victorySlots").arraySize, Is.EqualTo(5));
            Assert.That(serialized.FindProperty("_victoryDirector").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("_highlightIntroDirector").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("_replayRoot").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("_resultCamera").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("_poseCatalog").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("_ui").objectReferenceValue, Is.Not.Null);
        }

        [Test]
        public void StagePrefab_UsesRealCanvasControlsAndEditableTimelines()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StagePath);
            Assert.That(prefab.GetComponentInChildren<Canvas>(true), Is.Not.Null);
            Assert.That(prefab.GetComponentsInChildren<Button>(true).Length, Is.GreaterThanOrEqualTo(1));
            Assert.That(prefab.GetComponentsInChildren<Slider>(true).Length, Is.GreaterThanOrEqualTo(1));

            Object victory = AssetDatabase.LoadMainAssetAtPath(
                "Assets/Timelines/PostGame/VictoryTeamPresentation.playable");
            Object highlight = AssetDatabase.LoadMainAssetAtPath(
                "Assets/Timelines/PostGame/HighlightHeroIntro.playable");
            Assert.That(victory, Is.Not.Null);
            Assert.That(highlight, Is.Not.Null);
            Assert.That(victory.GetType().Name, Is.EqualTo("TimelineAsset"));
            Assert.That(highlight.GetType().Name, Is.EqualTo("TimelineAsset"));

            int rifleIdleClips = 0;
            System.Collections.IEnumerable tracks =
                (System.Collections.IEnumerable)victory.GetType()
                    .GetMethod("GetOutputTracks")
                    .Invoke(victory, null);
            foreach (object track in tracks)
            {
                if (track.GetType().Name != "AnimationTrack") continue;
                System.Collections.IEnumerable clips =
                    (System.Collections.IEnumerable)track.GetType()
                        .GetMethod("GetClips")
                        .Invoke(track, null);
                foreach (object clip in clips)
                {
                    string displayName = (string)clip.GetType()
                        .GetProperty("displayName")
                        .GetValue(clip);
                    if (displayName == "Rifle_Idle_GunDown") rifleIdleClips++;
                }
            }
            Assert.That(rifleIdleClips, Is.EqualTo(5));
        }

        [Test]
        public void VictorySlots_AreSeparatedAndFaceThePresentationCamera()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StagePath);
            Transform cameraAnchor = prefab.transform.Find("胜利队伍展示/胜利镜头轨道");
            Transform arc = prefab.transform.Find("胜利队伍展示/五人90度弧形站位");
            Assert.That(cameraAnchor, Is.Not.Null);
            Assert.That(arc.childCount, Is.EqualTo(5));

            float minimumSeparation = float.MaxValue;
            for (int i = 0; i < arc.childCount; i++)
            {
                Transform slot = arc.GetChild(i);
                Vector3 toCamera = cameraAnchor.localPosition - slot.localPosition;
                toCamera.y = 0f;
                Assert.That(
                    Vector3.Dot(slot.forward, toCamera.normalized),
                    Is.GreaterThan(0.95f));
                for (int j = i + 1; j < arc.childCount; j++)
                {
                    minimumSeparation = Mathf.Min(
                        minimumSeparation,
                        Vector3.Distance(slot.localPosition, arc.GetChild(j).localPosition));
                }
            }
            Assert.That(minimumSeparation, Is.GreaterThan(1f));
        }

        [Test]
        public void PlayerHud_HasAuthoredPostMatchVisibilityGate()
        {
            GameObject hud = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/UI/PlayerHUD/PlayerHUD.prefab");
            Component gate = hud.GetComponents<Component>()
                .FirstOrDefault(component => component &&
                    component.GetType().Name == "MatchHudPresentationGate");
            Assert.That(gate, Is.Not.Null);
            SerializedObject serialized = new SerializedObject(gate);
            Assert.That(serialized.FindProperty("_gameplayRoots").arraySize, Is.EqualTo(5));
            Assert.That(serialized.FindProperty("_scoreboardRoot").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("_combatHud").objectReferenceValue, Is.Not.Null);
        }
    }
}
