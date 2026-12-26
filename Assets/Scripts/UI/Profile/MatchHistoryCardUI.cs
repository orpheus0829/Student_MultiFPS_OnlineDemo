using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MatchHistoryCardUI : MonoBehaviour
{
    [Header("战绩卡片")]
    [SerializeField] private Button _button;
    [SerializeField] private TMP_Text _outcomeText;
    [SerializeField] private TMP_Text _friendlyScoreText;
    [SerializeField] private TMP_Text _hostileScoreText;
    [SerializeField] private TMP_Text _modeText;
    [SerializeField] private TMP_Text _dateText;
    [SerializeField] private TMP_Text _mapNameText;
    [SerializeField] private Image _mapImage;

    private MatchHistoryRecord _record;
    private Action<MatchHistoryRecord> _selected;

    private void Awake()
    {
        if (_button)
        {
            _button.onClick.AddListener(Select);
        }
    }

    private void OnDestroy()
    {
        if (_button)
        {
            _button.onClick.RemoveListener(Select);
        }
    }

    public void Bind(MatchHistoryRecord record, Action<MatchHistoryRecord> selected)
    {
        _record = record;
        _selected = selected;
        if (_outcomeText)
        {
            _outcomeText.text = GetOutcomeText(record);
            _outcomeText.color = GetOutcomeColor(record);
        }
        if (_friendlyScoreText)
        {
            _friendlyScoreText.text = FormatScore(record, true);
        }
        if (_hostileScoreText)
        {
            _hostileScoreText.text = FormatScore(record, false);
        }
        if (_modeText)
        {
            _modeText.text = record.ModeName;
        }
        if (_dateText)
        {
            _dateText.text = FormatDate(record.FinishedAtUtc);
        }
        if (_mapNameText)
        {
            _mapNameText.text = record.MapName;
        }
        SetMapSprite(null);
    }

    public void SetMapSprite(Sprite sprite)
    {
        if (_mapImage)
        {
            _mapImage.sprite = sprite;
            _mapImage.enabled = sprite;
        }
    }

    public static string GetOutcomeText(MatchHistoryOutcome outcome)
    {
        return outcome == MatchHistoryOutcome.Win ? "胜利" :
            outcome == MatchHistoryOutcome.Loss ? "战败" : "平局";
    }

    public static Color GetOutcomeColor(MatchHistoryOutcome outcome)
    {
        return outcome == MatchHistoryOutcome.Win ? new Color32(109, 207, 255, 255) :
            outcome == MatchHistoryOutcome.Loss ? new Color32(255, 108, 99, 255) :
            new Color32(232, 210, 148, 255);
    }

    public static string GetOutcomeText(MatchHistoryRecord record)
    {
        return record != null && record.LeftEarly
            ? "提前退出" : GetOutcomeText(record != null ? record.Outcome : MatchHistoryOutcome.Loss);
    }

    public static Color GetOutcomeColor(MatchHistoryRecord record)
    {
        return record != null && record.LeftEarly
            ? new Color32(255, 108, 99, 255)
            : GetOutcomeColor(record != null ? record.Outcome : MatchHistoryOutcome.Loss);
    }

    public static string FormatScore(MatchHistoryRecord record, bool friendly)
    {
        if (record.IsBomb && !record.HasScoreSnapshot)
        {
            return "—";
        }
        return (friendly ? record.FriendlyScore : record.HostileScore).ToString("00");
    }

    public static string FormatDate(string value)
    {
        if (DateTime.TryParse(value, null, System.Globalization.DateTimeStyles.RoundtripKind,
            out DateTime date))
        {
            return date.ToLocalTime().ToString("yyyy.MM.dd  HH:mm");
        }
        return string.Empty;
    }

    private void Select()
    {
        if (_record != null)
        {
            _selected?.Invoke(_record);
        }
    }
}
