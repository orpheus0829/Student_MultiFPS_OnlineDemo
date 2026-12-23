using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class CombatCoreTests
    {
        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject createdObject in _createdObjects)
            {
                if (createdObject)
                {
                    Component score = createdObject.GetComponent(GetRuntimeType("CombatScore"));
                    if (score)
                    {
                        InvokeNonPublic(score, "OnDisable");
                    }

                    UnityEngine.Object.DestroyImmediate(createdObject);
                }
            }

            _createdObjects.Clear();
        }

        [Test]
        public void PlayerNameUpdatesRootObjectName()
        {
            GameObject player = CreateObject("OldName");
            Component info = AddComponent(player, "PlayerInfo");
            Invoke(info, "SetPlayerName", "  Alice  ");

            Assert.That(GetProperty<string>(info, "PlayerName"), Is.EqualTo("Alice"));
            Assert.That(player.name, Is.EqualTo("Alice"));

            SerializedObject serializedInfo = new SerializedObject(info);
            serializedInfo.FindProperty("_playerName").stringValue = "Bob";
            serializedInfo.ApplyModifiedPropertiesWithoutUndo();
            InvokeNonPublic(info, "OnValidate");

            Assert.That(GetProperty<string>(info, "PlayerName"), Is.EqualTo("Bob"));
            Assert.That(player.name, Is.EqualTo("Bob"));
        }

        [Test]
        public void PlayerInfoOnChildOnlyUpdatesItsOwnGameObjectName()
        {
            GameObject playerRoot = CreateObject("PlayerRoot");
            GameObject identityObject = CreateObject("Identity");
            identityObject.transform.SetParent(playerRoot.transform);
            Component info = AddComponent(identityObject, "PlayerInfo");
            Invoke(info, "SetPlayerName", "Alice");

            Assert.That(GetProperty<string>(info, "PlayerName"), Is.EqualTo("Alice"));
            Assert.That(playerRoot.name, Is.EqualTo("PlayerRoot"));
            Assert.That(identityObject.name, Is.EqualTo("Alice"));
        }

        [Test]
        public void AppliedDamageAwardsCalculatedHitScore()
        {
            Component attacker = CreatePlayer("Attacker", out Component score, out Component unusedHealth);
            CreatePlayer("Victim", out Component unusedScore, out Component victimHealth);
            object request = CreateDamageRequest(victimHealth, 25f);
            SetProperty(request, "Instigator", attacker);
            SetProperty(request, "BaseHitScore", 10f);
            SetProperty(request, "WeaponScoreFactor", 2f);
            SetProperty(request, "DistanceScoreFactor", 1.5f);
            SetProperty(request, "BodyScoreFactor", 1f);

            object result = ApplyDamage(request);

            Assert.That(GetProperty(result, "Outcome").ToString(), Is.EqualTo("Hit"));
            Assert.That(GetProperty<float>(result, "AppliedDamage"), Is.EqualTo(25f));
            Assert.That(GetProperty<float>(victimHealth, "CurrentHealth"), Is.EqualTo(75f));
            Assert.That(GetProperty<int>(result, "AwardedScore"), Is.EqualTo(52));
            Assert.That(GetProperty<int>(score, "TotalScore"), Is.EqualTo(52));
        }

        [Test]
        public void KillAwardsOnceAndDeadTargetIgnoresFurtherDamage()
        {
            Component attacker = CreatePlayer("Attacker", out Component score, out Component unusedHealth);
            CreatePlayer("Victim", out Component unusedScore, out Component victimHealth);
            object request = CreateDamageRequest(victimHealth, 150f);
            SetProperty(request, "Instigator", attacker);
            SetProperty(request, "BaseHitScore", 20f);
            SetProperty(request, "KillBonus", 100f);

            int resolvedCount = 0;
            EventInfo damageResolved = GetDamageResolvedEvent();
            Delegate handler = CreateResultHandler(
                GetRuntimeType("DamageResult"),
                delegate { resolvedCount++; });
            damageResolved.AddEventHandler(null, handler);

            try
            {
                object killResult = ApplyDamage(request);
                object ignoredResult = ApplyDamage(request);

                Assert.That(GetProperty(killResult, "Outcome").ToString(), Is.EqualTo("Kill"));
                Assert.That(GetProperty<float>(killResult, "AppliedDamage"), Is.EqualTo(100f));
                Assert.That(GetProperty<int>(killResult, "AwardedScore"), Is.EqualTo(110));
                Assert.That(GetProperty(ignoredResult, "Outcome").ToString(), Is.EqualTo("Ignored"));
                Assert.That(GetProperty<int>(score, "TotalScore"), Is.EqualTo(110));
                Assert.That(resolvedCount, Is.EqualTo(1));
            }
            finally
            {
                damageResolved.RemoveEventHandler(null, handler);
            }
        }

        [Test]
        public void MatchStateBroadcastIsScopedToTheBoundActorAndStopsOnUnbind()
        {
            GameObject player = CreatePlayerObject("Observer", out Component health);
            Component armor = AddComponent(player, "PlayerArmorCtrl");
            Component inventory = AddComponent(player, "PlayerWeaponInventoryCtrl");
            Component combat = AddComponent(player, "WeaponCombatCtrl");
            Component info = player.GetComponent(GetRuntimeType("PlayerInfo"));
            object participant = CreateMatchParticipant(7, 1, player.name, true, false, info, health);
            Component manager = AddComponent(CreateObject("Manager"), "MatchManager");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Type managerType = manager.GetType();
            managerType.GetField("_matchTimelineTime", flags).SetValue(manager, 4.5d);
            managerType.GetField("_roundIndex", flags).SetValue(manager, 3);
            Type changeType = GetRuntimeType("MatchParticipantChange");
            var changes = new List<object>();
            managerType.GetEvent("ParticipantStateChanged").AddEventHandler(manager,
                CreateResultHandler(changeType, changes.Add));
            MethodInfo bind = managerType.GetMethod("BindParticipantState", flags);
            bind.Invoke(manager, new[] { participant });
            bind.Invoke(manager, new[] { participant });

            CreatePlayerObject("Unbound", out Component unrelated);
            Invoke(unrelated, "InitializeSimulationState", 100f, 30f, true);
            Invoke(health, "InitializeSimulationState", 100f, 0f, false);
            Invoke(armor, "EquipHelmet");
            Invoke(armor, "EquipHelmet");
            Invoke(inventory, "AddBombSlot");
            Invoke(inventory, "ClearPrimaryOwnership");
            Type ammoType = GetRuntimeType("WeaponAmmoSimulationState");
            object ammo = Activator.CreateInstance(ammoType);
            ammoType.GetField("WeaponId").SetValue(ammo, "sidearm");
            ammoType.GetField("MagazineAmmo").SetValue(ammo, 1);
            ammoType.GetField("MagazineCapacity").SetValue(ammo, 10);
            ammoType.GetField("MaximumReserveAmmo").SetValue(ammo, 45);
            Invoke(combat, "RestoreAmmo", ammo);
            Invoke(combat, "RestoreAmmo", ammo);
            Invoke(combat, "ResetAllAmmoToFull");
            Invoke(combat, "ResetAllAmmoToFull");

            managerType.GetMethod("UnbindParticipant", flags).Invoke(manager, new[] { participant });
            Invoke(health, "ResetHealth");
            Invoke(armor, "ClearEquipment");
            Invoke(combat, "RestoreAmmo", ammo);
            Assert.That(changes.ConvertAll(c => changeType.GetField("Kind").GetValue(c).ToString()),
                Is.EqualTo(new[] { "Health", "Armor", "Weapons", "Weapons", "Ammo", "Ammo" }));
            foreach (object change in changes)
            {
                Assert.That(changeType.GetField("Slot").GetValue(change), Is.EqualTo(7));
                Assert.That(changeType.GetField("RoundIndex").GetValue(change), Is.EqualTo(3));
                Assert.That(changeType.GetField("MatchTime").GetValue(change), Is.EqualTo(4.5d));
            }
            object dead = changeType.GetField("Health").GetValue(changes[0]);
            Assert.That(dead.GetType().GetField("IsDead").GetValue(dead), Is.True);
            Assert.That(changeType.GetField("HasBombSlot").GetValue(changes[2]), Is.True);
            Assert.That(changeType.GetField("PrimaryWeaponResourceId").GetValue(changes[3]), Is.Empty);
            object before = changeType.GetField("Ammo").GetValue(changes[4]);
            object after = changeType.GetField("Ammo").GetValue(changes[5]);
            Assert.That(ammoType.GetField("MagazineAmmo").GetValue(before), Is.EqualTo(1));
            Assert.That(ammoType.GetField("MagazineAmmo").GetValue(after), Is.EqualTo(10));
            Assert.That(ammoType.GetField("ReserveAmmo").GetValue(after), Is.EqualTo(45));
        }

        [Test]
        public void RespawnQueuePublishesChangesOnlyAndKeepsOrderWhenAnotherRequestLeaves()
        {
            Component zone = AddComponent(CreateObject("Zone"), "PlayerSpawnZone");
            Component CreateDeadActor(string name)
            {
                Component life = AddComponent(CreateObject(name), "PlayerLifeCtrl");
                life.GetType().GetField("_isDead", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(life, true);
                Invoke(life, "BindSpawnZone", zone);
                return life;
            }

            Component first = CreateDeadActor("First");
            Component second = CreateDeadActor("Second");
            var times = new List<float>();
            Action onScheduleChanged = () => times.Add(GetProperty<float>(second, "RespawnRemaining"));
            second.GetType().GetEvent("RespawnScheduleChanged").AddEventHandler(second, onScheduleChanged);
            Invoke(zone, "EnqueueRespawn", first, 12f);
            Invoke(zone, "EnqueueRespawn", second, 8f);
            Invoke(zone, "EnqueueRespawn", second, 8f);
            int order = (int)Invoke(zone, "GetRespawnQueueOrder", second);
            InvokeNonPublic(zone, "Update");
            Invoke(zone, "CancelRespawn", first);
            Invoke(zone, "EnqueueRespawn", first, 7f);
            Invoke(zone, "EnqueueRespawn", second, 4f);
            Assert.That(Invoke(zone, "GetRespawnQueueOrder", second), Is.EqualTo(order));
            Assert.That(Invoke(zone, "GetRespawnQueueOrder", first), Is.GreaterThan(order));
            Invoke(second, "SetAutoRespawn", false);
            Invoke(second, "SetAutoRespawn", false);
            Assert.That(times, Is.EqualTo(new[] { 8f, 4f, -1f }));
            Assert.That(Invoke(zone, "GetRespawnQueueOrder", second), Is.EqualTo(-1));
        }

        [Test]
        public void PossessedWeaponProgressIsRecordedOnController()
        {
            Component ownerInfo = CreatePlayer("Controller", out Component ownerScore, out Component ownerHealth);
            Component actorInfo = CreatePlayer("Possessed AI", out Component actorScore, out Component actorHealth);
            CreatePlayer("Victim", out Component unusedVictimScore, out Component victimHealth);
            object owner = CreateMatchParticipant(0, 0, "Controller", false, true,
                ownerInfo, ownerHealth);
            object actor = CreateMatchParticipant(1, 0, "Possessed AI", true, false,
                actorInfo, actorHealth);
            object request = CreateDamageRequest(victimHealth, 200f);
            SetProperty(request, "Instigator", actorInfo);
            SetProperty(request, "SourceId", "weapon.test.rifle");
            SetProperty(request, "SourceName", "测试步枪");
            SetProperty(request, "SourceIconId", "weapon.test.rifle.silhouette");
            SetProperty(request, "SourceWeaponCategory",
                Enum.Parse(GetRuntimeType("WeaponCategory"), "AssaultRifle"));
            SetProperty(request, "KillReasons",
                Enum.Parse(GetRuntimeType("DamageKillReason"), "Headshot"));
            SetProperty(request, "BaseHitScore", 20f);
            SetProperty(request, "KillBonus", 100f);

            object result = ApplyDamage(request);
            Assert.That(GetProperty(result, "Outcome").ToString(), Is.EqualTo("Kill"));

            MethodInfo recordProgress = GetRuntimeType("MatchManager").GetMethod(
                "RecordPossessedWeaponProgress", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(recordProgress, Is.Not.Null);
            recordProgress.Invoke(null, new[] { owner, actor, result, (object)140, true });

            System.Collections.IList statistics = (System.Collections.IList)Invoke(
                ownerScore, "CaptureWeaponStatistics");
            Assert.That(statistics.Count, Is.EqualTo(1));
            object weapon = statistics[0];
            Assert.That(weapon.GetType().GetField("WeaponId").GetValue(weapon),
                Is.EqualTo("weapon.test.rifle"));
            Assert.That((int)weapon.GetType().GetField("Score").GetValue(weapon),
                Is.EqualTo(GetProperty<int>(result, "AwardedScore") + 140));
            Assert.That((int)weapon.GetType().GetField("Kills").GetValue(weapon), Is.EqualTo(1));
            MethodInfo getKillReasonCount = weapon.GetType().GetMethod("GetKillReasonCount");
            object headshot = Enum.Parse(GetRuntimeType("DamageKillReason"), "Headshot");
            Assert.That((int)getKillReasonCount.Invoke(weapon, new[] { headshot }), Is.EqualTo(1));
        }

        [Test]
        public void EmptyInstigatorCanKillWithoutAwardingScore()
        {
            CreatePlayer("Victim", out Component victimScore, out Component victimHealth);
            object request = CreateDamageRequest(victimHealth, 0f);
            SetProperty(request, "KillBonus", 100f);
            SetProperty(request, "SourceId", "environment.fall");

            object result = InvokeStatic(
                GetRuntimeType("CombatDamage"),
                "Kill",
                new[] { GetRuntimeType("DamageRequest") },
                request);

            Assert.That(GetProperty(result, "Outcome").ToString(), Is.EqualTo("Kill"));
            Assert.That(GetProperty(result, "Instigator"), Is.Null);
            Assert.That(GetProperty<string>(result, "SourceId"), Is.EqualTo("environment.fall"));
            Assert.That(GetProperty<int>(result, "AwardedScore"), Is.Zero);
            Assert.That(GetProperty<int>(victimScore, "TotalScore"), Is.Zero);
        }

        [Test]
        public void SimpleDamageApiAcceptsEmptyInstigator()
        {
            CreatePlayer("Victim", out Component unusedScore, out Component victimHealth);
            object result = InvokeStatic(
                GetRuntimeType("CombatDamage"),
                "Apply",
                new[]
                {
                    GetRuntimeType("CharacterHealth"),
                    typeof(float),
                    GetRuntimeType("PlayerInfo")
                },
                victimHealth,
                15f,
                null);

            Assert.That(GetProperty(result, "Outcome").ToString(), Is.EqualTo("Hit"));
            Assert.That(GetProperty(result, "Instigator"), Is.Null);
            Assert.That(GetProperty<float>(result, "AppliedDamage"), Is.EqualTo(15f));
            Assert.That(GetProperty<float>(victimHealth, "CurrentHealth"), Is.EqualTo(85f));
        }

        [Test]
        public void SelfKillDoesNotAwardScore()
        {
            Component player = CreatePlayer("Player", out Component score, out Component health);
            object result = InvokeStatic(
                GetRuntimeType("CombatDamage"),
                "Kill",
                new[] { GetRuntimeType("CharacterHealth"), GetRuntimeType("PlayerInfo") },
                health,
                player);

            Assert.That(GetProperty(result, "Outcome").ToString(), Is.EqualTo("Kill"));
            Assert.That(GetProperty<int>(result, "AwardedScore"), Is.Zero);
            Assert.That(GetProperty<int>(score, "TotalScore"), Is.Zero);
        }

        [Test]
        public void BodyHitboxSuppliesDamageAndScoreFactors()
        {
            Component attacker = CreatePlayer("Attacker", out Component score, out Component unusedHealth);
            GameObject victim = CreatePlayerObject("Victim", out Component victimHealth);
            GameObject headObject = CreateObject("Head");
            headObject.transform.SetParent(victim.transform);
            Component hitbox = AddComponent(headObject, "BodyHitbox");
            SerializedObject serializedHitbox = new SerializedObject(hitbox);
            SerializedProperty bodyPart = serializedHitbox.FindProperty("_bodyPart");
            bodyPart.enumValueIndex = FindEnumIndex(bodyPart, "Head");
            serializedHitbox.FindProperty("_damageFactor").floatValue = 2f;
            serializedHitbox.FindProperty("_scoreFactor").floatValue = 3f;
            serializedHitbox.ApplyModifiedPropertiesWithoutUndo();
            InvokeNonPublic(hitbox, "OnValidate");

            object request = CreateDamageRequest(victimHealth, 20f);
            SetProperty(request, "Instigator", attacker);
            SetProperty(request, "BaseHitScore", 10f);
            object result = Invoke(
                hitbox,
                "ReceiveHit",
                new[] { GetRuntimeType("DamageRequest") },
                request);

            Assert.That(GetProperty(result, "Outcome").ToString(), Is.EqualTo("Hit"));
            Assert.That(GetProperty<bool>(result, "WasHeadshot"), Is.True);
            Assert.That(GetProperty<float>(result, "AppliedDamage"), Is.EqualTo(40f));
            Assert.That(GetProperty<int>(result, "AwardedScore"), Is.EqualTo(75));
            Assert.That(GetProperty<int>(score, "TotalScore"), Is.EqualTo(75));
        }

        [Test]
        public void BodyHitboxAllowsWeaponDamageFactorWithoutStackingHitboxFactor()
        {
            GameObject victim = CreatePlayerObject("Victim", out Component victimHealth);
            GameObject headObject = CreateObject("Head");
            headObject.transform.SetParent(victim.transform);
            Component hitbox = AddComponent(headObject, "BodyHitbox");
            SerializedObject serializedHitbox = new SerializedObject(hitbox);
            SerializedProperty bodyPart = serializedHitbox.FindProperty("_bodyPart");
            bodyPart.enumValueIndex = FindEnumIndex(bodyPart, "Head");
            serializedHitbox.FindProperty("_damageFactor").floatValue = 2f;
            serializedHitbox.ApplyModifiedPropertiesWithoutUndo();
            InvokeNonPublic(hitbox, "OnValidate");

            object request = CreateDamageRequest(victimHealth, 20f);
            object result = Invoke(
                hitbox,
                "ReceiveHit",
                new[] { GetRuntimeType("DamageRequest"), typeof(float) },
                request,
                1.5f);

            Assert.That(GetProperty<float>(result, "AppliedDamage"), Is.EqualTo(30f));
            Assert.That(GetProperty<float>(victimHealth, "CurrentHealth"), Is.EqualTo(70f));
        }

        [Test]
        public void CombatScoreOnDisableRemovesSubscription()
        {
            int subscriberCountBefore = GetDamageResolvedSubscriberCount();
            CreatePlayer("Player", out Component score, out Component unusedHealth);

            Assert.That(
                GetDamageResolvedSubscriberCount(),
                Is.EqualTo(subscriberCountBefore + 1));

            InvokeNonPublic(score, "OnDisable");
            UnityEngine.Object.DestroyImmediate(score);

            Assert.That(
                GetDamageResolvedSubscriberCount(),
                Is.EqualTo(subscriberCountBefore));
        }

        [Test]
        public void DamageResolvedCannotReenterSameTarget()
        {
            Component attacker = CreatePlayer("Attacker", out Component unusedScore, out Component unusedHealth);
            CreatePlayer("Victim", out Component victimScore, out Component victimHealth);
            object request = CreateDamageRequest(victimHealth, 10f);
            SetProperty(request, "Instigator", attacker);
            SetProperty(request, "BaseHitScore", 10f);

            object nestedResult = null;
            bool attemptedReentry = false;
            EventInfo damageResolved = GetDamageResolvedEvent();
            Delegate handler = CreateResultHandler(
                GetRuntimeType("DamageResult"),
                delegate
                {
                    if (attemptedReentry)
                    {
                        return;
                    }

                    attemptedReentry = true;
                    nestedResult = ApplyDamage(request);
                });
            damageResolved.AddEventHandler(null, handler);

            try
            {
                object result = ApplyDamage(request);

                Assert.That(GetProperty(result, "Outcome").ToString(), Is.EqualTo("Hit"));
                Assert.That(attemptedReentry, Is.True);
                Assert.That(nestedResult, Is.Not.Null);
                Assert.That(GetProperty(nestedResult, "Outcome").ToString(), Is.EqualTo("Ignored"));
                Assert.That(GetProperty<float>(victimHealth, "CurrentHealth"), Is.EqualTo(90f));
                Assert.That(GetProperty<int>(victimScore, "TotalScore"), Is.Zero);
            }
            finally
            {
                damageResolved.RemoveEventHandler(null, handler);
            }
        }

        private Component CreatePlayer(
            string playerName,
            out Component score,
            out Component health)
        {
            GameObject player = CreatePlayerObject(playerName, out health);
            Component info = player.GetComponent(GetRuntimeType("PlayerInfo"));
            score = AddComponent(player, "CombatScore");
            InvokeNonPublic(score, "Awake");
            InvokeNonPublic(score, "OnEnable");
            return info;
        }

        private GameObject CreatePlayerObject(string playerName, out Component health)
        {
            GameObject player = CreateObject(playerName);
            Component info = AddComponent(player, "PlayerInfo");
            Invoke(info, "SetPlayerName", playerName);
            health = AddComponent(player, "CharacterHealth");
            InvokeNonPublic(health, "Awake");
            return player;
        }

        private object CreateMatchParticipant(int slot, int team, string playerName,
            bool isAI, bool isLocalPlayer, Component info, Component health)
        {
            Type slotType = GetRuntimeType("MatchSlotConfig");
            object difficulty = Enum.Parse(GetRuntimeType("AIDifficulty"), "Normal");
            object slotConfig = Activator.CreateInstance(slotType, new object[]
            {
                slot, team, playerName, isAI, isLocalPlayer, string.Empty,
                difficulty, string.Empty, null
            });
            Type participantType = GetRuntimeType("MatchParticipant");
            ConstructorInfo constructor = participantType.GetConstructor(
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { slotType },
                null);
            Assert.That(constructor, Is.Not.Null);
            object participant = constructor.Invoke(new[] { slotConfig });
            MethodInfo bind = participantType.GetMethod(
                "Bind", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(bind, Is.Not.Null);
            bind.Invoke(participant, new object[] { info, health });
            return participant;
        }

        private GameObject CreateObject(string objectName)
        {
            GameObject createdObject = new GameObject(objectName);
            _createdObjects.Add(createdObject);
            return createdObject;
        }

        private Component AddComponent(GameObject target, string typeName)
        {
            return target.AddComponent(GetRuntimeType(typeName));
        }

        private object CreateDamageRequest(Component health, float damage)
        {
            return Activator.CreateInstance(GetRuntimeType("DamageRequest"), health, damage);
        }

        private object ApplyDamage(object request)
        {
            return InvokeStatic(
                GetRuntimeType("CombatDamage"),
                "Apply",
                new[] { GetRuntimeType("DamageRequest") },
                request);
        }

        private Type GetRuntimeType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Assembly-CSharp 中缺少类型: " + typeName);
            return type;
        }

        private T GetProperty<T>(object target, string propertyName)
        {
            return (T)GetProperty(target, propertyName);
        }

        private object GetProperty(object target, string propertyName)
        {
            PropertyInfo property = target.GetType().GetProperty(
                propertyName,
                BindingFlags.Instance | BindingFlags.Public);
            Assert.That(property, Is.Not.Null, target.GetType().Name + " 缺少属性: " + propertyName);
            return property.GetValue(target);
        }

        private void SetProperty(object target, string propertyName, object value)
        {
            PropertyInfo property = target.GetType().GetProperty(
                propertyName,
                BindingFlags.Instance | BindingFlags.Public);
            Assert.That(property, Is.Not.Null, target.GetType().Name + " 缺少属性: " + propertyName);
            property.SetValue(target, value);
        }

        private object Invoke(object target, string methodName, params object[] arguments)
        {
            return Invoke(target, methodName, GetArgumentTypes(arguments), arguments);
        }

        private object Invoke(
            object target,
            string methodName,
            Type[] parameterTypes,
            params object[] arguments)
        {
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.Public,
                null,
                parameterTypes,
                null);
            Assert.That(method, Is.Not.Null, target.GetType().Name + " 缺少方法: " + methodName);
            return method.Invoke(target, arguments);
        }

        private object InvokeNonPublic(object target, string methodName)
        {
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, target.GetType().Name + " 缺少非公开方法: " + methodName);
            return method.Invoke(target, null);
        }

        private object InvokeStatic(
            Type targetType,
            string methodName,
            Type[] parameterTypes,
            params object[] arguments)
        {
            MethodInfo method = targetType.GetMethod(
                methodName,
                BindingFlags.Static | BindingFlags.Public,
                null,
                parameterTypes,
                null);
            Assert.That(method, Is.Not.Null, targetType.Name + " 缺少静态方法: " + methodName);
            return method.Invoke(null, arguments);
        }

        private Type[] GetArgumentTypes(object[] arguments)
        {
            Type[] types = new Type[arguments.Length];
            for (int index = 0; index < arguments.Length; index++)
            {
                types[index] = arguments[index].GetType();
            }

            return types;
        }

        private int FindEnumIndex(SerializedProperty property, string enumName)
        {
            for (int index = 0; index < property.enumNames.Length; index++)
            {
                if (property.enumNames[index] == enumName)
                {
                    return index;
                }
            }

            Assert.Fail("枚举中缺少选项: " + enumName);
            return 0;
        }

        private EventInfo GetDamageResolvedEvent()
        {
            EventInfo damageResolved = GetRuntimeType("CombatDamage").GetEvent(
                "DamageResolved",
                BindingFlags.Public | BindingFlags.Static);
            Assert.That(damageResolved, Is.Not.Null, "CombatDamage 缺少 DamageResolved 事件");
            return damageResolved;
        }

        private int GetDamageResolvedSubscriberCount()
        {
            FieldInfo subscriptionsField = GetRuntimeType("GameplaySimulation").GetField(
                "DamageSubscriptions",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(subscriptionsField, Is.Not.Null, "无法读取按模拟域分发的伤害订阅。");
            System.Collections.ICollection subscriptions = subscriptionsField.GetValue(null) as System.Collections.ICollection;
            Assert.That(subscriptions, Is.Not.Null);
            return subscriptions.Count;
        }

        private Delegate CreateResultHandler(Type resultType, Action<object> callback)
        {
            MethodInfo factory = GetType().GetMethod(
                nameof(CreateResultHandlerGeneric),
                BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo genericFactory = factory.MakeGenericMethod(resultType);
            return (Delegate)genericFactory.Invoke(null, new object[] { callback });
        }

        private static Delegate CreateResultHandlerGeneric<TResult>(Action<object> callback)
        {
            Action<TResult> handler = delegate(TResult result)
            {
                callback(result);
            };
            return handler;
        }
    }
}
