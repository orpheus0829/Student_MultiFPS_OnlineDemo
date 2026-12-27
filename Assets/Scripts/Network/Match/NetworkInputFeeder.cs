using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkInputFeeder : MonoBehaviour
{
    private struct SentCommand
    {
        public uint Sequence;
        public NetInputCommand Command;
    }

    private NetworkMgr _manager;
    private PlayerInputCtrl _input;
    private PlayerInteractionCtrl _interaction;
    private PlayerLifeCtrl _life;
    private bool _defuseRequestActive;
    private readonly List<NetInputCommand> _commands = new List<NetInputCommand>();
    private readonly List<SentCommand> _history = new List<SentCommand>();
    private uint _sequence;
    private uint _commandSequence;
    private byte _slot;
    private int _possessedSlot = -1;
    private float _nextSend;
    private float _historyResendUntil;
    private const float HistoryResendWindow = 0.5f;

    public void SetPossessedSlot(int slot)
    {
        _possessedSlot = slot;
        _slot = 0;
        _history.Clear();
        _commands.Clear();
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
        if (_life && _life.IsDead)
        {
            _commands.Clear();
            _history.Clear();
            _historyResendUntil = 0f;
            return;
        }
        if (Time.unscaledTime < _nextSend)
        {
            return;
        }
        if (_commands.Count == 0 &&
            (_history.Count == 0 || Time.unscaledTime >= _historyResendUntil))
        {
            return;
        }
        _nextSend = Time.unscaledTime + NetConstants.InputSendInterval;
        SendPending();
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
        player.TryGetComponent(out _interaction);
        player.TryGetComponent(out _life);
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
        _interaction = null;
        _life = null;
        _defuseRequestActive = false;
        _commands.Clear();
        _history.Clear();
        _historyResendUntil = 0f;
        _slot = 0;
        _possessedSlot = -1;
    }

    private void SendPending()
    {
        _slot = _possessedSlot >= 0
            ? (byte)_possessedSlot
            : (_slot == 0 ? FindLocalSlot() : _slot);
        List<NetInputCommand> payload = new List<NetInputCommand>();
        int redundant = Math.Min(_history.Count,
            NetConstants.InputRedundancyCommands);
        uint baseSequence = 0;
        for (int i = _history.Count - redundant; i < _history.Count; i++)
        {
            if (payload.Count == 0)
            {
                baseSequence = _history[i].Sequence;
            }
            payload.Add(_history[i].Command);
        }
        int added = Math.Min(_commands.Count, 64 - payload.Count);
        for (int i = 0; i < added; i++)
        {
            uint sequence = ++_commandSequence;
            if (payload.Count == 0)
            {
                baseSequence = sequence;
            }
            SentCommand sent = new SentCommand
            {
                Sequence = sequence,
                Command = _commands[i]
            };
            payload.Add(sent.Command);
            _history.Add(sent);
        }
        if (added < _commands.Count)
        {
            _commands.RemoveRange(0, added);
        }
        else
        {
            _commands.Clear();
        }
        if (_history.Count > NetConstants.InputRedundancyCommands)
        {
            _history.RemoveRange(0,
                _history.Count - NetConstants.InputRedundancyCommands);
        }
        if (payload.Count == 0)
        {
            return;
        }
        NetInputBatchMessage batch = new NetInputBatchMessage(
            ++_sequence, _slot, payload, baseSequence);
        _manager.SendUdpToHost(NetMessageId.InputState,
            NetProtocol.EncodeInputBatch(batch));
    }

    private void HandleCommand(PlayerInputCommand command)
    {
        if (_life && _life.IsDead)
        {
            return;
        }
        if (_manager != null && _manager.IsClient &&
            command.Action == GJInputAction.Interact)
        {
            if (command.Phase == PlayerInputPhase.Started && IsBombDefuseTarget())
            {
                _defuseRequestActive = true;
                _manager.SendToHost(NetMessageId.InteractRequest,
                    NetProtocol.EncodeInteractRequest(true));
            }
            else if (command.Phase == PlayerInputPhase.Canceled &&
                _defuseRequestActive)
            {
                _defuseRequestActive = false;
                _manager.SendToHost(NetMessageId.InteractRequest,
                    NetProtocol.EncodeInteractRequest(false));
            }
        }
        if (_commands.Count >= 64 ||
            !NetworkMatchHost.IsAllowedAction((byte)command.Action))
        {
            return;
        }
        Vector2 value = command.Value;
        if (command.Action == GJInputAction.Look &&
            LocalPlayerLocator.TryGet(out GameObject player))
        {
            FirstPersonCameraCtrl camera = player.GetComponentInChildren<FirstPersonCameraCtrl>(true);
            if (camera)
            {
                value = camera.GetAimAngles();
            }
        }
        _commands.Add(new NetInputCommand((byte)command.Action,
            (byte)command.Phase, value));
        _historyResendUntil = Time.unscaledTime + HistoryResendWindow;
    }

    private bool IsBombDefuseTarget()
    {
        if (!_interaction)
        {
            return false;
        }
        WorldInteractable target = _interaction.ResolveOperationTarget(
            GJInputAction.Interact);
        return target && target.TryGetInteraction(out BombDefuseInteraction _);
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
