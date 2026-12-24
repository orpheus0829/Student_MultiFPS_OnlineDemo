using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkInputFeeder : MonoBehaviour
{
    private NetworkMgr _manager;
    private PlayerInputCtrl _input;
    private readonly List<NetInputCommand> _commands = new List<NetInputCommand>();
    private uint _sequence;
    private byte _slot;
    private int _possessedSlot = -1;
    private float _nextSend;

    public void SetPossessedSlot(int slot)
    {
        _possessedSlot = slot;
        _slot = 0;
    }

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager != null)
        {
            _manager.StateChanged += HandleStateChanged;
        }
    }

    private void OnDisable()
    {
        DetachInput();
        if (_manager != null)
        {
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
    }

    private void Update()
    {
        if (_manager == null || !_manager.IsClient ||
            _manager.State != NetworkState.InMatch)
        {
            return;
        }
        if (!_input)
        {
            TryAttachInput();
        }
        if (Time.unscaledTime < _nextSend || _commands.Count == 0)
        {
            return;
        }
        _nextSend = Time.unscaledTime + NetConstants.InputSendInterval;
        _slot = _possessedSlot >= 0
            ? (byte)_possessedSlot
            : (_slot == 0 ? FindLocalSlot() : _slot);
        NetInputBatchMessage batch = new NetInputBatchMessage(++_sequence, _slot, _commands);
        _manager.SendUdpToHost(NetMessageId.InputState,
            NetProtocol.EncodeInputBatch(batch));
        _commands.Clear();
    }

    private void TryAttachInput()
    {
        if (!LocalPlayerLocator.TryGet(out GameObject player))
        {
            return;
        }
        if (!player.TryGetComponent(out PlayerInputCtrl input))
        {
            return;
        }
        _input = input;
        _input.CommandIssued += HandleCommand;
    }

    private void DetachInput()
    {
        if (_input)
        {
            _input.CommandIssued -= HandleCommand;
            _input = null;
        }
        _commands.Clear();
        _slot = 0;
        _possessedSlot = -1;
    }

    private void HandleCommand(PlayerInputCommand command)
    {
        if (_commands.Count >= 64 ||
            !NetworkMatchHost.IsAllowedAction((byte)command.Action))
        {
            return;
        }
        _commands.Add(new NetInputCommand((byte)command.Action,
            (byte)command.Phase, command.Value));
    }

    private static byte FindLocalSlot()
    {
        MatchManager match = MatchManager.Instance;
        if (!match)
        {
            return 0;
        }
        IReadOnlyList<MatchParticipant> roster = match.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            MatchParticipant participant = roster[i];
            if (participant != null && participant.IsLocalPlayer)
            {
                return (byte)participant.Slot;
            }
        }
        return 0;
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.InMatch)
        {
            DetachInput();
        }
    }
}
