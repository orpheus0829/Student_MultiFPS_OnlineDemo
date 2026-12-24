using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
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
    private string _pendingId = string.Empty;
    private string _pendingName = string.Empty;
    private bool _holding;

    public bool IsHolding { get { return _holding; } }

    private void OnEnable()
    {
        Active = this;
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
    }

    private void OnDisable()
    {
        EndHold();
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
        InputMgr input = InputMgr.instance;
        bool hold = CanHold() && input != null && input.IsPressed(GJInputAction.Scoreboard);
        if (hold && !_holding)
        {
            BeginHold();
        }
        else if (!hold && _holding)
        {
            EndHold();
        }
        if (_holding && _modal == null && Mouse.current != null &&
            Mouse.current.rightButton.wasPressedThisFrame)
        {
            AcquireCursor();
        }
    }

    private bool CanHold()
    {
        if (_manager == null || !_manager.IsHost || _manager.State != NetworkState.Lobby)
        {
            return false;
        }
        return SceneManager.GetActiveScene().name == LobbySceneName &&
            !SceneTransitionService.IsLoading;
    }

    private void BeginHold()
    {
        _holding = true;
        ScoreboardUI.RoomRowClickHandler = HandleRowClick;
        GameplayEventSystemUtility.Ensure();
    }

    private void EndHold()
    {
        _holding = false;
        if (ScoreboardUI.RoomRowClickHandler == HandleRowClick)
        {
            ScoreboardUI.RoomRowClickHandler = null;
        }
        ScoreboardUI scoreboard = FindFirstObjectByType<ScoreboardUI>();
        if (scoreboard)
        {
            scoreboard.ForceHide();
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
        if (_manager == null || !_manager.IsHost || _manager.State != NetworkState.Lobby)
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
        if (!_holding)
        {
            ReleaseCursor();
        }
    }

    private void HandleCancel()
    {
        CloseDialog();
        if (!_holding)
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
