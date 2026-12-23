using System;
using System.Collections.Generic;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;
using Newtonsoft.Json.Linq;

public static class GunDemoAccessoryCliCommands
{
    private const string DataFolder = "Assets/SO/Accessories";
    private const string SocketPrefabPath = "Assets/Prefabs/Characters/Accessories/AccessoryCordSocket.prefab";
    private const string SocketPrefabResourceId = "character.accessory.socket.prefab";

    [CliGroupCommand("gundemo", "查看账户手套与已装备挂件绑定", Name = "inspect_accessory_account",
        Tags = new[] { "gundemo/accessories" })]
    public static object InspectAccessoryAccount(string accountId = "")
    {
        AccountDataService account = string.IsNullOrWhiteSpace(accountId)
            ? AccountDataService.Current : AccountDataService.ForAccount(accountId);
        return new
        {
            account.AccountId,
            account.CanSave,
            account.GloveSkinResourceId,
            Revision = account.AccessoryRevision,
            Equipment = JObject.Parse(JsonUtility.ToJson(account.Accessories))
        };
    }

    [CliGroupCommand("gundemo", "检查饰品平板、挂件挂点与手套资源登记", Name = "inspect_accessories",
        Tags = new[] { "gundemo/accessories" })]
    public static GunDemoAccessoryCliReport InspectAccessories()
    {
        GunDemoAccessoryCliReport report = new GunDemoAccessoryCliReport();
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
        if (!settings)
        {
            report.Problems.Add("项目缺少 Addressables Settings");
        }

        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> prefabIds = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> socketIds = new HashSet<string>(StringComparer.Ordinal) { SocketPrefabResourceId };
        string[] definitionGuids = AssetDatabase.FindAssets("t:AccessoryDefinitionSO", new[] { "Assets/SO" });
        Array.Sort(definitionGuids, StringComparer.Ordinal);
        foreach (string guid in definitionGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            AccessoryDefinitionSO definition = AssetDatabase.LoadAssetAtPath<AccessoryDefinitionSO>(path);
            if (!definition)
            {
                report.Problems.Add("挂件数据无法加载：" + path);
                continue;
            }

            InspectDefinition(definition, path, settings, ids, report);
            prefabIds.Add(definition.PrefabResourceId ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(definition.SocketPrefabResourceId))
            {
                socketIds.Add(definition.SocketPrefabResourceId);
            }
        }
        if (definitionGuids.Length == 0)
        {
            report.Problems.Add("缺少挂件数据盒");
        }
        prefabIds.UnionWith(socketIds);
        InspectPrefabDefinitions(prefabIds, settings, report.Problems);
        InspectWeaponDisplays(report.Problems);
        InspectCharmTablet(settings, ids, report.Problems);
        InspectRegistration("Assets/Resource/Characters/Accessories/Materials/AccessoryCord.mat",
            "character.accessory.cord.material", "type.material", settings, report.Problems);
        InspectRegistration(SocketPrefabPath, SocketPrefabResourceId, "type.prefab", settings, report.Problems);
        foreach (string socketId in socketIds)
        {
            InspectSocketPrefab(socketId, settings, report.Problems);
        }

        string[] settingsGuids = AssetDatabase.FindAssets("t:AccessoryMountSettingsSO", new[] { "Assets/SO" });
        Array.Sort(settingsGuids, StringComparer.Ordinal);
        foreach (string guid in settingsGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            AccessoryMountSettingsSO mounts = AssetDatabase.LoadAssetAtPath<AccessoryMountSettingsSO>(path);
            if (!mounts)
            {
                report.Problems.Add("共用挂点数据无法加载：" + path);
                continue;
            }

            InspectMountSettings(mounts, path, settings, report);
        }
        if (settingsGuids.Length != 1)
        {
            report.Problems.Add("应当只有一份共用挂点配置，当前数量：" + settingsGuids.Length);
        }

        report.Problems.Sort(StringComparer.Ordinal);
        report.Passed = report.Problems.Count == 0;
        return report;
    }

