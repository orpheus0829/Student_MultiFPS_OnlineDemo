#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class GameplayChatContentBuilder
{
    private const string HudPath = "Assets/Prefabs/UI/PlayerHUD/PlayerHUD.prefab";
    private const string FontPath = "Assets/Resource/Fonts/NotoSansSC/NotoSansSC SDF.asset";

    [MenuItem("GunDemo/UI/安装大厅与战斗聊天框")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new System.InvalidOperationException("请先退出播放模式。");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (!font) throw new System.InvalidOperationException("缺少 NotoSansSC 字体。");
        GameObject root = PrefabUtility.LoadPrefabContents(HudPath);
        try
        {
            Transform old = root.transform.Find("聊天框");
            if (old) Object.DestroyImmediate(old.gameObject);
            GameObject canvasObject = Rect("聊天框", root.transform);
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 6100;
            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>();
            RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
            canvasRect.anchorMin = Vector2.zero;
            canvasRect.anchorMax = Vector2.one;
            canvasRect.offsetMin = Vector2.zero;
            canvasRect.offsetMax = Vector2.zero;
            GameplayChatUI chat = canvasObject.AddComponent<GameplayChatUI>();

            GameObject history = Rect("聊天记录", canvasObject.transform);
            Position(history, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(32f, 236f), new Vector2(560f, 282f));
            Image historyBackground = history.AddComponent<Image>();
            historyBackground.color = new Color(0f, 0f, 0f, 0.52f);
            CanvasGroup historyGroup = history.AddComponent<CanvasGroup>();
            ScrollRect scroll = history.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true;
            scroll.decelerationRate = 0.16f;
            scroll.scrollSensitivity = 45f;

            GameObject viewport = Rect("滚动视口", history.transform);
            Stretch(viewport.GetComponent<RectTransform>());
            viewport.AddComponent<RectMask2D>();
            Image viewportGraphic = viewport.AddComponent<Image>();
            viewportGraphic.color = new Color(0f, 0f, 0f, 0f);
            scroll.viewport = viewport.GetComponent<RectTransform>();
            GameObject content = Rect("聊天条目", viewport.transform);
            RectTransform contentRect = content.GetComponent<RectTransform>();
            contentRect.anchorMin = Vector2.zero;
            contentRect.anchorMax = Vector2.right;
            contentRect.pivot = new Vector2(0.5f, 0f);
            contentRect.anchoredPosition = new Vector2(0f, 4f);
            contentRect.sizeDelta = new Vector2(-24f, 0f);
            VerticalLayoutGroup layout = content.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(8, 8, 0, 4);
            layout.spacing = 3f;
            layout.childAlignment = TextAnchor.LowerLeft;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = contentRect;
            TMP_Text template = Text("消息模板", content.transform, font, 25f);
            template.alignment = TextAlignmentOptions.Left;
            template.textWrappingMode = TextWrappingModes.Normal;
            template.gameObject.AddComponent<LayoutElement>().minHeight = 31f;
            template.gameObject.SetActive(false);

            GameObject inputRoot = Rect("聊天输入框", canvasObject.transform);
            Position(inputRoot, Vector2.zero, Vector2.zero,
                new Vector2(32f, 194f), new Vector2(560f, 42f));
            Image inputBackground = inputRoot.AddComponent<Image>();
            inputBackground.color = new Color(0f, 0f, 0f, 0.82f);
            TMP_Text channel = Text("频道", inputRoot.transform, font, 25f);
            Position(channel.gameObject, Vector2.zero, Vector2.zero,
                new Vector2(10f, 2f), new Vector2(104f, 38f));
            channel.alignment = TextAlignmentOptions.MidlineLeft;
            channel.text = "[队伍]";
            channel.color = new Color32(90, 168, 255, 255);
            TMP_InputField input = inputRoot.AddComponent<TMP_InputField>();
            GameObject textArea = Rect("文字区域", inputRoot.transform);
            Position(textArea, Vector2.zero, Vector2.zero,
                new Vector2(116f, 1f), new Vector2(430f, 40f));
            textArea.AddComponent<RectMask2D>();
            TMP_Text inputText = Text("输入文字", textArea.transform, font, 25f);
            Stretch(inputText.rectTransform);
            inputText.alignment = TextAlignmentOptions.MidlineLeft;
            inputText.color = Color.white;
            TMP_Text placeholder = Text("占位文字", textArea.transform, font, 23f);
            Stretch(placeholder.rectTransform);
            placeholder.alignment = TextAlignmentOptions.MidlineLeft;
            placeholder.text = "输入消息";
            placeholder.color = new Color(1f, 1f, 1f, 0.38f);
            input.textViewport = textArea.GetComponent<RectTransform>();
            input.textComponent = (TextMeshProUGUI)inputText;
            input.placeholder = placeholder;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.characterLimit = 200;
            inputRoot.SetActive(false);

            SerializedObject so = new SerializedObject(chat);
            so.FindProperty("_historyGroup").objectReferenceValue = historyGroup;
            so.FindProperty("_historyBackground").objectReferenceValue = historyBackground;
            so.FindProperty("_inputRoot").objectReferenceValue = inputRoot;
            so.FindProperty("_input").objectReferenceValue = input;
            so.FindProperty("_channelLabel").objectReferenceValue = channel;
            so.FindProperty("_historyScroll").objectReferenceValue = scroll;
            so.FindProperty("_historyContent").objectReferenceValue = contentRect;
            so.FindProperty("_entryTemplate").objectReferenceValue = template;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, HudPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("聊天框已安装在 PlayerHUD 的独立真实 Canvas 层级。");
    }

    private static GameObject Rect(string name, Transform parent)
    {
        GameObject value = new GameObject(name, typeof(RectTransform));
        value.transform.SetParent(parent, false);
        return value;
    }

    private static TMP_Text Text(string name, Transform parent, TMP_FontAsset font, float size)
    {
        GameObject value = Rect(name, parent);
        TextMeshProUGUI text = value.AddComponent<TextMeshProUGUI>();
        text.font = font;
        text.fontSize = size;
        text.raycastTarget = false;
        return text;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void Position(GameObject value, Vector2 min, Vector2 max,
        Vector2 position, Vector2 size)
    {
        RectTransform rect = value.GetComponent<RectTransform>();
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.pivot = Vector2.zero;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }
}
#endif
