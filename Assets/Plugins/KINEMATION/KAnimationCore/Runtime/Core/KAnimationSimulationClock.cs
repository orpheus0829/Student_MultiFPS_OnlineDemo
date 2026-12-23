using System;
using UnityEngine;

namespace KINEMATION.KAnimationCore.Runtime.Core
{
    public static class KAnimationSimulationClock
    {
        public static Func<Component, float> DeltaTimeProvider;
        public static Func<Component, float> UnscaledTimeProvider;
        public static Func<Component, string, bool> StepProvider;
        public static Func<Component, float, float, float> RandomProvider;

        public static float DeltaTime(Component owner)
        {
            return DeltaTimeProvider != null ? DeltaTimeProvider(owner) : Time.deltaTime;
        }

        public static float UnscaledTime(Component owner)
        {
            return UnscaledTimeProvider != null ? UnscaledTimeProvider(owner) : Time.unscaledTime;
        }

        public static bool BeginStep(Component owner, string methodName)
        {
            return StepProvider == null || StepProvider(owner, methodName);
        }

        public static float Range(Component owner, float minimum, float maximum)
        {
            return RandomProvider != null ? RandomProvider(owner, minimum, maximum) :
                UnityEngine.Random.Range(minimum, maximum);
        }
    }
}
