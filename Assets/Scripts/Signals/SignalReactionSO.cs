using UnityEngine;

public abstract class SignalReactionSO : ScriptableObject, ISignalReaction
{
    [Header("接收与时效")]
    [SerializeField, Min(0.1f), InspectorName("生效秒数（不超过信号时长）")]
    private float _duration = 6f;
    [SerializeField, InspectorName("决策优先级")]
    private int _priority = 50;
    [SerializeField, Min(0f), InspectorName("接收者距标记最大距离（0 为不限）")]
    private float _receiveRadius;
    [Header("地点行动")]
    [SerializeField, Min(0.8f), InspectorName("到达半径")]
    private float _arrivalRadius = 1.2f;
    [SerializeField, Min(0f), InspectorName("队员分散半径")]
    private float _spreadRadius = 3f;

    public abstract void React(SignalMessage message, ISignalDecisionSink sink);

    protected void Distribute(SignalMessage message, ISignalDecisionSink sink,
        SignalDecisionKind kind, CharacterHealth enemy = null, float confidence = 0f)
    {
        if (message == null || sink == null)
        {
            return;
        }
        sink.Distribute(new SignalDecisionPatch(message, kind, _duration, _priority,
            _receiveRadius, _arrivalRadius, _spreadRadius, enemy, confidence));
    }
}
