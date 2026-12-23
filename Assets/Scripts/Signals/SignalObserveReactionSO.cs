using UnityEngine;

[CreateAssetMenu(fileName = "ObserveReaction", menuName = "GunDemo/信号/反应/注意地点")]
public sealed class SignalObserveReactionSO : SignalReactionSO
{
    public override void React(SignalMessage message, ISignalDecisionSink sink)
    {
        Distribute(message, sink, SignalDecisionKind.Observe);
    }
}
