using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetEntityRegistry : MonoBehaviour
{
    private readonly Dictionary<int, GameObject> _entities =
        new Dictionary<int, GameObject>();

    public int Count { get { return _entities.Count; } }

    public void Register(int slot, GameObject entity)
    {
        if (!entity)
        {
            return;
        }
        _entities[slot] = entity;
    }

    public bool TryGet(int slot, out GameObject entity)
    {
        return _entities.TryGetValue(slot, out entity) && entity;
    }

    public bool Contains(int slot)
    {
        return _entities.ContainsKey(slot);
    }

    public void Unregister(int slot)
    {
        _entities.Remove(slot);
    }

    public void Clear()
    {
        _entities.Clear();
    }
}
