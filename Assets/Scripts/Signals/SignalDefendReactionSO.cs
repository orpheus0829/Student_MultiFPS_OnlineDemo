using UnityEngine;

[CreateAssetMenu(fileName = "DefendReaction", menuName = "GunDemo/信号/反应/防守架枪")]
public sealed class SignalDefendReactionSO : SignalReactionSO
{
    public override void React(SignalMessage message, ISignalDecisionSink sink)
    {
        Distribute(message, sink, SignalDecisionKind.Defend);
    }
}
