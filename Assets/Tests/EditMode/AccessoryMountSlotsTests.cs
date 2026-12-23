using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class AccessoryMountSlotsTests
    {
        private readonly List<ScriptableObject> _objects = new List<ScriptableObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (ScriptableObject asset in _objects)
            {
                UnityEngine.Object.DestroyImmediate(asset);
            }
            _objects.Clear();
        }

        [Test]
        public void AddedPointsHaveUniquePersistentIdsAndIndependentPoses()
        {
            ScriptableObject settings = CreateSettings();
            int baseline = Slots(settings).Count;
            object first = Invoke(settings, "AddSlot", "左侧穿绳点");
            object second = Invoke(settings, "AddSlot", " 右侧穿绳点 ");
            string firstId = Read<string>(first, "Id");
            string secondId = Read<string>(second, "Id");
            Assert.That(Guid.TryParseExact(firstId, "N", out _), Is.True);
            Assert.That(Guid.TryParseExact(secondId, "N", out _), Is.True);
            Assert.That(firstId, Is.Not.EqualTo(secondId));
            Invoke(Read<object>(second, "Point"), "SetPose", Vector3.one * 0.3f, Vector3.up * 15f);
            ScriptableObject restored = Clone(settings);
            object saved = Invoke(restored, "FindSlot", secondId);
            Assert.That(Slots(restored).Count, Is.EqualTo(baseline + 2));
            Assert.That(Read<string>(saved, "DisplayName"), Is.EqualTo("右侧穿绳点"));
            Assert.That(Read<Vector3>(Read<object>(saved, "Point"), "Position"), Is.EqualTo(Vector3.one * 0.3f));
            Assert.That(Invoke(restored, "FindSlot", firstId), Is.Not.Null);
            Assert.That(Read<Vector3>(Read<object>(first, "Point"), "Position"), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void RemovingEveryPointDoesNotRestoreDefaultsOnAccessOrReload()
        {
            ScriptableObject settings = CreateSettings();
            List<string> ids = new List<string>();
            foreach (object slot in Slots(settings))
            {
                ids.Add(Read<string>(slot, "Id"));
            }
            foreach (string id in ids)
            {
                Assert.That(Invoke(settings, "RemoveSlot", id), Is.True);
                Assert.That(Invoke(settings, "RemoveSlot", id), Is.False);
            }
            Assert.That(Slots(settings), Is.Empty);
            Assert.That(Invoke(settings, "GetPoint"), Is.Null);
            ScriptableObject restored = Clone(settings);
            Assert.That(Slots(restored), Is.Empty);
            Invoke(restored, "AddSlot", "新穿绳点");
            Assert.That(Slots(restored).Count, Is.EqualTo(1));
        }

        [TestCase("missing")]
        [TestCase("removed")]
        [TestCase("invalid-point")]
        [TestCase("whitespace")]
        public void ExplicitMountIdNeverFallsBackToAnotherPoint(string invalid)
        {
            ScriptableObject settings = CreateSettings();
            object slot = Invoke(settings, "AddSlot", "指定点");
            string id = Read<string>(slot, "Id");
            switch (invalid)
            {
                case "missing": id = "unknown"; break;
                case "removed": Invoke(settings, "RemoveSlot", id); break;
                case "invalid-point": SetPrivate(Read<object>(slot, "Point"), "_position", Vector3.one * float.NaN); break;
                case "whitespace": id = " "; break;
            }
            Assert.That(ResolveMount(settings, id, null), Is.Null);
        }

        [Test]
        public void ResolvingMountReadsLatestSharedPointAndReturnsIndependentSnapshot()
        {
            ScriptableObject settings = CreateSettings();
            object slot = Invoke(settings, "AddSlot", "侧面");
            object shared = Read<object>(slot, "Point");
            Invoke(shared, "SetPose", Vector3.one * 0.27f, Vector3.up * 19f);
            string id = Read<string>(slot, "Id");
            object point = ResolveMount(settings, id, null);
            Assert.That(Read<Vector3>(point, "Position"), Is.EqualTo(Vector3.one * 0.27f));
            Assert.That(point, Is.Not.SameAs(shared));
            Invoke(shared, "SetPose", Vector3.zero, Vector3.zero);
            Assert.That(Read<Vector3>(point, "Position"), Is.EqualTo(Vector3.one * 0.27f));
            Assert.That(Read<Vector3>(ResolveMount(settings, id, null), "Position"), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void WeaponHostsPersistIndependentPointsListsDimensionsAndScales()
        {
            ScriptableObject settings = CreateSettings();
            object slot = Invoke(settings, "AddSlot", "共用穿绳点");
            string id = Read<string>(slot, "Id");
            object point = Invoke(Read<object>(slot, "Point"), "Clone");
            Invoke(point, "SetPose", Vector3.one * 0.25f, Vector3.up * 47f);
            Invoke(point, "SetCordDimensions", 0.09f, 0.002f);
            Invoke(point, "SetAccessoryScale", 1.7f);
            Assert.That(Invoke(settings, "SaveHostPoint", "ak", id, point), Is.True);
            Invoke(point, "SetPose", Vector3.one * -0.13f, Vector3.up * -31f);
            Invoke(point, "SetCordDimensions", 0.045f, 0.001f);
            Assert.That(Invoke(settings, "SaveHostPoint", "m1911", id, point), Is.True);
            object extra = Invoke(settings, "AddHostSlot", "m1911", "手枪独立穿绳点");
            string extraId = Read<string>(extra, "Id");
            Assert.That(Invoke(settings, "RemoveHostSlot", "m1911", id), Is.True);
            ScriptableObject loaded = Clone(settings);
            object ak = Read<object>(Invoke(loaded, "FindHostSlot", "ak", id), "Point");
            Assert.That(Read<Vector3>(ak, "Position"), Is.EqualTo(Vector3.one * 0.25f));
            Assert.That(Read<float>(ak, "CordLength"), Is.EqualTo(0.09f));
            Assert.That(Read<float>(ak, "AccessoryScale"), Is.EqualTo(1.7f));
            Assert.That(Invoke(loaded, "FindHostSlot", "ak", extraId), Is.Null);
            Assert.That(Invoke(loaded, "FindHostSlot", "m1911", extraId), Is.Not.Null);
            Assert.That(Invoke(loaded, "FindHostSlot", "m1911", id), Is.Null);
            Assert.That(Invoke(loaded, "HasHostSettings", "pdw90"), Is.False);
            Assert.That(Read<Vector3>(ResolveMount(loaded, id, "pdw90"), "Position"), Is.EqualTo(Vector3.zero));
            Assert.That(ResolveMount(loaded, id, "m1911"), Is.Null);
            Assert.That(ResolveMount(loaded, id, "ak"), Is.Not.SameAs(ak));
        }

        private ScriptableObject CreateSettings()
        {
            ScriptableObject settings = ScriptableObject.CreateInstance(FindType("AccessoryMountSettingsSO"));
            _objects.Add(settings);
            return settings;
        }

        private ScriptableObject Clone(ScriptableObject source)
        {
            ScriptableObject restored = CreateSettings();
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(source), restored);
            return restored;
        }

        private static object ResolveMount(object settings, string id, string hostId)
        {
            return FindType("AccessoryDisplayCtrl").GetMethod("ResolveMount", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { settings, id, hostId });
        }

        private static IList Slots(object settings)
        {
            return (IList)Read<object>(settings, "Slots");
        }

        private static T Read<T>(object target, string property)
        {
            return (T)target.GetType().GetProperty(property).GetValue(target);
        }

        private static void SetPrivate(object target, string field, object value)
        {
            target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        private static object Invoke(object target, string method, params object[] arguments)
        {
            return target.GetType().GetMethod(method).Invoke(target, arguments);
        }

        private static Type FindType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, name);
            return type;
        }
    }
}
