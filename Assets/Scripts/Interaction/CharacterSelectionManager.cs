using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public sealed class CharacterSelectionManager : MonoBehaviour
{
    [SerializeField, InspectorName("选择界面预制体")] private CharacterSelectionPanel _panelPrefab;
    [SerializeField, InspectorName("角色展台")] private CharacterSelectionOption[] _options = Array.Empty<CharacterSelectionOption>();
    [SerializeField, Min(0.05f), InspectorName("渐黑/渐亮时间")] private float _fadeDuration = 0.35f;
    [SerializeField, Min(0f), InspectorName("黑屏停留时间")] private float _blackHoldDuration = 0.5f;

    private GameObject _player;
    private CharacterSelectionPanel _panel;
    private Camera _previewCamera;
    private int _index;
    private bool _open;
    private bool _transitioning;
    private bool _moveHeld;
    private int _selectionVersion;

    private LobbyPlayerInputCtrl _lobbyInput;
    private LobbyPlayerMoveCtrl _lobbyMove;
    private LobbyPlayerCameraCtrl _lobbyCamera;
    private bool _lobbyInputWasEnabled;
    private bool _lobbyMoveWasEnabled;
    private bool _lobbyCameraWasEnabled;
    private Camera _lobbyViewCamera;
    private bool _lobbyViewCameraWasEnabled;
    private PlayerInputCtrl _combatInput;
    private PlayerActionCtrl _combatActions;
    private PlayerMoveCtrl _combatMove;
    private Camera _combatViewCamera;
    private bool _combatViewCameraWasEnabled;
    private Camera[] _playerCameras = Array.Empty<Camera>();
    private bool[] _playerCameraStates = Array.Empty<bool>();
    private PlayerCrosshairUI _crosshair;
    private bool _crosshairWasActive;
    private GameObject _playerHudRoot;
    private bool _playerHudWasActive;
    private bool _playerCamerasSuppressed;
    private bool _playerVisualsSuppressed;

    public bool IsOpen => _open || _transitioning;

    private void Awake()
    {
        if (_options == null || _options.Length == 0)
            _options = GetComponentsInChildren<CharacterSelectionOption>(true);
        for (int i = 0; i < _options.Length; i++)
            if (_options[i]) _options[i].SetPreviewActive(false);
    }

    private void Update()
    {
        if (!_open || _transitioning) return;

        Vector2 move = InputMgr.instance.ReadVector2(GJInputAction.Move);
        if (Mathf.Abs(move.x) < 0.35f)
        {
            _moveHeld = false;
        }
        else if (!_moveHeld)
        {
            _moveHeld = true;
            SelectRelative(move.x < 0f ? -1 : 1);
        }

        if (InputMgr.instance.WasPressedThisFrame(GJInputAction.JumpVault)) ApplySelection();
        if (InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings)) CloseWithoutApplying();
    }

    private void OnDisable()
    {
        _selectionVersion++;
        StopAllCoroutines();
        if (IsOpen) FinishClose();
    }

    private void OnDestroy()
    {
        if (_panel) Destroy(_panel.gameObject);
    }

    public bool CanOpen(GameObject interactor)
    {
        return !IsOpen && interactor && _panelPrefab && _options != null && _options.Length > 0;
    }

    public void Open(GameObject interactor, CharacterSelectionOption initialOption)
    {
        if (!CanOpen(interactor)) return;
        _player = ResolvePlayer(interactor);
        _index = Mathf.Max(0, Array.IndexOf(_options, initialOption));
        StartCoroutine(OpenRoutine());
    }

    public void Configure(CharacterSelectionPanel panelPrefab, CharacterSelectionOption[] options)
    {
        _panelPrefab = panelPrefab;
        _options = options ?? Array.Empty<CharacterSelectionOption>();
    }

    private IEnumerator OpenRoutine()
    {
        _transitioning = true;
        EnsurePanel();
        LockPlayer(true);
        _panel.ShowCanvas(true);
        _panel.SetInterfaceVisible(false);
        yield return FadeTo(1f);
        ActivateOption(_index);
        yield return new WaitForSecondsRealtime(_blackHoldDuration);
        yield return FadeTo(0f);
        _panel.SetInterfaceVisible(true);
        _open = true;
        _transitioning = false;
    }

    private void SelectRelative(int delta)
    {
        if (_options.Length == 0) return;
        _index = (_index + delta + _options.Length) % _options.Length;
        ActivateOption(_index);
    }

    private void ActivateOption(int index)
    {
        for (int i = 0; i < _options.Length; i++)
            if (_options[i]) _options[i].SetPreviewActive(false);
        CharacterSelectionOption option = _options[index];
        _previewCamera = option ? option.PreviewCamera : null;
        if (option) option.SetPreviewActive(true);
        SetPlayerCamerasSuppressed(true);
        SetPlayerVisualsSuppressed(true);
        if (_panel) _panel.SetCharacterName(option ? option.DisplayName : string.Empty);
    }

    private void ApplySelection()
    {
        if (!_open || _transitioning) return;
        _panel.FlashApply();
        StartCoroutine(ApplyRoutine());
    }

    private IEnumerator ApplyRoutine()
    {
        _open = false;
        _transitioning = true;
        _panel.SetInterfaceVisible(false);
        yield return FadeTo(1f);
        yield return new WaitForSecondsRealtime(_blackHoldDuration);

        Task<bool> switchTask = SwitchPlayerModelAsync(_options[_index].ModelId);
        while (!switchTask.IsCompleted) yield return null;
        if (switchTask.IsFaulted)
            Debug.LogWarning("角色模型应用失败：" + switchTask.Exception, this);
        else if (switchTask.Result && _player &&
            RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity local) &&
            local.gameObject == _player)
        {
            AccountDataService account = AccountDataService.Current;
            account.SetLastModelId(_options[_index].ModelId);
            NetworkAppearanceSync.Report(_options[_index].ModelId);
        }

        RestoreGameplayCamera();
        yield return FadeTo(0f);
        FinishClose();
    }

    private void CloseWithoutApplying()
    {
        if (!_open || _transitioning) return;
        StartCoroutine(CloseRoutine());
    }

    private IEnumerator CloseRoutine()
    {
        _open = false;
        _transitioning = true;
        _panel.SetInterfaceVisible(false);
        yield return FadeTo(1f);
        RestoreGameplayCamera();
        yield return new WaitForSecondsRealtime(_blackHoldDuration);
        yield return FadeTo(0f);
        FinishClose();
    }

    private IEnumerator FadeTo(float target)
    {
        float start = _panel.FadeAlpha;
        float elapsed = 0f;
        while (elapsed < _fadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            _panel.FadeAlpha = Mathf.Lerp(start, target, elapsed / _fadeDuration);
            yield return null;
        }
        _panel.FadeAlpha = target;
    }

    private async Task<bool> SwitchPlayerModelAsync(string modelId)
    {
        if (!_player || string.IsNullOrWhiteSpace(modelId)) return false;
        int version = _selectionVersion;
        GameObject player = _player;
        await ResourceMgr.instance.InitializeAsync();
        if (!this || !isActiveAndEnabled || version != _selectionVersion || !player) return false;
        PlayerCharacterModelCtrl combat = player.GetComponent<PlayerCharacterModelCtrl>();
        if (combat) return await combat.SwitchModelAsync(modelId);
        LobbyCharacterModelCtrl lobby = player.GetComponent<LobbyCharacterModelCtrl>();
        if (!lobby) return false;
        await lobby.SwitchModelAsync(modelId);
        return string.Equals(lobby.CurrentModelId, modelId, StringComparison.Ordinal);
    }

    private void EnsurePanel()
    {
        if (_panel) return;
        _panel = Instantiate(_panelPrefab);
        _panel.name = _panelPrefab.name;
        _panel.PreviousClicked += () => SelectRelative(-1);
        _panel.ApplyClicked += ApplySelection;
        _panel.NextClicked += () => SelectRelative(1);
        ReadMoveKeyNames(out string left, out string right);
        _panel.SetMoveKeyNames(left, right);
    }

    private void LockPlayer(bool locked)
    {
        if (!_player) return;
        if (locked)
        {
            _lobbyInput = _player.GetComponent<LobbyPlayerInputCtrl>();
            _lobbyMove = _player.GetComponent<LobbyPlayerMoveCtrl>();
            _lobbyCamera = _player.GetComponent<LobbyPlayerCameraCtrl>();
            _combatInput = _player.GetComponent<PlayerInputCtrl>();
            _combatActions = _player.GetComponent<PlayerActionCtrl>();
            _combatMove = _player.GetComponent<PlayerMoveCtrl>();
            _lobbyViewCamera = _lobbyCamera ? _lobbyCamera.ViewCamera : null;
            FirstPersonCameraCtrl combatCameraCtrl = _player.GetComponentInChildren<FirstPersonCameraCtrl>(true);
            _combatViewCamera = combatCameraCtrl ? combatCameraCtrl.ViewCamera : null;
            _crosshair = FindFirstObjectByType<PlayerCrosshairUI>(FindObjectsInactive.Include);
            PlayerCombatHudUI combatHud = FindFirstObjectByType<PlayerCombatHudUI>(FindObjectsInactive.Include);
            Component hudComponent = combatHud ? (Component)combatHud : _crosshair;
            _playerHudRoot = hudComponent ? hudComponent.transform.root.gameObject : null;
            if (_playerHudRoot)
            {
                _playerHudWasActive = _playerHudRoot.activeSelf;
            }
            if (_crosshair)
            {
                _crosshairWasActive = _crosshair.gameObject.activeSelf;
            }
            _playerCameras = _player.GetComponentsInChildren<Camera>(true);
            _playerCameraStates = new bool[_playerCameras.Length];
            for (int i = 0; i < _playerCameras.Length; i++)
            {
                _playerCameraStates[i] = _playerCameras[i].enabled;
            }
            if (_lobbyInput) { _lobbyInputWasEnabled = _lobbyInput.enabled; _lobbyInput.enabled = false; }
            if (_lobbyMove) { _lobbyMoveWasEnabled = _lobbyMove.enabled; _lobbyMove.enabled = false; }
            if (_lobbyCamera) { _lobbyCameraWasEnabled = _lobbyCamera.enabled; _lobbyCamera.enabled = false; }
            if (_lobbyViewCamera) _lobbyViewCameraWasEnabled = _lobbyViewCamera.enabled;
            if (_combatViewCamera) _combatViewCameraWasEnabled = _combatViewCamera.enabled;
            _combatInput?.SetGameplayInputBlocked(this, true);
            _combatActions?.SetGameplayInputBlocked(this, true);
            _combatMove?.SetExternalLock(this, true);
            CameraControlAuthority.Acquire(this);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            _combatInput?.SetGameplayInputBlocked(this, false);
            _combatActions?.SetGameplayInputBlocked(this, false);
            _combatMove?.SetExternalLock(this, false);
            if (_lobbyInput) _lobbyInput.enabled = _lobbyInputWasEnabled;
            if (_lobbyMove) _lobbyMove.enabled = _lobbyMoveWasEnabled;
            if (_lobbyCamera) _lobbyCamera.enabled = _lobbyCameraWasEnabled;
            SetPlayerCamerasSuppressed(false);
            SetPlayerVisualsSuppressed(false);
            CameraControlAuthority.Release(this);
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void RestoreGameplayCamera()
    {
        SetPlayerCamerasSuppressed(false);
        SetPlayerVisualsSuppressed(false);
        if (_index >= 0 && _index < _options.Length && _options[_index])
            _options[_index].SetPreviewActive(false);
        _previewCamera = null;
        LockPlayer(false);
    }

    private void SetPlayerCamerasSuppressed(bool suppressed)
    {
        if (_playerCamerasSuppressed == suppressed) return;
        _playerCamerasSuppressed = suppressed;
        for (int i = 0; i < _playerCameras.Length; i++)
            if (_playerCameras[i])
                _playerCameras[i].enabled = suppressed ? false : _playerCameraStates[i];
    }

    private void SetPlayerVisualsSuppressed(bool suppressed)
    {
        if (_playerVisualsSuppressed == suppressed) return;
        _playerVisualsSuppressed = suppressed;
        if (suppressed)
        {
            if (_playerHudRoot) _playerHudRoot.SetActive(false);
            else if (_crosshair) _crosshair.gameObject.SetActive(false);
        }
        else
        {
            if (_playerHudRoot) _playerHudRoot.SetActive(_playerHudWasActive);
            if (_crosshair) _crosshair.gameObject.SetActive(_crosshairWasActive);
        }
    }

    private void FinishClose()
    {
        RestoreGameplayCamera();
        _open = false;
        _transitioning = false;
        _moveHeld = false;
        if (_panel)
        {
            _panel.FadeAlpha = 0f;
            _panel.SetInterfaceVisible(false);
            _panel.ShowCanvas(false);
        }
        _player = null;
    }

    private static GameObject ResolvePlayer(GameObject interactor)
    {
        if (interactor && (interactor.GetComponent<LobbyPlayerMoveCtrl>() ||
            interactor.GetComponent<PlayerCharacterModelCtrl>())) return interactor;
        if (LocalPlayerLocator.TryGet(out GameObject player)) return player;
        LobbyPlayerMoveCtrl lobby = FindFirstObjectByType<LobbyPlayerMoveCtrl>();
        return lobby ? lobby.gameObject : interactor;
    }

    private static void ReadMoveKeyNames(out string left, out string right)
    {
        left = "A";
        right = "D";
        InputAction action = InputMgr.instance.GetAction(GJInputAction.Move);
        if (action == null) return;
        for (int i = 0; i < action.bindings.Count; i++)
        {
            InputBinding binding = action.bindings[i];
            if (!binding.isPartOfComposite) continue;
            string display = action.GetBindingDisplayString(i);
            if (string.Equals(binding.name, "left", StringComparison.OrdinalIgnoreCase)) left = display;
            if (string.Equals(binding.name, "right", StringComparison.OrdinalIgnoreCase)) right = display;
        }
    }
}
