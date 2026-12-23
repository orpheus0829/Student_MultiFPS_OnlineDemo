using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class PhysicsTether : IDisposable
{
    private sealed class Obstacle
    {
        public Transform Start;
        public Transform End;
        public Rigidbody Body;
        public Collider Collider;
        public Bounds Bounds;
        public float Radius;
        public Pose Previous;
        public Pose Target;
        public SkinnedMeshRenderer Skin;
        public Mesh BakedMesh;
        public Transform[] Bones;
        public Matrix4x4[] BonePoses;
        public float[] BlendWeights;
    }

    private const float StepTime = 1f / 180f;
    private readonly Scene _scene;
    private readonly PhysicsScene _physics;
    private readonly GameObject _root;
    private readonly Rigidbody _anchor;
    private readonly Rigidbody[] _links;
    private readonly CapsuleCollider[] _linkColliders;
    private readonly List<Obstacle> _obstacles = new List<Obstacle>();
    private readonly float _segmentLength;
    private readonly Vector3 _connection;
    private readonly PhysicsMaterial _material;
    private Pose _previousAnchor;
    private bool _disposed;

    public Rigidbody Body { get; private set; }
    public PhysicsScene PhysicsScene { get { return _physics; } }
    public int LinkCount { get { return _links.Length; } }
    public int ObstacleCount { get { return _obstacles.Count; } }
    public bool IsDisposed { get { return _disposed; } }
    public Vector3 Gravity { get; set; } = Physics.gravity;

    public PhysicsTether(Pose anchor, Pose bodyPose, Bounds bodyBounds, Vector3 connection,
        float length, float diameter, int segments = 7)
    {
        if (!float.IsFinite(length) || !float.IsFinite(diameter) || length < 0.0001f || diameter <= 0f ||
            !IsFinite(anchor.position) || !IsFinite(anchor.rotation) || !IsFinite(bodyPose.position) ||
            !IsFinite(bodyPose.rotation) || !IsFinite(bodyBounds.center) || !IsFinite(bodyBounds.size) || !IsFinite(connection))
        {
            throw new ArgumentException("物理绳需要有效位姿、正长度及直径。");
        }
        segments = Mathf.Clamp(segments, 2, 12);
        _segmentLength = length / segments;
        _connection = connection;
        _previousAnchor = anchor;
        _scene = SceneManager.CreateScene("SecondaryMotion_" + Guid.NewGuid().ToString("N"),
            new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        _physics = _scene.GetPhysicsScene();
        _root = new GameObject("独立装饰物理空间");
        _root.hideFlags = HideFlags.HideAndDontSave;
        SceneManager.MoveGameObjectToScene(_root, _scene);
        _material = new PhysicsMaterial("装饰碰撞") { dynamicFriction = 0.2f, staticFriction = 0.25f,
            bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Minimum, hideFlags = HideFlags.HideAndDontSave };
        _anchor = CreateBody("固定根部", true);
        _anchor.position = anchor.position;
        _anchor.rotation = anchor.rotation;
        _links = new Rigidbody[segments];
        _linkColliders = new CapsuleCollider[segments];
        Quaternion rotation = Quaternion.identity;
        Rigidbody previous = _anchor;
        for (int i = 0; i < segments; i++)
        {
            Rigidbody link = CreateBody("绳段_" + i, false);
            link.mass = 0.01f;
            link.position = anchor.position + Vector3.down * (_segmentLength * (i + 0.5f));
            link.rotation = rotation;
            CapsuleCollider collider = link.gameObject.AddComponent<CapsuleCollider>();
            collider.direction = 1;
            collider.radius = Mathf.Max(0.00015f, diameter * 0.5f);
            collider.height = _segmentLength + collider.radius * 2f;
            ConfigureCollider(collider);
            link.inertiaTensor = Vector3.one * 0.000002f;
            Connect(link, previous, Vector3.up * (_segmentLength * 0.5f),
                i == 0 ? Vector3.zero : Vector3.down * (_segmentLength * 0.5f));
            _links[i] = link;
            _linkColliders[i] = collider;
            previous = link;
        }
        Body = CreateBody("挂件本体", false);
        Body.mass = 0.035f;
        Body.rotation = bodyPose.rotation;
        Body.position = anchor.position + Vector3.down * length - Body.rotation * connection;
        BoxCollider bodyCollider = Body.gameObject.AddComponent<BoxCollider>();
        bodyCollider.center = bodyBounds.center;
        bodyCollider.size = Vector3.Max(bodyBounds.size, Vector3.one * 0.001f);
        ConfigureCollider(bodyCollider);
        Body.inertiaTensor = Vector3.Max(Body.inertiaTensor, Vector3.one * 0.000004f);
        Connect(Body, previous, connection, Vector3.down * (_segmentLength * 0.5f));
        for (int i = 0; i < _links.Length; i++)
        {
            Physics.IgnoreCollision(bodyCollider, _linkColliders[i]);
            for (int j = i + 1; j < _links.Length; j++)
            {
                Physics.IgnoreCollision(_linkColliders[i], _linkColliders[j]);
            }
        }
    }

    public void AddCapsule(Transform start, Transform end, float radius)
    {
        if (_disposed || !start || !end || !float.IsFinite(radius) || radius <= 0f)
        {
            return;
        }
        Obstacle obstacle = new Obstacle { Start = start, End = end, Radius = radius,
            Body = CreateBody("随动画移动的胶囊代理", true) };
        CapsuleCollider capsule = obstacle.Body.gameObject.AddComponent<CapsuleCollider>();
        capsule.direction = 1;
        obstacle.Collider = capsule;
        AddObstacle(obstacle);
    }

    public void AddBox(Transform source, Bounds localBounds)
    {
        if (_disposed || !source || !IsFinite(localBounds.center) || !IsFinite(localBounds.size))
        {
            return;
        }
        Obstacle obstacle = new Obstacle { Start = source, Bounds = localBounds,
            Body = CreateBody("随模型移动的盒形代理", true) };
        obstacle.Collider = obstacle.Body.gameObject.AddComponent<BoxCollider>();
        AddObstacle(obstacle);
    }

    public void AddMesh(Renderer source)
    {
        if (_disposed || !source)
        {
            return;
        }
        SkinnedMeshRenderer skin = source as SkinnedMeshRenderer;
        MeshFilter filter = source is MeshRenderer ? source.GetComponent<MeshFilter>() : null;
        Mesh mesh = skin ? skin.sharedMesh : filter ? filter.sharedMesh : null;
        if (!mesh || mesh.vertexCount == 0)
        {
            return;
        }
        Obstacle obstacle = new Obstacle { Start = source.transform, Skin = skin,
            Body = CreateBody("随模型移动的网格代理", true) };
        MeshCollider collider = obstacle.Body.gameObject.AddComponent<MeshCollider>();
        obstacle.Collider = collider;
        if (skin)
        {
            obstacle.BakedMesh = new Mesh { name = "独立碰撞网格", hideFlags = HideFlags.HideAndDontSave };
            obstacle.Bones = skin.bones;
            obstacle.BonePoses = new Matrix4x4[obstacle.Bones.Length];
            obstacle.BlendWeights = new float[mesh.blendShapeCount];
            RefreshSkinnedMesh(obstacle);
        }
        else
        {
            collider.sharedMesh = mesh;
        }
        AddObstacle(obstacle);
    }

    public void Step(Pose anchor, float deltaTime, float teleportDistance = 1.5f)
    {
        if (_disposed || !IsFinite(anchor.position) || !float.IsFinite(deltaTime) || deltaTime <= 0f)
        {
            return;
        }
        if ((anchor.position - _previousAnchor.position).sqrMagnitude > teleportDistance * teleportDistance ||
            !IsFinite(Body.position) || Vector3.Distance(Body.position, anchor.position) > _segmentLength * _links.Length + 2f)
        {
            Reset(anchor, Body.rotation);
        }
        float simulatedTime = Mathf.Min(deltaTime, 0.0666667f);
        int steps = Mathf.Clamp(Mathf.CeilToInt(simulatedTime / StepTime), 1, 12);
        for (int i = 0; i < _obstacles.Count; i++)
        {
            UpdateObstacle(_obstacles[i], out _obstacles[i].Target);
        }
        for (int step = 0; step < steps; step++)
        {
            float fraction = (step + 1f) / steps;
            _anchor.MovePosition(Vector3.Lerp(_previousAnchor.position, anchor.position, fraction));
            _anchor.MoveRotation(Quaternion.Slerp(_previousAnchor.rotation, anchor.rotation, fraction));
            for (int i = 0; i < _obstacles.Count; i++)
            {
                Obstacle obstacle = _obstacles[i];
                if (!obstacle.Collider.enabled)
                {
                    continue;
                }
                obstacle.Body.MovePosition(Vector3.Lerp(obstacle.Previous.position, obstacle.Target.position, fraction));
                obstacle.Body.MoveRotation(Quaternion.Slerp(obstacle.Previous.rotation, obstacle.Target.rotation, fraction));
            }
            Vector3 correction = Gravity - Physics.gravity;
            if (IsFinite(correction) && correction.sqrMagnitude > 0.000001f)
            {
                for (int i = 0; i < _links.Length; i++)
                {
                    _links[i].AddForce(correction, ForceMode.Acceleration);
                }
                Body.AddForce(correction, ForceMode.Acceleration);
            }
            _physics.Simulate(simulatedTime / steps);
        }
        _previousAnchor = anchor;
        for (int i = 0; i < _obstacles.Count; i++)
        {
            if (_obstacles[i].Collider.enabled)
            {
                _obstacles[i].Previous = _obstacles[i].Target;
            }
        }
    }

    public void Reset(Pose anchor, Quaternion bodyRotation)
    {
        if (_disposed)
        {
            return;
        }
        _anchor.position = anchor.position;
        _anchor.rotation = anchor.rotation;
        _previousAnchor = anchor;
        for (int i = 0; i < _links.Length; i++)
        {
            Rigidbody link = _links[i];
            link.position = anchor.position + Vector3.down * (_segmentLength * (i + 0.5f));
            link.rotation = Quaternion.identity;
            link.linearVelocity = Vector3.zero;
            link.angularVelocity = Vector3.zero;
        }
        Body.rotation = IsFinite(bodyRotation) ? bodyRotation : Quaternion.identity;
        Body.position = anchor.position + Vector3.down * (_segmentLength * _links.Length) - Body.rotation * _connection;
        Body.linearVelocity = Vector3.zero;
        Body.angularVelocity = Vector3.zero;
        foreach (Obstacle obstacle in _obstacles)
        {
            if (UpdateObstacle(obstacle, out Pose pose))
            {
                obstacle.Previous = pose;
                obstacle.Body.position = pose.position;
                obstacle.Body.rotation = pose.rotation;
            }
        }
    }

    public Vector3 GetNode(int index)
    {
        if (index <= 0)
        {
            return _anchor.position;
        }
        if (index >= _links.Length)
        {
            return Body.position + Body.rotation * _connection;
        }
        Rigidbody link = _links[index - 1];
        return link.position + link.rotation * (Vector3.down * (_segmentLength * 0.5f));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _root.SetActive(false);
        foreach (Obstacle obstacle in _obstacles)
        {
            if (!obstacle.BakedMesh)
            {
                continue;
            }
            ((MeshCollider)obstacle.Collider).sharedMesh = null;
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(obstacle.BakedMesh);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(obstacle.BakedMesh);
            }
        }
        if (Application.isPlaying)
        {
            UnityEngine.Object.Destroy(_root);
            UnityEngine.Object.Destroy(_material);
        }
        else
        {
            UnityEngine.Object.DestroyImmediate(_root);
            UnityEngine.Object.DestroyImmediate(_material);
        }
        if (_scene.IsValid() && _scene.isLoaded)
        {
            SceneManager.UnloadSceneAsync(_scene);
        }
    }

    private Rigidbody CreateBody(string name, bool kinematic)
    {
        GameObject node = new GameObject(name);
        node.hideFlags = HideFlags.HideAndDontSave;
        node.transform.SetParent(_root.transform, false);
        Rigidbody body = node.AddComponent<Rigidbody>();
        body.isKinematic = kinematic;
        body.useGravity = !kinematic;
        body.linearDamping = 0.8f;
        body.angularDamping = 2f;
        body.solverIterations = 24;
        body.solverVelocityIterations = 12;
        body.maxAngularVelocity = 35f;
        body.maxDepenetrationVelocity = 0.5f;
        body.sleepThreshold = 0.00001f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        return body;
    }

    private void ConfigureCollider(Collider collider)
    {
        collider.contactOffset = 0.00015f;
        collider.sharedMaterial = _material;
    }

    private void Connect(Rigidbody body, Rigidbody connected, Vector3 anchor, Vector3 connectedAnchor)
    {
        ConfigurableJoint joint = body.gameObject.AddComponent<ConfigurableJoint>();
        joint.connectedBody = connected;
        joint.autoConfigureConnectedAnchor = false;
        joint.anchor = anchor;
        joint.connectedAnchor = connectedAnchor;
        joint.xMotion = ConfigurableJointMotion.Locked;
        joint.yMotion = ConfigurableJointMotion.Locked;
        joint.zMotion = ConfigurableJointMotion.Locked;
        joint.angularXMotion = ConfigurableJointMotion.Free;
        joint.angularYMotion = ConfigurableJointMotion.Free;
        joint.angularZMotion = ConfigurableJointMotion.Free;
        joint.enableCollision = false;
        joint.enablePreprocessing = false;
        joint.projectionMode = JointProjectionMode.PositionAndRotation;
        joint.projectionDistance = 0.001f;
        joint.projectionAngle = 5f;
    }

    private void AddObstacle(Obstacle obstacle)
    {
        ConfigureCollider(obstacle.Collider);
        _obstacles.Add(obstacle);
        if (UpdateObstacle(obstacle, out Pose pose))
        {
            obstacle.Previous = pose;
            obstacle.Body.position = pose.position;
            obstacle.Body.rotation = pose.rotation;
        }
        Physics.IgnoreCollision(_linkColliders[0], obstacle.Collider);
    }

    private bool UpdateObstacle(Obstacle obstacle, out Pose pose)
    {
        pose = default;
        bool visible = obstacle.Start && obstacle.Start.gameObject.activeInHierarchy &&
            (!obstacle.End || obstacle.End.gameObject.activeInHierarchy);
        obstacle.Collider.enabled = visible;
        if (!visible)
        {
            return false;
        }
        if (obstacle.End)
        {
            Vector3 delta = obstacle.End.position - obstacle.Start.position;
            CapsuleCollider capsule = (CapsuleCollider)obstacle.Collider;
            float height = delta.magnitude + obstacle.Radius * 2f;
            if (!Mathf.Approximately(capsule.radius, obstacle.Radius))
            {
                capsule.radius = obstacle.Radius;
            }
            if (Mathf.Abs(capsule.height - height) > 0.0001f)
            {
                capsule.height = height;
            }
            pose = new Pose((obstacle.Start.position + obstacle.End.position) * 0.5f,
                delta.sqrMagnitude > 0.00000001f ? Quaternion.FromToRotation(Vector3.up, delta) : Quaternion.identity);
        }
        else if (obstacle.Collider is MeshCollider)
        {
            if (obstacle.Skin)
            {
                RefreshSkinnedMesh(obstacle);
            }
            obstacle.Body.transform.localScale = obstacle.Start.lossyScale;
            pose = new Pose(obstacle.Start.position, obstacle.Start.rotation);
        }
        else
        {
            BoxCollider box = (BoxCollider)obstacle.Collider;
            Vector3 scale = obstacle.Start.lossyScale;
            scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            Vector3 size = Vector3.Max(Vector3.Scale(obstacle.Bounds.size, scale), Vector3.one * 0.0001f);
            if ((box.size - size).sqrMagnitude > 0.00000001f)
            {
                box.size = size;
            }
            pose = new Pose(obstacle.Start.TransformPoint(obstacle.Bounds.center), obstacle.Start.rotation);
        }
        return true;
    }

    private void RefreshSkinnedMesh(Obstacle obstacle)
    {
        bool changed = !((MeshCollider)obstacle.Collider).sharedMesh;
        Matrix4x4 toLocal = obstacle.Start.worldToLocalMatrix;
        for (int i = 0; i < obstacle.Bones.Length; i++)
        {
            Transform bone = obstacle.Bones[i];
            Matrix4x4 pose = bone ? toLocal * bone.localToWorldMatrix : Matrix4x4.identity;
            changed |= obstacle.BonePoses[i] != pose;
            obstacle.BonePoses[i] = pose;
        }
        for (int i = 0; i < obstacle.BlendWeights.Length; i++)
        {
            float weight = obstacle.Skin.GetBlendShapeWeight(i);
            changed |= !Mathf.Approximately(weight, obstacle.BlendWeights[i]);
            obstacle.BlendWeights[i] = weight;
        }
        if (changed)
        {
            MeshCollider collider = (MeshCollider)obstacle.Collider;
            collider.sharedMesh = null;
            obstacle.Skin.BakeMesh(obstacle.BakedMesh, false);
            collider.sharedMesh = obstacle.BakedMesh;
        }
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }

    private static bool IsFinite(Quaternion value)
    {
        return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z) && float.IsFinite(value.w);
    }
}
