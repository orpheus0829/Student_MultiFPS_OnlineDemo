using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class PhysicsTetherPlayModeTests
    {
        private object _tether;
        private GameObject _obstacle;
        private Mesh _mesh;
        private ScriptableObject _definition;
        private static readonly Vector3 Origin = new Vector3(500f, 20f, 500f);

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_tether != null)
            {
                ((IDisposable)_tether).Dispose();
                _tether = null;
            }
            if (_obstacle)
            {
                UnityEngine.Object.Destroy(_obstacle);
            }
            if (_mesh)
            {
                UnityEngine.Object.Destroy(_mesh);
            }
            if (_definition)
            {
                UnityEngine.Object.Destroy(_definition);
            }
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator RopeAndSolidCharmCollideOnlyInTheirOwnPhysicsSceneAndAreRemovedOnDispose()
        {
            CreateTether();
            Rigidbody body = Body;
            Scene scene = body.gameObject.scene;
            PhysicsScene physics = scene.GetPhysicsScene();
            Step(Origin);
            Assert.That(physics, Is.Not.EqualTo(Physics.defaultPhysicsScene));
            Assert.That(body.GetComponent<BoxCollider>(), Is.Not.Null);
            Assert.That(body.GetComponentsInParent<Collider>().Length, Is.EqualTo(1));
            Assert.That(Physics.Raycast(body.position + Vector3.right * 0.1f, Vector3.left, 0.2f), Is.False,
                "挂件不能进入游戏主场景的子弹或交互射线。");
            RaycastHit hit;
            Assert.That(physics.Raycast(body.position + Vector3.right * 0.1f, Vector3.left, out hit, 0.2f), Is.True);
            _obstacle = new GameObject("只作为动画姿态来源，不添加碰撞组件");
            _obstacle.transform.position = Origin + Vector3.down * 0.11f;
            Call("AddBox", _obstacle.transform, new Bounds(Vector3.zero, new Vector3(0.3f, 0.02f, 0.3f)));
            for (int i = 0; i < 240; i++)
            {
                _obstacle.transform.position = Origin + Vector3.down * Mathf.Lerp(0.11f, 0.055f, Mathf.Clamp01(i / 120f));
                Step(Origin);
            }
            Assert.That(body.position.y - 0.01f, Is.GreaterThan(Origin.y - 0.047f),
                "挂件本体须被障碍表面托住，不能只让绳端有碰撞。");
            Assert.That(_obstacle.GetComponents<Collider>().Length, Is.Zero);
            Assert.That(_obstacle.GetComponents<Rigidbody>().Length, Is.Zero);
            float maximumPenetration = 0f;
            Collider proxy = null;
            foreach (Collider collider in body.transform.parent.GetComponentsInChildren<Collider>())
            {
                if (collider.attachedRigidbody.isKinematic)
                {
                    proxy = collider;
                }
            }
            Assert.That(proxy, Is.Not.Null);
            foreach (CapsuleCollider link in body.transform.parent.GetComponentsInChildren<CapsuleCollider>())
            {
                Vector3 direction;
                float distance;
                if (Physics.ComputePenetration(link, link.transform.position, link.transform.rotation,
                    proxy, proxy.transform.position, proxy.transform.rotation, out direction, out distance))
                {
                    maximumPenetration = Mathf.Max(maximumPenetration, distance);
                }
            }
            Assert.That(maximumPenetration, Is.LessThan(0.002f), "中间绳段也须碰撞。");
            ((IDisposable)_tether).Dispose();
            ((IDisposable)_tether).Dispose();
            _tether = null;
            yield return null;
            yield return null;
            Assert.That(!body, Is.True);
            Assert.That(scene.IsValid() && scene.isLoaded, Is.False);
        }

        [UnityTest]
        public IEnumerator ImpulseAllowsFreeSwingAndRotationAndTeleportKeepsTheRootStable()
        {
            CreateTether();
            Body.AddForce(Vector3.right * 0.04f, ForceMode.Impulse);
            Body.AddTorque(Vector3.down * 0.00005f, ForceMode.Impulse);
            float maximumAngle = 0f;
            float maximumRotation = 0f;
            for (int i = 0; i < 120; i++)
            {
                Step(Origin);
                Vector3 attachment = Body.position + Body.rotation * Vector3.up * 0.01f;
                maximumAngle = Mathf.Max(maximumAngle, Vector3.Angle(attachment - Origin, Vector3.down));
                maximumRotation = Mathf.Max(maximumRotation, Quaternion.Angle(Quaternion.identity, Body.rotation));
                Assert.That(float.IsFinite(Body.position.x) && float.IsFinite(Body.position.y), Is.True);
            }
            Assert.That(maximumAngle, Is.GreaterThan(30f), "不能再把挂件锁在原来的22度锥形弹簧范围内。");
            Assert.That(maximumRotation, Is.GreaterThan(15f));
            Vector3 destination = Origin + new Vector3(3f, 2f, 1f);
            Step(destination);
            Assert.That(Vector3.Distance(Body.position, destination), Is.LessThan(0.12f));
            Vector3 first = (Vector3)Call("GetNode", 0);
            Assert.That(Vector3.Distance(first, destination), Is.LessThan(0.001f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ShortRopeWithRotatedPayloadSettlesWithoutConstraintJitter()
        {
            Type type = Type.GetType("PhysicsTether, Assembly-CSharp", true);
            _tether = Activator.CreateInstance(type, new object[] { new Pose(Origin, Quaternion.identity),
                new Pose(Origin, Quaternion.Euler(90f, 0f, 0f)),
                new Bounds(new Vector3(0.012f, -0.006f, 0.018f), new Vector3(0.043f, 0.018f, 0.05f)),
                Vector3.zero, 0.038f, 0.0015f, 7 });
            Body.AddTorque(new Vector3(0.00002f, 0.00001f, 0.00001f), ForceMode.Impulse);
            float jitter = 0f;
            float rotationJitter = 0f;
            Vector3 previous = Body.position;
            Quaternion previousRotation = Body.rotation;
            for (int i = 0; i < 900; i++)
            {
                Call("Step", new Pose(Origin, Quaternion.identity), i % 2 == 0 ? 1f / 45f : 1f / 100f, 1.5f);
                if (i >= 720)
                {
                    jitter = Mathf.Max(jitter, Vector3.Distance(previous, Body.position));
                    rotationJitter = Mathf.Max(rotationJitter, Quaternion.Angle(previousRotation, Body.rotation));
                }
                previous = Body.position;
                previousRotation = Body.rotation;
            }
            Assert.That(jitter, Is.LessThan(0.0005f), "短绳与有偏心的挂件静止后不能持续抽搐。");
            Assert.That(rotationJitter, Is.LessThan(0.5f));
            Assert.That(Vector3.Distance(Origin, Body.position), Is.LessThan(0.08f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator MovingCollisionProxyPushesTheCharmAndSourceHasNoGameplayCollider()
        {
            CreateTether();
            _obstacle = new GameObject("移动枪身代理来源");
            _obstacle.transform.position = Origin + new Vector3(-0.07f, -0.065f, 0f);
            Call("AddBox", _obstacle.transform, new Bounds(Vector3.zero, new Vector3(0.02f, 0.05f, 0.1f)));
            float furthest = Body.position.x;
            for (int frame = 0; frame < 90; frame++)
            {
                _obstacle.transform.position = Origin + new Vector3(Mathf.Lerp(-0.07f, 0.025f, frame / 89f), -0.065f, 0f);
                Step(Origin);
                furthest = Mathf.Max(furthest, Body.position.x);
            }
            Assert.That(furthest, Is.GreaterThan(Origin.x + 0.02f));
            Assert.That(_obstacle.GetComponent<Collider>(), Is.Null);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MovingShortRopeDoesNotLeaveTheWeapon()
        {
            CreateTether();
            float greatestDistance = 0f;
            for (int frame = 0; frame < 360; frame++)
            {
                Vector3 anchor = Origin + new Vector3(
                    Mathf.Sin(frame * 0.19f) * 0.12f,
                    Mathf.Sin(frame * 0.13f) * 0.08f,
                    Mathf.Cos(frame * 0.17f) * 0.1f);
                Step(anchor);
                Vector3 ropeEnd = (Vector3)Call("GetNode", 7);
                greatestDistance = Mathf.Max(greatestDistance, Vector3.Distance(anchor, ropeEnd));
            }
            Assert.That(greatestDistance, Is.LessThan(0.11f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator MeshProxyLeavesEmptySpaceFreeAndItsSolidSurfacePushesTheCharm()
        {
            CreateTether();
            _obstacle = new GameObject("包围盒中间有空隙的枪身");
            _obstacle.transform.position = Origin;
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Mesh source = cube.GetComponent<MeshFilter>().sharedMesh;
            _mesh = new Mesh();
            _mesh.CombineMeshes(new[]
            {
                new CombineInstance { mesh = source, transform = Matrix4x4.TRS(new Vector3(-0.045f, -0.06f, 0f),
                    Quaternion.identity, new Vector3(0.02f, 0.12f, 0.1f)) },
                new CombineInstance { mesh = source, transform = Matrix4x4.TRS(new Vector3(0.045f, -0.06f, 0f),
                    Quaternion.identity, new Vector3(0.02f, 0.12f, 0.1f)) }
            });
            UnityEngine.Object.DestroyImmediate(cube);
            _obstacle.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = _obstacle.AddComponent<MeshRenderer>();
            Call("AddMesh", renderer);
            for (int i = 0; i < 300; i++)
            {
                Step(Origin);
            }
            Vector3 end = (Vector3)Call("GetNode", 7);
            Assert.That(Mathf.Abs(end.x - Origin.x), Is.LessThan(0.001f),
                "模型包围盒内的空处不能把朝下的绳子挤向左右。");
            Assert.That(end.y, Is.LessThan(Origin.y - 0.065f));
            float furthest = Body.position.x;
            for (int i = 0; i < 180; i++)
            {
                _obstacle.transform.position = Origin + Vector3.right * Mathf.Lerp(0f, 0.055f, i / 179f);
                Step(Origin);
                furthest = Mathf.Max(furthest, Body.position.x);
            }
            Assert.That(furthest, Is.GreaterThan(Origin.x + 0.02f), "真实网格表面仍须能推开挂件。");
            Assert.That(_obstacle.GetComponents<Collider>(), Is.Empty);
            Assert.That(_obstacle.GetComponents<Rigidbody>(), Is.Empty);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SkinnedMeshProxyFollowsDeformationAndReleasesItsOwnedMesh()
        {
            CreateTether();
            _obstacle = new GameObject("随武器动画变形的碰撞来源");
            _obstacle.transform.position = Origin;
            Transform bone = new GameObject("活动零件").transform;
            bone.SetParent(_obstacle.transform, false);
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _mesh = UnityEngine.Object.Instantiate(cube.GetComponent<MeshFilter>().sharedMesh);
            UnityEngine.Object.DestroyImmediate(cube);
            Vector3[] vertices = _mesh.vertices;
            BoneWeight[] weights = new BoneWeight[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = Vector3.Scale(vertices[i], new Vector3(0.02f, 0.05f, 0.1f)) + new Vector3(-0.06f, -0.065f, 0f);
                weights[i] = new BoneWeight { boneIndex0 = 0, weight0 = 1f };
            }
            _mesh.vertices = vertices;
            _mesh.boneWeights = weights;
            _mesh.bindposes = new[] { Matrix4x4.identity };
            _mesh.RecalculateBounds();
            SkinnedMeshRenderer skin = _obstacle.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = _mesh;
            skin.bones = new[] { bone };
            skin.rootBone = bone;
            Call("AddMesh", skin);
            MeshCollider proxy = Body.transform.parent.GetComponentInChildren<MeshCollider>();
            Assert.That(proxy, Is.Not.Null);
            Mesh baked = proxy.sharedMesh;
            Assert.That(baked, Is.Not.SameAs(_mesh));
            float furthest = Body.position.x;
            for (int i = 0; i < 120; i++)
            {
                bone.localPosition = Vector3.right * Mathf.Lerp(0f, 0.085f, i / 119f);
                Step(Origin);
                furthest = Mathf.Max(furthest, Body.position.x);
            }
            Assert.That(proxy.sharedMesh, Is.SameAs(baked), "更新变形时应复用碰撞网格。");
            Assert.That(furthest, Is.GreaterThan(Origin.x + 0.015f));
            Assert.That(_obstacle.GetComponents<Collider>(), Is.Empty);
            ((IDisposable)_tether).Dispose();
            _tether = null;
            yield return null;
            yield return null;
            Assert.That(!baked, Is.True);
            Assert.That(_mesh, Is.Not.Null, "来源网格属于资源，不能随代理销毁。");
        }

        [UnityTest]
        public IEnumerator MountScaleRebuildsPayloadCollisionAndKeepsTheRopeConnectedAtItsOriginalLength()
        {
            _obstacle = new GameObject("带大小系数的挂件");
            Transform anchor = new GameObject("Anchor").transform;
            anchor.SetParent(_obstacle.transform, false);
            anchor.position = Origin;
            Transform model = new GameObject("Model").transform;
            model.SetParent(_obstacle.transform, false);
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.SetParent(model, false);
            cube.transform.localScale = new Vector3(0.01f, 0.02f, 0.015f);
            UnityEngine.Object.DestroyImmediate(cube.GetComponent<Collider>());
            _definition = ScriptableObject.CreateInstance(Type.GetType("AccessoryDefinitionSO, Assembly-CSharp", true));
            Vector3 connection = Vector3.up * 0.01f;
            _definition.GetType().GetMethod("SetPlacement").Invoke(_definition,
                new object[] { Vector3.down * 0.08f, Vector3.zero, Vector3.one, connection });
            Component visual = _obstacle.AddComponent(Type.GetType("AccessoryVisualCtrl, Assembly-CSharp", true));
            visual.GetType().GetMethod("Initialize").Invoke(visual, new object[] { _definition, model, anchor, null });
            object point = Activator.CreateInstance(Type.GetType("AccessoryMountPoint, Assembly-CSharp", true));
            point.GetType().GetMethod("SetCordDimensions").Invoke(point, new object[] { 0.07f, 0.0012f });
            visual.GetType().GetMethod("BindMount").Invoke(visual, new object[] { null, point });
            visual.GetType().GetMethod("TickSimulation").Invoke(visual, new object[] { 1f / 60f });
            FieldInfo physicsField = visual.GetType().GetField("_physics", BindingFlags.Instance | BindingFlags.NonPublic);
            object first = physicsField.GetValue(visual);
            Rigidbody firstBody = (Rigidbody)first.GetType().GetProperty("Body").GetValue(first);
            Vector3 firstSize = firstBody.GetComponent<BoxCollider>().size;
            point.GetType().GetMethod("SetAccessoryScale").Invoke(point, new object[] { 2f });
            visual.GetType().GetMethod("TickSimulation").Invoke(visual, new object[] { 1f / 60f });
            object scaled = physicsField.GetValue(visual);
            Rigidbody body = (Rigidbody)scaled.GetType().GetProperty("Body").GetValue(scaled);
            Assert.That(scaled, Is.Not.SameAs(first));
            Assert.That((bool)first.GetType().GetProperty("IsDisposed").GetValue(first), Is.True);
            Assert.That(Vector3.Distance(body.GetComponent<BoxCollider>().size, firstSize * 2f), Is.LessThan(0.0001f));
            Assert.That(Vector3.Distance(model.localScale, Vector3.one * 2f), Is.LessThan(0.0001f));
            Vector3 end = (Vector3)scaled.GetType().GetMethod("GetNode").Invoke(scaled, new object[] { 7 });
            Assert.That(Vector3.Distance(model.TransformPoint(connection), end), Is.LessThan(0.0001f),
                "放大后穿绳连接点不能脱离绳尾。");
            Vector3 start = (Vector3)scaled.GetType().GetMethod("GetNode").Invoke(scaled, new object[] { 0 });
            Assert.That(Vector3.Distance(start, end), Is.InRange(0.057f, 0.06f), "大小倍数不能改变绳长。");
            Assert.That(_obstacle.GetComponentsInChildren<Collider>(), Is.Empty);
            yield return null;
        }

        private void CreateTether()
        {
            Type type = Type.GetType("PhysicsTether, Assembly-CSharp", true);
            _tether = Activator.CreateInstance(type, new object[] { new Pose(Origin, Quaternion.identity),
                new Pose(Origin + Vector3.down * 0.08f, Quaternion.identity),
                new Bounds(Vector3.zero, Vector3.one * 0.02f), Vector3.up * 0.01f, 0.07f, 0.0012f, 7 });
        }

        private Rigidbody Body
        {
            get { return (Rigidbody)_tether.GetType().GetProperty("Body").GetValue(_tether); }
        }

        private void Step(Vector3 anchor)
        {
            Call("Step", new Pose(anchor, Quaternion.identity), 1f / 60f, 1.5f);
        }

        private object Call(string method, params object[] arguments)
        {
            return _tether.GetType().GetMethod(method, BindingFlags.Public | BindingFlags.Instance).Invoke(_tether, arguments);
        }
    }
}
