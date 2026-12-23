using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

public sealed class ResourceScope : IDisposable
{
    private readonly ResourceMgr _resources;
    private readonly List<Acquisition> _acquisitions = new List<Acquisition>();
    private bool _disposed;

    public bool IsDisposed { get { return _disposed; } }

    public ResourceScope(ResourceMgr resources)
    {
        if (!resources)
        {
            throw new ArgumentNullException(nameof(resources));
        }
        _resources = resources;
    }

    public async Task<T> LoadAsync<T>(string resourceId) where T : UnityEngine.Object
    {
        if (_disposed || !_resources || string.IsNullOrWhiteSpace(resourceId))
        {
            return null;
        }
        T asset = await _resources.LoadAsync<T>(resourceId);
        AssetAcquisition<T> acquisition = new AssetAcquisition<T>(_resources, resourceId);
        if (_disposed || !_resources)
        {
            acquisition.Dispose();
            return null;
        }
        _acquisitions.Add(acquisition);
        return asset;
    }

    public async Task<GameObject> InstantiateAsync(string resourceId, Transform parent = null)
    {
        if (_disposed || !_resources || string.IsNullOrWhiteSpace(resourceId))
        {
            return null;
        }
        GameObject instance = await _resources.InstantiateAsync(resourceId, parent);
        if (!instance)
        {
            return null;
        }
        InstanceAcquisition acquisition = new InstanceAcquisition(_resources, instance);
        if (_disposed || !_resources)
        {
            acquisition.Dispose();
            return null;
        }
        _acquisitions.Add(acquisition);
        return instance;
    }

    public void Release<T>(string resourceId) where T : UnityEngine.Object
    {
        for (int i = _acquisitions.Count - 1; i >= 0; i--)
        {
            if (_acquisitions[i] is AssetAcquisition<T> asset && asset.ResourceId == resourceId)
            {
                _acquisitions.RemoveAt(i);
                asset.Dispose();
                return;
            }
        }
    }

    public bool ReleaseInstance(GameObject instance)
    {
        for (int i = _acquisitions.Count - 1; i >= 0; i--)
        {
            if (_acquisitions[i] is InstanceAcquisition item && item.Instance == instance)
            {
                _acquisitions.RemoveAt(i);
                item.Dispose();
                return true;
            }
        }
        return false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        Acquisition[] acquisitions = _acquisitions.ToArray();
        _acquisitions.Clear();
        for (int i = acquisitions.Length - 1; i >= 0; i--)
        {
            acquisitions[i].Dispose();
        }
    }

    private abstract class Acquisition : IDisposable
    {
        public abstract void Dispose();
    }

    private sealed class AssetAcquisition<T> : Acquisition where T : UnityEngine.Object
    {
        private readonly ResourceMgr _resources;
        public string ResourceId { get; private set; }

        public AssetAcquisition(ResourceMgr resources, string resourceId)
        {
            _resources = resources;
            ResourceId = resourceId;
        }

        public override void Dispose()
        {
            if (_resources)
            {
                _resources.Release<T>(ResourceId);
            }
        }
    }

    private sealed class InstanceAcquisition : Acquisition
    {
        private readonly ResourceMgr _resources;
        public GameObject Instance { get; private set; }

        public InstanceAcquisition(ResourceMgr resources, GameObject instance)
        {
            _resources = resources;
            Instance = instance;
        }

        public override void Dispose()
        {
            if (!ReferenceEquals(Instance, null) &&
                (!_resources || !_resources.ReleaseInstance(Instance)) && Instance)
            {
                UnityEngine.Object.Destroy(Instance);
            }
        }
    }
}
