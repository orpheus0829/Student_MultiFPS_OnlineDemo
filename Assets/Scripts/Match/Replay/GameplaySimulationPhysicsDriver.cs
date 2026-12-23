using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(32000)]
public sealed class GameplaySimulationPhysicsDriver : MonoBehaviour
{
    private void FixedUpdate()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(FixedUpdate)))
        {
            return;
        }
        if (GameplaySimulation.IsReplay(this))
        {
            Physics.SyncTransforms();
            PhysicsScene physics = gameObject.scene.GetPhysicsScene();
            if (physics.IsValid())
            {
                physics.Simulate(GameplaySimulation.DeltaTime(this));
            }
        }
    }
}
