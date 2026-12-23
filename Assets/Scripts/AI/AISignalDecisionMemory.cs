using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public sealed class AISignalDecisionMemory
{
    private sealed class Entry
    {
        public SignalDecisionPatch Patch;
        public bool Planned;
        public bool HasDestination;
        public Vector3 Destination;
    }

    private const int Capacity = 12;
    private readonly List<Entry> _entries = new List<Entry>();
    private readonly PlayerInfo _identity;
    private readonly Transform _owner;
    private readonly AIWorldModel _world;
    private readonly NavMeshPath _path = new NavMeshPath();

    public int Count { get { return _entries.Count; } }

    public AISignalDecisionMemory(PlayerInfo identity, Transform owner, AIWorldModel world)
    {
        _identity = identity;
        _owner = owner;
        _world = world;
    }

    public void Receive(SignalDecisionPatch patch)
    {
        if (!patch.CanApply(_identity))
        {
            return;
        }
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            SignalDecisionPatch previous = _entries[i].Patch;
            if (previous.Kind == patch.Kind && previous.Source.Sender == patch.Source.Sender)
            {
                if (previous.Enemy != patch.Enemy)
                {
                    _world.ForgetSignalIntel(previous.Enemy);
                }
                _entries.RemoveAt(i);
            }
        }
        if (_entries.Count >= Capacity)
        {
            _world.ForgetSignalIntel(_entries[0].Patch.Enemy);
            _entries.RemoveAt(0);
        }
        _entries.Add(new Entry { Patch = patch });
    }

    public void Clear()
    {
        _entries.Clear();
        _world.ClearSignalIntel();
    }

    public void Tick()
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            SignalDecisionPatch patch = _entries[i].Patch;
            if (!patch.CanApply(_identity))
            {
                _world.ForgetSignalIntel(patch.Enemy);
                _entries.RemoveAt(i);
            }
        }
        for (int i = 0; i < _entries.Count; i++)
        {
            SignalDecisionPatch patch = _entries[i].Patch;
            if (patch.Kind == SignalDecisionKind.EnemyIntel)
            {
                _world.ReceiveSignalIntel(patch.Enemy, patch.Position,
                    patch.Confidence, patch.ExpiresAt);
            }
        }
    }

    public bool ApplyIntent(ref AIIntent intent, AIObjective? modeObjective)
    {
        if (intent.Behavior == AIBehaviorId.Retreat ||
            intent.Behavior == AIBehaviorId.TakeCover ||
            intent.Target != null && intent.Target.Visible ||
            modeObjective.HasValue && IsProtectedObjective(modeObjective.Value))
        {
            return false;
        }
        Entry selected = null;
        for (int i = 0; i < _entries.Count; i++)
        {
            Entry candidate = _entries[i];
            if (candidate.Patch.Kind == SignalDecisionKind.EnemyIntel ||
                !candidate.Patch.CanApply(_identity))
            {
                continue;
            }
            if (selected == null || candidate.Patch.Priority > selected.Patch.Priority ||
                candidate.Patch.Priority == selected.Patch.Priority &&
                candidate.Patch.Source.Sequence > selected.Patch.Source.Sequence)
            {
                selected = candidate;
            }
        }
        if (selected == null || intent.Target != null && !intent.Target.IsSignalOnly)
        {
            return false;
        }
        for (int i = 0; intent.Target != null && i < _entries.Count; i++)
        {
            SignalDecisionPatch intel = _entries[i].Patch;
            if (intel.Kind == SignalDecisionKind.EnemyIntel &&
                intel.Enemy == intent.Target.Actor && intel.Priority > selected.Patch.Priority)
            {
                return false;
            }
        }

        SignalDecisionPatch patch = selected.Patch;
        intent.HasLookPosition = true;
        intent.LookPosition = patch.Position + Vector3.up * 1.15f;
        intent.Fire = false;
        intent.AllowMovingFire = false;
        intent.Mobility = AIMobilityIntent.None;
        intent.ProtectedByCover = false;
        intent.CombatTactic = AICombatTactic.HoldAngle;
        intent.Target = null;
        intent.Aim = true;
        intent.Sprint = false;
        intent.HasMoveDestination = false;
        if (patch.Kind == SignalDecisionKind.Observe)
        {
            return true;
        }
        if (!selected.Planned)
        {
            PlanDestination(selected);
        }
        if (selected.HasDestination && !AIPathNavigator.IsWithinArrivalTolerance(
            _owner.position, selected.Destination, patch.ArrivalRadius))
        {
            intent.HasMoveDestination = true;
            intent.MoveDestination = selected.Destination;
            intent.CombatTactic = AICombatTactic.Advance;
            intent.Sprint = patch.Kind == SignalDecisionKind.Attack &&
                Vector3.Distance(_owner.position, selected.Destination) > 10f;
            intent.Aim = false;
            intent.HasLookPosition = false;
        }
        return true;
    }

    private void PlanDestination(Entry entry)
    {
        entry.Planned = true;
        SignalDecisionPatch patch = entry.Patch;
        Vector3 towardOwner = _owner.position - patch.Position;
        towardOwner.y = 0f;
        if (towardOwner.sqrMagnitude < 0.01f)
        {
            towardOwner = -_owner.forward;
        }
        float angle = _owner.GetInstanceID() % 5 * 14f;
        Vector3 offset = Quaternion.Euler(0f, angle, 0f) * towardOwner.normalized;
        Vector3 desired = patch.Position + offset * patch.SpreadRadius;
        if (NavMesh.SamplePosition(_owner.position, out NavMeshHit start, 2f, NavMesh.AllAreas) &&
            NavMesh.SamplePosition(desired, out NavMeshHit destination, 4f, NavMesh.AllAreas) &&
            NavMesh.CalculatePath(start.position, destination.position, NavMesh.AllAreas, _path) &&
            _path.status == NavMeshPathStatus.PathComplete)
        {
            entry.HasDestination = true;
            entry.Destination = destination.position;
        }
    }

    private static bool IsProtectedObjective(AIObjective objective)
    {
        return objective.ForceCommit || objective.AllowInteraction ||
            objective.Kind == AIObjectiveKind.Bomb || objective.Kind == AIObjectiveKind.RecoverBomb;
    }
}
