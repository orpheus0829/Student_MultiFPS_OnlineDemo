using System;
using UnityEngine;
using UnityEngine.EventSystems;

[DisallowMultipleComponent]
public sealed class NetworkKickRow : MonoBehaviour, IPointerClickHandler
{
    private string _participantId = string.Empty;
    private bool _clickEnabled;

    public void Bind(string participantId, bool clickEnabled)
    {
        _participantId = participantId ?? string.Empty;
        _clickEnabled = clickEnabled;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!_clickEnabled || eventData == null ||
            eventData.button != PointerEventData.InputButton.Left)
        {
            return;
        }
        Action<string> handler = ScoreboardUI.RoomRowClickHandler;
        if (handler != null && !string.IsNullOrWhiteSpace(_participantId))
        {
            handler(_participantId);
        }
    }
}
