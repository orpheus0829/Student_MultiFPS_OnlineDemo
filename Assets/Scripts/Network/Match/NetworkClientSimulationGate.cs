using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkClientSimulationGate : MonoBehaviour
{
    private readonly List<Behaviour> _disabled = new List<Behaviour>();
    private NetworkMgr _manager;
    private NetEntityRegistry _registry;
    private GameObject _localPlayer;
    private CharacterController _disabledController;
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
        Disable<PlayerActionCtrl>();
        Disable<PlayerMoveCtrl>();
        Disable<PlayerAimCtrl>();
        Disable<WeaponCombatCtrl>();
        Disable<WeaponActionCtrl>();
        Disable<PlayerLifeCtrl>();
        CharacterController controller = _localPlayer.GetComponent<CharacterController>();
        if (controller && controller.enabled)
        {
            controller.enabled = false;
            _disabledController = controller;
        }
        if (_registry)
        {
            _registry.Register(_localSlot, _localPlayer);
        }
        _gated = true;
    }

    private void Disable<T>() where T : Behaviour
    {
        T component = _localPlayer.GetComponent<T>();
        if (component && component.enabled)
        {
            component.enabled = false;
            _disabled.Add(component);
        }
    }

    private void Restore()
    {
        for (int i = 0; i < _disabled.Count; i++)
        {
            if (_disabled[i])
            {
                _disabled[i].enabled = true;
            }
        }
        _disabled.Clear();
        if (_disabledController)
        {
            _disabledController.enabled = true;
            _disabledController = null;
        }
        if (_registry && _localSlot >= 0)
        {
            _registry.Unregister(_localSlot);
        }
        _localPlayer = null;
        _localSlot = -1;
        _gated = false;
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.InMatch)
        {
            Restore();
        }
    }
}
