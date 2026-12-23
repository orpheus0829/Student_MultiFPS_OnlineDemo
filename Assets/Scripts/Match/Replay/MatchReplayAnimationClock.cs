using KINEMATION.KAnimationCore.Runtime.Core;
using UnityEngine;

public static class MatchReplayAnimationClock
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        KAnimationSimulationClock.DeltaTimeProvider = GameplaySimulation.DeltaTime;
        KAnimationSimulationClock.UnscaledTimeProvider = GameplaySimulation.UnscaledTime;
        KAnimationSimulationClock.StepProvider = GameplaySimulation.BeginStep;
        KAnimationSimulationClock.RandomProvider = GameplaySimulation.RangePresentation;
    }
}
