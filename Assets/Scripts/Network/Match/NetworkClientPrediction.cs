using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkClientPrediction : MonoBehaviour
{
    private const float SnapThreshold = 4f;

    private NetworkMgr _manager;
    private NetworkInterpolator _interpolator;
    private GameObject _player;
    private Vector3 _authoritativePosition;
    private bool _hasAuthority;
    private bool _attached;
    private int _localSlot = -1;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        _interpolator = GetComponent<NetworkInterpolator>();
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
        Detach();
    }

    private void Update()
    {
        if (!IsActive())
        {
            if (_attached)
            {
                Detach();
            }
            return;
        }
        if (!_attached)
        {
            TryAttach();
            return;
        }
        if (!_hasAuthority || !_player)
        {
            return;
        }
        Vector3 position = _player.transform.position;
        float distance = Vector3.Distance(position, _authoritativePosition);
        if (distance > SnapThreshold)
        {
            _player.transform.position = _authoritativePosition;
        }
    }

    private bool IsActive()
    {
        if (_manager == null || !_manager.IsClient ||
            _manager.State != NetworkState.InMatch)
        {
            return false;
        }
        MatchManager match = MatchManager.Instance;
        return match && match.IsNetworkMirror && match.LocalParticipant != null;
    }

    private void TryAttach()
    {
        if (!LocalPlayerLocator.TryGet(out GameObject player) || !player)
        {
            return;
        }
        MatchManager match = MatchManager.Instance;
        MatchParticipant local = match ? match.LocalParticipant : null;
        if (local == null)
        {
            return;
        }
        _player = player;
        _localSlot = local.Slot;
        _attached = true;
        if (_interpolator)
        {
            _interpolator.SkipLocalPlayer = true;
        }
    }

    private void Detach()
    {
        if (_interpolator)
        {
            _interpolator.SkipLocalPlayer = false;
        }
        _player = null;
        _attached = false;
        _hasAuthority = false;
        _localSlot = -1;
    }

    public void ApplyAuthoritative(byte slot, Vector3 position)
    {
        if (!_attached || slot != _localSlot)
        {
            return;
        }
        _authoritativePosition = position;
        _hasAuthority = true;
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.InMatch)
        {
            Detach();
        }
    }
}
