using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class MatchReplayInstructionStream : IList<MatchReplayInstruction>, IReadOnlyList<MatchReplayInstruction>, IList
{
    [Serializable]
    private struct Record
    {
        public int Route;
        public int Payload;
    }

    [Serializable]
    private struct Segment
    {
        public int FirstIndex;
        public int Stamp;
        public int Clock;
        public long Sequence;
    }

    [Serializable]
    private struct Stamp : IEquatable<Stamp>
    {
        public long MatchTimeBits;
        public int RoundIndex;
        public long RoundTimeBits;
        public long Tick;

        public bool Equals(Stamp other)
        {
            return MatchTimeBits == other.MatchTimeBits && RoundIndex == other.RoundIndex &&
                RoundTimeBits == other.RoundTimeBits && Tick == other.Tick;
        }

        public override bool Equals(object value)
        {
            return value is Stamp other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = MatchTimeBits.GetHashCode();
                hash = hash * 397 ^ RoundIndex;
                hash = hash * 397 ^ RoundTimeBits.GetHashCode();
                return hash * 397 ^ Tick.GetHashCode();
            }
        }
    }

    [Serializable]
    private struct Clock : IEquatable<Clock>
    {
        public int FrameCount;
        public float DeltaTime;
        public float UnscaledDeltaTime;
        public float TimeScale;
        public long TimeBits;
        public long UnscaledTimeBits;

        public bool Equals(Clock other)
        {
            return FrameCount == other.FrameCount && DeltaTime.Equals(other.DeltaTime) &&
                UnscaledDeltaTime.Equals(other.UnscaledDeltaTime) && TimeScale.Equals(other.TimeScale) &&
                TimeBits == other.TimeBits && UnscaledTimeBits == other.UnscaledTimeBits;
        }

        public override bool Equals(object value)
        {
            return value is Clock other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = FrameCount;
                hash = hash * 397 ^ DeltaTime.GetHashCode();
                hash = hash * 397 ^ UnscaledDeltaTime.GetHashCode();
                hash = hash * 397 ^ TimeScale.GetHashCode();
                hash = hash * 397 ^ TimeBits.GetHashCode();
                return hash * 397 ^ UnscaledTimeBits.GetHashCode();
            }
        }
    }

    [Serializable]
    private struct Route : IEquatable<Route>
    {
        public MatchReplayInstructionKind Kind;
        public int ActorSlot;
        public int Target;
        public int Method;

        public bool Equals(Route other)
        {
            return Kind == other.Kind && ActorSlot == other.ActorSlot && Target == other.Target && Method == other.Method;
        }

        public override bool Equals(object value)
        {
            return value is Route other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (int)Kind;
                hash = hash * 397 ^ ActorSlot;
                hash = hash * 397 ^ Target;
                return hash * 397 ^ Method;
            }
        }
    }

    [SerializeField] private List<Record> _records = new List<Record>();
    [SerializeField] private List<Segment> _segments = new List<Segment>();
    [SerializeField] private List<Stamp> _stamps = new List<Stamp>();
    [SerializeField] private List<Clock> _clocks = new List<Clock>();
    [SerializeField] private List<Route> _routes = new List<Route>();
    [SerializeField] private List<string> _targets = new List<string>();
    [SerializeField] private List<string> _methods = new List<string>();
    [SerializeField] private List<string> _continuations = new List<string>();
    [SerializeField] private List<GameplayOperation> _operations = new List<GameplayOperation>();
    [SerializeField] private List<GameplayMatchLifecycleState> _lifecycles = new List<GameplayMatchLifecycleState>();

    [SerializeField] private List<MatchReplayParticipantEvent> _participantEvents = new List<MatchReplayParticipantEvent>();
    internal IReadOnlyList<MatchReplayParticipantEvent> ParticipantEvents => _participantEvents;

    [NonSerialized] private Dictionary<Stamp, int> _stampIndices;
    [NonSerialized] private Dictionary<Clock, int> _clockIndices;
    [NonSerialized] private Dictionary<Route, int> _routeIndices;
    [NonSerialized] private Dictionary<string, int> _targetIndices;
    [NonSerialized] private Dictionary<string, int> _methodIndices;
    [NonSerialized] private Dictionary<string, int> _continuationIndices;
    [NonSerialized] private int _lastSegmentIndex;

    public int Count
    {
        get { return _records.Count; }
    }

    public bool IsReadOnly
    {
        get { return false; }
    }

    public MatchReplayInstruction this[int index]
    {
        get { return Decode(index); }
        set
        {
            ValidateIndex(index);
            if (value == null) throw new ArgumentNullException(nameof(value));
            List<MatchReplayInstruction> values = new List<MatchReplayInstruction>(this);
            values[index] = value;
            Replace(values);
        }
    }

    bool IList.IsFixedSize { get { return false; } }
    bool IList.IsReadOnly { get { return false; } }
    bool ICollection.IsSynchronized { get { return false; } }
    object ICollection.SyncRoot { get { return this; } }

    object IList.this[int index]
    {
        get { return this[index]; }
        set { this[index] = RequireInstruction(value); }
    }

    public void AddStep(MatchReplayTimestamp stamp, GameplaySimulationStep step)
    {
        if (step == null) throw new ArgumentNullException(nameof(step));
        Append(stamp, MatchReplayInstructionKind.Step, -1, step, -1);
    }

    public void AddOperation(MatchReplayTimestamp stamp, int actorSlot, GameplayOperation operation,
        GameplaySimulationStep clock)
    {
        int payload = _operations.Count;
        operation = CloneOperation(operation);
        _operations.Add(operation);
        Append(stamp, MatchReplayInstructionKind.Operation, actorSlot, clock, payload);
    }

    public void AddBootstrap(MatchReplayTimestamp stamp, int bootstrapIndex, GameplaySimulationStep clock)
    {
        Append(stamp, MatchReplayInstructionKind.Bootstrap, -1, clock, bootstrapIndex);
    }

    public void AddContinuation(MatchReplayTimestamp stamp, string continuationId, GameplaySimulationStep clock)
    {
        EnsureIndices();
        int payload = InternString(continuationId, _continuations, _continuationIndices);
        Append(stamp, MatchReplayInstructionKind.AsyncContinuation, -1, clock, payload);
    }

    public void AddLifecycle(MatchReplayTimestamp stamp, GameplayMatchLifecycleState lifecycle,
        GameplaySimulationStep clock)
    {
        int payload = lifecycle == null ? -1 : _lifecycles.Count;
        if (lifecycle != null) _lifecycles.Add(CloneLifecycle(lifecycle));
        Append(stamp, MatchReplayInstructionKind.Lifecycle, -1, clock, payload);
    }

    public void AddParticipantChange(MatchReplayTimestamp stamp, MatchParticipantChange change,
        GameplaySimulationStep clock)
    {
        int payload = _participantEvents.Count;
        _participantEvents.Add(new MatchReplayParticipantEvent { Change = change });
        Append(stamp, MatchReplayInstructionKind.ParticipantChange, change.Slot, clock, payload);
    }

    public MatchReplayInstructionStream CreateSnapshot()
    {
        MatchReplayInstructionStream result = new MatchReplayInstructionStream
        {
            _records = new List<Record>(_records),
            _segments = new List<Segment>(_segments),
            _stamps = new List<Stamp>(_stamps),
            _clocks = new List<Clock>(_clocks),
            _routes = new List<Route>(_routes),
            _targets = new List<string>(_targets),
            _methods = new List<string>(_methods),
            _continuations = new List<string>(_continuations),
            _operations = new List<GameplayOperation>(_operations.Count),
            _lifecycles = new List<GameplayMatchLifecycleState>(_lifecycles.Count)
        };
        for (int i = 0; i < _operations.Count; i++)
        {
            GameplayOperation operation = _operations[i];
            operation = CloneOperation(operation);
            result._operations.Add(operation);
        }
        for (int i = 0; i < _participantEvents.Count; i++)
        {
            result._participantEvents.Add(_participantEvents[i].Copy());
        }
        for (int i = 0; i < _lifecycles.Count; i++) result._lifecycles.Add(CloneLifecycle(_lifecycles[i]));
        return result;
    }

    public MatchReplayInstructionStream CreateWindow(int firstIndex, double endTime,
        IReadOnlyDictionary<int, int> bootstrapIndices)
    {
        MatchReplayInstructionStream result = new MatchReplayInstructionStream();
        result.EnsureIndices();
        int[] routes = new int[_routes.Count];
        int sourceSegmentIndex = -1;
        int stampIndex = -1;
        int clockIndex = -1;
        for (int i = Mathf.Clamp(firstIndex, 0, Count); i < Count; i++)
        {
            int segmentIndex = FindSegment(i);
            Segment sourceSegment = _segments[segmentIndex];
            if (segmentIndex != sourceSegmentIndex)
            {
                Stamp stamp = _stamps[sourceSegment.Stamp];
                if (BitConverter.Int64BitsToDouble(stamp.MatchTimeBits) > endTime) break;
                stampIndex = Intern(stamp, result._stamps, result._stampIndices);
                clockIndex = sourceSegment.Clock < 0 ? -1 :
                    Intern(_clocks[sourceSegment.Clock], result._clocks, result._clockIndices);
                sourceSegmentIndex = segmentIndex;
            }
            Record record = _records[i];
            Route route = _routes[record.Route];
            int payload = record.Payload;
            if (route.Kind == MatchReplayInstructionKind.Bootstrap)
            {
                if (bootstrapIndices == null ||
                    !bootstrapIndices.TryGetValue(payload, out payload))
                {
                    continue;
                }
            }
            else if (route.Kind == MatchReplayInstructionKind.ParticipantChange)
            {
                MatchReplayParticipantEvent change = _participantEvents[payload];
                payload = result._participantEvents.Count;
                result._participantEvents.Add(change.Copy());
            }
            else if (route.Kind == MatchReplayInstructionKind.Operation)
            {
                GameplayOperation operation = _operations[payload];
                operation = CloneOperation(operation);
                payload = result._operations.Count;
                result._operations.Add(operation);
            }
            else if (route.Kind == MatchReplayInstructionKind.AsyncContinuation && payload >= 0)
            {
                payload = InternString(_continuations[payload], result._continuations, result._continuationIndices);
            }
            else if (route.Kind == MatchReplayInstructionKind.Lifecycle && payload >= 0)
            {
                GameplayMatchLifecycleState lifecycle = CloneLifecycle(_lifecycles[payload]);
                payload = result._lifecycles.Count;
                result._lifecycles.Add(lifecycle);
            }
            int routeIndex = routes[record.Route] - 1;
            if (routeIndex < 0)
            {
                route.Target = route.Target < 0 ? -1 :
                    InternString(_targets[route.Target], result._targets, result._targetIndices);
                route.Method = route.Method < 0 ? -1 :
                    InternString(_methods[route.Method], result._methods, result._methodIndices);
                routeIndex = Intern(route, result._routes, result._routeIndices);
                routes[record.Route] = routeIndex + 1;
            }
            long sequence = unchecked(sourceSegment.Sequence + i - sourceSegment.FirstIndex);
            bool beginsSegment = result._segments.Count == 0;
            if (!beginsSegment)
            {
                Segment previous = result._segments[result._segments.Count - 1];
                beginsSegment = previous.Stamp != stampIndex || previous.Clock != clockIndex ||
                    unchecked(previous.Sequence + result.Count - previous.FirstIndex) != sequence;
            }
            if (beginsSegment)
            {
                result._segments.Add(new Segment
                { FirstIndex = result.Count, Stamp = stampIndex, Clock = clockIndex, Sequence = sequence });
            }
            result._records.Add(new Record { Route = routeIndex, Payload = payload });
        }
        return result;
    }

    public void Add(MatchReplayInstruction item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        int payload = -1;
        switch (item.Kind)
        {
            case MatchReplayInstructionKind.ParticipantChange:
                payload = _participantEvents.Count;
                _participantEvents.Add(item.ParticipantEvent.Copy());
                break;
            case MatchReplayInstructionKind.Operation:
                GameplayOperation operation = item.Operation;
                operation = CloneOperation(operation);
                payload = _operations.Count;
                _operations.Add(operation);
                break;
            case MatchReplayInstructionKind.Bootstrap:
                payload = item.BootstrapIndex;
                break;
            case MatchReplayInstructionKind.AsyncContinuation:
                EnsureIndices();
                payload = InternString(item.ContinuationId, _continuations, _continuationIndices);
                break;
            case MatchReplayInstructionKind.Lifecycle:
                if (item.Lifecycle != null)
                {
                    payload = _lifecycles.Count;
                    _lifecycles.Add(CloneLifecycle(item.Lifecycle));
                }
                break;
        }
        Append(item.Stamp, item.Kind, item.ActorSlot, item.Step, payload);
    }

    int IList.Add(object value)
    {
        int index = Count;
        Add(RequireInstruction(value));
        return index;
    }

    public void Clear()
    {
        _records.Clear();
        _segments.Clear();
        _stamps.Clear();
        _clocks.Clear();
        _routes.Clear();
        _targets.Clear();
        _methods.Clear();
        _continuations.Clear();
        _operations.Clear();
        _lifecycles.Clear();
        _participantEvents.Clear();
        _stampIndices?.Clear();
        _clockIndices?.Clear();
        _routeIndices?.Clear();
        _targetIndices?.Clear();
        _methodIndices?.Clear();
        _continuationIndices?.Clear();
        _lastSegmentIndex = 0;
    }

    public bool Contains(MatchReplayInstruction item)
    {
        return IndexOf(item) >= 0;
    }

    bool IList.Contains(object value)
    {
        return value is MatchReplayInstruction instruction && Contains(instruction);
    }

    public int IndexOf(MatchReplayInstruction item)
    {
        if (item == null) return -1;
        string expected = JsonUtility.ToJson(item);
        for (int i = 0; i < Count; i++)
            if (JsonUtility.ToJson(this[i]) == expected) return i;
        return -1;
    }

    int IList.IndexOf(object value)
    {
        return value is MatchReplayInstruction instruction ? IndexOf(instruction) : -1;
    }

    public void Insert(int index, MatchReplayInstruction item)
    {
        if (index < 0 || index > Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (item == null) throw new ArgumentNullException(nameof(item));
        if (index == Count)
        {
            Add(item);
            return;
        }
        List<MatchReplayInstruction> values = new List<MatchReplayInstruction>(this);
        values.Insert(index, item);
        Replace(values);
    }

    void IList.Insert(int index, object value)
    {
        Insert(index, RequireInstruction(value));
    }

    public bool Remove(MatchReplayInstruction item)
    {
        int index = IndexOf(item);
        if (index < 0) return false;
        RemoveAt(index);
        return true;
    }

    void IList.Remove(object value)
    {
        if (value is MatchReplayInstruction instruction) Remove(instruction);
    }

    public void RemoveAt(int index)
    {
        ValidateIndex(index);
        List<MatchReplayInstruction> values = new List<MatchReplayInstruction>(this);
        values.RemoveAt(index);
        Replace(values);
    }

    public void CopyTo(MatchReplayInstruction[] array, int arrayIndex)
    {
        if (array == null) throw new ArgumentNullException(nameof(array));
        if (arrayIndex < 0 || arrayIndex > array.Length) throw new ArgumentOutOfRangeException(nameof(arrayIndex));
        if (array.Length - arrayIndex < Count) throw new ArgumentException("目标数组空间不足。", nameof(array));
        for (int i = 0; i < Count; i++) array[arrayIndex + i] = this[i];
    }

    void ICollection.CopyTo(Array array, int index)
    {
        if (array == null) throw new ArgumentNullException(nameof(array));
        if (array.Rank != 1 || array.GetLowerBound(0) != 0) throw new ArgumentException("目标必须是一维零下标数组。", nameof(array));
        if (index < 0 || index > array.Length) throw new ArgumentOutOfRangeException(nameof(index));
        if (array.Length - index < Count) throw new ArgumentException("目标数组空间不足。", nameof(array));
        for (int i = 0; i < Count; i++) array.SetValue(this[i], index + i);
    }

    public IEnumerator<MatchReplayInstruction> GetEnumerator()
    {
        for (int i = 0; i < Count; i++) yield return this[i];
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    private void Append(MatchReplayTimestamp timestamp, MatchReplayInstructionKind kind, int actorSlot,
        GameplaySimulationStep step, int payload)
    {
        EnsureIndices();
        Stamp stamp = new Stamp
        {
            MatchTimeBits = BitConverter.DoubleToInt64Bits(timestamp.MatchTime),
            RoundIndex = timestamp.RoundIndex,
            RoundTimeBits = BitConverter.DoubleToInt64Bits(timestamp.RoundTime),
            Tick = timestamp.Tick
        };
        int stampIndex = Intern(stamp, _stamps, _stampIndices);
        int clockIndex = -1;
        if (step != null)
        {
            clockIndex = Intern(new Clock
            {
                FrameCount = step.FrameCount,
                DeltaTime = step.DeltaTime,
                UnscaledDeltaTime = step.UnscaledDeltaTime,
                TimeScale = step.TimeScale,
                TimeBits = BitConverter.DoubleToInt64Bits(step.Time),
                UnscaledTimeBits = BitConverter.DoubleToInt64Bits(step.UnscaledTime)
            }, _clocks, _clockIndices);
        }
        Route route = new Route
        {
            Kind = kind,
            ActorSlot = actorSlot,
            Target = step == null ? -1 : InternString(step.TargetId, _targets, _targetIndices),
            Method = step == null ? -1 : InternString(step.MethodName, _methods, _methodIndices)
        };
        int routeIndex = Intern(route, _routes, _routeIndices);
        bool beginsSegment = _segments.Count == 0;
        if (!beginsSegment)
        {
            Segment previous = _segments[_segments.Count - 1];
            beginsSegment = previous.Stamp != stampIndex || previous.Clock != clockIndex ||
                unchecked(previous.Sequence + Count - previous.FirstIndex) != timestamp.Sequence;
        }
        if (beginsSegment)
        {
            _segments.Add(new Segment
            {
                FirstIndex = Count,
                Stamp = stampIndex,
                Clock = clockIndex,
                Sequence = timestamp.Sequence
            });
        }
        _records.Add(new Record { Route = routeIndex, Payload = payload });
    }

    private MatchReplayInstruction Decode(int index)
    {
        ValidateIndex(index);
        Segment segment = _segments[FindSegment(index)];
        Stamp stamp = _stamps[segment.Stamp];
        Record record = _records[index];
        Route route = _routes[record.Route];
        MatchReplayInstruction result = new MatchReplayInstruction
        {
            Kind = route.Kind,
            ActorSlot = route.ActorSlot,
            Stamp = new MatchReplayTimestamp
            {
                MatchTime = BitConverter.Int64BitsToDouble(stamp.MatchTimeBits),
                RoundIndex = stamp.RoundIndex,
                RoundTime = BitConverter.Int64BitsToDouble(stamp.RoundTimeBits),
                Tick = stamp.Tick,
                Sequence = unchecked(segment.Sequence + index - segment.FirstIndex)
            }
        };
        if (segment.Clock >= 0)
        {
            Clock clock = _clocks[segment.Clock];
            result.Step = new GameplaySimulationStep
            {
                TargetId = route.Target < 0 ? null : _targets[route.Target],
                MethodName = route.Method < 0 ? null : _methods[route.Method],
                FrameCount = clock.FrameCount,
                DeltaTime = clock.DeltaTime,
                UnscaledDeltaTime = clock.UnscaledDeltaTime,
                TimeScale = clock.TimeScale,
                Time = BitConverter.Int64BitsToDouble(clock.TimeBits),
                UnscaledTime = BitConverter.Int64BitsToDouble(clock.UnscaledTimeBits)
            };
        }
        switch (route.Kind)
        {
            case MatchReplayInstructionKind.ParticipantChange:
                result.ParticipantEvent = _participantEvents[record.Payload];
                break;
            case MatchReplayInstructionKind.Operation:
                GameplayOperation operation = _operations[record.Payload];
                operation = CloneOperation(operation);
                result.Operation = operation;
                break;
            case MatchReplayInstructionKind.Bootstrap:
                result.BootstrapIndex = record.Payload;
                break;
            case MatchReplayInstructionKind.AsyncContinuation:
                result.ContinuationId = record.Payload < 0 ? null : _continuations[record.Payload];
                break;
            case MatchReplayInstructionKind.Lifecycle:
                result.Lifecycle = record.Payload < 0 ? null : CloneLifecycle(_lifecycles[record.Payload]);
                break;
        }
        return result;
    }

    private int FindSegment(int index)
    {
        if (_lastSegmentIndex >= 0 && _lastSegmentIndex < _segments.Count &&
            _segments[_lastSegmentIndex].FirstIndex <= index)
        {
            if (_lastSegmentIndex + 1 == _segments.Count || _segments[_lastSegmentIndex + 1].FirstIndex > index)
                return _lastSegmentIndex;
            if (_lastSegmentIndex + 2 == _segments.Count || _segments[_lastSegmentIndex + 2].FirstIndex > index)
                return ++_lastSegmentIndex;
        }
        int low = 0;
        int high = _segments.Count - 1;
        while (low < high)
        {
            int middle = low + (high - low + 1) / 2;
            if (_segments[middle].FirstIndex <= index) low = middle;
            else high = middle - 1;
        }
        _lastSegmentIndex = low;
        return low;
    }

    private void EnsureIndices()
    {
        if (_stampIndices != null) return;
        _stampIndices = BuildIndices(_stamps);
        _clockIndices = BuildIndices(_clocks);
        _routeIndices = BuildIndices(_routes);
        _targetIndices = BuildIndices(_targets);
        _methodIndices = BuildIndices(_methods);
        _continuationIndices = BuildIndices(_continuations);
    }

    private static Dictionary<T, int> BuildIndices<T>(List<T> values)
    {
        Dictionary<T, int> indices = new Dictionary<T, int>(values.Count);
        for (int i = 0; i < values.Count; i++) indices[values[i]] = i;
        return indices;
    }

    private static int Intern<T>(T value, List<T> values, Dictionary<T, int> indices) where T : struct
    {
        if (indices.TryGetValue(value, out int index)) return index;
        index = values.Count;
        values.Add(value);
        indices.Add(value, index);
        return index;
    }

    private static int InternString(string value, List<string> values, Dictionary<string, int> indices)
    {
        if (value == null) return -1;
        if (indices.TryGetValue(value, out int index)) return index;
        index = values.Count;
        values.Add(value);
        indices.Add(value, index);
        return index;
    }

    private void Replace(List<MatchReplayInstruction> values)
    {
        Clear();
        for (int i = 0; i < values.Count; i++) Add(values[i]);
    }

    private void ValidateIndex(int index)
    {
        if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
    }

    private static MatchReplayInstruction RequireInstruction(object value)
    {
        if (value is MatchReplayInstruction instruction) return instruction;
        if (value == null) throw new ArgumentNullException(nameof(value));
        throw new ArgumentException("必须提供回放指令。", nameof(value));
    }

    private static GameplayOperation CloneOperation(GameplayOperation operation)
    {
        operation.Protection = CloneProtection(operation.Protection);
        operation.Motion = operation.Motion?.CreateSnapshot();
        operation.Damage = operation.Damage?.CreateSnapshot();
        return operation;
    }
    private static MatchReplaySpawnProtection CloneProtection(MatchReplaySpawnProtection state)
    {
        if (state == null) return null;
        return new MatchReplaySpawnProtection
        {
            Enabled = state.Enabled,
            ZoneId = state.ZoneId,
            HoldWhileInside = state.HoldWhileInside,
            Duration = state.Duration,
            ExitGraceDuration = state.ExitGraceDuration,
            RemainingTime = state.RemainingTime
        };
    }

    private static GameplayMatchLifecycleState CloneLifecycle(GameplayMatchLifecycleState state)
    {
        if (state == null) return null;
        return new GameplayMatchLifecycleState
        {
            State = state.State,
            RoundIndex = state.RoundIndex,
            FriendlyTeam = state.FriendlyTeam,
            FriendlyScore = state.FriendlyScore,
            HostileScore = state.HostileScore,
            CompletedRoundCount = state.CompletedRoundCount,
            TotalRoundCount = state.TotalRoundCount,
            WinningTeam = state.WinningTeam,
            RuleTimeRemaining = state.RuleTimeRemaining,
            HasTimeLimit = state.HasTimeLimit
        };
    }
}
