using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public static class NetworkUiFactory
{
    public static readonly Color PanelColor = new Color32(18, 20, 27, 226);
    public static readonly Color RowColor = new Color32(38, 42, 52, 210);
    public static readonly Color LocalRowColor = new Color32(52, 78, 112, 226);
    public static readonly Color ButtonColor = new Color32(212, 176, 92, 255);
    public static readonly Color SubButtonColor = new Color32(72, 78, 92, 255);
    public static readonly Color TitleColor = new Color32(255, 255, 255, 255);
    public static readonly Color MutedColor = new Color32(168, 176, 190, 255);
    public static readonly Color AccentColor = new Color32(255, 225, 116, 255);

    public static Canvas CreateOverlayCanvas(string name, int sortingOrder)
    {
        GameObject root = new GameObject(name, typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        return canvas;
    }

    public static RectTransform CreateRect(Transform parent, string name)
    {
        GameObject child = new GameObject(name, typeof(RectTransform));
        child.transform.SetParent(parent, false);
        return child.GetComponent<RectTransform>();
    }

    public static Image CreateImage(Transform parent, string name, Color color)
    {
        RectTransform rect = CreateRect(parent, name);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        return image;
    }

    public static TMP_Text CreateText(Transform parent, string name, string value,
        float fontSize, Color color, TextAlignmentOptions alignment)
    {
        RectTransform rect = CreateRect(parent, name);
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = TMP_Settings.defaultFontAsset;
        text.text = value;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = alignment;
        text.raycastTarget = false;
        return text;
    }

    public static Button CreateButton(Transform parent, string name, string label,
        Color color, UnityAction onClick)
    {
        Image image = CreateImage(parent, name, color);
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
        colors.pressedColor = new Color(0.72f, 0.72f, 0.72f, 1f);
        button.colors = colors;
        if (onClick != null)
        {
            button.onClick.AddListener(onClick);
        }
        TMP_Text text = CreateText(image.transform, "文字", label, 22f,
            new Color32(24, 26, 32, 255), TextAlignmentOptions.Center);
        Stretch(text.rectTransform, 4f, 2f, 4f, 2f);
        return button;
    }

    public static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot,
        Vector2 position, Vector2 size)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    public static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }
}
