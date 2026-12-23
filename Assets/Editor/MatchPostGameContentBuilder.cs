using System;
using TMPro;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using UnityEngine.UI;

public static class MatchPostGameContentBuilder
{
    public const string StagePrefabPath =
        "Assets/Prefabs/Match/PostGame/赛后展示点.prefab";
    public const string NameplatePrefabPath =
        "Assets/Prefabs/UI/PostGame/MatchPostGameNameplate.prefab";
    public const string VictoryTimelinePath =
        "Assets/Timelines/PostGame/VictoryTeamPresentation.playable";
    public const string HighlightTimelinePath =
        "Assets/Timelines/PostGame/HighlightHeroIntro.playable";
    public const string PoseCatalogPath =
        "Assets/SO/PostGame/CharacterPostGamePoseCatalog.asset";
    public const string StageAddress = "match.post_game.stage";
    public const string NameplateAddress = "ui.match.post_game.nameplate";
    public const string LobbySceneAddress = "scene.lobby";
    private const string RifleIdleClipPath =
        "Assets/Resource/Animations/ThirdPerson/Rifle/Clips/RifleAnimsetPro_Additionals.fbx";
    private const string UiFontPath =
        "Assets/Resource/Fonts/NotoSansSC/NotoSansSC SDF.asset";
    private static readonly string[] PoseModelIds =
    {
        "character.anbi", "character.ellen", "character.zhuyuan",
        "character.belle", "character.miyabi"
    };

    [MenuItem("工具/Gun Demo/对局/生成赛后展示与全场最佳内容")]
    public static void Build()
    {
        EnsureLayer("PostGamePresentation");
        EnsureFolder("Assets/Prefabs/Match", "PostGame");
        EnsureFolder("Assets/Prefabs/UI", "PostGame");
        EnsureFolder("Assets/Timelines", "PostGame");
        EnsureFolder("Assets/SO", "PostGame");

        CreateNameplatePrefab();
        TimelineAsset victoryTimeline = CreateCameraTimeline(
            VictoryTimelinePath,
            "胜利队伍镜头轨道",
            5f,
            new Vector3(0f, 1.65f, -6.4f),
            new Vector3(0f, 1.72f, -5.7f));
        AnimationClip rifleIdle = LoadAnimationClip(RifleIdleClipPath, "Rifle_Idle_GunDown");
        for (int i = 0; i < 5; i++)
        {
            AnimationTrack actorTrack = victoryTimeline.CreateTrack<AnimationTrack>(
                null,
                "胜利角色" + (i + 1) + "动作轨道");
            if (rifleIdle)
            {
                TimelineClip idleClip = actorTrack.CreateClip(rifleIdle);
                idleClip.displayName = "Rifle_Idle_GunDown";
                idleClip.duration = 5f;
                if (idleClip.asset is AnimationPlayableAsset playable)
                {
                    playable.loop = AnimationPlayableAsset.LoopMode.On;
                }
            }
        }
        TimelineAsset highlightTimeline = CreateCameraTimeline(
            HighlightTimelinePath,
            "全场最佳登场镜头轨道",
            6f,
            new Vector3(-0.7f, 1.72f, -4.7f),
            new Vector3(0f, 1.68f, -3.8f));
        highlightTimeline.CreateTrack<AnimationTrack>(null, "最佳角色动作轨道");
        CharacterPostGamePoseCatalogSO poseCatalog = CreatePoseCatalog(highlightTimeline);
        CreateStagePrefab(victoryTimeline, highlightTimeline, poseCatalog);
        ConfigurePlayerHudGate();
        RegisterAddressables();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("赛后展示点、Timeline、真实 UI 层级与 Addressables 登记已生成。");
    }

    private static void CreateNameplatePrefab()
    {
        GameObject root = new GameObject(
            "MatchPostGameNameplate",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler));
        RectTransform rect = root.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(360f, 60f);
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 100;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 12f;
        root.transform.localScale = Vector3.one * 0.0045f;

        TMP_Text text = CreateText(root.transform, "玩家名", 34f, TextAlignmentOptions.Center);
        Stretch(text.rectTransform);
        text.fontStyle = FontStyles.Bold;
        text.textWrappingMode = TextWrappingModes.NoWrap;

