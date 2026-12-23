using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class ReplayLocationPickerUI : MonoBehaviour
{
    private static ReplayLocationPickerUI _instance;
    private Action _onChanged;
    private Image _appCard;
    private Image _moviesCard;
    private TMP_Text _appTitle;
    private TMP_Text _appHint;
    private TMP_Text _moviesTitle;
    private TMP_Text _moviesHint;

    public static bool Open(Action onChanged)
    {
        if (_instance)
        {
            _instance._onChanged = onChanged;
            _instance.Refresh();
            return true;
        }
        if (!Application.isPlaying) return false;
        GameplayEventSystemUtility.Ensure();
        GameObject root = new GameObject("ReplayLocationPicker", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(ReplayLocationPickerUI));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 400;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        _instance = root.GetComponent<ReplayLocationPickerUI>();
        _instance._onChanged = onChanged;
        _instance.Build(root.transform);
        return true;
    }

    private void Build(Transform root)
    {
        GameObject backdrop = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
        backdrop.transform.SetParent(root, false);
        Stretch(backdrop.GetComponent<RectTransform>());
        Image background = backdrop.GetComponent<Image>();
        background.color = new Color32(8, 9, 11, 196);
        background.raycastTarget = true;

        GameObject panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(root, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = Vector2.zero;
        panelRect.sizeDelta = new Vector2(840f, 420f);
        Image panelImage = panel.GetComponent<Image>();
        panelImage.color = new Color32(31, 31, 34, 252);
        panelImage.raycastTarget = true;

        GameObject accent = new GameObject("Accent", typeof(RectTransform), typeof(Image));
        accent.transform.SetParent(panel.transform, false);
        RectTransform accentRect = accent.GetComponent<RectTransform>();
        accentRect.anchorMin = new Vector2(0f, 1f);
        accentRect.anchorMax = new Vector2(1f, 1f);
        accentRect.pivot = new Vector2(0.5f, 1f);
        accentRect.anchoredPosition = Vector2.zero;
        accentRect.sizeDelta = new Vector2(0f, 4f);
        Image accentImage = accent.GetComponent<Image>();
        accentImage.color = new Color32(242, 209, 112, 255);
        accentImage.raycastTarget = false;

        TMP_Text title = CreateText(panel.transform, "回放下载位置", 30f, FontStyles.Bold,
            TextAlignmentOptions.MidlineLeft);
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.anchoredPosition = new Vector2(0f, -24f);
        titleRect.sizeDelta = new Vector2(-72f, 44f);

        _appCard = CreateOptionCard(panel.transform, 100f, out _appTitle, out _appHint,
            "应用专属目录", ReplayVideoExportSettings.DownloadDirectory, SelectAppDirectory);
        _moviesCard = CreateOptionCard(panel.transform, 222f, out _moviesTitle, out _moviesHint,
            "系统影片目录", ReplayVideoExportSettings.AndroidMoviesDirectory, SelectMoviesDirectory);

        Button cancel = CreateButton(panel.transform, "取消", false);
        RectTransform cancelRect = cancel.GetComponent<RectTransform>();
        cancelRect.anchorMin = new Vector2(1f, 0f);
        cancelRect.anchorMax = new Vector2(1f, 0f);
        cancelRect.pivot = new Vector2(1f, 0f);
        cancelRect.anchoredPosition = new Vector2(-30f, 24f);
        cancelRect.sizeDelta = new Vector2(150f, 48f);
        cancel.onClick.AddListener(Close);

        Refresh();
    }

    private Image CreateOptionCard(Transform parent, float top, out TMP_Text title, out TMP_Text hint,
        string titleText, string hintText, UnityEngine.Events.UnityAction onClick)
    {
        GameObject card = new GameObject("Option", typeof(RectTransform), typeof(Image), typeof(Button));
        card.transform.SetParent(parent, false);
        RectTransform rect = card.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -top);
        rect.sizeDelta = new Vector2(-64f, 106f);
        Image image = card.GetComponent<Image>();
        image.color = new Color32(48, 48, 50, 245);
        Button button = card.GetComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.targetGraphic = image;
        button.onClick.AddListener(onClick);

        title = CreateText(card.transform, titleText, 24f, FontStyles.Bold,
            TextAlignmentOptions.MidlineLeft);
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0f, 0.5f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.offsetMin = new Vector2(26f, 0f);
        titleRect.offsetMax = new Vector2(-26f, -8f);

        hint = CreateText(card.transform, hintText, 16f, FontStyles.Normal,
            TextAlignmentOptions.MidlineLeft);
        hint.textWrappingMode = TextWrappingModes.NoWrap;
        hint.overflowMode = TextOverflowModes.Ellipsis;
        RectTransform hintRect = hint.rectTransform;
        hintRect.anchorMin = new Vector2(0f, 0f);
        hintRect.anchorMax = new Vector2(1f, 0.5f);
        hintRect.offsetMin = new Vector2(26f, 10f);
        hintRect.offsetMax = new Vector2(-26f, 0f);
        return image;
    }

    private void SelectAppDirectory()
    {
        ReplayVideoExportSettings.AndroidExportMovies = false;
        Confirm();
    }

    private void SelectMoviesDirectory()
    {
        ReplayVideoExportSettings.AndroidExportMovies = ReplayVideoExportSettings.AndroidMoviesExportAvailable;
        Confirm();
    }

    private void Refresh()
    {
        bool moviesAvailable = ReplayVideoExportSettings.AndroidMoviesExportAvailable;
        bool movies = ReplayVideoExportSettings.AndroidExportMovies && moviesAvailable;
        ApplyState(_appCard, _appTitle, _appHint, !movies);
        ApplyState(_moviesCard, _moviesTitle, _moviesHint, movies);
        if (_appHint) _appHint.text = ReplayVideoExportSettings.DownloadDirectory;
        if (_moviesHint) _moviesHint.text = ReplayVideoExportSettings.AndroidMoviesDirectory;
    }

    private static void ApplyState(Image card, TMP_Text title, TMP_Text hint, bool selected)
    {
        if (card) card.color = selected
            ? new Color32(242, 209, 112, 255)
            : new Color32(48, 48, 50, 245);
        if (title) title.color = selected ? new Color32(31, 31, 34, 255) : Color.white;
        if (hint) hint.color = selected
            ? new Color32(62, 55, 36, 255)
            : new Color32(170, 175, 184, 255);
    }

    private void Confirm()
    {
        Action onChanged = _onChanged;
        _onChanged = null;
        if (onChanged != null) onChanged();
        Close();
    }

    private void Close()
    {
        if (_instance == this) _instance = null;
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    private static TMP_Text CreateText(Transform parent, string text, float size, FontStyles style,
        TextAlignmentOptions alignment)
    {
        GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(parent, false);
        TMP_Text label = textObject.GetComponent<TMP_Text>();
        label.text = text;
        label.fontSize = size;
        label.fontStyle = style;
        label.alignment = alignment;
        label.color = Color.white;
        label.raycastTarget = false;
        return label;
    }

    private static Button CreateButton(Transform parent, string text, bool primary)
    {
        GameObject buttonObject = new GameObject(text, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        Image image = buttonObject.GetComponent<Image>();
        image.color = primary ? new Color32(242, 209, 112, 255) : new Color32(48, 48, 50, 245);
        Button button = buttonObject.GetComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.targetGraphic = image;
        TMP_Text label = CreateText(buttonObject.transform, text, 20f, FontStyles.Normal,
            TextAlignmentOptions.Center);
        label.color = primary ? new Color32(31, 31, 34, 255) : Color.white;
        Stretch(label.rectTransform);
        return button;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
