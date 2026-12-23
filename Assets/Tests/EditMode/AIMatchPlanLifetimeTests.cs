using System;
using System.Reflection;
using NUnit.Framework;

namespace GunDemo.Tests
{
    public sealed class AIMatchPlanLifetimeTests
    {
        [Test]
        public void NewMatchDoesNotReusePreviousBombRoundPlan()
        {
            Type coordinator = Type.GetType("AITacticalCoordinator, Assembly-CSharp");
            Assert.That(coordinator, Is.Not.Null);
            MethodInfo ensure = coordinator.GetMethod("EnsureBombPlan",
                BindingFlags.Static | BindingFlags.Public);
            MethodInfo clear = coordinator.GetMethod("ClearMatchPlans",
                BindingFlags.Static | BindingFlags.Public);
            Assert.That(ensure, Is.Not.Null);
            Assert.That(clear, Is.Not.Null);

            try
            {
                clear.Invoke(null, null);
                object previous = ensure.Invoke(null, new object[] { 0, 1, 0f, true });
                Assert.That(previous.ToString(), Is.EqualTo("Eco"));

                clear.Invoke(null, null);
                object next = ensure.Invoke(null, new object[] { 0, 1, 1f, false });
                Assert.That(next.ToString(), Is.EqualTo("Default"),
                    "新比赛的同队同回合不能复用上一场的经济局计划。");
            }
            finally
            {
                clear.Invoke(null, null);
            }
        }
    }
}
