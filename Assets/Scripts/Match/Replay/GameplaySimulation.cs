using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public sealed class GameplaySpawnSequence
{
    public string Source;
    public long Sequence;
}

[Serializable]
public sealed class GameplayContinuationSequence
{
    public string Source;
    public long Sequence;
}

public readonly struct GameplaySimulationAwaitable : INotifyCompletion
{
    private readonly Task _task;
    private readonly GameplaySimulationContext _context;
    private readonly string _continuationId;

    internal GameplaySimulationAwaitable(Task task, GameplaySimulationContext context, string continuationId)
    {
        _task = task;
        _context = context;
        _continuationId = continuationId;
    }

    public GameplaySimulationAwaitable GetAwaiter() { return this; }
    public bool IsCompleted { get { return _context == null && _task.IsCompleted; } }

    public void OnCompleted(Action continuation)
    {
        if (_context != null && _context.UsesAsyncContinuations)
        {
            _context.RegisterAsyncContinuation(_continuationId, _task, continuation);
        }
        else
        {
            _task.GetAwaiter().OnCompleted(continuation);
        }
    }

    public void GetResult()
    {
        if (_context != null && _context.UsesAsyncContinuations && _context.AsyncContinuationsCancelled)
        {
            throw new OperationCanceledException();
        }
        _context?.RecordAsyncContinuation(_continuationId);
        _task.GetAwaiter().GetResult();
    }
}

public readonly struct GameplaySimulationAwaitable<T> : INotifyCompletion
{
    private readonly Task<T> _task;
    private readonly GameplaySimulationContext _context;
    private readonly string _continuationId;
    private readonly Action<T> _abandon;

    internal GameplaySimulationAwaitable(Task<T> task, GameplaySimulationContext context,
        string continuationId, Action<T> abandon)
    {
        _task = task;
        _context = context;
        _continuationId = continuationId;
        _abandon = abandon;
    }

    public GameplaySimulationAwaitable<T> GetAwaiter() { return this; }
    public bool IsCompleted { get { return _context == null && _task.IsCompleted; } }

    public void OnCompleted(Action continuation)
    {
        if (_context != null && _context.UsesAsyncContinuations)
        {
            _context.RegisterAsyncContinuation(_continuationId, _task, continuation, _abandon);
        }
        else
        {
            _task.GetAwaiter().OnCompleted(continuation);
        }
    }

    public T GetResult()
    {
        if (_context != null && _context.UsesAsyncContinuations && _context.AsyncContinuationsCancelled)
        {
            throw new OperationCanceledException();
        }
        _context?.RecordAsyncContinuation(_continuationId);
        return _task.GetAwaiter().GetResult();
    }
}

public sealed class GameplaySimulationContext
{
    private sealed class PendingAsyncContinuation
    {
        public Task Preparation;
        public Action Resume;
        public Action Abandon;
    }

    private sealed class StepExecution
    {
        public Component Owner;
        public Action Invoke;
    }

    private readonly Dictionary<GameObject, string> _objectIds = new Dictionary<GameObject, string>();
    private readonly Dictionary<string, GameObject> _objects = new Dictionary<string, GameObject>();
    private MatchReplayWorldPath.Index _mapPaths;
    private readonly Dictionary<int, GameObject> _actors = new Dictionary<int, GameObject>();
    private readonly Dictionary<GameObject, int> _teams = new Dictionary<GameObject, int>();
    private readonly Dictionary<string, MethodInfo> _methods = new Dictionary<string, MethodInfo>();
    private readonly Dictionary<Component, string> _stepTargetIds = new Dictionary<Component, string>();
    private readonly GameplaySimulationStep _recordedStep = new GameplaySimulationStep();
    private readonly Dictionary<string, Dictionary<string, StepExecution>> _stepExecutions =
        new Dictionary<string, Dictionary<string, StepExecution>>();
    private readonly Dictionary<string, long> _spawnSequences = new Dictionary<string, long>();
    private readonly Dictionary<string, long> _continuationSequences = new Dictionary<string, long>();
    private readonly HashSet<string> _recordingContinuations = new HashSet<string>();
    private readonly Dictionary<string, PendingAsyncContinuation> _asyncContinuations =
        new Dictionary<string, PendingAsyncContinuation>();
    private bool _continuationsCancelled;
    private Component _executingOwner;
    private string _executingMethod;
    private uint _randomSeed;
    private uint _randomState;
    private uint _presentationRandomState;
    private bool _clockConfigured;
    private float _deltaTime;
    private float _unscaledDeltaTime;
    private float _timeScale;
    private float _time;
    private float _unscaledTime;
    private int _frameCount;

