// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.LowLevel;
using System.Linq;
using UnityEngine.Scripting;
#if UNITY_EDITOR
using UnityEditor.Compilation;
using UnityEditor;
#if UNITY_2023_1_OR_NEWER
using UnityEditor.Build;
#endif
#endif

[assembly: AlwaysLinkAssembly]

namespace MagicaCloth2
{
    public static partial class MagicaManager
    {
        static List<IManager> managers = null;

        public static TimeManager Time => managers?[0] as TimeManager;
        public static TeamManager Team => managers?[1] as TeamManager;
        public static ClothManager Cloth => managers?[2] as ClothManager;
        public static RenderManager Render => managers?[3] as RenderManager;
        public static TransformManager Bone => managers?[4] as TransformManager;
        public static VirtualMeshManager VMesh => managers?[5] as VirtualMeshManager;
        public static SimulationManager Simulation => managers?[6] as SimulationManager;
        public static ColliderManager Collider => managers?[7] as ColliderManager;
        public static WindManager Wind => managers?[8] as WindManager;
        public static PreBuildManager PreBuild => managers?[9] as PreBuildManager;

        public delegate void UpdateMethod();

        public static UpdateMethod afterEarlyUpdateDelegate;

        public static UpdateMethod afterFixedUpdateDelegate;

        public static UpdateMethod firstPreUpdateDelegate;

        public static UpdateMethod afterUpdateDelegate;

        public static UpdateMethod beforeLateUpdateDelegate;

        public static UpdateMethod afterLateUpdateDelegate;

        public static UpdateMethod afterDelayedDelegate;

        public static UpdateMethod afterRenderingDelegate;

        public static UpdateMethod defaultUpdateDelegate;


        static volatile bool isPlaying = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Initialize()
        {
            Dispose();

            Develop.DebugLog("SubsystemRegistration");

#if UNITY_EDITOR
            CompilationPipeline.compilationStarted += OnStarted;
#endif

            managers = new List<IManager>();
            managers.Add(new TimeManager());
            managers.Add(new TeamManager());
            managers.Add(new ClothManager());
            managers.Add(new RenderManager());
            managers.Add(new TransformManager());
            managers.Add(new VirtualMeshManager());
            managers.Add(new SimulationManager());
            managers.Add(new ColliderManager());
            managers.Add(new WindManager());
            managers.Add(new PreBuildManager());
            foreach (var manager in managers)
                manager.Initialize();

            InitCustomGameLoop();

            Application.quitting += OnAppQuitting;

            isPlaying = true;
        }

#if UNITY_EDITOR
        [InitializeOnLoadMethod]
        static void PlayModeStateChange()
        {
            try
            {
#if UNITY_2023_1_OR_NEWER
                var namedBuildTarget = NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup);
                PlayerSettings.GetScriptingDefineSymbols(namedBuildTarget, out string[] newDefines);
                if (newDefines.Contains(Define.System.DefineSymbol) == false)
                {
                    PlayerSettings.SetScriptingDefineSymbols(namedBuildTarget, newDefines.Concat(new string[] { Define.System.DefineSymbol }).ToArray());
                }
#else
                var newDefines = PlayerSettings.GetScriptingDefineSymbolsForGroup(EditorUserBuildSettings.selectedBuildTargetGroup).Split(';');
                if (newDefines.Contains(Define.System.DefineSymbol) == false)
                {
                    PlayerSettings.SetScriptingDefineSymbolsForGroup(EditorUserBuildSettings.selectedBuildTargetGroup, newDefines.Concat(new string[] { Define.System.DefineSymbol }).ToArray());
                }
#endif
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }

            EditorApplication.playModeStateChanged += (mode) =>
            {
                Develop.DebugLog($"PlayModeStateChanged:{mode} F:{UnityEngine.Time.frameCount}");

                if (mode == UnityEditor.PlayModeStateChange.EnteredEditMode)
                {

                    isPlaying = false;
                    EnterdEditMode();

                    EditorApplication.update += EditoruUpdate;
                }

                if (mode == UnityEditor.PlayModeStateChange.ExitingEditMode)
                {
                    EditorApplication.update -= EditoruUpdate;
                }


            };
        }

        static void OnStarted(object obj)
        {
            isPlaying = false;
            EnterdEditMode();

        }


        static void EnterdEditMode()
        {
            if (managers != null)
            {
                foreach (var manager in managers)
                {
                    manager.EnterdEditMode();
                }
            }
        }

        static void EditoruUpdate()
        {
            defaultUpdateDelegate?.Invoke();
        }
#endif

        static void OnAppQuitting()
        {
            Develop.DebugLog($"OnAppQuitting!");
            Dispose();
        }

        static void Dispose()
        {
            Develop.DebugLog("Manager Dispose!");

            if (managers != null)
            {
                foreach (var manager in managers)
                    manager.Dispose();
                managers = null;
            }

            OnPreSimulation = null;
            OnPostSimulation = null;

            Application.quitting -= OnAppQuitting;

            isPlaying = false;
        }

