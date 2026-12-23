using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class MatchReplayInstructionStreamTests
    {
        [Test]
        public void Window_ExcludesLongMatchHistoryAndRemapsBootstraps()
        {
            IList stream = CreateStream();
            for (int i = 0; i < 10; i++)
            {
                stream.Add(CreateInstruction("Step", i, i));
            }
            stream.Add(CreateInstruction("Bootstrap", 10, 10));
            stream.Add(CreateInstruction("Step", 11, 11));
            stream.Add(CreateInstruction("Step", 12, 12));
            object secondBootstrap = CreateInstruction("Bootstrap", 13, 13);
            Set(secondBootstrap, "BootstrapIndex", 8);
            stream.Add(secondBootstrap);
            stream.Add(CreateInstruction("Step", 14, 14));
            stream.Add(CreateInstruction("Step", 15, 15));

            object window = stream.GetType().GetMethod("CreateWindow").Invoke(stream,
                new object[]
                {
                    10,
                    987654.123456789d + 14d / 60d,
                    new Dictionary<int, int> { { 2, 0 }, { 8, 1 } }
                });
            IList values = (IList)window;
            Assert.That(values.Count, Is.EqualTo(5));
            Assert.That((long)Field(Field(values[0], "Stamp"), "Sequence"), Is.EqualTo(10));
            Assert.That((int)Field(values[0], "BootstrapIndex"), Is.Zero);
            Assert.That((int)Field(values[3], "BootstrapIndex"), Is.EqualTo(1));
            Assert.That((long)Field(Field(values[4], "Stamp"), "Sequence"), Is.EqualTo(14));
        }

        [Test]
        public void WindowPreservesEveryInstructionAndSequenceGapAfterSkippedBootstrap()
        {
            IList stream = CreateStream();
            string[] kinds = { "Bootstrap", "Step", "Operation", "AsyncContinuation", "Lifecycle", "Step" };
            for (int i = 0; i < kinds.Length; i++) stream.Add(CreateInstruction(kinds[i], i, 400 + i));
            IList window = (IList)stream.GetType().GetMethod("CreateWindow").Invoke(stream,
                new object[] { 0, double.MaxValue, new Dictionary<int, int>() });
            IList restored = (IList)JsonUtility.FromJson(JsonUtility.ToJson(window), window.GetType());
            Assert.That(restored.Count, Is.EqualTo(kinds.Length - 1));
            for (int i = 0; i < restored.Count; i++)
                Assert.That(JsonUtility.ToJson(restored[i]), Is.EqualTo(JsonUtility.ToJson(stream[i + 1])));
            stream.Clear();
            Assert.That(JsonUtility.ToJson(restored), Is.EqualTo(JsonUtility.ToJson(window)));
        }

        [Test]
        public void WindowCopiesCompactRecordsWithoutPerStepObjectAllocations()
        {
            IList stream = CreateStream();
            object step = CreateInstruction("Step", 0, 0);
            for (int i = 0; i < 30000; i++)
            {
                object stamp = Field(step, "Stamp");
                Set(stamp, "Sequence", (long)i);
                Set(step, "Stamp", stamp);
                stream.Add(step);
            }
            MethodInfo createWindow = stream.GetType().GetMethod("CreateWindow");
            createWindow.Invoke(stream, new object[] { 0, double.MaxValue, null });
            long before = GC.GetAllocatedBytesForCurrentThread();
            System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();
            IList window = (IList)createWindow.Invoke(stream, new object[] { 0, double.MaxValue, null });
            timer.Stop();
            long compactBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            long compactTicks = timer.ElapsedTicks;
            before = GC.GetAllocatedBytesForCurrentThread();
            timer.Restart();
            IList baseline = CreateStream();
            for (int i = 0; i < stream.Count; i++) baseline.Add(stream[i]);
            timer.Stop();
            long decodedBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            TestContext.WriteLine("window_records=" + window.Count + "; compact_bytes=" + compactBytes +
                "; decoded_bytes=" + decodedBytes + "; compact_ms=" +
                compactTicks * 1000d / System.Diagnostics.Stopwatch.Frequency + "; decoded_ms=" + timer.Elapsed.TotalMilliseconds);
            Assert.That(window.Count, Is.EqualTo(baseline.Count));
            Assert.That(JsonUtility.ToJson(window[window.Count - 1]),
                Is.EqualTo(JsonUtility.ToJson(baseline[baseline.Count - 1])));
            if (decodedBytes > 0) Assert.That(compactBytes, Is.LessThan(decodedBytes / 2));
        }

        [Test]
        public void CompactStream_RoundTripsEveryInstructionKindWithoutClockOrSequenceLoss()
        {
            IList stream = CreateStream();
            string[] kinds = { "Bootstrap", "Step", "Operation", "AsyncContinuation", "Lifecycle", "Step" };
            object[] original = new object[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
            {
                original[i] = CreateInstruction(kinds[i], i, long.MaxValue - 100 + i);
                stream.Add(original[i]);
            }
            IList restored = (IList)JsonUtility.FromJson(JsonUtility.ToJson(stream), stream.GetType());
            Assert.That(restored.Count, Is.EqualTo(original.Length));
            for (int i = 0; i < original.Length; i++)
            {
                Assert.That(JsonUtility.ToJson(restored[i]), Is.EqualTo(JsonUtility.ToJson(original[i])), "instruction=" + i);
                object expectedStamp = Field(original[i], "Stamp");
                object actualStamp = Field(restored[i], "Stamp");
                Assert.That((long)Field(actualStamp, "Sequence"), Is.EqualTo((long)Field(expectedStamp, "Sequence")));
                Assert.That(BitConverter.DoubleToInt64Bits((double)Field(actualStamp, "MatchTime")),
                    Is.EqualTo(BitConverter.DoubleToInt64Bits((double)Field(expectedStamp, "MatchTime"))));
                Assert.That(BitConverter.DoubleToInt64Bits((double)Field(actualStamp, "RoundTime")),
                    Is.EqualTo(BitConverter.DoubleToInt64Bits((double)Field(expectedStamp, "RoundTime"))));
                Assert.That(BitConverter.DoubleToInt64Bits((double)Field(Field(restored[i], "Step"), "Time")),
                    Is.EqualTo(BitConverter.DoubleToInt64Bits((double)Field(Field(original[i], "Step"), "Time"))));
                Assert.That(BitConverter.DoubleToInt64Bits((double)Field(Field(restored[i], "Step"), "UnscaledTime")),
                    Is.EqualTo(BitConverter.DoubleToInt64Bits((double)Field(Field(original[i], "Step"), "UnscaledTime"))));
            }
        }

        [Test]
        public void CompactStream_PreservesEveryClockBitAcrossJsonIncludingAdjacentValuesAndSignedZero()
        {
            long[] bits =
            {
                0L,
                long.MinValue,
                1L,
                long.MinValue + 1L,
                0x0010000000000000L,
                0x3ff0000000000000L,
                0x3ff0000000000001L,
                0x7fefffffffffffffL,
                unchecked((long)0xffefffffffffffffUL),
                0x7ff0000000000000L,
                unchecked((long)0xfff0000000000000UL),
                0x7ff8000000000123L
            };
            IList stream = CreateStream();
            for (int i = 0; i < bits.Length; i++)
            {
                object instruction = CreateInstruction("Step", 0, i);
                object stamp = Field(instruction, "Stamp");
                Set(stamp, "MatchTime", BitConverter.Int64BitsToDouble(bits[i]));
                Set(stamp, "RoundTime", BitConverter.Int64BitsToDouble(bits[(i + 1) % bits.Length]));
                Set(instruction, "Stamp", stamp);
                object clock = Field(instruction, "Step");
                Set(clock, "Time", BitConverter.Int64BitsToDouble(bits[(i + 2) % bits.Length]));
                Set(clock, "UnscaledTime", BitConverter.Int64BitsToDouble(bits[(i + 3) % bits.Length]));
                stream.Add(instruction);
            }
            IList restored = (IList)JsonUtility.FromJson(JsonUtility.ToJson(stream), stream.GetType());
            for (int i = 0; i < bits.Length; i++)
            {
                object instruction = restored[i];
                object stamp = Field(instruction, "Stamp");
                object clock = Field(instruction, "Step");
                Assert.That(BitConverter.DoubleToInt64Bits((double)Field(stamp, "MatchTime")), Is.EqualTo(bits[i]));
                Assert.That(BitConverter.DoubleToInt64Bits((double)Field(stamp, "RoundTime")),
                    Is.EqualTo(bits[(i + 1) % bits.Length]));
                Assert.That(BitConverter.DoubleToInt64Bits((double)Field(clock, "Time")),
                    Is.EqualTo(bits[(i + 2) % bits.Length]));
                Assert.That(BitConverter.DoubleToInt64Bits((double)Field(clock, "UnscaledTime")),
                    Is.EqualTo(bits[(i + 3) % bits.Length]));
            }
        }

        [Test]
        public void CompactStream_SnapshotAndListEditsPreserveIndependentPayloadsAndNonconsecutiveSequences()
        {
            IList stream = CreateStream();
            object first = CreateInstruction("Operation", 0, 19);
            object second = CreateInstruction("Lifecycle", 0, 70);
            stream.Add(first);
            stream.Add(second);
            IList snapshot = (IList)stream.GetType().GetMethod("CreateSnapshot").Invoke(stream, null);
            string expected = JsonUtility.ToJson(snapshot);
            object decoded = stream[0];
            object protection = Field(Field(decoded, "Operation"), "Protection");
            protection.GetType().GetField("RemainingTime").SetValue(protection, 999f);
            object inserted = CreateInstruction("Step", 1, -31);
            stream.Insert(1, inserted);
            Assert.That((long)Field(Field(stream[1], "Stamp"), "Sequence"), Is.EqualTo(-31));
            Assert.That((long)Field(Field(stream[2], "Stamp"), "Sequence"), Is.EqualTo(70));
            stream[0] = CreateInstruction("AsyncContinuation", 2, 1L << 56);
            Assert.That((long)Field(Field(stream[0], "Stamp"), "Sequence"), Is.EqualTo(1L << 56));
            stream.RemoveAt(1);
            Assert.That(stream.Count, Is.EqualTo(2));
            stream.Clear();
            Assert.That(stream.Count, Is.Zero);
            Assert.That(JsonUtility.ToJson(snapshot), Is.EqualTo(expected));
            Assert.That((float)Field(Field(Field(snapshot[0], "Operation"), "Protection"), "RemainingTime"), Is.EqualTo(1.75f));
            IList restored = (IList)JsonUtility.FromJson(JsonUtility.ToJson(snapshot), snapshot.GetType());
            restored.Add(CreateInstruction("Step", 4, 99999999));
            Assert.That(restored.Count, Is.EqualTo(3));
            Assert.That((long)Field(Field(restored[2], "Stamp"), "Sequence"), Is.EqualTo(99999999));
        }

        [Test]
        public void CompactStream_SharedFrameCallbacksSerializeBelowFifteenPercentOfExpandedInstructions()
        {
            IList stream = CreateStream();
            long expandedBytes = 2;
            const int frames = 120;
            const int actors = 10;
            const int callbacks = 12;
            long sequence = 0;
            for (int frame = 0; frame < frames; frame++)
            {
                for (int actor = 0; actor < actors; actor++)
                {
                    for (int callback = 0; callback < callbacks; callback++)
                    {
                        object instruction = CreateInstruction("Step", frame, sequence++);
                        object step = Field(instruction, "Step");
                        step.GetType().GetField("TargetId").SetValue(step, "actor." + actor + "|Function" + callback);
                        step.GetType().GetField("MethodName").SetValue(step, callback < 6 ? "Update" : "LateUpdate");
                        expandedBytes += JsonUtility.ToJson(instruction).Length + 1;
                        stream.Add(instruction);
                    }
                }
            }
            string json = JsonUtility.ToJson(stream);
            IList restored = (IList)JsonUtility.FromJson(json, stream.GetType());
            Assert.That(restored.Count, Is.EqualTo(frames * actors * callbacks));
            foreach (int index in new[] { 0, restored.Count / 2, restored.Count - 1 })
                Assert.That(JsonUtility.ToJson(restored[index]), Is.EqualTo(JsonUtility.ToJson(stream[index])));
            Assert.That(json.Length, Is.LessThan(expandedBytes * 0.15d));
        }

        [Test]
        public void ActorStatePayloadsSurviveSnapshotWindowAndCallerMutation()
        {
            IList stream = CreateStream();
            object instruction = CreateInstruction("Operation", 0, 5);
            object operation = Field(instruction, "Operation");
            object motion = Activator.CreateInstance(RuntimeType("PlayerMotionSimulationState"));
            object movement = Activator.CreateInstance(RuntimeType("PlayerMoveSimulationState"));
            Set(movement, "HorizontalVelocity", new Vector3(1f, 0f, 2f));
            Set(motion, "Position", new Vector3(3f, 4f, 5f));
            Set(motion, "Movement", movement);
            object damage = Activator.CreateInstance(RuntimeType("CombatDamageSimulationState"));
            object health = Activator.CreateInstance(RuntimeType("CharacterHealthSimulationState"));
            Set(health, "MaximumHealth", 200f);
            Set(health, "CurrentHealth", 73f);
            Set(damage, "Health", health);
            Set(damage, "TargetId", "actor.5");
            Set(damage, "AppliedDamage", 43.5f);
            Set(operation, "Motion", motion);
            Set(operation, "Damage", damage);
            Set(instruction, "Operation", operation);
            stream.Add(instruction);
            Set(movement, "HorizontalVelocity", Vector3.zero);
            Set(health, "CurrentHealth", 0f);
            IList snapshot = (IList)stream.GetType().GetMethod("CreateSnapshot").Invoke(stream, null);
            IList window = (IList)stream.GetType().GetMethod("CreateWindow").Invoke(stream,
                new object[] { 0, double.MaxValue, null });
            IList restored = (IList)JsonUtility.FromJson(JsonUtility.ToJson(window), window.GetType());
            foreach (IList values in new[] { stream, snapshot, window, restored })
            {
                object stored = Field(values[0], "Operation");
                Assert.That(Field(Field(Field(stored, "Motion"), "Movement"), "HorizontalVelocity"),
                    Is.EqualTo(new Vector3(1f, 0f, 2f)));
                Assert.That(Field(Field(Field(stored, "Damage"), "Health"), "CurrentHealth"), Is.EqualTo(73f));
                Set(Field(Field(stored, "Damage"), "Health"), "CurrentHealth", -999f);
                Assert.That(Field(Field(Field(Field(values[0], "Operation"), "Damage"), "Health"), "CurrentHealth"),
                    Is.EqualTo(73f));
            }
        }
        private static IList CreateStream()
        {
            return (IList)Activator.CreateInstance(RuntimeType("MatchReplayInstructionStream"));
        }

        private static object CreateInstruction(string kind, int frame, long sequence)
        {
            object instruction = Activator.CreateInstance(RuntimeType("MatchReplayInstruction"));
            object stamp = Activator.CreateInstance(RuntimeType("MatchReplayTimestamp"));
            Set(stamp, "MatchTime", 987654.123456789d + frame / 60d);
            Set(stamp, "RoundTime", 123.4567890123456d + frame / 60d);
            Set(stamp, "RoundIndex", frame < 3 ? 7 : 8);
            Set(stamp, "Tick", (long)frame);
            Set(stamp, "Sequence", sequence);
            Set(instruction, "Stamp", stamp);
            Set(instruction, "Kind", Enum.Parse(RuntimeType("MatchReplayInstructionKind"), kind));
            object clock = Activator.CreateInstance(RuntimeType("GameplaySimulationStep"));
            Set(clock, "TargetId", "actor.3/0|Function");
            Set(clock, "MethodName", "Update");
            Set(clock, "FrameCount", 12000 + frame);
            Set(clock, "DeltaTime", 0.01671717f);
            Set(clock, "UnscaledDeltaTime", 0.03343434f);
            Set(clock, "TimeScale", 0.5f);
            Set(clock, "Time", 1000000000.1234567d + frame / 60d);
            Set(clock, "UnscaledTime", 1000000000.7654321d + frame / 30d);
            Set(instruction, "Step", clock);
            if (kind == "Bootstrap") Set(instruction, "BootstrapIndex", 2);
            if (kind == "AsyncContinuation") Set(instruction, "ContinuationId", "continuation.actor.3.weapon.17");
            if (kind == "Operation")
            {
                Set(instruction, "ActorSlot", 3);
                object operation = Activator.CreateInstance(RuntimeType("GameplayOperation"));
                Set(operation, "Kind", Enum.Parse(RuntimeType("GameplayOperationKind"), "Signal"));
                Set(operation, "Action", Enum.Parse(RuntimeType("GJInputAction"), "Fire"));
                Set(operation, "Phase", Enum.Parse(RuntimeType("PlayerInputPhase"), "Started"));
                Set(operation, "ResourceId", "enemy");
                Set(operation, "TargetId", "actor.4");
                Set(operation, "Direction", new Vector3(0.25f, -0.1f, 0.75f));
                Set(operation, "Origin", new Vector3(1f, 2f, 3f));
                Set(operation, "Value", new Vector2(-0.3f, 0.8f));
                Set(operation, "BoolValue", true);
                Set(operation, "IntValue", 99);
                object protection = Activator.CreateInstance(RuntimeType("MatchReplaySpawnProtection"));
                Set(protection, "Enabled", true);
                Set(protection, "ZoneId", "world/2/0");
                Set(protection, "HoldWhileInside", true);
                Set(protection, "Duration", 3.5f);
                Set(protection, "ExitGraceDuration", 0.5f);
                Set(protection, "RemainingTime", 1.75f);
                Set(operation, "Protection", protection);
                Set(instruction, "Operation", operation);
            }
            if (kind == "Lifecycle")
            {
                object lifecycle = Activator.CreateInstance(RuntimeType("GameplayMatchLifecycleState"));
                Set(lifecycle, "State", Enum.Parse(RuntimeType("MatchState"), "RoundOver"));
                Set(lifecycle, "RoundIndex", 7);
                Set(lifecycle, "FriendlyScore", 3);
                Set(lifecycle, "HostileScore", 2);
                Set(lifecycle, "RuleTimeRemaining", 76.25f);
                Set(lifecycle, "HasTimeLimit", true);
                Set(instruction, "Lifecycle", lifecycle);
            }
            return instruction;
        }

        private static Type RuntimeType(string name)
        {
            return Type.GetType(name + ", Assembly-CSharp", true);
        }

        private static object Field(object target, string name)
        {
            return target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public).GetValue(target);
        }

        private static void Set(object target, string name, object value)
        {
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public).SetValue(target, value);
        }
    }
}
