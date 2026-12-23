#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class CharacterSelectionContentBuilder
{
    private const string PanelPath = "Assets/Prefabs/UI/CharacterSelection/CharacterSelectionPanel.prefab";
    private const string LeftPath = "Assets/Resource/UI/CharacterSelection/Arrow_Left.png";
    private const string RightPath = "Assets/Resource/UI/CharacterSelection/Arrow_Right.png";
    private const string ApplyPath = "Assets/Resource/UI/CharacterSelection/Button_Rounded.png";
    private const string KeyPath = "Assets/Resource/UI/Interaction/Key_Square.png";
    private const string FontPath = "Assets/Resource/Fonts/NotoSansSC/NotoSansSC SDF.asset";

    [MenuItem("GunDemo/角色/安装大厅角色切换系统")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("角色切换系统只能在编辑模式安装；已跳过本次播放模式调用。");
            return;
        }
        ConfigureSprite(LeftPath);
        ConfigureSprite(RightPath);
        ConfigureSprite(ApplyPath);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        CharacterSelectionPanel panel = BuildPanelPrefab();
        Transform lobbyModel = FindTransform("LobbyModel");
        if (!lobbyModel) throw new InvalidOperationException("当前场景找不到 LobbyModel。");

        CharacterSelectionManager manager = GetOrAdd<CharacterSelectionManager>(lobbyModel.gameObject);
        List<CharacterSelectionOption> options = new List<CharacterSelectionOption>();
        AddOption(lobbyModel, manager, options, "Zhuyuan", "character.zhuyuan", "朱鸢");
        AddOption(lobbyModel, manager, options, "Belle", "character.belle", "贝儿");
        AddOption(lobbyModel, manager, options, "Ellen", "character.ellen", "艾莲");
        AddOption(lobbyModel, manager, options, "Anbi", "character.anbi", "安比");
        manager.Configure(panel, options.ToArray());
        EditorUtility.SetDirty(manager);

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log($"角色切换系统安装完成：{options.Count} 个角色，界面 {PanelPath}");
    }

    private static CharacterSelectionPanel BuildPanelPrefab()
    {
        EnsureFolder("Assets/Prefabs/UI/CharacterSelection");
        Sprite leftSprite = AssetDatabase.LoadAssetAtPath<Sprite>(LeftPath);
        Sprite rightSprite = AssetDatabase.LoadAssetAtPath<Sprite>(RightPath);
        Sprite applySprite = AssetDatabase.LoadAssetAtPath<Sprite>(ApplyPath);
        Sprite keySprite = AssetDatabase.LoadAssetAtPath<Sprite>(KeyPath);

        GameObject root = new GameObject("CharacterSelectionPanel", typeof(RectTransform),
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CharacterSelectionPanel));
        try
        {
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject interfaceObject = CreateRect(root.transform, "选择控件", Vector2.zero, Vector2.one);
            CanvasGroup interfaceGroup = interfaceObject.AddComponent<CanvasGroup>();

            TMP_Text nameText = CreateText(interfaceObject.transform, "角色名称", "", 44f,
                new Vector2(0.5f, 0.18f), new Vector2(420f, 64f));
            nameText.fontStyle = FontStyles.Bold;
            nameText.color = new Color(0.96f, 0.96f, 0.96f, 1f);
            nameText.outlineColor = new Color(0f, 0f, 0f, 0.75f);
            nameText.outlineWidth = 0.18f;

            Button left = CreateArrow(interfaceObject.transform, "上一角色", leftSprite, keySprite,
                new Vector2(0.1f, 0.5f), out TMP_Text leftKey);
            Button right = CreateArrow(interfaceObject.transform, "下一角色", rightSprite, keySprite,
                new Vector2(0.9f, 0.5f), out TMP_Text rightKey);
            Button apply = CreateApply(interfaceObject.transform, applySprite);

            GameObject fadeObject = CreateRect(root.transform, "黑屏遮罩", Vector2.zero, Vector2.one);
            Image fade = fadeObject.AddComponent<Image>();
            fade.color = new Color(0f, 0f, 0f, 0f);
            fade.raycastTarget = false;

            CharacterSelectionPanel view = root.GetComponent<CharacterSelectionPanel>();
            view.Configure(canvas, interfaceGroup, fade, nameText, left, apply, right, leftKey, rightKey);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PanelPath);
            return prefab.GetComponent<CharacterSelectionPanel>();
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static Button CreateArrow(Transform parent, string name, Sprite arrow, Sprite key,
        Vector2 anchor, out TMP_Text keyText)
    {
        GameObject buttonObject = CreateRect(parent, name, anchor, anchor, new Vector2(170f, 170f));
        Image image = buttonObject.AddComponent<Image>();
        image.sprite = arrow;
        image.preserveAspect = true;
        image.color = new Color(0.78f, 0.78f, 0.78f, 0.92f);
        Button button = buttonObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        button.colors = MakeButtonColors();

        GameObject hint = CreateRect(buttonObject.transform, "按键提示",
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(72f, 72f));
        ((RectTransform)hint.transform).anchoredPosition = new Vector2(0f, -70f);
        Image keyImage = hint.AddComponent<Image>();
        keyImage.sprite = key;
        keyImage.preserveAspect = true;
        keyImage.color = new Color(0.92f, 0.92f, 0.92f, 0.96f);
        keyImage.raycastTarget = false;
        keyText = CreateText(hint.transform, "按键名称", "", 27f, Vector2.one * 0.5f, new Vector2(64f, 64f));
        keyText.color = new Color(0.06f, 0.06f, 0.06f, 1f);
        keyText.fontStyle = FontStyles.Bold;
        return button;
    }

    private static Button CreateApply(Transform parent, Sprite sprite)
    {
        GameObject buttonObject = CreateRect(parent, "应用按钮",
            new Vector2(0.5f, 0.08f), new Vector2(0.5f, 0.08f), new Vector2(320f, 112f));
        Image image = buttonObject.AddComponent<Image>();
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        image.color = new Color(1f, 0.69f, 0.04f, 1f);
        Button button = buttonObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        button.colors = MakeButtonColors();
        TMP_Text label = CreateText(buttonObject.transform, "文字", "应用", 34f,
            Vector2.one * 0.5f, new Vector2(280f, 80f));
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font) label.font = font;
        label.color = Color.white;
        label.fontStyle = FontStyles.Bold;
        label.outlineColor = new Color(0f, 0f, 0f, 1f);
        label.outlineWidth = 0.22f;
        Outline outline = label.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 1f);
        outline.effectDistance = new Vector2(2.5f, -2.5f);
        outline.useGraphicAlpha = true;
        return button;
    }

    private static ColorBlock MakeButtonColors()
    {
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1f, 1f, 1f, 1f);
        colors.selectedColor = new Color(1f, 1f, 1f, 1f);
        colors.pressedColor = new Color(1f, 1f, 1f, 1f);
        colors.disabledColor = new Color(0.35f, 0.35f, 0.35f, 0.5f);
        colors.colorMultiplier = 1.25f;
        colors.fadeDuration = 0.08f;
        return colors;
    }

    private static TMP_Text CreateText(Transform parent, string name, string value, float size,
        Vector2 anchor, Vector2 dimensions)
    {
        GameObject textObject = CreateRect(parent, name, anchor, anchor, dimensions);
        TextMeshProUGUI text = textObject.AddComponent<TextMeshProUGUI>();
        text.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
            "Assets/Resource/Fonts/NotoSansSC/NotoSansSC SDF.asset");
        text.text = value;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        return text;
    }

    private static GameObject CreateRect(Transform parent, string name, Vector2 min, Vector2 max,
        Vector2? dimensions = null)
    {
        GameObject item = new GameObject(name, typeof(RectTransform));
        item.transform.SetParent(parent, false);
        RectTransform rect = (RectTransform)item.transform;
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.pivot = Vector2.one * 0.5f;
        if (dimensions.HasValue) rect.sizeDelta = dimensions.Value;
        else { rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero; }
        return item;
    }

    private static void AddOption(Transform lobbyModel, CharacterSelectionManager manager,
        List<CharacterSelectionOption> options, string objectName, string modelId, string displayName)
    {
        Transform root = lobbyModel.Find(objectName);
        if (!root)
        {
            Debug.LogWarning("跳过尚未搭建的角色展台：" + objectName);
            return;
        }
        Camera camera = root.GetComponentInChildren<Camera>(true);
        if (!camera)
        {
            Debug.LogWarning(objectName + " 缺少展示相机，已跳过。");
            return;
        }
        camera.enabled = false;
        if (camera.transform.parent) camera.transform.parent.gameObject.SetActive(false);
        camera.cullingMask &= ~(1 << LayerMask.NameToLayer("ThirdPersonBody"));
        camera.cullingMask &= ~(1 << LayerMask.NameToLayer("FirstPersonArms"));
        EditorUtility.SetDirty(camera);

        CharacterSelectionOption option = GetOrAdd<CharacterSelectionOption>(root.gameObject);
        option.Configure(modelId, displayName, camera);
        EditorUtility.SetDirty(option);
        options.Add(option);

        Transform trigger = root.Find("InteractionTrigger");
        if (!trigger)
        {
            trigger = new GameObject("InteractionTrigger").transform;
            trigger.SetParent(root, false);
        }
        trigger.localPosition = Vector3.zero;
        trigger.localRotation = Quaternion.identity;
        trigger.localScale = Vector3.one;
        BoxCollider collider = GetOrAdd<BoxCollider>(trigger.gameObject);
        collider.isTrigger = true;
        collider.center = new Vector3(0f, 1f, 0f);
        collider.size = new Vector3(2f, 2f, 2f);
        CharacterSelectionInteraction interaction = GetOrAdd<CharacterSelectionInteraction>(trigger.gameObject);
        interaction.Configure(manager, option);
        WorldInteractable world = GetOrAdd<WorldInteractable>(trigger.gameObject);
        world.Configure("切换角色", GJInputAction.Interact, interaction, 3f, trigger);
        EditorUtility.SetDirty(collider);
        EditorUtility.SetDirty(interaction);
        EditorUtility.SetDirty(world);
    }

    private static void ConfigureSprite(string path)
    {
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!importer) return;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.SaveAndReimport();
    }

    private static Transform FindTransform(string name)
    {
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            Transform[] items = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < items.Length; i++) if (items[i].name == name) return items[i];
        }
        return null;
    }

    private static T GetOrAdd<T>(GameObject target) where T : Component
    {
        T value = target.GetComponent<T>();
        return value ? value : Undo.AddComponent<T>(target);
    }

    private static void EnsureFolder(string path)
    {
        string[] parts = path.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
#endif
