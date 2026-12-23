using System;
using System.Net;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class RoomCreatePanel : MonoBehaviour
{
    [Header("创建房间页")]
    [SerializeField] private TMP_InputField _roomNameInput;
    [SerializeField] private GameObject _publicIpRow;
    [SerializeField] private TMP_InputField _publicIpInput;
    [SerializeField] private TMP_Text _publicIpStatusText;
    [SerializeField] private Button _createButton;
    [SerializeField] private Button _backButton;
    [SerializeField] private GameObject _resultRoot;
    [SerializeField] private TMP_Text _roomCodeText;
    [SerializeField] private Button _copyButton;
    [SerializeField] private TMP_Text _statusText;
    [SerializeField] private TMP_Text _hintText;

    private RoomBrowserMode _mode;
    private bool _created;
    private bool _subscribed;

    public event Action BackRequested;
    public event Action RoomCreated;

    public bool HasCreatedRoom { get { return _created; } }

    private void Awake()
    {
        if (_createButton) _createButton.onClick.AddListener(HandleCreateClicked);
        if (_backButton) _backButton.onClick.AddListener(HandleBackClicked);
        if (_copyButton) _copyButton.onClick.AddListener(HandleCopyClicked);
    }

    private void OnDestroy()
    {
        if (_createButton) _createButton.onClick.RemoveListener(HandleCreateClicked);
        if (_backButton) _backButton.onClick.RemoveListener(HandleBackClicked);
        if (_copyButton) _copyButton.onClick.RemoveListener(HandleCopyClicked);
    }

    private void OnEnable()
    {
        Subscribe();
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    public void Begin(RoomBrowserMode mode)
    {
        _mode = mode;
        _created = false;
        if (_resultRoot) _resultRoot.SetActive(false);
        if (_createButton) _createButton.gameObject.SetActive(true);
        if (_publicIpRow) _publicIpRow.SetActive(mode == RoomBrowserMode.Public);
        if (_statusText) _statusText.text = string.Empty;
        if (_hintText)
        {
            _hintText.text = mode == RoomBrowserMode.Public
                ? "端口固定 27777；公网房间需在路由器把 27777 端口映射到本机。"
                : "端口固定 27777，将使用本机局域网地址。";
        }
        if (_roomNameInput)
        {
            string playerName = LocalPlayerNameService.CurrentName;
            if (string.IsNullOrWhiteSpace(playerName))
            {
                playerName = "玩家";
            }
            _roomNameInput.text = NetProtocol.Limit(playerName + NetConstants.DefaultRoomNameSuffix,
                NetConstants.MaxNameLength);
        }
        if (mode != RoomBrowserMode.Public)
        {
            return;
        }
        if (_publicIpInput)
        {
            _publicIpInput.text = string.Empty;
        }
        if (_publicIpStatusText)
        {
            _publicIpStatusText.text = "正在检测公网 IP…";
        }
        if (NetworkMgr.Existing == null)
        {
            return;
        }
        string lastKnown = NetworkMgr.instance.PublicIp.LastKnownIp;
        if (!string.IsNullOrWhiteSpace(lastKnown) && _publicIpInput)
        {
            _publicIpInput.text = lastKnown;
            if (_publicIpStatusText)
            {
                _publicIpStatusText.text = "已填入上次使用的公网 IP，正在重新检测…";
            }
        }
        if (!NetworkMgr.instance.BeginPublicIpProbe())
        {
            if (_publicIpStatusText)
            {
                _publicIpStatusText.text = "无法自动检测公网 IP，请手动填写。";
            }
        }
    }

    private void Subscribe()
    {
        if (_subscribed || NetworkMgr.Existing == null)
        {
            return;
        }
        NetworkMgr.instance.PublicIpProbeCompleted += HandlePublicIpProbeCompleted;
        _subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!_subscribed)
        {
            return;
        }
        _subscribed = false;
        NetworkMgr mgr = NetworkMgr.Existing;
        if (mgr != null)
        {
            mgr.PublicIpProbeCompleted -= HandlePublicIpProbeCompleted;
        }
    }

    private void HandlePublicIpProbeCompleted(string ip)
    {
        if (_mode != RoomBrowserMode.Public || _created)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(ip))
        {
            if (_publicIpStatusText)
            {
                _publicIpStatusText.text = "自动检测失败，请手动填写公网 IP。";
            }
            return;
        }
        if (_publicIpInput)
        {
            _publicIpInput.text = ip;
        }
        if (_publicIpStatusText)
        {
            _publicIpStatusText.text = "已自动检测公网 IP，可修改。";
        }
    }

    private void HandleCreateClicked()
    {
        if (_created || NetworkMgr.Existing == null)
        {
            return;
        }
        NetworkMgr mgr = NetworkMgr.instance;
        IPAddress address = null;
        if (_mode == RoomBrowserMode.Lan)
        {
            if (!NetworkMgr.TrySelectLanAddress(out address))
            {
                ShowError("未找到可用的局域网地址，请检查网络连接。");
                return;
            }
        }
        else
        {
            string ipText = _publicIpInput && _publicIpInput.text != null ? _publicIpInput.text.Trim() : string.Empty;
            if (!IPAddress.TryParse(ipText, out address) || !RoomCodeCodec.IsValidAddress(address))
            {
                ShowError("请输入有效的公网 IP。");
                return;
            }
        }
        string roomName = _roomNameInput && _roomNameInput.text != null ? _roomNameInput.text.Trim() : string.Empty;
        if (!mgr.CreateRoom(roomName, address, _mode == RoomBrowserMode.Lan, out string error))
        {
            ShowError(error);
            return;
        }
        _created = true;
        if (_createButton) _createButton.gameObject.SetActive(false);
        if (_resultRoot) _resultRoot.SetActive(true);
        if (_roomCodeText) _roomCodeText.text = mgr.RoomCodeDisplay;
        if (_statusText)
        {
            _statusText.text = _mode == RoomBrowserMode.Public
                ? "房间已创建，把房间码发给好友即可加入；请确认路由器已映射 27777 端口。"
                : "房间已创建，把房间码发给好友即可加入。";
        }
        WordNote.ShowTransient("房间创建成功", 3f);
        RoomCreated?.Invoke();
    }

    private void HandleCopyClicked()
    {
        if (NetworkMgr.Existing == null)
        {
            return;
        }
        string code = NetworkMgr.instance.RoomCodeDisplay;
        if (string.IsNullOrEmpty(code))
        {
            return;
        }
        GUIUtility.systemCopyBuffer = code;
        WordNote.ShowTransient("房间码已复制", 2f);
    }

    private void HandleBackClicked()
    {
        BackRequested?.Invoke();
    }

    private void ShowError(string message)
    {
        string notice = string.IsNullOrEmpty(message) ? "创建房间失败。" : message;
        if (_statusText)
        {
            _statusText.text = notice;
        }
        WordNote.ShowTransient(notice, 3f);
    }
}
