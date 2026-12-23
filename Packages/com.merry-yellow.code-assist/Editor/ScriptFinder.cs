using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using UnityEngine;
using UnityEditor;


#pragma warning disable IDE0005
using Serilog = Meryel.Serilog;
#pragma warning restore IDE0005


#nullable enable


namespace Meryel.UnityCodeAssist.Editor
{

    public class ScriptFinder
    {

        internal static Type? GetType123(string typeName)
        {




            Type type = Type.GetType(typeName);

            if (type != null)
            {
                return type;
            }

#if UNITY_6000_4_OR_NEWER
            var currentAssemblies = UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies();
#else
            var currentAssemblies = AppDomain.CurrentDomain.GetAssemblies();
#endif

            foreach (Assembly assembly in currentAssemblies)
            {
                type = assembly.GetType(typeName);
                if (type != null)
                {
                    return type;
                }
            }

            var currentAssembly = Assembly.GetExecutingAssembly();
            var referencedAssemblies = currentAssembly.GetReferencedAssemblies();
            foreach (var assemblyName in referencedAssemblies)
            {
                var assembly = Assembly.Load(assemblyName);
                if (assembly != null)
                {
                    type = assembly.GetType(typeName);
                    if (type != null)
                    {
                        return type;
                    }
                }
            }

            return null;
        }

        public static bool FindInstanceOfType(string typeName, string docPath, out GameObject? gameObjectInstanceOfType, out ScriptableObject? scriptableObjectInstanceOfType)
        {
            gameObjectInstanceOfType = null;
            scriptableObjectInstanceOfType = null;

            var type = GetType123(typeName);

            if (type == null)
            {
                Serilog.Log.Debug("{Type} type couldn't be found", typeName);
                return false;
            }


            var obj = GetObjectOfType(type, out var requestVerboseType);
            if (requestVerboseType)
                MQTTnetInitializer.Publisher?.SendRequestVerboseType(typeName, docPath);

            if (obj != null && obj is GameObject go)
            {
                gameObjectInstanceOfType = go;
                return true;
            }
            else if (obj != null && obj is ScriptableObject so)
            {
                scriptableObjectInstanceOfType = so;
                return true;
            }

            Serilog.Log.Debug("Instance of {Type} type couldn't be found", typeName);
            return false;
        }

        static UnityEngine.Object? GetObjectOfType(Type type, out bool requestVerboseType)
        {
            requestVerboseType = false;
            var isMonoBehaviour = type.IsSubclassOf(typeof(MonoBehaviour));
            var isScriptableObject = type.IsSubclassOf(typeof(ScriptableObject));

            if (!isMonoBehaviour && !isScriptableObject)
            {
                Serilog.Log.Debug("{Type} is not a valid Unity object", type.ToString());
                return null;
            }

            UnityEngine.Object? obj;

            obj = getObjectToSend(Selection.activeGameObject, type);
            if (obj != null)
                return obj;


            obj = getObjectToSend(Selection.activeTransform, type);
            if (obj != null)
                return obj;


            obj = getObjectToSend(Selection.activeObject, type);
            if (obj != null)
                return obj;
            

            var filteredArray = Selection.GetFiltered(type, SelectionMode.Unfiltered);
            if (filteredArray != null)
            {
                foreach (var filtered in filteredArray)
                {
                    obj = getObjectToSend(filtered, type);
                    if (obj != null)
                        return obj;
                }
            }




            try
            {
#if UNITY_2022_3 || UNITY_2023_1_OR_NEWER
                obj = UnityEngine.Object.FindAnyObjectByType(type);
#else
                obj = UnityEngine.Object.FindObjectOfType(type);
#endif
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "FindObjectOfType/FindAnyObjectByType failed for {Type}, mb:{isMB}, so:{isSO}", type.ToString(), isMonoBehaviour, isScriptableObject);
            }

            obj = getObjectToSend(obj, type);
            if (obj != null)
                return obj;

            UnityEngine.Object[]? arr = null;
            try
            {
                arr = Resources.FindObjectsOfTypeAll(type);
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "FindObjectsOfTypeAll failed for {Type}, mb:{isMB}, so:{isSO}", type.ToString(), isMonoBehaviour, isScriptableObject);
            }

            if (arr != null)
            {
                foreach (var item in arr)
                {
                    obj = getObjectToSend(item, type);
                    if (obj != null)
                        return obj;
                }
            }


            return obj;


            static UnityEngine.Object? getObjectToSend(UnityEngine.Object? obj, Type type)
            {
                if (obj == null || !obj)
                    return null;

                if (obj is GameObject go)
                {
                    if (!go)
                        return null;
                    if (isTypeComponent(type) && go.GetComponent(type) != null)
                        return go;
                }
                else if (obj is Transform transform)
                {
                    go = transform.gameObject;
                    if (!go)
                        return null;
                    if (isTypeComponent(type) && go.GetComponent(type) != null)
                        return go;
                }
                else if (obj is Component comp)
                {
                    go = comp.gameObject;
                    if (!go)
                        return null;
                    else
                        return go;
                }
                else if (obj is ScriptableObject so)
                {
                    if (!so)
                        return null;
                    else
                        return so;
                }

                return null;
            }

            static bool isTypeComponent(Type type)
            {
                var componentType = typeof(Component);
                if (type == componentType || type.IsSubclassOf(componentType))
                    return true;

                

                return false;
            }
        }

        public static void DENEMEEEE()
        {

            foreach (var sceneGUID in AssetDatabase.FindAssets("t:Scene", new string[] { "Assets" }))
            {
                var scenePath = AssetDatabase.GUIDToAssetPath(sceneGUID);
                Debug.Log("scenePath: " + scenePath);

            }

            var assets = AssetDatabase.FindAssets("Deneme_OtherScene");
            Debug.Log("Assets: " + assets.Length);

            foreach (var assetGuid in assets)
            {
                var assetPath = AssetDatabase.GUIDToAssetPath(assetGuid);
                Debug.Log("Asset: " + assetGuid + " " + assetPath);
            }
        }

        public static bool GetActiveGameObject(out GameObject activeGameObject)
        {
            activeGameObject = Selection.activeGameObject;
            return activeGameObject ? true : false;
        }

    }


}