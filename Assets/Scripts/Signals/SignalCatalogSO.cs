using System;
using System.Collections.Generic;
using UnityEngine;

public enum SignalTargetKind
{
    [InspectorName("地点")] Location,
    [InspectorName("敌人")] Enemy,
    [InspectorName("C4")] Bomb,
    [InspectorName("掉落枪械")] Weapon
}

[Serializable]
public sealed class SignalCharacterLine
{
    [SerializeField, InspectorName("角色模型 ID")] private string _modelId;
    [SerializeField, InspectorName("发出后的角色台词")] private string _text;
    [SerializeField, ResourceId(typeof(AudioClip)), InspectorName("语音")]
    private string _audioResourceId;

    public string ModelId { get { return _modelId; } }
    public string Text { get { return _text; } }
    public string AudioResourceId { get { return _audioResourceId; } }

    internal static SignalCharacterLine Create(string modelId, string text, string audioResourceId)
    {
        SignalCharacterLine line = new SignalCharacterLine();
        line._modelId = modelId ?? string.Empty;
        line._text = text ?? string.Empty;
        line._audioResourceId = audioResourceId ?? string.Empty;
        return line;
    }
}

[Serializable]
public sealed class SignalDefinition
{
    [SerializeField, InspectorName("稳定 ID")] private string _id;
    [SerializeField, InspectorName("轮盘文字")] private string _label;
    [SerializeField, InspectorName("在轮盘显示")] private bool _showInWheel = true;
    [SerializeField, ResourceId(typeof(Sprite)), InspectorName("剪影")]
    private string _iconResourceId;
    [SerializeField, ResourceId(typeof(Sprite)), InspectorName("未识别到对象时的剪影")]
    private string _fallbackIconResourceId;
    [SerializeField, Min(0.1f), InspectorName("显示秒数")] private float _duration = 6f;
    [SerializeField, InspectorName("信号颜色")] private Color _color = Color.cyan;
    [SerializeField, InspectorName("系统提示（{0} 玩家名，{1} 枪械名）")]
    private string _notice = "[{0}]标记了一个地点";
    [SerializeField, InspectorName("识别对象")] private SignalTargetKind _targetKind;
    [SerializeField, InspectorName("单点识别优先级（0 为不参与）")]
    private int _quickPriority;
    [SerializeField, Min(0f), InspectorName("射线容错半径（米）")]
    private float _recognitionRadius = 0.65f;
    [SerializeField, Min(1f), InspectorName("识别距离（米）")]
    private float _range = 120f;
    [SerializeField, InspectorName("各角色台词与语音")]
    private SignalCharacterLine[] _characterLines = Array.Empty<SignalCharacterLine>();
    [SerializeField, InspectorName("AI 信号反应资产")]
    private SignalReactionSO[] _reactions = Array.Empty<SignalReactionSO>();

    public string Id { get { return _id; } }
    public string Label { get { return _label; } }
    public bool ShowInWheel { get { return _showInWheel; } }
    public string IconResourceId { get { return _iconResourceId; } }
    public string FallbackIconResourceId { get { return _fallbackIconResourceId; } }
    public float Duration { get { return _duration; } }
    public Color Color { get { return _color; } }
    public SignalTargetKind TargetKind { get { return _targetKind; } }
    public int QuickPriority { get { return _quickPriority; } }
    public float RecognitionRadius { get { return _recognitionRadius; } }
    public float Range { get { return _range; } }
    public IReadOnlyList<SignalReactionSO> Reactions { get { return _reactions; } }

    public string FormatNotice(string playerName, string weaponName = null)
    {
        string notice = (_notice ?? string.Empty).Replace("{0}", playerName);
        if (!string.IsNullOrWhiteSpace(weaponName) && !notice.Contains("{1}"))
        {
            notice += "：" + weaponName;
        }
        return notice.Replace("{1}", weaponName ?? "枪械");
    }

    public SignalCharacterLine FindLine(string modelId)
    {
        for (int i = 0; i < _characterLines.Length; i++)
        {
            if (_characterLines[i] != null && _characterLines[i].ModelId == modelId)
            {
                return _characterLines[i];
            }
        }
        return null;
    }
}

[CreateAssetMenu(fileName = "SignalCatalog", menuName = "GunDemo/信号/统一信号数据盒")]
public sealed class SignalCatalogSO : ScriptableObject
{
    public const string ResourceId = "signal.catalog";

    [SerializeField, Min(0.05f), InspectorName("长按打开秒数")] private float _holdSeconds = 0.1f;
    [SerializeField, Min(0.1f), InspectorName("发送最短间隔")] private float _cooldown = 0.65f;
    [SerializeField, InspectorName("单点无识别时使用的已有选项")]
    private string _quickFallbackId = "location";
    [SerializeField, ResourceId(typeof(MatchReplayPortraitCatalogSO)), InspectorName("角色头像目录")]
    private string _portraitCatalogId = "ui.match.replay.portrait_catalog";
    [SerializeField, InspectorName("信号选项")]
    private SignalDefinition[] _signals = Array.Empty<SignalDefinition>();

    public float HoldSeconds { get { return _holdSeconds; } }
    public float Cooldown { get { return _cooldown; } }
    public string QuickFallbackId { get { return _quickFallbackId; } }
    public string PortraitCatalogId { get { return _portraitCatalogId; } }
    public IReadOnlyList<SignalDefinition> Signals { get { return _signals; } }

    public SignalDefinition Find(string id)
    {
        for (int i = 0; i < _signals.Length; i++)
        {
            if (_signals[i] != null && _signals[i].Id == id)
            {
                return _signals[i];
            }
        }
        return null;
    }
}
