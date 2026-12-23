using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

[CustomEditor(typeof(TriggerVeilVisual))]
public sealed class TriggerVeilVisualEditor : Editor
{
    private const string ShaderName = "GunDemo/World/TriggerVeil";
    private const string ResourceFolder = "Assets/Resource/Effects/TriggerVeil";
    private const string MeshFolder = ResourceFolder + "/Meshes";
    private const string DefaultMaterialPath = ResourceFolder + "/M_TriggerVeil.mat";

    private SerializedProperty _sourceColliderProperty;
    private SerializedProperty _materialProperty;
    private SerializedProperty _isVisibleProperty;

    private void OnEnable()
    {
        _sourceColliderProperty = serializedObject.FindProperty("_sourceCollider");
        _materialProperty = serializedObject.FindProperty("_material");
        _isVisibleProperty = serializedObject.FindProperty("_isVisible");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.PropertyField(_sourceColliderProperty, new GUIContent("来源 Trigger"));
        EditorGUILayout.PropertyField(_materialProperty, new GUIContent("结界材质"));
        EditorGUILayout.PropertyField(_isVisibleProperty, new GUIContent("当前显示"));
        serializedObject.ApplyModifiedProperties();

        TriggerVeilVisual veil = (TriggerVeilVisual)target;
        DrawValidationMessage(veil.SourceCollider);

        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button("生成 / 刷新 VeilVisual", GUILayout.Height(32f)))
            {
                BuildVisual(veil);
            }
        }

        EditorGUILayout.HelpBox(
            "按钮只会新增或刷新 VeilVisual 渲染子物体，不会修改来源 Collider、Layer 或 Tag。",
            MessageType.Info);
    }

    [MenuItem("CONTEXT/Collider/添加或刷新 Trigger 结界可视化")]
    private static void AddFromCollider(MenuCommand command)
    {
        Collider sourceCollider = command.context as Collider;
        if (!sourceCollider)
        {
            return;
        }

        TriggerVeilVisual veil = sourceCollider.GetComponent<TriggerVeilVisual>();
        if (!veil)
        {
            veil = Undo.AddComponent<TriggerVeilVisual>(sourceCollider.gameObject);
        }

        Material material = veil.Material ? veil.Material : GetOrCreateDefaultMaterial();
        veil.ConfigureVisual(sourceCollider, veil.VisualRoot, veil.MeshFilter, veil.MeshRenderer, material);
        BuildVisual(veil);
        Selection.activeObject = veil;
    }

    private static void DrawValidationMessage(Collider sourceCollider)
    {
        if (!sourceCollider)
        {
            EditorGUILayout.HelpBox("请指定同物体上的 Trigger Collider。", MessageType.Warning);
            return;
        }

        if (!sourceCollider.isTrigger)
        {
            EditorGUILayout.HelpBox(
                "来源 Collider 当前不是 Trigger。工具不会替你修改它。",
                MessageType.Error);
        }

        if (!(sourceCollider is BoxCollider) &&
            !(sourceCollider is CapsuleCollider) &&
            !(sourceCollider is SphereCollider))
        {
            EditorGUILayout.HelpBox(
                "仅支持 BoxCollider、CapsuleCollider 和 SphereCollider。",
                MessageType.Error);
        }

        if (sourceCollider is CapsuleCollider capsule && capsule.direction != 1)
        {
            EditorGUILayout.HelpBox(
                "结界要求竖直围合面，CapsuleCollider 的 Direction 必须为 Y-Axis。",
                MessageType.Error);
        }
    }

    public static void BuildVisual(TriggerVeilVisual veil)
    {
        if (!veil)
        {
            return;
        }

        Collider sourceCollider = veil.SourceCollider;
        ValidateSource(veil, sourceCollider);

        Material material = veil.Material ? veil.Material : GetOrCreateDefaultMaterial();
        Transform visualRoot = GetOrCreateVisualRoot(veil);
        MeshFilter meshFilter = GetOrAddComponent<MeshFilter>(visualRoot.gameObject);
        MeshRenderer meshRenderer = GetOrAddComponent<MeshRenderer>(visualRoot.gameObject);

        if (visualRoot.TryGetComponent(out Collider _))
        {
            throw new InvalidOperationException(
                $"{visualRoot.name} 已有 Collider。为避免删除用户组件，已停止生成；请先人工确认该子物体。");
        }

        Undo.RecordObject(visualRoot, "刷新 Trigger 结界尺寸");
        ConfigureTransform(sourceCollider, visualRoot, meshFilter);

        Undo.RecordObject(meshRenderer, "刷新 Trigger 结界渲染器");
        meshRenderer.sharedMaterial = material;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        meshRenderer.allowOcclusionWhenDynamic = false;

        Undo.RecordObject(veil, "配置 Trigger 结界可视化");
        veil.ConfigureVisual(sourceCollider, visualRoot, meshFilter, meshRenderer, material);
        EditorUtility.SetDirty(veil);
        EditorUtility.SetDirty(meshFilter);
        EditorUtility.SetDirty(meshRenderer);
        AssetDatabase.SaveAssets();

        Debug.Log(
            $"已为 {veil.name} 生成 VeilVisual。来源 {sourceCollider.GetType().Name} 保持不变，渲染子物体不含 Collider。",
            veil);
    }

    private static void ValidateSource(TriggerVeilVisual veil, Collider sourceCollider)
    {
        if (!sourceCollider)
        {
            throw new InvalidOperationException($"{veil.name} 未指定来源 Collider。");
        }

        if (sourceCollider.gameObject != veil.gameObject)
        {
            throw new InvalidOperationException("来源 Collider 必须与 TriggerVeilVisual 挂在同一个物体上。");
        }

        if (!sourceCollider.isTrigger)
        {
            throw new InvalidOperationException("来源 Collider 不是 Trigger；工具不会自动修改用户 Collider。");
        }

        if (sourceCollider is CapsuleCollider capsule && capsule.direction != 1)
        {
            throw new InvalidOperationException("竖直结界只支持 Direction 为 Y-Axis 的 CapsuleCollider。");
        }

        if (!(sourceCollider is BoxCollider) &&
            !(sourceCollider is CapsuleCollider) &&
            !(sourceCollider is SphereCollider))
        {
            throw new InvalidOperationException(
                $"暂不支持 {sourceCollider.GetType().Name}，请使用 Box、Capsule 或 Sphere Collider。");
        }
    }

    private static Transform GetOrCreateVisualRoot(TriggerVeilVisual veil)
    {
        if (veil.VisualRoot)
        {
            return veil.VisualRoot;
        }

        Transform existing = veil.transform.Find("VeilVisual");
        if (existing)
        {
            return existing;
        }

        GameObject visualObject = new GameObject("VeilVisual");
        Undo.RegisterCreatedObjectUndo(visualObject, "创建 VeilVisual");
        visualObject.transform.SetParent(veil.transform, false);
        return visualObject.transform;
    }

    private static T GetOrAddComponent<T>(GameObject targetObject) where T : Component
    {
        if (targetObject.TryGetComponent(out T component))
        {
            return component;
        }

        return Undo.AddComponent<T>(targetObject);
    }

    private static void ConfigureTransform(
        Collider sourceCollider,
        Transform visualRoot,
        MeshFilter meshFilter)
    {
        visualRoot.localRotation = Quaternion.identity;

        if (sourceCollider is CapsuleCollider capsule)
        {
            ConfigureCapsule(capsule, visualRoot, meshFilter);
            return;
        }

        if (sourceCollider is BoxCollider box)
        {
            ConfigureBox(box, visualRoot, meshFilter);
            return;
        }

        ConfigureSphere((SphereCollider)sourceCollider, visualRoot, meshFilter);
    }

    private static void ConfigureCapsule(
        CapsuleCollider capsule,
        Transform visualRoot,
        MeshFilter meshFilter)
    {
        meshFilter.sharedMesh = GetBuiltInPrimitiveMesh(PrimitiveType.Cylinder);

        float scaleY = capsule.height * 0.5f;
        Vector3 visualScale = new Vector3(
            capsule.radius * 2f,
            scaleY,
            capsule.radius * 2f);

        float colliderBottom = capsule.center.y - capsule.height * 0.5f;
        float scaledMeshHeight = 2f * visualScale.y;
        float visualCenterY = colliderBottom + scaledMeshHeight * 0.5f;

        visualRoot.localPosition = new Vector3(
            capsule.center.x,
            visualCenterY,
            capsule.center.z);
        visualRoot.localScale = visualScale;
    }

    private static void ConfigureBox(
        BoxCollider box,
        Transform visualRoot,
        MeshFilter meshFilter)
    {
        Mesh shellMesh = LoadOrCreateBoxShellMesh(box, meshFilter.sharedMesh);
        meshFilter.sharedMesh = shellMesh;

        float colliderBottom = box.center.y - box.size.y * 0.5f;
        float scaledMeshHeight = shellMesh.bounds.size.y;
        float visualCenterY = colliderBottom + scaledMeshHeight * 0.5f;

        visualRoot.localPosition = new Vector3(
            box.center.x,
            visualCenterY,
            box.center.z);
        visualRoot.localScale = Vector3.one;
    }

    private static void ConfigureSphere(
        SphereCollider sphere,
        Transform visualRoot,
        MeshFilter meshFilter)
    {
        meshFilter.sharedMesh = GetBuiltInPrimitiveMesh(PrimitiveType.Sphere);

        Vector3 visualScale = Vector3.one * sphere.radius * 2f;
        float colliderBottom = sphere.center.y - sphere.radius;
        float scaledMeshHeight = visualScale.y;
        float visualCenterY = colliderBottom + scaledMeshHeight * 0.5f;

        visualRoot.localPosition = new Vector3(
            sphere.center.x,
            visualCenterY,
            sphere.center.z);
        visualRoot.localScale = visualScale;
    }

    private static Mesh GetBuiltInPrimitiveMesh(PrimitiveType primitiveType)
    {
        GameObject temporary = GameObject.CreatePrimitive(primitiveType);
        temporary.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            return temporary.GetComponent<MeshFilter>().sharedMesh;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(temporary);
        }
    }

    private static Mesh LoadOrCreateBoxShellMesh(BoxCollider box, Mesh currentMesh)
    {
        EnsureFolder(ResourceFolder);
        EnsureFolder(MeshFolder);

        string currentPath = currentMesh ? AssetDatabase.GetAssetPath(currentMesh) : string.Empty;
        Mesh mesh = currentPath.StartsWith(MeshFolder + "/", StringComparison.Ordinal)
            ? currentMesh
            : null;

        if (!mesh)
        {
            string sceneName = string.IsNullOrWhiteSpace(box.gameObject.scene.name)
                ? "Prefab"
                : box.gameObject.scene.name;
            string fileName = SanitizeFileName(sceneName + "_" + box.name + "_BoxShell.asset");
            string meshPath = AssetDatabase.GenerateUniqueAssetPath(MeshFolder + "/" + fileName);
            mesh = CreateBoxShellMesh(box.size.x, box.size.y, box.size.z);
            mesh.name = Path.GetFileNameWithoutExtension(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);
        }
        else
        {
            WriteBoxShellMesh(mesh, box.size.x, box.size.y, box.size.z);
        }

        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    public static Mesh CreateBoxShellMesh(float width, float height, float depth)
    {
        Mesh mesh = new Mesh
        {
            name = "TriggerVeil_BoxShell"
        };
        WriteBoxShellMesh(mesh, width, height, depth);
        return mesh;
    }

    private static void WriteBoxShellMesh(Mesh mesh, float width, float height, float depth)
    {
        float halfWidth = width * 0.5f;
        float halfHeight = height * 0.5f;
        float halfDepth = depth * 0.5f;
        float perimeter = Mathf.Max(0.0001f, 2f * (width + depth));

        Vector3[] bottom =
        {
            new Vector3(-halfWidth, -halfHeight, -halfDepth),
            new Vector3(halfWidth, -halfHeight, -halfDepth),
            new Vector3(halfWidth, -halfHeight, halfDepth),
            new Vector3(-halfWidth, -halfHeight, halfDepth)
        };
        Vector3[] top =
        {
            new Vector3(-halfWidth, halfHeight, -halfDepth),
            new Vector3(halfWidth, halfHeight, -halfDepth),
            new Vector3(halfWidth, halfHeight, halfDepth),
            new Vector3(-halfWidth, halfHeight, halfDepth)
        };
        float[] edgeLengths = { width, depth, width, depth };

        Vector3[] vertices = new Vector3[16];
        Vector2[] uv = new Vector2[16];
        int[] triangles = new int[24];
        float travelled = 0f;

        for (int side = 0; side < 4; side++)
        {
            int next = (side + 1) % 4;
            int vertexStart = side * 4;
            float uMin = travelled / perimeter;
            travelled += edgeLengths[side];
            float uMax = travelled / perimeter;

            vertices[vertexStart] = bottom[side];
            vertices[vertexStart + 1] = bottom[next];
            vertices[vertexStart + 2] = top[next];
            vertices[vertexStart + 3] = top[side];

            uv[vertexStart] = new Vector2(uMin, 0f);
            uv[vertexStart + 1] = new Vector2(uMax, 0f);
            uv[vertexStart + 2] = new Vector2(uMax, 1f);
            uv[vertexStart + 3] = new Vector2(uMin, 1f);

            int triangleStart = side * 6;
            triangles[triangleStart] = vertexStart;
            triangles[triangleStart + 1] = vertexStart + 3;
            triangles[triangleStart + 2] = vertexStart + 2;
            triangles[triangleStart + 3] = vertexStart;
            triangles[triangleStart + 4] = vertexStart + 2;
            triangles[triangleStart + 5] = vertexStart + 1;
        }

        mesh.Clear();
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
    }

    public static Material GetOrCreateDefaultMaterial()
    {
        EnsureFolder(ResourceFolder);

        Shader shader = Shader.Find(ShaderName);
        if (!shader)
        {
            throw new InvalidOperationException($"找不到 Shader：{ShaderName}");
        }

        Material material = AssetDatabase.LoadAssetAtPath<Material>(DefaultMaterialPath);
        if (!material)
        {
            material = new Material(shader)
            {
                name = "M_TriggerVeil",
                renderQueue = (int)RenderQueue.Transparent
            };
            AssetDatabase.CreateAsset(material, DefaultMaterialPath);
        }
        else
        {
            material.shader = shader;
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
        }

        return material;
    }

    private static void EnsureFolder(string folderPath)
    {
        string normalized = folderPath.Replace('\\', '/');
        if (AssetDatabase.IsValidFolder(normalized))
        {
            return;
        }

        string parent = Path.GetDirectoryName(normalized)?.Replace('\\', '/');
        string folderName = Path.GetFileName(normalized);
        if (string.IsNullOrWhiteSpace(parent) || string.IsNullOrWhiteSpace(folderName))
        {
            throw new InvalidOperationException($"无效的资源目录：{folderPath}");
        }

        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, folderName);
    }

    private static string SanitizeFileName(string fileName)
    {
        char[] invalidCharacters = Path.GetInvalidFileNameChars();
        for (int i = 0; i < invalidCharacters.Length; i++)
        {
            fileName = fileName.Replace(invalidCharacters[i], '_');
        }

        return fileName;
    }
}