    public Scene Scene { get; private set; }
    public bool IsReplay { get; private set; }
    public bool UsesSceneMap { get; set; }
    public bool UsesLegacyTiming => IsReplay && !UsesSceneMap;
    public bool IsBootstrapping { get; set; }
    public bool IsRestoringRecordedState { get; set; }
    public bool AuthoritativeActorStates { get; set; }
    public bool UsesAsyncContinuations
    {
        get { return IsReplay && !IsBootstrapping && !IsRestoringRecordedState; }
    }
    public bool AsyncContinuationsCancelled { get { return _continuationsCancelled; } }
    public bool HasPendingAsyncContinuations
    {
        get { return IsReplay ? _asyncContinuations.Count > 0 : _recordingContinuations.Count > 0; }
    }
    public int RoundIndex { get; set; }
    public ModeKind Mode { get; set; }
    public float DroppedWeaponLifetimeSeconds { get; set; } = DroppedEquipmentEntity.DefaultLifetimeSeconds;
    public bool IsPlayable { get; set; } = true;
    public bool PresentationSuppressed { get; set; }
    public string StepResolutionFailure { get; private set; }
    public IReadOnlyCollection<GameObject> Actors { get { return _actors.Values; } }
    public uint RandomSeed { get { return _randomSeed; } }
    public uint RandomState
    {
        get { return _randomState; }
        set { _randomState = value == 0 ? 1u : value; }
    }
    public uint PresentationRandomState
    {
        get { return _presentationRandomState; }
        set { _presentationRandomState = value == 0 ? 1u : value; }
    }
    public float DeltaTime { get { return IsReplay && _clockConfigured ? _deltaTime : UnityEngine.Time.deltaTime; } }
    public float UnscaledDeltaTime { get { return IsReplay && _clockConfigured ? _unscaledDeltaTime : UnityEngine.Time.unscaledDeltaTime; } }
    public float TimeScale { get { return IsReplay && _clockConfigured ? _timeScale : UnityEngine.Time.timeScale; } }
    public float Time { get { return IsReplay && _clockConfigured ? _time : UnityEngine.Time.time; } }
    public float UnscaledTime { get { return IsReplay && _clockConfigured ? _unscaledTime : UnityEngine.Time.unscaledTime; } }
    public int FrameCount { get { return IsReplay && _clockConfigured ? _frameCount : UnityEngine.Time.frameCount; } }
    public event Action<GameplaySimulationStep> StepRecorded;
    public event Action<GameObject, GameplayOperation> OperationRecorded;
    public event Action<DamageResult> DamageResolved;
    public event Action<GameObject> ObjectRegistered;
    public event Action<PlayerInfo, string, float, float> VoicePublished;
    public event Action<string> AsyncContinuationRecorded;

    public GameplaySimulationContext(Scene scene, bool isReplay, uint seed = 1u)
    {
        Scene = scene;
        IsReplay = isReplay;
        Seed(seed);
    }

    internal string CreateAsyncContinuationId(Component owner, string channel)
    {
        if (_continuationsCancelled || IsBootstrapping || IsRestoringRecordedState ||
            !IsReplay && AsyncContinuationRecorded == null)
        {
            return null;
        }
        string source = owner ? GetObjectId(owner.gameObject) + "|" + owner.GetType().FullName : "world";
        string key = source + "|" + channel;
        _continuationSequences.TryGetValue(key, out long sequence);
        _continuationSequences[key] = ++sequence;
        string id = "continuation." + Uri.EscapeDataString(key) + "." + sequence;
        if (!IsReplay) _recordingContinuations.Add(id);
        return id;
    }

    internal void RecordAsyncContinuation(string id)
    {
        if (!IsReplay && !_continuationsCancelled && !string.IsNullOrEmpty(id))
        {
            _recordingContinuations.Remove(id);
            AsyncContinuationRecorded?.Invoke(id);
        }
    }

    internal void RegisterAsyncContinuation(string id, Task preparation, Action resume)
    {
        RegisterAsyncContinuation(id, new PendingAsyncContinuation
        {
            Preparation = preparation,
            Resume = resume
        });
    }

    internal void RegisterAsyncContinuation<T>(string id, Task<T> preparation,
        Action resume, Action<T> abandon)
    {
        RegisterAsyncContinuation(id, new PendingAsyncContinuation
        {
            Preparation = preparation,
            Resume = resume,
            Abandon = abandon == null ? null : () => abandon(preparation.GetAwaiter().GetResult())
        });
    }

    private void RegisterAsyncContinuation(string id, PendingAsyncContinuation pending)
    {
        bool duplicate = !string.IsNullOrEmpty(id) && _asyncContinuations.ContainsKey(id);
        if (string.IsNullOrEmpty(id) || _continuationsCancelled || duplicate)
        {
            if (duplicate)
            {
                Debug.LogWarning("回放异步续体标识重复：" + id);
            }
            _ = CancelAsyncContinuationAsync(pending);
            return;
        }
        _asyncContinuations.Add(id, pending);
    }

    public async Task<bool> ReleaseAsyncContinuationAsync(string id, Action beforeResume = null)
    {
        if (_continuationsCancelled || string.IsNullOrEmpty(id) ||
            !_asyncContinuations.TryGetValue(id, out PendingAsyncContinuation pending))
        {
            return false;
        }
        try
        {
            await pending.Preparation;
        }
        catch (Exception)
        {
        }
        if (_continuationsCancelled || !_asyncContinuations.Remove(id))
        {
            return false;
        }
        beforeResume?.Invoke();
        pending.Resume();
        return true;
    }

    internal void CancelAsyncContinuations()
    {
        if (_continuationsCancelled)
        {
            return;
        }
        _continuationsCancelled = true;
        _recordingContinuations.Clear();
        PendingAsyncContinuation[] pending = new PendingAsyncContinuation[_asyncContinuations.Count];
        _asyncContinuations.Values.CopyTo(pending, 0);
        _asyncContinuations.Clear();
        for (int i = 0; i < pending.Length; i++)
        {
            _ = CancelAsyncContinuationAsync(pending[i]);
        }
    }

