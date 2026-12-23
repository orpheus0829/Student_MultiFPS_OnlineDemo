using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class FootstepAudioPlayModeTests
    {
        private static object _lastNoise;

        [Test]
        public void SharedFootstepSource_UsesNoiseRangeAndSettingsSfxVolume()
        {
            Type catalogType = GetRuntimeType("FootstepSoundCatalog");
            UnityEngine.Object catalog = Resources.Load(
                "Combat/FootstepPreviewCatalog", catalogType);
            Assert.That(catalog, Is.Not.Null);
            Assert.That((int)catalogType.GetProperty("SoundSetCount").GetValue(catalog),
                Is.GreaterThanOrEqualTo(2));

            Type emitterType = GetRuntimeType("AINoiseEmitter");
            Type busType = GetRuntimeType("AINoiseBus");
            EventInfo emitted = busType.GetEvent("NoiseEmitted");
            Type noiseType = emitted.EventHandlerType.GetGenericArguments()[0];
            MethodInfo handler = typeof(FootstepAudioPlayModeTests)
                .GetMethod(nameof(CaptureNoise), BindingFlags.NonPublic | BindingFlags.Static)
                .MakeGenericMethod(noiseType);
            Delegate callback = Delegate.CreateDelegate(emitted.EventHandlerType, handler);
            GameObject actor = new GameObject("脚步事件测试");
            Component emitter = actor.AddComponent(emitterType);
            MethodInfo emitStep = emitterType.GetMethod("EmitStep",
                BindingFlags.NonPublic | BindingFlags.Instance);
            emitted.AddEventHandler(null, callback);

            try
            {
                float[] radii = { 6f, 14f };
                AudioSource source = null;
                for (int i = 0; i < radii.Length; i++)
                {
                    Vector3 position = new Vector3(117f + i, 3f, -63f);
                    actor.transform.position = position;
                    _lastNoise = null;
                    emitStep.Invoke(emitter, new object[] { radii[i], 1f, i > 0, false });
                    Assert.That(_lastNoise, Is.Not.Null);
                    float noiseRadius = (float)noiseType.GetProperty("Radius").GetValue(_lastNoise);
                    source = FindFootstepSource(position);
                    Assert.That(source, Is.Not.Null);
                    Assert.That(source.spatialBlend, Is.EqualTo(1f));
                    Assert.That(source.rolloffMode, Is.EqualTo(AudioRolloffMode.Linear));
                    Assert.That(source.maxDistance, Is.EqualTo(noiseRadius));
                }

                Type audioType = GetRuntimeType("AudioMgr");
                object manager = audioType.GetProperty("instance",
                    BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
                Type channelType = GetRuntimeType("GJAudioVolumeChannel");
                object sfx = Enum.Parse(channelType, "Sfx");
                MethodInfo getVolume = audioType.GetMethod("GetVolume");
                MethodInfo setVolume = audioType.GetMethod("SetVolume");
                float original = (float)getVolume.Invoke(manager, new[] { sfx });
                try
                {
                    setVolume.Invoke(manager, new object[] { sfx, 0f });
                    Assert.That(source.volume, Is.EqualTo(0f).Within(0.0001f));
                }
                finally
                {
                    setVolume.Invoke(manager, new object[] { sfx, original });
                }
            }
            finally
            {
                emitted.RemoveEventHandler(null, callback);
                UnityEngine.Object.Destroy(actor);
            }
        }

        private static void CaptureNoise<T>(T noise)
        {
            _lastNoise = noise;
        }

        [Test]
        public void FixedSceneSounds_UseRequestedGroundSoundsIncludingSand()
        {
            Type catalogType = GetRuntimeType("FootstepSoundCatalog");
            UnityEngine.Object catalog = Resources.Load(
                "Combat/FootstepPreviewCatalog", catalogType);
            Assert.That(catalog, Is.Not.Null);
            MethodInfo getIndex = catalogType.GetMethod("GetSoundSetIndex",
                new[] { typeof(string) });
            MethodInfo getModeIndex = catalogType.GetMethod("GetSoundSetIndex",
                new[] { typeof(string), typeof(bool) });
            MethodInfo getResourceId = catalogType.GetMethod("GetResourceId",
                new[] { typeof(string), typeof(bool), typeof(int) });
            MethodInfo getModeResourceId = catalogType.GetMethod("GetResourceId",
                new[] { typeof(string), typeof(bool), typeof(int), typeof(bool) });
            string[] scenes =
            {
                "Lobby", "example", "BattleField1", "BattleField2",
                "BattleField3", "BattleField4", "BattleField5"
            };
            int[] expected = { 0, 3, 0, 3, 2, 0, 0 };
            for (int i = 0; i < scenes.Length; i++)
            {
                int index = (int)getIndex.Invoke(catalog, new object[] { scenes[i] });
                Assert.That(index, Is.EqualTo(expected[i]), scenes[i]);
                Assert.That(getResourceId.Invoke(catalog,
                    new object[] { scenes[i], false, 0 }), Is.Not.Null.And.Not.Empty, scenes[i]);
                Assert.That(getResourceId.Invoke(catalog,
                    new object[] { scenes[i], true, 0 }), Is.Not.Null.And.Not.Empty, scenes[i]);
            }
            Assert.That(getModeIndex.Invoke(catalog, new object[] { "Lobby", true }),
                Is.EqualTo(3), "大厅场景内的靶场模式必须使用沙地音效组。");
            Assert.That(getModeResourceId.Invoke(catalog,
                new object[] { "Lobby", false, 0, true }), Is.EqualTo(
                    "audio.footstep.sand.walk.footstep_sand_walking_1_01"));
            Assert.That(getModeResourceId.Invoke(catalog,
                new object[] { "Lobby", true, 0, true }), Is.EqualTo(
                    "audio.footstep.sand.sprint.footstep_sand_running_1_01"));
            string walk = (string)getResourceId.Invoke(catalog,
                new object[] { "BattleField2", false, 0 });
            string run = (string)getResourceId.Invoke(catalog,
                new object[] { "BattleField2", true, 0 });
            Assert.That(walk, Is.Not.SameAs(run));
        }

        [UnityTest]
        public IEnumerator ShootingRangeModeInLobbyScene_PlaysSandFootsteps()
        {
            Type modeType = GetRuntimeType("LobbyCombatModeInteraction");
            FieldInfo activeMode = modeType.GetField("_activeMode",
                BindingFlags.NonPublic | BindingFlags.Static);
            object previousMode = activeMode.GetValue(null);
            GameObject actor = new GameObject("靶场沙地脚步测试");
            actor.transform.position = new Vector3(411f, 3f, -63f);
            Component emitter = actor.AddComponent(GetRuntimeType("AINoiseEmitter"));
            MethodInfo emitStep = GetRuntimeType("AINoiseEmitter").GetMethod("EmitStep",
                BindingFlags.NonPublic | BindingFlags.Instance);
            try
            {
                activeMode.SetValue(null, Enum.Parse(activeMode.FieldType, "ShootingRange"));
                emitStep.Invoke(emitter, new object[] { 6f, 0.8f, false, false });
                AudioSource source = FindFootstepSource(actor.transform.position);
                Assert.That(source, Is.Not.Null);
                float timeout = Time.realtimeSinceStartup + 5f;
                while (!source.clip && Time.realtimeSinceStartup < timeout)
                {
                    yield return null;
                }
                StringAssert.Contains("Sand", source.clip.name);
            }
            finally
            {
                activeMode.SetValue(null, previousMode);
                UnityEngine.Object.Destroy(actor);
            }
        }

        [Test]
        public void FixedWalkAndSprintTiming_ControlPlayback()
        {
            Type serviceType = GetRuntimeType("FootstepAudioService");
            MethodInfo getInterval = serviceType.GetMethod("GetStepInterval",
                new[] { typeof(bool), typeof(bool) });
            MethodInfo play = serviceType.GetMethod("Play",
                new[] { typeof(Vector3), typeof(float), typeof(bool),
                    typeof(string), typeof(bool) });
            Assert.That((float)getInterval.Invoke(null, new object[] { false, false }),
                Is.EqualTo(0.544f).Within(0.001f));
            Assert.That((float)getInterval.Invoke(null, new object[] { true, false }),
                Is.EqualTo(0.365f).Within(0.001f));
            Assert.That((float)getInterval.Invoke(null, new object[] { false, true }),
                Is.EqualTo(0.547f).Within(0.001f));
            Assert.That((float)getInterval.Invoke(null, new object[] { true, true }),
                Is.EqualTo(0.442f).Within(0.001f));
            Vector3 walkPosition = new Vector3(213f, 3f, -63f);
            Vector3 sprintPosition = new Vector3(214f, 3f, -63f);
            Vector3 lobbyWalkPosition = new Vector3(215f, 3f, -63f);
            Vector3 lobbySprintPosition = new Vector3(216f, 3f, -63f);
            play.Invoke(null, new object[] { walkPosition, 6f, false, "Lobby", false });
            play.Invoke(null, new object[] { sprintPosition, 14f, true, "Lobby", false });
            play.Invoke(null, new object[] { lobbyWalkPosition, 6f, false, "Lobby", true });
            play.Invoke(null, new object[] { lobbySprintPosition, 14f, true, "Lobby", true });
            Assert.That(FindFootstepSource(walkPosition).pitch,
                Is.EqualTo(1.18f).Within(0.001f));
            Assert.That(FindFootstepSource(sprintPosition).pitch,
                Is.EqualTo(1.516f).Within(0.001f));
            Assert.That(FindFootstepSource(lobbyWalkPosition).pitch,
                Is.EqualTo(1.174f).Within(0.001f));
            Assert.That(FindFootstepSource(lobbySprintPosition).pitch,
                Is.EqualTo(1.529f).Within(0.001f));
        }

        [Test]
        public void LobbyMovement_PlaysFootstepsAndSliding_EmitsNoiseOnly()
        {
            Type emitterType = GetRuntimeType("AINoiseEmitter");
            Type lobbyMoveType = GetRuntimeType("LobbyPlayerMoveCtrl");
            Type combatMoveType = GetRuntimeType("PlayerMoveCtrl");
            Type busType = GetRuntimeType("AINoiseBus");
            EventInfo emitted = busType.GetEvent("NoiseEmitted");
            Type noiseType = emitted.EventHandlerType.GetGenericArguments()[0];
            MethodInfo handler = typeof(FootstepAudioPlayModeTests)
                .GetMethod(nameof(CaptureNoise), BindingFlags.NonPublic | BindingFlags.Static)
                .MakeGenericMethod(noiseType);
            Delegate callback = Delegate.CreateDelegate(emitted.EventHandlerType, handler);
            MethodInfo update = emitterType.GetMethod("Update",
                BindingFlags.NonPublic | BindingFlags.Instance);
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(315f, -0.5f, -63f);
            floor.transform.localScale = new Vector3(12f, 1f, 12f);
            GameObject lobby = new GameObject("大厅脚步测试");
            lobby.SetActive(false);
            lobby.transform.position = new Vector3(314f, 1f, -63f);
            CharacterController controller = lobby.AddComponent<CharacterController>();
            Component lobbyMove = lobby.AddComponent(lobbyMoveType);
            Component lobbyEmitter = lobby.AddComponent(emitterType);
            GameObject slider = new GameObject("滑铲脚步测试");
            slider.SetActive(false);
            slider.transform.position = new Vector3(316f, 1f, -63f);
            Component combatMove = slider.AddComponent(combatMoveType);
            Component slideEmitter = slider.AddComponent(emitterType);
            emitted.AddEventHandler(null, callback);
            try
            {
                lobby.SetActive(true);
                Physics.SyncTransforms();
                controller.Move(Vector3.down * 0.1f);
                Assert.That((bool)lobbyMoveType.GetProperty("IsGrounded")
                    .GetValue(lobbyMove), Is.True);
                lobbyMoveType.GetField("_velocity",
                    BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(lobbyMove, Vector3.forward);
                _lastNoise = null;
                update.Invoke(lobbyEmitter, null);
                Assert.That(_lastNoise, Is.Not.Null);
                Assert.That((float)noiseType.GetProperty("Radius")
                    .GetValue(_lastNoise), Is.EqualTo(6f));
                Assert.That(FindFootstepSource(lobby.transform.position), Is.Not.Null);

                lobby.transform.position = new Vector3(313f, 1f, -63f);
                lobbyMoveType.GetField("_sprintHeld",
                    BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(lobbyMove, true);
                lobbyMoveType.GetField("_moveInput",
                    BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(lobbyMove, Vector2.up);
                emitterType.GetField("_nextMovementNoiseTime",
                    BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(lobbyEmitter, 0f);
                _lastNoise = null;
                update.Invoke(lobbyEmitter, null);
                Assert.That(_lastNoise, Is.Not.Null);
                Assert.That((float)noiseType.GetProperty("Radius")
                    .GetValue(_lastNoise), Is.EqualTo(14f));
                AudioSource lobbySprint = FindFootstepSource(lobby.transform.position);
                Assert.That(lobbySprint, Is.Not.Null);
                Assert.That(lobbySprint.pitch, Is.EqualTo(1.529f).Within(0.001f));

                slider.SetActive(true);
                combatMoveType.GetField("_isSliding",
                    BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(combatMove, true);
                _lastNoise = null;
                update.Invoke(slideEmitter, null);
                Assert.That(_lastNoise, Is.Not.Null);
                Assert.That((float)noiseType.GetProperty("Radius")
                    .GetValue(_lastNoise), Is.EqualTo(20f));
                Assert.That(FindFootstepSource(slider.transform.position), Is.Null);
            }
            finally
            {
                emitted.RemoveEventHandler(null, callback);
                UnityEngine.Object.Destroy(lobby);
                UnityEngine.Object.Destroy(slider);
                UnityEngine.Object.Destroy(floor);
            }
        }

        private static AudioSource FindFootstepSource(Vector3 position)
        {
            AudioSource[] sources = UnityEngine.Object.FindObjectsByType<AudioSource>(
                FindObjectsSortMode.None);
            for (int i = 0; i < sources.Length; i++)
            {
                if (sources[i].name == "脚步音效" &&
                    sources[i].transform.position == position)
                {
                    return sources[i];
                }
            }
            return null;
        }

        private static Type GetRuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, name);
            return type;
        }
    }
}
