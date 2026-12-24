using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class NetworkDiagnosticsUI : MonoBehaviour
{
    private Canvas _canvas;
    private TMP_Text _text;
    private NetworkMgr _manager;
    private NetworkDiagnostics _diagnostics;
    private float _nextRefresh;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        _diagnostics = GetComponent<NetworkDiagnostics>();
        Build();
    }

    private void OnDisable()
    {
        if (_canvas)
        {
            Destroy(_canvas.gameObject);
        }
        _canvas = null;
        _text = null;
        _manager = null;
    }

    private void Build()
    {
        _canvas = NetworkUiFactory.CreateOverlayCanvas("网络诊断面板", 60);
        _canvas.transform.SetParent(transform, false);
        Image background = NetworkUiFactory.CreateImage(_canvas.transform,
            "背景", NetworkUiFactory.PanelColor);
        NetworkUiFactory.Place(background.rectTransform, new Vector2(1f, 0f),
            new Vector2(1f, 0f), new Vector2(-24f, 24f), new Vector2(300f, 116f));
        _text = NetworkUiFactory.CreateText(background.transform, "内容", string.Empty,
            18f, NetworkUiFactory.MutedColor, TextAlignmentOptions.TopLeft);
        NetworkUiFactory.Stretch(_text.rectTransform, 12f, 8f, 12f, 8f);
        _canvas.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (_canvas == null || _text == null || _diagnostics == null)
        {
            return;
        }
        bool visible = _manager != null && _manager.IsOnline;
        _canvas.gameObject.SetActive(visible);
        if (!visible || Time.unscaledTime < _nextRefresh)
        {
            return;
        }
        _nextRefresh = Time.unscaledTime + 0.5f;
        _text.text = string.Format(
            "Ping  {0} ms   丢包  {1:0.0}%\n接收  {2} 包/秒   {3:0.0} KB/s\n发送  {4:0.0} KB/s",
            _diagnostics.PingMs,
            _diagnostics.PacketLossRate * 100f,
            _diagnostics.PacketsPerSecond,
            _diagnostics.DownloadBytesPerSecond / 1024f,
            _diagnostics.UploadBytesPerSecond / 1024f);
    }
}
