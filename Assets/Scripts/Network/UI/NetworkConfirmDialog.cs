using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class NetworkConfirmDialog : MonoBehaviour
{
    private UnityAction _onConfirm;
    private UnityAction _onCancel;
    private TMP_Text _titleText;
    private TMP_Text _messageText;

    public static NetworkConfirmDialog Show(string title, string message,
        string confirmLabel, string cancelLabel, UnityAction onConfirm, UnityAction onCancel)
    {
        Canvas canvas = NetworkUiFactory.CreateOverlayCanvas("房间确认框", 140);
        NetworkConfirmDialog dialog = canvas.gameObject.AddComponent<NetworkConfirmDialog>();
        dialog.Build(canvas.transform, title, message, confirmLabel, cancelLabel,
            onConfirm, onCancel);
        return dialog;
    }

    public void Close()
    {
        Destroy(gameObject);
    }

    private void Build(Transform root, string title, string message,
        string confirmLabel, string cancelLabel, UnityAction onConfirm, UnityAction onCancel)
    {
        _onConfirm = onConfirm;
        _onCancel = onCancel;
        Image shade = NetworkUiFactory.CreateImage(root, "遮罩",
            new Color(0f, 0f, 0f, 0.55f));
        NetworkUiFactory.Stretch(shade.rectTransform, 0f, 0f, 0f, 0f);
        shade.raycastTarget = true;
        Image panel = NetworkUiFactory.CreateImage(root, "对话框", NetworkUiFactory.PanelColor);
        NetworkUiFactory.Place(panel.rectTransform, new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 280f));
        _titleText = NetworkUiFactory.CreateText(panel.transform, "标题", title,
            34f, NetworkUiFactory.TitleColor, TextAlignmentOptions.Center);
        NetworkUiFactory.Place(_titleText.rectTransform, new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(500f, 48f));
        _messageText = NetworkUiFactory.CreateText(panel.transform, "说明", message,
            24f, NetworkUiFactory.MutedColor, TextAlignmentOptions.Center);
        NetworkUiFactory.Place(_messageText.rectTransform, new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f), new Vector2(0f, -104f), new Vector2(500f, 72f));
        Button cancel = NetworkUiFactory.CreateButton(panel.transform, "取消按钮",
            cancelLabel, NetworkUiFactory.SubButtonColor, HandleCancelClicked);
        NetworkUiFactory.Place(cancel.transform as RectTransform, new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), new Vector2(-124f, 32f), new Vector2(210f, 56f));
        TMP_Text cancelLabelText = cancel.GetComponentInChildren<TMP_Text>(true);
        if (cancelLabelText)
        {
            cancelLabelText.color = NetworkUiFactory.TitleColor;
        }
        Button confirm = NetworkUiFactory.CreateButton(panel.transform, "确认按钮",
            confirmLabel, NetworkUiFactory.ButtonColor, HandleConfirmClicked);
        NetworkUiFactory.Place(confirm.transform as RectTransform, new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), new Vector2(124f, 32f), new Vector2(210f, 56f));
    }

    private void HandleConfirmClicked()
    {
        UnityAction callback = _onConfirm;
        Close();
        if (callback != null)
        {
            callback();
        }
    }

    private void HandleCancelClicked()
    {
        UnityAction callback = _onCancel;
        Close();
        if (callback != null)
        {
            callback();
        }
    }
}
