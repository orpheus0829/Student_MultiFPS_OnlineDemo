#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class ScoreboardContentBuilder
{
    private const string HudPath = "Assets/Prefabs/UI/PlayerHUD/PlayerHUD.prefab";
    private const string FontPath = "Assets/Resource/Fonts/NotoSansSC/NotoSansSC SDF.asset";
    private const string BlueAvatarPath = "Assets/Resource/UI/PlayerStatus/Avatar_Blue.png";
    private const string RedAvatarPath = "Assets/Resource/UI/PlayerStatus/Avatar_Red.png";
    private const string DeadIconPath = "Assets/Resource/UI/KillIcons/KillSkull_White.png";
    private static readonly Color Dark = new Color32(15, 17, 21, 246);
    private static readonly Color Panel = new Color32(25, 28, 34, 245);
    private static readonly Color Blue = new Color32(68, 151, 255, 255);
    private static readonly Color Red = new Color32(255, 91, 82, 255);
    private static TMP_FontAsset _font;

    [MenuItem("GunDemo/UI/重新生成战绩与比分界面")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("请先退出播放模式再生成战绩界面。");
        _font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (!_font) throw new InvalidOperationException("找不到战绩界面字体。");
        GameObject root = PrefabUtility.LoadPrefabContents(HudPath);
        try
        {
            PlayerCombatHudUI hud = root.GetComponentInChildren<PlayerCombatHudUI>(true);
            if (!hud) throw new InvalidOperationException("PlayerHUD 缺少 PlayerCombatHudUI。");
            Remove(hud.transform.Find("战绩与比分"));
            Transform uiRoot = Create("战绩与比分", hud.transform).transform;
            Stretch(uiRoot as RectTransform);
            uiRoot.SetAsLastSibling();

            ScoreboardUI scoreboard = hud.GetComponent<ScoreboardUI>();
            if (!scoreboard) scoreboard = hud.gameObject.AddComponent<ScoreboardUI>();
            BuildTopScore(uiRoot, out GameObject topPanel, out TMP_Text friendly,
                out TMP_Text hostile, out TMP_Text caption, out TMP_Text progress,
                out TMP_Text timer);
            BuildScoreboard(uiRoot, out GameObject panel, out TMP_Text title,
                out TMP_Text summary, out GameObject statHeader,
                out ScoreboardPlayerRowUI[] rows);
            AssignScoreboard(scoreboard, topPanel, friendly, hostile, caption, progress,
                timer, panel, title, summary, statHeader, rows);
            BuildRoundIntro(hud);
            RebuildLobbyCount(hud);
            PrefabUtility.SaveAsPrefabAsset(root, HudPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("已生成PlayerHUD真实战绩、顶部比分与大厅人数层级。");
    }

    private static void BuildTopScore(Transform parent, out GameObject panel,
        out TMP_Text friendly, out TMP_Text hostile, out TMP_Text caption,
        out TMP_Text progress, out TMP_Text timer)
    {
        panel = CreateRounded("顶部比分", parent, Dark, 24f);
        Rect(panel.GetComponent<RectTransform>(), new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(650f, 142f),
            new Vector2(0.5f, 1f));
        CreateRounded("蓝方色块", panel.transform, new Color(Blue.r, Blue.g, Blue.b, .18f), 18f,
            new Vector2(0f, 0f), new Vector2(.25f, 1f), new Vector2(8f, 8f), new Vector2(-4f, -8f));
        CreateRounded("红方色块", panel.transform, new Color(Red.r, Red.g, Red.b, .18f), 18f,
            new Vector2(.75f, 0f), Vector2.one, new Vector2(4f, 8f), new Vector2(-8f, -8f));
        friendly = Text("蓝方比分", panel.transform, "00", 52, Blue, TextAlignmentOptions.Center,
            new Vector2(0f, .22f), new Vector2(.25f, 1f));
        hostile = Text("红方比分", panel.transform, "00", 52, Red, TextAlignmentOptions.Center,
            new Vector2(.75f, .22f), Vector2.one);
        caption = Text("模式名称", panel.transform, "团队竞技", 19,
            new Color32(202, 205, 213, 255), TextAlignmentOptions.Center,
            new Vector2(.25f, .67f), new Vector2(.75f, .96f));
        progress = Text("回合进度", panel.transform, "0/1", 27, Color.white,
            TextAlignmentOptions.Center, new Vector2(.25f, .35f), new Vector2(.75f, .71f));
        progress.fontStyle = FontStyles.Bold;
        timer = Text("本小局计时", panel.transform, "05:00", 24, Color.white,
            TextAlignmentOptions.Center, new Vector2(.25f, .04f), new Vector2(.75f, .39f));
        timer.fontStyle = FontStyles.Bold;
        panel.SetActive(false);
    }

    private static void BuildScoreboard(Transform parent, out GameObject panel,
        out TMP_Text title, out TMP_Text summary, out GameObject statHeader,
        out ScoreboardPlayerRowUI[] rows)
    {
        panel = CreateRounded("TAB战绩面板", parent, Panel, 30f);
        Rect(panel.GetComponent<RectTransform>(), new Vector2(.5f, .5f), new Vector2(.5f, .5f),
            Vector2.zero, new Vector2(1160f, 720f), new Vector2(.5f, .5f));
        Outline outline = panel.AddComponent<Outline>();
        outline.effectColor = new Color(1f, 1f, 1f, .11f);
        outline.effectDistance = new Vector2(1f, -1f);
        title = Text("标题", panel.transform, "对局战绩", 44, Color.white,
            TextAlignmentOptions.MidlineLeft, new Vector2(0f, .84f), new Vector2(.62f, 1f),
            new Vector2(42f, 0f), Vector2.zero);
        title.fontStyle = FontStyles.Bold;
        summary = Text("摘要", panel.transform, "团队竞技 · 10 名参赛者", 22,
            new Color32(168, 173, 184, 255), TextAlignmentOptions.MidlineRight,
            new Vector2(.52f, .84f), Vector2.one, Vector2.zero, new Vector2(-42f, 0f));
        GameObject divider = CreateRounded("标题分隔线", panel.transform,
            new Color(1f, 1f, 1f, .11f), 1f);
        Set(divider.GetComponent<RectTransform>(), new Vector2(0f, .835f),
            new Vector2(1f, .835f), new Vector2(34f, -1f), new Vector2(-34f, 1f));

        statHeader = Create("数据列头", panel.transform);
        Set(statHeader.GetComponent<RectTransform>(), new Vector2(0f, .75f),
            new Vector2(1f, .835f), new Vector2(34f, 0f), new Vector2(-34f, 0f));
        Text("名次", statHeader.transform, "名次", 18, Gray(), TextAlignmentOptions.Center,
            new Vector2(0f, 0f), new Vector2(.08f, 1f));
        Text("玩家", statHeader.transform, "玩家", 18, Gray(), TextAlignmentOptions.MidlineLeft,
            new Vector2(.08f, 0f), new Vector2(.56f, 1f), new Vector2(16f, 0f), Vector2.zero);
        CreateStatHeader(statHeader.transform, "击杀", "K", .56f, .65f);
        CreateStatHeader(statHeader.transform, "死亡", "D", .65f, .74f);
        CreateStatHeader(statHeader.transform, "助攻", "A", .74f, .83f);
        CreateStatHeader(statHeader.transform, "得分", "得分", .83f, 1f);

        GameObject content = Create("玩家行列表", panel.transform);
        Set(content.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, .75f),
            new Vector2(34f, 30f), new Vector2(-34f, -8f));
        VerticalLayoutGroup layout = content.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 4f;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        rows = new ScoreboardPlayerRowUI[10];
        for (int i = 0; i < rows.Length; i++) rows[i] = CreateRow(content.transform, i);
        panel.SetActive(false);
    }

    private static ScoreboardPlayerRowUI CreateRow(Transform parent, int index)
    {
        GameObject row = CreateRounded("玩家行_" + (index + 1).ToString("00"), parent,
            new Color(1f, 1f, 1f, .035f), 10f);
        LayoutElement element = row.AddComponent<LayoutElement>();
        element.preferredHeight = 45f;
        element.minHeight = 45f;
        GameObject stripeObject = Create("阵营色条", row.transform);
        Image stripe = stripeObject.AddComponent<Image>();
        stripe.color = Blue;
        stripe.raycastTarget = false;
        Set(stripe.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero,
            new Vector2(5f, 0f));
        TMP_Text rank = Text("名次", row.transform, "01", 18, Gray(), TextAlignmentOptions.Center,
            Vector2.zero, new Vector2(.08f, 1f));
        GameObject playerInfo = Create("玩家信息", row.transform);
        Set(playerInfo.GetComponent<RectTransform>(), new Vector2(.08f, 0f),
            new Vector2(.56f, 1f), new Vector2(16f, 0f), new Vector2(-8f, 0f));
        HorizontalLayoutGroup playerLayout = playerInfo.AddComponent<HorizontalLayoutGroup>();
        playerLayout.spacing = 6f;
        playerLayout.childAlignment = TextAnchor.MiddleLeft;
        playerLayout.childControlWidth = true;
        playerLayout.childControlHeight = true;
        playerLayout.childForceExpandWidth = false;
        playerLayout.childForceExpandHeight = false;
        Image portrait = Image("头像", playerInfo.transform, null, Color.white,
            Vector2.zero, Vector2.one, new Vector2(34f, 34f), new Vector2(.5f, .5f));
        portrait.preserveAspect = true;
        LayoutElement portraitLayout = portrait.gameObject.AddComponent<LayoutElement>();
        portraitLayout.preferredWidth = 34f;
        portraitLayout.preferredHeight = 34f;
        TMP_Text name = Text("玩家名", playerInfo.transform, "玩家", 20, Color.white,
            TextAlignmentOptions.MidlineLeft, Vector2.zero, Vector2.one);
        name.enableAutoSizing = true;
        name.fontSizeMin = 14f;
        name.fontSizeMax = 20f;
        name.overflowMode = TextOverflowModes.Ellipsis;
        LayoutElement nameLayout = name.gameObject.AddComponent<LayoutElement>();
        nameLayout.preferredWidth = 80f;
        nameLayout.preferredHeight = 30f;
        nameLayout.flexibleWidth = 1f;
        Image weapon = Image("战备主枪剪影", playerInfo.transform, null, Color.white,
            Vector2.zero, Vector2.one, new Vector2(96f, 30f), new Vector2(.5f, .5f));
        weapon.preserveAspect = true;
        LayoutElement weaponLayout = weapon.gameObject.AddComponent<LayoutElement>();
        weaponLayout.preferredWidth = 96f;
        weaponLayout.preferredHeight = 30f;
        Image deadIcon = Image("阵亡骷髅", playerInfo.transform,
            AssetDatabase.LoadAssetAtPath<Sprite>(DeadIconPath), Color.white,
            Vector2.zero, Vector2.one, new Vector2(26f, 26f), new Vector2(.5f, .5f));
        LayoutElement deadIconLayout = deadIcon.gameObject.AddComponent<LayoutElement>();
        deadIconLayout.preferredWidth = 26f;
        deadIconLayout.preferredHeight = 26f;
        deadIcon.gameObject.SetActive(false);
        TMP_Text kills = Stat(row.transform, "击杀", .56f, .65f);
        TMP_Text deaths = Stat(row.transform, "死亡", .65f, .74f);
        TMP_Text assists = Stat(row.transform, "助攻", .74f, .83f);
        TMP_Text score = Stat(row.transform, "得分", .83f, 1f);
        ScoreboardPlayerRowUI view = row.AddComponent<ScoreboardPlayerRowUI>();
        SerializedObject so = new SerializedObject(view);
        SetObject(so, "_background", row.GetComponent<Image>());
        SetObject(so, "_teamStripe", stripe);
        SetObject(so, "_rankText", rank);
        SetObject(so, "_nameText", name);
        SetObject(so, "_nameLayout", nameLayout);
        SetObject(so, "_portrait", portrait);
        SetObject(so, "_primaryWeaponSilhouette", weapon);
        SetObject(so, "_deadIcon", deadIcon);
        SetObject(so, "_killsText", kills);
        SetObject(so, "_deathsText", deaths);
        SetObject(so, "_assistsText", assists);
        SetObject(so, "_scoreText", score);
        so.ApplyModifiedPropertiesWithoutUndo();
        return view;
    }

    private static void RebuildLobbyCount(PlayerCombatHudUI hud)
    {
        Remove(hud.transform.Find("左上角存活人数"));
        Remove(hud.transform.Find("右上角存活人数"));
        GameObject root = Create("左上角存活人数", hud.transform);
        Rect(root.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(42f, -42f), new Vector2(250f, 54f), new Vector2(0f, 1f));
        GameObject content = Create("Content", root.transform);
        Rect(content.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(0f, 1f),
            Vector2.zero, Vector2.zero, new Vector2(0f, 1f));
        HorizontalLayoutGroup layout = content.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 24f;
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        TMP_Text friendly;
        CreateCountGroup(content.transform, "我方", BlueAvatarPath, Blue, out _, out friendly);
        TMP_Text hostile;
        RectTransform hostileGroup;
        CreateCountGroup(content.transform, "敌方", RedAvatarPath, Red,
            out hostileGroup, out hostile);
        PlayerAliveCountUI alive = hud.GetComponent<PlayerAliveCountUI>();
        if (!alive) alive = hud.gameObject.AddComponent<PlayerAliveCountUI>();
        SerializedObject so = new SerializedObject(alive);
        SetObject(so, "_root", root.GetComponent<RectTransform>());
        SetObject(so, "_friendlyCountText", friendly);
        SetObject(so, "_hostileGroup", hostileGroup);
        SetObject(so, "_hostileCountText", hostile);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CreateCountGroup(Transform parent, string name, string iconPath,
        Color color, out RectTransform groupRect, out TMP_Text count)
    {
        GameObject group = Create(name, parent);
        groupRect = group.GetComponent<RectTransform>();
        LayoutElement element = group.AddComponent<LayoutElement>();
        element.preferredWidth = 98f;
        element.preferredHeight = 48f;
        HorizontalLayoutGroup layout = group.AddComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.spacing = 8f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        Image icon = Image("人物头像", group.transform,
            AssetDatabase.LoadAssetAtPath<Sprite>(iconPath), Color.white,
            Vector2.zero, Vector2.one, new Vector2(42f, 42f), new Vector2(.5f, .5f));
        LayoutElement iconElement = icon.gameObject.AddComponent<LayoutElement>();
        iconElement.preferredWidth = 42f;
        iconElement.preferredHeight = 42f;
        count = Text("存活人数", group.transform, "00", 27, color,
            TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
        LayoutElement countElement = count.gameObject.AddComponent<LayoutElement>();
        countElement.preferredWidth = 48f;
        countElement.preferredHeight = 42f;
        count.fontStyle = FontStyles.Bold;
        count.outlineColor = Color.black;
        count.outlineWidth = 0.18f;
    }

    private static void BuildRoundIntro(PlayerCombatHudUI hud)
    {
        Remove(hud.transform.Find("回合开场提示"));
        GameObject root = Create("回合开场提示", hud.transform);
        Stretch(root.GetComponent<RectTransform>());
        root.transform.SetAsLastSibling();

        GameObject countdown = Create("回合倒计时", root.transform);
        RectTransform countdownRect = countdown.GetComponent<RectTransform>();
        Rect(countdownRect, new Vector2(.5f, 1f), new Vector2(.5f, 1f),
            new Vector2(0f, -70f), new Vector2(360f, 180f), new Vector2(.5f, 1f));
        CanvasGroup countdownGroup = countdown.AddComponent<CanvasGroup>();
        countdownGroup.blocksRaycasts = false;
        countdownGroup.interactable = false;
        TMP_Text countdownText = Text("数字", countdown.transform, "5", 112f, Color.white,
            TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
        countdownText.fontStyle = FontStyles.Bold;

        GameObject start = Create("战斗开始组合", root.transform);
        RectTransform startRect = start.GetComponent<RectTransform>();
        Rect(startRect, new Vector2(.5f, 1f), new Vector2(.5f, 1f),
            new Vector2(0f, -48f), new Vector2(620f, 430f), new Vector2(.5f, 1f));
        CanvasGroup startGroup = start.AddComponent<CanvasGroup>();
        startGroup.blocksRaycasts = false;
        startGroup.interactable = false;

        GameObject logoObject = Create("模式Logo", start.transform);
        RawImage logo = logoObject.AddComponent<RawImage>();
        logo.color = Color.white;
        logo.raycastTarget = false;
        Rect(logo.rectTransform, new Vector2(.5f, 1f), new Vector2(.5f, 1f),
            Vector2.zero, new Vector2(230f, 230f), new Vector2(.5f, 1f));
        TMP_Text modeName = Text("模式名字", start.transform, "模式", 36f, Color.white,
            TextAlignmentOptions.Center, new Vector2(.5f, 1f), new Vector2(.5f, 1f));
        Rect(modeName.rectTransform, new Vector2(.5f, 1f), new Vector2(.5f, 1f),
            new Vector2(0f, -230f), new Vector2(620f, 58f), new Vector2(.5f, 1f));
        modeName.fontStyle = FontStyles.Bold;
        modeName.outlineColor = Color.black;
        modeName.outlineWidth = .22f;
        TMP_Text startText = Text("战斗开始文字", start.transform, "战斗开始！", 54f,
            Color.white, TextAlignmentOptions.Center,
            new Vector2(.5f, 1f), new Vector2(.5f, 1f));
        Rect(startText.rectTransform, new Vector2(.5f, 1f), new Vector2(.5f, 1f),
            new Vector2(0f, -294f), new Vector2(620f, 90f), new Vector2(.5f, 1f));
        startText.fontStyle = FontStyles.Bold;
        startText.outlineColor = Color.black;
        startText.outlineWidth = .22f;

        MatchRoundIntroUI intro = hud.GetComponent<MatchRoundIntroUI>();
        if (!intro)
        {
            intro = hud.gameObject.AddComponent<MatchRoundIntroUI>();
        }

        SerializedObject so = new SerializedObject(intro);
        SetObject(so, "_root", root);
        SetObject(so, "_countdownGroup", countdownGroup);
        SetObject(so, "_countdownRoot", countdownRect);
        SetObject(so, "_countdownText", countdownText);
        SetObject(so, "_startGroup", startGroup);
        SetObject(so, "_startRoot", startRect);
        SetObject(so, "_modeLogo", logo);
        SetObject(so, "_modeNameText", modeName);
        SetObject(so, "_startText", startText);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void AssignScoreboard(ScoreboardUI target, GameObject top, TMP_Text friendly,
        TMP_Text hostile, TMP_Text caption, TMP_Text progress, TMP_Text timer,
        GameObject panel, TMP_Text title, TMP_Text summary, GameObject statHeader,
        ScoreboardPlayerRowUI[] rows)
    {
        SerializedObject so = new SerializedObject(target);
        SetObject(so, "_topScorePanel", top);
        SetObject(so, "_friendlyScoreText", friendly);
        SetObject(so, "_hostileScoreText", hostile);
        SetObject(so, "_scoreCaptionText", caption);
        SetObject(so, "_roundProgressText", progress);
        SetObject(so, "_roundTimerText", timer);
        SetObject(so, "_panel", panel);
        SetObject(so, "_panelRect", panel.GetComponent<RectTransform>());
        SetObject(so, "_titleText", title);
        SetObject(so, "_summaryText", summary);
        SetObject(so, "_statHeader", statHeader);
        SerializedProperty array = so.FindProperty("_rows");
        array.arraySize = rows.Length;
        for (int i = 0; i < rows.Length; i++)
            array.GetArrayElementAtIndex(i).objectReferenceValue = rows[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static TMP_Text Stat(Transform parent, string name, float min, float max)
    {
        return Text(name, parent, "0", 19, Color.white, TextAlignmentOptions.Center,
            new Vector2(min, 0f), new Vector2(max, 1f));
    }
    private static void CreateStatHeader(Transform parent, string name, string value,
        float min, float max)
    {
        Text(name, parent, value, 18, Gray(), TextAlignmentOptions.Center,
            new Vector2(min, 0f), new Vector2(max, 1f));
    }
    private static Color Gray() { return new Color32(154, 159, 170, 255); }

    private static GameObject Create(string name, Transform parent)
    {
        GameObject target = new GameObject(name, typeof(RectTransform));
        target.transform.SetParent(parent, false);
        return target;
    }
    private static GameObject CreateRounded(string name, Transform parent, Color color, float radius)
    {
        GameObject target = Create(name, parent);
        RoundedRectGraphic graphic = target.AddComponent<RoundedRectGraphic>();
        graphic.color = color;
        graphic.Radius = radius;
        graphic.raycastTarget = false;
        return target;
    }
    private static GameObject CreateRounded(string name, Transform parent, Color color, float radius,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        GameObject target = CreateRounded(name, parent, color, radius);
        Set(target.GetComponent<RectTransform>(), anchorMin, anchorMax, offsetMin, offsetMax);
        return target;
    }
    private static TMP_Text Text(string name, Transform parent, string value, float size,
        Color color, TextAlignmentOptions alignment, Vector2 anchorMin, Vector2 anchorMax,
        Vector2? offsetMin = null, Vector2? offsetMax = null)
    {
        GameObject target = Create(name, parent);
        TMP_Text text = target.AddComponent<TextMeshProUGUI>();
        text.font = _font;
        text.text = value;
        text.fontSize = size;
        text.color = color;
        text.alignment = alignment;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        Set(text.rectTransform, anchorMin, anchorMax, offsetMin ?? Vector2.zero,
            offsetMax ?? Vector2.zero);
        return text;
    }
    private static Image Image(string name, Transform parent, Sprite sprite, Color color,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 size, Vector2 pivot)
    {
        if (!sprite)
        {
            throw new InvalidOperationException(name + " 缺少图标资源。");
        }

        GameObject target = Create(name, parent);
        Image image = target.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.preserveAspect = true;
        image.raycastTarget = false;
        Rect(image.rectTransform, anchorMin, anchorMax, Vector2.zero, size, pivot);
        return image;
    }
    private static void Rect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 anchoredPosition, Vector2 size, Vector2 pivot)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;
    }
    private static void Set(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }
    private static void Stretch(RectTransform rect)
    {
        Set(rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
    }
    private static void Remove(Transform target)
    {
        if (target) UnityEngine.Object.DestroyImmediate(target.gameObject);
    }
    private static void SetObject(SerializedObject so, string name, UnityEngine.Object value)
    {
        SerializedProperty property = so.FindProperty(name);
        if (property == null) throw new InvalidOperationException("找不到字段：" + name);
        property.objectReferenceValue = value;
    }
}
#endif
