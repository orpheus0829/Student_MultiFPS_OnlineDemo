using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class CareerProfilePageView
{
    private static readonly Color ProfileBackground = new Color32(19, 20, 22, 255);
    private static readonly Color ProfileCard = new Color32(31, 32, 36, 255);
    private static readonly Color ProfileRow = new Color32(48, 48, 52, 255);
    private static readonly Color SecondaryText = new Color32(184, 187, 194, 255);
    private static readonly Color ProgressStartColor = new Color32(86, 115, 137, 255);
    private readonly GameObject _pageObject;
    private readonly TMP_Text _textTemplate;
    private readonly Action<Image, string> _requestWeaponIcon;
    private RectTransform _content;
    private RectTransform _dashboard;
    private RectTransform _rankingContent;
    private RectTransform _performanceContent;
    private ScrollRect _scroll;
    private bool _initialized;

    public CareerProfilePageView(GameObject pageObject, TMP_Text textTemplate,
        Action<Image, string> requestWeaponIcon)
    {
        _pageObject = pageObject;
        _textTemplate = textTemplate;
        _requestWeaponIcon = requestWeaponIcon;
    }

    public void Initialize()
    {
        if (_initialized || !_pageObject) return;
        _initialized = true;
        RectTransform page = _pageObject.transform as RectTransform;
        if (!page) return;

        Canvas.ForceUpdateCanvases();
        float pageHeight = Mathf.Max(1f, page.rect.height);
        GameObject viewportObject = new GameObject("档案纵向视口",
            typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        RectTransform viewport = viewportObject.GetComponent<RectTransform>();
        viewport.SetParent(page, false);
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = Vector2.zero;
        viewport.offsetMax = Vector2.zero;
        Image viewportImage = viewportObject.GetComponent<Image>();
        viewportImage.color = new Color(1f, 1f, 1f, 0f);
        viewportImage.raycastTarget = true;

        GameObject contentObject = new GameObject("档案纵向内容",
            typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        _content = contentObject.GetComponent<RectTransform>();
        _content.SetParent(viewport, false);
        _content.anchorMin = new Vector2(0f, 1f);
        _content.anchorMax = new Vector2(1f, 1f);
        _content.pivot = new Vector2(0.5f, 1f);
        _content.anchoredPosition = Vector2.zero;
        _content.sizeDelta = Vector2.zero;
        VerticalLayoutGroup contentLayout = contentObject.GetComponent<VerticalLayoutGroup>();
        contentLayout.childAlignment = TextAnchor.UpperCenter;
        contentLayout.childControlWidth = true;
        contentLayout.childControlHeight = true;
        contentLayout.childForceExpandWidth = true;
        contentLayout.childForceExpandHeight = false;
        ContentSizeFitter contentFitter = contentObject.GetComponent<ContentSizeFitter>();
        contentFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        GameObject legacyObject = new GameObject("原有生涯数据",
            typeof(RectTransform), typeof(LayoutElement));
        RectTransform legacy = legacyObject.GetComponent<RectTransform>();
        legacy.SetParent(_content, false);
        legacy.anchorMin = new Vector2(0f, 1f);
        legacy.anchorMax = new Vector2(1f, 1f);
        legacy.pivot = new Vector2(0.5f, 1f);
        legacy.sizeDelta = new Vector2(0f, pageHeight * 0.88f);
        legacy.anchoredPosition = Vector2.zero;
        LayoutElement legacyElement = legacyObject.GetComponent<LayoutElement>();
        float legacyFlowHeight = pageHeight * 0.88f;
        legacyElement.minHeight = legacyFlowHeight;
        legacyElement.preferredHeight = legacyFlowHeight;
        GameObject legacyContentObject = new GameObject("原有生涯数据显示区域",
            typeof(RectTransform));
        RectTransform legacyContent = legacyContentObject.GetComponent<RectTransform>();
        legacyContent.SetParent(legacy, false);
        legacyContent.anchorMin = new Vector2(0f, 1f);
        legacyContent.anchorMax = new Vector2(1f, 1f);
        legacyContent.pivot = new Vector2(0.5f, 1f);
        legacyContent.sizeDelta = new Vector2(0f, pageHeight);
        legacyContent.anchoredPosition = Vector2.zero;
        while (page.childCount > 1)
            page.GetChild(0).SetParent(legacyContent, false);

        GameObject dashboardObject = new GameObject("档案概况",
            typeof(RectTransform), typeof(LayoutElement), typeof(Image));
        _dashboard = dashboardObject.GetComponent<RectTransform>();
        _dashboard.anchorMin = Vector2.zero;
        _dashboard.anchorMax = Vector2.one;
        _dashboard.offsetMin = Vector2.zero;
        _dashboard.offsetMax = Vector2.zero;
        _dashboard.pivot = new Vector2(0.5f, 1f);
        _dashboard.SetParent(_content, false);
        LayoutElement dashboardElement = dashboardObject.GetComponent<LayoutElement>();
        float dashboardHeight = Mathf.Max(680f, pageHeight * 0.82f);
        dashboardElement.minHeight = dashboardHeight;
        dashboardElement.preferredHeight = dashboardHeight;
        dashboardObject.GetComponent<Image>().color = Color.clear;
        VerticalLayoutGroup dashboardLayout = dashboardObject.AddComponent<VerticalLayoutGroup>();
        dashboardLayout.padding = new RectOffset(8, 8, 10, 8);
        dashboardLayout.spacing = 8f;
        dashboardLayout.childControlWidth = true;
        dashboardLayout.childControlHeight = true;
        dashboardLayout.childForceExpandWidth = true;
        dashboardLayout.childForceExpandHeight = false;
        _scroll = _pageObject.GetComponent<ScrollRect>();
        if (!_scroll) _scroll = _pageObject.AddComponent<ScrollRect>();
        _scroll.horizontal = false;
        _scroll.vertical = true;
        _scroll.movementType = ScrollRect.MovementType.Clamped;
        _scroll.scrollSensitivity = 34f;
        _scroll.viewport = viewport;
        _scroll.content = _content;
    }

    public void Render(AccountCareerProfileSnapshot snapshot,
        IReadOnlyList<AccountWeaponProficiency> weaponProficiencies)
    {
        if (!_initialized || !_dashboard || snapshot == null) return;
        ClearChildren(_dashboard);
        _rankingContent = null;
        _performanceContent = null;

        GameObject headerObject = new GameObject("游玩概览标题",
            typeof(RectTransform), typeof(LayoutElement));
        RectTransform header = headerObject.GetComponent<RectTransform>();
        header.SetParent(_dashboard, false);
        LayoutElement headerElement = headerObject.GetComponent<LayoutElement>();
        headerElement.minHeight = 64f;
        headerElement.preferredHeight = 64f;
        headerElement.flexibleHeight = 0f;
        TMP_Text title = CreateText("游玩概览", header, 28f,
            TextAlignmentOptions.MidlineLeft, Color.white);
        title.text = "游玩概览";
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = Vector2.zero;
        titleRect.anchorMax = Vector2.one;
        titleRect.offsetMin = new Vector2(40f, 0f);
        titleRect.offsetMax = new Vector2(-40f, 0f);

        GameObject columnsObject = new GameObject("三列档案内容",
            typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        RectTransform columns = columnsObject.GetComponent<RectTransform>();
        columns.SetParent(_dashboard, false);
        LayoutElement columnsElement = columnsObject.GetComponent<LayoutElement>();
        columnsElement.flexibleHeight = 1f;
        HorizontalLayoutGroup columnsLayout = columnsObject.GetComponent<HorizontalLayoutGroup>();
        columnsLayout.padding = new RectOffset(40, 40, 8, 20);
        columnsLayout.spacing = 14f;
        columnsLayout.childControlWidth = true;
        columnsLayout.childControlHeight = true;
        columnsLayout.childForceExpandWidth = false;
        columnsLayout.childForceExpandHeight = true;

        RectTransform modesPanel = CreatePanel("模式场次", columns, ProfileCard);
        SetFlexibleWidth(modesPanel, 27f);
        RectTransform favoritesPanel = CreatePanel("常用枪械", columns, ProfileCard);
        favoritesPanel.GetComponent<RoundedRectGraphic>().color = Color.clear;
        SetFlexibleWidth(favoritesPanel, 37f);
        RectTransform rankingPanel = CreatePanel("熟练度排行", columns, ProfileCard);
        SetFlexibleWidth(rankingPanel, 36f);

        BuildModeColumn(modesPanel, snapshot);
        List<AccountWeaponProficiency> weapons = SortByExperience(weaponProficiencies);
        BuildFavoriteColumn(favoritesPanel, weapons);
        BuildRankingColumn(rankingPanel, weapons);
        Canvas.ForceUpdateCanvases();
        if (_scroll) _scroll.verticalNormalizedPosition = 1f;
    }

    public void ClearGeneratedViews()
    {
        if (_dashboard) ClearChildren(_dashboard);
        _rankingContent = null;
        _performanceContent = null;
        if (_scroll) _scroll.verticalNormalizedPosition = 1f;
    }

    private void BuildModeColumn(RectTransform parent, AccountCareerProfileSnapshot snapshot)
    {
        AddSectionTitle(parent, "对局场次");
        AccountCareerStatistics statistics = snapshot.CareerStatistics;
        TMP_Text total = CreateText("总场次", parent, 32f,
            TextAlignmentOptions.MidlineLeft, Color.white);
        total.text = statistics.TotalMatches.ToString("N0");
        LayoutElement totalElement = total.gameObject.AddComponent<LayoutElement>();
        totalElement.minHeight = 52f;
        totalElement.preferredHeight = 52f;
        TMP_Text totalLabel = CreateText("总场次标签", parent, 14f,
            TextAlignmentOptions.MidlineLeft, SecondaryText);
        totalLabel.text = "总对局";
        LayoutElement totalLabelElement = totalLabel.gameObject.AddComponent<LayoutElement>();
        totalLabelElement.minHeight = 28f;
        totalLabelElement.preferredHeight = 28f;
        AddSectionTitle(parent, "各模式场次");

        List<AccountModeMatchCount> modes = new List<AccountModeMatchCount>();
        IReadOnlyList<AccountModeMatchCount> source = snapshot.ModeMatchCounts;
        for (int i = 0; i < source.Count; i++)
            if (source[i] != null) modes.Add(source[i]);
        modes.Sort((first, second) =>
        {
            int count = second.Matches.CompareTo(first.Matches);
            return count != 0 ? count : string.Compare(first.ModeId, second.ModeId,
                StringComparison.Ordinal);
        });
        for (int i = 0; i < modes.Count; i++)
            CreateModeRow(parent, modes[i], statistics.TotalMatches);
        if (modes.Count == 0) AddEmptyState(parent, "尚无模式场次记录");
    }

    private void BuildFavoriteColumn(RectTransform parent,
        List<AccountWeaponProficiency> weapons)
    {
        AddSectionTitle(parent, "常用枪械");
        List<AccountWeaponProficiency> used = new List<AccountWeaponProficiency>();
        for (int i = 0; i < weapons.Count; i++)
            if (weapons[i].Kills > 0 || weapons[i].Score > 0) used.Add(weapons[i]);
        used.Sort((first, second) =>
        {
            int kills = second.Kills.CompareTo(first.Kills);
            if (kills != 0) return kills;
            int score = second.Score.CompareTo(first.Score);
            return score != 0 ? score : string.Compare(first.WeaponId, second.WeaponId,
                StringComparison.Ordinal);
        });

        GameObject cardsObject = new GameObject("常用枪械卡片",
            typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        RectTransform cards = cardsObject.GetComponent<RectTransform>();
        cards.SetParent(parent, false);
        LayoutElement cardsElement = cardsObject.GetComponent<LayoutElement>();
        cardsElement.minHeight = 196f;
        cardsElement.preferredHeight = 196f;
        cardsElement.flexibleHeight = 0f;
        HorizontalLayoutGroup cardsLayout = cardsObject.GetComponent<HorizontalLayoutGroup>();
        cardsLayout.spacing = 8f;
        cardsLayout.childControlWidth = true;
        cardsLayout.childControlHeight = true;
        cardsLayout.childForceExpandWidth = true;
        cardsLayout.childForceExpandHeight = true;
        int cardCount = Mathf.Min(3, used.Count);
        for (int i = 0; i < cardCount; i++) CreateFavoriteCard(cards, used[i]);
        if (cardCount == 0) AddEmptyState(cards, "尚无枪械战绩");

        AddSectionTitle(parent, "枪械表现");
        CreateWeaponTableHeader(parent);
        _performanceContent = CreateScrollingList(parent, "枪械表现视口", "枪械表现列表");
        for (int i = 0; i < weapons.Count; i++)
            CreateWeaponPerformanceRow(_performanceContent, weapons[i]);
        if (weapons.Count == 0)
            AddEmptyState(_performanceContent, "枪械熟练度会在对局结算后记录");
    }

    private void BuildRankingColumn(RectTransform parent,
        List<AccountWeaponProficiency> weapons)
    {
        AddSectionTitle(parent, "枪械熟练度排名");
        _rankingContent = CreateScrollingList(parent, "熟练度排名视口", "熟练度排名列表");
        for (int i = 0; i < weapons.Count; i++) CreateRankingRow(_rankingContent, i + 1, weapons[i]);
    }

    private void CreateModeRow(RectTransform parent, AccountModeMatchCount mode, int totalMatches)
    {
        GameObject rowObject = new GameObject("模式场次行",
            typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement),
            typeof(RoundedRectGraphic));
        RectTransform row = rowObject.GetComponent<RectTransform>();
        row.SetParent(parent, false);
        LayoutElement element = rowObject.GetComponent<LayoutElement>();
        element.minHeight = 72f;
        element.preferredHeight = 72f;
        element.flexibleHeight = 0f;
        RoundedRectGraphic background = rowObject.GetComponent<RoundedRectGraphic>();
        background.color = ProfileRow;
        background.Radius = 10f;
        background.raycastTarget = false;
        VerticalLayoutGroup layout = rowObject.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(12, 12, 8, 8);
        layout.spacing = 7f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        GameObject labelsObject = new GameObject("模式与场次",
            typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        RectTransform labels = labelsObject.GetComponent<RectTransform>();
        labels.SetParent(row, false);
        LayoutElement labelsElement = labelsObject.GetComponent<LayoutElement>();
        labelsElement.minHeight = 22f;
        labelsElement.preferredHeight = 22f;
        labelsElement.flexibleHeight = 0f;
        HorizontalLayoutGroup labelsLayout = labelsObject.GetComponent<HorizontalLayoutGroup>();
        labelsLayout.childControlWidth = true;
        labelsLayout.childControlHeight = true;
        labelsLayout.childForceExpandWidth = true;
        labelsLayout.childForceExpandHeight = true;
        TMP_Text name = CreateText("模式名称", labels, 15f,
            TextAlignmentOptions.MidlineLeft, Color.white);
        name.text = string.IsNullOrWhiteSpace(mode.ModeName) ? mode.ModeId : mode.ModeName;
        TMP_Text count = CreateText("模式场次", labels, 15f,
            TextAlignmentOptions.MidlineRight, Color.white);
        count.text = mode.Matches.ToString("N0");

        float progress = totalMatches > 0
            ? Mathf.Clamp01((float)mode.Matches / totalMatches) : 0f;
        CreateProgressBar(row, 9f, progress, "场次占比");
    }

    private void CreateFavoriteCard(RectTransform parent, AccountWeaponProficiency weapon)
    {
        GameObject cardObject = new GameObject("常用枪械卡片",
            typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement),
            typeof(RoundedRectGraphic));
        RectTransform card = cardObject.GetComponent<RectTransform>();
        card.SetParent(parent, false);
        LayoutElement element = cardObject.GetComponent<LayoutElement>();
        element.flexibleWidth = 1f;
        RoundedRectGraphic background = cardObject.GetComponent<RoundedRectGraphic>();
        background.color = ProfileRow;
        background.Radius = 12f;
        background.raycastTarget = false;
        VerticalLayoutGroup layout = cardObject.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(8, 8, 12, 10);
        layout.spacing = 7f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        Image icon = CreateWeaponIcon(card, 70f, 70f);
        if (_requestWeaponIcon != null)
            _requestWeaponIcon(icon, weapon.SilhouetteResourceId);
        TMP_Text name = CreateText("枪械名称", card, 15f,
            TextAlignmentOptions.Center, Color.white);
        name.text = DisplayWeaponName(weapon);
        TMP_Text level = CreateText("枪械熟练度", card, 14f,
            TextAlignmentOptions.Center, MyProfileMenuUI.SelectedTabColor);
        level.text = "Lv." + weapon.Level;
    }

    private void CreateWeaponTableHeader(RectTransform parent)
    {
        CreatePerformanceLine(parent, "枪械", "击杀", "爆头", "得分", true);
    }

    private void CreateWeaponPerformanceRow(RectTransform parent,
        AccountWeaponProficiency weapon)
    {
        int headshots = GetKillReasonCount(weapon.KillReasons, DamageKillReason.Headshot);
        CreatePerformanceLine(parent, DisplayWeaponName(weapon), weapon.Kills.ToString("N0"),
            headshots.ToString("N0"), weapon.Score.ToString("N0"), false, weapon);
    }

    private void CreatePerformanceLine(RectTransform parent, string weapon,
        string kills, string headshots, string score, bool header,
        AccountWeaponProficiency weaponData = null)
    {
        GameObject rowObject = new GameObject("枪械表现行",
            typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement),
            typeof(RoundedRectGraphic));
        RectTransform row = rowObject.GetComponent<RectTransform>();
        row.SetParent(parent, false);
        LayoutElement rowElement = rowObject.GetComponent<LayoutElement>();
        rowElement.minHeight = 40f;
        rowElement.preferredHeight = 40f;
        rowElement.flexibleHeight = 0f;
        RoundedRectGraphic background = rowObject.GetComponent<RoundedRectGraphic>();
        background.color = header ? new Color(0f, 0f, 0f, 0f) : ProfileRow;
        background.Radius = 8f;
        background.raycastTarget = false;
        HorizontalLayoutGroup layout = rowObject.GetComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(7, 7, 3, 3);
        layout.spacing = 4f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;
        if (header)
        {
            Image iconSpacer = CreateWeaponIcon(row, 36f, 26f);
            iconSpacer.color = new Color(1f, 1f, 1f, 0f);
        }
        if (weaponData != null)
        {
            Image icon = CreateWeaponIcon(row, 36f, 26f);
            if (_requestWeaponIcon != null)
                _requestWeaponIcon(icon, weaponData.SilhouetteResourceId);
        }
        TMP_Text weaponText = CreateText("枪械", row, 14f,
            TextAlignmentOptions.MidlineLeft,
            header ? SecondaryText : Color.white);
        weaponText.text = weapon;
        LayoutElement weaponElement = weaponText.gameObject.AddComponent<LayoutElement>();
        weaponElement.flexibleWidth = 1f;
        CreatePerformanceValue(row, kills, 42f, header);
        CreatePerformanceValue(row, headshots, 42f, header);
        CreatePerformanceValue(row, score, 70f, header);
    }

    private void CreatePerformanceValue(RectTransform parent, string value, float width, bool header)
    {
        TMP_Text text = CreateText("数值", parent, header ? 13f : 14f,
            TextAlignmentOptions.MidlineRight,
            header ? SecondaryText : Color.white);
        text.text = value;
        LayoutElement element = text.gameObject.AddComponent<LayoutElement>();
        element.preferredWidth = width;
    }

    private void CreateRankingRow(RectTransform parent, int rank,
        AccountWeaponProficiency weapon)
    {
        GameObject rowObject = new GameObject("熟练度排名项",
            typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement),
            typeof(RoundedRectGraphic));
        RectTransform row = rowObject.GetComponent<RectTransform>();
        row.SetParent(parent, false);
        LayoutElement rowElement = rowObject.GetComponent<LayoutElement>();
        rowElement.minHeight = 62f;
        rowElement.preferredHeight = 62f;
        rowElement.flexibleHeight = 0f;
        RoundedRectGraphic background = rowObject.GetComponent<RoundedRectGraphic>();
        background.color = ProfileRow;
        background.Radius = 10f;
        background.raycastTarget = false;
        HorizontalLayoutGroup layout = rowObject.GetComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(7, 7, 5, 5);
        layout.spacing = 7f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;
        TMP_Text rankText = CreateText("名次", row, 16f,
            TextAlignmentOptions.Center, MyProfileMenuUI.SelectedTabColor);
        rankText.text = rank.ToString();
        rankText.gameObject.AddComponent<LayoutElement>().preferredWidth = 24f;
        Image icon = CreateWeaponIcon(row, 50f, 42f);
        if (_requestWeaponIcon != null)
            _requestWeaponIcon(icon, weapon.SilhouetteResourceId);

        GameObject textColumnObject = new GameObject("枪械等级与经验",
            typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
        RectTransform textColumn = textColumnObject.GetComponent<RectTransform>();
        textColumn.SetParent(row, false);
        LayoutElement textColumnElement = textColumnObject.GetComponent<LayoutElement>();
        textColumnElement.flexibleWidth = 1f;
        VerticalLayoutGroup textColumnLayout = textColumnObject.GetComponent<VerticalLayoutGroup>();
        textColumnLayout.spacing = 3f;
        textColumnLayout.childControlWidth = true;
        textColumnLayout.childControlHeight = true;
        textColumnLayout.childForceExpandWidth = true;
        textColumnLayout.childForceExpandHeight = false;
        TMP_Text name = CreateText("枪械与等级", textColumn, 14f,
            TextAlignmentOptions.MidlineLeft, Color.white);
        name.text = DisplayWeaponName(weapon) + "  Lv." + weapon.Level;
        TMP_Text xp = CreateText("熟练度经验", textColumn, 13f,
            TextAlignmentOptions.MidlineLeft, SecondaryText);
        xp.text = weapon.ExperienceIntoLevel.ToString("N0") + "/" +
            weapon.ExperienceForNextLevel.ToString("N0") + " XP";
        float progress = weapon.ExperienceForNextLevel > 0
            ? Mathf.Clamp01((float)weapon.ExperienceIntoLevel / weapon.ExperienceForNextLevel) : 0f;
        CreateProgressBar(textColumn, 7f, progress, "熟练度进度");
    }

    private Image CreateWeaponIcon(Transform parent, float width, float height)
    {
        GameObject iconObject = new GameObject("枪械剪影",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
        iconObject.transform.SetParent(parent, false);
        Image image = iconObject.GetComponent<Image>();
        image.preserveAspect = true;
        image.raycastTarget = false;
        LayoutElement element = iconObject.GetComponent<LayoutElement>();
        element.preferredWidth = width;
        element.preferredHeight = height;
        return image;
    }

    private void CreateProgressBar(Transform parent, float height, float progress, string name)
    {
        progress = Mathf.Clamp01(progress);
        GameObject barObject = new GameObject(name,
            typeof(RectTransform), typeof(LayoutElement), typeof(RoundedRectGraphic));
        RectTransform bar = barObject.GetComponent<RectTransform>();
        bar.SetParent(parent, false);
        LayoutElement element = barObject.GetComponent<LayoutElement>();
        element.minHeight = height;
        element.preferredHeight = height;
        RoundedRectGraphic track = barObject.GetComponent<RoundedRectGraphic>();
        track.color = ProfileBackground;
        track.Radius = height * 0.5f;
        track.raycastTarget = false;

        GameObject fillObject = new GameObject("进度填充",
            typeof(RectTransform), typeof(RoundedRectGraphic));
        RectTransform fill = fillObject.GetComponent<RectTransform>();
        fill.SetParent(bar, false);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = new Vector2(progress, 1f);
        fill.offsetMin = Vector2.zero;
        fill.offsetMax = Vector2.zero;
        RoundedRectGraphic fillGraphic = fillObject.GetComponent<RoundedRectGraphic>();
        fillGraphic.color = Color.Lerp(ProgressStartColor,
            MyProfileMenuUI.SelectedTabColor, progress);
        fillGraphic.Radius = height * 0.5f;
        fillGraphic.raycastTarget = false;
    }

    private void AddSectionTitle(RectTransform parent, string value)
    {
        TMP_Text title = CreateText("数据区标题", parent, 20f,
            TextAlignmentOptions.MidlineLeft, Color.white);
        title.text = value;
        LayoutElement element = title.gameObject.AddComponent<LayoutElement>();
        element.minHeight = 42f;
        element.preferredHeight = 42f;
    }

    private void AddEmptyState(RectTransform parent, string value)
    {
        TMP_Text text = CreateText("空数据提示", parent, 14f,
            TextAlignmentOptions.Center, SecondaryText);
        text.text = value;
        LayoutElement element = text.gameObject.AddComponent<LayoutElement>();
        element.minHeight = 54f;
        element.preferredHeight = 54f;
    }

    private RectTransform CreatePanel(string name, Transform parent, Color color,
        float preferredHeight = -1f)
    {
        GameObject panelObject = new GameObject(name,
            typeof(RectTransform), typeof(RoundedRectGraphic), typeof(VerticalLayoutGroup));
        RectTransform panel = panelObject.GetComponent<RectTransform>();
        panel.SetParent(parent, false);
        RoundedRectGraphic background = panelObject.GetComponent<RoundedRectGraphic>();
        background.color = color;
        background.Radius = 16f;
        background.raycastTarget = false;
        VerticalLayoutGroup layout = panelObject.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(12, 12, 10, 10);
        layout.spacing = 7f;
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        if (preferredHeight > 0f)
        {
            LayoutElement element = panelObject.AddComponent<LayoutElement>();
            element.minHeight = preferredHeight;
            element.preferredHeight = preferredHeight;
        }
        return panel;
    }

    private RectTransform CreateScrollingList(Transform parent, string viewportName,
        string contentName)
    {
        GameObject viewportObject = new GameObject(viewportName,
            typeof(RectTransform), typeof(Image), typeof(RectMask2D),
            typeof(LayoutElement));
        RectTransform viewport = viewportObject.GetComponent<RectTransform>();
        viewport.SetParent(parent, false);
        LayoutElement viewportElement = viewportObject.GetComponent<LayoutElement>();
        viewportElement.flexibleHeight = 1f;
        Image viewportGraphic = viewportObject.GetComponent<Image>();
        viewportGraphic.color = new Color(0f, 0f, 0f, 0f);
        viewportGraphic.raycastTarget = true;

        GameObject contentObject = new GameObject(contentName,
            typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        RectTransform content = contentObject.GetComponent<RectTransform>();
        content.SetParent(viewport, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.sizeDelta = Vector2.zero;
        VerticalLayoutGroup layout = contentObject.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(8, 8, 8, 8);
        layout.spacing = 6f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        ContentSizeFitter fitter = contentObject.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        ScrollRect scroll = viewportObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 28f;
        scroll.viewport = viewport;
        scroll.content = content;
        return content;
    }

    private TMP_Text CreateText(string name, Transform parent, float fontSize,
        TextAlignmentOptions alignment, Color color)
    {
        GameObject textObject = new GameObject(name,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(parent, false);
        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        if (_textTemplate)
        {
            text.font = _textTemplate.font;
            text.fontSharedMaterial = _textTemplate.fontSharedMaterial;
        }
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        text.raycastTarget = false;
        text.enableWordWrapping = false;
        return text;
    }

    private static void SetFlexibleWidth(RectTransform target, float weight)
    {
        LayoutElement element = target.gameObject.AddComponent<LayoutElement>();
        element.flexibleWidth = weight;
    }

    private static List<AccountWeaponProficiency> SortByExperience(
        IReadOnlyList<AccountWeaponProficiency> source)
    {
        List<AccountWeaponProficiency> result = new List<AccountWeaponProficiency>();
        if (source != null)
            for (int i = 0; i < source.Count; i++)
                if (source[i] != null) result.Add(source[i]);
        result.Sort((first, second) =>
        {
            int experience = second.Experience.CompareTo(first.Experience);
            if (experience != 0) return experience;
            int kills = second.Kills.CompareTo(first.Kills);
            return kills != 0 ? kills : string.Compare(first.WeaponId, second.WeaponId,
                StringComparison.Ordinal);
        });
        return result;
    }

    private static int GetKillReasonCount(List<WeaponKillReasonCount> reasons,
        DamageKillReason reason)
    {
        if (reasons == null) return 0;
        for (int i = 0; i < reasons.Count; i++)
            if (reasons[i] != null && reasons[i].Reason == reason) return reasons[i].Count;
        return 0;
    }

    private static string DisplayWeaponName(AccountWeaponProficiency weapon)
    {
        return string.IsNullOrWhiteSpace(weapon.WeaponName) ? weapon.WeaponId : weapon.WeaponName;
    }

    private static void ClearChildren(Transform parent)
    {
        if (!parent) return;
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            GameObject child = parent.GetChild(i).gameObject;
            child.SetActive(false);
            UnityEngine.Object.Destroy(child);
        }
    }
}
