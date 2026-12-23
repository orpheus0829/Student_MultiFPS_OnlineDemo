using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;


#pragma warning disable IDE0005
using Serilog = Meryel.Serilog;
#pragma warning restore IDE0005


#nullable enable


namespace Meryel.UnityCodeAssist.Editor
{

    public static class Monitor
    {
        private readonly static string tagManagerFilePath;
        private static System.DateTime previousTagManagerLastWrite;

        private static bool isAppFocused;
        private static bool isAppFocusedOnTagManager;
        private static bool isAppFocusedOnNavMeshAreas;

        private static int dirtyCounter;
        private static readonly Dictionary<GameObject, int> dirtyDict;

        static Monitor()
        {
            tagManagerFilePath = CommonTools.GetTagManagerFilePath();
            try
            {
                previousTagManagerLastWrite = System.IO.File.GetLastWriteTime(tagManagerFilePath);
            }
            catch (System.Exception ex)
            {
                Serilog.Log.Debug(ex, "Exception at {Location}", nameof(System.IO.File.GetLastWriteTime));
            }

            dirtyDict = new Dictionary<GameObject, int>();
            dirtyCounter = 0;

            EditorApplication.hierarchyChanged += OnHierarchyChanged;
            EditorApplication.update += OnUpdate;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            Undo.postprocessModifications += MyPostprocessModificationsCallback;
            Selection.selectionChanged += OnSelectionChanged;
            EditorSceneManager.activeSceneChangedInEditMode += EditorSceneManager_activeSceneChangedInEditMode;
            EditorBuildSettings.sceneListChanged += EditorBuildSettings_sceneListChanged;

            Application.logMessageReceived += Application_logMessageReceived;
        }

        private static void EditorBuildSettings_sceneListChanged()
        {
            OnSceneListChanged();
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange playModeStateChange)
        {
            if (playModeStateChange != PlayModeStateChange.EnteredEditMode)
                return;

            var delayedRequestUpdate = MQTTnetInitializer.Publisher?.DelayedRequestUpdate;
            if (delayedRequestUpdate == null)
                return;

            var processor = MQTTnetInitializer.Publisher as Synchronizer.Model.IProcessor;
            processor?.Process(delayedRequestUpdate);
        }

        public static void Bump() { }

        private static void EditorSceneManager_activeSceneChangedInEditMode(Scene arg0, Scene arg1)
        {
            OnHierarchyChanged();
        }

        private static void EditorSceneManager_sceneOpened(Scene scene, OpenSceneMode mode)
        {
            Serilog.Log.Debug("Monitor {Event} scene:{Scene} mode:{Mode}", nameof(EditorSceneManager_sceneOpened), scene.name, mode);
            OnHierarchyChanged();
        }

        private static double lastCheckTime;
        private static void TickTagManagerMonitor()
        {
            var now = EditorApplication.timeSinceStartup;
            if (now - lastCheckTime < Monitors.FileMonitor.CheckInterval)
                return;

            lastCheckTime = now;

            var currentTagManagerLastWrite = previousTagManagerLastWrite;
            try
            {
                currentTagManagerLastWrite = System.IO.File.GetLastWriteTime(tagManagerFilePath);
            }
            catch (System.Exception ex)
            {
                Serilog.Log.Debug(ex, "Exception at {Location}", nameof(System.IO.File.GetLastWriteTime));
                return;
            }

            if (currentTagManagerLastWrite != previousTagManagerLastWrite)
            {
                previousTagManagerLastWrite = currentTagManagerLastWrite;
                OnTagsOrLayersModified();
            }
        }

        static void OnUpdate()
        {
            TickTagManagerMonitor();


            string? currentEditorFocus = null;
            if (Selection.activeObject)
                currentEditorFocus = Selection.activeObject.GetType().FullName;
            if (currentEditorFocus == "UnityEditor.TagManager")
            {
                isAppFocusedOnTagManager = true;
            }


            string? currentEditorWindow = null;
            if (EditorWindow.focusedWindow)
                currentEditorWindow = EditorWindow.focusedWindow.GetType().FullName;
            if (currentEditorWindow == "UnityEditor.NavMeshEditorWindow" ||
                currentEditorWindow == "Unity.AI.Navigation.Editor.NavigationWindow")
            {
                isAppFocusedOnNavMeshAreas = true;
            }


            if (isAppFocused != UnityEditorInternal.InternalEditorUtility.isApplicationActive)
            {
                isAppFocused = UnityEditorInternal.InternalEditorUtility.isApplicationActive;
                OnOnUnityEditorFocusChanged(isAppFocused);
            }
        }