    private async Task CancelAsyncContinuationAsync(PendingAsyncContinuation pending)
    {
        try
        {
            await pending.Preparation;
        }
        catch (Exception)
        {
        }
        if (pending.Preparation.Status == TaskStatus.RanToCompletion)
        {
            try
            {
                pending.Abandon?.Invoke();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }
        try
        {
            GameplaySimulation.ResumeCancelledContinuation(this, pending.Resume);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
    }

    public void Seed(uint seed)
    {
        _randomSeed = seed == 0 ? 1u : seed;
        _randomState = _randomSeed;
        _presentationRandomState = (_randomSeed ^ 0x9e3779b9u) | 1u;
    }

    public void RegisterActor(int slot, GameObject actor, int team)
    {
        if (!actor)
        {
            return;
        }
        string id = "actor." + slot;
        RegisterObject(id, actor);
        _actors[slot] = actor;
        _teams[actor] = team;
    }

    public bool TryGetActor(int slot, out GameObject actor)
    {
        return _actors.TryGetValue(slot, out actor) && actor;
    }

    public GameObject TryGetActor(int slot)
    {
        TryGetActor(slot, out GameObject actor);
        return actor;
    }

    public int GetActorSlot(GameObject actor)
    {
        if (!actor)
        {
            return -1;
        }

        foreach (KeyValuePair<int, GameObject> entry in _actors)
        {
            if (entry.Value == actor)
            {
                return entry.Key;
            }
        }

        return -1;
    }

    public int GetTeam(GameObject actor)
    {
        if (!actor)
        {
            return -1;
        }
        Transform current = actor.transform;
        while (current)
        {
            if (_teams.TryGetValue(current.gameObject, out int team))
            {
                return team;
            }
            current = current.parent;
        }
        return -1;
    }

    public int GetTeam(Component actor)
    {
        return actor ? GetTeam(actor.gameObject) : -1;
    }

    public string RegisterSpawn(GameObject instance, Component owner, string channel)
    {
        if (!instance)
        {
            return string.Empty;
        }
        if (_objectIds.TryGetValue(instance, out string existing))
        {
            _objects.Remove(existing);
        }
        string sourceId = owner ? GetObjectId(owner.gameObject) : "world";
        channel = string.IsNullOrWhiteSpace(channel) ? "gameplay" : channel;
        string source = sourceId + "|" + channel;
        _spawnSequences.TryGetValue(source, out long sequence);
        _spawnSequences[source] = ++sequence;
        string id = "spawn." + Uri.EscapeDataString(sourceId) + "." +
            Uri.EscapeDataString(channel) + "." + sequence;
        RegisterObject(id, instance);
        ObjectRegistered?.Invoke(instance);
        return id;
    }

    public void RegisterPresentation(GameObject instance)
    {
        if (instance)
        {
            ObjectRegistered?.Invoke(instance);
        }
    }

    public List<GameplayContinuationSequence> CaptureContinuationSequences()
    {
        List<GameplayContinuationSequence> result =
            new List<GameplayContinuationSequence>(_continuationSequences.Count);
        foreach (KeyValuePair<string, long> pair in _continuationSequences)
        {
            result.Add(new GameplayContinuationSequence { Source = pair.Key, Sequence = pair.Value });
        }
        return result;
    }

    public void RestoreContinuationSequences(IReadOnlyList<GameplayContinuationSequence> state)
    {
        _continuationSequences.Clear();
        if (state == null) return;
        for (int i = 0; i < state.Count; i++)
        {
            GameplayContinuationSequence sequence = state[i];
            if (sequence != null && !string.IsNullOrWhiteSpace(sequence.Source))
                _continuationSequences[sequence.Source] = Math.Max(0L, sequence.Sequence);
        }
    }

    public List<GameplaySpawnSequence> CaptureSpawnSequences()
    {
        List<GameplaySpawnSequence> result = new List<GameplaySpawnSequence>(_spawnSequences.Count);
        foreach (KeyValuePair<string, long> pair in _spawnSequences)
        {
            result.Add(new GameplaySpawnSequence { Source = pair.Key, Sequence = pair.Value });
        }
        return result;
    }

    public void RestoreSpawnSequences(IReadOnlyList<GameplaySpawnSequence> state)
    {
        _spawnSequences.Clear();
        if (state == null)
        {
            return;
        }
        for (int i = 0; i < state.Count; i++)
        {
            GameplaySpawnSequence sequence = state[i];
            if (sequence != null && !string.IsNullOrWhiteSpace(sequence.Source))
            {
                _spawnSequences[sequence.Source] = Math.Max(0L, sequence.Sequence);
            }
        }
    }

    public string GetObjectId(GameObject instance)
    {
        if (!instance)
        {
            return string.Empty;
        }
        if (_objectIds.TryGetValue(instance, out string existing))
        {
            return existing;
        }
        List<int> indices = new List<int>();
        Transform current = instance.transform;
        string ancestorId = "world";
        while (current)
        {
            if (_objectIds.TryGetValue(current.gameObject, out string rootId))
            {
                ancestorId = rootId;
                break;
            }
            indices.Add(current.GetSiblingIndex());
            current = current.parent;
        }
        if (UsesSceneMap && !IsReplay && instance.scene == Scene &&
            (!current || ancestorId.StartsWith(MatchReplayWorldPath.Prefix, StringComparison.Ordinal)))
        {
            _mapPaths ??= new MatchReplayWorldPath.Index(Scene.GetRootGameObjects(), null, true);
            string mapId = _mapPaths.GetObjectId(instance.transform);
            if (!string.IsNullOrEmpty(mapId))
            {
                RegisterObject(mapId, instance);
                return mapId;
            }
        }
        string id = ancestorId + BuildChildPath(indices);
        RegisterObject(id, instance);
        return id;
    }

    public GameObject ResolveObject(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }
        int componentIndex = id.IndexOf('|');
        if (componentIndex >= 0)
        {
            id = id.Substring(0, componentIndex);
        }
        if (_objects.TryGetValue(id, out GameObject instance) && instance)
        {
            return instance;
        }
        string[] parts = id.Split('/');
        Transform current = null;
        int start = 0;
        for (int count = parts.Length - 1; count > 0; count--)
        {
            string ancestorId = string.Join("/", parts, 0, count);
            if (_objects.TryGetValue(ancestorId, out GameObject ancestor) && ancestor)
            {
                current = ancestor.transform;
                start = count;
                break;
            }
        }
        if (!current && parts[0] == "world")
        {
            if (IsReplay || UsesSceneMap || parts.Length < 2 || !int.TryParse(parts[1], out int rootIndex))
            {
                return null;
            }
            GameObject[] roots = Scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (i == rootIndex)
                {
                    current = roots[i].transform;
                    break;
                }
            }
            start = 2;
        }
        for (int i = start; current && i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out int childIndex) || childIndex < 0 || childIndex >= current.childCount)
            {
                return null;
            }
            current = current.GetChild(childIndex);
        }
        if (!current)
        {
            return null;
        }
        RegisterObject(id, current.gameObject);
        return current.gameObject;
    }

    public GameObject ResolveRegisteredObject(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }
        int componentIndex = id.IndexOf('|');
        if (componentIndex >= 0)
        {
            id = id.Substring(0, componentIndex);
        }
        return _objects.TryGetValue(id, out GameObject instance) && instance ? instance : null;
    }

    public void RecordStep(Component owner, string methodName)
    {
        if (IsReplay || !owner || AuthoritativeActorStates && owner is WeaponProjectileCtrl)
        {
            return;
        }
        if (!_stepTargetIds.TryGetValue(owner, out string targetId))
        {
            targetId = GetObjectId(owner.gameObject) + "|" + owner.GetType().FullName;
            _stepTargetIds.Add(owner, targetId);
        }
        _recordedStep.TargetId = targetId;
        _recordedStep.MethodName = methodName;
        _recordedStep.DeltaTime = UnityEngine.Time.deltaTime;
        _recordedStep.UnscaledDeltaTime = UnityEngine.Time.unscaledDeltaTime;
        _recordedStep.TimeScale = UnityEngine.Time.timeScale;
        _recordedStep.Time = UnityEngine.Time.time;
        _recordedStep.UnscaledTime = UnityEngine.Time.unscaledTime;
        _recordedStep.FrameCount = UnityEngine.Time.frameCount;
        StepRecorded?.Invoke(_recordedStep);
    }

    public void SetClock(GameplaySimulationStep step)
    {
        SetClock(step.DeltaTime, step.UnscaledDeltaTime, step.TimeScale, step.Time, step.UnscaledTime);
        _frameCount = step.FrameCount;
    }

    public void SetClock(float deltaTime, float unscaledDeltaTime, float timeScale, double time, double unscaledTime)
    {
        _deltaTime = Mathf.Max(0f, deltaTime);
        _unscaledDeltaTime = Mathf.Max(0f, unscaledDeltaTime);
        _timeScale = Mathf.Max(0f, timeScale);
        _time = (float)time;
        _unscaledTime = (float)unscaledTime;
        _clockConfigured = true;
    }

    public bool ExecuteStep(string targetId, string methodName)
    {
        StepResolutionFailure = null;
        if (string.IsNullOrWhiteSpace(targetId) || string.IsNullOrWhiteSpace(methodName))
        {
            StepResolutionFailure = "步骤身份或方法为空";
            return false;
        }
        if (!_stepExecutions.TryGetValue(targetId, out Dictionary<string, StepExecution> executions))
        {
            executions = new Dictionary<string, StepExecution>();
            _stepExecutions.Add(targetId, executions);
        }
        if (!executions.TryGetValue(methodName, out StepExecution execution) || !execution.Owner)
        {
            execution = ResolveStep(targetId, methodName);
            if (execution == null)
            {
                return false;
            }
            executions[methodName] = execution;
        }
        Component previousOwner = _executingOwner;
        string previousMethod = _executingMethod;
        _executingOwner = execution.Owner;
        _executingMethod = methodName;
        try
        {
            execution.Invoke();
        }
        finally
        {
            _executingOwner = previousOwner;
            _executingMethod = previousMethod;
        }
        return true;
    }

    private StepExecution ResolveStep(string targetId, string methodName)
    {
        GameObject instance = ResolveObject(targetId);
        int componentIndex = targetId == null ? -1 : targetId.IndexOf('|');
        if (!instance || componentIndex < 0)
        {
            string objectId = componentIndex < 0 ? targetId : targetId.Substring(0, componentIndex);
            bool registered = _objects.TryGetValue(objectId, out GameObject registeredObject);
            List<string> identities = new List<string>();
            foreach (string identity in _objects.Keys)
            {
                identities.Add(identity);
                if (identities.Count == 12) break;
            }
            StepResolutionFailure = !instance ? "对象不存在：" + targetId + "，已登记=" + registered +
                "，对象有效=" + (bool)registeredObject + "，登记数=" + _objects.Count +
                "，场景=" + Scene.name + "，场景已加载=" + Scene.isLoaded +
                "，身份=" + string.Join(",", identities) : "缺少组件身份";
            return null;
        }
        string typeName = targetId.Substring(componentIndex + 1);
        Component[] components = instance.GetComponents<Component>();
        Component target = null;
        for (int i = 0; i < components.Length; i++)
        {
            if (components[i] && components[i].GetType().FullName == typeName)
            {
                target = components[i];
                break;
            }
        }
        if (!target)
        {
            StepResolutionFailure = "组件不存在：" + typeName + "，对象=" + instance.name;
            return null;
        }
        string methodKey = typeName + "|" + methodName;
        if (!_methods.TryGetValue(methodKey, out MethodInfo method))
        {
            method = target.GetType().GetMethod(methodName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            _methods[methodKey] = method;
        }
        if (method == null)
        {
            StepResolutionFailure = "方法不存在：" + typeName + "." + methodName;
            return null;
        }
        return new StepExecution
        {
            Owner = target,
            Invoke = (Action)method.CreateDelegate(typeof(Action), target)
        };
    }

    public bool IsExecuting(Component owner, string methodName)
    {
        return _executingOwner == owner && _executingMethod == methodName;
    }

    public void RecordOperation(GameObject actor, GameplayOperation operation)
    {
        if (!IsReplay)
        {
            OperationRecorded?.Invoke(actor, operation);
        }
    }

    public void PublishDamage(DamageResult result)
    {
        DamageResolved?.Invoke(result);
    }

    public void PublishVoice(PlayerInfo speaker, string text, float duration, float hearingDistance)
    {
        if (speaker && GameplaySimulation.GetContext(speaker) == this)
        {
            VoicePublished?.Invoke(speaker, text, duration, hearingDistance);
        }
    }

    public float RangePresentation(float minimum, float maximum)
    {
        uint next = _presentationRandomState;
        next ^= next << 13;
        next ^= next >> 17;
        next ^= next << 5;
        _presentationRandomState = next;
        return minimum + (maximum - minimum) * ((next & 0x00ffffffu) / 16777216f);
    }

    public float Range(float minimum, float maximum)
    {
        return minimum + (maximum - minimum) * NextRandom();
    }

    public int Range(int minimum, int maximum)
    {
        if (maximum <= minimum)
        {
            return minimum;
        }
        return minimum + Mathf.Min(maximum - minimum - 1,
            Mathf.FloorToInt(NextRandom() * (maximum - minimum)));
    }

    public Vector2 InsideUnitCircle()
    {
        float angle = Range(0f, Mathf.PI * 2f);
        float radius = Mathf.Sqrt(NextRandom());
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
    }

    private float NextRandom()
    {
        uint next = _randomState;
        next ^= next << 13;
        next ^= next >> 17;
        next ^= next << 5;
        _randomState = next;
        return (next & 0x00ffffffu) / 16777216f;
    }

    public void RegisterObject(string id, GameObject instance)
    {
        if (_objectIds.TryGetValue(instance, out string previousId) && previousId != id)
        {
            Transform[] children = instance.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                GameObject child = children[i].gameObject;
                if (!_objectIds.TryGetValue(child, out string childId)) continue;
                _objectIds.Remove(child);
                _objects.Remove(childId);
                Component[] components = child.GetComponents<Component>();
                for (int componentIndex = 0; componentIndex < components.Length; componentIndex++)
                {
                    Component component = components[componentIndex];
                    if (!component) continue;
                    _stepTargetIds.Remove(component);
                    _stepExecutions.Remove(childId + "|" + component.GetType().FullName);
                }
            }
        }
        if (_objects.TryGetValue(id, out GameObject previousObject) && previousObject && previousObject != instance)
        {
            _objectIds.Remove(previousObject);
            Component[] components = previousObject.GetComponents<Component>();
            for (int i = 0; i < components.Length; i++)
            {
                if (components[i])
                {
                    _stepTargetIds.Remove(components[i]);
                    _stepExecutions.Remove(id + "|" + components[i].GetType().FullName);
                }
            }
        }
        _objectIds[instance] = id;
        _objects[id] = instance;
    }

    private static string BuildChildPath(List<int> indices)
    {
        string path = string.Empty;
        for (int i = indices.Count - 1; i >= 0; i--)
        {
            path += "/" + indices[i];
        }
        return path;
    }
}

