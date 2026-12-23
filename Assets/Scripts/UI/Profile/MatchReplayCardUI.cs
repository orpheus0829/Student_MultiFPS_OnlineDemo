using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MatchReplayCardUI : MonoBehaviour
{
    [SerializeField] private Button _button;
    [SerializeField] private RectTransform _visualRoot;
    [SerializeField] private Outline _selectionOutline;
    [SerializeField] private Image _mapImage;
    [SerializeField] private AspectRatioFitter _mapAspect;
    [SerializeField] private TMP_Text _modeText;
    [SerializeField] private TMP_Text _kindText;
    [SerializeField] private TMP_Text _downloadedText;
    [SerializeField] private Image _characterPortrait;
    [SerializeField, Min(1f)] private float _selectedScale = 1.035f;
    [SerializeField, Min(0.01f)] private float _selectionDuration = 0.16f;

    private Action<MatchReplayCardUI> _selected;
    private string _replayId;
    private bool _isSelected;
    private float _scaleVelocity;

    public string ReplayId { get { return _replayId; } }
    public bool IsSelected { get { return _isSelected; } }
    public bool IsDownloaded { get; private set; }

    private void Awake()
    {
        if (_button)
        {
            _button.onClick.AddListener(Select);
        }
    }

    private void Update()
    {
        if (!_visualRoot)
        {
            return;
        }
        float target = _isSelected ? _selectedScale : 1f;
        float current = Mathf.SmoothDamp(_visualRoot.localScale.x, target,
            ref _scaleVelocity, _selectionDuration, Mathf.Infinity, Time.unscaledDeltaTime);
        _visualRoot.localScale = Vector3.one * current;
    }

    private void OnDestroy()
    {
        if (_button)
        {
            _button.onClick.RemoveListener(Select);
        }
    }

    public void Bind(string replayId, string modeName, string kindName,
        Action<MatchReplayCardUI> selected)
    {
        _replayId = replayId;
        _selected = selected;
        if (_modeText)
        {
            _modeText.text = modeName;
        }
        if (_kindText)
        {
            _kindText.text = kindName;
        }
        SetMapSprite(null);
        SetCharacterPortrait(null);
        SetDownloaded(false);
        SetSelected(false, true);
    }

    public void SetDownloaded(bool downloaded)
    {
        IsDownloaded = downloaded;
        if (_downloadedText)
        {
            _downloadedText.gameObject.SetActive(downloaded);
        }
    }

    public void SetMapSprite(Sprite sprite)
    {
        if (_mapImage)
        {
            _mapImage.sprite = sprite;
            _mapImage.enabled = sprite;
        }
        if (_mapAspect && sprite)
        {
            _mapAspect.aspectRatio = sprite.rect.width / Mathf.Max(1f, sprite.rect.height);
        }
    }

    public void SetCharacterPortrait(Sprite sprite)
    {
        if (_characterPortrait)
        {
            _characterPortrait.sprite = sprite;
            _characterPortrait.enabled = sprite;
        }
    }

    public void SetSelected(bool selected, bool immediate = false)
    {
        _isSelected = selected;
        if (_selectionOutline)
        {
            _selectionOutline.enabled = selected;
        }
        if (immediate && _visualRoot)
        {
            _scaleVelocity = 0f;
            _visualRoot.localScale = Vector3.one * (selected ? _selectedScale : 1f);
        }
    }

    private void Select()
    {
        if (!string.IsNullOrWhiteSpace(_replayId))
        {
            _selected?.Invoke(this);
        }
    }
}
