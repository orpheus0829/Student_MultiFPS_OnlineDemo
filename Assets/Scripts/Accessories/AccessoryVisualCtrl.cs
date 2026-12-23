using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(1600)]
[DisallowMultipleComponent]
public sealed class AccessoryVisualCtrl : MonoBehaviour
{
    private const int CordSegments = 24;
    private AccessoryDefinitionSO _definition;
    private Transform _model;
    private Transform _anchor;
    private Transform _socket;
    private TubePathRenderer _cord;
    private AccessoryMountBinding _binding;
    private AccessoryMountPoint _mount;
    private PhysicsTether _physics;
    private Animator _collisionAnimator;
    private SkinnedMeshRenderer _collisionSkin;
    private BoxCollider _supportSurface;
    private float _physicsLength;
    private float _physicsWidth;
    private float _physicsScale;
    private Vector3 _socketScale = Vector3.one;
    private Vector3 _cordExitEulerAngles;
    private bool _needsPoseReset = true;
    private readonly Vector3[] _linePoints = new Vector3[CordSegments];

    private void OnEnable()
    {
        ResetPose();
    }

    private void LateUpdate()
    {
        if (Application.isPlaying)
        {
            TickSimulation(Time.deltaTime);
        }
    }

    private void OnDisable()
    {
        ReleasePhysics();
        if (_cord)
        {
            _cord.SetVisible(false);
        }
        SetSocketVisible(false);
    }

    private void OnDestroy()
    {
        ReleasePhysics();
    }

    public void ConfigureBodyCollision(Animator animator, SkinnedMeshRenderer firstPersonSkin)
    {
        _collisionAnimator = animator;
        _collisionSkin = firstPersonSkin;
        ReleasePhysics();
    }

    public void ConfigureSupportSurface(BoxCollider surface)
    {
        if (_supportSurface == surface) return;
        _supportSurface = surface;
        ReleasePhysics();
    }

    public void Initialize(AccessoryDefinitionSO definition, Transform modelWrapper, Transform anchor, TubePathRenderer cord)
    {
        if (!definition || !modelWrapper || !anchor)
        {
            throw new ArgumentException("挂件表现需要数据、模型容器与附着位置。");
        }
        if (_cord && _cord != cord)
        {
            _cord.SetVisible(false);
        }
        _definition = definition;
        _model = modelWrapper;
        _anchor = anchor;
        _binding = null;
        _mount = null;
        _needsPoseReset = true;
        _cord = cord;
        if (_cord)
        {
            _cord.Width = definition.CordWidth;
            _cord.Color = definition.CordColor;
        }
        ResetPose();
    }

    public void ResetPose()
    {
        if (!_definition || !_model || !_anchor)
        {
            return;
        }
        if (!UpdateMount())
        {
            return;
        }
        if (_physics != null)
        {
            _physics.Reset(new Pose(GetFreeAnchor(), _anchor.rotation),
                _anchor.rotation * Quaternion.Euler(_definition.ModelEulerAngles));
        }
        ApplyPose();
    }

    public void TickSimulation(float deltaTime)
    {
        if (!_definition || !_model || !_anchor)
        {
            if (_cord)
            {
                _cord.SetVisible(false);
            }
            SetSocketVisible(false);
            return;
        }
        if (!UpdateMount())
        {
            return;
        }
        if (Application.isPlaying)
        {
            TickPhysics(deltaTime);
            return;
        }
        ApplyPose();
    }

    public void BindMount(AccessoryMountBinding binding, AccessoryMountPoint mount)
    {
        _binding = binding;
        _mount = mount;
        ResetPose();
    }

    public void BindSocket(Transform socket)
    {
        if (_socket && _socket != socket)
        {
            _socket.gameObject.SetActive(false);
        }
        _socket = socket;
        RefreshSocket();
    }

    public void ConfigureSocket(Vector3 socketScale, Vector3 exitEulerAngles)
    {
        if (!IsFinite(socketScale) || !IsFinite(exitEulerAngles) ||
            socketScale.x <= 0f || socketScale.y <= 0f || socketScale.z <= 0f)
        {
            throw new ArgumentException("底座缩放必须大于零，出绳方向必须是有效旋转。");
        }
        _socketScale = socketScale;
        _cordExitEulerAngles = exitEulerAngles;
        ResetPose();
    }

