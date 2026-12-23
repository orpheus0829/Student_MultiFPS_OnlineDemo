using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UI;

public static class SpectatorContentBuilder
{
    private const string PlayerPrefabPath = "Assets/Prefabs/Characters/Player.prefab";
    private const string HudPrefabPath = "Assets/Prefabs/UI/PlayerHUD/PlayerHUD.prefab";
    private const string AssetFolder = "Assets/Resource/UI/Spectator";
    private const string ControllerPath = AssetFolder + "/SpectatorOverlay.controller";
    private const string HiddenClipPath = AssetFolder + "/Spectator_Hidden.anim";
    private const string ShowClipPath = AssetFolder + "/Spectator_Show.anim";
    private const string ExitClipPath = AssetFolder + "/Spectator_RespawnExit.anim";
    private const string FontPath = "Assets/Resource/Fonts/NotoSansSC/NotoSansSC SDF.asset";

    [MenuItem("GunDemo/比赛/安装本地观战与附身系统")]
    public static void Build()
    {
        if (Application.isPlaying) throw new System.InvalidOperationException("请先退出播放模式。");
        EnsureFolders();
        AnimatorController controller = BuildAnimator();
        ConfigurePlayerPrefab();
        ConfigureHudPrefab(controller);
        ConfigureEnvironmentPrefab();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("已安装本地观战、10 秒复活、AI 附身、真实 HUD 层级和退场黑屏动画。");
    }

