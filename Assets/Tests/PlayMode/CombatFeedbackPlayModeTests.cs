using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class CombatFeedbackPlayModeTests
    {
        [UnityTest]
        public IEnumerator TransientWordNoteFloatsThenMovesRightAndFadesWithoutJoiningTheQueue()
        {
            yield return LoadExampleScene();
            Type type = GetRuntimeType("WordNoteUI");
            object ui = type.GetProperty("Instance").GetValue(null);
            Assert.That(ui, Is.Not.Null);
            Type notes = GetRuntimeType("WordNote");
            notes.GetMethod("Show", new[] { typeof(string), typeof(float) })
                .Invoke(null, new object[] { "队列提示保留", 10f });
            int count = (int)type.GetProperty("QueueCount").GetValue(ui);
            float previousScale = Time.timeScale;
            bool entered = false;
            bool drifted = false;
            bool exitedRight = false;
            float rightExitAfter = -1f;
            float rightExitHeight = -1f;
            try
            {
                Time.timeScale = 0f;
                float riseStartedAt = Time.realtimeSinceStartup;
                type.GetMethod("ShowTransient").Invoke(ui, new object[] { "回放加载失败，已返回大厅。", 3f });
                FieldInfo field = type.GetField("_transientText", BindingFlags.Instance | BindingFlags.NonPublic);
                Component transient = field.GetValue(ui) as Component;
                Assert.That(transient, Is.Not.Null);
                RectTransform rect = (RectTransform)transient.transform;
                Assert.That(rect.anchorMin.y, Is.EqualTo(0.2f).Within(0.001f));
                Assert.That(rect.anchorMax.y, Is.EqualTo(0.2f).Within(0.001f));
                float expectedRise = ((RectTransform)rect.parent).rect.height * 0.2f;
                Assert.That((rect.anchorMin.x + rect.anchorMax.x) * 0.5f, Is.EqualTo(0.5f));
                Assert.That(transient.GetType().GetProperty("alignment").GetValue(transient).ToString(), Is.EqualTo("Center"));
                float defaultFontSize = (float)type.GetField("_defaultFontSize", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ui);
                Assert.That((float)transient.GetType().GetProperty("fontSize").GetValue(transient), Is.EqualTo(defaultFontSize * 0.5f));
                PropertyInfo alphaProperty = transient.GetType().GetProperty("alpha");
                float deadline = Time.realtimeSinceStartup + 5f;
                while (transient && Time.realtimeSinceStartup < deadline)
                {
                    float alpha = (float)alphaProperty.GetValue(transient);
                    Vector2 position = rect.anchoredPosition;
                    Assert.That(position.y, Is.InRange(0f, expectedRise + 0.01f));
                    entered |= alpha > 0.95f && position.y >= 35f;
                    drifted |= position.y > 40f && Mathf.Abs(position.x) < 0.01f;
                    if (rightExitAfter < 0f && position.x > 1f)
                    {
                        rightExitAfter = Time.realtimeSinceStartup - riseStartedAt;
                        rightExitHeight = position.y;
                    }
                    exitedRight |= position.x > 1f && alpha > 0f && alpha < 0.95f;
                    Assert.That(type.GetProperty("QueueCount").GetValue(ui), Is.EqualTo(count));
                    yield return null;
                }
                Assert.That(entered, Is.True);
                Assert.That(drifted, Is.True);
                Assert.That(exitedRight, Is.True);
                Assert.That(rightExitAfter, Is.InRange(0.5f, 1.5f));
                Assert.That(rightExitHeight, Is.InRange(expectedRise * 0.97f, expectedRise));
                Assert.That(field.GetValue(ui), Is.Null);
            }
            finally
            {
                Time.timeScale = previousScale;
                notes.GetMethod("Clear", System.Type.EmptyTypes).Invoke(null, null);
            }
        }

        [UnityTest]
        public IEnumerator ReplaySnapshotDuringDeathPreservesRespawnLookAndViewInput()
        {
            yield return LoadExampleScene();

            Type inputType = GetRuntimeType("PlayerInputCtrl");
            Type lifeType = GetRuntimeType("PlayerLifeCtrl");
            Type cameraType = GetRuntimeType("FirstPersonCameraCtrl");
            Type routerType = GetRuntimeType("PlayerOperationRouter");
            Component input = UnityEngine.Object.FindFirstObjectByType(inputType) as Component;
            Assert.That(input, Is.Not.Null);
            Component life = input.GetComponent(lifeType);
            Component camera = input.GetComponentInChildren(cameraType, true);
            Assert.That(life, Is.Not.Null);
            Assert.That(camera, Is.Not.Null);
            MethodInfo getRouter = routerType.GetMethod("GetOrAdd");
            object router = getRouter.Invoke(null, new object[] { input.gameObject });
            MethodInfo submit = routerType.GetMethod("SubmitInput");
            MethodInfo respawn = lifeType.GetMethod("TryRespawn");
            PropertyInfo isDead = lifeType.GetProperty("IsDead");
            bool previousAutoRespawn = (bool)lifeType.GetProperty("AutoRespawnEnabled").GetValue(life);
            lifeType.GetMethod("SetAutoRespawn").Invoke(life, new object[] { false });
            cameraType.GetMethod("SetThirdPerson").Invoke(camera, new object[] { false });

            try
            {
                Type healthType = GetRuntimeType("CharacterHealth");
                Type infoType = GetRuntimeType("PlayerInfo");
                GetRuntimeType("CombatDamage").GetMethod("Kill", new[] { healthType, infoType })
                    .Invoke(null, new object[] { input.GetComponent(healthType), null });
                Assert.That((bool)isDead.GetValue(life), Is.True);
                Assert.That(camera.transform.IsChildOf(input.transform), Is.False,
                    "死亡镜头应暂时脱离角色层级，以覆盖回放快照刷新引用的时机。");

                router = getRouter.Invoke(null, new object[] { input.gameObject });
                routerType.GetMethod("CaptureInitialInputs").Invoke(router, null);
                Assert.That((bool)respawn.Invoke(life, null), Is.True);
                Assert.That(((Behaviour)camera).isActiveAndEnabled, Is.True);

                Type commandType = GetRuntimeType("PlayerInputCommand");
                Type actionType = GetRuntimeType("GJInputAction");
                Type phaseType = GetRuntimeType("PlayerInputPhase");
                Quaternion beforeLook = input.transform.rotation;
                submit.Invoke(router, new[]
                {
                    Activator.CreateInstance(commandType, Enum.Parse(actionType, "Look"),
                        Enum.Parse(phaseType, "Performed"), new Vector2(48f, -16f))
                });
                cameraType.GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(camera, null);
                Assert.That(Quaternion.Angle(beforeLook, input.transform.rotation), Is.GreaterThan(0.1f),
                    "复活后不应等待下一次回放快照才能恢复鼠标转向。");

                submit.Invoke(router, new[]
                {
                    Activator.CreateInstance(commandType, Enum.Parse(actionType, "ToggleView"),
                        Enum.Parse(phaseType, "Started"), Vector2.zero)
                });
                Assert.That((bool)cameraType.GetProperty("IsThirdPerson").GetValue(camera), Is.True,
                    "复活后的第一条人称切换命令必须生效。");
            }
            finally
            {
                if ((bool)isDead.GetValue(life)) respawn.Invoke(life, null);
                lifeType.GetMethod("SetAutoRespawn").Invoke(life, new object[] { previousAutoRespawn });
                cameraType.GetMethod("SetThirdPerson").Invoke(camera, new object[] { false });
            }
        }

        [UnityTest]
        public IEnumerator DeadCheckpointDerivesRagdollAfterRestoringAnimationAndCanRespawn()
        {
            yield return LoadExampleScene();
            Component input = UnityEngine.Object.FindFirstObjectByType(
                GetRuntimeType("PlayerInputCtrl")) as Component;
            Assert.That(input, Is.Not.Null);
            Type lifeType = GetRuntimeType("PlayerLifeCtrl");
            Component life = input.GetComponent(lifeType);
            Component health = input.GetComponent(GetRuntimeType("CharacterHealth"));
            Component animation = input.GetComponent(GetRuntimeType("PlayerAnimationCtrl"));
            Component ragdoll = input.GetComponent(GetRuntimeType("PlayerRagdollCtrl"));
            Assert.That(life, Is.Not.Null);
            Assert.That(health, Is.Not.Null);
            Assert.That(animation, Is.Not.Null);
            Assert.That(ragdoll, Is.Not.Null);
            BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            Animator body = (Animator)ragdoll.GetType().GetField("_bodyAnimator", fields).GetValue(ragdoll);
            Assert.That(body, Is.Not.Null);
            bool previousAutoRespawn = (bool)lifeType.GetProperty("AutoRespawnEnabled").GetValue(life);
            lifeType.GetMethod("SetAutoRespawn").Invoke(life, new object[] { false });
            try
            {
                object state = animation.GetType().GetMethod("CaptureSimulationState").Invoke(animation, null);
                health.GetType().GetMethod("InitializeSimulationState")
                    .Invoke(health, new object[] { 100f, 0f, false });
                animation.GetType().GetMethod("RestoreSimulationState").Invoke(animation, new[] { state });
                lifeType.GetMethod("RestoreSimulationState").Invoke(life, null);
                Assert.That((bool)lifeType.GetProperty("IsDead").GetValue(life), Is.True);
                Assert.That((bool)ragdoll.GetType().GetField("_isActive", fields).GetValue(ragdoll), Is.True);
                Assert.That(body.enabled, Is.False);
                Rigidbody[] bones = body.GetComponentsInChildren<Rigidbody>(true);
                Assert.That(bones.Length, Is.GreaterThan(0));
                foreach (Rigidbody bone in bones) Assert.That(bone.isKinematic, Is.False);
                Assert.That((bool)lifeType.GetMethod("TryRespawn").Invoke(life, null), Is.True);
                Assert.That(body.enabled, Is.True);
                Assert.That((bool)ragdoll.GetType().GetField("_isActive", fields).GetValue(ragdoll), Is.False);
            }
            finally
            {
                if ((bool)lifeType.GetProperty("IsDead").GetValue(life))
                    lifeType.GetMethod("TryRespawn").Invoke(life, null);
                lifeType.GetMethod("SetAutoRespawn").Invoke(life, new object[] { previousAutoRespawn });
            }
        }

        [UnityTest]
        public IEnumerator SuspendingDeathPresentation_ReleasesKillerOutlineAndPendingLoad()
        {
            yield return LoadExampleScene();
            Type inputType = GetRuntimeType("PlayerInputCtrl");
            Type lifeType = GetRuntimeType("PlayerLifeCtrl");
            Type infoType = GetRuntimeType("PlayerInfo");
            Type healthType = GetRuntimeType("CharacterHealth");
            Component input = UnityEngine.Object.FindFirstObjectByType(inputType) as Component;
            Assert.That(input, Is.Not.Null);
            Behaviour life = input.GetComponent(lifeType) as Behaviour;
            Assert.That(life, Is.Not.Null);
            GameObject attacker = new GameObject("击杀者描边生命周期测试");
            try
            {
                Component instigator = attacker.AddComponent(infoType);
                FieldInfo outlineField = lifeType.GetField("_killerOutline",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo targetField = lifeType.GetField("_killerLookTarget",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(outlineField, Is.Not.Null);
                Assert.That(targetField, Is.Not.Null);
                lifeType.GetField("_autoRespawn", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(life, false);
                GetRuntimeType("CombatDamage").GetMethod("Kill", new[] { healthType, infoType })
                    .Invoke(null, new object[] { input.GetComponent(healthType), instigator });
                Component outline = outlineField.GetValue(life) as Component;
                Assert.That(outline, Is.Not.Null);
                Assert.That(targetField.GetValue(life), Is.SameAs(attacker.transform));
                life.enabled = false;
                Assert.That(outlineField.GetValue(life), Is.Null);
                Assert.That(targetField.GetValue(life), Is.Null);
                Assert.That(outline.GetType().GetField("_commandBuffer",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(outline), Is.Null);
                yield return null;
                yield return null;
                Assert.That(attacker.GetComponent(GetRuntimeType("DeathKillerOutline")), Is.Null);
                life.enabled = true;
                Assert.That((bool)lifeType.GetMethod("TryRespawn").Invoke(life, null), Is.True);
                Assert.That(outlineField.GetValue(life), Is.Null);
            }
            finally
            {
                UnityEngine.Object.Destroy(attacker);
            }
        }

        [UnityTest]
        public IEnumerator FeedbackComponentsRegisterAgainAfterReenable()
        {
            yield return LoadExampleScene();
            string[] names = { "WordNoteUI", "KillFeedUI", "CombatScoreFeedbackUI", "CombatVoiceSubtitleUI" };
            foreach (string name in names)
            {
                Type type = GetRuntimeType(name);
                Behaviour component = UnityEngine.Object.FindFirstObjectByType(type) as Behaviour;
                Assert.That(component, Is.Not.Null, name);
                FieldInfo instance = type.GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static);
                Assert.That(instance.GetValue(null), Is.SameAs(component));
                component.enabled = false;
                Assert.That(instance.GetValue(null), Is.Null, name);
                component.enabled = true;
                Assert.That(instance.GetValue(null), Is.SameAs(component), name);
            }
        }

        [UnityTest]
        public IEnumerator DeadLocalPlayer_StillOpensAndClosesScoreboardFromInput()
        {
            yield return LoadExampleScene();

            Type inputType = GetRuntimeType("PlayerInputCtrl");
            Type healthType = GetRuntimeType("CharacterHealth");
            Type infoType = GetRuntimeType("PlayerInfo");
            Type scoreboardType = GetRuntimeType("ScoreboardUI");
            Component scoreboard = UnityEngine.Object.FindFirstObjectByType(
                scoreboardType) as Component;
            Assert.That(scoreboard, Is.Not.Null);

            Component input = null;
            UnityEngine.Object[] candidates = UnityEngine.Object.FindObjectsByType(
                inputType, FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < candidates.Length; i++)
            {
                Component candidate = candidates[i] as Component;
                if (candidate && candidate.GetComponent(healthType) &&
                    ((Behaviour)candidate).enabled)
                {
                    input = candidate;
                    break;
                }
            }
            Assert.That(input, Is.Not.Null, "验收场景缺少本地玩家输入");

            Component life = input.GetComponent(GetRuntimeType("PlayerLifeCtrl"));
            Assert.That(life, Is.Not.Null);
            life.GetType().GetField("_autoRespawn",
                BindingFlags.Instance | BindingFlags.NonPublic).SetValue(life, false);
            Type damageType = GetRuntimeType("CombatDamage");
            damageType.GetMethod("Kill", new[] { healthType, infoType })
                .Invoke(null, new object[] { input.GetComponent(healthType), null });
            Component authorityApplier = input.GetComponent(
                GetRuntimeType("PlayerControlAuthorityApplier"));
            Assert.That(authorityApplier, Is.Not.Null);
            authorityApplier.GetType().GetMethod("ApplyAuthority")
                .Invoke(authorityApplier, null);
            yield return null;

            Assert.That(((Behaviour)input).enabled, Is.True,
                "死亡后的本地输入必须继续接收战绩命令");
            Type commandType = GetRuntimeType("PlayerInputCommand");
            Type actionType = GetRuntimeType("GJInputAction");
            Type phaseType = GetRuntimeType("PlayerInputPhase");
            FieldInfo issued = inputType.GetField("CommandIssued",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(issued, Is.Not.Null);
            Delegate listeners = issued.GetValue(input) as Delegate;
            Assert.That(listeners, Is.Not.Null);
            object scoreboardAction = Enum.Parse(actionType, "Scoreboard");
            object started = Activator.CreateInstance(commandType, scoreboardAction,
                Enum.Parse(phaseType, "Started"), Vector2.zero);
            object canceled = Activator.CreateInstance(commandType, scoreboardAction,
                Enum.Parse(phaseType, "Canceled"), Vector2.zero);
            PropertyInfo visible = scoreboardType.GetProperty("IsVisible");
            listeners.DynamicInvoke(started);
            Assert.That((bool)visible.GetValue(scoreboard), Is.True);
            listeners.DynamicInvoke(canceled);
            Assert.That((bool)visible.GetValue(scoreboard), Is.False);
        }

        [UnityTest]
        public IEnumerator LobbyCombatEnvironmentOwnsOnlyOneFeedbackCanvas()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("Lobby", LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null);
            yield return load;
            yield return null;
            yield return DestroyWordNoteUI();

            Type interactionType = GetRuntimeType("LobbyCombatModeInteraction");
            Component entrance = UnityEngine.Object.FindFirstObjectByType(interactionType) as Component;
            Assert.That(entrance, Is.Not.Null);
            FieldInfo prefabField = interactionType.GetField(
                "_combatEnvironmentPrefab", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(prefabField, Is.Not.Null);
            GameObject environmentPrefab = prefabField.GetValue(entrance) as GameObject;
            Assert.That(environmentPrefab, Is.Not.Null);

            GameObject environment = UnityEngine.Object.Instantiate(environmentPrefab);
            yield return null;
            Assert.That(UnityEngine.Object.FindObjectsByType(
                GetRuntimeType("WordNoteUI"), FindObjectsInactive.Include,
                FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType(
                GetRuntimeType("KillFeedUI"), FindObjectsInactive.Include,
                FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType(
                GetRuntimeType("CombatScoreFeedbackUI"), FindObjectsInactive.Include,
                FindObjectsSortMode.None).Length, Is.EqualTo(1));

            Component feedback = environment.GetComponentInChildren(
                GetRuntimeType("CombatFeedbackCtrl"), true);
            Assert.That(feedback, Is.Not.Null);
            FieldInfo crosshairField = feedback.GetType().GetField(
                "_crosshairFeedbackUI", BindingFlags.Instance | BindingFlags.NonPublic);
            Component crosshair = crosshairField.GetValue(feedback) as Component;
            Assert.That(crosshair, Is.Not.Null);
            Assert.That(crosshair.transform.IsChildOf(environment.transform), Is.True);

            FieldInfo localPlayerField = feedback.GetType().GetField(
                "_localPlayer", BindingFlags.Instance | BindingFlags.NonPublic);
            Component localPlayer = localPlayerField.GetValue(feedback) as Component;
            Assert.That(localPlayer, Is.Not.Null, "战斗反馈必须绑定本地玩家身份。");

            GameObject target = new GameObject("靶场反馈测试目标");
            Component health = target.AddComponent(GetRuntimeType("CharacterHealth"));
            Type requestType = GetRuntimeType("DamageRequest");
            object request = Activator.CreateInstance(requestType, health, 10f);
            requestType.GetProperty("Instigator").SetValue(request, localPlayer);
            requestType.GetProperty("BaseHitScore").SetValue(request, 10f);
            requestType.GetProperty("WeaponScoreFactor").SetValue(request, 1f);
            requestType.GetProperty("DistanceScoreFactor").SetValue(request, 1f);
            requestType.GetProperty("BodyScoreFactor").SetValue(request, 1f);
            Type combatDamageType = GetRuntimeType("CombatDamage");
            combatDamageType.GetMethod("Apply", new[] { requestType }).Invoke(null, new[] { request });
            yield return null;

            Component scoreFeedback = environment.GetComponentInChildren(
                GetRuntimeType("CombatScoreFeedbackUI"), true);
            int score = (int)scoreFeedback.GetType().GetProperty("CurrentCycleScore")
                .GetValue(scoreFeedback);
            Assert.That(score, Is.GreaterThan(0), "本地命中应触发中央分数。");
            FieldInfo nextAllowedTime = crosshair.GetType().GetField(
                "_nextAllowedTime", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That((float)nextAllowedTime.GetValue(crosshair),
                Is.GreaterThan(0f), "本地命中应触发准心反馈。");

            UnityEngine.Object.Destroy(target);
            UnityEngine.Object.Destroy(environment);
            yield return null;
        }

        [UnityTest]
        public IEnumerator KillFeedKeepsNewestMessageAtTop()
        {
            yield return LoadExampleScene();

            Type killFeedType = GetRuntimeType("KillFeedUI");
            UnityEngine.Object[] killFeeds = UnityEngine.Object.FindObjectsByType(
                killFeedType,
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            Assert.That(killFeeds.Length, Is.EqualTo(1));

            Type messageType = GetRuntimeType("KillFeedMessage");
            MethodInfo showKill = killFeedType.GetMethod("ShowKill", BindingFlags.Instance | BindingFlags.Public);
            object firstMessage = Activator.CreateInstance(
                messageType,
                "玩家甲",
                "目标甲",
                "weapon.ak.silhouette",
                false);
            object secondMessage = Activator.CreateInstance(
                messageType,
                "玩家乙",
                "目标乙",
                "weapon.svd.silhouette",
                true);

            showKill.Invoke(killFeeds[0], new[] { firstMessage });
            showKill.Invoke(killFeeds[0], new[] { secondMessage });

            GameObject topRight = GameObject.Find("TopRightRegion");
            Assert.That(topRight, Is.Not.Null);
            Transform content = topRight.transform.Find("Content");
            Assert.That(content, Is.Not.Null);
            Assert.That(content.childCount, Is.EqualTo(2));

            Type textType = Type.GetType("TMPro.TextMeshProUGUI, Unity.TextMeshPro");
            Component newestText = content.GetChild(0).GetComponentInChildren(textType, true);
            string newestContent = (string)textType.GetProperty("text").GetValue(newestText);
            Assert.That(newestContent, Does.Contain("目标乙"));

            object noWeaponMessage = Activator.CreateInstance(
                messageType, string.Empty, "自杀玩家", string.Empty, false);
            showKill.Invoke(killFeeds[0], new[] { noWeaponMessage });
            Component selfKillText = content.GetChild(0).GetComponentInChildren(textType, true);
            string selfKillContent = (string)textType.GetProperty("text").GetValue(selfKillText);
            Assert.That(selfKillContent, Does.Contain("skull_white"));
            Assert.That(selfKillContent, Does.Contain("自杀玩家"));
            Assert.That(selfKillContent, Does.Not.Contain("weapon."));

            Type reasonType = GetRuntimeType("DamageKillReason");
            int combinedReasonValue = Convert.ToInt32(Enum.Parse(reasonType, "Airborne")) |
                Convert.ToInt32(Enum.Parse(reasonType, "Sliding")) |
                Convert.ToInt32(Enum.Parse(reasonType, "HipFirePrecision")) |
                Convert.ToInt32(Enum.Parse(reasonType, "Headshot"));
            object combinedReasons = Enum.ToObject(reasonType, combinedReasonValue);
            Type relationType = GetRuntimeType("KillFeedNameRelation");
            object neutralRelation = Enum.Parse(relationType, "Neutral");
            object combinedMessage = Activator.CreateInstance(messageType,
                "玩家丙", "目标丙", "weapon.ak.silhouette", combinedReasons,
                neutralRelation, neutralRelation);
            showKill.Invoke(killFeeds[0], new[] { combinedMessage });
            Component combinedText = content.GetChild(0).GetComponentInChildren(textType, true);
            string combinedContent = (string)textType.GetProperty("text").GetValue(combinedText);
            string[] orderedTokens =
            {
                "weapon.ak.silhouette", "kill_airborne", "kill_slide", "kill_noscope", "skull_red"
            };
            int previousTokenPosition = -1;
            for (int i = 0; i < orderedTokens.Length; i++)
            {
                int tokenPosition = combinedContent.IndexOf(orderedTokens[i], StringComparison.Ordinal);
                Assert.That(tokenPosition, Is.GreaterThan(previousTokenPosition), orderedTokens[i]);
                previousTokenPosition = tokenPosition;
            }

            object combinedNoWeaponMessage = Activator.CreateInstance(messageType,
                "玩家丁", "目标丁", string.Empty, combinedReasons,
                neutralRelation, neutralRelation);
            showKill.Invoke(killFeeds[0], new[] { combinedNoWeaponMessage });
            Component combinedNoWeaponText = content.GetChild(0).GetComponentInChildren(textType, true);
            string combinedNoWeaponContent =
                (string)textType.GetProperty("text").GetValue(combinedNoWeaponText);
            string[] noWeaponTokens =
            {
                "skull_white", "kill_airborne", "kill_slide", "kill_noscope", "skull_red"
            };
            previousTokenPosition = -1;
            for (int i = 0; i < noWeaponTokens.Length; i++)
            {
                int tokenPosition = combinedNoWeaponContent.IndexOf(
                    noWeaponTokens[i], StringComparison.Ordinal);
                Assert.That(tokenPosition, Is.GreaterThan(previousTokenPosition), noWeaponTokens[i]);
                previousTokenPosition = tokenPosition;
            }

            ClearWordNoteRegion("TopRight");
            yield return DestroyWordNoteUI();
        }

        [UnityTest]
        public IEnumerator ScoreFeedbackAccumulatesAndResetsAfterFade()
        {
            yield return LoadExampleScene();

            Type feedbackType = GetRuntimeType("CombatScoreFeedbackUI");
            UnityEngine.Object[] feedbacks = UnityEngine.Object.FindObjectsByType(
                feedbackType,
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            Assert.That(feedbacks.Length, Is.EqualTo(1));

            Type dataType = GetRuntimeType("CombatScoreFeedbackData");
            MethodInfo show = feedbackType.GetMethod("Show", BindingFlags.Instance | BindingFlags.Public);
            PropertyInfo currentScore = feedbackType.GetProperty("CurrentCycleScore", BindingFlags.Instance | BindingFlags.Public);

            object firstScore = Activator.CreateInstance(dataType, 30, false, string.Empty, false);
            object secondScore = Activator.CreateInstance(dataType, 20, true, "目标", true);
            show.Invoke(feedbacks[0], new[] { firstScore });
            Assert.That((int)currentScore.GetValue(feedbacks[0]), Is.EqualTo(30));

            show.Invoke(feedbacks[0], new[] { secondScore });
            Assert.That((int)currentScore.GetValue(feedbacks[0]), Is.EqualTo(50));

            yield return new WaitForSecondsRealtime(2.5f);
            Assert.That((int)currentScore.GetValue(feedbacks[0]), Is.Zero);
            yield return DestroyWordNoteUI();
        }

        [UnityTest]
        public IEnumerator KillScoreShowsSourceAndVictimWithoutRichTextInjection()
        {
            yield return LoadExampleScene();

            Type feedbackType = GetRuntimeType("CombatScoreFeedbackUI");
            UnityEngine.Object[] feedbacks = UnityEngine.Object.FindObjectsByType(
                feedbackType,
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            Assert.That(feedbacks.Length, Is.EqualTo(1));

            Type dataType = GetRuntimeType("CombatScoreFeedbackData");
            MethodInfo show = feedbackType.GetMethod("Show", BindingFlags.Instance | BindingFlags.Public);
            FieldInfo detailField = feedbackType.GetField(
                "_killDetailText",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo visualRootField = feedbackType.GetField(
                "_visualRoot",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(detailField, Is.Not.Null);
            Assert.That(visualRootField, Is.Not.Null);

            object score = Activator.CreateInstance(dataType, 100, true, "目标<甲>", false, "AK<47>");
            show.Invoke(feedbacks[0], new[] { score });
            Component detail = detailField.GetValue(feedbacks[0]) as Component;
            RectTransform visualRoot = visualRootField.GetValue(feedbacks[0]) as RectTransform;
            Assert.That(detail.transform.IsChildOf(visualRoot), Is.False,
                "击杀提示不能被累计分数的透明度和缩放动画控制。");
            string content = (string)detail.GetType().GetProperty("text").GetValue(detail);
            Assert.That(content, Does.Contain("你使用AK＜47＞击杀了目标＜甲＞"));

            object noSource = Activator.CreateInstance(dataType, 100, true, "目标乙", false, string.Empty);
            show.Invoke(feedbacks[0], new[] { noSource });
            object hitScore = Activator.CreateInstance(dataType, 20, false, string.Empty, false);
            show.Invoke(feedbacks[0], new[] { hitScore });
            content = (string)detail.GetType().GetProperty("text").GetValue(detail);
            Assert.That(content, Does.Contain("你使用AK＜47＞击杀了目标＜甲＞"));

            yield return new WaitForSecondsRealtime(1.65f);
            content = (string)detail.GetType().GetProperty("text").GetValue(detail);
            Assert.That(content, Does.Contain("你击杀了目标乙"));

            yield return new WaitForSecondsRealtime(0.5f);
            content = (string)detail.GetType().GetProperty("text").GetValue(detail);
            Assert.That(content, Does.Contain("你击杀了目标乙"));
            float alpha = (float)detail.GetType().GetProperty("alpha").GetValue(detail);
            Assert.That(alpha, Is.GreaterThan(0f), "分数淡出后，队列中的击杀提示仍应可见。");

            object zeroScoreKill = Activator.CreateInstance(dataType, 0, true, "目标丙", true);
            show.Invoke(feedbacks[0], new[] { zeroScoreKill });
            yield return new WaitForSecondsRealtime(1.1f);
            content = (string)detail.GetType().GetProperty("text").GetValue(detail);
            Assert.That(content, Does.Contain("你击杀了目标丙"));

            yield return DestroyWordNoteUI();
        }

        [UnityTest]
        public IEnumerator KillFeedSpriteAssetLoadsThroughResourceManager()
        {
            Type managerType = GetRuntimeType("ResourceMgr");
            PropertyInfo instanceProperty = managerType.GetProperty(
                "instance",
                BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
            Assert.That(instanceProperty, Is.Not.Null);
            object manager = instanceProperty.GetValue(null);

            MethodInfo loadMethod = managerType.GetMethod("LoadAsync", BindingFlags.Instance | BindingFlags.Public);
            MethodInfo loadObject = loadMethod.MakeGenericMethod(typeof(UnityEngine.Object));
            Task loadTask = (Task)loadObject.Invoke(manager, new object[] { "ui.killfeed.sprite_asset" });
            yield return new WaitUntil(() => loadTask.IsCompleted);

            Assert.That(loadTask.IsFaulted, Is.False, loadTask.Exception?.ToString());
            UnityEngine.Object loadedAsset = loadTask.GetType().GetProperty("Result").GetValue(loadTask) as UnityEngine.Object;
            Assert.That(loadedAsset, Is.Not.Null);

            MethodInfo releaseMethod = null;
            MethodInfo[] methods = managerType.GetMethods(BindingFlags.Instance | BindingFlags.Public);
            for (int i = 0; i < methods.Length; i++)
            {
                ParameterInfo[] parameters = methods[i].GetParameters();
                if (methods[i].Name == "Release" &&
                    !methods[i].IsGenericMethod &&
                    parameters.Length == 1 &&
                    parameters[0].ParameterType == typeof(string))
                {
                    releaseMethod = methods[i];
                    break;
                }
            }

            Assert.That(releaseMethod, Is.Not.Null);
            releaseMethod.Invoke(manager, new object[] { "ui.killfeed.sprite_asset" });
        }

        [UnityTest]
        public IEnumerator CrosshairHitFeedbackRespectsTriggerInterval()
        {
            yield return LoadExampleScene();

            Type feedbackType = GetRuntimeType("CrosshairHitFeedbackUI");
            UnityEngine.Object[] feedbacks = UnityEngine.Object.FindObjectsByType(
                feedbackType,
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            Assert.That(feedbacks.Length, Is.EqualTo(1));

            MethodInfo showNormalHit = feedbackType.GetMethod(
                "ShowNormalHit",
                BindingFlags.Instance | BindingFlags.Public);
            MethodInfo showHeadshot = feedbackType.GetMethod(
                "ShowHeadshot",
                BindingFlags.Instance | BindingFlags.Public);
            Assert.That(showNormalHit, Is.Not.Null);
            Assert.That(showHeadshot, Is.Not.Null);

            bool firstAccepted = (bool)showNormalHit.Invoke(feedbacks[0], null);
            bool repeatedAccepted = (bool)showHeadshot.Invoke(feedbacks[0], null);
            Assert.That(firstAccepted, Is.True);
            Assert.That(repeatedAccepted, Is.False);

            yield return new WaitForSecondsRealtime(0.13f);
            bool nextTickAccepted = (bool)showHeadshot.Invoke(feedbacks[0], null);
            Assert.That(nextTickAccepted, Is.True);
        }

        private static IEnumerator LoadExampleScene()
        {
            yield return ProjectPlayModeSmokeTests.LoadValidationSceneAsync();
            yield return null;
        }

        private static IEnumerator DestroyWordNoteUI()
        {
            Type wordNoteType = GetRuntimeType("WordNoteUI");
            UnityEngine.Object[] wordNotes = UnityEngine.Object.FindObjectsByType(
                wordNoteType,
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int i = 0; i < wordNotes.Length; i++)
            {
                Component component = wordNotes[i] as Component;
                if (component)
                {
                    UnityEngine.Object.Destroy(component.gameObject);
                }
            }

            yield return null;
        }

        private static Type GetRuntimeType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Assembly-CSharp 中缺少类型: " + typeName);
            return type;
        }

        private static void ClearWordNoteRegion(string regionName)
        {
            Type wordNoteType = GetRuntimeType("WordNoteUI");
            PropertyInfo instance = wordNoteType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            object wordNote = instance.GetValue(null);
            if (wordNote == null)
            {
                return;
            }

            Type regionType = GetRuntimeType("WordNoteRegion");
            object region = Enum.Parse(regionType, regionName);
            MethodInfo clear = wordNoteType.GetMethod(
                "Clear",
                BindingFlags.Instance | BindingFlags.Public,
                null,
                new[] { regionType },
                null);
            clear.Invoke(wordNote, new[] { region });
        }
    }
}