        static void OnTagsOrLayersModified()
        {
            Serilog.Log.Debug("Monitor {Event}", nameof(OnTagsOrLayersModified));

            Assister.SendTagsAndLayers();
        }

        static void OnHierarchyChanged()
        {
            Serilog.Log.Debug("Monitor {Event}", nameof(OnHierarchyChanged));

            MQTTnetInitializer.Publisher?.SendHandshake();

            if (ScriptFinder.GetActiveGameObject(out var activeGO))
                MQTTnetInitializer.Publisher?.SendGameObject(activeGO);
        }

        static void OnSceneListChanged()
        {

            var scenes = EditorBuildSettings.scenes;
            var count = scenes.Length;

            string[] buildIndicies = new string[count];
            string[] names = new string[count];
            string[] paths = new string[count];
            string[] namesAndPaths = new string[count * 2];
            string[] pathsAndNames = new string[count * 2];

            for (int i = 0; i < count; i++)
            {
                var scene = scenes[i];
                var path = scene.path;
                var name = System.IO.Path.GetFileNameWithoutExtension(path);

                buildIndicies[i] = i.ToString();
                names[i] = name;
                paths[i] = path;
                namesAndPaths[i] = name;
                namesAndPaths[i + count] = path;
                pathsAndNames[i] = path;
                pathsAndNames[i + count] = name;
            }

            MQTTnetInitializer.Publisher?.SendSceneList(names, paths, buildIndicies, namesAndPaths, pathsAndNames);
        }

        static UndoPropertyModification[] MyPostprocessModificationsCallback(UndoPropertyModification[] modifications)
        {
            Serilog.Log.Debug("Monitor {Event}", nameof(MyPostprocessModificationsCallback));

            foreach (var modification in modifications)
            {
                var target = modification.currentValue?.target;
                SetDirty(target);
            }

            return modifications;
        }


        static void OnOnUnityEditorFocusChanged(bool isFocused)
        {
            if (!isFocused)
            {
                if (isAppFocusedOnTagManager)
                {
                    isAppFocusedOnTagManager = false;
                    OnTagsOrLayersModified();
                }

                if (isAppFocusedOnNavMeshAreas)
                {
                    isAppFocusedOnNavMeshAreas = false;
                    Monitors.NavMeshAreasMonitor.Instance.Bump();
                }

                OnSelectionChanged();
                FlushAllDirty();
            }
        }

        static void OnSelectionChanged()
        {
            
            foreach(var so in Selection.objects)
            {
                SetDirty(so);
            }
        }

        public static void SetDirty(Object? obj)
        {
            if (obj == null)
                return;
            else if (obj is GameObject go && go)
                SetDirty(go);
            else if (obj is Component component && component)
            {
                var componentGo = component.gameObject;
                if (componentGo)
                    SetDirty(componentGo);
            }
        }

        public static void SetDirty(GameObject go)
        {
            dirtyCounter++;
            dirtyDict[go] = dirtyCounter;
        }

        static void FlushAllDirty()
        {

            var sortedDict = from entry in dirtyDict orderby entry.Value descending select entry;

            foreach (var entry in sortedDict)
            {
                var go = entry.Key;
                MQTTnetInitializer.Publisher?.SendGameObject(go);
            }

            dirtyDict.Clear();
            dirtyCounter = 0;
        }


        private static void Application_logMessageReceived(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error && type != LogType.Warning)
                return;

            if (!stackTrace.Contains("Meryel.UnityCodeAssist.Editor"))
                return;

            var typeStr = type.ToString();

            MQTTnetInitializer.Publisher?.SendErrorReport(condition, stackTrace, typeStr);
        }


        public static void LazyLoad(string category)
        {
            if (category == "PlayerPrefs")
            {
                Preferences.PreferenceMonitor.InstanceOfPlayerPrefs.Bump();
            }
            else if (category == "EditorPrefs")
            {
                Preferences.PreferenceMonitor.InstanceOfEditorPrefs.Bump();
            }
            else if (category == "InputManager")
            {
                Input.InputManagerMonitor.Instance.Bump();
            }
            else if (category == "AnimationHuman")
            {
                MQTTnetInitializer.Publisher?.SendComponentHumanTrait(HumanTrait.BoneName, HumanTrait.MuscleName);
            }
            else if (category == "Scene")
            {
                OnSceneListChanged();
            }
            else if (category == "ShaderGlobalKeywords")
            {
                MQTTnetInitializer.Publisher?.SendShaderGlobalKeywords();
            }
            else if (category == "NavMeshAreas")
            {
                Monitors.NavMeshAreasMonitor.Instance.Bump();
            }
            else
            {
                Serilog.Log.Error("Invalid LazyLoad category {Category}", category);
            }
        }
    }

}