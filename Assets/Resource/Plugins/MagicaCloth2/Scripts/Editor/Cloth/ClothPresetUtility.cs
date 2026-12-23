// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MagicaCloth2
{
    public static class ClothPresetUtility
    {
        const string prefix = "MC2_Preset";
        const string configName = "MC2 preset folder";

        public static void DrawPresetButton(MagicaCloth cloth, ClothSerializeData sdata)
        {
            bool save = false;
            bool load = false;
            using (var horizontalScope = new GUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Parameters", EditorStyles.boldLabel);

                GUI.backgroundColor = Color.green;
                if (EditorGUILayout.DropdownButton(new GUIContent("Preset"), FocusType.Keyboard, GUILayout.Width(70), GUILayout.Height(16)))
                {
                    CreatePresetPopupMenu(cloth, sdata);
                    GUI.backgroundColor = Color.white;
                }
                GUI.backgroundColor = Color.white;

                if (GUILayout.Button("Save", GUILayout.Width(40), GUILayout.Height(16)))
                {
                    save = true;
                }
                if (GUILayout.Button("Load", GUILayout.Width(40), GUILayout.Height(16)))
                {
                    load = true;
                }
            }
            if (save)
                SavePreset(sdata);
            if (load)
                LoadPreset(cloth, sdata);
        }

        static string GetComponentTypeName(ClothSerializeData sdata)
        {

            return prefix;
        }


        class PresetInfo
        {
            public string presetPath;
            public string presetName;
            public TextAsset text;
        }

        private static void CreatePresetPopupMenu(MagicaCloth cloth, ClothSerializeData sdata)
        {
            var guidArray = AssetDatabase.FindAssets($"{prefix} t:{nameof(TextAsset)}");
            if (guidArray == null)
                return;

            Dictionary<string, List<PresetInfo>> dict = new Dictionary<string, List<PresetInfo>>();
            foreach (var guid in guidArray)
            {
                var filePath = AssetDatabase.GUIDToAssetPath(guid);

                if (filePath.EndsWith(".json") == false)
                    continue;

                var text = AssetDatabase.LoadAssetAtPath<TextAsset>(filePath);
                if (text)
                {
                    var info = new PresetInfo();
                    info.presetPath = filePath;
                    var fname = Path.GetFileNameWithoutExtension(filePath);
                    fname = fname.Replace(prefix, "");
                    if (fname.StartsWith("_"))
                        fname = fname.Remove(0, 1);
                    info.presetName = fname;
                    info.text = text;

                    var dirName = Path.GetDirectoryName(filePath);
                    if (dict.ContainsKey(dirName) == false)
                    {
                        dict.Add(dirName, new List<PresetInfo>());
                    }
                    dict[dirName].Add(info);
                }
            }

            var menu = new GenericMenu();
            int line = 0;
            foreach (var kv in dict)
            {
                if (line > 0)
                {
                    menu.AddSeparator("");
                }
                foreach (var info in kv.Value)
                {
                    var textAsset = info.text;
                    var presetName = info.presetName;
                    var presetPath = info.presetPath;
                    menu.AddItem(new GUIContent(presetName), false, () =>
                    {
                        Develop.Log("Load preset file:" + presetPath);
                        if (sdata.ImportJson(textAsset.text))
                            Develop.Log("Completed.");
                        else
                            Develop.LogError("Preset load error!");

                        LoadPresetFinish(cloth);
                    });
                }
                line++;
            }
            menu.ShowAsContext();
        }

        private static void SavePreset(ClothSerializeData sdata)
        {
            string folder = EditorUserSettings.GetConfigValue(configName);

            string presetTypeName = GetComponentTypeName(sdata);

            string path = EditorUtility.SaveFilePanelInProject(
                "Save Preset",
                $"{presetTypeName}_(name)",
                "json",
                "Enter a name for the preset json.",
                folder
                );
            if (string.IsNullOrEmpty(path))
                return;

            folder = Path.GetDirectoryName(path);
            EditorUserSettings.SetConfigValue(configName, folder);

            Develop.Log("Save preset file:" + path);

            string json = sdata.ExportJson();

            File.WriteAllText(path, json);

            AssetDatabase.Refresh();

            Develop.Log("Completed.");
        }

        private static void LoadPreset(MagicaCloth cloth, ClothSerializeData sdata)
        {
            string folder = EditorUserSettings.GetConfigValue(configName);

            string path = EditorUtility.OpenFilePanel("Load Preset", folder, "json");
            if (string.IsNullOrEmpty(path))
                return;

            folder = Path.GetDirectoryName(path);
            EditorUserSettings.SetConfigValue(configName, folder);

            Develop.Log("Load preset file:" + path);
            string json = File.ReadAllText(path);

            if (sdata.ImportJson(json))
                Develop.Log("Completed.");
            else
                Develop.LogError("Preset load error!");

            LoadPresetFinish(cloth);
        }

        private static void LoadPresetFinish(MagicaCloth cloth)
        {
            if (EditorApplication.isPlaying)
            {
                cloth.SetParameterChange();
            }
            else
            {
                EditorUtility.SetDirty(cloth);
            }
        }
    }
}
