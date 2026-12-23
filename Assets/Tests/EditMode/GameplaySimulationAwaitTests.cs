using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.SceneManagement;

namespace GunDemo.Tests
{
    public sealed class GameplaySimulationAwaitTests
    {
        private sealed class ContinuationQueue : SynchronizationContext
        {
            private readonly Queue<Action> _callbacks = new Queue<Action>();

            public override void Post(SendOrPostCallback callback, object state)
            {
                _callbacks.Enqueue(() => callback(state));
            }

            public void Drain()
            {
                while (_callbacks.Count > 0)
                {
                    _callbacks.Dequeue().Invoke();
                }
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TrackedCompletedTask_SuspendsInRecordingAndReplay(bool replay)
        {
            object context = CreateContext(replay);
            foreach (bool generic in new[] { false, true })
            {
                object awaiter = CreateAwaiter(context, generic);
                Assert.That(IsCompleted(awaiter), Is.False);
            }
        }

        [Test]
        public void UntrackedCompletedTask_PreservesImmediateCompletion()
        {
            foreach (bool generic in new[] { false, true })
            {
                Assert.That(IsCompleted(CreateAwaiter(null, generic)), Is.True);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CachedTask_RecordsAndReplaysAfterOriginatingFlowFinishes(bool generic)
        {
            List<string> recorded = new List<string>();
            object source = CreateContext(false);
            Action<string> record = id => recorded.Add("resume:" + id);
            source.GetType().GetEvent("AsyncContinuationRecorded").AddEventHandler(source, record);
            object liveAwaiter = CreateAwaiter(source, generic);
            ContinuationQueue queue = new ContinuationQueue();
            SynchronizationContext previous = SynchronizationContext.Current;
            try
            {
                SynchronizationContext.SetSynchronizationContext(queue);
                ExecuteFlow(liveAwaiter, recorded);
                Assert.That(recorded, Is.EqualTo(new[] { "begin", "disable" }));
                queue.Drain();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
            Assert.That(recorded, Is.EqualTo(new[] { "begin", "disable", "resume:test", "finish" }));

            List<string> replayed = new List<string>();
            object replay = CreateContext(true);
            object replayAwaiter = CreateAwaiter(replay, generic);
            ExecuteFlow(replayAwaiter, replayed);
            Assert.That(replayed, Is.EqualTo(new[] { "begin", "disable" }));
            Task<bool> release = (Task<bool>)replay.GetType().GetMethod("ReleaseAsyncContinuationAsync")
                .Invoke(replay, new object[] { "test", (Action)(() => replayed.Add("resume:test")) });
            Assert.That(release.IsCompleted, Is.True);
            Assert.That(release.GetAwaiter().GetResult(), Is.True);
            Assert.That(replayed, Is.EqualTo(recorded));
            Assert.That((Task<bool>)replay.GetType().GetMethod("ReleaseAsyncContinuationAsync")
                .Invoke(replay, new object[] { "test", null }),
                Has.Property("Result").False);
        }

        [Test]
        public void CheckpointRestoresContinuationNumberAndTracksUnfinishedOperations()
        {
            object source = CreateContext(false);
            Type type = source.GetType();
            Action<string> record = _ => { };
            type.GetEvent("AsyncContinuationRecorded").AddEventHandler(source, record);
            MethodInfo create = type.GetMethod("CreateAsyncContinuationId", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo complete = type.GetMethod("RecordAsyncContinuation", BindingFlags.Instance | BindingFlags.NonPublic);
            PropertyInfo pending = type.GetProperty("HasPendingAsyncContinuations");
            string first = (string)create.Invoke(source, new object[] { null, "pickup" });
            Assert.That(pending.GetValue(source), Is.True);
            complete.Invoke(source, new object[] { first });
            Assert.That(pending.GetValue(source), Is.False);
            object snapshot = type.GetMethod("CaptureContinuationSequences").Invoke(source, null);
            string next = (string)create.Invoke(source, new object[] { null, "pickup" });
            Assert.That(next, Does.EndWith(".2"));
            object replay = CreateContext(true);
            type.GetMethod("RestoreContinuationSequences").Invoke(replay, new[] { snapshot });
            Assert.That(create.Invoke(replay, new object[] { null, "pickup" }), Is.EqualTo(next));
            type.GetMethod("CancelAsyncContinuations", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(source, null);
            Assert.That(pending.GetValue(source), Is.False);
        }

        private static void ExecuteFlow(object awaiter, List<string> events)
        {
            events.Add("begin");
            Action continuation = () =>
            {
                awaiter.GetType().GetMethod("GetResult").Invoke(awaiter, null);
                events.Add("finish");
            };
            if (IsCompleted(awaiter))
            {
                continuation();
            }
            else
            {
                awaiter.GetType().GetMethod("OnCompleted").Invoke(awaiter, new object[] { continuation });
            }
            events.Add("disable");
        }

        private static object CreateContext(bool replay)
        {
            return Activator.CreateInstance(RuntimeType("GameplaySimulationContext"),
                new object[] { default(Scene), replay, 1u });
        }

        private static object CreateAwaiter(object context, bool generic)
        {
            Type type = generic
                ? RuntimeType("GameplaySimulationAwaitable`1").MakeGenericType(typeof(int))
                : RuntimeType("GameplaySimulationAwaitable");
            object[] arguments = generic
                ? new object[] { Task.FromResult(7), context, "test", null }
                : new object[] { Task.CompletedTask, context, "test" };
            return Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic,
                null, arguments, null);
        }

        private static bool IsCompleted(object awaiter)
        {
            return (bool)awaiter.GetType().GetProperty("IsCompleted").GetValue(awaiter);
        }

        private static Type RuntimeType(string name)
        {
            return Type.GetType(name + ", Assembly-CSharp", true);
        }
    }
}
