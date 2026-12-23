using UnityEngine;

public sealed class GameplayModalSession
{
    private static readonly System.Collections.Generic.List<GameplayModalSession> ActiveSessions =
        new System.Collections.Generic.List<GameplayModalSession>();
    private static CursorLockMode _baselineLockMode;
    private static bool _baselineCursorVisible;
    private static int _lastReleaseFrame = -1;

    private readonly object _owner;
    private readonly GameObject _player;
    private bool _active;

    public static bool IsAnyActive { get { return ActiveSessions.Count > 0; } }
    public static bool IsAnyActiveOrReleasedThisFrame
    {
        get { return IsAnyActive || _lastReleaseFrame == Time.frameCount; }
    }

    public GameplayModalSession(object owner, GameObject player)
    {
        _owner = owner;
        _player = player;
    }

    public void Acquire()
    {
        if (_active)
        {
            return;
        }
        _active = true;
        if (ActiveSessions.Count == 0)
        {
            _baselineLockMode = Cursor.lockState;
            _baselineCursorVisible = Cursor.visible;
        }
        ActiveSessions.Add(this);
        if (_player)
        {
            _player.GetComponent<PlayerInputCtrl>()?.SetGameplayInputBlocked(_owner, true);
            _player.GetComponent<PlayerActionCtrl>()?.SetGameplayInputBlocked(_owner, true);
            _player.GetComponent<PlayerMoveCtrl>()?.SetExternalLock(_owner, true);
            _player.GetComponent<LobbyPlayerInputCtrl>()?.SetGameplayInputBlocked(_owner, true);
            _player.GetComponent<LobbyPlayerMoveCtrl>()?.SetExternalLock(_owner, true);
        }
        CameraControlAuthority.Acquire(_owner);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Release()
    {
        if (!_active)
        {
            return;
        }
        _active = false;
        if (_player)
        {
            _player.GetComponent<PlayerInputCtrl>()?.SetGameplayInputBlocked(_owner, false);
            _player.GetComponent<PlayerActionCtrl>()?.SetGameplayInputBlocked(_owner, false);
            _player.GetComponent<PlayerMoveCtrl>()?.SetExternalLock(_owner, false);
            _player.GetComponent<LobbyPlayerInputCtrl>()?.SetGameplayInputBlocked(_owner, false);
            _player.GetComponent<LobbyPlayerMoveCtrl>()?.SetExternalLock(_owner, false);
        }
        CameraControlAuthority.Release(_owner);
        ActiveSessions.Remove(this);
        _lastReleaseFrame = Time.frameCount;
        if (ActiveSessions.Count == 0)
        {
            Cursor.lockState = _baselineLockMode;
            Cursor.visible = _baselineCursorVisible;
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        ActiveSessions.Clear();
        _lastReleaseFrame = -1;
        _baselineLockMode = CursorLockMode.None;
        _baselineCursorVisible = true;
    }
}
