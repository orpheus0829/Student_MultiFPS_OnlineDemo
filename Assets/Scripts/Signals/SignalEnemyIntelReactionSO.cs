using UnityEngine;

[CreateAssetMenu(fileName = "EnemyIntelReaction", menuName = "GunDemo/信号/反应/共享敌情")]
public sealed class SignalEnemyIntelReactionSO : SignalReactionSO
{
    [SerializeField, Range(0.1f, 1f), InspectorName("情报可信度")]
    private float _confidence = 0.85f;

    public override void React(SignalMessage message, ISignalDecisionSink sink)
    {
        if (message == null)
        {
            return;
        }
        if (message.TargetHealth && message.FollowTarget)
        {
            Distribute(message, sink, SignalDecisionKind.EnemyIntel,
                message.TargetHealth, _confidence);
            return;
        }
        Distribute(message, sink, SignalDecisionKind.Observe);
    }
}
