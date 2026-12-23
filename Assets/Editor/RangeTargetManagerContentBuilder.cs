using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[InitializeOnLoad]
public static class RangeTargetManagerContentBuilder
{
    private const string UiFolder = "Assets/Prefabs/UI/RangeTargetManager";
    private const string PanelPath = UiFolder + "/RangeTargetManagerPanel.prefab";
    private const string ItemPath = UiFolder + "/RangeTargetManagerItem.prefab";
    private const string TargetPath = "Assets/Prefabs/Gameplay/RangeTarget.prefab";
    private const string SourceTargetPath =
        "Assets/Resource/Maps/LowPolyFPS4/Prefabs/Props/ShootingTarget_01.prefab";
    private const string SilhouettePath =
        "Assets/Resource/UI/RangeTargetManager/Sil_TargetRound.png";
    private const string TabletFramePath =
        "Assets/Resource/UI/Interaction/Tablet_Civilian.png";

    static RangeTargetManagerContentBuilder()
    {
        EditorApplication.delayCall += BuildMissingContent;
    }

    [MenuItem("GunDemo/靶场/重新生成靶子管理内容")]
    public static void Rebuild()
    {
        Build(true);
    }

    private static void BuildMissingContent()
    {
        if (!AssetDatabase.LoadAssetAtPath<GameObject>(PanelPath) ||
            !AssetDatabase.LoadAssetAtPath<GameObject>(TargetPath))
            Build(false);
    }

    private static void Build(bool force)
    {
        Directory.CreateDirectory(UiFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(TargetPath));
        ConfigureSilhouette();
        GameObject target = BuildTarget(force);
        RangeTargetManagerItem item = BuildItem(force);
        RangeTargetManagerPanel panel = BuildPanel(item, force);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        TryConfigureOpenScene(target, panel);
    }

    private static void ConfigureSilhouette()
    {
        AssetDatabase.ImportAsset(SilhouettePath, ImportAssetOptions.ForceUpdate);
        TextureImporter importer = AssetImporter.GetAtPath(SilhouettePath) as TextureImporter;
        if (!importer) return;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.SaveAndReimport();
    }

