using UnityEngine;

[CreateAssetMenu(fileName = "AttackReaction", menuName = "GunDemo/信号/反应/进攻地点")]
public sealed class SignalAttackReactionSO : SignalReactionSO
{
    public override void React(SignalMessage message, ISignalDecisionSink sink)
    {
        Distribute(message, sink, SignalDecisionKind.Attack);
    }
}
