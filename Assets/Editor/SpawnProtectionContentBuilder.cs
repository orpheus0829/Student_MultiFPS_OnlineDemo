using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class SpawnProtectionContentBuilder
{
    private const string MaterialPath =
        "Assets/Materials/Effects/SpawnProtectionBubble.mat";
    private const string VisualPrefabPath =
        "Assets/Prefabs/Gameplay/SpawnProtectionBubble.prefab";
    private const string PlayerPrefabPath =
        "Assets/Prefabs/Characters/Player.prefab";

    private static readonly string[] SpawnZonePrefabPaths =
    {
        "Assets/Prefabs/Gameplay/正式团队复活区.prefab",
        "Assets/Prefabs/Gameplay/单人复活点.prefab",
        "Assets/Prefabs/Gameplay/PlayerSpawnZone.prefab"
    };

    [MenuItem("GunDemo/战斗/重新生成复活保护内容")]
    public static void Build()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (!material)
        {
            Debug.LogError("缺少复活保护泡泡材质：" + MaterialPath);
            return;
        }

        EditorUtility.SetDirty(material);
        GameObject visualPrefab = BuildVisualPrefab(material);
        if (!visualPrefab)
        {
            return;
        }

        InstallPlayerHierarchy();
        for (int i = 0; i < SpawnZonePrefabPaths.Length; i++)
        {
            AssignVisualToSpawnZone(SpawnZonePrefabPaths[i], visualPrefab);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("复活保护内容已生成：真实泡泡 Prefab、玩家挂点和出生点发放引用均已配置。");
    }

    private static GameObject BuildVisualPrefab(Material material)
    {
        GameObject root = new GameObject("SpawnProtectionBubble");
        try
        {
            GameObject shell = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            shell.name = "BubbleShell";
            shell.transform.SetParent(root.transform, false);
            shell.transform.localScale = Vector3.one * 2.3f;
            Collider collider = shell.GetComponent<Collider>();
            if (collider)
            {
                Object.DestroyImmediate(collider);
            }

            MeshRenderer renderer = shell.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

            return PrefabUtility.SaveAsPrefabAsset(root, VisualPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void InstallPlayerHierarchy()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            Transform anchor = root.transform.Find("SpawnProtectionAnchor");
            if (!anchor)
            {
                GameObject anchorObject = new GameObject("SpawnProtectionAnchor");
                anchor = anchorObject.transform;
                anchor.SetParent(root.transform, false);
            }
            anchor.localPosition = new Vector3(0f, 0.9f, 0f);
            anchor.localRotation = Quaternion.identity;
            anchor.localScale = Vector3.one;

            PlayerSpawnProtectionCtrl protection =
                root.GetComponent<PlayerSpawnProtectionCtrl>();
            if (!protection)
            {
                protection = root.AddComponent<PlayerSpawnProtectionCtrl>();
            }
            SerializedObject serialized = new SerializedObject(protection);
            serialized.FindProperty("_visualAnchor").objectReferenceValue = anchor;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void AssignVisualToSpawnZone(
        string prefabPath,
        GameObject visualPrefab)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            PlayerSpawnZone zone = root.GetComponentInChildren<PlayerSpawnZone>(true);
            if (!zone)
            {
                Debug.LogError(prefabPath + " 缺少 PlayerSpawnZone。", root);
                return;
            }
            SerializedObject serialized = new SerializedObject(zone);
            serialized.FindProperty("_spawnProtectionVisualPrefab").objectReferenceValue =
                visualPrefab;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
