using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MatchPreparationHud : MonoBehaviour
{
    [SerializeField] private TMP_Text _destinationText;
    [SerializeField] private TMP_Text _instructionText;
    [SerializeField] private Image _playerIcon;
    [SerializeField] private TMP_Text _occupancyText;
    [SerializeField] private TMP_Text _countdownText;
    [SerializeField] private Color _normalCountdown = Color.white;
    [SerializeField] private Color _readyCountdown = new Color32(255, 214, 64, 255);

    public void SetDestination(string mapName)
    {
        if (_destinationText)
        {
            _destinationText.text = "正在前往——" + mapName;
        }
        if (_instructionText)
        {
            _instructionText.text = "请站在准备区域内";
        }
    }

    public void SetOccupancy(int inside, int total)
    {
        if (_occupancyText)
        {
            _occupancyText.text = inside + "/" + total;
        }
    }

    public void SetCountdown(float seconds, bool majority)
    {
        if (!_countdownText)
        {
            return;
        }
        _countdownText.text = Mathf.Max(0, Mathf.CeilToInt(seconds)).ToString();
        _countdownText.color = majority ? _readyCountdown : _normalCountdown;
    }
}
