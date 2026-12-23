using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class AccessoryReplayEquipmentTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<GameObject> _objects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject target in _objects)
            {
                if (target)
                {
                    UnityEngine.Object.DestroyImmediate(target);
                }
            }
            _objects.Clear();
        }

        [Test]
        public void RecorderFreezesAllEquipmentBeforeLaterControllerAndLoadoutChanges()
        {
            Component controller = CreateController(out GameObject actor);
            Component info = actor.AddComponent(RuntimeType("PlayerInfo"));
            Component health = actor.AddComponent(RuntimeType("CharacterHealth"));
            Component authority = actor.AddComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            object source = CreateEquipment();
            string expected = JsonUtility.ToJson(source);
            Call(controller, "ApplyEquipmentSnapshot", source);
            object participant = CreateParticipant(info, health);
            MethodInfo capture = RuntimeType("MatchReplayRecorder").GetMethod("CaptureActor",
                BindingFlags.Static | BindingFlags.NonPublic);
            object bootstrap = capture.Invoke(null, new[] { participant });

            Call(authority, "SetAuthority", Enum.Parse(RuntimeType("PlayerControlAuthority"), "AI"));
            Call(controller, "ApplyEquipmentSnapshot", CreateEmptyEquipment());
            Bindings(source).Clear();
            Hosts(source).Clear();

            object recorded = Field(bootstrap, "Accessories");
            Assert.That(JsonUtility.ToJson(recorded), Is.EqualTo(expected));
            Assert.That(Bindings(recorded).Count, Is.EqualTo(2));
            Assert.That(Hosts(recorded).Count, Is.EqualTo(4));
            Assert.That(Bindings(Call(controller, "CaptureEquipment")).Count, Is.Zero);
            object nextBootstrap = capture.Invoke(null, new[] { participant });
            Assert.That(Bindings(Field(nextBootstrap, "Accessories")).Count, Is.Zero);
            Bindings(recorded).Clear();
            Assert.That(Bindings(Field(nextBootstrap, "Accessories")).Count, Is.Zero);
        }

        [Test]
        public void BootstrapJsonPreservesGlobalMountSelectionsWithoutRecordingPersonalPositionOverrides()
        {
            object bootstrap = Activator.CreateInstance(RuntimeType("MatchReplayActorBootstrap"));
            Set(bootstrap, "Accessories", CreateEquipment());
            object restored = JsonUtility.FromJson(JsonUtility.ToJson(bootstrap), bootstrap.GetType());
            IList bindings = Bindings(Field(restored, "Accessories"));

            Assert.That(bindings.Count, Is.EqualTo(2));
            Assert.That(Field(bindings[0], "DefinitionResourceId"),
                Is.EqualTo(Field(bindings[1], "DefinitionResourceId")));
            Assert.That(Field(bindings[0], "BindingId"), Is.Not.EqualTo(Field(bindings[1], "BindingId")));
            Assert.That(Field(bindings[0], "MountId"), Is.Null.Or.Empty);
            Assert.That(Field(bindings[1], "MountId"), Is.EqualTo("shared-weapon-slot"));
            Assert.That(JsonUtility.ToJson(restored), Does.Not.Contain("\"Mount\""));
            Assert.That(JsonUtility.ToJson(restored), Does.Not.Contain("_position"));
            Assert.That(Hosts(Field(restored, "Accessories")).Count, Is.EqualTo(4));
            IList character = (IList)Call(Field(restored, "Accessories"), "GetEffectiveBindings",
                "m1911");
            Assert.That(character.Count, Is.EqualTo(1));
            Assert.That(Field(character[0], "BindingId"), Is.EqualTo("手枪专用"));
            IList empty = (IList)Call(Field(restored, "Accessories"), "GetEffectiveBindings",
                "pdw90");
            Assert.That(empty.Count, Is.Zero);
        }

        [Test]
        public void LegacyReplayEquipmentDiscardsPositionOverridesWhileKeepingItsGlobalMountSelection()
        {
            Component controller = CreateController(out GameObject actor);
            string json = JsonUtility.ToJson(CreateEquipment());
            json = json.Replace("\"MountId\":\"shared-weapon-slot\"",
                "\"MountId\":\"shared-weapon-slot\",\"Mount\":{\"_position\":{\"x\":21,\"y\":22,\"z\":23}}");

            ApplyReplayOperation(actor, json);

            object captured = Call(controller, "CaptureEquipment");
            Assert.That(Field(Bindings(captured)[1], "MountId"), Is.EqualTo("shared-weapon-slot"));
            Assert.That(JsonUtility.ToJson(captured), Does.Not.Contain("\"Mount\""));
            Assert.That(JsonUtility.ToJson(captured), Does.Not.Contain("_position"));
        }

        [Test]
        public void LegacyReplayOperationCannotTurnBodyAndWearEquipmentIntoWeaponCharms()
        {
            Component controller = CreateController(out GameObject actor);
            string cord = "{\"BindingId\":\"cord\",\"DefinitionResourceId\":\"character.accessory.c4_pocket.data\",\"Target\":2,\"MountId\":\"7bd8d23dfe124da29fc826f4a9b5fa96\"}";
            string body = "{\"BindingId\":\"body\",\"DefinitionResourceId\":\"character.accessory.guitar.data\",\"Target\":1}";
            string wear = "{\"BindingId\":\"wear\",\"DefinitionResourceId\":\"character.accessory.medallion.data\",\"Target\":2,\"MountId\":\"1aa0e15ef3454f8e915edb837e4f6470\"}";
            string json = "{\"Bindings\":[" + body + "," + wear + "," + cord + "],\"Hosts\":[{\"Target\":1,\"HostId\":\"character.anbi\",\"Bindings\":[" + body + "]},{\"Target\":2,\"HostId\":\"m1911\",\"Bindings\":[]}]}";

            ApplyReplayOperation(actor, json);

            object captured = Call(controller, "CaptureEquipment");
            Assert.That(Bindings(captured).Count, Is.EqualTo(1));
            Assert.That(Field(Bindings(captured)[0], "BindingId"), Is.EqualTo("cord"));
            Assert.That(Hosts(captured).Count, Is.EqualTo(1));
            Assert.That((IList)Call(captured, "GetEffectiveBindings", "m1911"), Is.Empty);
            string upgraded = JsonUtility.ToJson(captured);
            ApplyReplayOperation(actor, upgraded);
            Assert.That(JsonUtility.ToJson(Call(controller, "CaptureEquipment")), Is.EqualTo(upgraded));
        }

        [Test]
        public void CompactOperationJsonReplaysEquipClearAndRestoreInRecordedOrder()
        {
            Component controller = CreateController(out GameObject actor);
            object first = CreateEquipment();
            object last = CreateEquipment();
            Set(Bindings(last)[0], "BindingId", "归还后再次附身_武器");
            object[] equipment = { first, CreateEmptyEquipment(), last };
            string[] snapshots = new string[equipment.Length];
            IList stream = (IList)Activator.CreateInstance(RuntimeType("MatchReplayInstructionStream"));
            for (int index = 0; index < equipment.Length; index++)
            {
                snapshots[index] = JsonUtility.ToJson(equipment[index]);
                stream.Add(CreateEquipmentInstruction(snapshots[index], index));
            }
            IList restored = (IList)JsonUtility.FromJson(JsonUtility.ToJson(stream), stream.GetType());

            for (int index = 0; index < equipment.Length; index++)
            {
                object operation = Field(restored[index], "Operation");
                string payload = (string)Field(operation, "StringValue");
                Assert.That(payload, Is.EqualTo(snapshots[index]));
                ApplyReplayOperation(actor, payload);
                Assert.That(JsonUtility.ToJson(Call(controller, "CaptureEquipment")), Is.EqualTo(snapshots[index]));
            }
            Assert.That(Bindings(Call(controller, "CaptureEquipment")).Count, Is.EqualTo(2));
        }

        [TestCase("empty")]
        [TestCase("duplicate")]
        [TestCase("empty_binding")]
        public void CorruptRecordedEquipmentCannotReplaceTheLastValidSnapshot(string failure)
        {
            Component controller = CreateController(out GameObject actor);
            object equipment = CreateEquipment();
            Call(controller, "ApplyEquipmentSnapshot", equipment);
            string expected = JsonUtility.ToJson(Call(controller, "CaptureEquipment"));
            string payload = string.Empty;
            if (failure == "duplicate")
            {
                Set(Bindings(equipment)[1], "BindingId", Field(Bindings(equipment)[0], "BindingId"));
                payload = JsonUtility.ToJson(equipment);
            }
            else if (failure == "empty_binding")
            {
                Set(Bindings(equipment)[0], "DefinitionResourceId", " ");
                payload = JsonUtility.ToJson(equipment);
            }

            TargetInvocationException exception = Assert.Throws<TargetInvocationException>(
                () => ApplyReplayOperation(actor, payload));
            Assert.That(exception.InnerException, Is.InstanceOf<InvalidOperationException>());
            Assert.That(JsonUtility.ToJson(Call(controller, "CaptureEquipment")), Is.EqualTo(expected));
        }

        private Component CreateController(out GameObject actor)
        {
            actor = new GameObject("回放装扮快照测试");
            actor.SetActive(false);
            _objects.Add(actor);
            return actor.AddComponent(RuntimeType("WeaponAccessoryCtrl"));
        }

        private static object CreateParticipant(Component info, Component health)
        {
            object slot = Activator.CreateInstance(RuntimeType("MatchSlotConfig"));
            object participant = Activator.CreateInstance(RuntimeType("MatchParticipant"),
                Private, null, new[] { slot }, null);
            participant.GetType().GetMethod("Bind", Private).Invoke(participant, new object[] { info, health });
            return participant;
        }

        private static object CreateEmptyEquipment()
        {
            return Activator.CreateInstance(RuntimeType("AccountAccessoryData"));
        }

        private static object CreateEquipment()
        {
            object data = CreateEmptyEquipment();
            object first = Activator.CreateInstance(RuntimeType("AccessoryEquipmentData"));
            Set(first, "BindingId", "挂件_默认");
            Set(first, "DefinitionResourceId", "character.accessory.medallion.data");
            Bindings(data).Add(first);
            object second = Activator.CreateInstance(RuntimeType("AccessoryEquipmentData"));
            Set(second, "BindingId", "挂件_武器");
            Set(second, "DefinitionResourceId", "character.accessory.medallion.data");
            Set(second, "MountId", "shared-weapon-slot");
            Bindings(data).Add(second);
            object character = CreateHost("m1911");
            object characterBinding = Call(first, "Clone");
            Set(characterBinding, "BindingId", "手枪专用");
            Bindings(character).Add(characterBinding);
            Hosts(data).Add(character);
            object weapon = CreateHost("ak");
            Bindings(weapon).Add(Call(second, "Clone"));
            Hosts(data).Add(weapon);
            Hosts(data).Add(CreateHost("as-val"));
            Hosts(data).Add(CreateHost("pdw90"));
            return data;
        }

        private static object CreateHost(string hostId)
        {
            object host = Activator.CreateInstance(RuntimeType("AccessoryHostEquipmentData"));
            Set(host, "HostId", hostId);
            return host;
        }

        private static object CreateEquipmentInstruction(string json, int index)
        {
            object instruction = Activator.CreateInstance(RuntimeType("MatchReplayInstruction"));
            Set(instruction, "Kind", Enum.Parse(RuntimeType("MatchReplayInstructionKind"), "Operation"));
            Set(instruction, "ActorSlot", 3);
            object stamp = Activator.CreateInstance(RuntimeType("MatchReplayTimestamp"));
            Set(stamp, "MatchTime", 7d + index);
            Set(stamp, "RoundIndex", 2);
            Set(stamp, "RoundTime", 1d + index);
            Set(stamp, "Sequence", 50L + index);
            Set(instruction, "Stamp", stamp);
            object operation = Activator.CreateInstance(RuntimeType("GameplayOperation"));
            Set(operation, "Kind", Enum.Parse(RuntimeType("GameplayOperationKind"), "AccessoryEquipment"));
            Set(operation, "StringValue", json);
            Set(instruction, "Operation", operation);
            return instruction;
        }

        private static void ApplyReplayOperation(GameObject actor, string json)
        {
            RuntimeType("MatchInputReplayRunner").GetMethod("ApplyAccessoryEquipment",
                BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { actor, json });
        }

        private static IList Bindings(object data)
        {
            return (IList)Field(data, "Bindings");
        }

        private static IList Hosts(object data)
        {
            return (IList)Field(data, "Hosts");
        }

        private static object Call(object target, string name, params object[] arguments)
        {
            return target.GetType().GetMethod(name).Invoke(target, arguments);
        }

        private static object Field(object target, string name)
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
                if (type != null)
                {
                    return type;
                }
            }
            throw new InvalidOperationException("找不到运行时类型：" + name);
        }
    }
}