public static class GameplaySimulation
{
    public static Action<Component, CharacterController, Vector3, Vector3, Vector3, CollisionFlags> MotionTrace;

    private sealed class DamageSubscription
    {
        public Component Owner;
        public Action<DamageResult> Handler;
    }

    private static readonly Dictionary<int, GameplaySimulationContext> Contexts =
        new Dictionary<int, GameplaySimulationContext>();
    private static readonly List<DamageSubscription> DamageSubscriptions = new List<DamageSubscription>();
    private static readonly Dictionary<Component, Scene> OwnerScenes = new Dictionary<Component, Scene>();
    private static GameplaySimulationContext _cancelledContinuationContext;

    public static void Register(GameplaySimulationContext context)
    {
        if (context != null && context.Scene.IsValid())
        {
            Contexts[context.Scene.handle] = context;
        }
    }

    public static void Unregister(GameplaySimulationContext context)
    {
        if (context != null && Contexts.TryGetValue(context.Scene.handle, out GameplaySimulationContext current) && current == context)
        {
            Contexts.Remove(context.Scene.handle);
            context.CancelAsyncContinuations();
        }
    }

    public static GameplaySimulationContext GetContext(Component owner)
    {
        return owner ? GetContext(GetScene(owner)) : null;
    }

    public static void BindScene(Component owner, Scene scene)
    {
        if (owner && scene.IsValid())
        {
            OwnerScenes[owner] = scene;
        }
    }

