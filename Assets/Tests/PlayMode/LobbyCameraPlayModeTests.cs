using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class LobbyCameraPlayModeTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject _owner;
        private GameObject _other;
        private GameObject _wall;
        private Component _controller;
        private Component _input;
        private Camera _camera;
        private Renderer _body;
        private Renderer _alreadyHidden;
        private Camera _observer;
        private bool _sawLocalRender;
        private bool _sawObserverRender;
        private bool _localBodyHidden;
        private bool _observerBodyVisible;
        private bool _otherBodyVisible;
        private object _inputManager;
        private object _previousCatalog;
        private CursorLockMode _previousCursorLock;
        private bool _previousCursorVisible;

        [SetUp]
        public void SetUp()
        {
            _sawLocalRender = false;
            _sawObserverRender = false;
            _localBodyHidden = false;
            _observerBodyVisible = false;
            _otherBodyVisible = false;
            _previousCursorLock = Cursor.lockState;
            _previousCursorVisible = Cursor.visible;
            _inputManager = RuntimeType("InputMgr").GetProperty("instance",
                BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
            _previousCatalog = _inputManager.GetType().GetField("_catalog", Private).GetValue(_inputManager);
            _owner = new GameObject("大厅相机本地角色测试");
            _owner.SetActive(false);
            _body = CreateBody(_owner.transform, "自己的身体");
            _alreadyHidden = CreateBody(_owner.transform, "原本隐藏的部件");
            _alreadyHidden.forceRenderingOff = true;
            _other = new GameObject("另一个大厅角色");
            _other.transform.position = Vector3.right * 5f;
            CreateBody(_other.transform, "其他角色身体");
            _input = _owner.AddComponent(RuntimeType("LobbyPlayerInputCtrl"));
            GameObject cameraObject = new GameObject("本地大厅相机", typeof(Camera));
            cameraObject.transform.SetParent(_owner.transform, false);
            _camera = cameraObject.GetComponent<Camera>();
            _camera.nearClipPlane = 0.12f;
            _controller = _owner.AddComponent(RuntimeType("LobbyPlayerCameraCtrl"));
            _owner.SetActive(true);
        }

        [TearDown]
        public void TearDown()
        {
            RuntimeType("CameraControlAuthority").GetMethod("Release").Invoke(null, new object[] { this });
            RenderPipelineManager.beginCameraRendering -= ObserveCameraRendering;
            if (_observer)
            {
                UnityEngine.Object.DestroyImmediate(_observer.gameObject);
            }
            UnityEngine.Object.DestroyImmediate(_owner);
            UnityEngine.Object.DestroyImmediate(_other);
            if (_wall)
            {
                UnityEngine.Object.DestroyImmediate(_wall);
            }
            _inputManager.GetType().GetMethod("Configure").Invoke(_inputManager, new[] { _previousCatalog });
            Cursor.lockState = _previousCursorLock;
            Cursor.visible = _previousCursorVisible;
        }

        [UnityTest]
        public IEnumerator ZoomHidesOnlyTheOwnerAndRestoresVisibilityAndDistanceOnExit()
        {
            int mask = _camera.cullingMask;
            float maximumDistance = Read<float>("_targetZoomDistance");
            ZoomIn();
            yield return WaitForFirstPerson();

            Assert.That(_body.forceRenderingOff, Is.False);
            Assert.That(_other.GetComponentInChildren<Renderer>().forceRenderingOff, Is.False);
            Assert.That(_camera.cullingMask, Is.EqualTo(mask));
            Assert.That(Vector3.Distance(_camera.transform.position,
                _owner.transform.position + new Vector3(0f, 1.3f, 0f)), Is.LessThan(0.001f));

            Call(_controller, "AdjustDistance", -1f);
            Assert.That(IsFirstPerson(), Is.False);
            Assert.That(_body.forceRenderingOff, Is.False);
            Assert.That(_alreadyHidden.forceRenderingOff, Is.True);
            Assert.That(_camera.nearClipPlane, Is.EqualTo(0.12f).Within(0.001f));
            yield return null;
            Assert.That(IsFirstPerson(), Is.False, "向外拉远不能在同一边界立刻重新进入第一人称。");

            ZoomIn();
            yield return WaitForFirstPerson();
            ((Behaviour)_controller).enabled = false;
            Assert.That(_body.forceRenderingOff, Is.False);
            Assert.That(_alreadyHidden.forceRenderingOff, Is.True);
            Assert.That(_other.GetComponentInChildren<Renderer>().forceRenderingOff, Is.False);
            Assert.That(IsFirstPerson(), Is.False);
            Assert.That(Read<float>("_targetZoomDistance"), Is.EqualTo(maximumDistance));
            Assert.That(_camera.nearClipPlane, Is.EqualTo(0.12f).Within(0.001f));
            ((Behaviour)_controller).enabled = true;
            yield return null;
            Assert.That(IsFirstPerson(), Is.False);
            Assert.That(_body.forceRenderingOff, Is.False);
        }

        [UnityTest]
        public IEnumerator FirstPersonHidesTheOwnerOnlyWhileTheLocalCameraRenders()
        {
            ZoomIn();
            yield return WaitForFirstPerson();
            _observer = new GameObject("其他玩家的观察相机", typeof(Camera)).GetComponent<Camera>();
            _observer.depth = _camera.depth + 1f;
            _observer.transform.position = new Vector3(0f, 1.3f, -4f);
            RenderPipelineManager.beginCameraRendering += ObserveCameraRendering;
            float deadline = Time.realtimeSinceStartup + 3f;
            while ((!_sawLocalRender || !_sawObserverRender) && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(_sawLocalRender, Is.True);
            Assert.That(_sawObserverRender, Is.True);
            Assert.That(_localBodyHidden, Is.True);
            Assert.That(_observerBodyVisible, Is.True);
            Assert.That(_otherBodyVisible, Is.True);
            Assert.That(_body.forceRenderingOff, Is.False);
            Assert.That(_alreadyHidden.forceRenderingOff, Is.True);
            RenderPipelineManager.beginCameraRendering -= ObserveCameraRendering;
        }

        [UnityTest]
        public IEnumerator AimInputSmoothlyZoomsAroundTheScreenAndCharacterMidpointAndRestoresOnRelease()
        {
            yield return null;
            float baseFov = _camera.fieldOfView;
            Vector3 position = _camera.transform.position;
            Vector3 actorViewport = _camera.WorldToViewportPoint(_owner.transform.position + Vector3.up * 1.3f);
            Vector2 focusViewport = (new Vector2(0.5f, 0.5f) +
                new Vector2(actorViewport.x, actorViewport.y)) * 0.5f;
            Vector3 focusDirection = _camera.ViewportPointToRay(focusViewport).direction;
            float currentDistance = Vector3.Distance(_camera.transform.position,
                _owner.transform.position + Vector3.up * 1.3f);
            float firstPersonFov = 2f * Mathf.Atan(Mathf.Tan(baseFov * Mathf.Deg2Rad * 0.5f) *
                Mathf.Clamp01(Read<float>("_firstPersonDistance") / currentDistance)) * Mathf.Rad2Deg;
            float expectedTargetFov = (baseFov + firstPersonFov) * 0.5f;
            SendAim("Started");
            for (int i = 0; i < 8; i++)
            {
                yield return null;
            }

            float zoomedFov = Read<float>("_currentObservationFov");
            Assert.That(zoomedFov, Is.LessThan(baseFov));
            Assert.That(Read<float>("_targetFieldOfView"), Is.EqualTo(expectedTargetFov).Within(0.1f));
            Assert.That(zoomedFov, Is.EqualTo(expectedTargetFov).Within(0.5f));
            Assert.That(_camera.transform.position, Is.EqualTo(position));
            Assert.That(Vector3.Dot(focusDirection, _camera.ViewportPointToRay(focusViewport).direction),
                Is.GreaterThan(0.9999f));

            SendAim("Canceled");
            yield return null;
            Assert.That(Read<float>("_currentObservationFov"), Is.LessThan(baseFov));
            for (int i = 0; i < 8; i++)
            {
                yield return null;
            }
            Assert.That(Read<float>("_currentObservationFov"), Is.GreaterThan(zoomedFov));
            yield return WaitForFieldOfView(baseFov);
            Assert.That(Read<float>("_currentObservationFov"), Is.EqualTo(baseFov).Within(0.1f));
        }

        [UnityTest]
        public IEnumerator AimInputDoesNotZoomAfterTheLobbyCameraEntersFirstPerson()
        {
            ZoomIn();
            yield return WaitForFirstPerson();
            float baseFov = _camera.fieldOfView;

            SendAim("Started");
            for (int i = 0; i < 12; i++)
            {
                yield return null;
            }

            Assert.That(Read<float>("_currentObservationFov"), Is.EqualTo(baseFov).Within(0.1f));
            Assert.That(IsFirstPerson(), Is.True);
        }

        [UnityTest]
        public IEnumerator AimZoomUsesCurrentScrollAndWallCompressedDistancesWithoutChangingModelScale()
        {
            yield return null;
            AdjustScrollDistance(2);
            yield return WaitForCameraDistance();
            yield return AssertObservationFovUsesCurrentDistance();

            _wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _wall.transform.position = new Vector3(0f, 1.3f, -0.5f);
            _wall.transform.localScale = new Vector3(4f, 4f, 0.1f);
            Physics.SyncTransforms();
            yield return WaitForCameraCompression();
            yield return AssertObservationFovUsesCurrentDistance();
        }

        [UnityTest]
        public IEnumerator MappedAimInputControlsLobbyObservationZoom()
        {
            yield return null;
            object aimId = Enum.Parse(RuntimeType("GJInputAction"), "Aim");
            InputAction aimAction = (InputAction)_inputManager.GetType().GetMethod("GetAction")
                .Invoke(_inputManager, new[] { aimId });
            string previousOverride = aimAction.bindings[0].overridePath;
            bool wasEnabled = aimAction.enabled;
            float baseFov = _camera.fieldOfView;
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            aimAction.ApplyBindingOverride(0, "<Mouse>/rightButton");
            aimAction.Enable();
            try
            {
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                InputSystem.QueueStateEvent(mouse,
                    new MouseState().WithButton(MouseButton.Right));
                InputSystem.Update();
                _input.GetType().GetMethod("Update", Private).Invoke(_input, null);
                for (int i = 0; i < 8; i++)
                {
                    yield return null;
                }
                Assert.That(Read<bool>("_observationZoomRequested"), Is.True);
                Assert.That(Read<float>("_currentObservationFov"), Is.LessThan(baseFov));

                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                _input.GetType().GetMethod("Update", Private).Invoke(_input, null);
                if (_inputManager.GetType().GetMethod("GetActivationMode")
                    .Invoke(_inputManager, new[] { aimId }).ToString() == "Toggle")
                {
                    InputSystem.QueueStateEvent(mouse,
                        new MouseState().WithButton(MouseButton.Right));
                    InputSystem.Update();
                    _input.GetType().GetMethod("Update", Private).Invoke(_input, null);
                    InputSystem.QueueStateEvent(mouse, new MouseState());
                    InputSystem.Update();
                }
                yield return WaitForFieldOfView(baseFov);
                Assert.That(Read<bool>("_observationZoomRequested"), Is.False);
            }
            finally
            {
                _input.GetType().GetMethod("SetGameplayInputBlocked")
                    .Invoke(_input, new object[] { this, true });
                _input.GetType().GetMethod("SetGameplayInputBlocked")
                    .Invoke(_input, new object[] { this, false });
                if (previousOverride == null) aimAction.RemoveBindingOverride(0);
                else aimAction.ApplyBindingOverride(0, previousOverride);
                if (!wasEnabled) aimAction.Disable();
                InputSystem.RemoveDevice(mouse);
            }
        }

        private void ObserveCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera == _camera)
            {
                _sawLocalRender = true;
                _localBodyHidden = _body.forceRenderingOff;
                _otherBodyVisible = !_other.GetComponentInChildren<Renderer>().forceRenderingOff;
            }
            else if (camera == _observer)
            {
                _sawObserverRender = true;
                _observerBodyVisible = !_body.forceRenderingOff;
            }
        }

        [UnityTest]
        public IEnumerator WorldCollisionKeepsTheBodyVisibleAndBlockedInputsCannotChangeDistance()
        {
            _wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _wall.name = "大厅相机背后的墙";
            _wall.transform.position = new Vector3(0f, 1.3f, -0.5f);
            _wall.transform.localScale = new Vector3(4f, 4f, 0.1f);
            Physics.SyncTransforms();
            yield return null;
            Assert.That(Read<float>("_currentCameraDistance"), Is.LessThan(Read<float>("_targetZoomDistance")));
            Assert.That(IsFirstPerson(), Is.False);
            Assert.That(_body.forceRenderingOff, Is.False);

            _observer = new GameObject("挤压时的旁观相机", typeof(Camera)).GetComponent<Camera>();
            _observer.depth = _camera.depth + 1f;
            RenderPipelineManager.beginCameraRendering += ObserveCameraRendering;
            float deadline = Time.realtimeSinceStartup + 3f;
            while ((!_sawLocalRender || !_sawObserverRender) && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(_localBodyHidden, Is.False);
            Assert.That(_observerBodyVisible, Is.True);
            Assert.That(_otherBodyVisible, Is.True);
            Assert.That(_alreadyHidden.forceRenderingOff, Is.True);

            UnityEngine.Object.DestroyImmediate(_wall);
            _wall = null;
            Physics.SyncTransforms();
            deadline = Time.realtimeSinceStartup + 3f;
            while (Read<float>("_currentCameraDistance") < Read<float>("_targetZoomDistance") - 0.01f &&
                Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            _sawLocalRender = false;
            yield return null;
            Assert.That(_sawLocalRender, Is.True);
            Assert.That(_localBodyHidden, Is.False);
            Assert.That(_body.forceRenderingOff, Is.False);
            Assert.That(_alreadyHidden.forceRenderingOff, Is.True);

            float distance = Read<float>("_targetZoomDistance");
            Call(_input, "SetGameplayInputBlocked", this, true);
            Call(_controller, "AdjustDistance", 1f);
            Assert.That(Read<float>("_targetZoomDistance"), Is.EqualTo(distance));
            Call(_input, "SetGameplayInputBlocked", this, false);
            RuntimeType("CameraControlAuthority").GetMethod("Acquire").Invoke(null, new object[] { this });
            Call(_controller, "AdjustDistance", 1f);
            Assert.That(Read<float>("_targetZoomDistance"), Is.EqualTo(distance));
            RuntimeType("CameraControlAuthority").GetMethod("Release").Invoke(null, new object[] { this });
            for (int i = 0; i < 20; i++)
            {
                Call(_controller, "AdjustDistance", -1f);
            }
            Assert.That(Read<float>("_targetZoomDistance"), Is.EqualTo(distance), "当前默认距离是最远距离。");
        }

        [UnityTest]
        public IEnumerator ExtendedHeadVisualTriggersOnZoomButNotWallCompression()
        {
            _body.transform.localScale = new Vector3(0.45f, 0.45f, 0.65f);
            _body.GetComponent<Collider>().enabled = false;
            _alreadyHidden.GetComponent<Collider>().enabled = false;
            _alreadyHidden.enabled = false;
            Physics.SyncTransforms();
            Vector3 eyes = _owner.transform.position + Vector3.up * 1.3f;
            Vector3 nearVisual = eyes + Vector3.back * 0.45f;
            Assert.That(Vector3.Distance(nearVisual, eyes), Is.GreaterThan(Read<float>("_firstPersonDistance")));
            Assert.That((bool)_controller.GetType().GetMethod("IsTouchingSelf", Private)
                .Invoke(_controller, new object[] { nearVisual, eyes }), Is.True);

            _wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _wall.transform.position = new Vector3(0f, 1.3f, -0.9f);
            _wall.transform.localScale = new Vector3(4f, 4f, 0.1f);
            Physics.SyncTransforms();
            _observer = new GameObject("挤压时的旁观相机", typeof(Camera)).GetComponent<Camera>();
            _observer.depth = _camera.depth + 1f;
            RenderPipelineManager.beginCameraRendering += ObserveCameraRendering;

            float deadline = Time.realtimeSinceStartup + 3f;
            while ((!_sawLocalRender || !_sawObserverRender) && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(IsFirstPerson(), Is.False);
            Assert.That(Read<float>("_currentCameraDistance"), Is.LessThan(Read<float>("_targetZoomDistance")));
            Assert.That(_localBodyHidden, Is.False);
            Assert.That(_observerBodyVisible, Is.True);
            Assert.That(Vector3.Distance(_camera.transform.position,
                _owner.transform.position + new Vector3(0f, 1.3f, 0f)), Is.GreaterThan(0.18f));

            UnityEngine.Object.DestroyImmediate(_wall);
            _wall = null;
            Physics.SyncTransforms();
            deadline = Time.realtimeSinceStartup + 3f;
            while (Read<float>("_currentCameraDistance") < Read<float>("_targetZoomDistance") - 0.01f &&
                Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            _sawLocalRender = false;
            yield return null;
            Assert.That(_sawLocalRender, Is.True);
            Assert.That(_localBodyHidden, Is.False);

            ZoomIn();
            yield return WaitForFirstPerson();
            Assert.That(Read<float>("_firstPersonBoundaryDistance"), Is.GreaterThan(0.18f));
        }

        private void ZoomIn()
        {
            for (int i = 0; i < 20; i++)
            {
                Call(_controller, "AdjustDistance", 1f);
            }
        }

        private void AdjustScrollDistance(int steps)
        {
            for (int i = 0; i < steps; i++) Call(_controller, "AdjustDistance", 1f);
        }

        private IEnumerator WaitForCameraDistance()
        {
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Mathf.Abs(Read<float>("_currentCameraDistance") - Read<float>("_targetZoomDistance")) > 0.001f &&
                Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(Mathf.Abs(Read<float>("_currentCameraDistance") - Read<float>("_targetZoomDistance")),
                Is.LessThanOrEqualTo(0.001f));
        }

        private IEnumerator WaitForCameraCompression()
        {
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Read<float>("_currentCameraDistance") >= Read<float>("_targetZoomDistance") - 0.01f &&
                Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(Read<float>("_currentCameraDistance"), Is.LessThan(Read<float>("_targetZoomDistance")));
        }

        private IEnumerator AssertObservationFovUsesCurrentDistance()
        {
            Vector3 cameraPosition = _camera.transform.position;
            Vector3 ownerScale = _owner.transform.lossyScale;
            Vector3 bodyScale = _body.transform.lossyScale;
            SendAim("Started");
            for (int i = 0; i < 8; i++) yield return null;

            float baseFov = _camera.fieldOfView;
            float currentDistance = Vector3.Distance(_camera.transform.position,
                _owner.transform.position + Vector3.up * 1.3f);
            float firstPersonFov = 2f * Mathf.Atan(Mathf.Tan(baseFov * Mathf.Deg2Rad * 0.5f) *
                Mathf.Clamp01(Read<float>("_firstPersonDistance") / currentDistance)) * Mathf.Rad2Deg;
            Assert.That(Read<float>("_targetFieldOfView"),
                Is.EqualTo((baseFov + firstPersonFov) * 0.5f).Within(0.1f));
            Assert.That(Vector3.Distance(_camera.transform.position, cameraPosition), Is.LessThan(0.005f));
            Assert.That(_owner.transform.lossyScale, Is.EqualTo(ownerScale));
            Assert.That(_body.transform.lossyScale, Is.EqualTo(bodyScale));

            SendAim("Canceled");
            yield return WaitForFieldOfView(baseFov);
        }

        private IEnumerator WaitForFirstPerson()
        {
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!IsFirstPerson() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(IsFirstPerson(), Is.True);
        }

        private IEnumerator WaitForFieldOfView(float target)
        {
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Mathf.Abs(Read<float>("_currentObservationFov") - target) > 0.1f &&
                Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(Mathf.Abs(Read<float>("_currentObservationFov") - target), Is.LessThanOrEqualTo(0.1f));
        }

        private bool IsFirstPerson()
        {
            return (bool)_controller.GetType().GetProperty("IsFirstPerson").GetValue(_controller);
        }

        private T Read<T>(string field)
        {
            return (T)_controller.GetType().GetField(field, Private).GetValue(_controller);
        }

        private static Renderer CreateBody(Transform parent, string name)
        {
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = name;
            body.transform.SetParent(parent, false);
            body.transform.localPosition = Vector3.up * 1.3f;
            return body.GetComponent<Renderer>();
        }

        private static object Call(object target, string method, params object[] arguments)
        {
            return target.GetType().GetMethod(method).Invoke(target, arguments);
        }

        private void SendAim(string phase)
        {
            Type actionType = RuntimeType("GJInputAction");
            Type phaseType = RuntimeType("PlayerInputPhase");
            Type commandType = RuntimeType("PlayerInputCommand");
            object command = Activator.CreateInstance(commandType,
                Enum.Parse(actionType, "Aim"), Enum.Parse(phaseType, phase), Vector2.zero);
            _controller.GetType().GetMethod("Receive", Private).Invoke(_controller,
                new[] { command });
        }

        private static Type RuntimeType(string name)
        {
            return Type.GetType(name + ", Assembly-CSharp", true);
        }
    }
}