        MatchPostGameNameplate nameplate = root.AddComponent<MatchPostGameNameplate>();
        SerializedObject serialized = new SerializedObject(nameplate);
        serialized.FindProperty("_nameText").objectReferenceValue = text;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(root, NameplatePrefabPath);
        UnityEngine.Object.DestroyImmediate(root);
    }

    private static TimelineAsset CreateCameraTimeline(
        string path,
        string trackName,
        float duration,
        Vector3 start,
        Vector3 end)
    {
        AssetDatabase.DeleteAsset(path);
        TimelineAsset timeline = ScriptableObject.CreateInstance<TimelineAsset>();
        timeline.name = System.IO.Path.GetFileNameWithoutExtension(path);
        AssetDatabase.CreateAsset(timeline, path);

        AnimationClip clip = new AnimationClip
        {
            name = trackName + "_位置动画",
            frameRate = 60f
        };
        SetPositionCurve(clip, "m_LocalPosition.x", start.x, end.x, duration);
        SetPositionCurve(clip, "m_LocalPosition.y", start.y, end.y, duration);
        SetPositionCurve(clip, "m_LocalPosition.z", start.z, end.z, duration);
        AssetDatabase.AddObjectToAsset(clip, timeline);

        AnimationTrack track = timeline.CreateTrack<AnimationTrack>(null, trackName);
        TimelineClip timelineClip = track.CreateClip(clip);
        timelineClip.displayName = "可编辑镜头推拉";
        timelineClip.duration = duration;
        EditorUtility.SetDirty(timeline);
        return timeline;
    }

    private static void CreateStagePrefab(
        TimelineAsset victoryTimeline,
        TimelineAsset highlightTimeline,
        CharacterPostGamePoseCatalogSO poseCatalog)
    {
        GameObject root = new GameObject("赛后展示点");
        MatchPostGameStage stage = root.AddComponent<MatchPostGameStage>();

        GameObject victoryRoot = Child(root.transform, "胜利队伍展示");
        Transform victoryCameraAnchor = Child(victoryRoot.transform, "胜利镜头轨道").transform;
        victoryCameraAnchor.localPosition = new Vector3(0f, 1.6f, -6.4f);
        Camera victoryCamera = CreateCamera(victoryCameraAnchor, "胜利展示镜头");
        ConfigurePresentationCameraCulling(victoryCamera);
        victoryCamera.transform.localPosition = Vector3.zero;
        victoryCamera.transform.localRotation = Quaternion.identity;
        TimelineCamRig victoryCameraRig = victoryCamera.gameObject.AddComponent<TimelineCamRig>();
        PlayableDirector victoryDirector = victoryRoot.AddComponent<PlayableDirector>();
        victoryDirector.playableAsset = victoryTimeline;
        victoryDirector.extrapolationMode = DirectorWrapMode.Hold;
        BindFirstAnimationTrack(victoryDirector, victoryTimeline, victoryCameraAnchor);
        BindCameraTrack(victoryDirector, victoryTimeline, victoryCameraRig);

        Transform arcRoot = Child(victoryRoot.transform, "五人90度弧形站位").transform;
        ConfigureCameraRig(victoryCameraRig, arcRoot, victoryCamera);
        Transform[] slots = new Transform[5];
        float[] x = { -2.5f, -1.25f, 0f, 1.25f, 2.5f };
        float[] z = { 0.75f, 0.2f, 0f, 0.2f, 0.75f };
        for (int i = 0; i < slots.Length; i++)
        {
            GameObject slot = Child(arcRoot, "站位_" + (i + 1));
            slot.transform.localPosition = new Vector3(x[i], 0f, z[i]);
            Vector3 toCamera = victoryCameraAnchor.localPosition - slot.transform.localPosition;
            toCamera.y = 0f;
            slot.transform.localRotation = Quaternion.LookRotation(toCamera.normalized, Vector3.up);
            slots[i] = slot.transform;
        }
        Transform victoryActorRoot = Child(victoryRoot.transform, "胜利角色实例").transform;

        GameObject introRoot = Child(root.transform, "全场最佳登场");
        Transform introCameraAnchor = Child(introRoot.transform, "最佳登场镜头轨道").transform;
        introCameraAnchor.localPosition = new Vector3(-0.7f, 1.7f, -4.7f);
        Camera introCamera = CreateCamera(introCameraAnchor, "最佳登场镜头");
        ConfigurePresentationCameraCulling(introCamera);
        introCamera.transform.localPosition = Vector3.zero;
        introCamera.transform.localRotation = Quaternion.identity;
        PlayableDirector introDirector = introRoot.AddComponent<PlayableDirector>();
        introDirector.playableAsset = highlightTimeline;
        introDirector.extrapolationMode = DirectorWrapMode.Hold;
        BindFirstAnimationTrack(introDirector, highlightTimeline, introCameraAnchor);
        Transform cameraTarget = Child(introRoot.transform, "个人Pose运镜锚点").transform;
        Transform heroAnchor = Child(introRoot.transform, "最佳角色固定站位").transform;
        TimelineCamRig introCameraRig = introCamera.gameObject.AddComponent<TimelineCamRig>();
        ConfigureCameraRig(introCameraRig, cameraTarget, introCamera);
        BindCameraTrack(introDirector, highlightTimeline, introCameraRig);
        Vector3 heroToCamera = introCameraAnchor.localPosition - heroAnchor.localPosition;
        heroToCamera.y = 0f;
        heroAnchor.localRotation = Quaternion.LookRotation(heroToCamera.normalized, Vector3.up);
        Transform introActorRoot = Child(introRoot.transform, "最佳角色实例").transform;

        GameObject replayRoot = Child(root.transform, "历史第一人称回放");
        Camera replayCamera = CreateCamera(replayRoot.transform, "回放镜头");

        Camera resultCamera = CreateCamera(root.transform, "最终结算清屏相机");
        resultCamera.clearFlags = CameraClearFlags.SolidColor;
        resultCamera.backgroundColor = new Color(0.018f, 0.02f, 0.025f, 1f);
        resultCamera.cullingMask = 0;
        Transform prewarmRoot = Child(root.transform, "赛后预热缓存").transform;
        prewarmRoot.gameObject.SetActive(false);

        MatchPostGameUI ui = CreatePostGameUi(root.transform);

        SerializedObject serialized = new SerializedObject(stage);
        serialized.FindProperty("_victoryRoot").objectReferenceValue = victoryRoot;
        serialized.FindProperty("_victoryCamera").objectReferenceValue = victoryCamera;
        serialized.FindProperty("_victoryCameraRig").objectReferenceValue = victoryCameraRig;
        serialized.FindProperty("_victoryDirector").objectReferenceValue = victoryDirector;
        AssignArray(serialized.FindProperty("_victorySlots"), slots);
        serialized.FindProperty("_victoryActorRoot").objectReferenceValue = victoryActorRoot;
        serialized.FindProperty("_highlightIntroRoot").objectReferenceValue = introRoot;
        serialized.FindProperty("_highlightIntroCamera").objectReferenceValue = introCamera;
        serialized.FindProperty("_highlightIntroCameraRig").objectReferenceValue = introCameraRig;
        serialized.FindProperty("_highlightIntroDirector").objectReferenceValue = introDirector;
        serialized.FindProperty("_poseCatalog").objectReferenceValue = poseCatalog;
        serialized.FindProperty("_highlightHeroAnchor").objectReferenceValue = heroAnchor;
        serialized.FindProperty("_highlightActorRoot").objectReferenceValue = introActorRoot;
        serialized.FindProperty("_replayRoot").objectReferenceValue = replayRoot;
        serialized.FindProperty("_replayCamera").objectReferenceValue = replayCamera;
        serialized.FindProperty("_resultCamera").objectReferenceValue = resultCamera;
        serialized.FindProperty("_prewarmRoot").objectReferenceValue = prewarmRoot;
        serialized.FindProperty("_ui").objectReferenceValue = ui;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        victoryRoot.SetActive(false);
        introRoot.SetActive(false);
        replayRoot.SetActive(false);
        resultCamera.gameObject.SetActive(false);
        PrefabUtility.SaveAsPrefabAsset(root, StagePrefabPath);
        UnityEngine.Object.DestroyImmediate(root);
    }

    private static CharacterPostGamePoseCatalogSO CreatePoseCatalog(
        TimelineAsset template)
    {
        CharacterPostGamePoseCatalogSO catalog =
            AssetDatabase.LoadAssetAtPath<CharacterPostGamePoseCatalogSO>(PoseCatalogPath);
        if (!catalog)
        {
            catalog = ScriptableObject.CreateInstance<CharacterPostGamePoseCatalogSO>();
            AssetDatabase.CreateAsset(catalog, PoseCatalogPath);
        }
        SerializedObject serialized = new SerializedObject(catalog);
        SerializedProperty entries = serialized.FindProperty("_entries");
        entries.arraySize = PoseModelIds.Length;
        for (int i = 0; i < PoseModelIds.Length; i++)
        {
            string shortName = PoseModelIds[i].Replace("character.", string.Empty);
            string path = $"Assets/Timelines/PostGame/PersonalPose_{shortName}.playable";
            TimelineAsset timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(path);
            if (!timeline)
            {
                AssetDatabase.CopyAsset(HighlightTimelinePath, path);
                timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(path);
            }
            SerializedProperty entry = entries.GetArrayElementAtIndex(i);
            entry.FindPropertyRelative("_modelId").stringValue = PoseModelIds[i];
            entry.FindPropertyRelative("_timeline").objectReferenceValue = timeline;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(catalog);
        return catalog;
    }

    [MenuItem("工具/Gun Demo/对局/安装赛后展示点到爆破及团队地图")]
    public static void InstallStageInBombMaps()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StagePrefabPath);
        if (!prefab)
        {
            Debug.LogError("缺少赛后展示点 Prefab，请先生成赛后内容。");
            return;
        }
        string previousScene = SceneManager.GetActiveScene().path;
        string[] mapGuids = AssetDatabase.FindAssets(
            "t:MapDefinitionSO",
            new[] { "Assets/SO/Maps" });
        for (int i = 0; i < mapGuids.Length; i++)
        {
            MapDefinitionSO map = AssetDatabase.LoadAssetAtPath<MapDefinitionSO>(
                AssetDatabase.GUIDToAssetPath(mapGuids[i]));
            if (!map ||
                (!map.SupportsMode(ModeKind.Bomb) &&
                 !map.SupportsMode(ModeKind.TeamDeathmatch)) ||
                string.IsNullOrWhiteSpace(map.SceneName)) continue;
            string scenePath = $"Assets/A_Scenes/{map.SceneName}.unity";
            if (!System.IO.File.Exists(scenePath)) continue;
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            PlayerSpawnZone[] zones = UnityEngine.Object.FindObjectsByType<PlayerSpawnZone>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            PlayerSpawnZone attacker = Array.Find(
                zones,
                zone => zone && zone.Mode == PlayerSpawnZoneMode.Team && zone.Team == 0);
            if (!attacker)
            {
                Debug.LogWarning($"{map.DisplayName} 没有匪方正式复活区，未安装赛后展示点。");
                continue;
            }
            MatchPostGameStage stage = UnityEngine.Object.FindFirstObjectByType<MatchPostGameStage>(
                FindObjectsInactive.Include);
            if (!stage)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                stage = instance.GetComponent<MatchPostGameStage>();
            }
            stage.transform.SetPositionAndRotation(
                attacker.transform.position,
                attacker.transform.rotation);
            stage.name = "赛后展示点_匪方出生区中心";
            stage.gameObject.SetActive(true);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        if (!string.IsNullOrWhiteSpace(previousScene))
            EditorSceneManager.OpenScene(previousScene, OpenSceneMode.Single);
        AssetDatabase.SaveAssets();
    }

    private static MatchPostGameUI CreatePostGameUi(Transform parent)
    {
        GameObject canvasObject = new GameObject(
            "赛后UI",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster),
            typeof(CanvasGroup));
        canvasObject.transform.SetParent(parent, false);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 7000;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        CanvasGroup rootGroup = canvasObject.GetComponent<CanvasGroup>();
        MatchPostGameUI ui = canvasObject.AddComponent<MatchPostGameUI>();

        Image black = CreateFullscreenOverlay(
            parent,
            "快速黑屏层",
            "快速黑屏",
            Color.black,
            3000);
        Image white = CreateFullscreenOverlay(
            parent,
            "重生白闪层",
            "重生白闪",
            Color.white,
            3001);

        GameObject titleRootObject = new GameObject(
            "全场最佳标题",
            typeof(RectTransform),
            typeof(CanvasGroup),
            typeof(HorizontalLayoutGroup));
        titleRootObject.transform.SetParent(canvasObject.transform, false);
        RectTransform titleRoot = titleRootObject.GetComponent<RectTransform>();
        titleRoot.anchorMin = new Vector2(0f, 0.6f);
        titleRoot.anchorMax = new Vector2(0f, 0.6f);
        titleRoot.pivot = new Vector2(0f, 0.5f);
        titleRoot.anchoredPosition = new Vector2(80f, 0f);
        titleRoot.sizeDelta = new Vector2(1250f, 105f);
        HorizontalLayoutGroup titleLayout = titleRootObject.GetComponent<HorizontalLayoutGroup>();
        titleLayout.childAlignment = TextAnchor.MiddleLeft;
        titleLayout.childControlWidth = true;
        titleLayout.childControlHeight = true;
        titleLayout.childForceExpandWidth = false;
        titleLayout.childForceExpandHeight = true;
        titleLayout.spacing = 14f;
        TMP_Text caption = CreateText(titleRoot, "白字_全场最佳", 58f, TextAlignmentOptions.Left);
        ConfigureSingleLineText(caption);
        RectTransform captionRect = caption.rectTransform;
        captionRect.anchorMin = new Vector2(0f, 0.5f);
        captionRect.anchorMax = new Vector2(0f, 0.5f);
        captionRect.pivot = new Vector2(0f, 0.5f);
        captionRect.anchoredPosition = Vector2.zero;
        captionRect.sizeDelta = new Vector2(390f, 105f);
        caption.text = "全场最佳：";
        caption.color = Color.white;
        caption.fontStyle = FontStyles.Bold | FontStyles.Italic;
        LayoutElement captionLayout = caption.gameObject.AddComponent<LayoutElement>();
        captionLayout.minWidth = 390f;
        captionLayout.preferredWidth = 390f;
        TMP_Text playerName = CreateText(titleRoot, "黄字_玩家名", 58f, TextAlignmentOptions.Left);
        ConfigureSingleLineText(playerName);
        RectTransform playerNameRect = playerName.rectTransform;
        playerNameRect.anchorMin = new Vector2(0f, 0.5f);
        playerNameRect.anchorMax = new Vector2(0f, 0.5f);
        playerNameRect.pivot = new Vector2(0f, 0.5f);
        playerNameRect.anchoredPosition = new Vector2(404f, 0f);
        playerNameRect.sizeDelta = new Vector2(800f, 105f);
        playerName.color = new Color(1f, 0.78f, 0.08f, 1f);
        playerName.fontStyle = FontStyles.Bold | FontStyles.Italic;
        LayoutElement playerNameLayout = playerName.gameObject.AddComponent<LayoutElement>();
        playerNameLayout.minWidth = 650f;
        playerNameLayout.preferredWidth = 800f;

        GameObject replayHeader = UiChild(canvasObject.transform, "回放顶部遮罩");
        RectTransform replayHeaderRect = replayHeader.GetComponent<RectTransform>();
        replayHeaderRect.anchorMin = new Vector2(0f, 1f);
        replayHeaderRect.anchorMax = new Vector2(1f, 1f);
        replayHeaderRect.pivot = new Vector2(0.5f, 1f);
        replayHeaderRect.anchoredPosition = Vector2.zero;
        replayHeaderRect.sizeDelta = new Vector2(0f, 155f);
        Image replayHeaderBackground = replayHeader.AddComponent<Image>();
        replayHeaderBackground.color = new Color(0.09f, 0.1f, 0.115f, 0.92f);
        replayHeaderBackground.raycastTarget = false;
        Image divider = CreateImage(
            replayHeaderRect,
            "下边缘分界线",
            new Color(0.78f, 0.8f, 0.84f, 0.95f));
        RectTransform dividerRect = divider.rectTransform;
        dividerRect.anchorMin = new Vector2(0f, 0f);
        dividerRect.anchorMax = new Vector2(1f, 0f);
        dividerRect.pivot = new Vector2(0.5f, 0f);
        dividerRect.anchoredPosition = Vector2.zero;
        dividerRect.sizeDelta = new Vector2(0f, 5f);

        GameObject headerTitle = UiChild(replayHeaderRect, "标题行");
        RectTransform headerTitleRect = headerTitle.GetComponent<RectTransform>();
        headerTitleRect.anchorMin = new Vector2(0f, 0.5f);
        headerTitleRect.anchorMax = new Vector2(0f, 0.5f);
        headerTitleRect.pivot = new Vector2(0f, 0.5f);
        headerTitleRect.anchoredPosition = new Vector2(70f, 0f);
        headerTitleRect.sizeDelta = new Vector2(1020f, 100f);
        HorizontalLayoutGroup headerLayout = headerTitle.AddComponent<HorizontalLayoutGroup>();
        headerLayout.childAlignment = TextAnchor.MiddleLeft;
        headerLayout.childControlWidth = true;
        headerLayout.childControlHeight = true;
        headerLayout.childForceExpandWidth = false;
        headerLayout.childForceExpandHeight = true;
        headerLayout.spacing = 14f;
        TMP_Text headerCaption = CreateText(
            headerTitleRect, "白字_全场最佳", 48f, TextAlignmentOptions.Left);
        ConfigureSingleLineText(headerCaption);
        RectTransform headerCaptionRect = headerCaption.rectTransform;
        headerCaptionRect.anchorMin = new Vector2(0f, 0.5f);
        headerCaptionRect.anchorMax = new Vector2(0f, 0.5f);
        headerCaptionRect.pivot = new Vector2(0f, 0.5f);
        headerCaptionRect.anchoredPosition = Vector2.zero;
        headerCaptionRect.sizeDelta = new Vector2(320f, 100f);
        headerCaption.text = "全场最佳：";
        headerCaption.fontStyle = FontStyles.Bold;
        LayoutElement headerCaptionLayout = headerCaption.gameObject.AddComponent<LayoutElement>();
        headerCaptionLayout.minWidth = 320f;
        headerCaptionLayout.preferredWidth = 320f;
        TMP_Text headerPlayer = CreateText(
            headerTitleRect, "黄字_玩家名", 48f, TextAlignmentOptions.Left);
        ConfigureSingleLineText(headerPlayer);
        RectTransform headerPlayerRect = headerPlayer.rectTransform;
        headerPlayerRect.anchorMin = new Vector2(0f, 0.5f);
        headerPlayerRect.anchorMax = new Vector2(0f, 0.5f);
        headerPlayerRect.pivot = new Vector2(0f, 0.5f);
        headerPlayerRect.anchoredPosition = new Vector2(334f, 0f);
        headerPlayerRect.sizeDelta = new Vector2(670f, 100f);
        headerPlayer.color = new Color(1f, 0.78f, 0.08f, 1f);
        headerPlayer.fontStyle = FontStyles.Bold;
        LayoutElement headerPlayerLayout = headerPlayer.gameObject.AddComponent<LayoutElement>();
        headerPlayerLayout.minWidth = 650f;
        headerPlayerLayout.preferredWidth = 670f;
        TMP_Text headerScore = CreateText(
            replayHeaderRect, "历史比分", 40f, TextAlignmentOptions.Center);
        headerScore.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        headerScore.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        headerScore.rectTransform.anchoredPosition = new Vector2(310f, 0f);
        headerScore.rectTransform.sizeDelta = new Vector2(300f, 70f);
        TMP_Text headerTime = CreateText(
            replayHeaderRect, "历史时间", 38f, TextAlignmentOptions.Right);
        headerTime.rectTransform.anchorMin = new Vector2(1f, 0.5f);
        headerTime.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        headerTime.rectTransform.pivot = new Vector2(1f, 0.5f);
        headerTime.rectTransform.anchoredPosition = new Vector2(-70f, 0f);
        headerTime.rectTransform.sizeDelta = new Vector2(250f, 70f);

        GameObject replayPlayerCard = CreateReplayPlayerCard(
            canvasObject.transform, out Image portrait,
            out TMP_Text cardPlayerName, out TMP_Text cardKda);

        GameObject replayHudObject = UiChild(canvasObject.transform, "全场最佳回放HUD");
        RectTransform replayHudRect = replayHudObject.GetComponent<RectTransform>();
        replayHudRect.anchorMin = new Vector2(0f, 0f);
        replayHudRect.anchorMax = new Vector2(0f, 0f);
        replayHudRect.pivot = new Vector2(0f, 0f);
        replayHudRect.anchoredPosition = new Vector2(70f, 60f);
        replayHudRect.sizeDelta = new Vector2(520f, 130f);
        CanvasGroup replayHud = replayHudObject.AddComponent<CanvasGroup>();
        Slider health = CreateSlider(replayHudRect, "历史血量");
        health.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 72f);
        Slider armor = CreateSlider(replayHudRect, "历史护甲");
        armor.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 38f);
        Image armorFill = armor.transform.Find("血量填充")
            ? armor.transform.Find("血量填充").GetComponent<Image>() : null;
        if (armorFill) armorFill.color = new Color(0.28f, 0.62f, 1f, 1f);
        TMP_Text helmet = CreateText(replayHudRect, "历史头盔", 28f, TextAlignmentOptions.Left);
        helmet.rectTransform.anchorMin = new Vector2(0f, 0f);
        helmet.rectTransform.anchorMax = new Vector2(0f, 0f);
        helmet.rectTransform.pivot = new Vector2(0f, 0f);
        helmet.rectTransform.anchoredPosition = new Vector2(300f, 0f);
        helmet.rectTransform.sizeDelta = new Vector2(160f, 48f);
        TMP_Text ammo = CreateText(replayHudRect, "历史弹药", 42f, TextAlignmentOptions.Left);
        ammo.rectTransform.anchorMin = new Vector2(0f, 0f);
        ammo.rectTransform.anchorMax = new Vector2(0f, 0f);
        ammo.rectTransform.pivot = new Vector2(0f, 0f);
        ammo.rectTransform.anchoredPosition = Vector2.zero;
        ammo.rectTransform.sizeDelta = new Vector2(420f, 55f);
        TMP_Text killFeedback = CreateText(
            canvasObject.transform,
            "全场最佳击杀反馈",
            44f,
            TextAlignmentOptions.Center);
        killFeedback.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        killFeedback.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        killFeedback.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        killFeedback.rectTransform.anchoredPosition = new Vector2(0f, -120f);
        killFeedback.rectTransform.sizeDelta = new Vector2(820f, 80f);
        killFeedback.fontStyle = FontStyles.Bold | FontStyles.Italic;
        killFeedback.outlineColor = Color.black;
        killFeedback.outlineWidth = 0.25f;

        GameObject resultRoot = CreateResultSummary(ui, canvasObject.transform);
        Button returnButton = resultRoot.transform.Find("结算按钮层/确认返回大厅").GetComponent<Button>();

        black.transform.SetAsLastSibling();
        white.transform.SetAsLastSibling();
        titleRoot.transform.SetAsLastSibling();
        resultRoot.transform.SetAsLastSibling();

        SerializedObject serialized = new SerializedObject(ui);
        serialized.FindProperty("_rootGroup").objectReferenceValue = rootGroup;
        serialized.FindProperty("_blackout").objectReferenceValue = black;
        serialized.FindProperty("_whiteFlash").objectReferenceValue = white;
        serialized.FindProperty("_highlightTitleRoot").objectReferenceValue = titleRoot;
        serialized.FindProperty("_highlightCaption").objectReferenceValue = caption;
        serialized.FindProperty("_highlightPlayerName").objectReferenceValue = playerName;
        serialized.FindProperty("_replayHud").objectReferenceValue = replayHud;
        serialized.FindProperty("_replayHeaderRoot").objectReferenceValue = replayHeader;
        serialized.FindProperty("_replayHeaderPlayerName").objectReferenceValue = headerPlayer;
        serialized.FindProperty("_replayHeaderScore").objectReferenceValue = headerScore;
        serialized.FindProperty("_replayHeaderTime").objectReferenceValue = headerTime;
        serialized.FindProperty("_replayPlayerCard").objectReferenceValue = replayPlayerCard;
        serialized.FindProperty("_replayPlayerPortrait").objectReferenceValue = portrait;
        serialized.FindProperty("_replayPortraitFallback").objectReferenceValue =
            portrait.transform.parent.Find("头像缺失占位").GetComponent<TMP_Text>();
        serialized.FindProperty("_replayCardPlayerName").objectReferenceValue = cardPlayerName;
        serialized.FindProperty("_replayCardKda").objectReferenceValue = cardKda;
        serialized.FindProperty("_replayHealth").objectReferenceValue = health;
        serialized.FindProperty("_replayArmor").objectReferenceValue = armor;
        serialized.FindProperty("_replayHelmet").objectReferenceValue = helmet;
        serialized.FindProperty("_replayAmmo").objectReferenceValue = ammo;
        serialized.FindProperty("_replayKillFeedback").objectReferenceValue = killFeedback;
        serialized.FindProperty("_resultRoot").objectReferenceValue = resultRoot;
        serialized.FindProperty("_returnButton").objectReferenceValue = returnButton;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return ui;
    }

    [MenuItem("工具/Gun Demo/对局/更新赛后总结面板")]
    public static void UpdateResultSummary()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(StagePrefabPath);
        try
        {
            MatchPostGameUI ui = root.GetComponentInChildren<MatchPostGameUI>(true);
            SerializedObject serialized = new SerializedObject(ui);
            GameObject oldResult = serialized.FindProperty("_resultRoot").objectReferenceValue as GameObject;
            if (oldResult) UnityEngine.Object.DestroyImmediate(oldResult);
            CreateResultSummary(ui, ui.transform);
            PrefabUtility.SaveAsPrefabAsset(root, StagePrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static GameObject CreateResultSummary(MatchPostGameUI ui, Transform parent)
    {
        Color background = new Color32(19, 20, 22, 255);
        Color cardColor = new Color32(31, 32, 36, 255);
        Color rowColor = new Color32(48, 48, 52, 255);
        Color muted = new Color32(184, 187, 194, 255);
        Color accent = new Color32(244, 192, 72, 255);
        GameObject root = UiChild(parent, "最终结算");
        Stretch(root.GetComponent<RectTransform>());
        root.AddComponent<Image>().color = background;
        RectTransform card = UiChild(root.transform, "比赛总结面板").GetComponent<RectTransform>();
        card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
        card.anchoredPosition = new Vector2(0f, 24f);
        card.sizeDelta = new Vector2(1560f, 900f);
        RoundedRectGraphic cardGraphic = card.gameObject.AddComponent<RoundedRectGraphic>();
        cardGraphic.Radius = 24f;
        cardGraphic.color = cardColor;

        RectTransform avatar = ResultBox(card, "玩家头像边框", 48f, 40f, 88f, 88f, 20f, rowColor);
        avatar.gameObject.AddComponent<Mask>().showMaskGraphic = true;
        Image portrait = CreateImage(avatar, "玩家头像", Color.white);
        Stretch(portrait.rectTransform);
        portrait.preserveAspect = true;
        portrait.raycastTarget = false;
        TMP_Text fallback = ResultText(avatar, "头像占位", "?", 36f, 0f, 0f, 88f, 88f, Color.white);
        fallback.alignment = TextAlignmentOptions.Center;
        TMP_Text name = ResultText(card, "玩家名字", "玩家", 34f, 160f, 56f, 300f, 50f, Color.white);
        name.fontStyle = FontStyles.Bold;
        TMP_Text title = ResultText(card, "结算标题", "比赛总结", 54f, 480f, 42f, 600f, 82f, accent);
        title.alignment = TextAlignmentOptions.Center;
        title.fontStyle = FontStyles.Bold;
        ResultBox(card, "页眉分界线", 48f, 151f, 1464f, 2f, 1f, rowColor);
        ResultText(card, "熟练度标题", "枪械熟练度", 27f, 48f, 176f, 600f, 42f, Color.white).fontStyle = FontStyles.Bold;

        RectTransform viewport = UiChild(card, "熟练度滚动视口").GetComponent<RectTransform>();
        ResultRect(viewport, 48f, 232f, 1464f, 358f);
        viewport.gameObject.AddComponent<RectMask2D>();
        Image scrollHit = viewport.gameObject.AddComponent<Image>();
        scrollHit.color = Color.clear;
        ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 38f;
        scroll.viewport = viewport;
        RectTransform content = UiChild(viewport, "枪械奖励列表").GetComponent<RectTransform>();
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.sizeDelta = Vector2.zero;
        VerticalLayoutGroup layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 12f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = content;
        RectTransform template = ResultBox(content, "枪械熟练度行模板", 0f, 0f, 1464f, 108f, 14f, rowColor);
        LayoutElement rowLayout = template.gameObject.AddComponent<LayoutElement>();
        rowLayout.minHeight = rowLayout.preferredHeight = 108f;
        Image icon = CreateImage(template, "枪械剪影", Color.white);
        ResultRect(icon.rectTransform, 24f, 22f, 184f, 64f);
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        ResultText(template, "枪械名称", "枪械", 26f, 246f, 12f, 770f, 40f, Color.white);
        ResultText(template, "熟练度等级", "Lv.1", 24f, 1078f, 12f, 120f, 40f, Color.white);
        TMP_Text rewardGain = ResultText(template, "本局经验", "+0  XP", 25f, 1200f, 12f, 240f, 40f, accent);
        rewardGain.alignment = TextAlignmentOptions.Right;
        rewardGain.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rewardGain.rectTransform.anchoredPosition = new Vector2(1320f, -32f);
        RectTransform track = ResultBox(template, "熟练度进度", 246f, 68f, 1012f, 12f, 6f, new Color32(25, 26, 29, 255));
        Slider progress = track.gameObject.AddComponent<Slider>();
        progress.interactable = false;
        progress.transition = Selectable.Transition.None;
        progress.navigation = new Navigation { mode = Navigation.Mode.None };
        RectTransform fill = UiChild(track, "填充").GetComponent<RectTransform>();
        Stretch(fill);
        RoundedRectGraphic fillGraphic = fill.gameObject.AddComponent<RoundedRectGraphic>();
        fillGraphic.Radius = 6f;
        fillGraphic.color = accent;
        fillGraphic.raycastTarget = false;
        progress.fillRect = fill;
        progress.targetGraphic = fillGraphic;
        progress.minValue = 0f;
        progress.maxValue = 1f;
        ResultText(template, "等级经验", "0 / 80", 18f, 1276f, 55f, 164f, 38f, Color.white).alignment = TextAlignmentOptions.Right;
        template.gameObject.SetActive(false);
        TMP_Text empty = ResultText(viewport, "无枪械经验", "本局暂无枪械熟练度收益", 24f, 0f, 90f, 1464f, 80f, Color.white);
        empty.alignment = TextAlignmentOptions.Center;

        ResultBox(card, "数据分界线", 48f, 620f, 1464f, 2f, 1f, rowColor);
        TMP_Text[] values = new TMP_Text[3];
        string[] captions = { "击杀", "死亡", "助攻" };
        for (int i = 0; i < 3; i++)
        {
            float x = 48f + i * 496f;
            RectTransform stat = UiChild(card, captions[i] + "统计").GetComponent<RectTransform>();
            ResultRect(stat, x, 650f, 472f, 190f);
            TMP_Text statLabel = ResultText(stat, "名称", captions[i], 26f, 0f, 20f, 472f, 38f, Color.white);
            statLabel.alignment = TextAlignmentOptions.Center;
            values[i] = ResultText(stat, "数值", "0", 78f, 0f, 64f, 472f, 110f, i == 0 ? accent : Color.white);
            values[i].alignment = TextAlignmentOptions.Center;
            values[i].fontStyle = FontStyles.Bold;
        }
        GameObject buttonLayer = UiChild(root.transform, "结算按钮层");
        Stretch(buttonLayer.GetComponent<RectTransform>());
        Canvas buttonCanvas = buttonLayer.AddComponent<Canvas>();
        buttonCanvas.overrideSorting = true;
        buttonCanvas.sortingOrder = 7200;
        buttonLayer.AddComponent<GraphicRaycaster>();
        Button returnButton = CreateButton(buttonLayer.transform, "确认返回大厅", accent);
        RectTransform returnRect = returnButton.GetComponent<RectTransform>();
        returnRect.anchorMin = returnRect.anchorMax = new Vector2(1f, 0f);
        returnRect.pivot = new Vector2(1f, 0f);
        returnRect.anchoredPosition = new Vector2(-180f, 24f);
        returnRect.sizeDelta = new Vector2(300f, 62f);
        UnityEngine.Object.DestroyImmediate(returnButton.GetComponent<Image>());
        RoundedRectGraphic buttonGraphic = returnButton.gameObject.AddComponent<RoundedRectGraphic>();
        buttonGraphic.Radius = 12f;
        buttonGraphic.color = accent;
        returnButton.targetGraphic = buttonGraphic;
        TMP_Text buttonLabel = returnButton.GetComponentInChildren<TMP_Text>();
        buttonLabel.fontSize = 24f;
        buttonLabel.color = new Color32(27, 25, 20, 255);
        buttonLabel.transform.SetAsLastSibling();
        TMP_Text prompt = ResultText(buttonLayer.transform, "战绩按键提示", "战绩按键 · 查看对局战绩", 21f, 180f, 0f, 950f, 62f, muted);
        prompt.rectTransform.anchorMin = prompt.rectTransform.anchorMax = new Vector2(0f, 0f);
        prompt.rectTransform.pivot = Vector2.zero;
        prompt.rectTransform.anchoredPosition = new Vector2(180f, 24f);
        RectTransform scoreboard = UiChild(root.transform, "赛后战绩层").GetComponent<RectTransform>();
        Stretch(scoreboard);
        Canvas scoreboardCanvas = scoreboard.gameObject.AddComponent<Canvas>();
        scoreboardCanvas.overrideSorting = true;
        scoreboardCanvas.sortingOrder = 7100;
        scoreboard.gameObject.AddComponent<GraphicRaycaster>();

        SerializedObject serialized = new SerializedObject(ui);
        string[] fields = { "_resultRoot", "_returnButton", "_scoreboardRoot", "_resultPortrait", "_resultPortraitFallback", "_resultPlayerName", "_resultKills", "_resultDeaths", "_resultAssists", "_scoreboardPrompt", "_weaponRewardContent", "_weaponRewardTemplate", "_emptyWeaponRewards", "_weaponRewardScroll" };
        UnityEngine.Object[] objects = { root, returnButton, scoreboard, portrait, fallback, name, values[0], values[1], values[2], prompt, content, template, empty.gameObject, scroll };
        for (int i = 0; i < fields.Length; i++) serialized.FindProperty(fields[i]).objectReferenceValue = objects[i];
        serialized.ApplyModifiedPropertiesWithoutUndo();
        root.SetActive(false);
        return root;
    }

    private static void ResultRect(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static RectTransform ResultBox(Transform parent, string name, float x, float y,
        float width, float height, float radius, Color color)
    {
        RectTransform rect = UiChild(parent, name).GetComponent<RectTransform>();
        ResultRect(rect, x, y, width, height);
        RoundedRectGraphic graphic = rect.gameObject.AddComponent<RoundedRectGraphic>();
        graphic.Radius = radius;
        graphic.color = color;
        graphic.raycastTarget = false;
        return rect;
    }

    private static TMP_Text ResultText(Transform parent, string name, string value, float fontSize,
        float x, float y, float width, float height, Color color)
    {
        TMP_Text text = CreateText(parent, name, fontSize, TextAlignmentOptions.MidlineLeft);
        ResultRect(text.rectTransform, x, y, width, height);
        text.text = value;
        text.color = color;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
        return text;
    }

    private static GameObject CreateReplayPlayerCard(
        Transform parent,
        out Image portrait,
        out TMP_Text playerName,
        out TMP_Text kda)
    {
        GameObject card = UiChild(parent, "回放玩家卡片");
        RectTransform rect = card.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(1f, 0.5f);
        rect.anchorMax = new Vector2(1f, 0.5f);
        rect.pivot = new Vector2(1f, 0.5f);
        rect.anchoredPosition = new Vector2(-42f, -40f);
        rect.sizeDelta = new Vector2(360f, 430f);
        RoundedRectGraphic border = card.AddComponent<RoundedRectGraphic>();
        border.Radius = 30f;
        border.color = new Color(0.79f, 0.82f, 0.86f, 0.98f);
        border.raycastTarget = false;

        GameObject fill = UiChild(rect, "灰色圆角底板");
        RectTransform fillRect = fill.GetComponent<RectTransform>();
        Stretch(fillRect);
        fillRect.offsetMin = new Vector2(4f, 4f);
        fillRect.offsetMax = new Vector2(-4f, -4f);
        RoundedRectGraphic fillGraphic = fill.AddComponent<RoundedRectGraphic>();
        fillGraphic.Radius = 27f;
        fillGraphic.color = new Color(0.19f, 0.21f, 0.24f, 0.94f);
        fillGraphic.raycastTarget = false;

        GameObject portraitBorder = UiChild(rect, "圆形头像边框");
        RectTransform portraitBorderRect = portraitBorder.GetComponent<RectTransform>();
        portraitBorderRect.anchorMin = new Vector2(0.5f, 1f);
        portraitBorderRect.anchorMax = new Vector2(0.5f, 1f);
        portraitBorderRect.pivot = new Vector2(0.5f, 1f);
        portraitBorderRect.anchoredPosition = new Vector2(0f, -38f);
        portraitBorderRect.sizeDelta = new Vector2(214f, 214f);
        RoundedRectGraphic portraitRim = portraitBorder.AddComponent<RoundedRectGraphic>();
        portraitRim.Radius = 107f;
        portraitRim.color = new Color(0.84f, 0.86f, 0.89f, 1f);
        portraitRim.raycastTarget = false;

        GameObject maskObject = UiChild(portraitBorderRect, "圆形头像遮罩");
        RectTransform maskRect = maskObject.GetComponent<RectTransform>();
        Stretch(maskRect);
        maskRect.offsetMin = new Vector2(5f, 5f);
        maskRect.offsetMax = new Vector2(-5f, -5f);
        RoundedRectGraphic maskGraphic = maskObject.AddComponent<RoundedRectGraphic>();
        maskGraphic.Radius = 102f;
        maskGraphic.color = new Color(0.32f, 0.35f, 0.39f, 1f);
        maskGraphic.raycastTarget = false;
        maskObject.AddComponent<Mask>().showMaskGraphic = true;
        portrait = CreateImage(maskRect, "玩家头像", Color.white);
        Stretch(portrait.rectTransform);
        portrait.raycastTarget = false;
        portrait.gameObject.SetActive(false);

        TMP_Text fallback = CreateText(maskRect, "头像缺失占位", 54f, TextAlignmentOptions.Center);
        Stretch(fallback.rectTransform);
        fallback.color = new Color(0.9f, 0.91f, 0.93f, 1f);
        fallback.fontStyle = FontStyles.Bold;

        playerName = CreateText(rect, "红色斜体玩家名", 38f, TextAlignmentOptions.Center);
        RectTransform nameRect = playerName.rectTransform;
        nameRect.anchorMin = new Vector2(0.5f, 1f);
        nameRect.anchorMax = new Vector2(0.5f, 1f);
        nameRect.pivot = new Vector2(0.5f, 1f);
        nameRect.anchoredPosition = new Vector2(0f, -276f);
        nameRect.sizeDelta = new Vector2(320f, 62f);
        playerName.color = new Color(0.98f, 0.25f, 0.3f, 1f);
        playerName.fontStyle = FontStyles.Bold | FontStyles.Italic;
        ConfigureSingleLineText(playerName);

        kda = CreateText(rect, "历史KDA", 27f, TextAlignmentOptions.Center);
        RectTransform kdaRect = kda.rectTransform;
        kdaRect.anchorMin = new Vector2(0.5f, 1f);
        kdaRect.anchorMax = new Vector2(0.5f, 1f);
        kdaRect.pivot = new Vector2(0.5f, 1f);
        kdaRect.anchoredPosition = new Vector2(0f, -355f);
        kdaRect.sizeDelta = new Vector2(324f, 46f);
        kda.color = new Color(0.94f, 0.95f, 0.96f, 1f);
        ConfigureSingleLineText(kda);
        card.SetActive(false);
        return card;
    }

    private static Image CreateFullscreenOverlay(
        Transform parent,
        string canvasName,
        string imageName,
        Color color,
        int sortingOrder)
    {
        GameObject overlayCanvasObject = new GameObject(
            canvasName,
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));
        overlayCanvasObject.transform.SetParent(parent, false);
        Canvas overlayCanvas = overlayCanvasObject.GetComponent<Canvas>();
        overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        overlayCanvas.overrideSorting = true;
        overlayCanvas.sortingOrder = sortingOrder;
        CanvasScaler scaler = overlayCanvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        Image image = CreateImage(overlayCanvasObject.transform, imageName, color);
        Stretch(image.rectTransform);
        return image;
    }

    private static void RegisterAddressables()
    {
        AddressableAssetSettings settings =
            AddressableAssetSettingsDefaultObject.GetSettings(true);
        AddressableAssetGroup group = settings.FindGroup("Local_Common") ??
            settings.DefaultGroup;
        Register(settings, group, StagePrefabPath, StageAddress);
        Register(settings, group, NameplatePrefabPath, NameplateAddress);
        Register(settings, group, "Assets/A_Scenes/Lobby.unity", LobbySceneAddress);
        EditorUtility.SetDirty(settings);
    }

    private static void ConfigurePlayerHudGate()
    {
        const string playerHudPath = "Assets/Prefabs/UI/PlayerHUD/PlayerHUD.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(playerHudPath);
        try
        {
            MatchHudPresentationGate gate = root.GetComponent<MatchHudPresentationGate>();
            if (!gate)
            {
                gate = root.AddComponent<MatchHudPresentationGate>();
            }
            string[] gameplayNames =
            {
                "十字准心",
                "左下角携带与防护",
                "观战界面",
                "回合开场提示",
                "左上角存活人数"
            };
            SerializedObject serialized = new SerializedObject(gate);
            SerializedProperty roots = serialized.FindProperty("_gameplayRoots");
            roots.arraySize = gameplayNames.Length;
            for (int i = 0; i < gameplayNames.Length; i++)
            {
                Transform child = root.transform.Find(gameplayNames[i]);
                roots.GetArrayElementAtIndex(i).objectReferenceValue =
                    child ? child.gameObject : null;
            }
            Transform scoreboard = root.transform.Find("战绩与比分");
            serialized.FindProperty("_scoreboardRoot").objectReferenceValue =
                scoreboard ? scoreboard.gameObject : null;
            serialized.FindProperty("_combatHud").objectReferenceValue =
                root.GetComponent<PlayerCombatHudUI>();
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, playerHudPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void Register(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        string path,
        string address)
    {
        string guid = AssetDatabase.AssetPathToGUID(path);
        if (string.IsNullOrWhiteSpace(guid))
        {
            Debug.LogError("无法登记赛后资源，路径不存在：" + path);
            return;
        }
        AddressableAssetEntry entry = settings.CreateOrMoveEntry(guid, group, false, false);
        entry.SetAddress(address, false);
        entry.SetLabel("type.match", true, true, false);
    }

    private static void BindFirstAnimationTrack(
        PlayableDirector director,
        TimelineAsset timeline,
        Transform target)
    {
        foreach (TrackAsset track in timeline.GetOutputTracks())
        {
            if (track is AnimationTrack)
            {
                director.SetGenericBinding(track, target);
                return;
            }
        }
    }

    private static void ConfigureCameraRig(
        TimelineCamRig rig,
        Transform target,
        Camera camera)
    {
        rig.target = target;
        rig.autoFollow = false;
        Vector3 relative = camera.transform.position - target.position;
        rig.height = relative.y;
        rig.distance = new Vector2(relative.x, relative.z).magnitude;
        rig.lookHeight = 1.2f;
        rig.SyncParamsFromCamera();
    }

    private static void BindCameraTrack(
        PlayableDirector director,
        TimelineAsset timeline,
        TimelineCamRig rig)
    {
        foreach (TrackAsset track in timeline.GetOutputTracks())
        {
            if (track is CameraTimelineTrack cameraTrack)
            {
                director.SetGenericBinding(cameraTrack, rig);
            }
        }
    }

    private static void ConfigurePresentationCameraCulling(Camera camera)
    {
        int thirdPersonLayer = LayerMask.NameToLayer("ThirdPersonBody");
        int firstPersonLayer = LayerMask.NameToLayer("FirstPersonArms");
        if (thirdPersonLayer >= 0)
        {
            camera.cullingMask &= ~(1 << thirdPersonLayer);
        }
        if (firstPersonLayer >= 0)
        {
            camera.cullingMask &= ~(1 << firstPersonLayer);
        }
    }

    private static void SetPositionCurve(
        AnimationClip clip,
        string property,
        float start,
        float end,
        float duration)
    {
        AnimationCurve curve = AnimationCurve.EaseInOut(0f, start, duration, end);
        AnimationUtility.SetEditorCurve(
            clip,
            EditorCurveBinding.FloatCurve(string.Empty, typeof(Transform), property),
            curve);
    }

    private static Camera CreateCamera(Transform parent, string name)
    {
        GameObject cameraObject = new GameObject(name, typeof(Camera), typeof(AudioListener));
        cameraObject.transform.SetParent(parent, false);
        Camera camera = cameraObject.GetComponent<Camera>();
        camera.fieldOfView = 48f;
        camera.nearClipPlane = 0.05f;
        camera.enabled = false;
        cameraObject.GetComponent<AudioListener>().enabled = false;
        return camera;
    }

    private static Image CreateImage(Transform parent, string name, Color color)
    {
        GameObject gameObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        gameObject.transform.SetParent(parent, false);
        Image image = gameObject.GetComponent<Image>();
        image.color = color;
        return image;
    }

    private static TMP_Text CreateText(
        Transform parent,
        string name,
        float size,
        TextAlignmentOptions alignment)
    {
        GameObject gameObject = new GameObject(
            name,
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        gameObject.transform.SetParent(parent, false);
        TMP_Text text = gameObject.GetComponent<TMP_Text>();
        TMP_FontAsset uiFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(UiFontPath);
        if (uiFont) text.font = uiFont;
        text.fontSize = size;
        text.alignment = alignment;
        text.color = Color.white;
        return text;
    }

    private static void ConfigureSingleLineText(TMP_Text text)
    {
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
        text.maxVisibleLines = 1;
    }

    private static Slider CreateSlider(Transform parent, string name)
    {
        GameObject root = new GameObject(name, typeof(RectTransform), typeof(Slider));
        root.transform.SetParent(parent, false);
        RectTransform rect = root.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(0f, 0f);
        rect.pivot = new Vector2(0f, 0f);
        rect.sizeDelta = new Vector2(480f, 28f);
        Image background = CreateImage(root.transform, "底色", new Color(0f, 0f, 0f, 0.75f));
        Stretch(background.rectTransform);
        Image fill = CreateImage(root.transform, "血量填充", new Color(0.25f, 0.62f, 1f, 1f));
        Stretch(fill.rectTransform);
        Slider slider = root.GetComponent<Slider>();
        slider.fillRect = fill.rectTransform;
        slider.targetGraphic = fill;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = 1f;
        slider.interactable = false;
        return slider;
    }

    private static Button CreateButton(Transform parent, string name, Color color)
    {
        Image image = CreateImage(parent, name, color);
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1f, 1f, 1f, 0.82f);
        colors.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
        button.colors = colors;
        TMP_Text text = CreateText(button.transform, "文字", 30f, TextAlignmentOptions.Center);
        text.text = name;
        text.color = Color.black;
        text.fontStyle = FontStyles.Bold;
        Stretch(text.rectTransform);
        return button;
    }

    private static GameObject Child(Transform parent, string name)
    {
        GameObject child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child;
    }

    private static GameObject UiChild(Transform parent, string name)
    {
        GameObject child = new GameObject(name, typeof(RectTransform));
        child.transform.SetParent(parent, false);
        return child;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void AssignArray(SerializedProperty property, Transform[] values)
    {
        property.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }

    private static AnimationClip LoadAnimationClip(string assetPath, string clipName)
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is AnimationClip clip && clip.name == clipName)
            {
                return clip;
            }
        }
        Debug.LogError($"赛后展示缺少动作 {clipName}：{assetPath}");
        return null;
    }

    private static void EnsureFolder(string parent, string child)
    {
        string path = parent + "/" + child;
        if (!AssetDatabase.IsValidFolder(path))
        {
            AssetDatabase.CreateFolder(parent, child);
        }
    }

    private static void EnsureLayer(string layerName)
    {
        if (LayerMask.NameToLayer(layerName) >= 0) return;
        SerializedObject tags = new SerializedObject(
            AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty layers = tags.FindProperty("layers");
        for (int i = 8; i < 32; i++)
        {
            SerializedProperty layer = layers.GetArrayElementAtIndex(i);
            if (!string.IsNullOrWhiteSpace(layer.stringValue)) continue;
            layer.stringValue = layerName;
            tags.ApplyModifiedPropertiesWithoutUndo();
            return;
        }
        Debug.LogWarning("没有空闲 Layer，赛后预热仍保持 inactive，但未分配专用层。");
    }
}
