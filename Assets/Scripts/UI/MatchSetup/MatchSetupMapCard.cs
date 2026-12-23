using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

[DisallowMultipleComponent]
public sealed class MatchSetupMapCard : MonoBehaviour, IPointerClickHandler
{
    [SerializeField] private AddressableImage _preview;
    [SerializeField] private TMP_Text _label;

    private MapDefinitionSO _map;

    public event Action<MatchSetupMapCard> Selected;
    public MapDefinitionSO Map { get { return _map; } }

    public void Bind(MapDefinitionSO map)
    {
        _map = map;
        if (_label)
        {
            _label.text = map ? map.DisplayName : "未配置";
        }
        if (_preview)
        {
            _preview.SetResourceId(map ? map.PreviewResourceId : string.Empty);
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (_map && (eventData.button == PointerEventData.InputButton.Left ||
            eventData.button == PointerEventData.InputButton.Right))
        {
            Selected?.Invoke(this);
        }
    }
}
