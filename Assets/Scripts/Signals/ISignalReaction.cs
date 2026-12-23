public interface ISignalReaction
{
    void React(SignalMessage message, ISignalDecisionSink sink);
}

public interface ISignalDecisionSink
{
    void Distribute(SignalDecisionPatch patch);
}

public interface ISignalDecisionReceiver
{
    PlayerInfo SignalIdentity { get; }
    bool CanReceiveSignals { get; }
    void ReceiveSignalDecision(SignalDecisionPatch patch);
}
