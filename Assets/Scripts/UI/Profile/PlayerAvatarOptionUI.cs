using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PlayerAvatarOptionUI : MonoBehaviour
{
    [Header("头像选项")]
    [SerializeField] private Button _button;
    [SerializeField] private Button _importButton;
    [SerializeField] private Image _portrait;
    [SerializeField] private TMP_Text _nameText;
    [SerializeField] private GameObject _selected;

    private string _avatarId;
    private Action<string> _selection;
    private Action _import;

    private void Awake()
    {
        if (_button)
        {
            _button.onClick.AddListener(Select);
        }
        if (_importButton)
        {
            _importButton.onClick.AddListener(Import);
        }
    }

    private void OnDestroy()
    {
        if (_button)
        {
            _button.onClick.RemoveListener(Select);
        }
        if (_importButton)
        {
            _importButton.onClick.RemoveListener(Import);
        }
    }

    public void Bind(string avatarId, string displayName, bool selected, Action<string> selection,
        Action import = null)
    {
        _avatarId = avatarId;
        _selection = selection;
        _import = import;
        if (_importButton)
        {
            _importButton.enabled = import != null;
        }
        if (_nameText)
        {
            _nameText.text = displayName;
            _nameText.raycastTarget = import != null;
        }
        SetSelected(selected);
        SetPortrait(null);
    }

    public void SetPortrait(Sprite sprite)
    {
        if (_button && _import != null)
        {
            _button.interactable = true;
        }
        if (_portrait)
        {
            _portrait.sprite = sprite;
            _portrait.enabled = sprite;
            _portrait.preserveAspect = true;
        }
    }

    public void SetSelected(bool selected)
    {
        if (_selected)
        {
            _selected.SetActive(selected);
        }
    }

    public bool Matches(string avatarId)
    {
        return string.Equals(_avatarId, avatarId, StringComparison.Ordinal);
    }

    private void Select()
    {
        if (_import != null)
        {
            _import.Invoke();
            return;
        }
        _selection?.Invoke(_avatarId);
    }

    private void Import()
    {
        _import?.Invoke();
    }
}
