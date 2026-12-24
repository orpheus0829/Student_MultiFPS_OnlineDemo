using System;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class NetworkRoomLifecycle : MonoBehaviour
{
    private const string LobbySceneName = "Lobby";

    private NetworkMgr _manager;
    private bool _wasInRoom;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        _manager.StateChanged += HandleStateChanged;
        _manager.JoinedRoom += HandleJoinedRoom;
        _manager.Disconnected += HandleDisconnected;
    }

    private void OnDisable()
    {
        if (_manager == null)
        {
            return;
        }
        _manager.StateChanged -= HandleStateChanged;
        _manager.JoinedRoom -= HandleJoinedRoom;
        _manager.Disconnected -= HandleDisconnected;
        _manager = null;
    }

    public void ReturnToOwnLobby()
    {
        NetworkMgr mgr = _manager != null ? _manager : NetworkMgr.Existing;
        if (mgr != null)
        {
            mgr.ReturnToOffline();
        }
        LocalChatService.Clear(NetworkChatRelay.LobbyContext);
        if (SceneManager.GetActiveScene().name != LobbySceneName &&
            !SceneTransitionService.IsLoading)
        {
            SceneTransitionService.LoadScene(SceneTransitionService.LobbyResourceId);
        }
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current == NetworkState.Hosting || current == NetworkState.Lobby ||
            current == NetworkState.LoadingMatch || current == NetworkState.InMatch ||
            current == NetworkState.PostGame)
        {
            _wasInRoom = true;
        }
        if (current != NetworkState.Offline || !_wasInRoom)
        {
            return;
        }
        _wasInRoom = false;
        LocalChatService.Clear(NetworkChatRelay.LobbyContext);
        if (SceneManager.GetActiveScene().name != LobbySceneName &&
            !SceneTransitionService.IsLoading)
        {
            SceneTransitionService.LoadScene(SceneTransitionService.LobbyResourceId);
        }
    }

    private void HandleJoinedRoom()
    {
        _wasInRoom = true;
    }

    private void HandleDisconnected(NetDisconnectReason reason)
    {
        _wasInRoom = true;
        NetworkMgr mgr = _manager != null ? _manager : NetworkMgr.Existing;
        string notice = mgr != null ? mgr.LastError : string.Empty;
        if (string.IsNullOrWhiteSpace(notice))
        {
            notice = "已返回离线大厅。";
        }
        WordNote.ShowTransient(notice, 4f);
        ReturnToOwnLobby();
    }
}
