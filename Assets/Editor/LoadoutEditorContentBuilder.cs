using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class LoadoutEditorContentBuilder
{
    private const string BasePrefabPath = "Assets/Prefabs/UI/Common/TabletPanelBase.prefab";
    private const string OutputDirectory = "Assets/Prefabs/UI/Loadout";
    private const string OutputPrefabPath = OutputDirectory + "/LoadoutEditorTablet.prefab";
    private const string FontPath = "Assets/Resource/Fonts/NotoSansSC/NotoSansSC SDF.asset";
    private const string CatalogPath = "Assets/SO/Equipment/BombShopCatalog.asset";
    private static readonly string[] InstallObjectPaths =
    {
        "WeaponReady/Screen_01 (13)",
        "ShootingRange/StoreInShooting/PC_01 (13)"
    };
    private const int CardsPerColumn = 6;

    private static readonly Color Dark = new Color(0.035f, 0.038f, 0.045f, 0.98f);
    private static readonly Color Panel = new Color(0.075f, 0.08f, 0.095f, 0.98f);
    private static readonly Color Soft = new Color(0.16f, 0.17f, 0.19f, 1f);
    private static TMP_FontAsset _font;

    [MenuItem("GunDemo/战备/重新生成战备编辑平板")]
    public static void Build()
    {
        GameObject basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefabPath);
        if (!basePrefab)
        {
            throw new InvalidOperationException("找不到公共平板 Prefab：" + BasePrefabPath);
        }
        _font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        EnsureDirectory("Assets/Prefabs/UI");
        EnsureDirectory(OutputDirectory);

        GameObject root = PrefabUtility.InstantiatePrefab(basePrefab) as GameObject;
        if (!root)
        {
            throw new InvalidOperationException("无法实例化公共平板 Prefab。");
        }
        try
        {
            PrefabUtility.UnpackPrefabInstance(
                root,
                PrefabUnpackMode.Completely,
                InteractionMode.AutomatedAction);
            root.name = "LoadoutEditorTablet";
            ConfigureTabletGeometry(root);
            Transform screen = FindChild(root.transform, "ScreenContentRoot");
            if (!screen)
            {
                throw new InvalidOperationException("公共平板缺少 ScreenContentRoot。");
            }
            ClearChildren(screen);
            LoadoutEditorTabletView view = root.AddComponent<LoadoutEditorTabletView>();
            BuildContent(root, screen as RectTransform, view);
            PrefabUtility.SaveAsPrefabAsset(root, OutputPrefabPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(OutputPrefabPath);
            Debug.Log("战备编辑平板已生成：" + OutputPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    [MenuItem("GunDemo/战备/安装战备配置交互")]
    public static void InstallInteraction()
    {
        GameObject panelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(OutputPrefabPath);
        LoadoutEditorTabletView panel = panelPrefab
            ? panelPrefab.GetComponent<LoadoutEditorTabletView>()
            : null;
        BombShopCatalogSO catalog = AssetDatabase.LoadAssetAtPath<BombShopCatalogSO>(
            CatalogPath);
        if (!panel || !catalog)
        {
            throw new InvalidOperationException(
                "安装战备交互失败，请确认大厅场景、平板 Prefab 和武器目录均已就绪。");
        }
        GameObject firstTarget = null;
        for (int i = 0; i < InstallObjectPaths.Length; i++)
        {
            GameObject target = GameObject.Find(InstallObjectPaths[i]);
            if (!target)
            {
                continue;
            }
            firstTarget = firstTarget ? firstTarget : target;
            InstallOn(target, panel, catalog);
            Debug.Log("战备配置交互已安装到 /" + InstallObjectPaths[i], target);
        }
        if (!firstTarget)
        {
            throw new InvalidOperationException("大厅中找不到战备桌或靶场装备桌。");
        }
        RemoveDuplicateEventSystems();
        EditorSceneManager.MarkSceneDirty(firstTarget.scene);
        EditorSceneManager.SaveScene(firstTarget.scene);
    }

    private static void RemoveDuplicateEventSystems()
    {
        EventSystem[] systems = UnityEngine.Object.FindObjectsByType<EventSystem>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        for (int i = 1; i < systems.Length; i++)
        {
            if (systems[i])
            {
                Undo.DestroyObjectImmediate(systems[i].gameObject);
            }
        }
    }

    private static void InstallOn(
        GameObject target,
        LoadoutEditorTabletView panel,
        BombShopCatalogSO catalog)
    {
        LoadoutEditorInteraction interaction = target.GetComponent<LoadoutEditorInteraction>();
        if (!interaction)
        {
            interaction = Undo.AddComponent<LoadoutEditorInteraction>(target);
        }
        SerializedObject serialized = new SerializedObject(interaction);
        SetObject(serialized, "_panelPrefab", panel);
        SetObject(serialized, "_weaponCatalog", catalog);
        serialized.ApplyModifiedPropertiesWithoutUndo();

        WorldInteractable world = target.GetComponent<WorldInteractable>();
        if (!world)
        {
            world = Undo.AddComponent<WorldInteractable>(target);
        }
        world.Configure(
            "配置战备",
            GJInputAction.Interact,
            interaction,
            3.5f);
        EditorUtility.SetDirty(interaction);
        EditorUtility.SetDirty(world);
    }

    private static void BuildContent(
        GameObject root,
        RectTransform parent,
        LoadoutEditorTabletView view)
    {
        GameObject page = CreateUI("LoadoutEditorPage", parent);
        Stretch(page.GetComponent<RectTransform>(), 22f, 22f, 18f, 18f);
        RoundedRectGraphic pageBackground = page.AddComponent<RoundedRectGraphic>();
        pageBackground.color = Dark;
        pageBackground.Radius = 28f;

        GameObject header = CreateUI("Header", page.transform);
        RectTransform headerRect = header.GetComponent<RectTransform>();
        SetRect(headerRect, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -124f), new Vector2(-28f, -24f));

        TMP_Text title = CreateText("Title", header.transform,
            "装备配置[<color=#FF5656>爆破</color>]", 42, TextAlignmentOptions.MidlineLeft);
        title.richText = true;
        title.enableAutoSizing = true;
        title.fontSizeMin = 30f;
        title.fontSizeMax = 42f;
        title.overflowMode = TextOverflowModes.Ellipsis;
        SetRect(title.rectTransform, new Vector2(0f, 0f), new Vector2(0.32f, 1f),
            new Vector2(40f, 0f), new Vector2(-12f, 0f));

        Button modeButton = CreateButton("ModeSwitchButton", header.transform,
            "爆破模式战备  ⇄", new Color(0.72f, 0.14f, 0.14f, 1f));
        SetRect(modeButton.GetComponent<RectTransform>(), new Vector2(0.34f, 0.16f),
            new Vector2(0.59f, 0.84f), Vector2.zero, Vector2.zero);

        TMP_Dropdown dropdown = CreateDropdown("PlanDropdown", header.transform);
        SetRect(dropdown.GetComponent<RectTransform>(), new Vector2(0.61f, 0.16f),
            new Vector2(0.77f, 0.84f), Vector2.zero, Vector2.zero);

        Button deletePlan = CreateButton("DeletePlanButton", header.transform,
            "删除此方案", new Color(0.22f, 0.23f, 0.26f, 1f));
        SetRect(deletePlan.GetComponent<RectTransform>(), new Vector2(0.79f, 0.16f),
            new Vector2(0.98f, 0.84f), Vector2.zero, Vector2.zero);

        GameObject scrollObject = CreateUI("WeaponScrollRect", page.transform);
        RectTransform scrollRectTransform = scrollObject.GetComponent<RectTransform>();
        SetRect(scrollRectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f),
            new Vector2(16f, 96f), new Vector2(-16f, -132f));
        RoundedRectGraphic scrollBackground = scrollObject.AddComponent<RoundedRectGraphic>();
        scrollBackground.color = Panel;
        scrollBackground.Radius = 20f;
        ScrollRect scroll = scrollObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Elastic;
        scroll.elasticity = 0.12f;
        scroll.inertia = true;
        scroll.decelerationRate = 0.12f;
        scroll.scrollSensitivity = 34f;

        GameObject viewport = CreateUI("Viewport", scrollObject.transform);
        Stretch(viewport.GetComponent<RectTransform>(), 12f, 12f, 12f, 12f);
        Image viewportImage = viewport.AddComponent<Image>();
        viewportImage.color = new Color(0f, 0f, 0f, 0.001f);
        viewport.AddComponent<RectMask2D>();

        GameObject content = CreateUI("Content", viewport.transform);
        RectTransform contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = new Vector2(0f, 1020f);
        VerticalLayoutGroup vertical = content.AddComponent<VerticalLayoutGroup>();
        vertical.padding = new RectOffset(14, 14, 14, 14);
        vertical.spacing = 12f;
        vertical.childAlignment = TextAnchor.UpperCenter;
        vertical.childControlHeight = true;
        vertical.childControlWidth = true;
        vertical.childForceExpandHeight = false;
        vertical.childForceExpandWidth = true;
        ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewport.GetComponent<RectTransform>();
        scroll.content = contentRect;

        Section pistol = CreateSection("PistolSection", content.transform, "手枪", BombShopColumn.Pistol);
        Section light = CreateSection("LightSection", content.transform, "轻型武器", BombShopColumn.Light);
        Section medium = CreateSection("MediumSection", content.transform, "中型武器 / 长枪", BombShopColumn.Medium);
        Section heavy = CreateSection("HeavySection", content.transform, "重型武器", BombShopColumn.Heavy);

        GameObject footer = CreateUI("Footer", page.transform);
        SetRect(footer.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f),
            new Vector2(16f, 24f), new Vector2(-16f, 82f));
        Button save = CreateButton("SaveButton", footer.transform, "保存",
            new Color(0.87f, 0.68f, 0.09f, 1f));
        SetRect(save.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0.18f, 1f),
            Vector2.zero, Vector2.zero);
        Button close = CreateButton("CloseButton", footer.transform, "关闭", Soft);
        SetRect(close.GetComponent<RectTransform>(), new Vector2(0.82f, 0f), new Vector2(1f, 1f),
            Vector2.zero, Vector2.zero);
        TMP_Text status = CreateText("StatusText", footer.transform, string.Empty, 25,
            TextAlignmentOptions.Center);
        status.color = new Color(0.92f, 0.78f, 0.25f, 1f);
        SetRect(status.rectTransform, new Vector2(0.2f, 0f), new Vector2(0.8f, 1f),
            Vector2.zero, Vector2.zero);

        SerializedObject serialized = new SerializedObject(view);
        SetObject(serialized, "_presentation", root.GetComponent<TabletPresentation>());
        SetObject(serialized, "_titleText", title);
        SetObject(serialized, "_modeSwitchButton", modeButton);
        SetObject(serialized, "_modeSwitchBackground", modeButton.targetGraphic);
        SetObject(serialized, "_modeSwitchText", modeButton.GetComponentInChildren<TMP_Text>());
        SetObject(serialized, "_planDropdown", dropdown);
        SetObject(serialized, "_deletePlanButton", deletePlan);
        SetObject(serialized, "_lightSection", light.Root);
        SetObject(serialized, "_mediumSection", medium.Root);
        SetObject(serialized, "_heavySection", heavy.Root);
        SetObject(serialized, "_pistolSectionTitle", pistol.Title);
        SetObject(serialized, "_lightSectionTitle", light.Title);
        SetObject(serialized, "_mediumSectionTitle", medium.Title);
        SetObject(serialized, "_heavySectionTitle", heavy.Title);
        SetArray(serialized, "_pistolCards", pistol.Cards);
        SetArray(serialized, "_lightCards", light.Cards);
        SetArray(serialized, "_mediumCards", medium.Cards);
        SetArray(serialized, "_heavyCards", heavy.Cards);
        SetObject(serialized, "_saveButton", save);
        SetObject(serialized, "_closeButton", close);
        SetObject(serialized, "_statusText", status);
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Section CreateSection(
        string name,
        Transform parent,
        string titleValue,
        BombShopColumn column)
    {
        GameObject root = CreateUI(name, parent);
        LayoutElement rootLayout = root.AddComponent<LayoutElement>();
        rootLayout.preferredHeight = 224f;
        RoundedRectGraphic background = root.AddComponent<RoundedRectGraphic>();
        background.color = new Color(0.095f, 0.1f, 0.115f, 0.98f);
        background.Radius = 16f;
        TMP_Text title = CreateText("SectionTitle", root.transform, titleValue, 24,
            TextAlignmentOptions.Left);
        SetRect(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -40f), new Vector2(-18f, 0f));

        GameObject gridObject = CreateUI("Grid", root.transform);
        SetRect(gridObject.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 1f),
            new Vector2(14f, 12f), new Vector2(-14f, -48f));
        GridLayoutGroup grid = gridObject.AddComponent<GridLayoutGroup>();
        grid.padding = new RectOffset(2, 2, 2, 2);
        grid.spacing = new Vector2(9f, 8f);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 3;
        grid.cellSize = new Vector2(392f, 76f);
        grid.childAlignment = TextAnchor.UpperCenter;

        List<LoadoutWeaponCardView> cards = new List<LoadoutWeaponCardView>();
        for (int i = 0; i < CardsPerColumn; i++)
        {
            cards.Add(CreateCard(gridObject.transform, name + "Card" + (i + 1), column));
        }
        return new Section(root, title, cards.ToArray());
    }

    private static LoadoutWeaponCardView CreateCard(
        Transform parent,
        string name,
        BombShopColumn column)
    {
        GameObject root = CreateUI(name, parent);
        Image background = root.AddComponent<Image>();
        background.color = new Color(0.055f, 0.06f, 0.07f, 0.96f);
        Outline outline = root.AddComponent<Outline>();
        outline.effectColor = new Color(1f, 1f, 1f, 0.62f);
        outline.effectDistance = new Vector2(2f, -2f);
        outline.enabled = false;

        GameObject silhouetteObject = CreateUI("Silhouette", root.transform);
        Image silhouette = silhouetteObject.AddComponent<Image>();
        silhouette.color = Color.white;
        silhouette.preserveAspect = true;
        silhouette.raycastTarget = false;
        SetRect(silhouette.rectTransform, new Vector2(0f, 0f), new Vector2(0.34f, 1f),
            new Vector2(8f, 7f), new Vector2(-4f, -7f));

        TMP_Text label = CreateText("Name", root.transform, name, 18,
            TextAlignmentOptions.MidlineLeft);
        label.enableAutoSizing = true;
        label.fontSizeMin = 13f;
        label.fontSizeMax = 18f;
        label.overflowMode = TextOverflowModes.Ellipsis;
        SetRect(label.rectTransform, new Vector2(0.35f, 0f), new Vector2(1f, 1f),
            new Vector2(7f, 3f), new Vector2(-9f, -3f));

        LoadoutWeaponCardView card = root.AddComponent<LoadoutWeaponCardView>();
        SerializedObject serialized = new SerializedObject(card);
        SetObject(serialized, "_background", background);
        SetObject(serialized, "_silhouette", silhouette);
        SetObject(serialized, "_nameText", label);
        SetObject(serialized, "_highlightOutline", outline);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return card;
    }

    private static TMP_Dropdown CreateDropdown(string name, Transform parent)
    {
        GameObject root = CreateUI(name, parent);
        RoundedRectGraphic image = root.AddComponent<RoundedRectGraphic>();
        image.color = new Color(0.94f, 0.94f, 0.94f, 1f);
        image.Radius = 9f;
        TMP_Dropdown dropdown = root.AddComponent<TMP_Dropdown>();
        ColorBlock colors = dropdown.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.78f, 0.8f, 0.84f, 1f);
        dropdown.colors = colors;

        TMP_Text label = CreateText("Label", root.transform, "方案1", 22,
            TextAlignmentOptions.MidlineLeft);
        label.color = Color.black;
        SetRect(label.rectTransform, Vector2.zero, Vector2.one,
            new Vector2(18f, 0f), new Vector2(-45f, 0f));
        TMP_Text arrow = CreateText("Arrow", root.transform, "▼", 20,
            TextAlignmentOptions.Center);
        arrow.color = Color.black;
        SetRect(arrow.rectTransform, new Vector2(1f, 0f), Vector2.one,
            new Vector2(-40f, 0f), new Vector2(0f, 0f));

        GameObject template = CreateUI("Template", root.transform);
        Image templateImage = template.AddComponent<Image>();
        templateImage.color = new Color(0.92f, 0.92f, 0.92f, 1f);
        ScrollRect scroll = template.AddComponent<ScrollRect>();
        SetRect(template.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f),
            new Vector2(0f, -230f), new Vector2(0f, 220f));

        GameObject viewport = CreateUI("Viewport", template.transform);
        Stretch(viewport.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);
        viewport.AddComponent<RectMask2D>();
        GameObject content = CreateUI("Content", viewport.transform);
        RectTransform contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.sizeDelta = new Vector2(0f, 42f);

        GameObject item = CreateUI("Item", content.transform);
        Toggle toggle = item.AddComponent<Toggle>();
        Image itemBackground = item.AddComponent<Image>();
        itemBackground.color = new Color(0.85f, 0.85f, 0.85f, 1f);
        RectTransform itemRect = item.GetComponent<RectTransform>();
        itemRect.anchorMin = new Vector2(0f, 0.5f);
        itemRect.anchorMax = new Vector2(1f, 0.5f);
        itemRect.sizeDelta = new Vector2(0f, 42f);
        TMP_Text itemLabel = CreateText("Item Label", item.transform, "方案", 20,
            TextAlignmentOptions.MidlineLeft);
        itemLabel.color = Color.black;
        Stretch(itemLabel.rectTransform, 12f, 4f, 4f, 4f);
        toggle.targetGraphic = itemBackground;
        scroll.viewport = viewport.GetComponent<RectTransform>();
        scroll.content = contentRect;
        dropdown.targetGraphic = image;
        dropdown.captionText = label;
        dropdown.itemText = itemLabel;
        dropdown.template = template.GetComponent<RectTransform>();
        template.SetActive(false);
        return dropdown;
    }

    private static Button CreateButton(
        string name,
        Transform parent,
        string labelValue,
        Color normalColor)
    {
        GameObject root = CreateUI(name, parent);
        RoundedRectGraphic image = root.AddComponent<RoundedRectGraphic>();
        image.color = normalColor;
        image.Radius = 10f;
        Button button = root.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.22f, 1.22f, 1.22f, 1f);
        colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
        colors.selectedColor = Color.white;
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        TMP_Text label = CreateText("Label", root.transform, labelValue, 24,
            TextAlignmentOptions.Center);
        Stretch(label.rectTransform, 6f, 6f, 4f, 4f);
        return button;
    }

    private static TMP_Text CreateText(
        string name,
        Transform parent,
        string value,
        float fontSize,
        TextAlignmentOptions alignment)
    {
        GameObject root = CreateUI(name, parent);
        TextMeshProUGUI text = root.AddComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = fontSize;
        text.font = _font;
        text.color = Color.white;
        text.alignment = alignment;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        return text;
    }

    private static GameObject CreateUI(string name, Transform parent)
    {
        GameObject result = new GameObject(name, typeof(RectTransform));
        result.transform.SetParent(parent, false);
        return result;
    }

    private static void SetRect(
        RectTransform rect,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 offsetMin,
        Vector2 offsetMax)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    private static void Stretch(
        RectTransform rect,
        float left,
        float right,
        float bottom,
        float top)
    {
        SetRect(rect, Vector2.zero, Vector2.one,
            new Vector2(left, bottom), new Vector2(-right, -top));
    }

    private static Transform FindChild(Transform root, string name)
    {
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i].name == name)
            {
                return children[i];
            }
        }
        return null;
    }

    private static void ConfigureTabletGeometry(GameObject root)
    {
        RectTransform motionRoot = FindChild(root.transform, "TabletMotionRoot") as RectTransform;
        if (motionRoot)
        {
            motionRoot.anchorMin = new Vector2(0.5f, 0.5f);
            motionRoot.anchorMax = new Vector2(0.5f, 0.5f);
            motionRoot.pivot = new Vector2(0.5f, 0.5f);
            motionRoot.anchoredPosition = Vector2.zero;
            motionRoot.sizeDelta = new Vector2(1698f, 1104f);
        }
        RectTransform screenMask = FindChild(root.transform, "ScreenMask") as RectTransform;
        if (screenMask)
        {
            screenMask.anchorMin = new Vector2(0.5f, 0.5f);
            screenMask.anchorMax = new Vector2(0.5f, 0.5f);
            screenMask.pivot = new Vector2(0.5f, 0.5f);
            screenMask.anchoredPosition = new Vector2(0f, -2f);
            screenMask.sizeDelta = new Vector2(1374f, 770f);
        }
    }

    private static void ClearChildren(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            UnityEngine.Object.DestroyImmediate(parent.GetChild(i).gameObject);
        }
    }

    private static void SetObject(SerializedObject serialized, string name, UnityEngine.Object value)
    {
        serialized.FindProperty(name).objectReferenceValue = value;
    }

    private static void SetArray(
        SerializedObject serialized,
        string name,
        LoadoutWeaponCardView[] values)
    {
        SerializedProperty property = serialized.FindProperty(name);
        property.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }

    private static void EnsureDirectory(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
        {
            return;
        }
        string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
        string name = System.IO.Path.GetFileName(path);
        if (!string.IsNullOrWhiteSpace(parent))
        {
            EnsureDirectory(parent);
            AssetDatabase.CreateFolder(parent, name);
        }
    }

    private readonly struct Section
    {
        public readonly GameObject Root;
        public readonly TMP_Text Title;
        public readonly LoadoutWeaponCardView[] Cards;

        public Section(GameObject root, TMP_Text title, LoadoutWeaponCardView[] cards)
        {
            Root = root;
            Title = title;
            Cards = cards;
        }
    }
}
