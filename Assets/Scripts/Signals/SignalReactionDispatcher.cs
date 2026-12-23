using System.Collections.Generic;
using UnityEngine;

public sealed class SignalReactionDispatcher : ISignalDecisionSink
{
    private static readonly List<ISignalDecisionReceiver> Receivers =
        new List<ISignalDecisionReceiver>();
    private static readonly SignalReactionDispatcher Sink = new SignalReactionDispatcher();

    private SignalReactionDispatcher()
    {
    }

    public static void Register(ISignalDecisionReceiver receiver)
    {
        if (receiver != null && !Receivers.Contains(receiver))
        {
            Receivers.Add(receiver);
        }
    }

    public static void Unregister(ISignalDecisionReceiver receiver)
    {
        Receivers.Remove(receiver);
    }

    public static void React(SignalMessage message, SignalDefinition definition)
    {
        if (message == null || definition == null)
        {
            return;
        }
        IReadOnlyList<SignalReactionSO> reactions = definition.Reactions;
        for (int i = 0; i < reactions.Count; i++)
        {
            SignalReactionSO reaction = reactions[i];
            if (reaction)
            {
                ((ISignalReaction)reaction).React(message, Sink);
            }
        }
    }

    public void Distribute(SignalDecisionPatch patch)
    {
        for (int i = Receivers.Count - 1; i >= 0; i--)
        {
            ISignalDecisionReceiver receiver = Receivers[i];
            if (!receiver.CanReceiveSignals || !patch.CanApply(receiver.SignalIdentity))
            {
                continue;
            }
            if (patch.ReceiveRadius > 0f && Vector3.Distance(
                receiver.SignalIdentity.transform.position, patch.Position) > patch.ReceiveRadius)
            {
                continue;
            }
            receiver.ReceiveSignalDecision(patch);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        Receivers.Clear();
    }
}