    private static void InspectPrefabDefinitions(HashSet<string> prefabIds,
        AddressableAssetSettings settings, List<string> problems)
    {
        const string prefabFolder = "Assets/Prefabs/Characters/Accessories";
        if (!AssetDatabase.IsValidFolder(prefabFolder))
        {
            return;
        }
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { prefabFolder }))
        {
            AddressableAssetEntry entry = settings ? settings.FindAssetEntry(guid) : null;
            if (entry == null || !prefabIds.Contains(entry.address))
            {
                problems.Add("挂件模型没有对应的数据盒：" + AssetDatabase.GUIDToAssetPath(guid));
            }
        }
    }

    private static void InspectWeaponDisplays(List<string> problems)
    {
        string[] paths = { "Assets/Prefabs/Characters/Player.prefab" };
        foreach (string path in paths)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            WeaponAccessoryCtrl display = prefab ? prefab.GetComponent<WeaponAccessoryCtrl>() : null;
            if (!display)
            {
                problems.Add("玩家 Prefab 缺少武器挂件显示入口：" + path);
                continue;
            }
            if (!prefab.GetComponent<PlayerWeaponViewCtrl>())
            {
                problems.Add("玩家 Prefab 缺少武器控制器：" + path);
            }
        }
    }

    private static void InspectCharmTablet(AddressableAssetSettings settings, HashSet<string> accessoryIds,
        List<string> problems)
    {
        const string tabletPath = "Assets/Prefabs/UI/Accessories/WeaponCharmTablet.prefab";
        const string iconPath = "Assets/Resource/UI/LobbyButtons/Lobby_Charm.png";
        InspectRegistration(tabletPath, WeaponCharmTabletUI.ResourceId, "type.prefab",
            settings, problems, "Local_Common", "type.ui");
        InspectRegistration(iconPath, "ui.lobby.shortcut.charm", "type.sprite",
            settings, problems, "Local_Common", "type.ui");
        Sprite icon = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
        if (!icon)
        {
            problems.Add("挂饰大厅按钮图标未正确导入为 Sprite：" + iconPath);
        }

        GameObject tablet = AssetDatabase.LoadAssetAtPath<GameObject>(tabletPath);
        WeaponCharmTabletUI view = tablet ? tablet.GetComponent<WeaponCharmTabletUI>() : null;
        if (!view)
        {
            problems.Add("挂饰平板缺少 WeaponCharmTabletUI 入口：" + tabletPath);
        }
        else
        {
            InspectRequiredReferences(view, new[] { "_presentation", "_closeButton", "_cardTemplate",
                "_listContent", "_preview", "_previewPanel", "_weaponName", "_status", "_saveButton",
                "_cancelLabel", "_mountTemplate", "_mountOverlay", "_accessoryCardTemplate",
                "_accessoryListContent", "_accessoryListRoot", "_mountName", "_equippedCallout",
                "_equippedRule", "_equippedName", "_equippedDescription", "_title", "_modeSwitchButton",
                "_modeSwitchBackground", "_modeSwitchText", "_glovePreview", "_actionBar", "_reloadButton",
                "_emptyReloadButton", "_fireButton" }, problems);
            using (SerializedObject owner = new SerializedObject(view))
            {
                string catalogId = owner.FindProperty("_catalogResourceId").stringValue;
                InspectResourceId(catalogId, typeof(WeaponCatalogSO), "挂饰平板枪械目录", settings, problems);
                SerializedProperty choices = owner.FindProperty("_accessoryResourceIds");
                HashSet<string> choiceIds = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < choices.arraySize; i++)
                {
                    string id = choices.GetArrayElementAtIndex(i).stringValue;
                    InspectResourceId(id, typeof(AccessoryDefinitionSO), "挂饰平板挂件选项", settings, problems);
                    if (!choiceIds.Add(id))
                    {
                        problems.Add("挂饰平板存在重复挂件选项：" + id);
                    }
                }
                if (choiceIds.Count == 0)
                {
                    problems.Add("挂饰平板没有可选择的挂件。");
                }
                foreach (string accessoryId in accessoryIds)
                {
                    string resourceId = "character.accessory." + accessoryId + ".data";
                    if (!choiceIds.Contains(resourceId))
                    {
                        problems.Add("挂饰平板缺少挂件选项：" + resourceId);
                    }
                }
                WeaponCharmPreview preview = owner.FindProperty("_preview").objectReferenceValue as WeaponCharmPreview;
                if (preview)
                {
                    InspectRequiredReferences(preview, new[] { "_image", "_framingArea", "_stageRoot", "_previewCamera", "_turntable", "_mountSphereTemplate" }, problems);
                    using (SerializedObject previewData = new SerializedObject(preview))
                    {
                        GameObject stage = previewData.FindProperty("_stageRoot").objectReferenceValue as GameObject;
                        if (!stage || !stage.GetComponent<AccessoryPreviewStage>())
                        {
                            problems.Add("挂件展示台缺少多实例隔离组件。");
                        }
                    }
                }
                GlovePreview glovePreview = owner.FindProperty("_glovePreview").objectReferenceValue as GlovePreview;
                if (glovePreview)
                {
                    InspectRequiredReferences(glovePreview, new[] { "_image", "_stage", "_camera", "_rig", "_arms", "_weaponRoot", "_gloves" }, problems);
                }
                SerializedProperty gloves = owner.FindProperty("_gloveResourceIds");
                HashSet<string> gloveIds = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < gloves.arraySize; i++)
                {
                    string id = gloves.GetArrayElementAtIndex(i).stringValue;
                    InspectResourceId(id, typeof(GloveSkinDefinitionSO), "饰品平板手套选项", settings, problems);
                    if (!gloveIds.Add(id))
                    {
                        problems.Add("饰品平板存在重复手套选项：" + id);
                    }
                }
                string[] gloveGuids = AssetDatabase.FindAssets("t:GloveSkinDefinitionSO", new[] { "Assets/SO/Gloves" });
                if (gloveIds.Count != gloveGuids.Length)
                {
                    problems.Add("饰品平板手套选项未覆盖全部正式手套。");
                }
            }
        }

        const string hudPath = "Assets/Prefabs/UI/PlayerHUD/PlayerHUD.prefab";
        GameObject hud = AssetDatabase.LoadAssetAtPath<GameObject>(hudPath);
        LobbyShortcutBarUI bar = hud ? hud.GetComponentInChildren<LobbyShortcutBarUI>(true) : null;
        int entries = 0;
        if (bar)
        {
            using (SerializedObject owner = new SerializedObject(bar))
            {
                SerializedProperty buttons = owner.FindProperty("_buttons");
                for (int i = 0; i < buttons.arraySize; i++)
                {
                    LobbyShortcutButtonUI button = buttons.GetArrayElementAtIndex(i).objectReferenceValue as LobbyShortcutButtonUI;
                    if (!button || button.Action != GJInputAction.LobbyAccessories)
                    {
                        continue;
                    }
                    entries++;
                    InspectRequiredReferences(button, new[] { "_button", "_icon", "_caption" }, problems);
                    using (SerializedObject entry = new SerializedObject(button))
                    {
                        UnityEngine.UI.Image image = entry.FindProperty("_icon").objectReferenceValue as UnityEngine.UI.Image;
                        if (!image || image.sprite != icon || entry.FindProperty("_displayName").stringValue != "饰品")
                        {
                            problems.Add("大厅挂饰按钮缺少正式图标或显示名称：" + hudPath);
                        }
                    }
                }
            }
        }
        if (entries != 1)
        {
            problems.Add("大厅快捷栏必须引用一个挂饰按钮，当前数量：" + entries);
        }
    }

    private static void InspectRequiredReferences(UnityEngine.Object target, string[] fields, List<string> problems)
    {
        using (SerializedObject owner = new SerializedObject(target))
        {
            foreach (string field in fields)
            {
                SerializedProperty property = owner.FindProperty(field);
                if (property == null || !property.objectReferenceValue)
                {
                    problems.Add(target.GetType().Name + " 缺少必需引用：" + field);
                }
            }
        }
    }

    private static void InspectSocketPrefab(string resourceId, AddressableAssetSettings settings, List<string> problems)
    {
        if (!settings)
        {
            return;
        }
        foreach (AddressableAssetGroup group in settings.groups)
        {
            if (!group)
            {
                continue;
            }
            foreach (AddressableAssetEntry entry in group.entries)
            {
                if (entry.address != resourceId)
                {
                    continue;
                }
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(entry.AssetPath);
                if (!prefab)
                {
                    problems.Add("圆珠绳座 Prefab 无法加载：" + resourceId);
                    return;
                }
                if (prefab.GetComponentsInChildren<Collider>(true).Length > 0)
                {
                    problems.Add("圆珠绳座不能包含碰撞体：" + entry.AssetPath);
                }
                bool defaultSocket = entry.AssetPath == SocketPrefabPath;
                if (defaultSocket && (prefab.transform.localPosition.sqrMagnitude > 0.00000001f ||
                    Quaternion.Angle(prefab.transform.localRotation, Quaternion.identity) > 0.01f ||
                    Vector3.SqrMagnitude(prefab.transform.localScale - Vector3.one) > 0.00000001f))
                {
                    problems.Add("共用半球绳座 Prefab 必须保持底面中心原点、零旋转和单位缩放：" + entry.AssetPath);
                }
                Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0)
                {
                    problems.Add("圆珠绳座缺少可见模型：" + entry.AssetPath);
                }
                foreach (Renderer renderer in renderers)
                {
                    MeshFilter filter = renderer.GetComponent<MeshFilter>();
                    if (renderer is MeshRenderer && (!filter || !filter.sharedMesh))
                    {
                        problems.Add("圆珠绳座缺少网格：" + entry.AssetPath);
                    }
                    else if (defaultSocket && filter && filter.sharedMesh)
                    {
                        InspectHemisphereMesh(filter.sharedMesh, entry.AssetPath, problems);
                        InspectSocketDependency(filter.sharedMesh, settings, problems);
                    }
                    if (renderer.sharedMaterials.Length == 0)
                    {
                        problems.Add("圆珠绳座缺少材质：" + entry.AssetPath);
                    }
                    foreach (Material material in renderer.sharedMaterials)
                    {
                        if (!material || !material.shader)
                        {
                            problems.Add("圆珠绳座材质或 Shader 缺失：" + entry.AssetPath);
                        }
                        else if (defaultSocket)
                        {
                            InspectSocketDependency(material, settings, problems);
                        }
                    }
                }
                return;
            }
        }
    }

    private static void InspectSocketDependency(UnityEngine.Object asset, AddressableAssetSettings settings,
        List<string> problems)
    {
        string path = AssetDatabase.GetAssetPath(asset);
        if (!path.StartsWith("Assets/Resource/Characters/Accessories/", StringComparison.Ordinal))
        {
            problems.Add("半球绳座的 Mesh 与材质必须位于正式挂件资源目录：" + path);
        }
        if (settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path)) == null)
        {
            problems.Add("半球绳座内部依赖尚未登记 Addressables：" + path);
        }
    }

    private static void InspectHemisphereMesh(Mesh mesh, string path, List<string> problems)
    {
        Bounds bounds = mesh.bounds;
        if (Vector3.Distance(bounds.min, new Vector3(-0.5f, -0.5f, 0f)) > 0.0001f ||
            Vector3.Distance(bounds.max, new Vector3(0.5f, 0.5f, 0.5f)) > 0.0001f)
        {
            problems.Add("共用绳座必须是单位直径、平底 z=0、弧面朝 +Z 的半球 Mesh：" + path);
            return;
        }
        Vector3[] vertices = mesh.vertices;
        Vector3[] normals = mesh.normals;
        if (vertices.Length == 0 || normals.Length != vertices.Length || mesh.uv.Length != vertices.Length)
        {
            problems.Add("半球绳座缺少完整顶点、法线或 UV：" + path);
            return;
        }
        bool hasBottom = false;
        bool hasSurface = false;
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 point = vertices[i];
            Vector3 normal = normals[i];
            if (!IsFinite(point.x) || !IsFinite(point.y) || !IsFinite(point.z) ||
                !IsFinite(normal.x) || !IsFinite(normal.y) || !IsFinite(normal.z))
            {
                problems.Add("半球绳座包含无效网格数值：" + path);
                return;
            }
            if (Vector3.Distance(normal, Vector3.back) < 0.0001f)
            {
                hasBottom = true;
                if (Mathf.Abs(point.z) > 0.0001f || point.magnitude > 0.5001f)
                {
                    problems.Add("半球绳座的平底必须位于 z=0 且朝向 -Z：" + path);
                    return;
                }
            }
            else
            {
                hasSurface = true;
                if (Mathf.Abs(point.magnitude - 0.5f) > 0.0001f || point.z < -0.0001f ||
                    Mathf.Abs(normal.sqrMagnitude - 1f) > 0.001f || Vector3.Dot(normal, point) <= 0f)
                {
                    problems.Add("半球绳座弧面必须位于 +Z 半球并使用朝外的单位法线：" + path);
                    return;
                }
            }
        }
        if (!hasBottom || !hasSurface)
        {
            problems.Add("半球绳座必须同时包含真实弧面与独立平底：" + path);
        }
        int[] triangles = mesh.triangles;
        if (triangles.Length == 0)
        {
            problems.Add("半球绳座缺少三角面：" + path);
        }
        for (int i = 0; i + 2 < triangles.Length; i += 3)
        {
            int first = triangles[i];
            int second = triangles[i + 1];
            int third = triangles[i + 2];
            Vector3 face = Vector3.Cross(vertices[second] - vertices[first], vertices[third] - vertices[first]);
            if (face.sqrMagnitude < 0.000000000001f ||
                Vector3.Dot(face, normals[first] + normals[second] + normals[third]) <= 0f)
            {
                problems.Add("半球绳座存在退化或朝内的三角面：" + path);
                return;
            }
        }
    }

    private static void InspectDefinition(AccessoryDefinitionSO definition, string path,
        AddressableAssetSettings settings, HashSet<string> ids, GunDemoAccessoryCliReport report)
    {
        if (!path.StartsWith(DataFolder + "/", StringComparison.Ordinal))
        {
            report.Problems.Add("挂件数据不在正式目录：" + path);
        }
        if (string.IsNullOrWhiteSpace(definition.AccessoryId))
        {
            report.Problems.Add(path + " 挂件 ID 为空");
        }
        else if (!ids.Add(definition.AccessoryId))
        {
            report.Problems.Add(path + " 挂件 ID 重复：" + definition.AccessoryId);
        }
        if (string.IsNullOrWhiteSpace(definition.DisplayName))
        {
            report.Problems.Add(path + " 缺少挂件名称");
        }

        InspectRegistration(path, "character.accessory." + definition.AccessoryId + ".data",
            "type.data", settings, report.Problems);
        InspectResourceId(definition.PrefabResourceId, typeof(GameObject), path + " 模型",
            settings, report.Problems);
        AddressableAssetEntry silhouette = InspectResourceId(definition.SilhouetteResourceId, typeof(Sprite),
            path + " 剪影", settings, report.Problems);
        if (silhouette != null)
        {
            InspectRegistration(silhouette.AssetPath, "character.accessory." + definition.AccessoryId + ".silhouette",
                "type.sprite", settings, report.Problems, "Weapon_UI");
        }
        InspectResourceId(definition.CordMaterialResourceId, typeof(Material), path + " 绳子材质",
            settings, report.Problems);
        InspectResourceId(definition.SocketPrefabResourceId, typeof(GameObject), path + " 圆珠绳座",
            settings, report.Problems);

        using (SerializedObject owner = new SerializedObject(definition))
        {
            InspectFiniteFields(owner, path, report.Problems);
            InspectScale(owner.FindProperty("_modelScale"), path, report.Problems);
            InspectSuspension(owner, path, report.Problems);
        }

        report.Definitions.Add(new GunDemoAccessorySummary
        {
            AssetPath = path,
            AccessoryId = definition.AccessoryId,
            DisplayName = definition.DisplayName,
            Description = definition.Description,
            PrefabResourceId = definition.PrefabResourceId,
            SilhouetteResourceId = definition.SilhouetteResourceId,
            ModelPosition = GetCoordinates(definition.ModelPosition),
            ModelEulerAngles = GetCoordinates(definition.ModelEulerAngles),
            ModelScale = GetCoordinates(definition.ModelScale),
            CordPoint = GetCoordinates(definition.CordPoint),
            RestDirection = GetCoordinates(definition.RestDirection),
            CordMaterialResourceId = definition.CordMaterialResourceId,
            SocketPrefabResourceId = definition.SocketPrefabResourceId,
            SocketDiameter = definition.SocketDiameter,
            CordExitLength = definition.CordExitLength,
            EffectiveCordExitLength = definition.Cord != null ? definition.EffectiveCordExitLength : 0f,
            CordWidth = definition.CordWidth,
            CordColor = new[] { definition.CordColor.r, definition.CordColor.g, definition.CordColor.b, definition.CordColor.a },
            Cord = CreateCordSummary(definition.Cord)
        });
    }

    private static void InspectMountSettings(AccessoryMountSettingsSO settings, string path,
        AddressableAssetSettings addressables, GunDemoAccessoryCliReport report)
    {
        InspectRegistration(path, AccessoryMountSettingsSO.DefaultResourceId, "type.data",
            addressables, report.Problems);
        GunDemoAccessoryMountSummary summary = new GunDemoAccessoryMountSummary { AssetPath = path };
        List<AccessoryMountHost> sources = new List<AccessoryMountHost>();
        AccessoryMountHost defaults = new AccessoryMountHost { HostId = "default" };
        foreach (AccessoryMountSlot slot in settings.Slots)
        {
            defaults.Slots.Add(slot);
        }
        sources.Add(defaults);
        HashSet<string> hostIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (AccessoryMountHost host in settings.Hosts)
        {
            if (host == null || string.IsNullOrWhiteSpace(host.HostId) || host.Slots == null ||
                !hostIds.Add(host.HostId))
            {
                report.Problems.Add(path + " 包含无效或重复的武器安装点配置");
                continue;
            }
            sources.Add(host);
        }
        foreach (AccessoryMountHost source in sources)
        {
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (AccessoryMountSlot slot in source.Slots)
            {
                if (slot == null)
                {
                    report.Problems.Add(path + " 包含空安装点");
                    continue;
                }
                if (string.IsNullOrWhiteSpace(slot.Id))
                {
                    report.Problems.Add(path + " 安装点 ID 为空");
                }
                else if (!ids.Add(slot.Id))
                {
                    report.Problems.Add(path + " 安装点 ID 重复：" + slot.Id);
                }
                if (string.IsNullOrWhiteSpace(slot.DisplayName))
                {
                    report.Problems.Add(path + " 安装点名称为空：" + slot.Id);
                }
                if (slot.Point == null || !slot.Point.IsValid)
                {
                    report.Problems.Add(path + " 安装点位姿无效：" + slot.Id);
                }
                summary.Slots.Add(new GunDemoAccessoryMountSlotSummary
                {
                    Id = slot.Id,
                    HostId = source.HostId,
                    DisplayName = slot.DisplayName,
                    Point = slot.Point == null ? null : JObject.Parse(JsonUtility.ToJson(slot.Point))
                });
            }
        }
        using (SerializedObject owner = new SerializedObject(settings))
        {
            SerializedProperty property = owner.GetIterator();
            while (property.Next(true))
            {
                if (!property.propertyPath.StartsWith("_slots.Array.data[", StringComparison.Ordinal) &&
                    !property.propertyPath.StartsWith("_hosts.Array.data[", StringComparison.Ordinal))
                {
                    continue;
                }
                if (property.propertyType == SerializedPropertyType.Vector3)
                {
                    Vector3 value = property.vector3Value;
                    if (property.name == "_socketScale" && (!IsFinite(value.x) || !IsFinite(value.y) ||
                        !IsFinite(value.z) || value.x < 0.01f || value.y < 0.01f || value.z < 0.01f ||
                        value.x > 1000f || value.y > 1000f || value.z > 1000f))
                    {
                        report.Problems.Add(path + "." + property.propertyPath +
                            " 底座缩放的三个分量必须位于 0.01 至 1000");
                    }
                    summary.Placement.Add(new GunDemoAccessoryVectorSummary
                    {
                        Property = property.propertyPath,
                        Value = GetCoordinates(property.vector3Value)
                    });
                }
            }
        }
        report.MountSettings.Add(summary);
    }

    private static void InspectSuspension(SerializedObject owner, string path, List<string> problems)
    {
        SerializedProperty rest = owner.FindProperty("_restDirection");
        if (rest == null || rest.vector3Value.sqrMagnitude < 0.000001f)
        {
            problems.Add(path + " 绳子的静止方向不能为空");
        }

        InspectRange(owner, "_cord._length", 0.005f, 10f, path, problems);
        InspectRange(owner, "_cord._teleportDistance", 0.01f, 100f, path, problems);
        InspectRange(owner, "_socketDiameter", 0.0001f, 1f, path, problems);
        InspectRange(owner, "_cordExitLength", 0f, 10f, path, problems);
        SerializedProperty width = owner.FindProperty("_cordWidth");
        if (width == null || !IsFinite(width.floatValue) || width.floatValue <= 0f)
        {
            problems.Add(path + " 绳子直径必须大于零");
        }
        SerializedProperty gravity = owner.FindProperty("_cord._gravity");
        if (gravity != null && gravity.vector3Value.sqrMagnitude > 10000f)
        {
            problems.Add(path + " 绳子重力大小超过有效范围 100");
        }
    }

    private static void InspectRange(SerializedObject owner, string propertyPath, float minimum,
        float maximum, string path, List<string> problems)
    {
        SerializedProperty property = owner.FindProperty(propertyPath);
        if (property == null)
        {
            problems.Add(path + " 缺少配置：" + propertyPath);
            return;
        }
        float value = property.floatValue;
        if (!IsFinite(value) || value < minimum || value > maximum)
        {
            problems.Add(path + "." + propertyPath + " 必须位于 " + minimum + " 至 " + maximum);
        }
    }

    private static void InspectFiniteFields(SerializedObject owner, string path, List<string> problems)
    {
        SerializedProperty property = owner.GetIterator();
        while (property.Next(true))
        {
            if (property.propertyType == SerializedPropertyType.Float && !IsFinite(property.floatValue))
            {
                problems.Add(path + "." + property.propertyPath + " 包含无效数值");
            }
            else if (property.propertyType == SerializedPropertyType.Vector3)
            {
                Vector3 value = property.vector3Value;
                if (!IsFinite(value.x) || !IsFinite(value.y) || !IsFinite(value.z))
                {
                    problems.Add(path + "." + property.propertyPath + " 包含无效坐标");
                }
            }
            else if (property.propertyType == SerializedPropertyType.Color)
            {
                Color value = property.colorValue;
                if (!IsFinite(value.r) || !IsFinite(value.g) || !IsFinite(value.b) || !IsFinite(value.a))
                {
                    problems.Add(path + "." + property.propertyPath + " 包含无效颜色");
                }
            }
        }
    }

    private static void InspectScale(SerializedProperty property, string path, List<string> problems)
    {
        if (property == null)
        {
            problems.Add(path + " 缺少模型缩放配置");
            return;
        }
        Vector3 value = property.vector3Value;
        if (value.x <= 0f || value.y <= 0f || value.z <= 0f)
        {
            problems.Add(path + " 模型缩放的三个分量必须大于零");
        }
    }

    private static void InspectRegistration(string path, string expectedId, string expectedLabel,
        AddressableAssetSettings settings, List<string> problems,
        string expectedGroup = "Characters", string categoryLabel = "type.accessory")
    {
        AddressableAssetEntry entry = settings ? settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path)) : null;
        if (entry == null)
        {
            problems.Add("挂件资源未登记：" + path);
            return;
        }
        if (entry.address != expectedId || !entry.parentGroup || entry.parentGroup.Name != expectedGroup ||
            !entry.labels.Contains(categoryLabel) || !entry.labels.Contains(expectedLabel))
        {
            problems.Add("挂件资源登记分类或 ID 不正确：" + path + " 应为 " + expectedId);
        }
    }

    private static AddressableAssetEntry InspectResourceId(string resourceId, Type resourceType, string context,
        AddressableAssetSettings settings, List<string> problems)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            problems.Add(context + " 资源 ID 为空");
            return null;
        }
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
                    if (entry.address != resourceId)
                    {
                        continue;
                    }
                    if (!AssetDatabase.LoadAssetAtPath(entry.AssetPath, resourceType))
                    {
                        problems.Add(context + " 类型不匹配或资源不存在：" + resourceId);
                    }
                    return entry;
                }
            }
        }
        problems.Add(context + " 未登记：" + resourceId);
        return null;
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static float[] GetCoordinates(Vector3 value)
    {
        return new[] { value.x, value.y, value.z };
    }

    private static GunDemoAccessoryCordSummary CreateCordSummary(ElasticTetherSettings cord)
    {
        if (cord == null)
        {
            return null;
        }
        return new GunDemoAccessoryCordSummary
        {
            Length = cord.Length,
            Gravity = GetCoordinates(cord.Gravity),
            TeleportDistance = cord.TeleportDistance
        };
    }
}