    private bool UpdateMount()
    {
        if (_mount != null)
        {
            _socketScale = _mount.SocketScale;
            _cordExitEulerAngles = _mount.CordExitEulerAngles;
        }
        if (_binding != null && _mount != null && _anchor)
        {
            if (!_binding.IsVisible || !_binding.SupportsPoint(_mount))
            {
                if (_cord)
                {
                    _cord.SetVisible(false);
                }
                SetSocketVisible(false);
                _model.gameObject.SetActive(false);
                _needsPoseReset = true;
                return false;
            }
            Pose pose = _binding.GetPose(_mount);
            _anchor.SetPositionAndRotation(pose.position, pose.rotation);
        }
        _model.gameObject.SetActive(true);
        if (_needsPoseReset)
        {
            if (_physics != null)
            {
                _physics.Reset(new Pose(GetFreeAnchor(), _anchor.rotation),
                    _anchor.rotation * Quaternion.Euler(_definition.ModelEulerAngles));
            }
            _needsPoseReset = false;
        }
        return true;
    }

    private void ApplyPose()
    {
        _model.localScale = GetModelScale();
        Quaternion rotation = _anchor.rotation * Quaternion.Euler(_definition.ModelEulerAngles);
        Vector3 direction = GetRestDirection();
        rotation = Quaternion.FromToRotation(_anchor.rotation * _definition.RestDirection, direction) * rotation;
        _model.SetPositionAndRotation(Vector3.zero, rotation);
        Vector3 position = GetFreeAnchor() + direction * (GetCordLength() - GetFixedLength()) -
            _model.TransformVector(_definition.CordPoint);
        _model.SetPositionAndRotation(position, rotation);
        RefreshSocket();
        if (!_cord)
        {
            return;
        }
        _cord.SetVisible(isActiveAndEnabled);
        Vector3 end = _model.TransformPoint(_definition.CordPoint);
        _linePoints[0] = _anchor.position;
        _linePoints[1] = Vector3.Lerp(_anchor.position, GetFreeAnchor(), 0.5f);
        for (int i = 2; i < _linePoints.Length; i++)
        {
            _linePoints[i] = Vector3.Lerp(GetFreeAnchor(), end, (i - 2f) / (_linePoints.Length - 3f));
        }
        _cord.Width = GetCordWidth();
        _cord.SetPositions(_linePoints);
    }

    private Vector3 GetFreeAnchor()
    {
        return _anchor.position + GetExitDirection() * GetFixedLength();
    }

    private Vector3 GetExitDirection()
    {
        return _anchor.rotation * Quaternion.Euler(_cordExitEulerAngles) * Vector3.forward;
    }

    private float GetFixedLength()
    {
        return _definition.GetCordExitLengthForLength(_socketScale, _cordExitEulerAngles, GetCordLength());
    }

    private float GetCordLength()
    {
        return _mount != null && _mount.CordLength > 0f ? _mount.CordLength : _definition.Cord.Length;
    }

    private float GetCordWidth()
    {
        return _mount != null && _mount.CordWidth > 0f ? _mount.CordWidth : _definition.CordWidth;
    }

    private float GetAccessoryScale()
    {
        return _mount != null ? _mount.AccessoryScale : 1f;
    }

    private Vector3 GetModelScale()
    {
        return _definition.ModelScale * GetAccessoryScale();
    }

