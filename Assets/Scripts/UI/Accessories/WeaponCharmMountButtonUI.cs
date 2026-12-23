using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class WeaponCharmMountButtonUI : MaskableGraphic, IPointerClickHandler
{
    public string MountId { get; private set; }
    public event Action<WeaponCharmMountButtonUI> Clicked;

    public void Configure(string mountId)
    {
        MountId = mountId;
        raycastTarget = true;
        gameObject.SetActive(true);
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && !eventData.dragging)
        {
            Clicked?.Invoke(this);
        }
    }
}