    public static void UnbindScene(Component owner)
    {
        if (owner)
        {
            OwnerScenes.Remove(owner);
        }
    }

    public static Scene GetScene(Component owner)
    {
        if (owner && OwnerScenes.TryGetValue(owner, out Scene scene) && scene.IsValid())
        {
            return scene;
        }
        return owner ? owner.gameObject.scene : default;
    }

    public static GameplaySimulationContext GetContext(GameObject owner)
    {
        return owner ? GetContext(owner.scene) : null;
    }

    public static GameplaySimulationContext GetContext(Scene scene)
    {
        if (_cancelledContinuationContext != null && _cancelledContinuationContext.Scene == scene)
        {
            return _cancelledContinuationContext;
        }
        Contexts.TryGetValue(scene.handle, out GameplaySimulationContext context);
        return context;
    }

    internal static void ResumeCancelledContinuation(GameplaySimulationContext context, Action resume)
    {
        GameplaySimulationContext previous = _cancelledContinuationContext;
        _cancelledContinuationContext = context;
        try
        {
            resume();
        }
        finally
        {
            _cancelledContinuationContext = previous;
        }
    }

    public static bool IsReplay(Component owner)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context != null && context.IsReplay;
    }

    public static bool IsReplay(GameObject owner)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context != null && context.IsReplay;
    }

    public static bool SameWorld(Component first, Component second)
    {
        return first && second && GetScene(first) == GetScene(second);
    }

    public static bool IsExcludedWorldObject(GameObject instance)
    {
        if (!instance.TryGetComponent<Behaviour>(out _))
        {
            return false;
        }
        return instance.TryGetComponent<ThrowableEffectLifetime>(out _) ||
            instance.TryGetComponent<ThrowableEffectBase>(out _) ||
            instance.TryGetComponent<IncendiaryFlameSpreadVisual>(out _) ||
            instance.TryGetComponent<WeaponProjectileCtrl>(out _) ||
            instance.TryGetComponent<BulletImpactVisual>(out _) || instance.TryGetComponent<BloodMistVisual>(out _) ||
            instance.TryGetComponent<DroppedEquipmentEntity>(out _) || instance.TryGetComponent<BombEntity>(out _) ||
            instance.TryGetComponent<PlayerMoveCtrl>(out _) || instance.TryGetComponent<PlayerControlAuthorityCtrl>(out _) ||
            instance.TryGetComponent<MatchManager>(out _) || instance.TryGetComponent<MatchPostGameStage>(out _) ||
            instance.TryGetComponent<PlayerRequiredEnvironmentCtrl>(out _) || instance.TryGetComponent<Canvas>(out _) ||
            instance.TryGetComponent<Camera>(out _) || instance.TryGetComponent<UnityEngine.EventSystems.EventSystem>(out _) ||
            instance.TryGetComponent<TacticalSignalMgr>(out _) || instance.TryGetComponent<GameplayMatchLifecycle>(out _) ||
            instance.TryGetComponent<GameplaySimulationPhysicsDriver>(out _);
    }

    public static bool BeginStep(Component owner, string methodName)
    {
        GameplaySimulationContext context = GetContext(owner);
        if (context == null)
        {
            return true;
        }
        if (context.IsReplay)
        {
            return context.IsExecuting(owner, methodName);
        }
        context.RecordStep(owner, methodName);
        return true;
    }

    public static string GetObjectId(GameObject owner)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context == null ? string.Empty : context.GetObjectId(owner);
    }

    public static int GetActorSlot(Component owner)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context != null && owner
            ? context.GetActorSlot(owner.gameObject)
            : -1;
    }

    public static GameObject ResolveObject(Component owner, string id)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context == null ? null : context.ResolveObject(id);
    }

    public static void RegisterSpawn(Component owner, GameObject instance, string channel)
    {
        GameplaySimulationContext context = GetContext(owner);
        if (context == null || !instance)
        {
            return;
        }
        if (instance.transform.parent == null && instance.scene != context.Scene)
        {
            SceneManager.MoveGameObjectToScene(instance, context.Scene);
        }
        context.RegisterSpawn(instance, owner, channel);
    }

    public static void RegisterPresentation(Component owner, GameObject instance)
    {
        GameplaySimulationContext context = GetContext(owner);
        if (context == null || !instance)
        {
            return;
        }
        if (instance.transform.parent == null && instance.scene != context.Scene)
        {
            SceneManager.MoveGameObjectToScene(instance, context.Scene);
        }
        context.RegisterPresentation(instance);
    }

    public static void RecordOperation(Component owner, GameplayOperation operation)
    {
        GameplaySimulationContext context = GetContext(owner);
        if (context != null)
        {
            context.RecordOperation(owner.gameObject, operation);
        }
    }

    public static GameplaySimulationAwaitable AwaitAsync(Component owner, Task task, string channel)
    {
        if (task == null) throw new ArgumentNullException(nameof(task));
        GameplaySimulationContext context = GetContext(owner);
        string id = context?.CreateAsyncContinuationId(owner, channel);
        bool bypass = string.IsNullOrEmpty(id) &&
            (context == null || !context.UsesAsyncContinuations || !context.AsyncContinuationsCancelled);
        return new GameplaySimulationAwaitable(task, bypass ? null : context, id);
    }

    public static Transform GetPreparationRoot(Component owner)
    {
        if (!owner)
        {
            return null;
        }
        string rootName = "资源准备_" + owner.GetType().Name;
        Transform root = owner.transform.Find(rootName);
        if (!root)
        {
            GameObject instance = new GameObject(rootName);
            instance.SetActive(false);
            root = instance.transform;
            root.SetParent(owner.transform, false);
        }
        return root;
    }

    public static GameplaySimulationAwaitable<T> AwaitAsync<T>(Component owner, Task<T> task,
        string channel, Action<T> abandon = null)
    {
        if (task == null) throw new ArgumentNullException(nameof(task));
        GameplaySimulationContext context = GetContext(owner);
        string id = context?.CreateAsyncContinuationId(owner, channel);
        bool bypass = string.IsNullOrEmpty(id) &&
            (context == null || !context.UsesAsyncContinuations || !context.AsyncContinuationsCancelled);
        return new GameplaySimulationAwaitable<T>(task, bypass ? null : context, id, abandon);
    }

    public static float DeltaTime(Component owner)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context == null ? UnityEngine.Time.deltaTime : context.DeltaTime;
    }

    public static float UnscaledDeltaTime(Component owner)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context == null ? UnityEngine.Time.unscaledDeltaTime : context.UnscaledDeltaTime;
    }

    public static float Time(Component owner)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context == null ? UnityEngine.Time.time : context.Time;
    }

    public static float UnscaledTime(Component owner)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context == null ? UnityEngine.Time.unscaledTime : context.UnscaledTime;
    }

    public static float TimeScale(Component owner)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context == null ? UnityEngine.Time.timeScale : context.TimeScale;
    }

    public static int FrameCount(Component owner)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context == null ? UnityEngine.Time.frameCount : context.FrameCount;
    }

    public static float Range(Component owner, float minimum, float maximum)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context == null ? UnityEngine.Random.Range(minimum, maximum) : context.Range(minimum, maximum);
    }

    public static int Range(Component owner, int minimum, int maximum)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context == null ? UnityEngine.Random.Range(minimum, maximum) : context.Range(minimum, maximum);
    }

    public static float RangePresentation(Component owner, float minimum, float maximum)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context == null ? UnityEngine.Random.Range(minimum, maximum) : context.RangePresentation(minimum, maximum);
    }

    public static Vector2 InsideUnitCircle(Component owner)
    {
        GameplaySimulationContext context = GetContext(owner);
        return context == null ? UnityEngine.Random.insideUnitCircle : context.InsideUnitCircle();
    }

    public static void SubscribeDamage(Component owner, Action<DamageResult> handler)
    {
        if (!owner || handler == null)
        {
            return;
        }
        UnsubscribeDamage(owner, handler);
        DamageSubscriptions.Add(new DamageSubscription { Owner = owner, Handler = handler });
    }

    public static void UnsubscribeDamage(Component owner, Action<DamageResult> handler)
    {
        for (int i = DamageSubscriptions.Count - 1; i >= 0; i--)
        {
            DamageSubscription subscription = DamageSubscriptions[i];
            if (!subscription.Owner || subscription.Owner == owner && subscription.Handler == handler)
            {
                DamageSubscriptions.RemoveAt(i);
            }
        }
    }

    public static void PublishDamage(DamageResult result)
    {
        if (result == null || !result.Target)
        {
            return;
        }
        GameplaySimulationContext context = GetContext(result.Target);
        context?.PublishDamage(result);
        DamageSubscription[] subscriptions = DamageSubscriptions.ToArray();
        for (int i = 0; i < subscriptions.Length; i++)
        {
            DamageSubscription subscription = subscriptions[i];
            if (SameWorld(subscription.Owner, result.Target))
            {
                subscription.Handler(result);
            }
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        Contexts.Clear();
        DamageSubscriptions.Clear();
        OwnerScenes.Clear();
        _cancelledContinuationContext = null;
    }
}

