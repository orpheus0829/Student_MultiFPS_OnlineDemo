using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkInterpolator : MonoBehaviour
{
    private struct Target
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public bool HasValue;
    }

    private const float SmoothRate = 14f;
    private const float SnapDistance = 6f;

    private readonly Dictionary<int, Target> _targets = new Dictionary<int, Target>();
    private NetEntityRegistry _registry;
    private NetworkMgr _manager;
    private GameObject _localPlayer;
    private int _localSlot = -1;

    public int TrackedCount { get { return _targets.Count; } }

    private void OnEnable()
    {
        _registry = GetComponent<NetEntityRegistry>();
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager != null)
        {
            _manager.StateChanged += HandleStateChanged;
        }
    }

    private void OnDisable()
    {
        if (_manager != null)
        {
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
        Clear();
    }

    private void Update()
    {
        if (_manager == null || !_manager.IsClient ||
            _manager.State != NetworkState.InMatch || _registry == null)
        {
            return;
        }
        if (_localSlot < 0)
        {
            MatchManager match = MatchManager.Instance;
            MatchParticipant local = match ? match.LocalParticipant : null;
            if (local != null)
            {
                _localSlot = local.Slot;
            }
        }
        float rate = 1f - Mathf.Exp(-SmoothRate * Time.unscaledDeltaTime);
        List<int> keys = new List<int>(_targets.Keys);
        for (int i = 0; i < keys.Count; i++)
        {
            int slot = keys[i];
            Target target = _targets[slot];
            if (!target.HasValue || !_registry.TryGet(slot, out GameObject actor) || !actor)
            {
                continue;
            }
            Transform transform = actor.transform;
            bool local = slot == _localSlot;
            if ((transform.position - target.Position).sqrMagnitude > SnapDistance * SnapDistance)
            {
                if (local)
                {
                    transform.position = target.Position;
                }
                else
                {
                    transform.SetPositionAndRotation(target.Position, target.Rotation);
                }
                continue;
            }
            transform.position = Vector3.Lerp(transform.position, target.Position, rate);
            if (!local)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, target.Rotation, rate);
            }
        }
    }

    public void SetTarget(byte slot, Vector3 position, ushort yaw)
    {
        Target target = new Target
        {
            Position = position,
            Rotation = Quaternion.Euler(0f, NetProtocol.DequantizeYaw(yaw), 0f),
            HasValue = true
        };
        _targets[slot] = target;
    }

    public void RemoveTarget(byte slot)
    {
        _targets.Remove(slot);
    }

    public void Clear()
    {
        _targets.Clear();
        _localPlayer = null;
        _localSlot = -1;
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.InMatch)
        {
            Clear();
        }
    }
}
