using System;
using System.Threading.Tasks;
using UnityEngine;

[DefaultExecutionOrder(-900)]
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerInfo), typeof(CharacterHealth))]
public sealed class PlayerSignalCtrl : MonoBehaviour
{
    [SerializeField, ResourceId(typeof(SignalCatalogSO)), InspectorName("全项目信号数据盒")]
    private string _catalogId = SignalCatalogSO.ResourceId;
    [SerializeField, ResourceId(typeof(GameObject)), InspectorName("信号界面")]
    private string _viewId = SignalViewUI.ResourceId;

    private PlayerInfo _info;
    private CharacterHealth _health;
    private PlayerControlAuthorityCtrl _authority;
    private PlayerInputCtrl _input;
    private LobbyPlayerInputCtrl _lobbyInput;
    private LobbyPlayerCameraCtrl _lobbyCamera;
    private SignalCatalogSO _catalog;
    private SignalViewUI _view;
    private ResourceScope _resources;
    private PlayerOperationRouter _operations;
    private int _version;
    private bool _holding;
    private bool _started;
    private bool _cameraAcquired;
    private float _pressedAt;

    public bool IsWheelOpen { get { return _view && _view.IsOpen; } }
    public Camera ViewCamera
    {
        get
        {
            return _lobbyInput && _lobbyInput.isActiveAndEnabled && _lobbyCamera
                ? _lobbyCamera.ViewCamera : PlayerViewEndpoint.ActiveViewCamera;
        }
    }

    private void Awake()
    {
        _info = GetComponent<PlayerInfo>();
        _health = GetComponent<CharacterHealth>();
        TryGetComponent(out _authority);
        TryGetComponent(out _input);
        TryGetComponent(out _lobbyInput);
        _lobbyCamera = GetComponentInChildren<LobbyPlayerCameraCtrl>(true);
        _operations = PlayerOperationRouter.GetOrAdd(gameObject);
    }

    private void OnEnable()
    {
        if (_input)
        {
            _input.CommandIssued += Receive;
        }
        if (_lobbyInput)
        {
            _lobbyInput.CommandIssued += Receive;
        }
        if (_authority)
        {
            _authority.AuthorityChanged += HandleAuthorityChanged;
        }
        _health.Died += Cancel;
        if (_started && _authority && _authority.IsLocallyControlled)
        {
            _ = PrepareAsync();
        }
    }

    private void Start()
    {
        _started = true;
        if (_authority && _authority.IsLocallyControlled)
        {
            _ = PrepareAsync();
        }
    }

    private void Update()
    {
        if (GameplaySimulation.IsReplay(this) || !GameplaySimulation.BeginStep(this, nameof(Update)))
        {
            return;
        }
        if (!_holding)
        {
            return;
        }
        if (!CanUse() || InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings) ||
            InputMgr.instance.WasPressedThisFrame(GJInputAction.Chat) ||
            InputMgr.instance.WasPressedThisFrame(GJInputAction.OpenShop))
        {
            Cancel();
            return;
        }
        if (!IsWheelOpen && GameplaySimulation.UnscaledTime(this) - _pressedAt >= _catalog.HoldSeconds)
        {
            _view.Open();
            CameraControlAuthority.Acquire(this);
            _cameraAcquired = true;
        }
    }

    private void OnDisable()
    {
        if (_input)
        {
            _input.CommandIssued -= Receive;
        }
        if (_lobbyInput)
        {
            _lobbyInput.CommandIssued -= Receive;
        }
        if (_authority)
        {
            _authority.AuthorityChanged -= HandleAuthorityChanged;
        }
        _health.Died -= Cancel;
        ReleaseView();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused)
        {
            Cancel();
        }
    }

    public void Cancel()
    {
        _holding = false;
        if (_view)
        {
            _view.Close();
        }
        if (_cameraAcquired)
        {
            CameraControlAuthority.Release(this);
            _cameraAcquired = false;
        }
    }

    private void Receive(PlayerInputCommand command)
    {
        if (command.Action == GJInputAction.Look && IsWheelOpen)
        {
            _view.MoveSelection(command.Value);
            return;
        }
        if (command.Action == GJInputAction.QuickSignal && command.Phase == PlayerInputPhase.Started)
        {
            if (!_holding)
            {
                Send(null);
            }
            return;
        }
        if (command.Action != GJInputAction.Signal)
        {
            return;
        }
        if (command.Phase == PlayerInputPhase.Started)
        {
            if (CanUse())
            {
                _holding = true;
                _pressedAt = GameplaySimulation.UnscaledTime(this);
            }
        }
        else if (command.Phase == PlayerInputPhase.Canceled && _holding)
        {
            if (IsWheelOpen && !string.IsNullOrWhiteSpace(_view.SelectedId))
            {
                Send(_view.SelectedId);
            }
            Cancel();
        }
    }

    private void Send(string selectedId)
    {
        Camera camera = ViewCamera;
        if (CanUse() && camera)
        {
            Ray ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
            _operations.SubmitSignal(_catalog, ray, selectedId);
        }
    }

    private bool CanUse()
    {
        return _catalog && _view && _authority && _authority.IsLocallyControlled && !_health.IsDead &&
            (_input && _input.isActiveAndEnabled || _lobbyInput && _lobbyInput.isActiveAndEnabled) &&
            TacticalSignalMgr.IsPlayable() && !GameplayModalSession.IsAnyActiveOrReleasedThisFrame &&
            !Cursor.visible && Cursor.lockState == CursorLockMode.Locked &&
            (!_input || !_input.IsGameplayInputBlocked) && (!_lobbyInput || !_lobbyInput.IsGameplayInputBlocked);
    }

    private void HandleAuthorityChanged(PlayerControlAuthority authority)
    {
        ReleaseView();
        if (_started && authority == PlayerControlAuthority.LocalPlayer)
        {
            _ = PrepareAsync();
        }
    }

    private async Task PrepareAsync()
    {
        ReleaseView();
        int version = ++_version;
        ResourceScope resources = new ResourceScope(ResourceMgr.instance);
        _resources = resources;
        try
        {
            SignalCatalogSO catalog = await resources.LoadAsync<SignalCatalogSO>(_catalogId);
            if (!this || version != _version || !isActiveAndEnabled || !catalog)
            {
                resources.Dispose();
                return;
            }
            GameObject instance = await resources.InstantiateAsync(_viewId);
            if (!this || version != _version || !isActiveAndEnabled || !instance)
            {
                resources.Dispose();
                return;
            }
            _catalog = catalog;
            _view = instance.GetComponent<SignalViewUI>();
            await _view.ConfigureAsync(catalog, _info);
            if (!this || version != _version || !isActiveAndEnabled)
            {
                resources.Dispose();
            }
        }
        catch (Exception exception)
        {
            resources.Dispose();
            Debug.LogError("信号系统加载失败：" + exception, this);
        }
    }

    private void ReleaseView()
    {
        Cancel();
        _version++;
        _resources?.Dispose();
        _resources = null;
        _view = null;
        _catalog = null;
    }
}