public static class GameplaySimulationPhysics
{
    private static int _batchDepth;

    public static void BeginBatch()
    {
        if (_batchDepth++ == 0)
        {
            Physics.SyncTransforms();
        }
    }

    public static void EndBatch()
    {
        if (_batchDepth > 0)
        {
            _batchDepth--;
        }
    }

    public static CollisionFlags MoveCharacter(CharacterController controller, Vector3 displacement)
    {
        Physics.SyncTransforms();
        return controller.Move(displacement);
    }

    public static PhysicsScene GetScene(Component owner)
    {
        if (_batchDepth <= 0)
        {
            Physics.SyncTransforms();
        }
        Scene scene = GameplaySimulation.GetScene(owner);
        return scene.IsValid() ? scene.GetPhysicsScene() : Physics.defaultPhysicsScene;
    }

    public static int RaycastNonAlloc(Component owner, Ray ray, RaycastHit[] results,
        float distance = Mathf.Infinity, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction query = QueryTriggerInteraction.UseGlobal)
    {
        return RaycastNonAlloc(owner, ray.origin, ray.direction, results, distance, layerMask, query);
    }

    public static int RaycastNonAlloc(Component owner, Vector3 origin, Vector3 direction, RaycastHit[] results,
        float distance = Mathf.Infinity, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction query = QueryTriggerInteraction.UseGlobal)
    {
        return GetScene(owner).Raycast(origin, direction, results, distance, layerMask, query);
    }

