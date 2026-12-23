using System;
using System.Linq.Expressions;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class BombInteractionOwnershipTests
    {
        private GameObject _rulesObject;
        private GameObject _bombObject;
        private GameObject _siteObject;
        private GameObject _attackerObject;
        private GameObject _defenderAObject;
        private GameObject _defenderBObject;

        [TearDown]
        public void TearDown()
        {
            if (_rulesObject)
            {
                SetField(_rulesObject.GetComponent(GetRuntimeType("BombRules")),
                    "_bomb", null);
            }
            if (_rulesObject) UnityEngine.Object.DestroyImmediate(_rulesObject);
            if (_bombObject) UnityEngine.Object.DestroyImmediate(_bombObject);
            if (_siteObject) UnityEngine.Object.DestroyImmediate(_siteObject);
            if (_attackerObject) UnityEngine.Object.DestroyImmediate(_attackerObject);
            if (_defenderAObject) UnityEngine.Object.DestroyImmediate(_defenderAObject);
            if (_defenderBObject) UnityEngine.Object.DestroyImmediate(_defenderBObject);
        }

        [Test]
        public void DefuseClaim_IsExclusive_AndReleaseAllowsFreshClaim()
        {
            object rules = PreparePlantedBomb(out object defenderA, out object defenderB);
            Type rulesType = rules.GetType();
            MethodInfo claim = rulesType.GetMethod("TryClaimDefuse");
            MethodInfo release = rulesType.GetMethod("ReleaseDefuser");
            MethodInfo defuse = rulesType.GetMethod("TryDefuse");
            PropertyInfo activeDefuser = rulesType.GetProperty("ActiveDefuser");

            Assert.That(claim.Invoke(rules, new[] { defenderA }), Is.True);
            Assert.That(activeDefuser.GetValue(rules), Is.SameAs(defenderA));
            Assert.That(claim.Invoke(rules, new[] { defenderB }), Is.False);
            Assert.That(defuse.Invoke(rules, new[] { defenderB }), Is.False);

            release.Invoke(rules, new[] { defenderA });
            Assert.That(activeDefuser.GetValue(rules), Is.Null);
            Assert.That(claim.Invoke(rules, new[] { defenderB }), Is.True);
            Assert.That(defuse.Invoke(rules, new[] { defenderA }), Is.False);
            Assert.That(defuse.Invoke(rules, new[] { defenderB }), Is.True);
            Assert.That(activeDefuser.GetValue(rules), Is.Null);
        }

        [Test]
        public void DroppedMarkerState_OnlyBeginsAfterActualDrop()
        {
            _bombObject = new GameObject("BombTest");
            _bombObject.AddComponent<BoxCollider>();
            object bomb = _bombObject.AddComponent(GetRuntimeType("BombEntity"));
            SetField(bomb, "_rigidbody", _bombObject.GetComponent<Rigidbody>());
            _attackerObject = new GameObject("AttackerTest");
            object attacker = _attackerObject.AddComponent(GetRuntimeType("PlayerInfo"));
            Type bombType = bomb.GetType();
            PropertyInfo hasBeenDropped = bombType.GetProperty("HasBeenDropped");

            Assert.That(hasBeenDropped.GetValue(bomb), Is.False);
            Assert.That(bombType.GetMethod("TryPickUp").Invoke(bomb,
                new[] { attacker }), Is.True);
            Assert.That(hasBeenDropped.GetValue(bomb), Is.False);
            Assert.That(bombType.GetMethod("TryDrop", new[] { typeof(Vector3) })
                .Invoke(bomb, new object[] { Vector3.zero }), Is.True);
            Assert.That(hasBeenDropped.GetValue(bomb), Is.True);
            Assert.That(bombType.GetProperty("State").GetValue(bomb).ToString(),
                Is.EqualTo("OnGround"));
        }

        private object PreparePlantedBomb(out object defenderA, out object defenderB)
        {
            Type rulesType = GetRuntimeType("BombRules");
            Type bombType = GetRuntimeType("BombEntity");
            Type siteType = GetRuntimeType("BombSite");
            Type playerType = GetRuntimeType("PlayerInfo");

            _rulesObject = new GameObject("BombRulesTest");
            object rules = _rulesObject.AddComponent(rulesType);
            _bombObject = new GameObject("BombTest");
            _bombObject.AddComponent<BoxCollider>();
            object bomb = _bombObject.AddComponent(bombType);
            _siteObject = new GameObject("BombSiteTest");
            _siteObject.AddComponent<SphereCollider>();
            object site = _siteObject.AddComponent(siteType);
            _attackerObject = CreatePlayer("AttackerTest", playerType, out object attacker);
            _defenderAObject = CreatePlayer("DefenderATest", playerType, out defenderA);
            _defenderBObject = CreatePlayer("DefenderBTest", playerType, out defenderB);

            Assert.That(bombType.GetMethod("TryPickUp").Invoke(bomb,
                new[] { attacker }), Is.True);
            MethodInfo plant = bombType.GetMethod("TryPlant",
                new[] { playerType, siteType, typeof(Vector3), typeof(float) });
            Assert.That(plant.Invoke(bomb,
                new object[] { attacker, site, Vector3.zero, 40f }), Is.True);

            Type resolverType = typeof(Func<,>).MakeGenericType(playerType, typeof(int));
            ParameterExpression playerParameter = Expression.Parameter(playerType);
            Delegate resolver = Expression.Lambda(resolverType,
                Expression.Constant(1), playerParameter).Compile();
            SetField(rules, "_teamResolver", resolver);
            SetField(rules, "_bomb", bomb);
            SetField(rules, "_roundActive", true);
            return rules;
        }

        private static GameObject CreatePlayer(string name, Type playerType, out object info)
        {
            GameObject player = new GameObject(name);
            info = player.AddComponent(playerType);
            player.AddComponent(GetRuntimeType("CharacterHealth"));
            return player;
        }

        private static void SetField(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(
                name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(field, Is.Not.Null, "找不到运行时字段：" + name);
            field.SetValue(target, value);
        }

        private static Type GetRuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Assembly-CSharp 中缺少类型：" + name);
            return type;
        }
    }
}
