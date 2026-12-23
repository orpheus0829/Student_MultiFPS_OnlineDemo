using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BombSite))]
public sealed class BombSiteMarkerUI : MonoBehaviour
{
    [Header("点位标记")]
    [SerializeField] private Transform _markerAnchor;
    [SerializeField] private TMP_FontAsset _font;
    [SerializeField, Min(0f)] private float _height = 4f;
    [SerializeField, Min(0.1f)] private float _referenceDistance = 12f;
    [SerializeField, Min(0.01f)] private float _minimumScale = 0.45f;
    [SerializeField, Min(0.01f)] private float _maximumScale = 1.35f;
    [SerializeField] private Color _color = new Color(1f, 0.8f, 0.25f, 1f);

    private BombSite _site;
    private Canvas _canvas;
    private RectTransform _marker;
    private TMP_Text _label;

    private void Awake()
    {
        TryGetComponent(out _site);
        CreateMarker();
    }

    private void LateUpdate()
    {
        MatchManager match = MatchManager.Current;
        Camera view = PlayerViewEndpoint.ActiveViewCamera;
        bool canShow = match && match.BombRuntime &&
            match.BombRuntime.IsRoundActive && view && _site;
        if (!canShow)
        {
            SetVisible(false);
            return;
        }

        Vector3 position = _markerAnchor
            ? _markerAnchor.position
            : transform.position + Vector3.up * _height;
        Vector3 screen = view.WorldToScreenPoint(position);
        if (screen.z <= 0f)
        {
            SetVisible(false);
            return;
        }

        _marker.position = new Vector3(screen.x, screen.y, 0f);
        float distance = Vector3.Distance(view.transform.position, position);
        float scale = Mathf.Clamp(
            _referenceDistance / Mathf.Max(0.1f, distance),
            _minimumScale, _maximumScale);
        _marker.localScale = Vector3.one * scale;
        _label.text = _site.DisplayName;
        SetVisible(true);
    }

    private void OnDestroy()
    {
        if (_canvas)
        {
            Destroy(_canvas.gameObject);
        }
    }

    private void OnDisable()
    {
        SetVisible(false);
    }

    private void CreateMarker()
    {
        GameObject canvasObject = new GameObject("包点透视标记", typeof(RectTransform));
        _canvas = canvasObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.overrideSorting = true;
        _canvas.sortingOrder = 25;

        GameObject labelObject = new GameObject("A/B 点位", typeof(RectTransform));
        labelObject.transform.SetParent(canvasObject.transform, false);
        _marker = (RectTransform)labelObject.transform;
        _marker.sizeDelta = new Vector2(120f, 90f);
        _label = labelObject.AddComponent<TextMeshProUGUI>();
        if (_font)
        {
            _label.font = _font;
        }
        _label.fontSize = 64f;
        _label.alignment = TextAlignmentOptions.Center;
        _label.fontStyle = FontStyles.Bold;
        _label.color = _color;
        _label.outlineColor = Color.black;
        _label.outlineWidth = 0.2f;
        _label.raycastTarget = false;
        SetVisible(false);
    }

    private void SetVisible(bool visible)
    {
        if (_marker && _marker.gameObject.activeSelf != visible)
        {
            _marker.gameObject.SetActive(visible);
        }
    }
}
