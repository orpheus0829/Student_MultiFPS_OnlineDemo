using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class NetworkKickController : MonoBehaviour
{
    private const string LobbySceneName = "Lobby";

    public static NetworkKickController Active { get; private set; }

    private NetworkMgr _manager;
    private GameplayModalSession _modal;
    private NetworkConfirmDialog _dialog;
    private GameObject _player;
    private LobbyPlayerInputCtrl _lobbyInput;
    private string _pendingId = string.Empty;
    private string _pendingName = string.Empty;
    private int _lastHandledFrame = -1;
    private bool _open;

    public bool IsPanelOpen { get { return _open; } }

    private void OnEnable()
    {
        Active = this;
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
    }

    private void OnDisable()
    {
        if (_lobbyInput)
        {
            _lobbyInput.CommandIssued -= HandleLobbyCommand;
            _lobbyInput = null;
        }
        ClosePanel();
        CloseDialog();
        Active = null;
        _manager = null;
    }

    public static void HandleRoomRowClick(string participantId)
    {
        if (Active != null)
        {
            Active.HandleRowClick(participantId);
        }
    }

    private void Update()
    {
        TryBindLobbyInput();
        if (!CanOpenPanel())
        {
            if (_open || _dialog)
            {
                ClosePanel();
                CloseDialog();
            }
            return;
        }
        if (InputMgr.instance == null ||
            !InputMgr.instance.WasPressedThisFrame(GJInputAction.Scoreboard))
        {
            return;
        }
        HandleScoreboardPressed();
    }

    private void TryBindLobbyInput()
    {
        if (!LocalPlayerLocator.TryGet(out GameObject player))
        {
            if (_lobbyInput)
            {
                _lobbyInput.CommandIssued -= HandleLobbyCommand;
                _lobbyInput = null;
            }
            return;
        }
        LobbyPlayerInputCtrl input = player.GetComponent<LobbyPlayerInputCtrl>();
        if (input == _lobbyInput)
        {
            return;
        }
        if (_lobbyInput)
        {
            _lobbyInput.CommandIssued -= HandleLobbyCommand;
        }
        _lobbyInput = input;
        if (_lobbyInput)
        {
            _lobbyInput.CommandIssued += HandleLobbyCommand;
        }
    }

    private void HandleLobbyCommand(PlayerInputCommand command)
    {
        if (command.Action != GJInputAction.Scoreboard ||
            !CanOpenPanel() || _open)
        {
            return;
        }
        if (command.Phase == PlayerInputPhase.Started)
        {
            HandleScoreboardPressed();
        }
    }

    private void HandleScoreboardPressed()
    {
        if (_lastHandledFrame == Time.frameCount)
        {
            return;
        }
        _lastHandledFrame = Time.frameCount;
        ScoreboardUI scoreboard = FindFirstObjectByType<ScoreboardUI>();
        if (scoreboard)
        {
            scoreboard.ForceHide();
        }
        TogglePanel();
    }

    private bool CanOpenPanel()
    {
        if (_manager == null || !_manager.IsInRoomLobby ||
            SceneManager.GetActiveScene().name != LobbySceneName ||
            SceneTransitionService.IsLoading)
        {
            return false;
        }
        return true;
    }

    private void TogglePanel()
    {
        if (_open)
        {
            ClosePanel();
            return;
        }
        _open = true;
        NetworkRoomHud hud = FindFirstObjectByType<NetworkRoomHud>();
        if (hud)
        {
            hud.SetPanelOpen(true);
        }
        AcquireCursor();
    }

    private void ClosePanel()
    {
        if (!_open)
        {
            return;
        }
        _open = false;
        NetworkRoomHud hud = FindFirstObjectByType<NetworkRoomHud>();
        if (hud)
        {
            hud.SetPanelOpen(false);
        }
        if (_dialog == null)
        {
            ReleaseCursor();
        }
    }

    private void AcquireCursor()
    {
        if (_modal != null)
        {
            return;
        }
        GameplayEventSystemUtility.Ensure();
        if (!LocalPlayerLocator.TryGet(out _player))
        {
            _player = null;
        }
        _modal = new GameplayModalSession(this, _player);
        _modal.Acquire();
    }

    private void ReleaseCursor()
    {
        if (_modal == null)
        {
            return;
        }
        _modal.Release();
        _modal = null;
        _player = null;
    }

    private void HandleRowClick(string participantId)
    {
        if (_dialog != null || !CanKick(participantId, out NetParticipantEntry entry))
        {
            return;
        }
        _pendingId = participantId;
        _pendingName = entry.DisplayName;
        AcquireCursor();
        _dialog = NetworkConfirmDialog.Show("踢出玩家",
            "确认将 " + entry.DisplayName + " 移出房间？",
            "确认", "取消", HandleConfirm, HandleCancel);
    }

    public bool CanKick(string participantId, out NetParticipantEntry entry)
    {
        entry = null;
        if (_manager == null || !_manager.IsHost || !_manager.IsInRoomLobby)
        {
            return false;
        }
        if (string.IsNullOrWhiteSpace(participantId) ||
            string.Equals(participantId, _manager.LocalParticipantId, StringComparison.Ordinal))
        {
            return false;
        }
        IReadOnlyList<NetParticipantEntry> roster = _manager.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            NetParticipantEntry candidate = roster[i];
            if (candidate != null &&
                string.Equals(candidate.ParticipantId, participantId, StringComparison.Ordinal))
            {
                entry = candidate;
                break;
            }
        }
        return entry != null && !entry.IsHost;
    }

    private void HandleConfirm()
    {
        string id = _pendingId;
        string name = _pendingName;
        CloseDialog();
        if (_manager != null && id.Length > 0 && _manager.KickParticipant(id))
        {
            WordNote.ShowTransient("已将 " + name + " 移出房间", 3f);
        }
        if (!_open)
        {
            ReleaseCursor();
        }
    }

    private void HandleCancel()
    {
        CloseDialog();
        if (!_open)
        {
            ReleaseCursor();
        }
    }

    private void CloseDialog()
    {
        _pendingId = string.Empty;
        _pendingName = string.Empty;
        if (_dialog)
        {
            _dialog.Close();
            _dialog = null;
        }
    }
}
