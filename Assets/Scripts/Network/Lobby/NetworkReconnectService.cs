using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class NetworkReconnectService : MonoBehaviour
{
    private const float ReconnectDelay = 2f;
    private const int MaxAttempts = 1;

    private NetworkMgr _manager;
    private string _lastCode = string.Empty;
    private float _reconnectAt = -1f;
    private int _attempts;

    public string LastRoomCode { get { return _lastCode; } }

    public bool HasRecentRoom { get { return !string.IsNullOrEmpty(_lastCode); } }

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager != null)
        {
            _manager.JoinedRoom += HandleJoinedRoom;
            _manager.Disconnected += HandleDisconnected;
            _manager.StateChanged += HandleStateChanged;
        }
    }

    private void OnDisable()
    {
        if (_manager != null)
        {
            _manager.JoinedRoom -= HandleJoinedRoom;
            _manager.Disconnected -= HandleDisconnected;
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
    }

    private void Update()
    {
        if (_reconnectAt < 0f || Time.unscaledTime < _reconnectAt)
        {
            return;
        }
        if (_manager == null || _manager.Role != NetworkRole.Offline ||
            _manager.State != NetworkState.Offline ||
            string.IsNullOrEmpty(_lastCode) || _attempts >= MaxAttempts ||
            SceneTransitionService.IsLoading ||
            SceneManager.GetActiveScene().name != "Lobby")
        {
            _reconnectAt = Time.unscaledTime + ReconnectDelay;
            if (_attempts >= MaxAttempts || string.IsNullOrEmpty(_lastCode))
            {
                _reconnectAt = -1f;
            }
            return;
        }
        _reconnectAt = -1f;
        _attempts++;
        string error;
        if (!_manager.JoinRoomByCode(_lastCode, out error))
        {
            WordNote.ShowTransient("重新加入失败：" + error, 4f);
            return;
        }
        WordNote.ShowTransient("正在重新加入房间…", 3f);
    }

    private void HandleJoinedRoom()
    {
        if (_manager != null && !string.IsNullOrEmpty(_manager.RoomCodeCompact))
        {
            _lastCode = _manager.RoomCodeCompact;
        }
        _attempts = 0;
        _reconnectAt = -1f;
    }

    private void HandleDisconnected(NetDisconnectReason reason)
    {
        _reconnectAt = -1f;
        if (reason == NetDisconnectReason.Kicked ||
            reason == NetDisconnectReason.Left ||
            string.IsNullOrEmpty(_lastCode) || _attempts >= MaxAttempts)
        {
            return;
        }
        _reconnectAt = Time.unscaledTime + ReconnectDelay;
        WordNote.ShowTransient("连接中断，正在尝试重新加入房间 " +
            RoomCodeCodec.FormatCompact(_lastCode) + " …", 3f);
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current == NetworkState.Lobby ||
            current == NetworkState.Connecting)
        {
            _reconnectAt = -1f;
        }
    }
}
