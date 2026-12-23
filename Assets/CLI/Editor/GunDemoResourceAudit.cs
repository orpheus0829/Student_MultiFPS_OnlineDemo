using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class GunDemoResourceAudit
{
    public static void InspectSerializedReferences(string path,
        Dictionary<string, string> guidPaths, List<string> missing, List<string> candidates)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        switch (extension)
        {
            case ".meta": case ".unity": case ".prefab": case ".asset": case ".mat":
            case ".controller": case ".overridecontroller": case ".anim": case ".playable":
            case ".rendertexture": case ".lighting": case ".shadervariants":
                break;
            default:
                return;
        }
        if (!File.Exists(path)) return;
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in Regex.Matches(File.ReadAllText(path), @"guid:\s*([0-9a-f]{32})"))
        {
            string guid = match.Groups[1].Value;
            if (guid.StartsWith("0000000000000000", StringComparison.Ordinal) || !seen.Add(guid)) continue;
            if (!guidPaths.TryGetValue(guid, out string target))
            {
                target = AssetDatabase.GUIDToAssetPath(guid);
                guidPaths.Add(guid, target);
            }
            string problem = path + " -> " + (string.IsNullOrEmpty(target) ? guid : target);
            if (string.IsNullOrEmpty(target)) missing.Add(problem);
            else if (target.StartsWith("Assets/source_unselected/", StringComparison.Ordinal) &&
                !candidates.Contains(problem)) candidates.Add(problem);
        }
    }

    [CliGroupCommand("gundemo", "按正式资产依赖与制作工具路径查找未使用的已晋升资源", Name = "audit_promotions", Tags = new[] { "gundemo/assets" })]
    public static GunDemoPromotionAuditReport AuditPromotions()
    {
        GunDemoPromotionAuditReport report = new GunDemoPromotionAuditReport();
        HashSet<string> roots = new HashSet<string>(StringComparer.Ordinal);
        string[] allPaths = AssetDatabase.GetAllAssetPaths();
        foreach (string path in allPaths)
        {
            if (!path.StartsWith("Assets/", StringComparison.Ordinal) || AssetDatabase.IsValidFolder(path) ||
                path.StartsWith("Assets/source_unselected/", StringComparison.Ordinal) ||
                path.StartsWith("Assets/skill_folder/", StringComparison.Ordinal))
            {
                continue;
            }
            if (!path.StartsWith("Assets/Resource/", StringComparison.Ordinal))
            {
                roots.Add(path);
            }
            if (path.EndsWith(".cs", StringComparison.Ordinal))
            {
                string source = File.ReadAllText(path);
                foreach (Match match in Regex.Matches(source, "\"(Assets/Resource/[^\"\\r\\n]+)\""))
                {
                    string resourcePath = match.Groups[1].Value.TrimEnd('/');
                    if (AssetDatabase.IsValidFolder(resourcePath))
                    {
                        foreach (string candidate in allPaths)
                        {
                            if (candidate.StartsWith(resourcePath + "/", StringComparison.Ordinal) &&
                                !AssetDatabase.IsValidFolder(candidate))
                            {
                                roots.Add(candidate);
                            }
                        }
                    }
                    else if (File.Exists(resourcePath))
                    {
                        roots.Add(resourcePath);
                    }
                }
            }
        }
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
        if (settings)
        {
            foreach (AddressableAssetGroup group in settings.groups)
            {
                if (!group)
                {
                    continue;
                }
                foreach (AddressableAssetEntry entry in group.entries)
                {
                    roots.Add(entry.AssetPath);
                }
            }
        }
        string[] rootPaths = new string[roots.Count];
        roots.CopyTo(rootPaths);
        HashSet<string> used = new HashSet<string>(AssetDatabase.GetDependencies(rootPaths, true), StringComparer.Ordinal);
        foreach (string path in allPaths)
        {
            if (!path.StartsWith("Assets/Resource/", StringComparison.Ordinal) || AssetDatabase.IsValidFolder(path) ||
                path.StartsWith("Assets/Resource/Plugins/", StringComparison.Ordinal))
            {
                continue;
            }
            report.ResourceCount++;
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (!used.Contains(path) && extension != ".txt" && extension != ".md" && extension != ".pdf")
            {
                report.UnusedResources.Add(path);
            }
        }
        report.UnusedResources.Sort(StringComparer.Ordinal);
        return report;
    }

    [CliGroupCommand("gundemo", "核对全部正式 SO、Prefab 和场景中的资源 ID、类型与登记", Name = "audit_resources", Tags = new[] { "gundemo/assets" })]
    public static GunDemoResourceAuditReport Audit()
    {
        GunDemoResourceAuditReport report = new GunDemoResourceAuditReport();
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
        Dictionary<string, AddressableAssetEntry> entries = ReadEntries(settings, report);
        InspectAccessories(entries, report);
        report.Problems.AddRange(GunDemoAccessoryCliCommands.InspectAccessories().Problems);
        foreach (string path in GunDemoAddressableConfigurator.ProjectAssetPaths())
        {
            string guid = AssetDatabase.AssetPathToGUID(path);
            if (!settings || settings.FindAssetEntry(guid) == null)
            {
                report.Problems.Add("正式资源尚未登记：" + path);
            }
            if (!path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
            {
                InspectAsset(path, entries, report);
                continue;
            }

            Scene scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                report.SceneCount++;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    InspectHierarchy(root, path, entries, report);
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        report.Problems.Sort(StringComparer.Ordinal);
        report.Passed = report.Problems.Count == 0;
        return report;
    }

    private static void InspectAccessories(
        Dictionary<string, AddressableAssetEntry> entries, GunDemoResourceAuditReport report)
    {
        const string folder = "Assets/Prefabs/Characters/Accessories";
        if (!AssetDatabase.IsValidFolder(folder))
        {
            return;
        }
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            AddressableAssetEntry registered = null;
            foreach (AddressableAssetEntry entry in entries.Values)
            {
                if (entry.guid == guid)
                {
                    registered = entry;
                    break;
                }
            }
            if (registered == null)
            {
                report.Problems.Add("武器挂件未登记：" + path);
                continue;
            }
            if (!registered.address.StartsWith("character.accessory.", StringComparison.Ordinal) ||
                registered.parentGroup.Name != "Characters" ||
                !registered.labels.Contains("type.accessory"))
            {
                report.Problems.Add("武器挂件登记分类不正确：" + path);
            }
        }
    }

    private static Dictionary<string, AddressableAssetEntry> ReadEntries(
        AddressableAssetSettings settings, GunDemoResourceAuditReport report)
    {
        Dictionary<string, AddressableAssetEntry> entries =
            new Dictionary<string, AddressableAssetEntry>(StringComparer.Ordinal);
        HashSet<string> guids = new HashSet<string>(StringComparer.Ordinal);
        if (!settings)
        {
            report.Problems.Add("项目缺少 Addressables Settings");
            return entries;
        }
        foreach (AddressableAssetGroup group in settings.groups)
        {
            if (!group)
            {
                continue;
            }
            foreach (AddressableAssetEntry entry in group.entries)
            {
                report.EntryCount++;
                if (string.IsNullOrWhiteSpace(entry.address))
                {
                    report.Problems.Add(group.Name + " 包含空 Address：" + entry.guid);
                    continue;
                }
                if (!entries.TryAdd(entry.address, entry))
                {
                    report.Problems.Add("重复 Address：" + entry.address);
                }
                if (!guids.Add(entry.guid))
                {
                    report.Problems.Add("重复 GUID：" + entry.guid);
                }
                string path = AssetDatabase.GUIDToAssetPath(entry.guid);
                if (string.IsNullOrEmpty(path))
                {
                    report.Problems.Add("登记资源已不存在：" + entry.address);
                }
                else if (path.StartsWith("Assets/source_unselected/", StringComparison.Ordinal))
                {
                    report.Problems.Add("登记资源尚未晋升：" + entry.address + " -> " + path);
                }
            }
        }
        return entries;
    }

    private static void InspectAsset(string path, Dictionary<string, AddressableAssetEntry> entries,
        GunDemoResourceAuditReport report)
    {
        if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab)
            {
                report.Problems.Add("预制体无法加载：" + path);
                return;
            }
            report.PrefabCount++;
            InspectHierarchy(prefab, path, entries, report);
        }
        else if (path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) &&
            AssetDatabase.LoadMainAssetAtPath(path) is ScriptableObject data)
        {
            report.DataCount++;
            InspectObject(data, path, entries, report);
        }
    }

    private static void InspectHierarchy(GameObject root, string path,
        Dictionary<string, AddressableAssetEntry> entries, GunDemoResourceAuditReport report)
    {
        foreach (MonoBehaviour component in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (component)
            {
                InspectObject(component, path + " / " + GunDemoCliUtility.GetPath(component.gameObject), entries, report);
            }
            else
            {
                report.Problems.Add("层级中存在丢失脚本：" + path);
            }
        }
    }

    private static void InspectObject(UnityEngine.Object target, string path,
        Dictionary<string, AddressableAssetEntry> entries, GunDemoResourceAuditReport report)
    {
        report.ObjectCount++;
        using (SerializedObject owner = new SerializedObject(target))
        {
            SerializedProperty property = owner.GetIterator();
            while (property.Next(true))
            {
                if (property.propertyType != SerializedPropertyType.String ||
                    string.IsNullOrWhiteSpace(property.stringValue))
                {
                    continue;
                }
                FieldInfo field = ResolveField(target.GetType(), property.propertyPath);
                if (field == null)
                {
                    continue;
                }
                ResourceIdAttribute attribute = field.GetCustomAttribute<ResourceIdAttribute>();
                bool isResourceId = attribute != null ||
                    field.Name.EndsWith("ResourceId", StringComparison.Ordinal) ||
                    field.Name.EndsWith("ResourceIds", StringComparison.Ordinal);
                if (!isResourceId)
                {
                    continue;
                }
                report.ResourceIdCount++;
                string context = path + " [" + target.GetType().Name + "]." + property.propertyPath;
                if (!entries.TryGetValue(property.stringValue, out AddressableAssetEntry entry))
                {
                    report.Problems.Add(context + " 未登记：" + property.stringValue);
                    continue;
                }
                if (attribute == null || attribute.ResourceType == null ||
                    attribute.ResourceType == typeof(UnityEngine.Object))
                {
                    continue;
                }
                UnityEngine.Object resource = AssetDatabase.LoadAssetAtPath(entry.AssetPath, attribute.ResourceType);
                if (!resource)
                {
                    report.Problems.Add(context + " 类型不匹配：" + property.stringValue +
                        " 应为 " + attribute.ResourceType.Name);
                }
            }
        }
    }

    private static FieldInfo ResolveField(Type type, string propertyPath)
    {
        string[] parts = propertyPath.Split('.');
        FieldInfo field = null;
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] == "Array" && i + 1 < parts.Length &&
                parts[i + 1].StartsWith("data[", StringComparison.Ordinal))
            {
                type = type.IsArray ? type.GetElementType() :
                    type.IsGenericType ? type.GetGenericArguments()[0] : null;
                i++;
                continue;
            }
            field = FindField(type, parts[i]);
            if (field == null)
            {
                return null;
            }
            type = field.FieldType;
        }
        return field;
    }

    private static FieldInfo FindField(Type type, string name)
    {
        while (type != null)
        {
            FieldInfo field = type.GetField(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field != null)
            {
                return field;
            }
            type = type.BaseType;
        }
        return null;
    }
}

[Serializable]
public sealed class GunDemoResourceAuditReport
{
    public bool Passed { get; set; }
    public int EntryCount { get; set; }
    public int DataCount { get; set; }
    public int PrefabCount { get; set; }
    public int SceneCount { get; set; }
    public int ObjectCount { get; set; }
    public int ResourceIdCount { get; set; }
    public List<string> Problems { get; set; } = new List<string>();
}

[Serializable]
public sealed class GunDemoPromotionAuditReport
{
    public int ResourceCount { get; set; }
    public List<string> UnusedResources { get; set; } = new List<string>();
}
