using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerControlModeCtrl : MonoBehaviour
{
    [Header("玩家形态")]
    [SerializeField, InspectorName("初始形态")] private PlayerControlMode _initialMode;
    [SerializeField, InspectorName("休闲视角偏移")]
    private Vector3 _leisureCameraOffset = new Vector3(0f, 0.18f, -2.4f);

    private PlayerInputCtrl _inputCtrl;
    private FirstPersonCameraCtrl _cameraCtrl;
    private PlayerLeisureInputCtrl _leisureInputCtrl;
    private PlayerLeisurePresentationCtrl _leisurePresentationCtrl;
    private Vector3 _combatCameraOffset;
    private PlayerControlMode _mode;

    public PlayerControlMode Mode
    {
        get { return _mode; }
    }

    public bool IsCombatMode
    {
        get { return _mode == PlayerControlMode.Combat; }
    }

    private void Awake()
    {
        TryGetComponent(out _inputCtrl);
        TryGetComponent(out _leisureInputCtrl);
        TryGetComponent(out _leisurePresentationCtrl);
        _cameraCtrl = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        if (_cameraCtrl)
        {
            _combatCameraOffset = _cameraCtrl.ThirdPersonOffset;
        }

    }

    private void Start()
    {
        ApplyMode(_initialMode, true);
    }

    public void SetMode(PlayerControlMode mode)
    {
        ApplyMode(mode, false);
    }

    private void ApplyMode(PlayerControlMode mode, bool force)
    {
        if (!force && _mode == mode)
        {
            return;
        }

        _mode = mode;
        if (_leisureInputCtrl)
        {
            _leisureInputCtrl.enabled = mode == PlayerControlMode.Leisure;
        }
        if (_cameraCtrl)
        {
            bool leisure = mode == PlayerControlMode.Leisure;
            _cameraCtrl.SetThirdPersonOffset(leisure ? _leisureCameraOffset : _combatCameraOffset);
            _cameraCtrl.SetThirdPerson(leisure);
        }
        _leisurePresentationCtrl?.SetLeisureMode(mode == PlayerControlMode.Leisure);
    }
}
