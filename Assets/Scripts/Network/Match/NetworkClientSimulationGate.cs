using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkClientSimulationGate : MonoBehaviour
{
    private NetworkMgr _manager;
    private NetEntityRegistry _registry;
    private GameObject _localPlayer;
    private int _localSlot = -1;
    private bool _gated;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        _registry = GetComponent<NetEntityRegistry>();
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
        Restore();
    }

    private void Update()
    {
        if (_manager == null || !_manager.IsClient ||
            _manager.State != NetworkState.InMatch)
        {
            if (_gated)
            {
                Restore();
            }
            return;
        }
        if (_gated)
        {
            return;
        }
        MatchManager match = MatchManager.Instance;
        if (!match || !match.IsNetworkMirror)
        {
            return;
        }
        MatchParticipant local = match.LocalParticipant;
        if (local == null || !LocalPlayerLocator.TryGet(out _localPlayer) ||
            !_localPlayer)
        {
            return;
        }
        _localSlot = local.Slot;
        ApplyGate();
    }

    private void ApplyGate()
    {
        if (_registry)
        {
            _registry.Register(_localSlot, _localPlayer);
        }
        _gated = true;
        ApplyLocalAuthority();
    }

    private void Restore()
    {
        if (_registry && _localSlot >= 0)
        {
            _registry.Unregister(_localSlot);
        }
        _gated = false;
        ApplyLocalAuthority();
        _localPlayer = null;
        _localSlot = -1;
    }

    private void ApplyLocalAuthority()
    {
        if (_localPlayer &&
            _localPlayer.TryGetComponent(out PlayerControlAuthorityApplier applier))
        {
            applier.ApplyAuthority();
        }
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.InMatch)
        {
            Restore();
        }
    }
}