[Serializable]
public sealed class GunDemoAccessoryCliReport
{
    public bool Passed { get; set; }
    public List<GunDemoAccessorySummary> Definitions { get; set; } = new List<GunDemoAccessorySummary>();
    public List<GunDemoAccessoryMountSummary> MountSettings { get; set; } = new List<GunDemoAccessoryMountSummary>();
    public List<string> Problems { get; set; } = new List<string>();
}

[Serializable]
public sealed class GunDemoAccessorySummary
{
    public string AssetPath { get; set; }
    public string AccessoryId { get; set; }
    public string DisplayName { get; set; }
    public string Description { get; set; }
    public string PrefabResourceId { get; set; }
    public string SilhouetteResourceId { get; set; }
    public float[] ModelPosition { get; set; }
    public float[] ModelEulerAngles { get; set; }
    public float[] ModelScale { get; set; }
    public float[] CordPoint { get; set; }
    public float[] RestDirection { get; set; }
    public string CordMaterialResourceId { get; set; }
    public string SocketPrefabResourceId { get; set; }
    public float SocketDiameter { get; set; }
    public float CordExitLength { get; set; }
    public float EffectiveCordExitLength { get; set; }
    public float CordWidth { get; set; }
    public float[] CordColor { get; set; }
    public GunDemoAccessoryCordSummary Cord { get; set; }
}

[Serializable]
public sealed class GunDemoAccessoryMountSummary
{
    public string AssetPath { get; set; }
    public List<GunDemoAccessoryMountSlotSummary> Slots { get; set; } = new List<GunDemoAccessoryMountSlotSummary>();
    public List<GunDemoAccessoryVectorSummary> Placement { get; set; } = new List<GunDemoAccessoryVectorSummary>();
}

[Serializable]
public sealed class GunDemoAccessoryMountSlotSummary
{
    public string Id { get; set; }
    public string HostId { get; set; }
    public string DisplayName { get; set; }
    public JObject Point { get; set; }
}

[Serializable]
public sealed class GunDemoAccessoryVectorSummary
{
    public string Property { get; set; }
    public float[] Value { get; set; }
}

[Serializable]
public sealed class GunDemoAccessoryCordSummary
{
    public float Length { get; set; }
    public float[] Gravity { get; set; }
    public float TeleportDistance { get; set; }
}
