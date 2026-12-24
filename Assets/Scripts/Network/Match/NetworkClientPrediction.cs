using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkClientPrediction : MonoBehaviour
{
    private const float CorrectionThreshold = 0.35f;
    private const float SnapThreshold = 4f;
    private const float CorrectionRate = 12f;

    private NetworkMgr _manager;
    private NetworkInterpolator _interpolator;
    private GameObject _player;
    private PlayerInputCtrl _input;
    private PlayerMoveCtrl _move;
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
        if (!_hasAuthority || !_player || !_move)
        {
            return;
        }
        Vector3 position = _player.transform.position;
        float distance = Vector3.Distance(position, _authoritativePosition);
        if (distance > SnapThreshold)
        {
            _player.transform.position = _authoritativePosition;
            return;
        }
        if (distance <= CorrectionThreshold)
        {
            return;
        }
        float rate = 1f - Mathf.Exp(-CorrectionRate * Time.unscaledDeltaTime);
        _player.transform.position = Vector3.Lerp(
            position, _authoritativePosition, rate);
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
        if (!LocalPlayerLocator.TryGet(out GameObject player) || !player ||
            !player.TryGetComponent(out PlayerInputCtrl input) ||
            !player.TryGetComponent(out PlayerMoveCtrl move))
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
        _input = input;
        _move = move;
        _localSlot = local.Slot;
        _input.CommandIssued += HandleCommand;
        _attached = true;
        if (_interpolator)
        {
            _interpolator.SkipLocalPlayer = true;
        }
    }

    private void Detach()
    {
        if (_input)
        {
            _input.CommandIssued -= HandleCommand;
        }
        if (_move)
        {
            _move.SetMoveInput(Vector2.zero);
            _move.SetSprintInput(false);
        }
        if (_interpolator)
        {
            _interpolator.SkipLocalPlayer = false;
        }
        _input = null;
        _move = null;
        _player = null;
        _attached = false;
        _hasAuthority = false;
        _localSlot = -1;
    }

    private void HandleCommand(PlayerInputCommand command)
    {
        if (!_attached || !_move)
        {
            return;
        }
        if (command.Action == GJInputAction.Move)
        {
            _move.SetMoveInput(command.Value);
            return;
        }
        if (command.Action == GJInputAction.Sprint)
        {
            _move.SetSprintInput(command.Phase != PlayerInputPhase.Canceled);
        }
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
