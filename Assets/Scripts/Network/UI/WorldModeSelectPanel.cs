using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class WorldModeSelectPanel : MonoBehaviour
{
    public const string ResourceId = "ui.network.world_entry";

    [Header("世界入口平板")]
    [SerializeField] private TabletPresentation _presentation;
    [SerializeField] private GameObject _modeSelectPage;
    [SerializeField] private GameObject _roomListPage;
    [SerializeField] private GameObject _roomCreatePage;
    [SerializeField] private Button _lanButton;
    [SerializeField] private Button _publicButton;
    [SerializeField] private Button _closeButton;
    [SerializeField] private RoomListPanel _roomListPanel;
    [SerializeField] private RoomCreatePanel _roomCreatePanel;
    [SerializeField] private TMP_Text _modeHintText;

    private GameplayModalSession _modal;
    private GameObject _interactor;
    private RoomBrowserMode _mode;
    private bool _opened;
    private bool _closing;
    private int _openedFrame;

    public event Action Closed;

    public bool IsOpen { get { return _opened; } }

    private void Awake()
    {
        if (_lanButton) _lanButton.onClick.AddListener(HandleLanClicked);
        if (_publicButton) _publicButton.onClick.AddListener(HandlePublicClicked);
        if (_closeButton) _closeButton.onClick.AddListener(Close);
        if (_roomListPanel)
        {
            _roomListPanel.BackRequested += HandleListBack;
            _roomListPanel.CreateRequested += HandleListCreate;
            _roomListPanel.Joined += HandleJoined;
        }
        if (_roomCreatePanel)
        {
            _roomCreatePanel.BackRequested += HandleCreateBack;
        }
        SetPagesActive(false, false, false);
    }

    private void OnDestroy()
    {
        if (_roomListPanel)
        {
            _roomListPanel.BackRequested -= HandleListBack;
            _roomListPanel.CreateRequested -= HandleListCreate;
            _roomListPanel.Joined -= HandleJoined;
        }
        if (_roomCreatePanel)
        {
            _roomCreatePanel.BackRequested -= HandleCreateBack;
        }
        if (_presentation)
        {
            _presentation.Closed -= HandlePresentationClosed;
        }
        ReleaseModal();
    }

    public void Open(GameObject interactor)
    {
        if (_opened || (NetworkMgr.Existing != null && NetworkMgr.Existing.IsWorldEntryLocked))
        {
            return;
        }
        _opened = true;
        _closing = false;
        _openedFrame = Time.frameCount;
        _interactor = interactor;
        GameplayEventSystemUtility.Ensure();
        _modal = new GameplayModalSession(this, interactor);
        _modal.Acquire();
        NetworkMgr.instance.EnterWorldSelect();
        ShowModePage();
        if (_presentation)
        {
            _presentation.Closed += HandlePresentationClosed;
            _presentation.Open(true, false);
        }
    }

    private void Update()
    {
        if (!_opened || _closing || Time.frameCount == _openedFrame)
        {
            return;
        }
        if (_presentation && _presentation.IsTransitioning)
        {
            return;
        }
        if (!InputMgr.instance ||
            !InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings) ||
            InputMgr.instance.BindingService?.IsRebinding == true)
        {
            return;
        }
        if (_roomCreatePage && _roomCreatePage.activeSelf)
        {
            HandleCreateBack();
            return;
        }
        if (_roomListPage && _roomListPage.activeSelf)
        {
            HandleListBack();
            return;
        }
        Close();
    }

    public void Close()
    {
        if (!_opened || _closing)
        {
            return;
        }
        _closing = true;
        NetworkMgr mgr = NetworkMgr.Existing;
        if (mgr != null && mgr.Role == NetworkRole.Offline)
        {
            mgr.LeaveWorldSelect();
        }
        if (_presentation && _presentation.IsOpen)
        {
            _presentation.Close(false);
            return;
        }
        HandlePresentationClosed();
    }

    public void CloseImmediately()
    {
        if (_presentation)
        {
            _presentation.Closed -= HandlePresentationClosed;
            _presentation.Close(true);
        }
        NetworkMgr mgr = NetworkMgr.Existing;
        if (mgr != null && mgr.Role == NetworkRole.Offline)
        {
            mgr.LeaveWorldSelect();
        }
        ReleaseModal();
        _opened = false;
        _closing = false;
        _interactor = null;
    }

    private void HandleLanClicked()
    {
        SelectMode(RoomBrowserMode.Lan);
    }

    private void HandlePublicClicked()
    {
        SelectMode(RoomBrowserMode.Public);
    }

    private void SelectMode(RoomBrowserMode mode)
    {
        if (_closing || !_opened)
        {
            return;
        }
        _mode = mode;
        if (NetworkMgr.Existing != null)
        {
            NetworkMgr.instance.OpenRoomBrowser(mode);
        }
        if (_presentation)
        {
            _presentation.PlayLoadingTransition(SwitchToListPage);
            return;
        }
        SwitchToListPage();
    }

    private void SwitchToListPage()
    {
        SetPagesActive(false, true, false);
        if (_roomListPanel)
        {
            _roomListPanel.Begin(_mode);
        }
    }

    private void SwitchToModePage()
    {
        ShowModePage();
    }

    private void SwitchToCreatePage()
    {
        SetPagesActive(false, false, true);
        if (_roomCreatePanel)
        {
            _roomCreatePanel.Begin(_mode);
        }
    }

    private void ShowModePage()
    {
        SetPagesActive(true, false, false);
        if (_modeHintText)
        {
            _modeHintText.text = "局域网：同一 WiFi 下自动发现房间，适合本机与同网段联机。\n" +
                "公网：输入 12 位房间码加入房间，创建房间需在路由器映射 27777 端口。";
        }
    }

    private void SetPagesActive(bool modeSelect, bool list, bool create)
    {
        if (_modeSelectPage && _modeSelectPage.activeSelf != modeSelect) _modeSelectPage.SetActive(modeSelect);
        if (_roomListPage && _roomListPage.activeSelf != list) _roomListPage.SetActive(list);
        if (_roomCreatePage && _roomCreatePage.activeSelf != create) _roomCreatePage.SetActive(create);
    }

    private void HandleListBack()
    {
        if (_closing)
        {
            return;
        }
        NetworkMgr mgr = NetworkMgr.Existing;
        if (mgr != null && mgr.Role == NetworkRole.Offline)
        {
            mgr.CloseRoomBrowser();
        }
        if (_presentation)
        {
            _presentation.PlayLoadingTransition(SwitchToModePage);
            return;
        }
        SwitchToModePage();
    }

    private void HandleListCreate()
    {
        if (_closing)
        {
            return;
        }
        if (_presentation)
        {
            _presentation.PlayLoadingTransition(SwitchToCreatePage);
            return;
        }
        SwitchToCreatePage();
    }

    private void HandleCreateBack()
    {
        if (_closing)
        {
            return;
        }
        NetworkMgr mgr = NetworkMgr.Existing;
        if (mgr != null && mgr.Role == NetworkRole.Host)
        {
            Close();
            return;
        }
        if (_presentation)
        {
            _presentation.PlayLoadingTransition(SwitchToListPage);
            return;
        }
        SwitchToListPage();
    }

    private void HandleJoined()
    {
        Close();
    }

    private void HandlePresentationClosed()
    {
        if (_presentation)
        {
            _presentation.Closed -= HandlePresentationClosed;
        }
        ReleaseModal();
        _opened = false;
        _closing = false;
        _interactor = null;
        Closed?.Invoke();
    }

    private void ReleaseModal()
    {
        if (_modal != null)
        {
            _modal.Release();
            _modal = null;
        }
    }
}
