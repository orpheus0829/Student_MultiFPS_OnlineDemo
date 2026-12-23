using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class RangeTargetManagerItem : MonoBehaviour, IPointerClickHandler
{
    [SerializeField] private Image _silhouette;
    [SerializeField] private TMP_Text _nameText;
    private RangeTargetCtrl _target;

    public event Action<RangeTargetManagerItem, Vector2> ContextRequested;
    public RangeTargetCtrl Target { get { return _target; } }

    public void Bind(RangeTargetCtrl target, Sprite silhouette)
    {
        _target = target;
        if (_nameText) _nameText.text = target ? target.DisplayName : string.Empty;
        if (_silhouette)
        {
            _silhouette.sprite = silhouette;
            _silhouette.enabled = silhouette;
            _silhouette.preserveAspect = true;
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Right ||
            eventData.button == PointerEventData.InputButton.Left)
            ContextRequested?.Invoke(this, eventData.position);
    }
}