        public static bool IsPlaying()
        {
            return isPlaying && Application.isPlaying;
        }

        public static void InitCustomGameLoop()
        {
            PlayerLoopSystem playerLoop = PlayerLoop.GetCurrentPlayerLoop();

            if (CheckRegist(ref playerLoop))
            {
                return;
            }

            SetCustomGameLoop(ref playerLoop);

            PlayerLoop.SetPlayerLoop(playerLoop);
        }

        static void SetCustomGameLoop(ref PlayerLoopSystem playerLoop)
        {
#if false
            foreach (var header in playerLoop.subSystemList)
            {
                Debug.LogFormat("------{0}------", header.type.Name);
                foreach (var subSystem in header.subSystemList)
                {
                    Debug.LogFormat("{0}.{1}", header.type.Name, subSystem.type.Name);
                }
            }
#endif

            PlayerLoopSystem afterEarlyUpdate = new PlayerLoopSystem()
            {
                type = typeof(MagicaManager),
                updateDelegate = () => afterEarlyUpdateDelegate?.Invoke()
            };
            AddPlayerLoop(afterEarlyUpdate, ref playerLoop, "EarlyUpdate", string.Empty, firstLast: 1);

            PlayerLoopSystem afterFixedUpdate = new PlayerLoopSystem()
            {
                type = typeof(MagicaManager),
                updateDelegate = () =>
                {
                    afterFixedUpdateDelegate?.Invoke();
                }
            };
            AddPlayerLoop(afterFixedUpdate, ref playerLoop, "FixedUpdate", "ScriptRunBehaviourFixedUpdate");

            PlayerLoopSystem firstPreUpdate = new PlayerLoopSystem()
            {
                type = typeof(MagicaManager),
                updateDelegate = () =>
                {
                    firstPreUpdateDelegate?.Invoke();
                }
            };
            AddPlayerLoop(firstPreUpdate, ref playerLoop, "PreUpdate", string.Empty, firstLast: -1);

            PlayerLoopSystem afterUpdate = new PlayerLoopSystem()
            {
                type = typeof(MagicaManager),
                updateDelegate = () =>
                {
                    afterUpdateDelegate?.Invoke();

                    if (Application.isPlaying)
                    {
                        defaultUpdateDelegate?.Invoke();
                    }
                }
            };
            AddPlayerLoop(afterUpdate, ref playerLoop, "Update", "ScriptRunDelayedTasks");

            PlayerLoopSystem beforeLateUpdate = new PlayerLoopSystem()
            {
                type = typeof(MagicaManager),
                updateDelegate = () => beforeLateUpdateDelegate?.Invoke()
            };
            AddPlayerLoop(beforeLateUpdate, ref playerLoop, "PreLateUpdate", "ScriptRunBehaviourLateUpdate", before: true);

            PlayerLoopSystem afterLateUpdate = new PlayerLoopSystem()
            {
                type = typeof(MagicaManager),
                updateDelegate = () => afterLateUpdateDelegate?.Invoke()
            };
            AddPlayerLoop(afterLateUpdate, ref playerLoop, "PreLateUpdate", "ScriptRunBehaviourLateUpdate");

            PlayerLoopSystem afterDelayedUpdate = new PlayerLoopSystem()
            {
                type = typeof(MagicaManager),
                updateDelegate = () => afterDelayedDelegate?.Invoke()
            };
            AddPlayerLoop(afterDelayedUpdate, ref playerLoop, "PostLateUpdate", "ScriptRunDelayedDynamicFrameRate");

            PlayerLoopSystem afterRendering = new PlayerLoopSystem()
            {
                type = typeof(MagicaManager),
                updateDelegate = () => afterRenderingDelegate?.Invoke()
            };
            AddPlayerLoop(afterRendering, ref playerLoop, "PostLateUpdate", "FinishFrameRendering");
        }

        static void AddPlayerLoop(PlayerLoopSystem method, ref PlayerLoopSystem playerLoop, string categoryName, string systemName, int firstLast = 0, bool before = false)
        {
            int sysIndex = Array.FindIndex(playerLoop.subSystemList, (s) => s.type.Name == categoryName);
            PlayerLoopSystem category = playerLoop.subSystemList[sysIndex];
            var systemList = new List<PlayerLoopSystem>(category.subSystemList);

            if (firstLast < 0)
            {
                systemList.Insert(0, method);
            }
            else if (firstLast > 0)
            {
                systemList.Add(method);
            }
            else
            {
                int index = systemList.FindIndex(h => h.type.Name.Contains(systemName));
                if (before)
                    systemList.Insert(index, method);
                else
                    systemList.Insert(index + 1, method);
            }

            category.subSystemList = systemList.ToArray();
            playerLoop.subSystemList[sysIndex] = category;
        }

        static bool CheckRegist(ref PlayerLoopSystem playerLoop)
        {
            var t = typeof(MagicaManager);
            foreach (var subloop in playerLoop.subSystemList)
            {
                if (subloop.subSystemList != null && subloop.subSystemList.Any(x => x.type == t))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
