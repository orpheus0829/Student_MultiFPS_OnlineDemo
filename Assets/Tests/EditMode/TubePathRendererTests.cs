using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class TubePathRendererTests
    {
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private GameObject _root;

        [TearDown]
        public void TearDown()
        {
            if (_root)
            {
                UnityEngine.Object.DestroyImmediate(_root);
            }
            foreach (Mesh mesh in _meshes)
            {
                if (mesh)
                {
                    UnityEngine.Object.DestroyImmediate(mesh);
                }
            }
            _meshes.Clear();
        }

        [TestCase(1f, 0f, 0f)]
        [TestCase(0f, 1f, 0f)]
        [TestCase(0f, 0f, 1f)]
        [TestCase(1f, 2f, 3f)]
        public void StraightPath_HasCircularThicknessAndClosedEndsFromEveryDirection(float x, float y, float z)
        {
            Component tube = CreateTube();
            Vector3 start = new Vector3(0.4f, -0.7f, 1.2f);
            Vector3 end = start + new Vector3(x, y, z).normalized * 1.3f;
            SetWidth(tube, 0.18f);

            Invoke(tube, "SetPositions", new Vector3[] { start, end });

            AssertWorldCylinder(tube, start, end, 0.18f);
            Assert.That(tube.GetComponent<MeshRenderer>().enabled, Is.True);
        }

        [Test]
        public void RotatedNonuniformParent_PreservesWorldDiameterAndPathEndpoints()
        {
            Component tube = CreateTube();
            _root.transform.SetPositionAndRotation(new Vector3(2.3f, -1.7f, 0.9f), Quaternion.Euler(38f, 71f, -26f));
            _root.transform.localScale = new Vector3(2.4f, 0.45f, 1.7f);
            tube.transform.localPosition = new Vector3(0.2f, -0.4f, 0.1f);
            tube.transform.localRotation = Quaternion.Euler(-21f, 38f, 62f);
            tube.transform.localScale = new Vector3(0.7f, 1.2f, 0.8f);
            Vector3 start = new Vector3(-0.3f, 2.1f, -1.4f);
            Vector3 end = start + new Vector3(0.8f, -0.3f, 1.1f);
            SetWidth(tube, 0.12f);

            Invoke(tube, "SetPositions", new Vector3[] { start, end });

            AssertWorldCylinder(tube, start, end, 0.12f);
            AssertVector((Vector3)Invoke(tube, "GetPosition", 0), start);
            AssertVector((Vector3)Invoke(tube, "GetPosition", 1), end);
        }

        [Test]
        public void CoincidentAndReversingPoints_KeepFiniteGeometryAndPreserveOriginalPath()
        {
            Component tube = CreateTube();
            Vector3[] path =
            {
                Vector3.zero, Vector3.zero, Vector3.up, Vector3.up,
                Vector3.zero, Vector3.down, Vector3.down, Vector3.right
            };
            SetWidth(tube, 0.08f);

            Invoke(tube, "SetPositions", path);

            Assert.That(Read<int>(tube, "PositionCount"), Is.EqualTo(path.Length));
            for (int i = 0; i < path.Length; i++)
            {
                AssertVector((Vector3)Invoke(tube, "GetPosition", i), path[i]);
            }
            Mesh mesh = GetMesh(tube);
            Assert.That(mesh.vertexCount, Is.GreaterThan(0));
            Assert.That(mesh.triangles.Length, Is.GreaterThan(0));
            AssertFiniteMesh(mesh);

            Invoke(tube, "SetPositions", new Vector3[] { Vector3.one, Vector3.one, Vector3.one });

            Assert.That(Read<int>(tube, "PositionCount"), Is.EqualTo(3));
            Assert.That(GetMesh(tube).vertexCount, Is.Zero);
            Assert.That(tube.GetComponent<MeshRenderer>().enabled, Is.False);
        }

        [Test]
        public void ShorterPathVisibilityAndClear_RemovePreviousGeometryAndRestoreCleanly()
        {
            Component tube = CreateTube();
            SetWidth(tube, 0.1f);
            Invoke(tube, "SetPositions", new Vector3[]
            {
                Vector3.zero, Vector3.right * 20f, Vector3.up * 30f, Vector3.forward * 40f
            });
            GetMesh(tube);
            Vector3 start = new Vector3(-0.3f, 0.2f, -0.1f);
            Vector3 end = start + Vector3.up * 0.7f;

            Invoke(tube, "SetPositions", new Vector3[] { start, end });

            Assert.That(Read<int>(tube, "PositionCount"), Is.EqualTo(2));
            AssertWorldCylinder(tube, start, end, 0.1f);
            Invoke(tube, "SetVisible", false);
            Assert.That(tube.GetComponent<MeshRenderer>().enabled, Is.False);
            Invoke(tube, "SetVisible", true);
            Assert.That(tube.GetComponent<MeshRenderer>().enabled, Is.True);
            Invoke(tube, "Clear");
            Assert.That(Read<int>(tube, "PositionCount"), Is.Zero);
            Assert.That(GetMesh(tube).vertexCount, Is.Zero);
            Assert.That(tube.GetComponent<MeshRenderer>().enabled, Is.False);

            Invoke(tube, "SetPositions", new Vector3[] { start, end });

            AssertWorldCylinder(tube, start, end, 0.1f);
            Assert.That(tube.GetComponent<MeshRenderer>().enabled, Is.True);
        }

        [Test]
        public void DestroyedRenderer_ReleasesItsTemporaryMesh()
        {
            Component tube = CreateTube();
            Invoke(tube, "SetPositions", new Vector3[] { Vector3.zero, Vector3.up });
            Mesh mesh = GetMesh(tube);

            UnityEngine.Object.DestroyImmediate(tube.gameObject);

            Assert.That(!mesh, Is.True, "销毁圆绳显示组件必须释放临时网格。");
        }

        private Component CreateTube()
        {
            _root = new GameObject("TubePathRendererTests");
            GameObject geometry = new GameObject("Tube");
            geometry.transform.SetParent(_root.transform, false);
            return geometry.AddComponent(FindType("TubePathRenderer"));
        }

        private Mesh GetMesh(Component tube)
        {
            Mesh mesh = Read<Mesh>(tube, "Mesh");
            Assert.That(mesh, Is.Not.Null);
            Assert.That(tube.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(mesh));
            if (!_meshes.Contains(mesh))
            {
                _meshes.Add(mesh);
            }
            return mesh;
        }

        private void AssertWorldCylinder(Component tube, Vector3 start, Vector3 end, float diameter)
        {
            Mesh mesh = GetMesh(tube);
            Assert.That(mesh.vertexCount, Is.GreaterThan(0));
            AssertFiniteMesh(mesh);
            Vector3 direction = (end - start).normalized;
            float length = Vector3.Distance(start, end);
            float tolerance = 0.0001f;
            Vector3[] worldVertices = mesh.vertices;
            float minimum = float.PositiveInfinity;
            float maximum = float.NegativeInfinity;
            for (int i = 0; i < worldVertices.Length; i++)
            {
                worldVertices[i] = tube.transform.TransformPoint(worldVertices[i]);
                Vector3 offset = worldVertices[i] - start;
                float along = Vector3.Dot(offset, direction);
                minimum = Mathf.Min(minimum, along);
                maximum = Mathf.Max(maximum, along);
                Assert.That((offset - direction * along).magnitude, Is.LessThanOrEqualTo(diameter * 0.5f + tolerance));
            }
            Assert.That(minimum, Is.EqualTo(0f).Within(tolerance));
            Assert.That(maximum, Is.EqualTo(length).Within(tolerance));
            Vector3 reference = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 firstAxis = Vector3.Cross(direction, reference).normalized;
            Vector3 secondAxis = Vector3.Cross(direction, firstAxis);
            for (int view = 0; view < 12; view++)
            {
                float angle = view * Mathf.PI / 12f;
                Vector3 across = firstAxis * Mathf.Cos(angle) + secondAxis * Mathf.Sin(angle);
                float lowest = float.PositiveInfinity;
                float highest = float.NegativeInfinity;
                foreach (Vector3 point in worldVertices)
                {
                    float projection = Vector3.Dot(point - start, across);
                    lowest = Mathf.Min(lowest, projection);
                    highest = Mathf.Max(highest, projection);
                }
                Assert.That(highest - lowest, Is.InRange(diameter * 0.94f, diameter + tolerance),
                    "圆绳从任意横向观察都必须保持厚度，不能退化为面片。");
            }
            bool hasStartCap = false;
            bool hasEndCap = false;
            int[] triangles = mesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 first = worldVertices[triangles[i]];
                Vector3 second = worldVertices[triangles[i + 1]];
                Vector3 third = worldVertices[triangles[i + 2]];
                Vector3 normal = Vector3.Cross(second - first, third - first);
                if (Mathf.Abs(Vector3.Dot(first - start, direction)) < tolerance &&
                    Mathf.Abs(Vector3.Dot(second - start, direction)) < tolerance &&
                    Mathf.Abs(Vector3.Dot(third - start, direction)) < tolerance)
                {
                    hasStartCap |= Vector3.Dot(normal, direction) < -0.00000001f;
                }
                if (Mathf.Abs(Vector3.Dot(first - end, direction)) < tolerance &&
                    Mathf.Abs(Vector3.Dot(second - end, direction)) < tolerance &&
                    Mathf.Abs(Vector3.Dot(third - end, direction)) < tolerance)
                {
                    hasEndCap |= Vector3.Dot(normal, direction) > 0.00000001f;
                }
            }
            Assert.That(hasStartCap && hasEndCap, Is.True, "圆绳两端必须由朝外的有效三角面封口。");
        }

        private static void AssertFiniteMesh(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Assert.That(normals.Length, Is.EqualTo(vertices.Length));
            foreach (Vector3 vertex in vertices)
            {
                AssertFinite(vertex);
            }
            foreach (Vector3 normal in normals)
            {
                AssertFinite(normal);
                Assert.That(normal.sqrMagnitude, Is.EqualTo(1f).Within(0.001f));
            }
            AssertFinite(mesh.bounds.center);
            AssertFinite(mesh.bounds.size);
            int[] triangles = mesh.triangles;
            Assert.That(triangles.Length % 3, Is.Zero);
            foreach (int index in triangles)
            {
                Assert.That(index, Is.InRange(0, vertices.Length - 1));
            }
        }

        private static void AssertFinite(Vector3 value)
        {
            Assert.That(float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z), Is.True);
        }

        private static void AssertVector(Vector3 actual, Vector3 expected)
        {
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(0.0001f));
        }

        private static void SetWidth(Component tube, float width)
        {
            tube.GetType().GetProperty("Width").SetValue(tube, width);
        }

        private static T Read<T>(object target, string property)
        {
            return (T)target.GetType().GetProperty(property).GetValue(target);
        }

        private static object Invoke(object target, string method, params object[] arguments)
        {
            return target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public).Invoke(target, arguments);
        }

        private static Type FindType(string name)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(name, false);
                if (type != null)
                {
                    return type;
                }
            }
            Assert.Fail("Missing type: " + name);
            return null;
        }
    }
}