    private static GameObject BuildTarget(bool force)
    {
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(TargetPath);
        if (existing) return existing;
        GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(SourceTargetPath);
        if (!source) return null;
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
        instance.name = "RangeTarget";
        if (!instance.GetComponent<RangeTargetCtrl>()) instance.AddComponent<RangeTargetCtrl>();
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, TargetPath);
        Object.DestroyImmediate(instance);
        return prefab;
    }

    private static RangeTargetManagerItem BuildItem(bool force)
    {
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(ItemPath);
        if (existing && !force) return existing.GetComponent<RangeTargetManagerItem>();
        GameObject root = UiObject("TargetCard", typeof(RoundedRectGraphic),
            typeof(LayoutElement), typeof(RangeTargetManagerItem),
            typeof(RangeTargetHoverVisual));
        root.GetComponent<RoundedRectGraphic>().color = new Color32(24, 24, 26, 255);
        root.GetComponent<RoundedRectGraphic>().Radius = 8f;
        LayoutElement layout = root.GetComponent<LayoutElement>();
        layout.preferredWidth = 300f;
        layout.preferredHeight = 112f;
        Image silhouette = UiObject("Silhouette", typeof(Image)).GetComponent<Image>();
        silhouette.transform.SetParent(root.transform, false);
        silhouette.color = new Color32(224, 224, 226, 255);
        SetRect((RectTransform)silhouette.transform, new Vector2(0f, 0f),
            new Vector2(0f, 1f), new Vector2(12f, 10f), new Vector2(104f, -10f));
        TextMeshProUGUI name = Text("TargetName", "训练标靶1", 24f, TextAlignmentOptions.MidlineLeft);
        name.transform.SetParent(root.transform, false);
        SetRect(name.rectTransform, new Vector2(0f, 0f), Vector2.one,
            new Vector2(128f, 10f), new Vector2(-12f, -10f));
        SerializedObject so = new SerializedObject(root.GetComponent<RangeTargetManagerItem>());
        so.FindProperty("_silhouette").objectReferenceValue = silhouette;
        so.FindProperty("_nameText").objectReferenceValue = name;
        so.ApplyModifiedPropertiesWithoutUndo();
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, ItemPath);
        Object.DestroyImmediate(root);
        return prefab.GetComponent<RangeTargetManagerItem>();
    }

    private static RangeTargetManagerPanel BuildPanel(RangeTargetManagerItem item, bool force)
    {
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(PanelPath);
        if (existing && !force) return existing.GetComponent<RangeTargetManagerPanel>();
        GameObject root = UiObject("RangeTargetManagerPanel", typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup),
            typeof(RangeTargetManagerPanel));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 600;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        Image backdrop = UiObject("Backdrop", typeof(Image)).GetComponent<Image>();
        backdrop.transform.SetParent(root.transform, false);
        backdrop.color = new Color(0f, 0f, 0f, 0.72f);
        Stretch((RectTransform)backdrop.transform, 0f);

        Image tabletFrame = UiObject("TabletMotionRoot", typeof(Image)).GetComponent<Image>();
        RectTransform motionRoot = tabletFrame.rectTransform;
        motionRoot.SetParent(root.transform, false);
        motionRoot.anchorMin = motionRoot.anchorMax = motionRoot.pivot = new Vector2(0.5f, 0.5f);
        motionRoot.anchoredPosition = Vector2.zero;
        motionRoot.sizeDelta = new Vector2(1698f, 1104f);
        tabletFrame.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(TabletFramePath);
        tabletFrame.preserveAspect = true;
        tabletFrame.raycastTarget = false;

        Image screenBackground = UiObject("TabletScreen", typeof(Image), typeof(RectMask2D))
            .GetComponent<Image>();
        RectTransform screen = screenBackground.rectTransform;
        screen.SetParent(motionRoot, false);
        screen.anchorMin = screen.anchorMax = screen.pivot = new Vector2(0.5f, 0.5f);
        screen.anchoredPosition = new Vector2(0f, -2f);
        screen.sizeDelta = new Vector2(1374f, 770f);
        screenBackground.color = new Color32(12, 12, 13, 255);

        GameObject loading = BuildLoading(screen);
        GameObject list = BuildList(screen, item, out RectTransform grid,
            out Button add, out Button close, out RectTransform context,
            out Button editContext, out Button deleteContext);
        GameObject editor = BuildEditor(screen, out TMP_InputField name,
            out TMP_InputField health, out Slider placement, out TMP_Text placementValue,
            out TMP_Dropdown mode, out GameObject movementFields, out Toggle wander,
            out Toggle reverseOnObstacle,
            out Slider moveDistance, out TMP_Text moveDistanceValue,
            out TMP_InputField moveSpeed,
            out TMP_InputField fallAngle, out TMP_InputField fallTime,
            out TMP_InputField deathTime, out TMP_InputField standTime,
            out Button save, out Button cancel);

        SerializedObject so = new SerializedObject(root.GetComponent<RangeTargetManagerPanel>());
        Set(so, "_canvasGroup", root.GetComponent<CanvasGroup>());
        Set(so, "_motionRoot", motionRoot);
        Set(so, "_loadingPage", loading);
        Set(so, "_loadingImage", loading.GetComponentInChildren<Image>(true));
        CopyLoadingFrames(so.FindProperty("_loadingFrames"));
        Set(so, "_listPage", list); Set(so, "_editPage", editor);
        Set(so, "_gridRoot", grid); Set(so, "_itemPrefab", item);
        Set(so, "_targetSilhouette", AssetDatabase.LoadAssetAtPath<Sprite>(SilhouettePath));
        Set(so, "_addButton", add); Set(so, "_closeButton", close);
        Set(so, "_contextMenu", context); Set(so, "_contextEditButton", editContext);
        Set(so, "_contextDeleteButton", deleteContext);
        Set(so, "_nameInput", name); Set(so, "_healthInput", health);
        Set(so, "_placementSlider", placement); Set(so, "_placementValueText", placementValue);
        Set(so, "_moveModeDropdown", mode); Set(so, "_movementFields", movementFields);
        Set(so, "_autoWanderToggle", wander);
        Set(so, "_reverseOnObstacleToggle", reverseOnObstacle);
        Set(so, "_moveDistanceSlider", moveDistance);
        Set(so, "_moveDistanceValueText", moveDistanceValue);
        Set(so, "_moveSpeedInput", moveSpeed); Set(so, "_fallAngleInput", fallAngle);
        Set(so, "_fallDurationInput", fallTime); Set(so, "_deathDurationInput", deathTime);
        Set(so, "_standUpDurationInput", standTime); Set(so, "_saveButton", save);
        Set(so, "_cancelButton", cancel);
        so.ApplyModifiedPropertiesWithoutUndo();
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PanelPath);
        Object.DestroyImmediate(root);
        return prefab.GetComponent<RangeTargetManagerPanel>();
    }

    private static GameObject BuildLoading(Transform parent)
    {
        GameObject page = UiObject("LoadingPage", typeof(RoundedRectGraphic), typeof(RectMask2D));
        page.transform.SetParent(parent, false); Stretch((RectTransform)page.transform, 18f);
        page.GetComponent<RoundedRectGraphic>().color = new Color32(10, 10, 11, 255);
        Image image = UiObject("LoadingAnimation", typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(page.transform, false);
        Stretch(image.rectTransform, 0f);
        image.preserveAspect = true;
        image.raycastTarget = false;
        return page;
    }

    private static GameObject BuildList(Transform parent, RangeTargetManagerItem item,
        out RectTransform grid, out Button add, out Button close,
        out RectTransform context, out Button editContext, out Button deleteContext)
    {
        GameObject page = UiObject("ListPage"); page.transform.SetParent(parent, false);
        Stretch((RectTransform)page.transform, 24f);
        TextMeshProUGUI title = Text("Title", "靶场管理", 46f, TextAlignmentOptions.MidlineLeft);
        title.fontStyle = FontStyles.Bold; title.transform.SetParent(page.transform, false);
        SetRect(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(22f, -88f), new Vector2(-340f, -12f));
        add = ButtonObject("AddTarget", "新增靶子", new Color32(58, 58, 62, 255));
        add.transform.SetParent(page.transform, false);
        SetRect((RectTransform)add.transform, new Vector2(1f, 1f), Vector2.one,
            new Vector2(-316f, -82f), new Vector2(-150f, -18f));
        close = ButtonObject("Close", "关闭", new Color32(42, 42, 45, 255));
        close.transform.SetParent(page.transform, false);
        SetRect((RectTransform)close.transform, Vector2.one, Vector2.one,
            new Vector2(-136f, -82f), new Vector2(-16f, -18f));

        GameObject scroll = UiObject("TargetScroll", typeof(ScrollRect), typeof(RoundedRectGraphic));
        scroll.transform.SetParent(page.transform, false);
        SetRect((RectTransform)scroll.transform, Vector2.zero, Vector2.one,
            new Vector2(8f, 12f), new Vector2(-8f, -104f));
        scroll.GetComponent<RoundedRectGraphic>().color = new Color32(15, 15, 16, 255);
        GameObject viewport = UiObject("Viewport", typeof(Image), typeof(Mask));
        viewport.transform.SetParent(scroll.transform, false); Stretch((RectTransform)viewport.transform, 12f);
        viewport.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
        viewport.GetComponent<Mask>().showMaskGraphic = false;
        GameObject content = UiObject("Grid", typeof(GridLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);
        grid = (RectTransform)content.transform;
        grid.anchorMin = new Vector2(0f, 1f); grid.anchorMax = new Vector2(1f, 1f);
        grid.pivot = new Vector2(0.5f, 1f); grid.sizeDelta = Vector2.zero;
        GridLayoutGroup layout = content.GetComponent<GridLayoutGroup>();
        layout.cellSize = new Vector2(310f, 112f); layout.spacing = new Vector2(14f, 14f);
        layout.padding = new RectOffset(12, 12, 12, 12);
        layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount; layout.constraintCount = 3;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        ScrollRect sr = scroll.GetComponent<ScrollRect>(); sr.viewport = (RectTransform)viewport.transform;
        sr.content = grid; sr.horizontal = false;

        context = UiObject("ContextMenu", typeof(RoundedRectGraphic), typeof(VerticalLayoutGroup))
            .transform as RectTransform;
        context.SetParent(page.transform, false); context.sizeDelta = new Vector2(190f, 116f);
        context.GetComponent<RoundedRectGraphic>().color = new Color32(28, 28, 30, 255);
        context.GetComponent<RoundedRectGraphic>().Radius = 8f;
        VerticalLayoutGroup menuLayout = context.GetComponent<VerticalLayoutGroup>();
        menuLayout.padding = new RectOffset(8, 8, 8, 8); menuLayout.spacing = 6f;
        editContext = ButtonObject("Edit", "编辑", new Color32(54, 54, 58, 255));
        editContext.transform.SetParent(context, false);
        deleteContext = ButtonObject("Delete", "删除", new Color32(76, 50, 53, 255));
        deleteContext.transform.SetParent(context, false);
        return page;
    }

    private static GameObject BuildEditor(Transform parent,
        out TMP_InputField name, out TMP_InputField health, out Slider placement,
        out TMP_Text placementValue, out TMP_Dropdown mode, out GameObject movementFields,
        out Toggle wander, out Toggle reverseOnObstacle,
        out Slider moveDistance, out TMP_Text moveDistanceValue,
        out TMP_InputField moveSpeed,
        out TMP_InputField fallAngle, out TMP_InputField fallTime, out TMP_InputField deathTime,
        out TMP_InputField standTime, out Button save, out Button cancel)
    {
        GameObject page = UiObject("EditPage"); page.transform.SetParent(parent, false);
        Stretch((RectTransform)page.transform, 24f);
        TextMeshProUGUI title = Text("Title", "编辑训练标靶", 40f, TextAlignmentOptions.MidlineLeft);
        title.fontStyle = FontStyles.Bold; title.transform.SetParent(page.transform, false);
        SetRect(title.rectTransform, new Vector2(0f, 1f), Vector2.one,
            new Vector2(18f, -82f), new Vector2(-18f, -14f));
        GameObject scroll = UiObject("EditorScroll", typeof(ScrollRect));
        scroll.transform.SetParent(page.transform, false);
        SetRect((RectTransform)scroll.transform, Vector2.zero, Vector2.one,
            new Vector2(8f, 94f), new Vector2(-8f, -94f));
        GameObject viewport = UiObject("Viewport", typeof(Image), typeof(Mask));
        viewport.transform.SetParent(scroll.transform, false); Stretch((RectTransform)viewport.transform, 0f);
        viewport.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
        viewport.GetComponent<Mask>().showMaskGraphic = false;
        GameObject content = UiObject("Columns", typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);
        RectTransform contentRect = (RectTransform)content.transform;
        contentRect.anchorMin = new Vector2(0f, 1f); contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f); contentRect.sizeDelta = Vector2.zero;
        HorizontalLayoutGroup columns = content.GetComponent<HorizontalLayoutGroup>();
        columns.padding = new RectOffset(12, 12, 12, 12); columns.spacing = 14f;
        columns.childAlignment = TextAnchor.UpperLeft;
        columns.childControlWidth = true; columns.childForceExpandWidth = true;
        columns.childControlHeight = true; columns.childForceExpandHeight = false;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        ScrollRect sr = scroll.GetComponent<ScrollRect>(); sr.viewport = (RectTransform)viewport.transform;
        sr.content = contentRect; sr.horizontal = false;

        Transform leftColumn = EditorColumn(content.transform, "LeftColumn");
        Transform rightColumn = EditorColumn(content.transform, "RightColumn");

        Transform basic = Section(leftColumn, "基础信息");
        name = InputRow(basic, "靶子名称", "例如：训练标靶1");
        health = InputRow(basic, "生命值", "100");
        Transform death = Section(leftColumn, "倒下与复位");
        fallAngle = InputRow(death, "后倒角度", "90°");
        fallTime = InputRow(death, "倒下耗时", "秒");
        deathTime = InputRow(death, "倒地停留", "秒");
        standTime = InputRow(death, "回正耗时", "秒");

        Transform placementSection = Section(rightColumn, "放置位置");
        placement = SliderRow(placementSection, "放置距离", out placementValue);
        GameObject movementSection = UiObject("MovementSection", typeof(RoundedRectGraphic),
            typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        movementSection.transform.SetParent(rightColumn, false);
        StyleSection(movementSection); AddSectionTitle(movementSection.transform, "移动设置");
        mode = DropdownRow(movementSection.transform, "移动方式",
            new[] { "固定不动", "左右移动", "前后移动" });
        movementFields = UiObject("MovementParameters", typeof(VerticalLayoutGroup),
            typeof(ContentSizeFitter));
        movementFields.transform.SetParent(movementSection.transform, false);
        VerticalLayoutGroup movementLayout = movementFields.GetComponent<VerticalLayoutGroup>();
        movementLayout.spacing = 10f;
        movementLayout.childControlWidth = true;
        movementLayout.childForceExpandWidth = true;
        movementLayout.childControlHeight = true;
        movementLayout.childForceExpandHeight = false;
        movementFields.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        wander = ToggleRow(movementFields.transform, "自动往返游荡");
        reverseOnObstacle = ToggleRow(movementFields.transform, "碰到障碍自动返回");
        moveDistance = SliderRow(movementFields.transform, "游荡距离", out moveDistanceValue);
        moveSpeed = InputRow(movementFields.transform, "移动速度", "米/秒");

        save = ButtonObject("Save", "保存", new Color32(58, 58, 62, 255));
        save.transform.SetParent(page.transform, false);
        SetRect((RectTransform)save.transform, new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-330f, 16f), new Vector2(-174f, 76f));
        cancel = ButtonObject("Cancel", "取消", new Color32(42, 42, 45, 255));
        cancel.transform.SetParent(page.transform, false);
        SetRect((RectTransform)cancel.transform, new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-158f, 16f), new Vector2(-18f, 76f));
        return page;
    }

    private static Transform Section(Transform parent, string title)
    {
        GameObject section = UiObject(title + "Section", typeof(RoundedRectGraphic),
            typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        section.transform.SetParent(parent, false); StyleSection(section);
        AddSectionTitle(section.transform, title); return section.transform;
    }

    private static Transform EditorColumn(Transform parent, string name)
    {
        GameObject column = UiObject(name, typeof(VerticalLayoutGroup),
            typeof(ContentSizeFitter), typeof(LayoutElement));
        column.transform.SetParent(parent, false);
        VerticalLayoutGroup layout = column.GetComponent<VerticalLayoutGroup>();
        layout.spacing = 12f;
        layout.childControlWidth = true;
        layout.childForceExpandWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandHeight = false;
        column.GetComponent<ContentSizeFitter>().verticalFit =
            ContentSizeFitter.FitMode.PreferredSize;
        LayoutElement element = column.GetComponent<LayoutElement>();
        element.flexibleWidth = 1f;
        element.minWidth = 480f;
        return column.transform;
    }

    private static void StyleSection(GameObject section)
    {
        RoundedRectGraphic graphic = section.GetComponent<RoundedRectGraphic>();
        graphic.color = new Color32(25, 25, 27, 255); graphic.Radius = 8f;
        VerticalLayoutGroup layout = section.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(16, 16, 12, 14); layout.spacing = 8f;
        layout.childControlWidth = true;
        layout.childForceExpandWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandHeight = false;
        section.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
    }

    private static void AddSectionTitle(Transform parent, string title)
    {
        TextMeshProUGUI text = Text("SectionTitle", title, 22f, TextAlignmentOptions.MidlineLeft);
        text.fontStyle = FontStyles.Bold; text.transform.SetParent(parent, false);
        text.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;
    }

    private static TMP_InputField InputRow(Transform parent, string label, string placeholder)
    {
        GameObject row = UiObject(label + "Row", typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(parent, false); row.GetComponent<LayoutElement>().preferredHeight = 46f;
        HorizontalLayoutGroup rowLayout = row.GetComponent<HorizontalLayoutGroup>();
        rowLayout.spacing = 12f; rowLayout.childAlignment = TextAnchor.MiddleLeft;
        TextMeshProUGUI labelText = Text("Label", label, 18f, TextAlignmentOptions.MidlineLeft);
        labelText.transform.SetParent(row.transform, false);
        labelText.gameObject.AddComponent<LayoutElement>().preferredWidth = 150f;
        TMP_InputField input = CreateInput(placeholder); input.transform.SetParent(row.transform, false);
        LayoutElement inputLayout = input.gameObject.AddComponent<LayoutElement>();
        inputLayout.flexibleWidth = 1f; inputLayout.minWidth = 180f;
        return input;
    }

    private static TMP_Dropdown DropdownRow(Transform parent, string label, string[] options)
    {
        GameObject row = UiObject(label + "Row", typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(parent, false); row.GetComponent<LayoutElement>().preferredHeight = 46f;
        HorizontalLayoutGroup rowLayout = row.GetComponent<HorizontalLayoutGroup>();
        rowLayout.spacing = 12f; rowLayout.childAlignment = TextAnchor.MiddleLeft;
        TextMeshProUGUI labelText = Text("Label", label, 18f, TextAlignmentOptions.MidlineLeft);
        labelText.transform.SetParent(row.transform, false);
        labelText.gameObject.AddComponent<LayoutElement>().preferredWidth = 150f;
        GameObject dropdownObject = TMP_DefaultControls.CreateDropdown(new TMP_DefaultControls.Resources());
        dropdownObject.name = "Value"; dropdownObject.transform.SetParent(row.transform, false);
        LayoutElement dropdownLayout = dropdownObject.AddComponent<LayoutElement>();
        dropdownLayout.flexibleWidth = 1f; dropdownLayout.minWidth = 180f;
        TMP_Dropdown dropdown = dropdownObject.GetComponent<TMP_Dropdown>();
        dropdown.ClearOptions(); dropdown.AddOptions(new System.Collections.Generic.List<string>(options));
        StyleSelectable(dropdownObject, dropdown.captionText, null);
        if (dropdown.itemText) dropdown.itemText.color = new Color32(240, 240, 242, 255);
        if (dropdown.template)
        {
            Image templateBackground = dropdown.template.GetComponent<Image>();
            if (templateBackground) templateBackground.color = new Color32(30, 30, 32, 255);
            Image[] templateImages = dropdown.template.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < templateImages.Length; i++)
            {
                Image image = templateImages[i];
                if (image.name == "Viewport")
                    image.color = new Color32(20, 20, 22, 255);
                else if (image.name == "Item Background")
                    image.color = Color.white;
                else if (image.name == "Scrollbar")
                    image.color = new Color32(30, 30, 32, 255);
                else if (image.name == "Handle")
                    image.color = new Color32(104, 104, 108, 255);
                else if (image.name == "Item Checkmark")
                    image.color = new Color32(224, 224, 228, 255);
            }

            Toggle itemToggle = dropdown.template.GetComponentInChildren<Toggle>(true);
            if (itemToggle)
            {
                ColorBlock itemColors = itemToggle.colors;
                itemColors.normalColor = new Color32(42, 42, 45, 255);
                itemColors.highlightedColor = new Color32(112, 112, 116, 255);
                itemColors.pressedColor = new Color32(82, 82, 86, 255);
                itemColors.selectedColor = new Color32(96, 96, 100, 255);
                itemToggle.colors = itemColors;
            }
        }
        return dropdown;
    }

    private static Slider SliderRow(Transform parent, string label, out TMP_Text valueText)
    {
        GameObject row = UiObject(label + "Row", typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(parent, false);
        row.GetComponent<LayoutElement>().preferredHeight = 46f;
        HorizontalLayoutGroup rowLayout = row.GetComponent<HorizontalLayoutGroup>();
        rowLayout.spacing = 12f;
        rowLayout.childAlignment = TextAnchor.MiddleLeft;
        rowLayout.childControlHeight = true;
        rowLayout.childForceExpandHeight = false;

        TextMeshProUGUI labelText = Text("Label", label, 18f, TextAlignmentOptions.MidlineLeft);
        labelText.transform.SetParent(row.transform, false);
        labelText.gameObject.AddComponent<LayoutElement>().preferredWidth = 130f;

        GameObject sliderObject = UiObject("Value", typeof(Slider), typeof(LayoutElement));
        sliderObject.transform.SetParent(row.transform, false);
        LayoutElement sliderLayout = sliderObject.GetComponent<LayoutElement>();
        sliderLayout.flexibleWidth = 1f;
        sliderLayout.minWidth = 190f;
        sliderLayout.preferredHeight = 34f;

        Image track = UiObject("Track", typeof(Image)).GetComponent<Image>();
        track.transform.SetParent(sliderObject.transform, false);
        SetRect(track.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(8f, -4f), new Vector2(-8f, 4f));
        track.color = new Color32(52, 52, 55, 255);
        track.raycastTarget = false;

        RectTransform fillArea = (RectTransform)UiObject("Fill Area").transform;
        fillArea.SetParent(sliderObject.transform, false);
        SetRect(fillArea, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(8f, -4f), new Vector2(-8f, 4f));
        Image fill = UiObject("Fill", typeof(Image)).GetComponent<Image>();
        fill.transform.SetParent(fillArea, false);
        Stretch(fill.rectTransform, 0f);
        fill.color = new Color32(205, 205, 209, 255);
        fill.raycastTarget = false;

        RectTransform handleArea = (RectTransform)UiObject("Handle Slide Area").transform;
        handleArea.SetParent(sliderObject.transform, false);
        SetRect(handleArea, Vector2.zero, Vector2.one, new Vector2(8f, 0f), new Vector2(-8f, 0f));
        Image handle = UiObject("Handle", typeof(Image)).GetComponent<Image>();
        handle.transform.SetParent(handleArea, false);
        handle.rectTransform.sizeDelta = new Vector2(22f, 22f);
        handle.color = new Color32(232, 232, 235, 255);

        Slider slider = sliderObject.GetComponent<Slider>();
        slider.minValue = 0f;
        slider.maxValue = 100f;
        slider.wholeNumbers = true;
        slider.value = 50f;
        slider.direction = Slider.Direction.LeftToRight;
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        ColorBlock colors = slider.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color32(244, 244, 246, 255);
        colors.pressedColor = new Color32(205, 205, 209, 255);
        colors.selectedColor = new Color32(232, 232, 235, 255);
        slider.colors = colors;

        TextMeshProUGUI percentage = Text("Percentage", "50%", 18f, TextAlignmentOptions.MidlineRight);
        percentage.transform.SetParent(row.transform, false);
        LayoutElement percentageLayout = percentage.gameObject.AddComponent<LayoutElement>();
        percentageLayout.preferredWidth = 58f;
        valueText = percentage;
        return slider;
    }

    private static Toggle ToggleRow(Transform parent, string label)
    {
        GameObject row = UiObject(label + "Row", typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(parent, false); row.GetComponent<LayoutElement>().preferredHeight = 42f;
        HorizontalLayoutGroup rowLayout = row.GetComponent<HorizontalLayoutGroup>();
        rowLayout.spacing = 12f; rowLayout.childAlignment = TextAnchor.MiddleLeft;
        TextMeshProUGUI labelText = Text("Label", label, 18f, TextAlignmentOptions.MidlineLeft);
        labelText.transform.SetParent(row.transform, false);
        labelText.gameObject.AddComponent<LayoutElement>().preferredWidth = 150f;
        GameObject toggleObject = UiObject("Value", typeof(Toggle), typeof(LayoutElement));
        toggleObject.transform.SetParent(row.transform, false);
        toggleObject.GetComponent<LayoutElement>().preferredWidth = 54f;
        Image background = UiObject("Background", typeof(Image)).GetComponent<Image>();
        background.transform.SetParent(toggleObject.transform, false);
        SetRect(background.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(4f, -20f), new Vector2(44f, 20f));
        background.color = new Color32(52, 52, 55, 255);
        Image checkmark = UiObject("Checkmark", typeof(Image)).GetComponent<Image>();
        checkmark.transform.SetParent(background.transform, false);
        Stretch(checkmark.rectTransform, 8f);
        checkmark.color = new Color32(238, 238, 240, 255);
        Toggle toggle = toggleObject.GetComponent<Toggle>();
        toggle.targetGraphic = background;
        toggle.graphic = checkmark;
        toggle.isOn = true;
        return toggle;
    }

    private static TMP_InputField CreateInput(string placeholder)
    {
        GameObject go = TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
        go.name = "Value";
        TMP_InputField input = go.GetComponent<TMP_InputField>();
        if (input.placeholder is TMP_Text text) text.text = placeholder;
        StyleSelectable(go, input.textComponent, input.placeholder as TMP_Text);
        return input;
    }

    private static Button ButtonObject(string name, string label, Color color)
    {
        GameObject go = UiObject(name, typeof(RoundedRectGraphic), typeof(Button),
            typeof(LayoutElement), typeof(RangeTargetHoverVisual));
        RoundedRectGraphic graphic = go.GetComponent<RoundedRectGraphic>(); graphic.color = color; graphic.Radius = 7f;
        Button button = go.GetComponent<Button>();
        button.targetGraphic = graphic;
        button.transition = Selectable.Transition.None;
        TextMeshProUGUI text = Text("Label", label, 20f, TextAlignmentOptions.Center);
        if (color.grayscale > 0.65f) text.color = new Color32(18, 18, 20, 255);
        text.transform.SetParent(go.transform, false); Stretch(text.rectTransform, 4f);
        go.GetComponent<LayoutElement>().preferredHeight = 48f;
        return button;
    }

    private static void StyleSelectable(GameObject root, TMP_Text value, TMP_Text placeholder)
    {
        Image background = root.GetComponent<Image>();
        if (background) background.color = new Color32(38, 38, 41, 255);
        if (value) value.color = new Color32(240, 240, 242, 255);
        if (placeholder) placeholder.color = new Color32(142, 142, 146, 255);
        Selectable selectable = root.GetComponent<Selectable>();
        if (!selectable) return;
        ColorBlock colors = selectable.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color32(226, 226, 228, 255);
        colors.pressedColor = new Color32(196, 196, 200, 255);
        colors.selectedColor = new Color32(216, 216, 220, 255);
        selectable.colors = colors;
    }

    private static TextMeshProUGUI Text(string name, string value, float size, TextAlignmentOptions alignment)
    {
        GameObject go = UiObject(name, typeof(TextMeshProUGUI));
        TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
        text.text = value; text.fontSize = size; text.alignment = alignment; text.color = Color.white;
        return text;
    }

    private static GameObject UiObject(string name, params System.Type[] components)
    {
        GameObject gameObject = new GameObject(name, components.Length == 0
            ? new[] { typeof(RectTransform) }
            : BuildComponentList(components));
        if (gameObject.GetComponent<Graphic>() && !gameObject.GetComponent<CanvasRenderer>())
            gameObject.AddComponent<CanvasRenderer>();
        return gameObject;
    }

    private static System.Type[] BuildComponentList(System.Type[] components)
    {
        bool needsCanvasRenderer = false;
        bool hasCanvasRenderer = false;
        for (int i = 0; i < components.Length; i++)
        {
            needsCanvasRenderer |= typeof(Graphic).IsAssignableFrom(components[i]);
            hasCanvasRenderer |= components[i] == typeof(CanvasRenderer);
        }
        int prefixCount = needsCanvasRenderer && !hasCanvasRenderer ? 2 : 1;
        System.Type[] result = new System.Type[components.Length + prefixCount];
        result[0] = typeof(RectTransform);
        if (prefixCount == 2) result[1] = typeof(CanvasRenderer);
        components.CopyTo(result, prefixCount);
        return result;
    }

    private static void Stretch(RectTransform rect, float inset)
    {
        SetRect(rect, Vector2.zero, Vector2.one, new Vector2(inset, inset), new Vector2(-inset, -inset));
    }

    private static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = anchorMin; rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin; rect.offsetMax = offsetMax;
    }

    private static void Set(SerializedObject so, string field, Object value)
    {
        SerializedProperty property = so.FindProperty(field);
        if (property != null) property.objectReferenceValue = value;
    }

    private static void CopyLoadingFrames(SerializedProperty destination)
    {
        GameObject bombTablet = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Prefabs/UI/BombShop/BombShopTablet.prefab");
        BombShopTabletView view = bombTablet ? bombTablet.GetComponent<BombShopTabletView>() : null;
        if (!view || destination == null) return;
        SerializedProperty source = new SerializedObject(view).FindProperty("_loadingFrames");
        destination.arraySize = source.arraySize;
        for (int i = 0; i < source.arraySize; i++)
            destination.GetArrayElementAtIndex(i).objectReferenceValue =
                source.GetArrayElementAtIndex(i).objectReferenceValue;
    }

    private static void TryConfigureOpenScene(GameObject target, RangeTargetManagerPanel panel)
    {
        if (Application.isPlaying) return;
        RangeTargetManagerInteraction manager = Object.FindFirstObjectByType<RangeTargetManagerInteraction>();
        if (!manager || !target || !panel) return;
        SerializedObject so = new SerializedObject(manager);
        Set(so, "_targetPrefab", target); Set(so, "_panelPrefab", panel);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(manager);
    }
}
