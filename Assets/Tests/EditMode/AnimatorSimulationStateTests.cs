using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.Animations;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class AnimatorSimulationStateTests
    {
        private readonly List<UnityEngine.Object> _objects = new List<UnityEngine.Object>();
        private AnimatorController _controller;

        [SetUp]
        public void SetUp()
        {
            _controller = new AnimatorController { name = "AnimatorSimulationTest" };
            _objects.Add(_controller);
            _controller.AddParameter("Amount", AnimatorControllerParameterType.Float);
            _controller.AddParameter("Count", AnimatorControllerParameterType.Int);
            _controller.AddParameter("Active", AnimatorControllerParameterType.Bool);
            _controller.AddParameter("Pending", AnimatorControllerParameterType.Trigger);
            _controller.AddLayer("Base Layer");
            AnimatorStateMachine machine = _controller.layers[0].stateMachine;
            _objects.Add(machine);
            AddState(machine, "Idle", "localPosition.x", 0f, 2f);
            AddState(machine, "Fire", "localPosition.x", 3f, 7f);
            _controller.AddLayer("Upper Body");
            AnimatorStateMachine upper = _controller.layers[1].stateMachine;
            _objects.Add(upper);
            AddState(upper, "Aim", "localPosition.y", 1f, 4f);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _objects.Count - 1; i >= 0; i--)
            {
                if (_objects[i])
                {
                    UnityEngine.Object.DestroyImmediate(_objects[i]);
                }
            }
            _objects.Clear();
        }

        [Test]
        public void RestoresAnimationPhaseParametersAndLayerWeightBeforeContinuing()
        {
            Animator source = CreateAnimator("Source");
            Animator replay = CreateAnimator("Replay");
            source.Play("Base Layer.Idle", 0, 0.42f);
            source.Play("Upper Body.Aim", 1, 0.26f);
            source.SetLayerWeight(1, 0.35f);
            source.SetFloat("Amount", 0.73f);
            source.SetInteger("Count", 4);
            source.SetBool("Active", true);
            source.speed = 1.25f;
            source.Update(0f);
            source.SetTrigger("Pending");
            object state = Capture(source);
            Restore(state, replay);

            AssertAnimatorMatches(source, replay);
            Assert.That(replay.GetFloat("Amount"), Is.EqualTo(0.73f).Within(0.00001f));
            Assert.That(replay.GetInteger("Count"), Is.EqualTo(4));
            Assert.That(replay.GetBool("Active"), Is.True);
            Assert.That(replay.GetBool("Pending"), Is.EqualTo(source.GetBool("Pending")));
            Assert.That(replay.speed, Is.EqualTo(source.speed));
            source.Update(0.11f);
            replay.Update(0.11f);
            AssertAnimatorMatches(source, replay);
        }

        [Test]
        public void RestoresTransitionProgressAndContinuesToSamePose()
        {
            Animator source = CreateAnimator("Source");
            Animator replay = CreateAnimator("Replay");
            source.Play("Base Layer.Idle", 0, 0.18f);
            source.Update(0f);
            source.CrossFadeInFixedTime("Base Layer.Fire", 0.8f, 0, 0.1f);
            source.Update(0.2f);
            Assert.That(source.IsInTransition(0), Is.True);
            object state = Capture(source);
            Restore(state, replay);

            AssertAnimatorMatches(source, replay);
            Assert.That(replay.IsInTransition(0), Is.True);
            Assert.That(replay.GetNextAnimatorStateInfo(0).fullPathHash,
                Is.EqualTo(source.GetNextAnimatorStateInfo(0).fullPathHash));
            Assert.That(replay.GetNextAnimatorStateInfo(0).normalizedTime,
                Is.EqualTo(source.GetNextAnimatorStateInfo(0).normalizedTime).Within(0.0001f));
            Assert.That(replay.GetAnimatorTransitionInfo(0).normalizedTime,
                Is.EqualTo(source.GetAnimatorTransitionInfo(0).normalizedTime).Within(0.0001f));
            for (int i = 0; i < 20; i++)
            {
                source.Update(0.05f);
                replay.Update(0.05f);
                AssertAnimatorMatches(source, replay);
            }
        }

        [Test]
        public void JsonRoundTripOfMissingWeaponAnimatorDoesNotRestoreAnEmptyController()
        {
            Type viewType = Type.GetType("PlayerAnimationSimulationState+View, Assembly-CSharp", true);
            object view = Activator.CreateInstance(viewType);
            object restored = JsonUtility.FromJson(JsonUtility.ToJson(view), viewType);
            object weapon = viewType.GetField("Weapon").GetValue(restored);
            Animator animator = CreateAnimator("Replay");
            animator.speed = 1.5f;
            animator.SetFloat("Amount", 0.6f);
            if (weapon != null) Assert.DoesNotThrow(() => Restore(weapon, animator));
            Assert.That(animator.speed, Is.EqualTo(1.5f));
            Assert.That(animator.GetFloat("Amount"), Is.EqualTo(0.6f));
        }

        [Test]
        public void CapturedStateStillRejectsADifferentController()
        {
            Animator animator = CreateAnimator("Replay");
            object state = Capture(animator);
            state.GetType().GetField("ControllerName").SetValue(state, "DifferentController");
            TargetInvocationException error = Assert.Throws<TargetInvocationException>(() => Restore(state, animator));
            Assert.That(error.InnerException, Is.TypeOf<InvalidOperationException>());
        }

        [Test]
        public void ParameterCacheWaitsForAnimatorInitialization()
        {
            GameObject root = new GameObject("InactiveWeapon");
            _objects.Add(root);
            root.SetActive(false);
            Animator animator = root.AddComponent<Animator>();
            animator.runtimeAnimatorController = _controller;
            Type cacheType = Type.GetType("PlayerAnimationView+AnimatorParameterCache, Assembly-CSharp", true);
            object cache = Activator.CreateInstance(cacheType, true);
            cacheType.GetMethod("Refresh").Invoke(cache, new object[] { animator });
            Assert.That(cacheType.GetProperty("IsReady").GetValue(cache), Is.False);
            root.SetActive(true);
            animator.Update(0f);
            cacheType.GetMethod("Refresh").Invoke(cache, new object[] { animator });
            Assert.That(cacheType.GetProperty("IsReady").GetValue(cache), Is.True);
            Assert.That(cacheType.GetMethod("HasFloat").Invoke(cache, new object[] { Animator.StringToHash("Amount") }), Is.True);
        }

        private void AddState(AnimatorStateMachine machine, string name, string property,
            float first, float last)
        {
            AnimationClip clip = new AnimationClip { name = name };
            _objects.Add(clip);
            clip.SetCurve("Bone", typeof(Transform), property,
                AnimationCurve.Linear(0f, first, 1f, last));
            AnimatorState state = machine.AddState(name);
            _objects.Add(state);
            state.motion = clip;
        }

        private Animator CreateAnimator(string name)
        {
            GameObject root = new GameObject(name);
            _objects.Add(root);
            GameObject bone = new GameObject("Bone");
            bone.transform.SetParent(root.transform, false);
            Animator animator = root.AddComponent<Animator>();
            animator.runtimeAnimatorController = _controller;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Update(0f);
            return animator;
        }

        private static object Capture(Animator animator)
        {
            Type type = Type.GetType("AnimatorSimulationState, Assembly-CSharp", true);
            object state = type.GetMethod("Capture", BindingFlags.Public | BindingFlags.Static)
                .Invoke(null, new object[] { animator });
            Assert.That(state, Is.Not.Null);
            return state;
        }

        private static void Restore(object state, Animator animator)
        {
            state.GetType().GetMethod("Restore").Invoke(state, new object[] { animator });
        }

        private static void AssertAnimatorMatches(Animator source, Animator replay)
        {
            for (int layer = 0; layer < source.layerCount; layer++)
            {
                Assert.That(replay.GetLayerWeight(layer),
                    Is.EqualTo(source.GetLayerWeight(layer)).Within(0.00001f));
                Assert.That(replay.GetCurrentAnimatorStateInfo(layer).fullPathHash,
                    Is.EqualTo(source.GetCurrentAnimatorStateInfo(layer).fullPathHash));
                Assert.That(replay.GetCurrentAnimatorStateInfo(layer).normalizedTime,
                    Is.EqualTo(source.GetCurrentAnimatorStateInfo(layer).normalizedTime).Within(0.0001f));
            }
            Assert.That(Vector3.Distance(source.transform.Find("Bone").localPosition,
                replay.transform.Find("Bone").localPosition), Is.LessThan(0.0001f));
        }
    }
}