    private void TickPhysics(float deltaTime)
    {
        float length = GetCordLength() - GetFixedLength();
        float width = GetCordWidth();
        if (_physics == null || Mathf.Abs(length - _physicsLength) > 0.000001f ||
            Mathf.Abs(width - _physicsWidth) > 0.000001f ||
            Mathf.Abs(GetAccessoryScale() - _physicsScale) > 0.000001f)
        {
            ReleasePhysics();
            _model.localScale = GetModelScale();
            _physics = new PhysicsTether(new Pose(GetFreeAnchor(), _anchor.rotation),
                new Pose(_model.position, _anchor.rotation * Quaternion.Euler(_definition.ModelEulerAngles)),
                CaptureBodyBounds(), Vector3.Scale(_definition.CordPoint, GetModelScale()), length, width);
            _physicsLength = length;
            _physicsWidth = width;
            _physicsScale = GetAccessoryScale();
            _binding?.AddCollisionShapes(_physics);
            AddBodyCollisionShapes(_physics);
            if (_supportSurface)
            {
                _physics.AddBox(_supportSurface.transform,
                    new Bounds(_supportSurface.center, _supportSurface.size));
            }
        }
        _physics.Gravity = _definition.Cord.Gravity;
        _physics.Step(new Pose(GetFreeAnchor(), _anchor.rotation), deltaTime, _definition.Cord.TeleportDistance);
        _model.SetPositionAndRotation(_physics.Body.position, _physics.Body.rotation);
        _model.localScale = GetModelScale();
        RefreshSocket();
        if (_cord)
        {
            _cord.Width = width;
            _cord.SetVisible(isActiveAndEnabled);
            _linePoints[0] = _anchor.position;
            for (int i = 1; i < _linePoints.Length; i++)
            {
                float sample = (i - 1f) / (_linePoints.Length - 2f) * _physics.LinkCount;
                int index = Mathf.FloorToInt(sample);
                Vector3 start = _physics.GetNode(index);
                Vector3 end = _physics.GetNode(index + 1);
                Vector3 before = _physics.GetNode(index - 1);
                Vector3 after = _physics.GetNode(index + 2);
                float fraction = sample - index;
                float square = fraction * fraction;
                float cube = square * fraction;
                _linePoints[i] = (2f * cube - 3f * square + 1f) * start + (-2f * cube + 3f * square) * end +
                    (cube - 2f * square + fraction) * (end - before) * 0.5f +
                    (cube - square) * (after - start) * 0.5f;
            }
            _cord.SetPositions(_linePoints);
        }
    }