    private static void EnsureFolders()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resource/UI"))
            AssetDatabase.CreateFolder("Assets/Resource", "UI");
        if (!AssetDatabase.IsValidFolder(AssetFolder))
            AssetDatabase.CreateFolder("Assets/Resource/UI", "Spectator");
    }

    private static AnimatorController BuildAnimator()
    {
        DeleteIfExists(ControllerPath);
        DeleteIfExists(HiddenClipPath);
        DeleteIfExists(ShowClipPath);
        DeleteIfExists(ExitClipPath);

        AnimationClip hidden = CreateClip("观战界面_隐藏", 0f, 0f, 0f, HiddenClipPath);
        AnimationClip show = CreateClip("观战界面_显示", 1f, 0f, 0f, ShowClipPath);
        AnimationClip exit = CreateExitClip();

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState hiddenState = machine.AddState("Hidden");
        hiddenState.motion = hidden;
        AnimatorState showState = machine.AddState("Spectating");
        showState.motion = show;
        AnimatorState exitState = machine.AddState("RespawnExit");
        exitState.motion = exit;
        machine.defaultState = hiddenState;
        EditorUtility.SetDirty(controller);
        return controller;
    }

    private static AnimationClip CreateClip(
        string name, float bannerAlpha, float motionX, float blackAlpha,
        string path)
    {
        AnimationClip clip = new AnimationClip { name = name, frameRate = 60f };
        SetConstant(clip, "观战横幅", typeof(CanvasGroup), "m_Alpha", bannerAlpha);
        SetConstant(clip, "观战横幅/文字裁切区域/左移节点",
            typeof(RectTransform), "m_AnchoredPosition.x", motionX);
        SetConstant(clip, "复活黑屏画布", typeof(CanvasGroup), "m_Alpha", blackAlpha);
        AssetDatabase.CreateAsset(clip, path);
        return clip;
    }

    private static AnimationClip CreateExitClip()
    {
        const float fadeDuration = 0.72f;
        AnimationClip clip = new AnimationClip { name = "观战界面_复活退场", frameRate = 60f };
        SetCurve(clip, "观战横幅", typeof(CanvasGroup), "m_Alpha", 1f, fadeDuration, 0f);
        SetCurve(clip, "观战横幅/文字裁切区域/左移节点",
            typeof(RectTransform), "m_AnchoredPosition.x", 0f, fadeDuration, -1250f);
        SetCurve(clip, "复活黑屏画布", typeof(CanvasGroup), "m_Alpha", 0f, fadeDuration, 1f);
        AssetDatabase.CreateAsset(clip, ExitClipPath);
        return clip;
    }

    private static void SetConstant(
        AnimationClip clip, string path, System.Type type, string property, float value)
    {
        AnimationUtility.SetEditorCurve(clip,
            EditorCurveBinding.FloatCurve(path, type, property),
            AnimationCurve.Constant(0f, 0.01f, value));
    }

    private static void SetCurve(
        AnimationClip clip, string path, System.Type type, string property,
        float start, float duration, float end)
    {
        AnimationCurve curve = AnimationCurve.EaseInOut(0f, start, duration, end);
        AnimationUtility.SetEditorCurve(clip,
            EditorCurveBinding.FloatCurve(path, type, property), curve);
    }

    private static void ConfigurePlayerPrefab()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            PlayerControlAuthorityApplier applier = root.GetComponent<PlayerControlAuthorityApplier>();
            if (!applier) applier = root.AddComponent<PlayerControlAuthorityApplier>();
            PlayerViewEndpoint endpoint = root.GetComponent<PlayerViewEndpoint>();
            if (!endpoint) endpoint = root.AddComponent<PlayerViewEndpoint>();

            PlayerControlAuthorityCtrl authority = root.GetComponent<PlayerControlAuthorityCtrl>();
            PlayerLifeCtrl life = root.GetComponent<PlayerLifeCtrl>();
            FirstPersonCameraCtrl cameraController = root.GetComponentInChildren<FirstPersonCameraCtrl>(true);
            Camera viewCamera = cameraController ? cameraController.ViewCamera : root.GetComponentInChildren<Camera>(true);
            FirstPersonWeaponOverlayCtrl weaponOverlay = viewCamera
                ? viewCamera.GetComponent<FirstPersonWeaponOverlayCtrl>()
                : null;
            Set(cameraController, "_controlAuthority", authority);
            Set(applier, "_authority", authority);
            Set(applier, "_life", life);
            Set(applier, "_input", root.GetComponent<PlayerInputCtrl>());
            Set(applier, "_action", root.GetComponent<PlayerActionCtrl>());
            Set(applier, "_move", root.GetComponent<PlayerMoveCtrl>());
            Set(applier, "_aim", root.GetComponent<PlayerAimCtrl>());
            Set(applier, "_combat", root.GetComponent<WeaponCombatCtrl>());
            Set(applier, "_weaponAction", root.GetComponent<WeaponActionCtrl>());
            Set(applier, "_cameraController", cameraController);
            Set(applier, "_cameraMotion", root.GetComponentInChildren<FirstPersonCameraMotionCtrl>(true));
            Set(applier, "_viewCamera", viewCamera);
            Set(applier, "_audioListener", viewCamera ? viewCamera.GetComponent<AudioListener>() : null);
            Set(applier, "_viewEndpoint", endpoint);

            Set(endpoint, "_authority", authority);
            Set(endpoint, "_cameraController", cameraController);
            Set(endpoint, "_viewCamera", viewCamera);
            Set(endpoint, "_audioListener", viewCamera ? viewCamera.GetComponent<AudioListener>() : null);
            Set(endpoint, "_weaponView", root.GetComponent<PlayerWeaponViewCtrl>());
            Set(endpoint, "_weaponOverlay", weaponOverlay);
            Set(endpoint, "_kinemationView", root.GetComponent<PlayerKinemationViewCtrl>());
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void ConfigureHudPrefab(RuntimeAnimatorController controller)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(HudPrefabPath);
        try
        {
            Transform old = root.transform.Find("观战界面");
            if (old) Object.DestroyImmediate(old.gameObject);

            GameObject overlayObject = UiObject("观战界面", root.transform);
            Stretch(overlayObject.GetComponent<RectTransform>());
            Animator animator = overlayObject.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            SpectatorOverlayUI overlay = overlayObject.AddComponent<SpectatorOverlayUI>();

            GameObject banner = UiObject("观战横幅", overlayObject.transform);
            RectTransform bannerRect = banner.GetComponent<RectTransform>();
            Anchor(bannerRect, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(950f, 122f), new Vector2(42f, -104f), new Vector2(0f, 1f));
            CanvasGroup bannerGroup = banner.AddComponent<CanvasGroup>();
            bannerGroup.alpha = 0f;
            bannerGroup.interactable = false;
            bannerGroup.blocksRaycasts = false;

            GameObject mask = UiObject("文字裁切区域", banner.transform);
            Stretch(mask.GetComponent<RectTransform>());
            mask.AddComponent<RectMask2D>();
            GameObject motion = UiObject("左移节点", mask.transform);
            Stretch(motion.GetComponent<RectTransform>());
            RectTransform motionRect = motion.GetComponent<RectTransform>();

            GameObject content = UiObject("信息纵向布局", motion.transform);
            Stretch(content.GetComponent<RectTransform>());
            VerticalLayoutGroup vertical = content.AddComponent<VerticalLayoutGroup>();
            vertical.childAlignment = TextAnchor.UpperLeft;
            vertical.spacing = 2f;
            vertical.childControlWidth = true;
            vertical.childControlHeight = true;
            vertical.childForceExpandWidth = true;
            vertical.childForceExpandHeight = false;

            TMP_Text spectatorText = AddText(
                content.transform, "观战信息", 48f, TextAlignmentOptions.MidlineLeft, 930f, 68f);
            spectatorText.text = "观战中：队友名字    复活：8";
            spectatorText.outlineColor = Color.black;
            spectatorText.outlineWidth = 0.2f;

            GameObject prompt = UiObject("操作提示行", content.transform);
            CanvasGroup promptGroup = prompt.AddComponent<CanvasGroup>();
            promptGroup.alpha = 0f;
            promptGroup.interactable = false;
            promptGroup.blocksRaycasts = false;
            LayoutElement promptElement = prompt.AddComponent<LayoutElement>();
            promptElement.preferredWidth = 930f;
            promptElement.preferredHeight = 38f;
            HorizontalLayoutGroup promptLayout = prompt.AddComponent<HorizontalLayoutGroup>();
            promptLayout.childAlignment = TextAnchor.MiddleLeft;
            promptLayout.spacing = 0f;
            promptLayout.childControlWidth = true;
            promptLayout.childControlHeight = true;
            promptLayout.childForceExpandWidth = false;
            promptLayout.childForceExpandHeight = false;

            GameObject switchPrompt = CreateHorizontalGroup(
                prompt.transform, "切换观战提示", 185f, 36f, out CanvasGroup switchGroup);
            TMP_Text switchPromptText = AddText(
                switchPrompt.transform, "切换观战文字", 21f, TextAlignmentOptions.MidlineLeft, 185f, 36f);
            switchPromptText.text = "[A]/[D]切换观战";

            GameObject possessPrompt = CreateHorizontalGroup(
                prompt.transform, "附身提示", 76f, 36f, out CanvasGroup possessGroup);
            TMP_Text possessPromptText = AddText(
                possessPrompt.transform, "附身文字", 21f, TextAlignmentOptions.MidlineLeft, 76f, 36f);
            possessPromptText.text = "[E]附身";

            Color promptColor = new Color(0.66f, 0.66f, 0.66f, 0.94f);
            foreach (TMP_Text text in prompt.GetComponentsInChildren<TMP_Text>())
                text.color = promptColor;

            GameObject blackCanvasObject = UiObject("复活黑屏画布", overlayObject.transform);
            Stretch(blackCanvasObject.GetComponent<RectTransform>());
            Canvas blackCanvas = blackCanvasObject.AddComponent<Canvas>();
            blackCanvas.overrideSorting = true;
            blackCanvas.sortingOrder = 6000;
            CanvasGroup blackoutGroup = blackCanvasObject.AddComponent<CanvasGroup>();
            blackoutGroup.alpha = 0f;
            blackoutGroup.interactable = false;
            blackoutGroup.blocksRaycasts = false;
            GameObject blackObject = UiObject("黑屏遮罩", blackCanvasObject.transform);
            Stretch(blackObject.GetComponent<RectTransform>());
            Image black = blackObject.AddComponent<Image>();
            black.color = Color.black;
            black.raycastTarget = false;

            Set(overlay, "_bannerGroup", bannerGroup);
            Set(overlay, "_spectatorText", spectatorText);
            Set(overlay, "_operationPrompt", promptGroup);
            Set(overlay, "_switchPrompt", switchGroup);
            Set(overlay, "_possessPrompt", possessGroup);
            Set(overlay, "_switchPromptText", switchPromptText);
            Set(overlay, "_possessPromptText", possessPromptText);
            Set(overlay, "_animator", animator);
            Set(overlay, "_blackoutGroup", blackoutGroup);
            Set(overlay, "_motionRoot", motionRect);
            PrefabUtility.SaveAsPrefabAsset(root, HudPrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void ConfigureEnvironmentPrefab()
    {
        const string path = "Assets/Prefabs/Gameplay/PlayerRequiredEnvironment.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            LocalPlayerSpectatorCtrl spectator = root.GetComponent<LocalPlayerSpectatorCtrl>();
            if (!spectator) spectator = root.AddComponent<LocalPlayerSpectatorCtrl>();
            PlayerRequiredEnvironmentCtrl environment = root.GetComponent<PlayerRequiredEnvironmentCtrl>();
            SpectatorOverlayUI overlay = root.GetComponentInChildren<SpectatorOverlayUI>(true);
            Set(spectator, "_environment", environment);
            Set(spectator, "_overlay", overlay);
            SetFloat(spectator, "_deathCameraDuration", 3f);
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static GameObject CreateHorizontalGroup(
        Transform parent,
        string name,
        float preferredWidth,
        float preferredHeight,
        out CanvasGroup group)
    {
        GameObject instance = UiObject(name, parent);
        group = instance.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;
        LayoutElement element = instance.AddComponent<LayoutElement>();
        element.preferredWidth = preferredWidth;
        element.preferredHeight = preferredHeight;
        HorizontalLayoutGroup layout = instance.AddComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.spacing = 0f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        return instance;
    }

    private static TMP_Text AddText(
        Transform parent,
        string name,
        float size,
        TextAlignmentOptions alignment,
        float preferredWidth = 70f,
        float preferredHeight = 38f)
    {
        GameObject textObject = UiObject(name, parent);
        TextMeshProUGUI text = textObject.AddComponent<TextMeshProUGUI>();
        text.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        text.fontSize = size;
        text.alignment = alignment;
        text.color = Color.white;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        LayoutElement layout = textObject.AddComponent<LayoutElement>();
        layout.preferredHeight = preferredHeight;
        layout.preferredWidth = preferredWidth;
        return text;
    }

    private static GameObject UiObject(string name, Transform parent)
    {
        GameObject instance = new GameObject(name, typeof(RectTransform));
        instance.transform.SetParent(parent, false);
        return instance;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void Anchor(RectTransform rect, Vector2 min, Vector2 max,
        Vector2 size, Vector2 position, Vector2 pivot)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        rect.pivot = pivot;
    }

    private static void Set(Object target, string property, Object value)
    {
        if (!target) return;
        SerializedObject serialized = new SerializedObject(target);
        SerializedProperty field = serialized.FindProperty(property);
        if (field != null) field.objectReferenceValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetFloat(Object target, string property, float value)
    {
        if (!target) return;
        SerializedObject serialized = new SerializedObject(target);
        SerializedProperty field = serialized.FindProperty(property);
        if (field != null) field.floatValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void DeleteIfExists(string path)
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(path)) AssetDatabase.DeleteAsset(path);
    }
}
