using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;

namespace GunDemo.Tests
{
    public sealed class DroppedWeaponPlayModeTests
    {
        [UnityTest]
        public IEnumerator CheckpointRestoresDroppedWeaponIdentityPhysicsAmmoAndLifetimeInItsOwnWorld()
        {
            System.Type simulationType = System.Type.GetType("GameplaySimulation, Assembly-CSharp", true);
            System.Type contextType = System.Type.GetType("GameplaySimulationContext, Assembly-CSharp", true);
            System.Type droppedType = System.Type.GetType("DroppedEquipmentEntity, Assembly-CSharp", true);
            Scene sourceScene = SceneManager.CreateScene("DropCheckpointSource", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            Scene replayScene = SceneManager.CreateScene("DropCheckpointReplay", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            object source = System.Activator.CreateInstance(contextType, sourceScene, false, 1u);
            object replay = System.Activator.CreateInstance(contextType, replayScene, true, 1u);
            simulationType.GetMethod("Register").Invoke(null, new[] { source });
            simulationType.GetMethod("Register").Invoke(null, new[] { replay });
            contextType.GetProperty("IsBootstrapping").SetValue(replay, true);
            GameObject model = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(model, sourceScene);
            contextType.GetMethod("RegisterObject").Invoke(source, new object[] { "actor.0", model });
            try
            {
                contextType.GetMethod("SetClock", new[] { typeof(float), typeof(float), typeof(float), typeof(double), typeof(double) })
                    .Invoke(source, new object[] { 0f, 0f, 1f, 250d, 250d });
                MethodInfo create = droppedType.GetMethod("CreateFromModel", BindingFlags.Public | BindingFlags.Static);
                Component dropped = (Component)create.Invoke(null, new object[] { model, "weapon.ak.data", 17, 41,
                    new Vector3(3f, 10f, -2f), Quaternion.Euler(31f, 72f, 19f), Vector3.zero });
                Rigidbody body = dropped.GetComponent<Rigidbody>();
                body.linearVelocity = new Vector3(1f, 2f, 3f);
                body.angularVelocity = new Vector3(0.1f, 0.2f, 0.3f);
                System.Collections.IList states = (System.Collections.IList)droppedType.GetMethod("CaptureSimulationStates")
                    .Invoke(null, new[] { source });
                Assert.That(states.Count, Is.EqualTo(1));
                object state = JsonUtility.FromJson(JsonUtility.ToJson(states[0]), states[0].GetType());
                Assert.That((float)state.GetType().GetField("RemainingLifetime").GetValue(state),
                    Is.EqualTo(15f).Within(0.01f));
                state.GetType().GetField("RemainingLifetime").SetValue(state, 45f);
                string id = (string)state.GetType().GetField("ObjectId").GetValue(state);
                Assert.That(id, Is.EqualTo("spawn.actor.0.dropped_weapon.1"));
                const double replayStart = 250d;
                contextType.GetMethod("SetClock", new[] { typeof(float), typeof(float), typeof(float), typeof(double), typeof(double) })
                    .Invoke(replay, new object[] { 0f, 0f, 1f, replayStart, replayStart });
                Component restored = (Component)droppedType.GetMethod("RestoreSimulationState")
                    .Invoke(null, new[] { state, replay, model });
                Assert.That(restored.gameObject.scene, Is.EqualTo(replayScene));
                Assert.That(contextType.GetMethod("ResolveRegisteredObject").Invoke(replay, new object[] { id }), Is.EqualTo(restored.gameObject));
                Assert.That(Quaternion.Angle(restored.transform.rotation, dropped.transform.rotation), Is.LessThan(0.001f));
                Assert.That(restored.transform.position, Is.EqualTo(dropped.transform.position));
                Assert.That(restored.GetComponent<Rigidbody>().linearVelocity, Is.EqualTo(body.linearVelocity));
                Assert.That(restored.GetComponent<Rigidbody>().angularVelocity, Is.EqualTo(body.angularVelocity));
                Assert.That(droppedType.GetProperty("MagazineAmmo").GetValue(restored), Is.EqualTo(17));
                Assert.That(droppedType.GetProperty("ReserveAmmo").GetValue(restored), Is.EqualTo(41));
                System.Collections.IList restoredStates = (System.Collections.IList)droppedType.GetMethod("CaptureSimulationStates").Invoke(null, new[] { replay });
                Assert.That(JsonUtility.ToJson(restoredStates[0]), Is.EqualTo(JsonUtility.ToJson(state)));
                Assert.That(((System.Collections.IList)contextType.GetMethod("CaptureSpawnSequences").Invoke(replay, null)).Count, Is.Zero);
                contextType.GetProperty("IsBootstrapping").SetValue(replay, false);
                float lifetime = (float)state.GetType().GetField("RemainingLifetime").GetValue(state);
                contextType.GetMethod("SetClock", new[] { typeof(float), typeof(float), typeof(float), typeof(double), typeof(double) })
                    .Invoke(replay, new object[] { 0f, 0f, 1f, replayStart + lifetime + 1d, replayStart + lifetime + 1d });
                Assert.That(contextType.GetMethod("ExecuteStep").Invoke(replay,
                    new object[] { id + "|DroppedEquipmentEntity", "Update" }), Is.True);
                Assert.That(restored.gameObject.activeSelf, Is.False);
                Assert.That(dropped.gameObject.activeSelf, Is.True);
            }
            finally
            {
                simulationType.GetMethod("Unregister").Invoke(null, new[] { source });
                simulationType.GetMethod("Unregister").Invoke(null, new[] { replay });
                SceneManager.UnloadSceneAsync(sourceScene);
                SceneManager.UnloadSceneAsync(replayScene);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator SpawnedReplayDropsUseRecordedLifetimeAndExpireAtItsDeadline()
        {
            System.Type simulationType = System.Type.GetType("GameplaySimulation, Assembly-CSharp", true);
            System.Type contextType = System.Type.GetType("GameplaySimulationContext, Assembly-CSharp", true);
            System.Type droppedType = System.Type.GetType("DroppedEquipmentEntity, Assembly-CSharp", true);
            Scene scene = SceneManager.CreateScene("DropLifetimeReplay",
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            object replay = System.Activator.CreateInstance(contextType, scene, true, 1u);
            simulationType.GetMethod("Register").Invoke(null, new[] { replay });
            GameObject model = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(model, scene);
            contextType.GetMethod("RegisterObject").Invoke(replay, new object[] { "actor.0", model });
            MethodInfo clock = contextType.GetMethod("SetClock", new[]
                { typeof(float), typeof(float), typeof(float), typeof(double), typeof(double) });
            try
            {
                foreach (float lifetime in new[] { 15f, 60f })
                {
                    contextType.GetProperty("DroppedWeaponLifetimeSeconds").SetValue(replay, lifetime);
                    clock.Invoke(replay, new object[] { 0f, 0f, 1f, 100d, 100d });
                    Component dropped = (Component)droppedType.GetMethod("CreateFromModel",
                        BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[]
                        { model, "weapon.ak.data", 17, 41, Vector3.up * 10f, Quaternion.identity, Vector3.zero });
                    var states = (System.Collections.IList)droppedType.GetMethod("CaptureSimulationStates")
                        .Invoke(null, new[] { replay });
                    Assert.That(states.Count, Is.EqualTo(1));
                    object state = states[0];
                    Assert.That(state.GetType().GetField("RemainingLifetime").GetValue(state),
                        Is.EqualTo(lifetime));
                    string id = (string)state.GetType().GetField("ObjectId").GetValue(state);
                    clock.Invoke(replay, new object[] { 0f, 0f, 1f, 100d + lifetime - 0.01d, 100d + lifetime - 0.01d });
                    Assert.That(contextType.GetMethod("ExecuteStep").Invoke(replay,
                        new object[] { id + "|DroppedEquipmentEntity", "Update" }), Is.True);
                    Assert.That(dropped.gameObject.activeSelf, Is.True);
                    clock.Invoke(replay, new object[] { 0f, 0f, 1f, 100d + lifetime + 0.01d, 100d + lifetime + 0.01d });
                    Assert.That(contextType.GetMethod("ExecuteStep").Invoke(replay,
                        new object[] { id + "|DroppedEquipmentEntity", "Update" }), Is.True);
                    Assert.That(dropped.gameObject.activeSelf, Is.False);
                }
            }
            finally
            {
                simulationType.GetMethod("Unregister").Invoke(null, new[] { replay });
                SceneManager.UnloadSceneAsync(scene);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ResourceDropUsesWorldModelRotationAndPickupCollider()
        {
            System.Type droppedType = System.Type.GetType(
                "DroppedEquipmentEntity, Assembly-CSharp");
            System.Type interactableType = System.Type.GetType(
                "WorldInteractable, Assembly-CSharp");
            Assert.That(droppedType, Is.Not.Null);
            Assert.That(interactableType, Is.Not.Null);

            MethodInfo createMethod = droppedType.GetMethod(
                "CreateFromResourceAsync",
                BindingFlags.Public | BindingFlags.Static,
                null,
                new[]
                {
                    typeof(string), typeof(int), typeof(int), typeof(Vector3),
                    typeof(Quaternion), typeof(Vector3)
                },
                null);
            Assert.That(createMethod, Is.Not.Null);
            Task createTask = createMethod.Invoke(null, new object[]
            {
                "weapon.ak.data", 20, 40, Vector3.up * 10f,
                Quaternion.identity, Vector3.zero
            }) as Task;
            Assert.That(createTask, Is.Not.Null);
            float timeout = Time.realtimeSinceStartup + 15f;
            while (!createTask.IsCompleted && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(createTask.IsCompleted, Is.True, "掉落武器资源加载超时。");
            createTask.GetAwaiter().GetResult();
            PropertyInfo resultProperty = createTask.GetType().GetProperty("Result");
            Assert.That(resultProperty, Is.Not.Null);
            Component dropped = resultProperty.GetValue(createTask) as Component;
            Assert.That(dropped, Is.Not.Null);
            try
            {
                Assert.That(
                    Quaternion.Angle(dropped.transform.rotation, Quaternion.Euler(90f, 0f, 0f)),
                    Is.LessThan(0.1f), "枪械应按现有武器数据横放，不能竖直插地。");

                BoxCollider pickupCollider = dropped.GetComponent<BoxCollider>();
                Assert.That(pickupCollider, Is.Not.Null);
                Assert.That(dropped.GetComponent(interactableType), Is.Not.Null);

                Renderer[] renderers = dropped.GetComponentsInChildren<Renderer>(true);
                bool foundModel = false;
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer renderer = renderers[i];
                    if (!renderer.gameObject.activeInHierarchy || !renderer.enabled ||
                        !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer))
                    {
                        continue;
                    }

                    foundModel = true;
                    Assert.That(pickupCollider.bounds.Intersects(renderer.bounds), Is.True,
                        $"拾取碰撞盒未覆盖模型：{renderer.name}");
                }
                Assert.That(foundModel, Is.True, "掉落实体没有可见枪械模型。");
            }
            finally
            {
                if (dropped)
                {
                    Object.Destroy(dropped.gameObject);
                }
            }
        }

        [UnityTest]
        public IEnumerator PreparedDropAppearsOnlyAfterPublish()
        {
            System.Type droppedType = System.Type.GetType(
                "DroppedEquipmentEntity, Assembly-CSharp");
            System.Type placementType = System.Type.GetType(
                "WorldDropPlacement, Assembly-CSharp");
            Assert.That(droppedType, Is.Not.Null);
            Assert.That(placementType, Is.Not.Null);

            object placement = placementType.GetMethod("Throw").Invoke(null,
                new object[]
                {
                    Vector3.up * 10f, Quaternion.identity,
                    new Vector3(45f, 45f, 45f), Vector3.zero
                });
            MethodInfo createMethod = droppedType.GetMethod(
                "CreateFromResourceAsync",
                BindingFlags.Public | BindingFlags.Static,
                null,
                new[]
                {
                    typeof(string), typeof(int), typeof(int), placementType,
                    typeof(bool)
                },
                null);
            Assert.That(createMethod, Is.Not.Null);
            Task task = createMethod.Invoke(null, new object[]
            {
                "weapon.ak.data", 20, 40, placement, false
            }) as Task;
            float timeout = Time.realtimeSinceStartup + 15f;
            while (!task.IsCompleted && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(task.IsCompleted, Is.True);
            task.GetAwaiter().GetResult();
            Component dropped = task.GetType().GetProperty("Result").GetValue(task)
                as Component;
            Assert.That(dropped, Is.Not.Null);
            try
            {
                Assert.That(dropped.gameObject.activeSelf, Is.False);
                droppedType.GetMethod("Publish").Invoke(dropped, null);
                Assert.That(dropped.gameObject.activeSelf, Is.True);
                Assert.That(Quaternion.Angle(dropped.transform.rotation,
                    Quaternion.Euler(45f, 45f, 45f) *
                    Quaternion.Euler(90f, 0f, 0f)), Is.LessThan(0.1f));
            }
            finally
            {
                if (dropped) Object.Destroy(dropped.gameObject);
            }
        }
    }
}
