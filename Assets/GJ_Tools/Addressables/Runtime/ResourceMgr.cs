using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;
using Unity.Profiling;

public sealed class ResourceMgr : BaseMgr<ResourceMgr>
{
    private static readonly ProfilerMarker LoadRequestMarker =
        new ProfilerMarker("GunDemo.ResourceMgr.LoadRequest");
#if UNITY_EDITOR
    public static event System.Action<string, double, bool> AssetLoadCompleted;
#endif
    public int LoadedResourceCount { get { return _resources.Count; } }
    public int TrackedInstanceCount { get { return _instances.Count; } }
    private const float DestroyedInstanceCleanupInterval = 0.5f;

    private readonly Dictionary<ResourceKey, ResourceRecord> _resources = new Dictionary<ResourceKey, ResourceRecord>();
    private readonly Dictionary<string, LabelRecord> _labels = new Dictionary<string, LabelRecord>();
    private readonly Dictionary<GameObject, string> _instances = new Dictionary<GameObject, string>();
    private readonly Dictionary<int, AsyncOperationHandle<SceneInstance>> _scenes = new Dictionary<int, AsyncOperationHandle<SceneInstance>>();
    private readonly List<GameObject> _destroyedInstances = new List<GameObject>();

    private Task _initializationTask;
    private bool _destroyed;
    private float _nextInstanceCleanupTime;

    protected override bool Ddol
    {
        get
        {
            return true;
        }
    }

    private void OnEnable()
    {
        SceneManager.sceneUnloaded += HandleSceneUnloaded;
    }

    private void LateUpdate()
    {
        if (Time.realtimeSinceStartup < _nextInstanceCleanupTime)
        {
            return;
        }
        _nextInstanceCleanupTime = Time.realtimeSinceStartup + DestroyedInstanceCleanupInterval;
        ReleaseDestroyedInstances();
    }

    private void OnDisable()
    {
        SceneManager.sceneUnloaded -= HandleSceneUnloaded;
    }

    public Task InitializeAsync()
    {
        if (_initializationTask == null)
        {
            _initializationTask = InitializeInternalAsync();
        }

        return _initializationTask;
    }

    public async Task<T> LoadAsync<T>(string resourceId) where T : Object
    {
        if (_destroyed || string.IsNullOrWhiteSpace(resourceId))
        {
            return null;
        }

        await InitializeAsync();
        if (_destroyed)
        {
            return null;
        }

        ResourceKey key = new ResourceKey(resourceId, typeof(T));
        if (_resources.TryGetValue(key, out ResourceRecord existing))
        {
            existing.ReferenceCount++;
            return await existing.Task as T;
        }

#if UNITY_EDITOR
        long startedAt = AssetLoadCompleted != null
            ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
#endif
        AsyncOperationHandle<T> handle;
        using (LoadRequestMarker.Auto())
        {
            handle = Addressables.LoadAssetAsync<T>(resourceId);
        }
        ResourceRecord record = new ResourceRecord
        {
            Handle = handle,
            ReferenceCount = 1
        };
#if UNITY_EDITOR
        record.LoadStartedAt = startedAt;
#endif
        _resources.Add(key, record);
        record.Task = CompleteLoadAsync(key, record);
        return await record.Task as T;
    }

    public bool TryGetLoaded<T>(string resourceId, out T resource) where T : Object
    {
        ResourceKey key = new ResourceKey(resourceId, typeof(T));
        if (_resources.TryGetValue(key, out ResourceRecord record) &&
            record.Handle.IsValid() &&
            record.Handle.Status == AsyncOperationStatus.Succeeded)
        {
            resource = record.Handle.Result as T;
            return resource != null;
        }

        resource = null;
        return false;
    }

    public void Release<T>(string resourceId) where T : Object
    {
        Release(new ResourceKey(resourceId, typeof(T)));
    }

    public void Release(string resourceId)
    {
        if (_destroyed || string.IsNullOrWhiteSpace(resourceId))
        {
            return;
        }

        List<ResourceKey> keys = new List<ResourceKey>();
        foreach (ResourceKey key in _resources.Keys)
        {
            if (key.ResourceId == resourceId)
            {
                keys.Add(key);
            }
        }

        for (int i = 0; i < keys.Count; i++)
        {
            Release(keys[i]);
        }
    }