    public static bool Raycast(Component owner, Vector3 origin, Vector3 direction, out RaycastHit hit,
        float distance = Mathf.Infinity, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction query = QueryTriggerInteraction.UseGlobal)
    {
        return GetScene(owner).Raycast(origin, direction, out hit, distance, layerMask, query);
    }

    public static bool Raycast(Component owner, Ray ray, out RaycastHit hit,
        float distance = Mathf.Infinity, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction query = QueryTriggerInteraction.UseGlobal)
    {
        return Raycast(owner, ray.origin, ray.direction, out hit, distance, layerMask, query);
    }

    public static bool Raycast(Component owner, Vector3 origin, Vector3 direction,
        float distance = Mathf.Infinity, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction query = QueryTriggerInteraction.UseGlobal)
    {
        return GetScene(owner).Raycast(origin, direction, distance, layerMask, query);
    }

    public static int SphereCastNonAlloc(Component owner, Vector3 origin, float radius, Vector3 direction,
        RaycastHit[] results, float distance = Mathf.Infinity, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction query = QueryTriggerInteraction.UseGlobal)
    {
        return GetScene(owner).SphereCast(origin, radius, direction, results, distance, layerMask, query);
    }

    public static int SphereCastNonAlloc(Component owner, Ray ray, float radius, RaycastHit[] results,
        float distance = Mathf.Infinity, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction query = QueryTriggerInteraction.UseGlobal)
    {
        return SphereCastNonAlloc(owner, ray.origin, radius, ray.direction, results, distance, layerMask, query);
    }

