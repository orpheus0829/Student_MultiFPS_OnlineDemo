using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MatchSetupModeButton : MonoBehaviour, IPointerClickHandler
{
    [SerializeField] private TMP_Text _label;
    [SerializeField] private Image _logo;

    private ModeDefinitionSO _mode;

    public event Action<ModeDefinitionSO> Selected;

    public void Bind(ModeDefinitionSO mode, Sprite logo = null)
    {
        _mode = mode;
        if (_label)
        {
            _label.text = mode ? mode.DisplayName : "未配置";
        }
        if (_logo)
        {
            _logo.sprite = logo;
            _logo.enabled = logo;
        }
        gameObject.SetActive(mode);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (_mode && (eventData.button == PointerEventData.InputButton.Left ||
            eventData.button == PointerEventData.InputButton.Right))
        {
            Selected?.Invoke(_mode);
        }
    }
}