    public async Task<GameObject> InstantiateAsync(
        string resourceId,
        Transform parent = null,
        bool instantiateInWorldSpace = false)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            return null;
        }

        bool hadParent = parent;
        GameObject prefab = await LoadAsync<GameObject>(resourceId);
        if (_destroyed || !prefab || hadParent && !parent)
        {
            Release<GameObject>(resourceId);
            return null;
        }

        GameObject instance;
        try
        {
            instance = Instantiate(prefab, parent, instantiateInWorldSpace);
        }
        catch
        {
            Release<GameObject>(resourceId);
            throw;
        }
        _instances.Add(instance, resourceId);
        return instance;
    }

    public async Task<GameObject> InstantiateAsync(
        string resourceId,
        Vector3 position,
        Quaternion rotation,
        Transform parent = null)
    {
        if (_destroyed || string.IsNullOrWhiteSpace(resourceId))
        {
            return null;
        }

        bool hadParent = parent;
        GameObject prefab = await LoadAsync<GameObject>(resourceId);
        if (_destroyed || !prefab || hadParent && !parent)
        {
            Release<GameObject>(resourceId);
            return null;
        }

        GameObject instance;
        try
        {
            instance = Instantiate(prefab, position, rotation, parent);
        }
        catch
        {
            Release<GameObject>(resourceId);
            throw;
        }
        _instances.Add(instance, resourceId);
        return instance;
    }

    public bool ReleaseInstance(GameObject instance)
    {
        if (ReferenceEquals(instance, null) || !_instances.TryGetValue(instance, out string resourceId))
        {
            return false;
        }

        _instances.Remove(instance);
        if (instance)
        {
            Destroy(instance);
        }
        Release<GameObject>(resourceId);
        return true;
    }

    public async Task<IReadOnlyList<Object>> PreloadLabelAsync(string label)
    {
        if (_destroyed || string.IsNullOrWhiteSpace(label))
        {
            return System.Array.Empty<Object>();
        }

        await InitializeAsync();
        if (_destroyed)
        {
            return System.Array.Empty<Object>();
        }
        if (_labels.TryGetValue(label, out LabelRecord existing))
        {
            existing.ReferenceCount++;
            return await existing.Task;
        }

        AsyncOperationHandle<IList<Object>> handle = Addressables.LoadAssetsAsync<Object>(label, null);
        LabelRecord record = new LabelRecord
        {
            Handle = handle,
            ReferenceCount = 1
        };
        _labels.Add(label, record);
        record.Task = CompleteLabelLoadAsync(label, record);
        return await record.Task;
    }

    public void ReleaseLabel(string label)
    {
        if (string.IsNullOrWhiteSpace(label) || !_labels.TryGetValue(label, out LabelRecord record))
        {
            return;
        }

        record.ReferenceCount--;
        if (record.ReferenceCount > 0)
        {
            return;
        }

        _labels.Remove(label);
        if (record.Task.IsCompleted && CanRelease(record.Handle))
        {
            Addressables.Release(record.Handle);
        }
    }

    public async Task<SceneInstance> LoadSceneAsync(
        string resourceId,
        LoadSceneMode loadMode = LoadSceneMode.Single,
        bool activateOnLoad = true,
        int priority = 100)
    {
        await InitializeAsync();
        AsyncOperationHandle<SceneInstance> handle = Addressables.LoadSceneAsync(
            resourceId,
            loadMode,
            activateOnLoad,
            priority);
        SceneInstance scene = await handle.Task;
        if (handle.Status == AsyncOperationStatus.Succeeded)
        {
            _scenes[scene.Scene.handle] = handle;
        }
        return scene;
    }

    public async Task<bool> UnloadSceneAsync(SceneInstance scene)
    {
        int sceneHandle = scene.Scene.handle;
        if (!_scenes.TryGetValue(sceneHandle, out AsyncOperationHandle<SceneInstance> handle))
        {
            return false;
        }

        _scenes.Remove(sceneHandle);
        AsyncOperationHandle<SceneInstance> unload = Addressables.UnloadSceneAsync(handle, false);
        await unload.Task;
        bool succeeded = unload.IsValid() && unload.Status == AsyncOperationStatus.Succeeded;
        if (CanRelease(unload))
        {
            Addressables.Release(unload);
        }
        return succeeded;
    }

    private async Task InitializeInternalAsync()
    {
        AsyncOperationHandle<UnityEngine.AddressableAssets.ResourceLocators.IResourceLocator> handle =
            Addressables.InitializeAsync(false);
        await handle.Task;
        if (handle.Status != AsyncOperationStatus.Succeeded)
        {
            throw handle.OperationException;
        }

        Addressables.Release(handle);
    }

    private async Task<Object> CompleteLoadAsync(ResourceKey key, ResourceRecord record)
    {
#if UNITY_EDITOR
        bool succeeded = false;
#endif
        try
        {
            await record.Handle.Task;
            if (record.Handle.Status == AsyncOperationStatus.Succeeded)
            {
#if UNITY_EDITOR
                succeeded = true;
#endif
                return record.ReferenceCount > 0 && !_destroyed
                    ? record.Handle.Result as Object : null;
            }

            throw record.Handle.OperationException;
        }
        catch
        {
            RemoveResourceRecord(key, record);
            record.ReferenceCount = 0;
            throw;
        }
        finally
        {
            if (record.ReferenceCount <= 0 && CanRelease(record.Handle))
            {
                Addressables.Release(record.Handle);
            }
#if UNITY_EDITOR
            if (record.LoadStartedAt != 0)
            {
                double milliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() -
                    record.LoadStartedAt) * 1000d / System.Diagnostics.Stopwatch.Frequency;
                AssetLoadCompleted?.Invoke(key.ResourceId, milliseconds, succeeded);
            }
#endif
        }
    }

    private async Task<IReadOnlyList<Object>> CompleteLabelLoadAsync(string label, LabelRecord record)
    {
        try
        {
            await record.Handle.Task;
            if (record.Handle.Status == AsyncOperationStatus.Succeeded)
            {
                return record.ReferenceCount > 0 && !_destroyed
                    ? new List<Object>(record.Handle.Result) : System.Array.Empty<Object>();
            }

            throw record.Handle.OperationException;
        }
        catch
        {
            if (_labels.TryGetValue(label, out LabelRecord current) && ReferenceEquals(current, record))
            {
                _labels.Remove(label);
            }
            record.ReferenceCount = 0;
            throw;
        }
        finally
        {
            if (record.ReferenceCount <= 0 && CanRelease(record.Handle))
            {
                Addressables.Release(record.Handle);
            }
        }
    }

    private void Release(ResourceKey key)
    {
        if (!_resources.TryGetValue(key, out ResourceRecord record))
        {
            return;
        }

        record.ReferenceCount--;
        if (record.ReferenceCount > 0)
        {
            return;
        }

        _resources.Remove(key);
        if (record.Task.IsCompleted && CanRelease(record.Handle))
        {
            Addressables.Release(record.Handle);
        }
    }

    private void OnDestroy()
    {
        _destroyed = true;
        List<GameObject> instances = new List<GameObject>(_instances.Keys);
        List<ResourceRecord> resources = new List<ResourceRecord>(_resources.Values);
        List<LabelRecord> labels = new List<LabelRecord>(_labels.Values);
        _instances.Clear();
        _destroyedInstances.Clear();
        _resources.Clear();
        _labels.Clear();
        _scenes.Clear();

        foreach (GameObject instance in instances)
        {
            if (instance)
            {
                Destroy(instance);
            }
        }

        foreach (ResourceRecord record in resources)
        {
            record.ReferenceCount = 0;
            if (record.Task.IsCompleted && CanRelease(record.Handle))
            {
                Addressables.Release(record.Handle);
            }
        }

        foreach (LabelRecord record in labels)
        {
            record.ReferenceCount = 0;
            if (record.Task.IsCompleted && CanRelease(record.Handle))
            {
                Addressables.Release(record.Handle);
            }
        }
    }

    private void HandleSceneUnloaded(Scene scene)
    {
        ReleaseDestroyedInstances();
    }

    private void ReleaseDestroyedInstances()
    {
        _destroyedInstances.Clear();
        foreach (GameObject instance in _instances.Keys)
        {
            if (!instance)
            {
                _destroyedInstances.Add(instance);
            }
        }
        for (int i = 0; i < _destroyedInstances.Count; i++)
        {
            ReleaseInstance(_destroyedInstances[i]);
        }
        _destroyedInstances.Clear();
    }

    private void RemoveResourceRecord(ResourceKey key, ResourceRecord record)
    {
        if (_resources.TryGetValue(key, out ResourceRecord current) && ReferenceEquals(current, record))
        {
            _resources.Remove(key);
        }
    }

    private static bool CanRelease(AsyncOperationHandle handle)
    {
        return handle.IsValid() && handle.ReferenceCount > 0;
    }

    private readonly struct ResourceKey
    {
        public string ResourceId { get; }
        public System.Type ResourceType { get; }

        public ResourceKey(string resourceId, System.Type resourceType)
        {
            ResourceId = resourceId;
            ResourceType = resourceType;
        }

        public override bool Equals(object obj)
        {
            return obj is ResourceKey other &&
                ResourceId == other.ResourceId &&
                ResourceType == other.ResourceType;
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return ((ResourceId != null ? ResourceId.GetHashCode() : 0) * 397) ^
                    (ResourceType != null ? ResourceType.GetHashCode() : 0);
            }
        }
    }

    private sealed class ResourceRecord
    {
#if UNITY_EDITOR
        public long LoadStartedAt;
#endif
        public AsyncOperationHandle Handle;
        public Task<Object> Task;
        public int ReferenceCount;
    }

    private sealed class LabelRecord
    {
        public AsyncOperationHandle<IList<Object>> Handle;
        public Task<IReadOnlyList<Object>> Task;
        public int ReferenceCount;
    }
}