    public static bool SphereCast(Component owner, Vector3 origin, float radius, Vector3 direction,
        out RaycastHit hit, float distance = Mathf.Infinity, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction query = QueryTriggerInteraction.UseGlobal)
    {
        return GetScene(owner).SphereCast(origin, radius, direction, out hit, distance, layerMask, query);
    }

    public static int CapsuleCastNonAlloc(Component owner, Vector3 point1, Vector3 point2, float radius,
        Vector3 direction, RaycastHit[] results, float distance = Mathf.Infinity,
        int layerMask = Physics.DefaultRaycastLayers, QueryTriggerInteraction query = QueryTriggerInteraction.UseGlobal)
    {
        return GetScene(owner).CapsuleCast(point1, point2, radius, direction, results, distance, layerMask, query);
    }

    public static int OverlapSphereNonAlloc(Component owner, Vector3 position, float radius, Collider[] results,
        int layerMask = Physics.AllLayers, QueryTriggerInteraction query = QueryTriggerInteraction.UseGlobal)
    {
        return GetScene(owner).OverlapSphere(position, radius, results, layerMask, query);
    }

    public static int OverlapCapsuleNonAlloc(Component owner, Vector3 point0, Vector3 point1, float radius,
        Collider[] results, int layerMask = Physics.AllLayers,
        QueryTriggerInteraction query = QueryTriggerInteraction.UseGlobal)
    {
        return GetScene(owner).OverlapCapsule(point0, point1, radius, results, layerMask, query);
    }

    public static RaycastHit[] RaycastAll(Component owner, Ray ray, float distance = Mathf.Infinity,
        int layerMask = Physics.DefaultRaycastLayers, QueryTriggerInteraction query = QueryTriggerInteraction.UseGlobal)
    {
        return RaycastAll(owner, ray.origin, ray.direction, distance, layerMask, query);
    }

    public static RaycastHit[] RaycastAll(Component owner, Vector3 origin, Vector3 direction,
        float distance = Mathf.Infinity, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction query = QueryTriggerInteraction.UseGlobal)
    {
        PhysicsScene scene = GetScene(owner);
        int capacity = 32;
        while (true)
        {
            RaycastHit[] results = new RaycastHit[capacity];
            int count = scene.Raycast(origin, direction, results, distance, layerMask, query);
            if (count < capacity || capacity >= 8192)
            {
                Array.Resize(ref results, count);
                return results;
            }
            capacity *= 2;
        }
    }

    public static RaycastHit[] SphereCastAll(Component owner, Ray ray, float radius,
        float distance = Mathf.Infinity, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction query = QueryTriggerInteraction.UseGlobal)
    {
        PhysicsScene scene = GetScene(owner);
        int capacity = 32;
        while (true)
        {
            RaycastHit[] results = new RaycastHit[capacity];
            int count = scene.SphereCast(ray.origin, radius, ray.direction, results, distance, layerMask, query);
            if (count < capacity || capacity >= 8192)
            {
                Array.Resize(ref results, count);
                return results;
            }
            capacity *= 2;
        }
    }
}
