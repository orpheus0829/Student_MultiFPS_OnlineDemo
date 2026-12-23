#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace GunDemo.Tests
{
    public sealed partial class LobbyStartScreenPlayModeTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;
        private const string ScreenPrefabPath = "Assets/Prefabs/UI/Lobby/LobbyStartScreen.prefab";
        private const string PlayerPrefabPath = "Assets/Prefabs/Characters/LobbyPlayer.prefab";
        private const string SavedModelId = "character.ellen";
        private readonly List<GameObject> _suspendedObjects = new List<GameObject>();
        private readonly List<UnityEngine.Object> _ownedObjects = new List<UnityEngine.Object>();
        private readonly Dictionary<Canvas, bool> _canvasStates = new Dictionary<Canvas, bool>();
        private readonly Dictionary<GraphicRaycaster, bool> _raycasterStates = new Dictionary<GraphicRaycaster, bool>();
        private readonly Dictionary<Behaviour, bool> _behaviourStates = new Dictionary<Behaviour, bool>();
        private Scene _originalScene;
        private Scene _testScene;
        private object _previousStorage;
        private string _previousAccountId;
        private string _accountId;
        private string _accountDirectory;
        private object _input;
        private object _previousCatalog;
        private bool _previousSessionGate;
        private bool _modalBaseline;
        private bool _cameraBaseline;
        private CursorLockMode _previousCursorLock;
        private bool _previousCursorVisible;
        private GameObject _player;
        private Component _screen;
        private Camera _gameplayCamera;
        private Action<ScriptableRenderContext, Camera> _cameraFrameRecorder;

        [SetUp]
        public void SetUp()
        {
            _previousCursorLock = Cursor.lockState;
            _previousCursorVisible = Cursor.visible;
            Type startType = RuntimeType("LobbyStartScreen");
            _previousSessionGate = (bool)startType.GetField("_shownThisSession", StaticPrivate).GetValue(null);
            SuspendExisting(startType);
            SuspendExisting(RuntimeType("PlayerControlAuthorityCtrl"));
            _modalBaseline = StaticProperty<bool>("GameplayModalSession", "IsAnyActive");
            _cameraBaseline = StaticProperty<bool>("CameraControlAuthority", "IsControlled");
            startType.GetField("_shownThisSession", StaticPrivate).SetValue(null, false);

            Type accountType = RuntimeType("AccountDataService");
            _previousAccountId = (string)accountType.GetProperty("ActiveAccountId").GetValue(null);
            _previousStorage = accountType.GetField("_storage", StaticPrivate).GetValue(null);
            _accountDirectory = Path.Combine(Path.GetTempPath(), "GunDemoLobbyStartTests", Guid.NewGuid().ToString("N"));
            object storage = Activator.CreateInstance(RuntimeType("LocalAccountDataStorage"), _accountDirectory);
            accountType.GetField("_storage", StaticPrivate).SetValue(null, storage);
            _accountId = "lobby.start.test." + Guid.NewGuid().ToString("N");
            object account = accountType.GetMethod("ForAccount").Invoke(null, new object[] { _accountId });
            accountType.GetMethod("SetActiveAccountId").Invoke(null, new object[] { _accountId });
            Assert.That((bool)Call(account, "SetLastModelId", SavedModelId), Is.True);
            Assert.That((bool)Call(account, "SetNickname", "启动界面测试"), Is.True);
            _input = RuntimeType("InputMgr").GetProperty("instance",
                BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
            _previousCatalog = Field(_input, "_catalog");

            _originalScene = SceneManager.GetActiveScene();
            _testScene = SceneManager.CreateScene("LobbyStartScreenTest" + Guid.NewGuid().ToString("N"));
            Assert.That(SceneManager.SetActiveScene(_testScene), Is.True);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ReleaseEntryLoadingGates();
            StopRecordingCameraFrames();
            if (_screen) _screen.gameObject.SetActive(false);
            Component settings = _screen ? Field(_screen, "_settingsMenu") as Component : null;
            if (settings) Call(settings, "CloseExternalSettings");
            for (int i = _ownedObjects.Count - 1; i >= 0; i--)
                if (_ownedObjects[i]) UnityEngine.Object.DestroyImmediate(_ownedObjects[i]);
            _ownedObjects.Clear();
            yield return null;

            Type accountType = RuntimeType("AccountDataService");
            accountType.GetField("_storage", StaticPrivate).SetValue(null, _previousStorage);
            accountType.GetMethod("SetActiveAccountId").Invoke(null, new object[] { _previousAccountId });
            ((IDictionary)accountType.GetField("Accounts", StaticPrivate).GetValue(null)).Remove(_accountId);
            if (Directory.Exists(_accountDirectory)) Directory.Delete(_accountDirectory, true);
            if (_input != null)
            {
                Call(_input, "Configure", new object[] { null });
                Call(_input, "Configure", _previousCatalog);
            }
            RuntimeType("LobbyStartScreen").GetField("_shownThisSession", StaticPrivate)
                .SetValue(null, _previousSessionGate);
            if (_originalScene.IsValid() && _originalScene.isLoaded) SceneManager.SetActiveScene(_originalScene);
            if (_testScene.IsValid() && _testScene.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(_testScene);
                if (unload != null) while (!unload.isDone) yield return null;
            }
            foreach (GameObject suspended in _suspendedObjects)
                if (suspended) suspended.SetActive(true);
            _suspendedObjects.Clear();
            Cursor.lockState = _previousCursorLock;
            Cursor.visible = _previousCursorVisible;
            _canvasStates.Clear();
            _raycasterStates.Clear();
            _behaviourStates.Clear();
            _screen = null;
            _player = null;
            _gameplayCamera = null;
            _weaponDisplay = null;
        }

        [Test]
        public void IdleClipsRotateAcrossNativeTimelineWithoutImmediateRepeatAndStopOnDispose()
        {
            GameObject actor = Own(new GameObject("随机待机测试", typeof(Animator), typeof(PlayableDirector)));
            AnimationClip first = CreateClip("待机一", 0.25f);
            AnimationClip second = CreateClip("待机二", 0.25f);
            AnimationClip third = CreateClip("待机三", 0.25f);
            AnimationClip[] clips = { first, second, third };
            PlayableDirector director = actor.GetComponent<PlayableDirector>();
            director.playOnAwake = false;
            director.timeUpdateMode = DirectorUpdateMode.Manual;
            director.extrapolationMode = DirectorWrapMode.Hold;
            PlayableAsset timeline = CreateIdleTimeline(clips, out UnityEngine.Object track);
            director.playableAsset = timeline;
            director.SetGenericBinding(track, actor.GetComponent<Animator>());
            UnityEngine.Random.State previousRandom = UnityEngine.Random.state;
            IDisposable idle = null;
            try
            {
                UnityEngine.Random.InitState(5819);
                idle = (IDisposable)Activator.CreateInstance(RuntimeType("LobbyStartIdleAnimation"),
                    director, track, new[] { first, null, first, second, third });
                Assert.That(director.playableGraph.IsValid(), Is.True);
                AnimationClip previous = Property<AnimationClip>(idle, "CurrentClip");
                CollectionAssert.Contains(clips, previous);
                AssertTimelineAtClip(director, track, previous);
                for (int i = 0; i < 24; i++)
                {
                    Call(idle, "Tick", 0.251f);
                    AnimationClip current = Property<AnimationClip>(idle, "CurrentClip");
                    CollectionAssert.Contains(clips, current);
                    Assert.That(current, Is.Not.SameAs(previous), "连续待机动作不能重复同一个 Clip。");
                    AssertTimelineAtClip(director, track, current);
                    previous = current;
                }
                double previousTime = director.time;
                Call(idle, "Tick", float.NaN);
                Call(idle, "Tick", -1f);
                Assert.That(Property<AnimationClip>(idle, "CurrentClip"), Is.SameAs(previous));
                Assert.That(director.time, Is.EqualTo(previousTime));
                idle.Dispose();
                Assert.That(director.state, Is.EqualTo(PlayState.Paused));
                Assert.That(!director.playableGraph.IsValid() || !director.playableGraph.IsPlaying(), Is.True,
                    "释放后原生 Timeline 不能继续播放。");
                Assert.That(director.playableAsset, Is.SameAs(timeline), "停止待机不能丢失编辑好的 Timeline。");
                Assert.That(Property<AnimationClip>(idle, "CurrentClip"), Is.Null);
                Assert.DoesNotThrow(() => idle.Dispose());
                Assert.DoesNotThrow(() => Call(idle, "Tick", 1f));
            }
            finally
            {
                idle?.Dispose();
                UnityEngine.Random.state = previousRandom;
            }
        }

        [UnityTest]
        public IEnumerator OfficialFirstScreenBindsSavedCharacterAndSkipsSecondInstance()
        {
            Assert.That(AssetDatabase.GetDependencies("Assets/A_Scenes/Lobby.unity", true),
                Does.Contain(ScreenPrefabPath), "正式大厅必须包含开始界面预制体。");
            yield return CreateScreen();
            Component model = _player.GetComponent(RuntimeType("LobbyCharacterModelCtrl"));
            Assert.That(Property<string>(model, "CurrentModelId"), Is.EqualTo(SavedModelId));
            Assert.That(Property<Animator>(_screen, "BoundAnimator"),
                Is.SameAs(Property<Animator>(model, "CurrentBodyAnimator")));
            PlayableDirector director = (PlayableDirector)Field(_screen, "_startDirector");
            UnityEngine.Object track = (UnityEngine.Object)Field(_screen, "_playerAnimationTrack");
            Assert.That(director.GetGenericBinding(track), Is.SameAs(Property<Animator>(_screen, "BoundAnimator")));
            PlayableDirector idleDirector = (PlayableDirector)Field(_screen, "_idleDirector");
            UnityEngine.Object idleTrack = (UnityEngine.Object)Field(_screen, "_idlePlayerAnimationTrack");
            Assert.That(idleDirector.GetGenericBinding(idleTrack),
                Is.SameAs(Property<Animator>(_screen, "BoundAnimator")));
            List<object> idleSegments = TimelineClips(idleTrack);
            Assert.That(idleSegments, Has.Count.EqualTo(5), "正式待机动画轨道应保存五段可直接预览的原生动画片段。");
            var timelineSources = new List<AnimationClip>();
            foreach (object segment in idleSegments)
            {
                AnimationClip source = Property<AnimationClip>(Property<UnityEngine.Object>(segment, "asset"), "clip");
                Assert.That(source, Is.Not.Null);
                timelineSources.Add(source);
            }
            CollectionAssert.AreEquivalent((AnimationClip[])Field(_screen, "_idleClips"), timelineSources);
            AssertTimelineAtClip(idleDirector, idleTrack, Property<AnimationClip>(_screen, "CurrentIdleClip"));
            CanvasGroup group = (CanvasGroup)Field(_screen, "_menuGroup");
            Assert.That(group.alpha, Is.EqualTo(1f));
            Assert.That(group.interactable && group.blocksRaycasts, Is.True);
            Assert.That(Property<string>(Field(_screen, "_title"), "text"),
                Is.EqualTo((string)Field(_screen, "_gameTitle")));
            AssertPresentationLocked();

            GameObject second = Own(UnityEngine.Object.Instantiate(LoadPrefab(ScreenPrefabPath)));
            Component duplicate = second.GetComponent(RuntimeType("LobbyStartScreen"));
            yield return WaitUntil(() => !Property<bool>(duplicate, "IsEntryLoading"), 20f,
                "返回大厅的加载遮罩没有完成退场。");
            Assert.That(Property<bool>(duplicate, "IsOpen"), Is.False);
            Assert.That(Property<bool>(duplicate, "IsReady"), Is.False);
            Assert.That(((CanvasGroup)Field(duplicate, "_menuGroup")).alpha, Is.Zero);
            Assert.That(((Camera)Field(duplicate, "_presentationCamera")).enabled, Is.False);
            Assert.That(Property<bool>(_screen, "IsOpen"), Is.True);
            _screen.gameObject.SetActive(false);
            AssertRestored();
        }

        [UnityTest]
        public IEnumerator FirstEntrySavesAppliedCharacterWhenAccountHasNoSavedModel()
        {
            object account = RuntimeType("AccountDataService").GetProperty("Current",
                BindingFlags.Public | BindingFlags.Static).GetValue(null);
            object data = Field(account, "_data");
            FieldInfo identityField = data.GetType().GetField("Identity", BindingFlags.Public | BindingFlags.Instance);
            object identity = identityField.GetValue(data);
            FieldInfo modelIdField = identity.GetType().GetField("LastModelId",
                BindingFlags.Public | BindingFlags.Instance);
            modelIdField.SetValue(identity, string.Empty);
            Assert.That((bool)Call(account, "SaveChanged"), Is.True);
            Assert.That(Property<string>(account, "LastModelId"), Is.Empty);

            CreateScreenPlayer();
            Component model = _player.GetComponent(RuntimeType("LobbyCharacterModelCtrl"));
            yield return WaitUntil(() => Property<System.Threading.Tasks.Task>(model, "InitialModelLoad").IsCompleted &&
                Property<Animator>(model, "CurrentBodyAnimator") &&
                Property<string>(account, "LastModelId") == Property<string>(model, "CurrentModelId"),
                20f, "首次进入大厅后没有保存成功应用的默认角色。");

            Assert.That(Property<string>(account, "LastModelId"), Is.EqualTo(Property<string>(model, "CurrentModelId")));
        }

        [UnityTest]
        public IEnumerator FirstEntryKeepsGameplayInputLockedUntilStartScreenIsReady()
        {
            CreateScreenPlayer();
            CreateWeaponDisplay();
            yield return CreateScreenHost(waitForReady: false);
            Component input = _player.GetComponent(RuntimeType("LobbyPlayerInputCtrl"));
            bool observedLoading = false;
            while (Property<bool>(_screen, "IsEntryLoading"))
            {
                observedLoading = true;
                Assert.That(Property<bool>(_screen, "IsOpen"), Is.True);
                Assert.That(StaticProperty<bool>("GameplayModalSession", "IsAnyActive"), Is.True);
                Assert.That(Property<bool>(input, "IsGameplayInputBlocked"), Is.True,
                    "大厅加载遮罩退场前不能释放角色操作权。");
                yield return null;
            }
            Assert.That(observedLoading, Is.True);
            Assert.That(Property<bool>(_screen, "IsReady"), Is.True,
                "首次进入必须完成开始界面资源加载和角色绑定，不能失败后直接交还角色控制。");
            AssertPresentationLocked();
        }

        [UnityTest]
        public IEnumerator SavedVisibleCharacterPlaysWallLeanAndStandUpOnItsSkeleton()
        {
            yield return CreateScreen();
            Animator animator = Property<Animator>(_screen, "BoundAnimator");
            Assert.That(animator.isHuman && animator.enabled && animator.gameObject.activeInHierarchy, Is.True);
            Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            Assert.That(spine, Is.Not.Null);
            bool visibleSkinUsesSkeleton = false;
            Camera presentation = (Camera)Field(_screen, "_presentationCamera");
            foreach (SkinnedMeshRenderer skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!skin.enabled || (presentation.cullingMask & (1 << skin.gameObject.layer)) == 0) continue;
                foreach (Transform bone in skin.bones)
                    if (bone && (bone == spine || bone.IsChildOf(spine))) visibleSkinUsesSkeleton = true;
            }
            Assert.That(visibleSkinUsesSkeleton, Is.True, "动作必须驱动相机所渲染的保存角色骨架。");

            PlayableDirector idleDirector = (PlayableDirector)Field(_screen, "_idleDirector");
            for (int i = 0; i < 3; i++)
            {
                yield return new WaitForEndOfFrame();
                AssertRenderedSkeletonMatchesTimeline(idleDirector, animator, "靠墙待机");
                yield return null;
            }
            var idlePoses = new List<Quaternion[]>();
            foreach (object segment in TimelineClips(Field(_screen, "_idlePlayerAnimationTrack")))
            {
                AnimationClip source = Property<AnimationClip>(Property<UnityEngine.Object>(segment, "asset"), "clip");
                Assert.That(source.name, Does.Contain("WallLean"));
                idlePoses.Add(EvaluateSkeletonPose(idleDirector, segment, animator, 0.35f));
                idlePoses.Add(EvaluateSkeletonPose(idleDirector, segment, animator, 0.7f));
            }
            Assert.That(LargestPoseChange(idlePoses), Is.GreaterThan(2f),
                "靠墙待机的实际 Spine、四肢和头部骨骼必须随轨道片段改变。");

            ((Button)Field(_screen, "_startButton")).onClick.Invoke();
            Assert.That(Property<bool>(_screen, "IsTransitioning"), Is.True);
            PlayableDirector startDirector = (PlayableDirector)Field(_screen, "_startDirector");
            for (int i = 0; i < 3; i++)
            {
                yield return new WaitForEndOfFrame();
                Assert.That(Property<bool>(_screen, "IsTransitioning"), Is.True);
                AssertRenderedSkeletonMatchesTimeline(startDirector, animator, "起身");
                yield return null;
            }
            List<object> startSegments = TimelineClips(Field(_screen, "_playerAnimationTrack"));
            Assert.That(startSegments, Has.Count.EqualTo(2));
            object standSegment = startSegments[0];
            AnimationClip standSource = Property<AnimationClip>(Property<UnityEngine.Object>(standSegment, "asset"), "clip");
            Assert.That(standSource.name, Does.Contain("WallLean_Trans_Stand"));
            var standPoses = new List<Quaternion[]>
            {
                EvaluateSkeletonPose(startDirector, standSegment, animator, 0.05f),
                EvaluateSkeletonPose(startDirector, standSegment, animator, 0.45f),
                EvaluateSkeletonPose(startDirector, standSegment, animator, 0.9f)
            };
            Assert.That(LargestPoseChange(standPoses), Is.GreaterThan(5f),
                "起身动作必须改变实际可见角色的骨骼，不能仅推进 Timeline 时间。");
            float closestLeanToStand = float.PositiveInfinity;
            foreach (Quaternion[] idlePose in idlePoses)
                closestLeanToStand = Mathf.Min(closestLeanToStand, PoseAngle(idlePose, standPoses[2]));
            Assert.That(closestLeanToStand, Is.GreaterThan(10f),
                "起身末段必须离开实际靠墙姿势。");
            Assert.That(Property<Animator>(_screen, "BoundAnimator"), Is.SameAs(animator));
            AssertPresentationLocked();
        }

        [UnityTest]
        public IEnumerator AuthoredCameraPoseAndOutputCameraOffsetsSurviveActivationAndStart()
        {
            Camera presentation = null;
            Transform pose = null;
            Vector3 expectedPosition = Vector3.zero;
            Quaternion expectedRotation = Quaternion.identity;
            Vector3 poseLocalPosition = new Vector3(2.15f, 1.85f, -3.4f);
            Quaternion poseLocalRotation = Quaternion.Euler(8f, -48f, 0f);
            Vector3 outputLocalPosition = new Vector3(0.35f, 0.2f, -0.15f);
            Quaternion outputLocalRotation = Quaternion.Euler(3f, 12f, -2f);
            yield return CreateScreen(screen =>
            {
                presentation = (Camera)Field(screen, "_presentationCamera");
                pose = (Transform)Field(screen, "_cameraPose");
                Assert.That(presentation.transform.parent, Is.SameAs(pose));
                Assert.That(pose.GetComponent<Animator>(), Is.Not.Null);
                pose.SetLocalPositionAndRotation(poseLocalPosition, poseLocalRotation);
                presentation.transform.SetLocalPositionAndRotation(outputLocalPosition, outputLocalRotation);
                expectedPosition = presentation.transform.position;
                expectedRotation = presentation.transform.rotation;
            });
            foreach (string directorField in new[] { "_idleDirector", "_startDirector" })
            {
                PlayableDirector director = (PlayableDirector)Field(_screen, directorField);
                object cameraTrack = null;
                foreach (object track in (IEnumerable)Call(director.playableAsset, "GetOutputTracks"))
                    if (director.GetGenericBinding((UnityEngine.Object)track) == pose.GetComponent<Animator>())
                        cameraTrack = track;
                Assert.That(cameraTrack, Is.Not.Null, "相机动画轨道必须绑定 CameraPose 上的 Animator。");
                Assert.That(Property<object>(cameraTrack, "trackOffset").ToString(), Is.EqualTo("ApplySceneOffsets"));
            }
            for (int i = 0; i < 3; i++)
            {
                AssertCameraPose(presentation, pose, expectedPosition, expectedRotation,
                    poseLocalPosition, poseLocalRotation, outputLocalPosition, outputLocalRotation);
                yield return null;
            }
            ((Button)Field(_screen, "_startButton")).onClick.Invoke();
            Assert.That(Property<bool>(_screen, "IsTransitioning"), Is.True);
            AssertCameraPose(presentation, pose, expectedPosition, expectedRotation,
                poseLocalPosition, poseLocalRotation, outputLocalPosition, outputLocalRotation);
        }

        [UnityTest]
        public IEnumerator BeginGameWaitsForActionToFinish()
        {
            yield return VerifyTransitionGate(0.75f, 0.02f, "action");
        }

        [UnityTest]
        public IEnumerator BeginGameWaitsForMenuFadeToFinish()
        {
            yield return VerifyTransitionGate(0.02f, 0.75f, "fade");
        }

        [UnityTest]
        public IEnumerator CameraTransitionAdaptsSpeedAndCompletionToTimelineDuration()
        {
            yield return CreateScreen();
            ((Behaviour)_player.GetComponent(RuntimeType("LobbyPlayerInputCtrl"))).enabled = false;
            float previousDuration = 0f;
            float previousInitialSpeed = 0f;
            foreach (float duration in new[] { 0.8f, 1.6f })
            {
                if (previousDuration > 0f)
                {
                    _screen.gameObject.SetActive(false);
                    RuntimeType("LobbyStartScreen").GetField("_shownThisSession", StaticPrivate).SetValue(null, false);
                    yield return CreateScreenHost();
                }
                PlayableDirector director = (PlayableDirector)Field(_screen, "_startDirector");
                LobbyStartScreenTestPlayableAsset asset = Own(ScriptableObject.CreateInstance<LobbyStartScreenTestPlayableAsset>());
                asset.Duration = duration;
                director.playableAsset = asset;
                SetField(_screen, "_fadeDuration", 0.02f);
                Camera view = (Camera)Field(_screen, "_presentationCamera");
                view.transform.SetPositionAndRotation(_gameplayCamera.transform.position + new Vector3(6f, 2f, -4f),
                    _gameplayCamera.transform.rotation * Quaternion.Euler(0f, 70f, 0f));
                view.fieldOfView = _gameplayCamera.fieldOfView + 20f;
                CameraHandoffSample initial = CaptureCameraFrame(view);
                var presentationFrames = new List<CameraHandoffSample>();
                var gameplayFrames = new List<CameraHandoffSample>();
                yield return RecordCameraTransition(presentationFrames, gameplayFrames);
                AssertFixedCameraTrajectory(initial, presentationFrames, gameplayFrames);
                CameraHandoffSample target = presentationFrames[0];
                float distance = Vector3.Distance(initial.CameraPosition, target.TargetPosition);
                CameraHandoffSample speedSample = presentationFrames.Find(frame => frame.StartTime >= duration * 0.25f);
                float sampledProgress = Mathf.Sin(Mathf.Clamp01((float)speedSample.StartTime / duration) * Mathf.PI * 0.5f);
                float initialSpeed = Vector3.Distance(speedSample.CameraPosition, initial.CameraPosition) /
                    sampledProgress * Mathf.PI / (2f * duration);
                Assert.That(initialSpeed / distance, Is.EqualTo(Mathf.PI / (2f * duration)).Within(0.0001f));
                if (previousDuration > 0f)
                    Assert.That(initialSpeed / distance * duration,
                        Is.EqualTo(previousInitialSpeed * previousDuration).Within(0.0001f),
                        "同一路程的起始速度必须与 Timeline 时长成反比。");
                foreach (float progress in new[] { 0.25f, 0.5f, 0.75f })
                {
                    CameraHandoffSample sample = presentationFrames.Find(frame => frame.StartTime >= duration * progress);
                    Assert.That(sample.Frame, Is.GreaterThan(0));
                    float actual = Vector3.Dot(sample.CameraPosition - initial.CameraPosition,
                        (target.TargetPosition - initial.CameraPosition).normalized) / distance;
                    Assert.That(actual, Is.EqualTo(Mathf.Sin(Mathf.Clamp01((float)sample.StartTime / duration) *
                        Mathf.PI * 0.5f)).Within(0.0001f), "不同 Timeline 时长必须使用同一归一化进度。");
                }
                Assert.That(gameplayFrames[0].StartTime, Is.GreaterThanOrEqualTo(duration));
                CameraHandoffSample restored = presentationFrames.Find(frame => frame.GameplayRestored);
                Assert.That(restored.StartTime - duration, Is.LessThanOrEqualTo(restored.DeltaTime + 0.0001f));
                Assert.That(gameplayFrames[0].Frame - restored.Frame, Is.EqualTo(1),
                    "动作结束且 UI 消失后应在下一帧交出控制，不能再追赶一次机位。");
                previousDuration = duration;
                previousInitialSpeed = initialSpeed / distance;
                AssertRestored();
            }
        }

        [UnityTest]
        public IEnumerator CollisionsAndModelEndpointSettleBeforeRenderedCameraHandoff()
        {
            Vector3 anchorPosition = Vector3.zero;
            Vector3 authoredViewPosition = Vector3.zero;
            Quaternion authoredViewRotation = Quaternion.identity;
            yield return CreateScreen(screen =>
            {
                Transform anchor = (Transform)Field(screen, "_playerAnchor");
                anchor.rotation = Quaternion.identity;
                anchorPosition = anchor.position;
                CharacterController controller = _player.GetComponent<CharacterController>();
                float wallFace = anchorPosition.x - controller.radius + 0.18f;
                CreateCollisionBox("相机交接侧墙", new Vector3(wallFace - 0.2f, anchorPosition.y + 1.5f,
                    anchorPosition.z), new Vector3(0.4f, 3f, 4f));
                Transform pose = (Transform)Field(screen, "_cameraPose");
                pose.SetPositionAndRotation(anchorPosition + new Vector3(1.5f, 1.8f, 3.4f),
                    Quaternion.Euler(9f, 192f, 0f));
                Camera view = (Camera)Field(screen, "_presentationCamera");
                view.transform.SetLocalPositionAndRotation(new Vector3(0.15f, 0.1f, -0.05f),
                    Quaternion.Euler(2f, -7f, 0f));
                authoredViewPosition = view.transform.position;
                authoredViewRotation = view.transform.rotation;
                SetField(screen, "_fadeDuration", 0.08f);
            });
            Camera presentation = (Camera)Field(_screen, "_presentationCamera");
            Assert.That(Vector3.Distance(presentation.transform.position, authoredViewPosition), Is.LessThan(0.002f));
            Assert.That(Quaternion.Angle(presentation.transform.rotation, authoredViewRotation), Is.LessThan(0.05f));
            Animator animator = Property<Animator>(_screen, "BoundAnimator");
            Vector3 originalModelPosition = (Vector3)Field(_screen, "_modelLocalPosition");
            Quaternion originalModelRotation = (Quaternion)Field(_screen, "_modelLocalRotation");
            bool originalRootMotion = (bool)Field(_screen, "_applyRootMotion");
            ((Behaviour)_player.GetComponent(RuntimeType("LobbyPlayerInputCtrl"))).enabled = false;
            PlayableDirector director = (PlayableDirector)Field(_screen, "_startDirector");
            Quaternion endpointRotation = Quaternion.Euler(0f, 12f, 0f) * originalModelRotation;
            AnimationClip clip = CreateRootMotionClip(originalModelPosition,
                originalModelPosition + Vector3.forward * 0.24f, originalModelRotation, endpointRotation, 1f);
            director.playableAsset = CreateIdleTimeline(new[] { clip }, out UnityEngine.Object track);
            object segmentAsset = Property<UnityEngine.Object>(TimelineClips(track)[0], "asset");
            segmentAsset.GetType().GetProperty("removeStartOffset").SetValue(segmentAsset, false);
            segmentAsset.GetType().GetProperty("applyFootIK").SetValue(segmentAsset, false);
            director.SetGenericBinding(track, animator);
            SetField(_screen, "_playerAnimationTrack", track);
            Vector3 modelEndpoint = animator.transform.parent.TransformPoint(originalModelPosition + Vector3.forward * 0.24f);
            Quaternion modelEndpointRotation = animator.transform.parent.rotation * endpointRotation;
            CameraHandoffSample initial = CaptureCameraFrame(presentation);
            var presentationFrames = new List<CameraHandoffSample>();
            var gameplayFrames = new List<CameraHandoffSample>();
            yield return RecordCameraTransition(presentationFrames, gameplayFrames);
            AssertFixedCameraTrajectory(initial, presentationFrames, gameplayFrames);
            CameraHandoffSample lastPresentation = presentationFrames[presentationFrames.Count - 1];
            Assert.That(Vector3.Distance(lastPresentation.ModelLocalPosition, originalModelPosition), Is.LessThan(0.002f));
            Assert.That(Quaternion.Angle(lastPresentation.ModelLocalRotation, originalModelRotation), Is.LessThan(0.05f));
            Assert.That(lastPresentation.RootMotion, Is.EqualTo(originalRootMotion));
            Assert.That(lastPresentation.PlayerPosition.x - anchorPosition.x, Is.GreaterThan(0.12f),
                "测试侧墙应在展示输出结束前触发约 0.18 米的角色侧向解穿。");
            Assert.That(lastPresentation.PlayerPosition.y - anchorPosition.y, Is.GreaterThan(0.025f),
                "角色必须先完成地面的碰撞恢复。");
            Assert.That(lastPresentation.ModelPosition.z, Is.EqualTo(modelEndpoint.z).Within(0.02f),
                "起身末段的模型位移必须转移到角色根节点，不能恢复局部原点时丢失。");
            Assert.That(Quaternion.Angle(lastPresentation.ModelRotation, modelEndpointRotation), Is.LessThan(0.1f));
            AssertRestored();
        }

        [UnityTest]
        public IEnumerator OfficialStandTimelineBlendsIntoLobbyIdleWithoutAHandoffPoseJump()
        {
            yield return CreateScreen();
            ((Behaviour)_player.GetComponent(RuntimeType("LobbyPlayerInputCtrl"))).enabled = false;
            Animator animator = Property<Animator>(_screen, "BoundAnimator");
            PlayableDirector director = (PlayableDirector)Field(_screen, "_startDirector");
            List<object> segments = TimelineClips(Field(_screen, "_playerAnimationTrack"));
            segments.Sort((left, right) => Property<double>(left, "start").CompareTo(Property<double>(right, "start")));
            Assert.That(segments, Has.Count.EqualTo(2));
            object stand = segments[0];
            object idle = segments[1];
            AnimationClip source = Property<AnimationClip>(Property<UnityEngine.Object>(idle, "asset"), "clip");
            AnimationClip controllerIdle = Array.Find(animator.runtimeAnimatorController.animationClips,
                clip => clip.name == "Idle");
            Assert.That(source, Is.SameAs(controllerIdle), "末尾必须使用实际大厅 Animator 的站立动作。");
            Assert.That(Property<double>(stand, "end") - Property<double>(idle, "start"),
                Is.EqualTo(0.4d).Within(0.001d));
            Assert.That(Property<double>(idle, "end"), Is.EqualTo(director.duration).Within(0.02d));
            Camera presentation = (Camera)Field(_screen, "_presentationCamera");
            Quaternion[] lastTimelinePose = null;
            Quaternion[] lastPresentationPose = null;
            var gameplayPoses = new List<Quaternion[]>();
            Vector3[] lastTimelinePositions = null;
            Vector3[] lastPresentationPositions = null;
            var gameplayPositions = new List<Vector3[]>();
            Vector3 modelScale = animator.transform.lossyScale;
            int sampledFrame = -1;
            StopRecordingCameraFrames();
            _cameraFrameRecorder = (context, camera) =>
            {
                if (!camera || !camera.enabled || sampledFrame == Time.frameCount) return;
                if (camera == presentation)
                {
                    sampledFrame = Time.frameCount;
                    lastPresentationPose = ReadSkeletonPose(animator);
                    lastPresentationPositions = ReadHandoffBonePositions(animator);
                    if (!(bool)Field(_screen, "_gameplayRestored") &&
                        director.time > Property<double>(stand, "end"))
                    {
                        lastTimelinePose = lastPresentationPose;
                        lastTimelinePositions = lastPresentationPositions;
                    }
                }
                else if (camera == _gameplayCamera && gameplayPoses.Count < 3)
                {
                    sampledFrame = Time.frameCount;
                    gameplayPoses.Add(ReadSkeletonPose(animator));
                    gameplayPositions.Add(ReadHandoffBonePositions(animator));
                }
            };
            RenderPipelineManager.beginCameraRendering += _cameraFrameRecorder;
            try
            {
                ((Button)Field(_screen, "_startButton")).onClick.Invoke();
                yield return WaitUntil(() => gameplayPoses.Count == 3, 15f, "站立融合后未恢复正常大厅相机。");
            }
            finally
            {
                StopRecordingCameraFrames();
            }
            Assert.That(lastTimelinePose, Is.Not.Null, "必须实际渲染起身结束后的站立片段。");
            Assert.That(lastPresentationPose, Is.Not.Null);
            float timelineToGameplay = PoseAngle(lastTimelinePose, gameplayPoses[0]);
            float cameraHandoff = PoseAngle(lastPresentationPose, gameplayPoses[0]);
            TestContext.WriteLine("Timeline 末尾到大厅最大骨骼角差：" + timelineToGameplay +
                "；相机交接帧骨骼角差：" + cameraHandoff);
            Assert.That(timelineToGameplay, Is.LessThan(4f), "站立片段交回大厅 Animator 时不能突然换姿势。");
            Assert.That(cameraHandoff, Is.LessThan(4f));
            Assert.That(PoseAngle(gameplayPoses[0], gameplayPoses[2]), Is.LessThan(2f));
            Assert.That(animator.transform.lossyScale, Is.EqualTo(modelScale));
            foreach (Vector3[] positions in new[] { lastPresentationPositions, gameplayPositions[0], gameplayPositions[2] })
            {
                for (int i = 0; i < lastTimelinePositions.Length; i++)
                {
                    float displacement = Vector3.Distance(lastTimelinePositions[i], positions[i]);
                    TestContext.WriteLine("交接骨骼 " + i + " 位移：" + displacement +
                        "；Timeline：" + lastTimelinePositions[i].ToString("F6") +
                        "；交接后：" + positions[i].ToString("F6"));
                    Assert.That(displacement, Is.LessThan(0.005f),
                        "骨盆、头和双脚在交接时不能突然抬高或平移。");
                }
            }
            AssertRestored();
        }

        [UnityTest]
        public IEnumerator OfficialStandTimelineUsesOneDeceleratingRenderedCameraTrajectory()
        {
            yield return CreateScreen();
            ((Behaviour)_player.GetComponent(RuntimeType("LobbyPlayerInputCtrl"))).enabled = false;
            PlayableDirector director = (PlayableDirector)Field(_screen, "_startDirector");
            Assert.That(AssetDatabase.GetAssetPath(director.playableAsset),
                Is.EqualTo("Assets/Timelines/LobbyStart/LobbyStartEnter.playable"));
            object segment = TimelineClips(Field(_screen, "_playerAnimationTrack"))[0];
            Assert.That(Property<AnimationClip>(Property<UnityEngine.Object>(segment, "asset"), "clip").name,
                Does.Contain("WallLean_Trans_Stand"));
            CameraHandoffSample initial = CaptureCameraFrame((Camera)Field(_screen, "_presentationCamera"));
            var presentationFrames = new List<CameraHandoffSample>();
            var gameplayFrames = new List<CameraHandoffSample>();
            yield return RecordCameraTransition(presentationFrames, gameplayFrames);
            AssertFixedCameraTrajectory(initial, presentationFrames, gameplayFrames);
            float planarDisplacement = Vector3.ProjectOnPlane(gameplayFrames[0].PlayerPosition - initial.PlayerPosition,
                Vector3.up).magnitude;
            Assert.That(planarDisplacement, Is.EqualTo(0.969f).Within(0.06f),
                "正式起身动作的约 0.969 米根位移必须在同一次相机追赶中预先计入。");
            AssertRestored();
        }

        private IEnumerator RecordCameraTransition(List<CameraHandoffSample> presentationFrames,
            List<CameraHandoffSample> gameplayFrames)
        {
            Camera presentation = (Camera)Field(_screen, "_presentationCamera");
            StopRecordingCameraFrames();
            _cameraFrameRecorder = (context, camera) =>
            {
                if (!_screen || !_player || !_gameplayCamera || !camera ||
                    !Property<Animator>(_screen, "BoundAnimator")) return;
                List<CameraHandoffSample> frames = camera == presentation ? presentationFrames :
                    camera == _gameplayCamera ? gameplayFrames : null;
                if (frames == null || !camera.enabled ||
                    (camera == _gameplayCamera && frames.Count >= 13) ||
                    (frames.Count > 0 && frames[frames.Count - 1].Frame == Time.frameCount)) return;
                frames.Add(CaptureCameraFrame(camera));
            };
            RenderPipelineManager.beginCameraRendering += _cameraFrameRecorder;
            try
            {
                ((Button)Field(_screen, "_startButton")).onClick.Invoke();
                Assert.That(Property<bool>(_screen, "IsTransitioning"), Is.True);
                float deadline = Time.realtimeSinceStartup + 20f;
                while (gameplayFrames.Count < 13 && Time.realtimeSinceStartup < deadline) yield return null;
                if (gameplayFrames.Count < 13)
                    TestContext.WriteLine(CameraTransitionDiagnostic(presentationFrames, gameplayFrames));
                Assert.That(gameplayFrames.Count, Is.EqualTo(13),
                    "未完成展示相机交接，或未记录到连续十三个正常大厅渲染帧。");
            }
            finally
            {
                StopRecordingCameraFrames();
            }
        }

        private void StopRecordingCameraFrames()
        {
            if (_cameraFrameRecorder == null) return;
            RenderPipelineManager.beginCameraRendering -= _cameraFrameRecorder;
            _cameraFrameRecorder = null;
        }

        private string CameraTransitionDiagnostic(List<CameraHandoffSample> presentationFrames,
            List<CameraHandoffSample> gameplayFrames)
        {
            var report = new StringBuilder("相机过渡超时：展示帧=" + presentationFrames.Count +
                "，正常帧=" + gameplayFrames.Count);
            if (_screen && _player)
            {
                report.Append("，IsOpen=").Append(Property<bool>(_screen, "IsOpen"))
                    .Append("，transitioning=").Append(Property<bool>(_screen, "IsTransitioning"))
                    .Append("，restored=").Append(Field(_screen, "_gameplayRestored"));
                Camera view = (Camera)Field(_screen, "_presentationCamera");
                if (view && Property<Animator>(_screen, "BoundAnimator"))
                {
                    CameraHandoffSample current = CaptureCameraFrame(view);
                    report.AppendLine().Append("当前：").Append(FormatCameraFrame(current));
                    report.Append("，distance=").Append(Vector3.Distance(current.CameraPosition, current.TargetPosition).ToString("F7"))
                        .Append("，angle=").Append(Quaternion.Angle(current.CameraRotation, current.TargetRotation).ToString("F7"))
                        .Append("，fovDelta=").Append(Mathf.Abs(current.FieldOfView - current.TargetFieldOfView).ToString("F7"));
                }
            }
            foreach (List<CameraHandoffSample> frames in new[] { presentationFrames, gameplayFrames })
            {
                int stride = Mathf.Max(1, frames.Count / 8);
                for (int i = 0; i < frames.Count; i += stride)
                    report.AppendLine().Append(FormatCameraFrame(frames[i]));
                if (frames.Count > 0) report.AppendLine().Append("末帧：").Append(FormatCameraFrame(frames[frames.Count - 1]));
            }
            return report.ToString();
        }

        private static string FormatCameraFrame(CameraHandoffSample frame)
        {
            return "frame=" + frame.Frame + "，time=" + frame.StartTime.ToString("F6") +
                "/" + frame.Duration.ToString("F6") + "，restored=" + frame.GameplayRestored +
                "，view=" + frame.CameraPosition.ToString("F7") + "，rot=" + frame.CameraRotation.ToString("F7") +
                "，fov=" + frame.FieldOfView.ToString("F6") + "，target=" + frame.TargetPosition.ToString("F7") +
                "，targetRot=" + frame.TargetRotation.ToString("F7") + "，targetFov=" + frame.TargetFieldOfView.ToString("F6") +
                "，root=" + frame.PlayerPosition.ToString("F7") + "，rootRot=" + frame.PlayerRotation.ToString("F7") +
                "，velocity=" + frame.PlayerVelocity.ToString("F7") + "，grounded=" + frame.Grounded +
                "，gameplayEnabled=" + frame.GameplayOutputEnabled;
        }

        [UnityTest]
        public IEnumerator SettingsReturnsToStartAndDisableReleasesBothModalSessions()
        {
            yield return CreateScreen();
            Button settingsButton = (Button)Field(_screen, "_settingsButton");
            settingsButton.onClick.Invoke();
            yield return WaitUntil(() => Field(_screen, "_settingsMenu") is Component menu &&
                Property<bool>(menu, "IsOpen"), 15f, "开始界面的设置按钮没有打开共享设置页。");
            Component settings = (Component)Field(_screen, "_settingsMenu");
            CanvasGroup group = (CanvasGroup)Field(_screen, "_menuGroup");
            Assert.That(group.interactable, Is.False);
            Call(_screen, "BeginGame");
            Assert.That(Property<bool>(_screen, "IsTransitioning"), Is.False);
            ((Button)Field(settings, "_closeButton")).onClick.Invoke();
            Assert.That(Property<bool>(settings, "IsOpen"), Is.False);
            Assert.That(Property<bool>(_screen, "IsReady"), Is.True);
            Assert.That(group.interactable, Is.True);
            AssertPresentationLocked();

            settingsButton.onClick.Invoke();
            yield return WaitUntil(() => Property<bool>(settings, "IsOpen"), 10f,
                "关闭后应能从开始界面再次打开同一设置页。");
            Assert.That(Field(_screen, "_settingsMenu"), Is.SameAs(settings));
            _screen.gameObject.SetActive(false);
            Assert.That(Property<bool>(settings, "IsOpen"), Is.False);
            AssertRestored();
        }

        private IEnumerator VerifyTransitionGate(float actionDuration, float fadeDuration, string gate)
        {
            yield return CreateScreen();
            PlayableDirector director = (PlayableDirector)Field(_screen, "_startDirector");
            LobbyStartScreenTestPlayableAsset asset = Own(ScriptableObject.CreateInstance<LobbyStartScreenTestPlayableAsset>());
            asset.Duration = actionDuration;
            director.playableAsset = asset;
            SetField(_screen, "_fadeDuration", fadeDuration);
            Camera presentation = (Camera)Field(_screen, "_presentationCamera");
            presentation.transform.SetPositionAndRotation(_gameplayCamera.transform.position + new Vector3(6f, 2f, -4f),
                _gameplayCamera.transform.rotation * Quaternion.Euler(0f, 70f, 0f));
            presentation.fieldOfView = _gameplayCamera.fieldOfView + 20f;
            ((Button)Field(_screen, "_startButton")).onClick.Invoke();
            Assert.That(Property<bool>(_screen, "IsTransitioning"), Is.True);
            CanvasGroup group = (CanvasGroup)Field(_screen, "_menuGroup");
            Assert.That(group.interactable || group.blocksRaycasts, Is.False);
            Assert.That(Property<AnimationClip>(_screen, "CurrentIdleClip"), Is.Null);

            yield return WaitUntil(() => (float)Field(_screen, "_transitionTime") >= 0.15f,
                5f, "开始过渡没有推进。");
            Assert.That(Property<bool>(_screen, "IsOpen"), Is.True,
                gate + " 尚未完成时不能交出大厅控制权。");
            AssertPresentationLocked();
            if (gate == "action")
            {
                Assert.That(director.time, Is.LessThan(director.duration));
                Assert.That(group.alpha, Is.LessThanOrEqualTo(0.001f));
            }
            else if (gate == "fade")
            {
                Assert.That((bool)Field(_screen, "_gameplayRestored"), Is.True);
                Assert.That(group.alpha, Is.GreaterThan(0.1f));
            }
            yield return WaitUntil(() => !Property<bool>(_screen, "IsOpen"), 5f,
                "动作、UI 和相机完成后未进入可操作大厅。");
            AssertRestored();
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.Locked));
            Assert.That(Cursor.visible, Is.False);
        }

        private IEnumerator CreateScreen(Action<Component> configureBeforeActivation = null)
        {
            CreateScreenPlayer();
            CreateWeaponDisplay();
            yield return CreateScreenHost(configureBeforeActivation);
        }

        private void CreateScreenPlayer()
        {
            _player = Own(UnityEngine.Object.Instantiate(LoadPrefab(PlayerPrefabPath), new Vector3(30f, 0f, 20f),
                Quaternion.Euler(0f, 25f, 0f)));
            foreach (string type in new[] { "LobbyPlayerMoveCtrl", "LobbyPlayerAnimationCtrl", "PlayerInteractionCtrl" })
            {
                Behaviour behaviour = (Behaviour)_player.GetComponent(RuntimeType(type));
                Assert.That(behaviour, Is.Not.Null, type);
                _behaviourStates.Add(behaviour, behaviour.enabled);
            }
            foreach (AudioListener listener in _player.GetComponentsInChildren<AudioListener>(true))
                _behaviourStates.Add(listener, listener.enabled);
            Component cameraController = _player.GetComponentInChildren(RuntimeType("LobbyPlayerCameraCtrl"), true);
            _gameplayCamera = Property<Camera>(cameraController, "ViewCamera");
        }

        private IEnumerator CreateScreenHost(Action<Component> configureBeforeActivation = null, bool waitForReady = true)
        {
            CreateHud();
            GameObject inactiveParent = Own(new GameObject("开始界面激活前配置"));
            inactiveParent.SetActive(false);
            GameObject host = Own(UnityEngine.Object.Instantiate(LoadPrefab(ScreenPrefabPath), inactiveParent.transform, false));
            host.SetActive(false);
            host.transform.SetParent(null, false);
            host.transform.position = new Vector3(200f, 0f, 200f);
            _screen = host.GetComponent(RuntimeType("LobbyStartScreen"));
            Assert.That(_screen, Is.Not.Null);
            configureBeforeActivation?.Invoke(_screen);
            Transform anchor = (Transform)Field(_screen, "_playerAnchor");
            CreateCollisionBox("开始界面隔离测试地面", anchor.position - Vector3.up * 0.25f,
                new Vector3(40f, 0.5f, 40f));
            Physics.SyncTransforms();
            host.SetActive(true);
            if (!waitForReady) yield break;
            yield return WaitUntil(() => Property<bool>(_screen, "IsReady") &&
                !Property<bool>(_screen, "IsEntryLoading"), 20f,
                "正式开始界面没有完成保存角色绑定及机位初始化。");
        }

        private void CreateHud()
        {
            GameObject root = Own(new GameObject("开始界面测试大厅 HUD", typeof(RectTransform), typeof(Canvas),
                typeof(GraphicRaycaster), typeof(CanvasGroup)));
            root.SetActive(false);
            Component crosshair = root.AddComponent(RuntimeType("PlayerCrosshairUI"));
            SetField(crosshair, "_baseCrosshairGroup", root.GetComponent<CanvasGroup>());
            for (int i = 0; i < 2; i++)
            {
                GameObject child = new GameObject("测试子画布" + i, typeof(RectTransform), typeof(Canvas),
                    typeof(GraphicRaycaster));
                child.transform.SetParent(root.transform, false);
                child.GetComponent<Canvas>().overrideSorting = true;
                child.GetComponent<Canvas>().sortingOrder = 6100 + i;
                child.GetComponent<Canvas>().enabled = i == 0;
                child.GetComponent<GraphicRaycaster>().enabled = i == 0;
            }
            root.SetActive(true);
            foreach (Canvas canvas in root.GetComponentsInChildren<Canvas>(true))
                _canvasStates.Add(canvas, canvas.enabled);
            foreach (GraphicRaycaster raycaster in root.GetComponentsInChildren<GraphicRaycaster>(true))
                _raycasterStates.Add(raycaster, raycaster.enabled);
        }

        private void AssertPresentationLocked()
        {
            Assert.That(StaticProperty<bool>("GameplayModalSession", "IsAnyActive"), Is.True);
            Assert.That(StaticProperty<bool>("CameraControlAuthority", "IsControlled"), Is.True);
            Assert.That(Property<bool>(_player.GetComponent(RuntimeType("LobbyPlayerInputCtrl")), "IsGameplayInputBlocked"),
                Is.True);
            Assert.That(_gameplayCamera.enabled, Is.False);
            bool gameplayRestored = (bool)Field(_screen, "_gameplayRestored");
            foreach (KeyValuePair<Behaviour, bool> item in _behaviourStates)
            {
                string type = item.Key.GetType().Name;
                bool restoredEarly = gameplayRestored &&
                    (type == "LobbyPlayerMoveCtrl" || type == "LobbyPlayerAnimationCtrl");
                Assert.That(item.Key.enabled, Is.EqualTo(restoredEarly && item.Value), type);
            }
            foreach (Canvas canvas in _canvasStates.Keys) Assert.That(canvas.enabled, Is.False);
            foreach (GraphicRaycaster raycaster in _raycasterStates.Keys) Assert.That(raycaster.enabled, Is.False);
        }

        private void AssertRestored()
        {
            Assert.That(Property<bool>(_screen, "IsOpen"), Is.False);
            Assert.That(Property<bool>(_screen, "IsTransitioning"), Is.False);
            Assert.That(((CanvasGroup)Field(_screen, "_menuGroup")).alpha, Is.Zero);
            Assert.That(((Camera)Field(_screen, "_presentationCamera")).enabled, Is.False);
            Assert.That(_gameplayCamera.enabled, Is.True);
            foreach (KeyValuePair<Behaviour, bool> item in _behaviourStates)
                Assert.That(item.Key.enabled, Is.EqualTo(item.Value), item.Key.GetType().Name);
            foreach (KeyValuePair<Canvas, bool> item in _canvasStates)
                Assert.That(item.Key.enabled, Is.EqualTo(item.Value), item.Key.name);
            foreach (KeyValuePair<GraphicRaycaster, bool> item in _raycasterStates)
                Assert.That(item.Key.enabled, Is.EqualTo(item.Value), item.Key.name);
            Assert.That(Property<bool>(_player.GetComponent(RuntimeType("LobbyPlayerInputCtrl")), "IsGameplayInputBlocked"),
                Is.False);
            Assert.That(StaticProperty<bool>("GameplayModalSession", "IsAnyActive"), Is.EqualTo(_modalBaseline));
            Assert.That(StaticProperty<bool>("CameraControlAuthority", "IsControlled"), Is.EqualTo(_cameraBaseline));
        }

        private void SuspendExisting(Type type)
        {
            foreach (UnityEngine.Object item in UnityEngine.Object.FindObjectsByType(type,
                         FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                GameObject host = ((Component)item).gameObject;
                if (!host.activeInHierarchy || _suspendedObjects.Contains(host)) continue;
                _suspendedObjects.Add(host);
                host.SetActive(false);
            }
        }

        private void CreateCollisionBox(string objectName, Vector3 center, Vector3 size)
        {
            GameObject host = Own(new GameObject(objectName, typeof(BoxCollider)));
            host.transform.position = center;
            host.GetComponent<BoxCollider>().size = size;
        }

        private CameraHandoffSample CaptureCameraFrame(Camera camera)
        {
            Animator animator = Property<Animator>(_screen, "BoundAnimator");
            return new CameraHandoffSample
            {
                Frame = Time.frameCount,
                DeltaTime = Time.unscaledDeltaTime,
                StartTime = (double)Field(_screen, "_startTime"),
                Duration = ((PlayableDirector)Field(_screen, "_startDirector")).duration,
                GameplayRestored = (bool)Field(_screen, "_gameplayRestored"),
                CameraPosition = camera.transform.position,
                CameraRotation = camera.transform.rotation,
                FieldOfView = camera.fieldOfView,
                TargetPosition = (Vector3)Field(_screen, "_cameraTargetPosition"),
                TargetRotation = (Quaternion)Field(_screen, "_cameraTargetRotation"),
                TargetFieldOfView = (float)Field(_screen, "_cameraTargetFieldOfView"),
                PlayerPosition = _player.transform.position,
                PlayerRotation = _player.transform.rotation,
                PlayerVelocity = (Vector3)Field(_player.GetComponent(RuntimeType("LobbyPlayerMoveCtrl")), "_velocity"),
                Grounded = _player.GetComponent<CharacterController>().isGrounded,
                ModelPosition = animator.transform.position,
                ModelRotation = animator.transform.rotation,
                ModelLocalPosition = animator.transform.localPosition,
                ModelLocalRotation = animator.transform.localRotation,
                RootMotion = animator.applyRootMotion,
                MoveEnabled = ((Behaviour)_player.GetComponent(RuntimeType("LobbyPlayerMoveCtrl"))).enabled,
                AnimationEnabled = ((Behaviour)_player.GetComponent(RuntimeType("LobbyPlayerAnimationCtrl"))).enabled,
                InputBlocked = Property<bool>(_player.GetComponent(RuntimeType("LobbyPlayerInputCtrl")), "IsGameplayInputBlocked"),
                ModalActive = StaticProperty<bool>("GameplayModalSession", "IsAnyActive"),
                GameplayOutputEnabled = _gameplayCamera.enabled
            };
        }

        private static void AssertFixedCameraTrajectory(CameraHandoffSample initial,
            List<CameraHandoffSample> presentationFrames, List<CameraHandoffSample> gameplayFrames)
        {
            Assert.That(presentationFrames.Count, Is.GreaterThan(4));
            Assert.That(gameplayFrames.Count, Is.EqualTo(13));
            CameraHandoffSample target = presentationFrames[0];
            Vector3 axis = initial.CameraPosition - target.TargetPosition;
            Assert.That(axis.magnitude, Is.GreaterThan(0.5f));
            float previousDistance = axis.magnitude;
            float previousSpeed = float.PositiveInfinity;
            float maxStepError = 0f;
            foreach (CameraHandoffSample frame in presentationFrames)
            {
                string label = "渲染帧 " + frame.Frame;
                Assert.That(Vector3.Distance(frame.TargetPosition, target.TargetPosition), Is.LessThan(0.00001f), label + " 终点漂移。");
                Assert.That(Quaternion.Angle(frame.TargetRotation, target.TargetRotation), Is.LessThan(0.01f), label + " 终点旋转漂移。");
                Assert.That(frame.TargetFieldOfView, Is.EqualTo(target.TargetFieldOfView).Within(0.0001f));
                float distance = Vector3.Distance(frame.CameraPosition, target.TargetPosition);
                Assert.That(distance, Is.LessThanOrEqualTo(previousDistance + 0.00004f), label + " 距终点增加。");
                Vector3 fromTarget = frame.CameraPosition - target.TargetPosition;
                Assert.That(Vector3.Cross(fromTarget, axis.normalized).magnitude, Is.LessThan(0.0003f), label + " 偏离直线路径。");
                Assert.That(Vector3.Dot(fromTarget, axis.normalized), Is.GreaterThanOrEqualTo(-0.00004f), label + " 越过终点。");
                Assert.That(frame.Duration, Is.EqualTo(target.Duration));
                float normalizedTime = Mathf.Clamp01((float)(frame.StartTime / frame.Duration));
                float blend = Mathf.Sin(normalizedTime * Mathf.PI * 0.5f);
                float stepError = Vector3.Distance(frame.CameraPosition,
                    Vector3.Lerp(initial.CameraPosition, target.TargetPosition, blend));
                maxStepError = Mathf.Max(maxStepError, stepError);
                Assert.That(stepError, Is.LessThan(0.00015f), label + " 不符合按 Timeline 时长归一化的正弦减速 Lerp。");
                Assert.That(Quaternion.Angle(frame.CameraRotation,
                    Quaternion.Slerp(initial.CameraRotation, target.TargetRotation, blend)), Is.LessThan(0.06f), label);
                Assert.That(frame.FieldOfView,
                    Is.EqualTo(Mathf.Lerp(initial.FieldOfView, target.TargetFieldOfView, blend)).Within(0.005f), label);
                float actualProgress = Mathf.Clamp01(Vector3.Dot(initial.CameraPosition - frame.CameraPosition,
                    axis.normalized) / axis.magnitude);
                float speed = axis.magnitude * Mathf.PI / (2f * (float)frame.Duration) *
                    Mathf.Sqrt(Mathf.Max(0f, 1f - actualProgress * actualProgress));
                Assert.That(speed, Is.LessThanOrEqualTo(previousSpeed + 0.02f), label + " 出现再次加速。");
                previousSpeed = speed;
                Assert.That(frame.ModalActive && frame.InputBlocked, Is.True, label + " 提前解除操作锁。");
                Assert.That(frame.GameplayOutputEnabled, Is.False, label);
                previousDistance = distance;
            }
            CameraHandoffSample restored = presentationFrames.Find(frame => frame.MoveEnabled && frame.AnimationEnabled);
            CameraHandoffSample last = presentationFrames[presentationFrames.Count - 1];
            CameraHandoffSample firstGameplay = gameplayFrames[0];
            Assert.That(restored.Frame, Is.GreaterThan(0), "正常角色组件必须在展示相机仍输出时恢复。");
            Assert.That(last.Frame, Is.GreaterThanOrEqualTo(restored.Frame));
            Assert.That(firstGameplay.Frame - restored.Frame, Is.EqualTo(1),
                "动作结束后正常相机应在下一帧接管，不能出现第二段追赶。");
            Assert.That(last.StartTime, Is.GreaterThanOrEqualTo(target.Duration));
            Assert.That(Vector3.Distance(last.CameraPosition, target.TargetPosition), Is.LessThan(0.00015f),
                "起身动作结束时必须已到达固定机位。");
            Assert.That(Vector3.Distance(firstGameplay.CameraPosition, target.TargetPosition), Is.LessThan(0.003f),
                "点击时预测的终点必须等于正常大厅的实际输出机位。");
            Assert.That(Vector3.Distance(firstGameplay.CameraPosition, last.CameraPosition), Is.LessThan(0.003f));
            Assert.That(Quaternion.Angle(firstGameplay.CameraRotation, last.CameraRotation), Is.LessThan(0.1f));
            Assert.That(Mathf.Abs(firstGameplay.FieldOfView - last.FieldOfView), Is.LessThan(0.02f));
            foreach (CameraHandoffSample frame in gameplayFrames)
            {
                Assert.That(Vector3.Distance(frame.PlayerPosition, last.PlayerPosition), Is.LessThan(0.005f),
                    "正常相机接管后的角色根位置变化。末展示：" + FormatCameraFrame(last) +
                    "；首正常：" + FormatCameraFrame(firstGameplay) + "；当前：" + FormatCameraFrame(frame));
                Assert.That(Vector3.Distance(frame.CameraPosition, firstGameplay.CameraPosition), Is.LessThan(0.003f),
                    "正常大厅接管后不能出现第二段相机移动。");
                Assert.That(frame.InputBlocked || frame.ModalActive, Is.False);
            }
            TestContext.WriteLine("展示渲染帧数：" + presentationFrames.Count + "；最大正弦轨迹误差：" + maxStepError +
                "；相机交接距离：" + Vector3.Distance(firstGameplay.CameraPosition, last.CameraPosition));
        }

        private struct CameraHandoffSample
        {
            public int Frame;
            public float DeltaTime;
            public double StartTime;
            public double Duration;
            public bool GameplayRestored;
            public Vector3 CameraPosition;
            public Quaternion CameraRotation;
            public float FieldOfView;
            public Vector3 TargetPosition;
            public Quaternion TargetRotation;
            public float TargetFieldOfView;
            public Vector3 PlayerPosition;
            public Quaternion PlayerRotation;
            public Vector3 PlayerVelocity;
            public bool Grounded;
            public Vector3 ModelPosition;
            public Quaternion ModelRotation;
            public Vector3 ModelLocalPosition;
            public Quaternion ModelLocalRotation;
            public bool RootMotion;
            public bool MoveEnabled;
            public bool AnimationEnabled;
            public bool InputBlocked;
            public bool ModalActive;
            public bool GameplayOutputEnabled;
        }

        private AnimationClip CreateClip(string clipName, float duration)
        {
            AnimationClip clip = Own(new AnimationClip { name = clipName });
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(string.Empty, typeof(Transform),
                "m_LocalPosition.x"), AnimationCurve.Linear(0f, 0f, duration, 0f));
            return clip;
        }

        private AnimationClip CreateRootMotionClip(Vector3 startPosition, Vector3 endPosition,
            Quaternion startRotation, Quaternion endRotation, float duration)
        {
            AnimationClip clip = Own(new AnimationClip { name = "已知起身根位移", frameRate = 60f });
            string[] axes = { "x", "y", "z" };
            for (int i = 0; i < axes.Length; i++)
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(string.Empty, typeof(Transform),
                    "m_LocalPosition." + axes[i]), AnimationCurve.Linear(0f, startPosition[i], duration, endPosition[i]));
            string[] rotationAxes = { "x", "y", "z", "w" };
            for (int i = 0; i < rotationAxes.Length; i++)
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(string.Empty, typeof(Transform),
                    "m_LocalRotation." + rotationAxes[i]), AnimationCurve.Linear(0f, startRotation[i], duration, endRotation[i]));
            clip.EnsureQuaternionContinuity();
            return clip;
        }

        private PlayableAsset CreateIdleTimeline(AnimationClip[] clips, out UnityEngine.Object track)
        {
            Type timelineType = Type.GetType("UnityEngine.Timeline.TimelineAsset, Unity.Timeline");
            Type trackType = Type.GetType("UnityEngine.Timeline.AnimationTrack, Unity.Timeline");
            Assert.That(timelineType, Is.Not.Null);
            Assert.That(trackType, Is.Not.Null);
            PlayableAsset timeline = Own((PlayableAsset)ScriptableObject.CreateInstance(timelineType));
            MethodInfo createTrack = timelineType.GetMethod("CreateTrack", new[]
            {
                typeof(Type), Type.GetType("UnityEngine.Timeline.TrackAsset, Unity.Timeline"), typeof(string)
            });
            Assert.That(createTrack, Is.Not.Null);
            track = Own((UnityEngine.Object)createTrack.Invoke(timeline, new object[]
                { trackType, null, "原生随机待机动画" }));
            MethodInfo createClip = trackType.GetMethod("CreateClip", new[] { typeof(AnimationClip) });
            Assert.That(createClip, Is.Not.Null);
            double start = 0d;
            foreach (AnimationClip clip in clips)
            {
                object segment = createClip.Invoke(track, new object[] { clip });
                segment.GetType().GetProperty("start").SetValue(segment, start);
                segment.GetType().GetProperty("duration").SetValue(segment, (double)clip.length);
                Own(Property<UnityEngine.Object>(segment, "asset"));
                start += clip.length + 0.1d;
            }
            return timeline;
        }

        private static List<object> TimelineClips(object track)
        {
            var clips = new List<object>();
            foreach (object clip in (IEnumerable)Call(track, "GetClips")) clips.Add(clip);
            return clips;
        }

        private static Quaternion[] EvaluateSkeletonPose(PlayableDirector director, object segment,
            Animator animator, float normalizedTime)
        {
            director.time = Property<double>(segment, "start") + Property<double>(segment, "duration") * normalizedTime;
            director.Evaluate();
            return ReadSkeletonPose(animator);
        }

        private static void AssertRenderedSkeletonMatchesTimeline(PlayableDirector director, Animator animator,
            string actionName)
        {
            Quaternion[] renderedPose = ReadSkeletonPose(animator);
            double renderedTime = director.time;
            director.Evaluate();
            Assert.That(director.time, Is.EqualTo(renderedTime));
            Assert.That(PoseAngle(renderedPose, ReadSkeletonPose(animator)), Is.LessThan(0.1f),
                actionName + "的帧末骨骼必须保持 Timeline 姿势，不能被 Animator 正常更新覆盖。");
        }

        private static Quaternion[] ReadSkeletonPose(Animator animator)
        {
            HumanBodyBones[] bones =
            {
                HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Head,
                HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
                HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
                HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm,
                HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm
            };
            var pose = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                Transform bone = animator.GetBoneTransform(bones[i]);
                Assert.That(bone, Is.Not.Null, bones[i].ToString());
                pose[i] = bone.localRotation;
            }
            return pose;
        }

        private static Vector3[] ReadHandoffBonePositions(Animator animator)
        {
            HumanBodyBones[] bones =
            {
                HumanBodyBones.Hips, HumanBodyBones.Head,
                HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot
            };
            var positions = new Vector3[bones.Length];
            for (int i = 0; i < bones.Length; i++) positions[i] = animator.GetBoneTransform(bones[i]).position;
            return positions;
        }

        private static float LargestPoseChange(IReadOnlyList<Quaternion[]> poses)
        {
            float change = 0f;
            for (int i = 0; i < poses.Count; i++)
                for (int j = i + 1; j < poses.Count; j++) change = Mathf.Max(change, PoseAngle(poses[i], poses[j]));
            return change;
        }

        private static float PoseAngle(Quaternion[] first, Quaternion[] second)
        {
            Assert.That(first.Length, Is.EqualTo(second.Length));
            float largestAngle = 0f;
            for (int i = 0; i < first.Length; i++)
                largestAngle = Mathf.Max(largestAngle, Quaternion.Angle(first[i], second[i]));
            return largestAngle;
        }

        private static void AssertCameraPose(Camera presentation, Transform pose, Vector3 expectedPosition,
            Quaternion expectedRotation, Vector3 poseLocalPosition, Quaternion poseLocalRotation,
            Vector3 outputLocalPosition, Quaternion outputLocalRotation)
        {
            Assert.That(presentation.enabled, Is.True);
            Assert.That(Vector3.Distance(presentation.transform.position, expectedPosition), Is.LessThan(0.002f));
            Assert.That(Quaternion.Angle(presentation.transform.rotation, expectedRotation), Is.LessThan(0.05f));
            Assert.That(Vector3.Distance(pose.localPosition, poseLocalPosition), Is.LessThan(0.002f));
            Assert.That(Quaternion.Angle(pose.localRotation, poseLocalRotation), Is.LessThan(0.05f));
            Assert.That(Vector3.Distance(presentation.transform.localPosition, outputLocalPosition), Is.LessThan(0.002f));
            Assert.That(Quaternion.Angle(presentation.transform.localRotation, outputLocalRotation), Is.LessThan(0.05f));
        }

        private static void AssertTimelineAtClip(PlayableDirector director, object track, AnimationClip source)
        {
            Assert.That(source, Is.Not.Null);
            object selected = null;
            foreach (object segment in TimelineClips(track))
            {
                if (Property<AnimationClip>(Property<UnityEngine.Object>(segment, "asset"), "clip") != source)
                    continue;
                selected = segment;
                break;
            }
            Assert.That(selected, Is.Not.Null, "当前随机动作必须来自实际 Timeline 动画轨道。");
            Assert.That(director.time, Is.GreaterThanOrEqualTo(Property<double>(selected, "start")));
            Assert.That(director.time, Is.LessThan(Property<double>(selected, "end")));
        }

        private T Own<T>(T item) where T : UnityEngine.Object
        {
            _ownedObjects.Add(item);
            return item;
        }

        private static GameObject LoadPrefab(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            return prefab;
        }

        private static IEnumerator WaitUntil(Func<bool> predicate, float timeout, string message)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while (!predicate() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(predicate(), Is.True, message);
        }

        private static Type RuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, name);
            return type;
        }

        private static object Field(object target, string name)
        {
            FieldInfo field = target.GetType().GetField(name, Private);
            Assert.That(field, Is.Not.Null, name);
            return field.GetValue(target);
        }

        private static void SetField(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(name, Private);
            Assert.That(field, Is.Not.Null, name);
            field.SetValue(target, value);
        }

        private static T Property<T>(object target, string name)
        {
            return (T)target.GetType().GetProperty(name).GetValue(target);
        }

        private static T StaticProperty<T>(string type, string name)
        {
            return (T)RuntimeType(type).GetProperty(name, BindingFlags.Public | BindingFlags.Static).GetValue(null);
        }

        private static object Call(object target, string name, params object[] arguments)
        {
            MethodInfo method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, name);
            return method.Invoke(target, arguments);
        }
    }

    public sealed class LobbyStartScreenTestPlayableAsset : PlayableAsset
    {
        public double Duration = 1d;
        public override double duration => Duration;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            Playable playable = Playable.Create(graph);
            playable.SetDuration(Duration);
            return playable;
        }
    }
}
#endif
