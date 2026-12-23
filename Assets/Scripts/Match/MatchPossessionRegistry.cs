using System.Collections.Generic;

public sealed class MatchPossessionRegistry
{
    private readonly Dictionary<MatchParticipant, MatchParticipant> _ownerByActor =
        new Dictionary<MatchParticipant, MatchParticipant>();
    private readonly Dictionary<MatchParticipant, MatchParticipant> _actorByOwner =
        new Dictionary<MatchParticipant, MatchParticipant>();

    public bool TryAcquire(MatchParticipant owner, MatchParticipant actor)
    {
        if (owner == null || actor == null || owner == actor || owner.IsAI ||
            !actor.IsAI || owner.Team != actor.Team ||
            _actorByOwner.ContainsKey(owner) || _ownerByActor.ContainsKey(actor))
        {
            return false;
        }

        _ownerByActor.Add(actor, owner);
        _actorByOwner.Add(owner, actor);
        return true;
    }

    public MatchParticipant GetStatOwner(MatchParticipant actor)
    {
        if (actor != null && _ownerByActor.TryGetValue(
            actor, out MatchParticipant owner))
        {
            return owner;
        }
        return actor;
    }

    public void ReleaseByActor(MatchParticipant actor)
    {
        if (actor == null || !_ownerByActor.TryGetValue(
            actor, out MatchParticipant owner))
        {
            return;
        }

        _ownerByActor.Remove(actor);
        _actorByOwner.Remove(owner);
    }

    public void ReleaseByOwner(MatchParticipant owner)
    {
        if (owner == null || !_actorByOwner.TryGetValue(
            owner, out MatchParticipant actor))
        {
            return;
        }

        ReleaseByActor(actor);
    }

    public void Clear()
    {
        _ownerByActor.Clear();
        _actorByOwner.Clear();
    }
}