    private Bounds CaptureBodyBounds()
    {
        bool initialized = false;
        Bounds bounds = new Bounds(Vector3.zero, Vector3.one * 0.01f);
        foreach (Renderer renderer in _model.GetComponentsInChildren<Renderer>(true))
        {
            if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))
            {
                continue;
            }
            Bounds local = renderer.localBounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 point = _model.InverseTransformPoint(renderer.transform.TransformPoint(corner));
                point = Vector3.Scale(point, GetModelScale());
                if (!initialized)
                {
                    bounds = new Bounds(point, Vector3.zero);
                    initialized = true;
                }
                else
                {
                    bounds.Encapsulate(point);
                }
            }
        }
        return bounds;
    }

    private void AddBodyCollisionShapes(PhysicsTether tether)
    {
        if (!_collisionAnimator)
        {
            return;
        }
        Transform[] bones = new Transform[(int)HumanBodyBones.LastBone];
        if (_collisionSkin)
        {
            Dictionary<string, Transform> skinBones = new Dictionary<string, Transform>();
            foreach (Transform bone in _collisionSkin.bones)
            {
                if (bone)
                {
                    skinBones[bone.name] = bone;
                }
            }
            AssignCollisionBone(bones, skinBones, HumanBodyBones.Hips, "pelvis");
            AssignCollisionBone(bones, skinBones, HumanBodyBones.Head, "head");
            AssignCollisionBone(bones, skinBones, HumanBodyBones.LeftUpperArm, "upperarm_l");
            AssignCollisionBone(bones, skinBones, HumanBodyBones.LeftLowerArm, "lowerarm_l");
            AssignCollisionBone(bones, skinBones, HumanBodyBones.LeftHand, "hand_l");
            AssignCollisionBone(bones, skinBones, HumanBodyBones.LeftMiddleProximal, "middle_01_l");
            AssignCollisionBone(bones, skinBones, HumanBodyBones.RightUpperArm, "upperarm_r");
            AssignCollisionBone(bones, skinBones, HumanBodyBones.RightLowerArm, "lowerarm_r");
            AssignCollisionBone(bones, skinBones, HumanBodyBones.RightHand, "hand_r");
            AssignCollisionBone(bones, skinBones, HumanBodyBones.RightMiddleProximal, "middle_01_r");
        }
        else if (_collisionAnimator.isHuman)
        {
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i] = _collisionAnimator.GetBoneTransform((HumanBodyBones)i);
            }
        }
        Transform hips = bones[(int)HumanBodyBones.Hips];
        Transform head = bones[(int)HumanBodyBones.Head];
        float scale = hips && head ? Mathf.Max(0.1f, Vector3.Distance(hips.position, head.position) / 0.65f) : 1f;
        AddCollisionCapsule(tether, bones, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.033f * scale);
        AddCollisionCapsule(tether, bones, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.026f * scale);
        AddCollisionCapsule(tether, bones, HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal, 0.024f * scale);
        AddCollisionCapsule(tether, bones, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.033f * scale);
        AddCollisionCapsule(tether, bones, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.026f * scale);
        AddCollisionCapsule(tether, bones, HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal, 0.024f * scale);
        if (_collisionSkin)
        {
            return;
        }
        AddCollisionCapsule(tether, bones, HumanBodyBones.Hips, HumanBodyBones.Spine, 0.105f * scale);
        AddCollisionCapsule(tether, bones, HumanBodyBones.Spine, HumanBodyBones.Chest, 0.105f * scale);
        AddCollisionCapsule(tether, bones, HumanBodyBones.Chest, HumanBodyBones.UpperChest, 0.095f * scale);
        AddCollisionCapsule(tether, bones, HumanBodyBones.Neck, HumanBodyBones.Head, 0.062f * scale);
        AddCollisionCapsule(tether, bones, HumanBodyBones.Head, HumanBodyBones.Head, 0.075f * scale);
        AddCollisionCapsule(tether, bones, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.065f * scale);
        AddCollisionCapsule(tether, bones, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 0.042f * scale);
        AddCollisionCapsule(tether, bones, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.065f * scale);
        AddCollisionCapsule(tether, bones, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 0.042f * scale);
    }

    private static void AssignCollisionBone(Transform[] bones, Dictionary<string, Transform> skinBones,
        HumanBodyBones bone, string boneName)
    {
        if (skinBones.TryGetValue(boneName, out Transform source))
        {
            bones[(int)bone] = source;
        }
    }

    private static void AddCollisionCapsule(PhysicsTether tether, Transform[] bones,
        HumanBodyBones start, HumanBodyBones end, float radius)
    {
        Transform first = bones[(int)start];
        Transform second = bones[(int)end];
        if (first)
        {
            tether.AddCapsule(first, second ? second : first, radius);
        }
    }

    private void ReleasePhysics()
    {
        _physics?.Dispose();
        _physics = null;
    }

    private Vector3 GetRestDirection()
    {
        Vector3 gravity = _definition.Cord.Gravity;
        return gravity.sqrMagnitude > 0.00000001f ? gravity.normalized : _anchor.rotation * _definition.RestDirection;
    }

    private void RefreshSocket()
    {
        if (!_socket)
        {
            return;
        }
        bool visible = _definition && _anchor &&
            _model && _model.gameObject.activeSelf && isActiveAndEnabled;
        SetSocketVisible(visible);
        if (!visible)
        {
            return;
        }
        _socket.SetPositionAndRotation(_anchor.position, _anchor.rotation);
        Vector3 size = _definition.GetSocketSizeForLength(_socketScale, GetCordLength());
        Vector3 parentScale = _socket.parent ? _socket.parent.lossyScale : Vector3.one;
        _socket.localScale = new Vector3(
            size.x / Mathf.Max(Mathf.Abs(parentScale.x), 0.000001f),
            size.y / Mathf.Max(Mathf.Abs(parentScale.y), 0.000001f),
            size.z / Mathf.Max(Mathf.Abs(parentScale.z), 0.000001f));
    }

    private void SetSocketVisible(bool visible)
    {
        if (_socket)
        {
            _socket.gameObject.SetActive(visible);
        }
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}
