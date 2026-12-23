using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace GunDemo.Tests
{
    public sealed class AIDifficultyRegressionTests
    {
        [TestCase("Easy")]
        [TestCase("Normal")]
        [TestCase("Hard")]
        public void CloseRangeSensingAndCombatSettings_RemainUsable(string difficulty)
        {
            object profile = CreateProfile(difficulty);

            Assert.That(GetFloat(profile, "SightRange"), Is.GreaterThan(6f), difficulty);
            Assert.That(GetFloat(profile, "HearingRadius"), Is.GreaterThan(6f), difficulty);
            Assert.That(GetFloat(profile, "SenseInterval"), Is.GreaterThan(0f), difficulty);
            Assert.That(GetFloat(profile, "ReactionTime"),
                Is.LessThan(GetFloat(profile, "CombatHoldMin")), difficulty);
            Assert.That(GetFloat(profile, "TurnRate"), Is.GreaterThan(0f), difficulty);
            Assert.That(GetFloat(profile, "FireSpreadGate"),
                Is.GreaterThan(GetFloat(profile, "AimErrorSettled")), difficulty);
            Assert.That(GetFloat(profile, "CombatHoldMax"),
                Is.GreaterThanOrEqualTo(GetFloat(profile, "CombatHoldMin")), difficulty);
            Assert.That(GetBool(profile, "CanSwitchWeapon"), Is.True, difficulty);
            Assert.That(GetBool(profile, "CanMelee"), Is.True, difficulty);
        }

        [Test]
        public void DifficultyGradient_OrdersSensingReactionAndAccuracy()
        {
            object easy = CreateProfile("Easy");
            object normal = CreateProfile("Normal");
            object hard = CreateProfile("Hard");

            AssertAscending("SightRange", easy, normal, hard);
            AssertAscending("HearingRadius", easy, normal, hard);
            AssertAscending("FovDegrees", easy, normal, hard);
            AssertDescending("SenseInterval", easy, normal, hard);
            AssertDescending("ReactionTime", easy, normal, hard);
            AssertAscending("TurnRate", easy, normal, hard);
            AssertAscending("TrackingTurnRate", easy, normal, hard);
            AssertDescending("TrackingResponseTime", easy, normal, hard);
            AssertDescending("AimErrorSettled", easy, normal, hard);
            AssertDescending("AimSettleTime", easy, normal, hard);
            AssertAscending("HeadshotChance", easy, normal, hard);
            AssertAscending("IntelShareRange", easy, normal, hard);
        }

        [TestCase(0f)]
        [TestCase(3f)]
        [TestCase(8f)]
        [TestCase(8.01f)]
        [TestCase(20f)]
        public void CloseReaction_PreservesDifficultyAndDoesNotBecomeInstant(float distance)
        {
            float previous = float.PositiveInfinity;
            foreach (string difficulty in new[] { "Easy", "Normal", "Hard" })
            {
                object profile = CreateProfile(difficulty);
                float reaction = (float)profile.GetType().GetMethod("GetReactionTime")
                    .Invoke(profile, new object[] { distance });
                Assert.That(reaction, Is.InRange(
                    GetFloat(profile, "ReactionTime") * 0.75f,
                    GetFloat(profile, "ReactionTime")), difficulty);
                Assert.That(reaction, Is.LessThan(previous), difficulty);
                previous = reaction;
            }
        }

        [TestCase("Easy", 3f)]
        [TestCase("Normal", 3f)]
        [TestCase("Hard", 3f)]
        [TestCase("Easy", 20f)]
        [TestCase("Normal", 20f)]
        [TestCase("Hard", 20f)]
        public void TargetAcquisition_RespectsTrackingSpeedAtEveryRange(
            string difficulty, float distance)
        {
            using (AimTestRig rig = new AimTestRig(difficulty))
            {
                Vector3 direction = rig.Tick(Vector3.right * distance, 0.02f);
                float turn = Vector3.Angle(Vector3.forward, direction);
                Assert.That(turn, Is.GreaterThan(0.1f));
                Assert.That(turn, Is.LessThanOrEqualTo(
                    GetFloat(rig.Profile, "TrackingTurnRate") * 0.02f + 0.01f));
                Assert.That(Vector3.Angle(direction, Vector3.right), Is.GreaterThan(70f));
            }
        }

        [Test]
        public void MovingTarget_ProducesDifficultyDependentLagAndSmoothReversal()
        {
            float previousLag = float.PositiveInfinity;
            foreach (string difficulty in new[] { "Easy", "Normal", "Hard" })
            {
                using (AimTestRig rig = new AimTestRig(difficulty))
                {
                    const float deltaTime = 1f / 60f;
                    Vector3 direction = Vector3.forward;
                    Vector3 targetDirection = Vector3.forward;
                    for (int frame = 1; frame <= 60; frame++)
                    {
                        targetDirection = Quaternion.Euler(0f, frame * 1.5f, 0f) * Vector3.forward;
                        direction = rig.Tick(targetDirection * 6f, deltaTime);
                    }
                    float lag = Vector3.Angle(direction, targetDirection);
                    Assert.That(lag, Is.GreaterThan(2f), difficulty);
                    Assert.That(lag, Is.LessThan(previousLag - 1f), difficulty);
                    previousLag = lag;

                    Vector3 reversedTarget = Quaternion.Euler(0f, -45f, 0f) * Vector3.forward;
                    Vector3 afterReversal = rig.Tick(reversedTarget * 6f, deltaTime);
                    Assert.That(Vector3.Angle(direction, afterReversal), Is.LessThanOrEqualTo(
                        GetFloat(rig.Profile, "TrackingTurnRate") * deltaTime + 0.01f), difficulty);
                    Assert.That(Vector3.Angle(afterReversal, reversedTarget), Is.GreaterThan(45f));
                }
            }
        }

        [TestCase("Easy", false)]
        [TestCase("Normal", false)]
        [TestCase("Hard", false)]
        [TestCase("Easy", true)]
        [TestCase("Normal", true)]
        [TestCase("Hard", true)]
        public void ChangedActualView_AndReacquisitionCannotSnapToCachedAim(
            string difficulty, bool reacquire)
        {
            using (AimTestRig rig = new AimTestRig(difficulty))
            {
                for (int frame = 0; frame < 60; frame++)
                {
                    rig.Tick(Vector3.forward * 6f, 1f / 60f);
                }
                Vector3 actualDirection = Quaternion.Euler(0f, 80f, 0f) * Vector3.forward;
                rig.SetActualView(actualDirection);
                if (reacquire)
                {
                    rig.ReplaceTarget();
                }
                Vector3 after = rig.Tick(Vector3.forward * 6f, 0.02f);
                Assert.That(Vector3.Angle(actualDirection, after), Is.LessThanOrEqualTo(
                    GetFloat(rig.Profile, "TrackingTurnRate") * 0.02f + 0.01f));
                Assert.That(Vector3.Angle(after, Vector3.forward), Is.GreaterThan(65f));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TravelLook_LevelsViewAndDoesNotFollowHiddenRememberedEnemy(bool hasRememberedEnemy)
        {
            using (AimTestRig rig = new AimTestRig("Easy"))
            {
                SetField(rig.Intent, "Aim", false);
                if (!hasRememberedEnemy)
                {
                    SetField(rig.Intent, "Target", null);
                }
                else
                {
                    SetField(rig.Target, "Visible", false);
                }
                SetField(rig.Intent, "HasLookPosition", true);
                SetField(rig.Intent, "LookPosition", new Vector3(8f, 1.15f, 0f));
                rig.SetActualView(Quaternion.Euler(-55f, 0f, 0f) * Vector3.forward);
                Vector3 direction = Vector3.zero;
                for (int frame = 0; frame < 120; frame++)
                {
                    direction = rig.Tick(Vector3.back * 6f, 1f / 60f);
                }
                Assert.That(Vector3.Angle(direction, Vector3.right), Is.LessThan(1f));
                Assert.That(Mathf.Abs(direction.y), Is.LessThan(0.01f));
            }
        }

        [Test]
        public void IdleLook_RecoversFromCombatPitchAndCombatOverridesTravelLook()
        {
            using (AimTestRig rig = new AimTestRig("Easy"))
            {
                SetField(rig.Intent, "Aim", false);
                SetField(rig.Intent, "Target", null);
                rig.SetActualView(Quaternion.Euler(65f, 0f, 0f) * Vector3.forward);
                Vector3 direction = Vector3.zero;
                for (int frame = 0; frame < 120; frame++)
                {
                    direction = rig.Tick(Vector3.forward * 6f, 1f / 60f);
                }
                Assert.That(Vector3.Angle(direction, Vector3.forward), Is.LessThan(1f));

                rig.ReplaceTarget();
                SetField(rig.Intent, "Aim", true);
                SetField(rig.Intent, "HasLookPosition", true);
                SetField(rig.Intent, "LookPosition", new Vector3(8f, 1.15f, 0f));
                direction = rig.Tick(Vector3.forward * 6f, 0.02f);
                Assert.That(Vector3.Angle(direction, Vector3.forward), Is.LessThan(1f));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PresentationCameraOffsets_DoNotAccumulateIntoControlLook(bool inCombat)
        {
            using (AimTestRig rig = new AimTestRig("Easy"))
            {
                GameObject presentation = new GameObject("镜头表现偏移");
                presentation.transform.SetParent(rig.Camera.transform, false);
                presentation.transform.localRotation = Quaternion.Euler(25f, 8f, 0f);
                Camera view = presentation.AddComponent<Camera>();
                view.nearClipPlane = 0.001f;
                SetField(rig.Camera, "_viewCamera", view);
                SetField(rig.Intent, "Aim", inCombat);
                SetField(rig.Intent, "HasLookPosition", true);
                SetField(rig.Intent, "LookPosition", new Vector3(0f, 1.15f, 8f));
                for (int frame = 0; frame < 240; frame++)
                {
                    rig.Tick(Vector3.forward * 6f, 1f / 60f);
                }
                Vector3 look = (Vector3)rig.Camera.GetType().GetMethod("GetLookDirection")
                    .Invoke(rig.Camera, null);
                Assert.That(Vector3.Angle(look, Vector3.forward), Is.LessThan(0.1f));
                if (inCombat)
                {
                    Assert.That(GetFloat(rig.Actuator, "AngularError"), Is.GreaterThan(20f));
                }
            }
        }

        [TestCase("Easy")]
        [TestCase("Normal")]
        [TestCase("Hard")]
        public void PendingRecoil_CannotBeErasedByCachedIdealAim(string difficulty)
        {
            using (AimTestRig rig = new AimTestRig(difficulty))
            {
                rig.Camera.GetType().GetMethod("ApplyRecoilAngles").Invoke(rig.Camera,
                    new object[] { new Vector2(0f, 40f) });
                Vector3 direction = rig.Tick(Vector3.forward * 6f, 0.02f);
                float remaining = Vector3.Angle(direction, Vector3.forward);
                Assert.That(remaining, Is.GreaterThan(30f));
                Assert.That(remaining, Is.LessThan(40f));
            }
        }

        [Test]
        public void TravelLook_FollowsNavigationCornerAtEyeLevelAndPreservesExplicitLook()
        {
            Vector3 center = new Vector3(10000f, 0f, 10000f);
            List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(center + Vector3.down * 0.5f,
                        Quaternion.identity, Vector3.one),
                    size = new Vector3(20f, 1f, 20f),
                    area = 0
                },
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(center + Vector3.up * 2f,
                        Quaternion.identity, Vector3.one),
                    size = new Vector3(4f, 4f, 14f),
                    area = 1
                }
            };
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0),
                sources, new Bounds(center, new Vector3(25f, 12f, 25f)), Vector3.zero, Quaternion.identity);
            Assert.That(data, Is.Not.Null);
            NavMeshDataInstance instance = NavMesh.AddNavMeshData(data);
            try
            {
                using (AimTestRig rig = new AimTestRig("Easy"))
                {
                    rig.Owner.position = center + new Vector3(-6f, 0.1f, -6f);
                    Vector3 destination = center + new Vector3(6f, 0.1f, 6f);
                    SetField(rig.Intent, "HasMoveDestination", true);
                    SetField(rig.Intent, "MoveDestination", destination);
                    object motion = Activator.CreateInstance(GetRuntimeType("AIMotionActuator"),
                        CreateInputRecorder(new InputRecorder()), rig.Owner, rig.Camera, null);
                    MethodInfo prepare = motion.GetType().GetMethod("PrepareLook");
                    object[] args = { rig.Intent };
                    prepare.Invoke(motion, args);
                    object prepared = args[0];
                    Assert.That(GetField<bool>(prepared, "HasLookPosition"), Is.True);
                    Vector3 look = GetField<Vector3>(prepared, "LookPosition");
                    Vector3 lookDirection = (look - rig.Camera.transform.position).normalized;
                    Vector3 directDirection = (destination - rig.Owner.position).normalized;
                    Assert.That(Mathf.Abs(lookDirection.y), Is.LessThan(0.001f));
                    Assert.That(Vector3.Angle(lookDirection, directDirection), Is.GreaterThan(10f));

                    Vector3 explicitLook = rig.Owner.position + Vector3.up * 2f;
                    SetField(prepared, "LookPosition", explicitLook);
                    args[0] = prepared;
                    prepare.Invoke(motion, args);
                    Assert.That(GetField<Vector3>(args[0], "LookPosition"), Is.EqualTo(explicitLook));
                }
            }
            finally
            {
                instance.Remove();
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        [TestCase("Easy")]
        [TestCase("Normal")]
        [TestCase("Hard")]
        public void CloseVisibleTarget_ProducesAimAndFireIntent(string difficulty)
        {
            object profile = CreateProfile(difficulty);
            GameObject owner = new GameObject("AI 近距战斗测试");
            try
            {
                Type worldType = GetRuntimeType("AIWorldModel");
                object world = Activator.CreateInstance(
                    worldType,
                    null,
                    owner.transform,
                    (LayerMask)0,
                    profile);
                Type trackType = GetRuntimeType("AITrackedTarget");
                object track = Activator.CreateInstance(trackType);
                SetField(track, "Distance", 6f);
                SetField(track, "Visible", true);
                SetField(track, "VisibleSince",
                    Time.time - GetFloat(profile, "ReactionTime") - 0.01f);
                SetField(track, "LastKnownPosition", owner.transform.position -
                    owner.transform.forward * 6f);
                SetCurrentTarget(world, track);

                Type behaviorType = GetRuntimeType("AIBehaviors");
                object behaviors = Activator.CreateInstance(behaviorType);
                Type behaviorIdType = GetRuntimeType("AIBehaviorId");
                object engage = Enum.Parse(behaviorIdType, "Engage");
                MethodInfo build = behaviorType.GetMethod("Build");
                Assert.That(build, Is.Not.Null);
                object intent = build.Invoke(
                    behaviors,
                    new object[]
                    {
                        engage, world, owner.transform, profile,
                        Vector3.zero, Vector3.zero, Vector3.zero, false, 0, null
                    });

                Assert.That(GetField<bool>(intent, "Aim"), Is.True, difficulty);
                Assert.That(GetField<bool>(intent, "Fire"), Is.True, difficulty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [TestCase("Easy", "Patrol")]
        [TestCase("Easy", "Investigate")]
        [TestCase("Normal", "Patrol")]
        [TestCase("Normal", "Investigate")]
        [TestCase("Hard", "Patrol")]
        [TestCase("Hard", "Investigate")]
        public void NewlyChosenNonCombatBehavior_DoesNotDelayCloseVisibleThreat(
            string difficulty,
            string nonCombatBehavior)
        {
            object profile = CreateProfile(difficulty);
            GameObject owner = new GameObject("AI 近距决策测试");
            GameObject enemy = new GameObject("AI 近距决策目标");
            owner.SetActive(false);
            enemy.SetActive(false);
            try
            {
                Type healthType = GetRuntimeType("CharacterHealth");
                Component selfHealth = owner.AddComponent(healthType);
                Component enemyHealth = enemy.AddComponent(healthType);
                SetField(selfHealth, "_currentHealth", GetFloat(selfHealth, "MaxHealth"));
                enemy.transform.position = owner.transform.position -
                    owner.transform.forward * 3f;

                object world = Activator.CreateInstance(
                    GetRuntimeType("AIWorldModel"),
                    selfHealth,
                    owner.transform,
                    (LayerMask)0,
                    profile);
                object track = Activator.CreateInstance(GetRuntimeType("AITrackedTarget"));
                SetField(track, "Actor", enemyHealth);
                SetField(track, "Distance", 3f);
                SetField(track, "LastKnownPosition", enemy.transform.position);
                SetField(track, "Confidence", 1f);
                SetField(track, "Visible", false);
                SetCurrentTarget(world, track);

                object decision = Activator.CreateInstance(GetRuntimeType("AIDecisionCore"));
                Assert.That(TrySelectBehavior(decision, world, selfHealth, profile,
                    out string selected), Is.True);
                Assert.That(selected, Is.EqualTo("Investigate"));

                if (nonCombatBehavior == "Patrol")
                {
                    SetField(decision, "_lastSwitchTime", float.NegativeInfinity);
                    SetField(decision, "_nextDecisionTime", 0f);
                    SetCurrentTarget(world, null);
                    Assert.That(TrySelectBehavior(decision, world, selfHealth, profile,
                        out selected), Is.True);
                    Assert.That(selected, Is.EqualTo("Patrol"));
                }

                SetField(track, "Visible", true);
                SetField(track, "VisibleSince",
                    Time.time - GetFloat(profile, "ReactionTime") - 0.01f);
                SetCurrentTarget(world, track);

                Assert.That(TrySelectBehavior(decision, world, selfHealth, profile,
                    out selected), Is.True,
                    difficulty + " 刚进入 " + nonCombatBehavior + " 后未立即响应近距可见目标");
                Assert.That(selected, Is.EqualTo("Engage"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(enemy);
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [TestCase("Easy")]
        [TestCase("Normal")]
        [TestCase("Hard")]
        public void VisibleCloseEnemy_OverridesDistantVisibleScoreAndStickyTarget(
            string difficulty)
        {
            object profile = CreateProfile(difficulty);
            GameObject owner = new GameObject("AI 双目标测试");
            GameObject closeEnemy = new GameObject("AI 近处目标");
            GameObject distantEnemy = new GameObject("AI 远处目标");
            owner.SetActive(false);
            closeEnemy.SetActive(false);
            distantEnemy.SetActive(false);
            try
            {
                closeEnemy.transform.position = owner.transform.position +
                    owner.transform.forward * 5f;
                distantEnemy.transform.position = owner.transform.position +
                    owner.transform.forward * 25f;
                Type healthType = GetRuntimeType("CharacterHealth");
                Component selfHealth = owner.AddComponent(healthType);
                Component closeHealth = closeEnemy.AddComponent(healthType);
                Component distantHealth = distantEnemy.AddComponent(healthType);
                object world = Activator.CreateInstance(
                    GetRuntimeType("AIWorldModel"),
                    selfHealth,
                    owner.transform,
                    (LayerMask)0,
                    profile);
                Type trackType = GetRuntimeType("AITrackedTarget");
                object closeTrack = Activator.CreateInstance(trackType);
                SetField(closeTrack, "Actor", closeHealth);
                SetField(closeTrack, "Distance", 5f);
                SetField(closeTrack, "LastKnownPosition", closeEnemy.transform.position);
                SetField(closeTrack, "Visible", true);
                SetField(closeTrack, "Confidence", 1f);

                object distantTrack = Activator.CreateInstance(trackType);
                SetField(distantTrack, "Actor", distantHealth);
                SetField(distantTrack, "Distance", 25f);
                SetField(distantTrack, "LastKnownPosition", distantEnemy.transform.position);
                SetField(distantTrack, "Visible", true);
                SetField(distantTrack, "Confidence", 1f);
                SetField(distantTrack, "ThreatScore", 1f);
                SetField(distantTrack, "Vulnerability", 1f);

                FieldInfo tracksField = world.GetType().GetField(
                    "_tracks", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(tracksField, Is.Not.Null);
                IDictionary tracks = tracksField.GetValue(world) as IDictionary;
                Assert.That(tracks, Is.Not.Null);
                tracks.Add(closeHealth, closeTrack);
                tracks.Add(distantHealth, distantTrack);
                SetCurrentTarget(world, distantTrack);

                MethodInfo select = world.GetType().GetMethod(
                    "SelectTarget", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(select, Is.Not.Null);
                select.Invoke(world, null);

                PropertyInfo currentTarget = world.GetType().GetProperty("CurrentTarget");
                Assert.That(currentTarget, Is.Not.Null);
                Assert.That(currentTarget.GetValue(world), Is.SameAs(closeTrack), difficulty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(distantEnemy);
                UnityEngine.Object.DestroyImmediate(closeEnemy);
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [TestCase("Automatic")]
        [TestCase("SemiAutomatic")]
        public void EmptyMagazine_StopsTriggerUntilAmmoReturns(string fireMode)
        {
            GameObject owner = new GameObject("AI 空弹扳机测试");
            owner.SetActive(false);
            ScriptableObject weapon = ScriptableObject.CreateInstance(
                GetRuntimeType("WeaponDefinitionSO"));
            try
            {
                Component actions = owner.AddComponent(GetRuntimeType("WeaponActionCtrl"));
                Component combat = owner.AddComponent(GetRuntimeType("WeaponCombatCtrl"));
                Component inventory = owner.AddComponent(
                    GetRuntimeType("PlayerWeaponInventoryCtrl"));
                SetField(actions, "_currentWeaponData", weapon);
                SetField(combat, "_weaponData", weapon);
                SetField(combat, "_fireMode", Enum.Parse(
                    GetRuntimeType("WeaponFireMode"), fireMode));
                Type ammoType = combat.GetType().GetNestedType(
                    "WeaponAmmoState", BindingFlags.NonPublic);
                Assert.That(ammoType, Is.Not.Null);
                object ammo = Activator.CreateInstance(
                    ammoType,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    new object[] { 1, 0 },
                    null);
                SetField(combat, "_ammoState", ammo);
                SetField(inventory, "_weaponResourceIds",
                    new List<string> { "weapon.ak.data" });

                InputRecorder recorder = new InputRecorder();
                object actuator = Activator.CreateInstance(
                    GetRuntimeType("AIFireActuator"),
                    CreateInputRecorder(recorder), combat, actions, inventory,
                    null, CreateProfile("Normal"), CreateWeaponSelector(inventory));
                object intent = Activator.CreateInstance(GetRuntimeType("AIIntent"));
                SetField(intent, "Aim", true);
                SetField(intent, "Fire", true);
                MethodInfo tick = actuator.GetType().GetMethod("Tick");
                Assert.That(tick, Is.Not.Null);

                tick.Invoke(actuator, new[] { intent, (object)0f, false });
                Assert.That(recorder.Count("Fire", "Started"), Is.EqualTo(1), fireMode);

                SetField(ammo, "MagazineAmmo", 0);
                tick.Invoke(actuator, new[] { intent, (object)0f, false });
                tick.Invoke(actuator, new[] { intent, (object)0f, false });
                Assert.That(recorder.Count("Fire", "Started"), Is.EqualTo(1),
                    fireMode + " 空弹时不应再次扣扳机");
                Assert.That(recorder.Count("Fire", "Canceled"), Is.GreaterThan(0),
                    fireMode + " 空弹时应松开扳机");

                SetField(ammo, "MagazineAmmo", 1);
                tick.Invoke(actuator, new[] { intent, (object)0f, false });
                Assert.That(recorder.Count("Fire", "Started"), Is.EqualTo(2),
                    fireMode + " 补弹后应重新开火");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(weapon);
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void LoadedSidearm_DoesNotForgetEmptyPrimaryUntilPrimaryIsRefilled()
        {
            GameObject owner = new GameObject("AI 双枪空弹记忆测试");
            owner.SetActive(false);
            ScriptableObject primary = ScriptableObject.CreateInstance(
                GetRuntimeType("WeaponDefinitionSO"));
            ScriptableObject sidearm = ScriptableObject.CreateInstance(
                GetRuntimeType("WeaponDefinitionSO"));
            try
            {
                Component actions = owner.AddComponent(GetRuntimeType("WeaponActionCtrl"));
                Component combat = owner.AddComponent(GetRuntimeType("WeaponCombatCtrl"));
                Component inventory = owner.AddComponent(
                    GetRuntimeType("PlayerWeaponInventoryCtrl"));
                SetField(inventory, "_weaponResourceIds", new List<string>
                {
                    "weapon.primary.test", "weapon.sidearm.test"
                });
                Type ammoType = combat.GetType().GetNestedType(
                    "WeaponAmmoState", BindingFlags.NonPublic);
                Assert.That(ammoType, Is.Not.Null);
                object primaryAmmo = Activator.CreateInstance(
                    ammoType,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    new object[] { 0, 0 },
                    null);
                object sidearmAmmo = Activator.CreateInstance(
                    ammoType,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    new object[] { 1, 0 },
                    null);
                IDictionary ammoStates = GetPrivateField<IDictionary>(combat, "_ammoStates");
                ammoStates.Add(primary, primaryAmmo);
                ammoStates.Add(sidearm, sidearmAmmo);

                object actuator = Activator.CreateInstance(
                    GetRuntimeType("AIFireActuator"),
                    null, combat, actions, inventory, null, CreateProfile("Normal"), CreateWeaponSelector(inventory));
                MethodInfo remember = actuator.GetType().GetMethod(
                    "RememberCurrentAmmo", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(remember, Is.Not.Null);
                object exhausted = GetPrivateField<object>(
                    actuator, "_knownExhaustedWeapons");
                MethodInfo contains = exhausted.GetType().GetMethod("Contains");
                Assert.That(contains, Is.Not.Null);

                SetField(actions, "_currentWeaponData", primary);
                SetField(combat, "_weaponData", primary);
                SetField(combat, "_ammoState", primaryAmmo);
                remember.Invoke(actuator, null);
                Assert.That(contains.Invoke(exhausted, new object[] { "weapon.primary.test" }),
                    Is.True);

                SetField(inventory, "_currentIndex", 1);
                SetField(actions, "_currentWeaponData", sidearm);
                SetField(combat, "_weaponData", sidearm);
                SetField(combat, "_ammoState", sidearmAmmo);
                remember.Invoke(actuator, null);
                Assert.That(contains.Invoke(exhausted, new object[] { "weapon.primary.test" }),
                    Is.True, "手枪有弹不能抹掉长枪空弹记录");

                SetField(primaryAmmo, "MagazineAmmo", 1);
                remember.Invoke(actuator, null);
                Assert.That(contains.Invoke(exhausted, new object[] { "weapon.primary.test" }),
                    Is.False, "长枪实际补弹后应重新允许切换");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sidearm);
                UnityEngine.Object.DestroyImmediate(primary);
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void EmptyMagazineAtMeleeRange_PunchesBeforeReloading()
        {
            GameObject owner = new GameObject("AI 贴脸空弹测试");
            owner.SetActive(false);
            ScriptableObject weapon = ScriptableObject.CreateInstance(
                GetRuntimeType("WeaponDefinitionSO"));
            try
            {
                Component actions = owner.AddComponent(GetRuntimeType("WeaponActionCtrl"));
                Component combat = owner.AddComponent(GetRuntimeType("WeaponCombatCtrl"));
                Component inventory = owner.AddComponent(
                    GetRuntimeType("PlayerWeaponInventoryCtrl"));
                SetField(actions, "_currentWeaponData", weapon);
                SetField(combat, "_weaponData", weapon);
                Type ammoType = combat.GetType().GetNestedType(
                    "WeaponAmmoState", BindingFlags.NonPublic);
                Assert.That(ammoType, Is.Not.Null);
                object ammo = Activator.CreateInstance(
                    ammoType,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    new object[] { 0, 30 },
                    null);
                SetField(combat, "_ammoState", ammo);
                InputRecorder recorder = new InputRecorder();
                object actuator = Activator.CreateInstance(
                    GetRuntimeType("AIFireActuator"),
                    CreateInputRecorder(recorder), combat, actions, inventory,
                    null, CreateProfile("Normal"), CreateWeaponSelector(inventory));
                object intent = Activator.CreateInstance(GetRuntimeType("AIIntent"));
                SetField(intent, "Melee", true);
                SetField(intent, "Fire", true);

                actuator.GetType().GetMethod("Tick").Invoke(
                    actuator, new[] { intent, (object)0f, false });

                Assert.That(recorder.Count("Punch", "Started"), Is.EqualTo(1));
                Assert.That(recorder.Count("Reload", "Started"), Is.Zero);
                Assert.That(recorder.Count("Fire", "Started"), Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(weapon);
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void RespawnCallback_ResetsCombatMemoryAndInteractionState()
        {
            GameObject owner = new GameObject("AI 复活复位测试");
            GameObject enemy = new GameObject("AI 复活复位目标");
            owner.SetActive(false);
            enemy.SetActive(false);
            try
            {
                Component selfHealth = owner.AddComponent(GetRuntimeType("CharacterHealth"));
                Component enemyHealth = enemy.AddComponent(GetRuntimeType("CharacterHealth"));
                Component ai = owner.AddComponent(GetRuntimeType("AIPlayerCtrl"));
                SetField(ai, "_patrolPath", new NavMeshPath());
                object world = Activator.CreateInstance(
                    GetRuntimeType("AIWorldModel"), selfHealth, owner.transform,
                    (LayerMask)0, CreateProfile("Normal"));
                object track = Activator.CreateInstance(GetRuntimeType("AITrackedTarget"));
                SetField(track, "Actor", enemyHealth);
                SetCurrentTarget(world, track);
                IDictionary tracks = GetPrivateField<IDictionary>(world, "_tracks");
                tracks.Add(enemyHealth, track);
                SetField(ai, "_world", world);

                object decision = GetPrivateField<object>(ai, "_decision");
                SetField(decision, "_current", Enum.Parse(
                    GetRuntimeType("AIBehaviorId"), "Retreat"));
                SetField(decision, "_nextDecisionTime", float.PositiveInfinity);
                object behaviors = GetPrivateField<object>(ai, "_behaviors");
                SetField(behaviors, "_behavior", Enum.Parse(
                    GetRuntimeType("AIBehaviorId"), "Engage"));
                SetField(ai, "_modeInteractionFailures", 3);
                SetField(ai, "_modeInteractionRecoveryUntil", float.PositiveInfinity);
                SetField(ai, "_nextWorldInteractionScan", float.PositiveInfinity);
                object intent = Activator.CreateInstance(GetRuntimeType("AIIntent"));
                SetField(intent, "Fire", true);
                SetField(ai, "_intent", intent);

                MethodInfo respawned = ai.GetType().GetMethod(
                    "HandleRespawned", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(respawned, Is.Not.Null);
                respawned.Invoke(ai, null);

                Assert.That(GetPrivateField<object>(decision, "_current").ToString(),
                    Is.EqualTo("Patrol"));
                Assert.That(GetPrivateField<float>(decision, "_nextDecisionTime"),
                    Is.EqualTo(0f));
                Assert.That(GetPrivateField<object>(behaviors, "_behavior").ToString(),
                    Is.EqualTo("Patrol"));
                Assert.That(world.GetType().GetProperty("CurrentTarget").GetValue(world),
                    Is.Null);
                Assert.That(tracks.Count, Is.Zero);
                Assert.That(GetPrivateField<int>(ai, "_modeInteractionFailures"), Is.Zero);
                Assert.That(GetPrivateField<float>(ai, "_modeInteractionRecoveryUntil"),
                    Is.Zero);
                Assert.That(GetPrivateField<float>(ai, "_nextWorldInteractionScan"),
                    Is.Zero);
                Assert.That(GetField<bool>(GetPrivateField<object>(ai, "_intent"), "Fire"),
                    Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(enemy);
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void UrgentBombObjective_BlocksWeaponLoot()
        {
            Type aiType = GetRuntimeType("AIPlayerCtrl");
            Type kindType = GetRuntimeType("AIObjectiveKind");
            Type objectiveType = GetRuntimeType("AIObjective");
            MethodInfo canLoot = aiType.GetMethod(
                "CanLootDuringObjective", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(canLoot, Is.Not.Null);

            Assert.That(CanLoot(false, "Bomb", false, false), Is.True);
            Assert.That(CanLoot(true, "Bomb", false, false), Is.False);
            Assert.That(CanLoot(true, "RecoverBomb", false, false), Is.False);
            Assert.That(CanLoot(true, "Search", true, false), Is.False);
            Assert.That(CanLoot(true, "AttackSite", false, true), Is.False);
            Assert.That(CanLoot(true, "Search", false, false), Is.True);

            bool CanLoot(bool hasObjective, string kind, bool forceCommit,
                bool allowInteraction)
            {
                object objective = Activator.CreateInstance(
                    objectiveType,
                    Vector3.forward * 5f,
                    Enum.Parse(kindType, kind),
                    1f,
                    true,
                    allowInteraction,
                    forceCommit);
                return (bool)canLoot.Invoke(null, new[] { (object)hasObjective, objective });
            }
        }

        [TestCase("Easy")]
        [TestCase("Normal")]
        [TestCase("Hard")]
        public void LowHealthWithoutRecovery_DoesNotRemainInRetreat(string difficulty)
        {
            GameObject owner = new GameObject("AI 无回血决策测试");
            owner.SetActive(false);
            try
            {
                object profile = CreateProfile(difficulty);
                Component health = owner.AddComponent(GetRuntimeType("CharacterHealth"));
                SetField(health, "_currentHealth", 5f);
                health.GetType().GetMethod("SetRecoveryEnabled").Invoke(
                    health, new object[] { false });
                object world = Activator.CreateInstance(
                    GetRuntimeType("AIWorldModel"), health, owner.transform,
                    (LayerMask)0, profile);
                object track = Activator.CreateInstance(GetRuntimeType("AITrackedTarget"));
                SetField(track, "Distance", 15f);
                SetField(track, "Visible", true);
                SetField(track, "Confidence", 1f);
                SetCurrentTarget(world, track);
                object decision = Activator.CreateInstance(GetRuntimeType("AIDecisionCore"));
                SetField(decision, "_current", Enum.Parse(
                    GetRuntimeType("AIBehaviorId"), "Retreat"));
                SetField(decision, "_lastSwitchTime", float.NegativeInfinity);
                SetField(decision, "_nextDecisionTime", 0f);

                Assert.That(TrySelectBehavior(decision, world, health, profile,
                    true, out string selected), Is.True, difficulty);
                Assert.That(selected, Is.Not.EqualTo("Retreat"), difficulty);
                Assert.That(selected, Is.Not.EqualTo("Patrol"), difficulty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void TeamSearchWaypoint_ContinuesBeyondFirstRouteCorner()
        {
            Type sessionType = GetRuntimeType("TeamTacticalSession");
            MethodInfo routePoint = sessionType.GetMethod(
                "TryGetRoutePoint", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(routePoint, Is.Not.Null);

            Vector3[] corners =
            {
                Vector3.zero,
                new Vector3(0f, 0f, 5f),
                new Vector3(10f, 0f, 5f)
            };
            object[] arguments = { corners, 12f, Vector3.zero, Vector3.zero };
            Assert.That((bool)routePoint.Invoke(null, arguments), Is.True);
            Assert.That((Vector3)arguments[2], Is.EqualTo(new Vector3(7f, 0f, 5f)));
            Assert.That((Vector3)arguments[3], Is.EqualTo(Vector3.right));
        }

        [Test]
        public void TeamSearchRoute_ProtectsOnlyValidatedDestinationsFromSeparation()
        {
            Type sessionType = GetRuntimeType("TeamTacticalSession");
            Type intentType = GetRuntimeType("AIIntent");
            object session = Activator.CreateInstance(sessionType, new object[] { null, null });
            MethodInfo isVerified = sessionType.GetMethod(
                "IsVerifiedRouteDestination",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(isVerified, Is.Not.Null);

            Vector3 search = new Vector3(10f, 0f, 12f);
            Vector3 support = new Vector3(-8f, 0f, 6f);
            SetField(session, "_searchDestination", search);
            SetField(session, "_supportDestination", support);
            SetField(session, "_hasSearchDestination", true);
            SetField(session, "_hasSupportDestination", true);

            object intent = Activator.CreateInstance(intentType);
            SetField(intent, "HasMoveDestination", true);
            SetField(intent, "MoveDestination", search);
            Assert.That((bool)isVerified.Invoke(session, new[] { intent }), Is.True);

            SetField(intent, "MoveDestination", support);
            Assert.That((bool)isVerified.Invoke(session, new[] { intent }), Is.True);

            SetField(intent, "MoveDestination", Vector3.forward * 3f);
            Assert.That((bool)isVerified.Invoke(session, new[] { intent }), Is.False);

            SetField(intent, "MoveDestination", search);
            SetField(session, "_hasSearchDestination", false);
            Assert.That((bool)isVerified.Invoke(session, new[] { intent }), Is.False);
        }

        [Test]
        public void ModeObjectiveArrival_DoesNotTreatAnotherFloorAsArrived()
        {
            Type navigatorType = GetRuntimeType("AIPathNavigator");
            MethodInfo withinArrival = navigatorType.GetMethod(
                "IsWithinArrivalTolerance", BindingFlags.Static | BindingFlags.Public);
            Assert.That(withinArrival, Is.Not.Null);

            Vector3 origin = Vector3.zero;
            Assert.That((bool)withinArrival.Invoke(null, new object[]
            {
                origin, new Vector3(1.5f, 0f, 0f), 2f
            }), Is.True);
            Assert.That((bool)withinArrival.Invoke(null, new object[]
            {
                origin, new Vector3(0.2f, 2.5f, 0f), 2f
            }), Is.False);
            Assert.That((bool)withinArrival.Invoke(null, new object[]
            {
                origin, new Vector3(2.5f, 0f, 0f), 2f
            }), Is.False);
        }

        [TestCase("Assets/SO/Modes/Solo.asset", "SoloSelfPreservationPatch")]
        [TestCase("Assets/SO/Modes/TeamDeathmatch.asset", "TeamworkPatch")]
        public void BuiltInMode_UsesItsNamedAiPatch(string assetPath, string patchType)
        {
            string configuredId = GetModePatchId(assetPath);
            Assert.That(configuredId, Is.EqualTo(CreatePatchId(patchType)), assetPath);
            Assert.That(CreateMatchPatchId(assetPath, 0, 0),
                Is.EqualTo(configuredId), assetPath + " 的实际补丁分派不匹配");
        }

        [Test]
        public void BombMode_SelectsDistinctAttackerAndDefenderPatches()
        {
            string configuredId = GetModePatchId("Assets/SO/Modes/Bomb.asset");
            string attackerId = CreatePatchId("BombAttackPatch");
            string defenderId = CreatePatchId("BombDefensePatch");

            Assert.That(configuredId, Does.StartWith("bomb."));
            Assert.That(attackerId, Does.StartWith("bomb."));
            Assert.That(defenderId, Does.StartWith("bomb."));
            Assert.That(attackerId, Is.Not.EqualTo(defenderId));
            Assert.That(CreateMatchPatchId("Assets/SO/Modes/Bomb.asset", 0, 0),
                Is.EqualTo(attackerId));
            Assert.That(CreateMatchPatchId("Assets/SO/Modes/Bomb.asset", 1, 0),
                Is.EqualTo(defenderId));
        }

        [Test]
        public void BombSiteFormation_RejectsFloorJumpAndExcessiveDetour()
        {
            Type sessionType = GetRuntimeType("BombTacticalSession");
            MethodInfo suitable = sessionType.GetMethod(
                "IsSuitableSiteFormation",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(suitable, Is.Not.Null);

            Vector3 anchor = new Vector3(0f, 0.4f, 0f);
            Vector3 nearDesired = new Vector3(1.5f, -1f, 0f);
            Vector3 nearPoint = new Vector3(1.5f, 0.4f, 0f);
            Assert.That(Accepts(nearDesired, nearPoint, 2f), Is.True,
                "包点同层且短路径的阵型点应保留");
            Assert.That(Accepts(nearDesired, new Vector3(1.5f, 3.55f, 0f), 6f),
                Is.False, "上层 NavMesh 不应被当成包点同层阵型");

            Vector3 farDesired = new Vector3(5.5f, -1f, 0f);
            Assert.That(Accepts(farDesired, new Vector3(5.5f, 0.4f, 0f), 32f),
                Is.False, "隔墙绕行远大于直线距离时应回退包点中心");
            Assert.That(Accepts(farDesired, new Vector3(8f, 0.4f, 0f), 8f),
                Is.False, "远距离吸附不应悄悄改变阵型目标");

            bool Accepts(Vector3 desired, Vector3 candidate, float pathLength)
            {
                return (bool)suitable.Invoke(null, new object[]
                {
                    3f, desired, anchor, candidate, pathLength
                });
            }
        }

        [TestCase("Assets/A_Scenes/BattleField1.unity")]
        [TestCase("Assets/A_Scenes/BattleField2.unity")]
        [TestCase("Assets/A_Scenes/BattleField3.unity")]
        [TestCase("Assets/A_Scenes/BattleField4.unity")]
        [TestCase("Assets/A_Scenes/BattleField5.unity")]
        public void BombMap_ContainsOneSiteAAndOneSiteB(string scenePath)
        {
            Scene currentScene = SceneManager.GetActiveScene();
            string currentPath = currentScene.path;
            bool wasDirty = currentScene.isDirty;
            Scene preview = EditorSceneManager.OpenPreviewScene(scenePath);
            try
            {
                Type siteType = GetRuntimeType("BombSite");
                PropertyInfo siteId = siteType.GetProperty("SiteId");
                Assert.That(siteId, Is.Not.Null);
                int siteA = 0;
                int siteB = 0;
                int total = 0;
                GameObject[] roots = preview.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    Component[] sites = roots[i].GetComponentsInChildren(siteType, true);
                    for (int j = 0; j < sites.Length; j++)
                    {
                        total++;
                        string id = (string)siteId.GetValue(sites[j]);
                        if (string.Equals(id, "site.a",
                            StringComparison.OrdinalIgnoreCase))
                        {
                            siteA++;
                        }
                        else if (string.Equals(id, "site.b",
                            StringComparison.OrdinalIgnoreCase))
                        {
                            siteB++;
                        }
                    }
                }

                Assert.That(total, Is.EqualTo(2), scenePath + " 应有两个包点");
                Assert.That(siteA, Is.EqualTo(1), scenePath + " 应有唯一 A 点 ID");
                Assert.That(siteB, Is.EqualTo(1), scenePath + " 应有唯一 B 点 ID");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
                Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(currentPath));
                Assert.That(SceneManager.GetActiveScene().isDirty, Is.EqualTo(wasDirty));
            }
        }

        private static Func<int, bool> CreateWeaponSelector(Component inventory)
        {
            object router = GetRuntimeType("PlayerOperationRouter").GetMethod("GetOrAdd").Invoke(null, new object[] { inventory.gameObject });
            return (Func<int, bool>)Delegate.CreateDelegate(typeof(Func<int, bool>), router, router.GetType().GetMethod("SubmitWeaponSelection"));
        }

        private static object CreateProfile(string difficulty)
        {
            Type type = GetRuntimeType("AIDifficultyProfile");
            Type enumType = GetRuntimeType("AIDifficulty");
            MethodInfo create = type.GetMethod("Create", BindingFlags.Public | BindingFlags.Static);
            Assert.That(create, Is.Not.Null);
            object profile = create.Invoke(null, new[] { Enum.Parse(enumType, difficulty) });
            Assert.That(profile, Is.Not.Null);
            return profile;
        }

        private static string GetModePatchId(string assetPath)
        {
            UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(assetPath);
            Assert.That(asset, Is.Not.Null, assetPath);
            SerializedProperty id = new SerializedObject(asset).FindProperty("_aiPatchId");
            Assert.That(id, Is.Not.Null, assetPath);
            return id.stringValue;
        }

        private static string CreatePatchId(string patchType)
        {
            object patch = Activator.CreateInstance(GetRuntimeType(patchType));
            PropertyInfo id = patch.GetType().GetProperty("PatchId");
            Assert.That(id, Is.Not.Null, patchType);
            return (string)id.GetValue(patch);
        }

        private static void SetCurrentTarget(object world, object track)
        {
            PropertyInfo property = world.GetType().GetProperty("CurrentTarget");
            Assert.That(property, Is.Not.Null);
            MethodInfo setTarget = property.GetSetMethod(true);
            Assert.That(setTarget, Is.Not.Null);
            setTarget.Invoke(world, new[] { track });
        }

        private static bool TrySelectBehavior(
            object decision,
            object world,
            object health,
            object profile,
            out string selected)
        {
            return TrySelectBehavior(decision, world, health, profile, false, out selected);
        }

        private static bool TrySelectBehavior(
            object decision,
            object world,
            object health,
            object profile,
            bool hasCover,
            out string selected)
        {
            MethodInfo select = decision.GetType().GetMethod("TrySelect");
            Assert.That(select, Is.Not.Null);
            object bias = Activator.CreateInstance(GetRuntimeType("AIUtilityBias"));
            object[] args =
            {
                world, health, profile, hasCover, false, bias,
                Enum.Parse(GetRuntimeType("AIBehaviorId"), "Patrol")
            };
            bool changed = (bool)select.Invoke(decision, args);
            selected = args[6].ToString();
            return changed;
        }

        private static string CreateMatchPatchId(
            string assetPath,
            int team,
            int attackerTeam)
        {
            UnityEngine.Object mode = AssetDatabase.LoadMainAssetAtPath(assetPath);
            Assert.That(mode, Is.Not.Null, assetPath);
            Type configType = GetRuntimeType("MatchConfig");
            object config = Activator.CreateInstance(configType, mode, null, null);
            GameObject owner = new GameObject("AI 模式补丁测试");
            owner.SetActive(false);
            try
            {
                Component manager = owner.AddComponent(GetRuntimeType("MatchManager"));
                SetField(manager, "_config", config);
                SetField(manager, "_bombAttackerTeam", attackerTeam);
                MethodInfo create = manager.GetType().GetMethod(
                    "CreateAiPatch", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(create, Is.Not.Null);
                object patch = create.Invoke(manager, new object[] { team });
                Assert.That(patch, Is.Not.Null);
                return (string)patch.GetType().GetProperty("PatchId").GetValue(patch);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        private static void AssertAscending(string property, object easy, object normal, object hard)
        {
            Assert.That(GetFloat(normal, property), Is.GreaterThan(GetFloat(easy, property)),
                property + " 的普通档应高于简单档");
            Assert.That(GetFloat(hard, property), Is.GreaterThan(GetFloat(normal, property)),
                property + " 的困难档应高于普通档");
        }

        private static void AssertDescending(string property, object easy, object normal, object hard)
        {
            Assert.That(GetFloat(normal, property), Is.LessThan(GetFloat(easy, property)),
                property + " 的普通档应低于简单档");
            Assert.That(GetFloat(hard, property), Is.LessThan(GetFloat(normal, property)),
                property + " 的困难档应低于普通档");
        }

        private static float GetFloat(object source, string property)
        {
            PropertyInfo info = source.GetType().GetProperty(property);
            Assert.That(info, Is.Not.Null, property + " 属性不存在");
            return (float)info.GetValue(source);
        }

        private static bool GetBool(object source, string property)
        {
            PropertyInfo info = source.GetType().GetProperty(property);
            Assert.That(info, Is.Not.Null, property + " 属性不存在");
            return (bool)info.GetValue(source);
        }

        private static T GetField<T>(object source, string field)
        {
            FieldInfo info = source.GetType().GetField(field);
            Assert.That(info, Is.Not.Null, field + " 字段不存在");
            return (T)info.GetValue(source);
        }

        private static void SetField(object source, string field, object value)
        {
            FieldInfo info = source.GetType().GetField(
                field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.That(info, Is.Not.Null, field + " 字段不存在");
            info.SetValue(source, value);
        }

        private static T GetPrivateField<T>(object source, string field)
        {
            FieldInfo info = source.GetType().GetField(
                field, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(info, Is.Not.Null, field + " 字段不存在");
            return (T)info.GetValue(source);
        }

        private static Delegate CreateInputRecorder(InputRecorder recorder)
        {
            Type actionType = GetRuntimeType("GJInputAction");
            Type phaseType = GetRuntimeType("PlayerInputPhase");
            Type sendType = typeof(Action<,,>).MakeGenericType(
                actionType, phaseType, typeof(Vector2));
            MethodInfo record = typeof(InputRecorder).GetMethod("Record");
            Assert.That(record, Is.Not.Null);
            return Delegate.CreateDelegate(
                sendType, recorder, record.MakeGenericMethod(actionType, phaseType));
        }

        private sealed class AimTestRig : IDisposable
        {
            private readonly GameObject _owner;
            private readonly Transform _pivot;
            private readonly object _actuator;
            private readonly object _intent;
            private readonly MethodInfo _tick;
            private object _target;

            public object Profile { get; }
            public object Intent { get { return _intent; } }
            public object Target { get { return _target; } }
            public object Actuator { get { return _actuator; } }
            public Transform Owner { get { return _owner.transform; } }
            public Component Camera { get; }

            public AimTestRig(string difficulty)
            {
                Profile = CreateProfile(difficulty);
                _owner = new GameObject("AI 跟枪测试");
                _owner.SetActive(false);
                _pivot = new GameObject("视线").transform;
                _pivot.SetParent(_owner.transform, false);
                _pivot.localPosition = Vector3.up * 1.15f;
                Type cameraType = GetRuntimeType("FirstPersonCameraCtrl");
                Component camera = _pivot.gameObject.AddComponent(cameraType);
                Camera = camera;
                SetField(camera, "_yawRoot", _owner.transform);
                SetField(camera, "_pitchPivot", _pivot);
                Delegate submit = Delegate.CreateDelegate(typeof(Action<Vector3>),
                    camera, cameraType.GetMethod("SetAimDirection"));
                Type aimType = GetRuntimeType("AIAimActuator");
                _actuator = Activator.CreateInstance(aimType, camera, _owner.transform, Profile, submit);
                _tick = aimType.GetMethod("Tick");
                _intent = Activator.CreateInstance(GetRuntimeType("AIIntent"));
                SetField(_intent, "Aim", true);
                ReplaceTarget();
                Tick(Vector3.forward * 6f, 0f);
                SetField(_actuator, "_trackingBias", Vector2.zero);
            }

            public Vector3 Tick(Vector3 position, float deltaTime)
            {
                SetField(_target, "LastKnownPosition", position);
                SetField(_target, "Distance", position.magnitude);
                _tick.Invoke(_actuator, new object[] { _intent, null, deltaTime });
                return _pivot.forward;
            }

            public void SetActualView(Vector3 direction)
            {
                Camera.GetType().GetMethod("SetAimDirection").Invoke(Camera, new object[] { direction });
            }

            public void ReplaceTarget()
            {
                _target = Activator.CreateInstance(GetRuntimeType("AITrackedTarget"));
                SetField(_target, "Visible", true);
                Type maskType = GetRuntimeType("AIBodyPointMask");
                SetField(_target, "VisiblePoints", Enum.Parse(maskType, "Chest"));
                SetField(_intent, "Target", _target);
            }

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(_owner);
            }
        }

        private sealed class InputRecorder
        {
            private readonly List<string> _events = new List<string>();

            public void Record<TAction, TPhase>(
                TAction action,
                TPhase phase,
                Vector2 value)
            {
                _events.Add(action + "." + phase);
            }

            public int Count(string action, string phase)
            {
                string expected = action + "." + phase;
                int count = 0;
                for (int i = 0; i < _events.Count; i++)
                {
                    if (_events[i] == expected)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        private static Type GetRuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, name + " 类型不存在");
            return type;
        }
    }
}
