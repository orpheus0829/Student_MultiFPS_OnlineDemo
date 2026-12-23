#if UNITY_EDITOR
using System;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class RoomPlayerUIInstaller
{
    private const string LobbyPlayerPath = "Assets/Prefabs/Characters/LobbyPlayer.prefab";
    private const string PlayerHudPath = "Assets/Prefabs/UI/PlayerHUD/PlayerHUD.prefab";
    private const string PrefabFolder = "Assets/Prefabs/UI/RoomPlayers";
    private const string MaterialFolder = "Assets/Materials/UI";
    private const string NameplatePath = PrefabFolder + "/RoomTeammateNameplate.prefab";
    private const string ImageMaterialPath = MaterialFolder + "/RoomTeammateOverlay.mat";
    private const string TextMaterialPath = MaterialFolder + "/RoomTeammateTextOverlay.mat";
    private const string FontPath = "Assets/Resource/Fonts/NotoSansSC/NotoSansSC SDF.asset";
    private const string C4IconPath = "Assets/Resource/UI/Combat/C4_Carrier.png";
    private const string HelmetSilhouettePath =
        "Assets/Resource/UI/Equipment/Sil_Helmet.png";
    private const string ArmorSilhouettePath =
        "Assets/Resource/UI/Equipment/Sil_PlateCarrier.png";
    private const string BlueAvatarPath =
        "Assets/Resource/UI/PlayerStatus/Avatar_Blue.png";
    private const string RedAvatarPath =
        "Assets/Resource/UI/PlayerStatus/Avatar_Red.png";

    [MenuItem("GunDemo/大厅/安装房间玩家与队友状态 UI")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("请先退出播放模式再安装房间玩家 UI。");

        EnsureFolder("Assets/Prefabs/UI", "RoomPlayers");
        EnsureFolder("Assets/Materials", "UI");
        ConfigureC4IconImporter();
        ConfigurePlayerStatusIconImporter(BlueAvatarPath);
        ConfigurePlayerStatusIconImporter(RedAvatarPath);
        Material imageMaterial = BuildImageMaterial();
        Material textMaterial = BuildTextMaterial();
        RoomTeammateNameplateView nameplate = BuildNameplate(imageMaterial, textMaterial);
        InstallLobbyPlayerIdentity();
        InstallHudController(nameplate);
        ScoreboardContentBuilder.Build();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("已安装房间玩家身份、房间人数计分板与可编辑的队友头顶状态 Prefab。");
    }

    private static Material BuildImageMaterial()
    {
        Shader shader = Shader.Find("GunDemo/UI/RoomTeammateOverlay");
        if (!shader) throw new InvalidOperationException("找不到队友 UI 置顶 Shader。");
        Material material = AssetDatabase.LoadAssetAtPath<Material>(ImageMaterialPath);
        if (!material)
        {
            material = new Material(shader) { name = "RoomTeammateOverlay" };
            AssetDatabase.CreateAsset(material, ImageMaterialPath);
        }
        else material.shader = shader;
        material.renderQueue = 5000;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Material BuildTextMaterial()
    {
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (!font) throw new InvalidOperationException("TMP 默认字体未配置。");
        Shader shader = Shader.Find("TextMeshPro/Distance Field Overlay");
        if (!shader) throw new InvalidOperationException("找不到 TMP Overlay Shader。");
        Material material = AssetDatabase.LoadAssetAtPath<Material>(TextMaterialPath);
        if (!material)
        {
            material = new Material(font.material) { name = "RoomTeammateTextOverlay" };
            AssetDatabase.CreateAsset(material, TextMaterialPath);
        }
        material.shader = shader;
        material.renderQueue = 5000;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static RoomTeammateNameplateView BuildNameplate(Material imageMaterial, Material textMaterial)
    {
        GameObject root = new GameObject(
            "RoomTeammateNameplate",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(RoomTeammateNameplateView));
        try
        {
            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 1000;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject contentObject = new GameObject("名牌内容", typeof(RectTransform));
            contentObject.transform.SetParent(root.transform, false);
            RectTransform content = contentObject.GetComponent<RectTransform>();
            content.anchorMin = content.anchorMax = new Vector2(0.5f, 0.5f);
            content.pivot = new Vector2(0.5f, 0f);
            content.sizeDelta = new Vector2(180f, 42f);

            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            TextMeshProUGUI name = CreateText(content, font, textMaterial);
            Sprite c4Sprite = AssetDatabase.LoadAssetAtPath<Sprite>(C4IconPath);
            if (!c4Sprite) throw new InvalidOperationException("找不到已导入的 C4 携带图标。");
            Image c4Icon = CreateImage("C4图标", content, Color.white, imageMaterial);
            RectTransform c4Rect = c4Icon.rectTransform;
            c4Rect.anchorMin = c4Rect.anchorMax = new Vector2(0.5f, 0.72f);
            c4Rect.pivot = new Vector2(0f, 0.5f);
            c4Rect.sizeDelta = new Vector2(26f, 26f);
            c4Rect.anchoredPosition = new Vector2(56f, 0f);
            c4Icon.sprite = c4Sprite;
            c4Icon.preserveAspect = true;
            c4Icon.gameObject.SetActive(false);
            Image background = CreateImage("生命条", content, Color.black, imageMaterial);
            RectTransform backgroundRect = background.rectTransform;
            backgroundRect.anchorMin = new Vector2(0.08f, 0f);
            backgroundRect.anchorMax = new Vector2(0.92f, 0.27f);
            backgroundRect.offsetMin = Vector2.zero;
            backgroundRect.offsetMax = Vector2.zero;
            Image fill = CreateImage("生命填充", background.transform, Color.white, imageMaterial);
            RectTransform fillRect = fill.rectTransform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(3f, 3f);
            fillRect.offsetMax = new Vector2(-3f, -3f);
            fill.type = Image.Type.Simple;

            SerializedObject view = new SerializedObject(root.GetComponent<RoomTeammateNameplateView>());
            view.FindProperty("_contentRoot").objectReferenceValue = content;
            view.FindProperty("_nameText").objectReferenceValue = name;
            view.FindProperty("_healthFill").objectReferenceValue = fill;
            view.FindProperty("_bombCarrierIcon").objectReferenceValue = c4Icon;
            view.ApplyModifiedPropertiesWithoutUndo();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, NameplatePath);
            return prefab.GetComponent<RoomTeammateNameplateView>();
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static TextMeshProUGUI CreateText(
        Transform parent,
        TMP_FontAsset font,
        Material material)
    {
        GameObject target = new GameObject("姓名", typeof(RectTransform), typeof(TextMeshProUGUI));
        target.transform.SetParent(parent, false);
        RectTransform rect = target.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 0.35f);
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        TextMeshProUGUI text = target.GetComponent<TextMeshProUGUI>();
        text.font = font;
        text.text = "玩家名称";
        text.fontSize = 22f;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.outlineColor = Color.black;
        text.outlineWidth = 0.22f;
        text.raycastTarget = false;
        text.fontSharedMaterial = material;
        return text;
    }

    private static Image CreateImage(string name, Transform parent, Color color, Material material)
    {
        GameObject target = new GameObject(name, typeof(RectTransform), typeof(Image));
        target.transform.SetParent(parent, false);
        Image image = target.GetComponent<Image>();
        image.color = color;
        image.material = material;
        image.raycastTarget = false;
        return image;
    }

    private static void InstallLobbyPlayerIdentity()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(LobbyPlayerPath);
        try
        {
            PlayerInfo info = EnsureComponent<PlayerInfo>(root);
            SerializedObject playerInfo = new SerializedObject(info);
            playerInfo.FindProperty("_renameGameObject").boolValue = false;
            playerInfo.ApplyModifiedPropertiesWithoutUndo();
            root.name = "LobbyPlayer";
            EnsureComponent<CharacterHealth>(root);
            EnsureComponent<PlayerControlAuthorityCtrl>(root);
            EnsureComponent<RoomPlayerIdentity>(root);
            EnsureComponent<PlayerCollisionCtrl>(root);
            EnsureComponent<BulletImpactCtrl>(root);
            PrefabUtility.SaveAsPrefabAsset(root, LobbyPlayerPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void InstallHudController(RoomTeammateNameplateView nameplate)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerHudPath);
        try
        {
            PlayerCombatHudUI hud = root.GetComponentInChildren<PlayerCombatHudUI>(true);
            if (!hud) throw new InvalidOperationException("PlayerHUD 中找不到 PlayerCombatHudUI。");
            BuildEquipmentStatusHierarchy(hud, out RectTransform equipmentRoot,
                out Image c4Icon, out Image helmetFill, out Image armorFill);
            BuildAliveCountHierarchy(hud, out RectTransform aliveRoot,
                out TMP_Text friendlyCount, out RectTransform hostileGroup,
                out TMP_Text hostileCount);
            RoomTeammateStatusUI controller = hud.GetComponent<RoomTeammateStatusUI>();
            if (!controller) controller = hud.gameObject.AddComponent<RoomTeammateStatusUI>();
            SerializedObject serialized = new SerializedObject(controller);
            serialized.FindProperty("_nameplatePrefab").objectReferenceValue = nameplate;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            SerializedObject serializedHud = new SerializedObject(hud);
            serializedHud.FindProperty("_equipmentStatusRoot").objectReferenceValue = equipmentRoot;
            serializedHud.FindProperty("_bombCarriedIcon").objectReferenceValue = c4Icon;
            serializedHud.FindProperty("_helmetDurabilityFill").objectReferenceValue = helmetFill;
            serializedHud.FindProperty("_armorDurabilityFill").objectReferenceValue = armorFill;
            serializedHud.ApplyModifiedPropertiesWithoutUndo();
            PlayerAliveCountUI aliveCount = hud.GetComponent<PlayerAliveCountUI>();
            if (!aliveCount) aliveCount = hud.gameObject.AddComponent<PlayerAliveCountUI>();
            SerializedObject serializedAliveCount = new SerializedObject(aliveCount);
            serializedAliveCount.FindProperty("_root").objectReferenceValue = aliveRoot;
            serializedAliveCount.FindProperty("_friendlyCountText").objectReferenceValue = friendlyCount;
            serializedAliveCount.FindProperty("_hostileGroup").objectReferenceValue = hostileGroup;
            serializedAliveCount.FindProperty("_hostileCountText").objectReferenceValue = hostileCount;
            serializedAliveCount.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PlayerHudPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void BuildAliveCountHierarchy(
        PlayerCombatHudUI hud,
        out RectTransform rootRect,
        out TMP_Text friendlyCount,
        out RectTransform hostileGroup,
        out TMP_Text hostileCount)
    {
        Transform existing = hud.transform.Find("左上角存活人数");
        if (existing) UnityEngine.Object.DestroyImmediate(existing.gameObject);
        Transform legacy = hud.transform.Find("右上角存活人数");
        if (legacy) UnityEngine.Object.DestroyImmediate(legacy.gameObject);

        GameObject root = new GameObject("左上角存活人数", typeof(RectTransform));
        root.transform.SetParent(hud.transform, false);
        rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = rootRect.anchorMax = new Vector2(0f, 1f);
        rootRect.pivot = new Vector2(0f, 1f);
        rootRect.anchoredPosition = new Vector2(42f, -42f);
        rootRect.sizeDelta = new Vector2(250f, 54f);

        GameObject contentObject = new GameObject("Content", typeof(RectTransform),
            typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
        contentObject.transform.SetParent(rootRect, false);
        RectTransform content = contentObject.GetComponent<RectTransform>();
        content.anchorMin = content.anchorMax = new Vector2(0f, 1f);
        content.pivot = new Vector2(0f, 1f);
        content.anchoredPosition = Vector2.zero;
        HorizontalLayoutGroup layout = contentObject.GetComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.spacing = 24f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        ContentSizeFitter fitter = contentObject.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        CreateTeamCountGroup(content, "我方", BlueAvatarPath,
            new Color(0.25f, 0.62f, 1f, 1f), out _, out friendlyCount);
        CreateTeamCountGroup(content, "敌方", RedAvatarPath,
            new Color(1f, 0.25f, 0.25f, 1f), out hostileGroup, out hostileCount);
    }

    private static void CreateTeamCountGroup(
        Transform parent,
        string groupName,
        string avatarPath,
        Color textColor,
        out RectTransform groupRect,
        out TMP_Text countText)
    {
        GameObject group = new GameObject(groupName, typeof(RectTransform),
            typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        group.transform.SetParent(parent, false);
        groupRect = group.GetComponent<RectTransform>();
        LayoutElement groupElement = group.GetComponent<LayoutElement>();
        groupElement.preferredWidth = 98f;
        groupElement.preferredHeight = 48f;
        HorizontalLayoutGroup groupLayout = group.GetComponent<HorizontalLayoutGroup>();
        groupLayout.childAlignment = TextAnchor.MiddleCenter;
        groupLayout.spacing = 8f;
        groupLayout.childControlWidth = true;
        groupLayout.childControlHeight = true;
        groupLayout.childForceExpandWidth = false;
        groupLayout.childForceExpandHeight = false;

        Image avatar = CreateHudImage("人物头像", groupRect,
            AssetDatabase.LoadAssetAtPath<Sprite>(avatarPath), new Vector2(42f, 42f), false);
        avatar.gameObject.SetActive(true);

        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        GameObject textObject = new GameObject("存活人数", typeof(RectTransform),
            typeof(TextMeshProUGUI), typeof(LayoutElement));
        textObject.transform.SetParent(groupRect, false);
        LayoutElement textElement = textObject.GetComponent<LayoutElement>();
        textElement.preferredWidth = 48f;
        textElement.preferredHeight = 42f;
        countText = textObject.GetComponent<TextMeshProUGUI>();
        countText.font = font;
        countText.text = "00";
        countText.fontSize = 27f;
        countText.fontStyle = FontStyles.Bold;
        countText.alignment = TextAlignmentOptions.Center;
        countText.color = textColor;
        countText.outlineColor = Color.black;
        countText.outlineWidth = 0.18f;
        countText.raycastTarget = false;
    }

    private static void BuildEquipmentStatusHierarchy(
        PlayerCombatHudUI hud,
        out RectTransform rootRect,
        out Image c4Icon,
        out Image helmetFill,
        out Image armorFill)
    {
        Transform existing = hud.transform.Find("左下角携带与防护");
        if (existing) UnityEngine.Object.DestroyImmediate(existing.gameObject);

        GameObject statusRoot = new GameObject("左下角携带与防护", typeof(RectTransform));
        statusRoot.transform.SetParent(hud.transform, false);
        rootRect = statusRoot.GetComponent<RectTransform>();
        rootRect.anchorMin = rootRect.anchorMax = Vector2.zero;
        rootRect.pivot = Vector2.zero;
        rootRect.anchoredPosition = new Vector2(42f, 82f);
        rootRect.sizeDelta = new Vector2(230f, 82f);

        GameObject contentObject = new GameObject("Content", typeof(RectTransform),
            typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
        contentObject.transform.SetParent(rootRect, false);
        RectTransform content = contentObject.GetComponent<RectTransform>();
        content.anchorMin = content.anchorMax = Vector2.zero;
        content.pivot = Vector2.zero;
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = new Vector2(230f, 82f);
        HorizontalLayoutGroup layout = contentObject.GetComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.spacing = 8f;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        ContentSizeFitter fitter = contentObject.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        c4Icon = CreateHudImage("C4图标", content,
            AssetDatabase.LoadAssetAtPath<Sprite>(C4IconPath),
            new Vector2(82f, 82f), false);
        helmetFill = CreateHudImage("头盔耐久剪影", content,
            AssetDatabase.LoadAssetAtPath<Sprite>(HelmetSilhouettePath),
            new Vector2(82f, 82f), true);
        armorFill = CreateHudImage("护甲耐久剪影", content,
            AssetDatabase.LoadAssetAtPath<Sprite>(ArmorSilhouettePath),
            new Vector2(82f, 82f), true);
    }

    private static Image CreateHudImage(
        string objectName,
        Transform parent,
        Sprite sprite,
        Vector2 size,
        bool filled)
    {
        if (!sprite) throw new InvalidOperationException(objectName + " 缺少商店剪影资源。");
        GameObject target = new GameObject(objectName, typeof(RectTransform), typeof(Image));
        target.transform.SetParent(parent, false);
        RectTransform rect = target.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = Vector2.zero;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        LayoutElement element = target.AddComponent<LayoutElement>();
        element.minWidth = element.preferredWidth = size.x;
        element.minHeight = element.preferredHeight = size.y;
        element.flexibleWidth = 0f;
        element.flexibleHeight = 0f;
        Image image = target.GetComponent<Image>();
        image.sprite = sprite;
        image.color = Color.white;
        image.preserveAspect = true;
        image.raycastTarget = false;
        if (filled)
        {
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Vertical;
            image.fillOrigin = (int)Image.OriginVertical.Bottom;
            image.fillAmount = 1f;
        }
        target.SetActive(false);
        return image;
    }

    private static T EnsureComponent<T>(GameObject target) where T : Component
    {
        T component = target.GetComponent<T>();
        return component ? component : target.AddComponent<T>();
    }

    private static void EnsureFolder(string parent, string child)
    {
        string path = parent + "/" + child;
        if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(parent, child);
    }

    private static void ConfigureC4IconImporter()
    {
        TextureImporter importer = AssetImporter.GetAtPath(C4IconPath) as TextureImporter;
        if (!importer) throw new InvalidOperationException("C4 图标尚未导入到工程。");
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.maxTextureSize = 256;
        importer.SaveAndReimport();
    }

    private static void ConfigurePlayerStatusIconImporter(string path)
    {
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!importer) throw new InvalidOperationException(path + " 尚未导入到工程。");
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.maxTextureSize = 256;
        importer.SaveAndReimport();
    }
}
#endif
