using UnityEngine;

[DefaultExecutionOrder(-40)]
[DisallowMultipleComponent]
public sealed class PlayerControlAuthorityApplier : MonoBehaviour
{
    [Header("控制权来源")]
    [SerializeField] private PlayerControlAuthorityCtrl _authority;
    [SerializeField] private PlayerLifeCtrl _life;

    [Header("本地输入与镜头")]
    [SerializeField] private PlayerInputCtrl _input;
    [SerializeField] private PlayerActionCtrl _action;
    [SerializeField] private PlayerMoveCtrl _move;
    [SerializeField] private PlayerAimCtrl _aim;
    [SerializeField] private PlayerThrowableCtrl _throwable;
    [SerializeField] private WeaponCombatCtrl _combat;
    [SerializeField] private WeaponActionCtrl _weaponAction;
    [SerializeField] private FirstPersonCameraCtrl _cameraController;
    [SerializeField] private FirstPersonCameraMotionCtrl _cameraMotion;
    [SerializeField] private Camera _viewCamera;
    [SerializeField] private AudioListener _audioListener;
    [SerializeField] private PlayerViewEndpoint _viewEndpoint;

    private AIPlayerCtrl _ai;

    private void Awake()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        CacheReferences();
        if (_authority) _authority.AuthorityChanged += HandleAuthorityChanged;
        if (_life) _life.Respawned += HandleRespawned;
    }

    private void Start()
    {
        ApplyAuthority();
    }

    private void OnDisable()
    {
        if (_authority) _authority.AuthorityChanged -= HandleAuthorityChanged;
        if (_life) _life.Respawned -= HandleRespawned;
    }

    public void ApplyAuthority()
    {
        CacheReferences();
        if (!_authority) return;

        bool replay = GameplaySimulation.IsReplay(this);
        bool local = !replay && _authority.IsLocallyControlled;
        bool ai = !replay && _authority.IsAIControlled;
        bool dead = _life && _life.IsDead;
        bool clientMirror = !replay && IsClientMirror();

        if (_ai) _ai.enabled = ai;
        if (_input) _input.enabled = local && !dead;
        if (local)
        {
            if (_weaponAction) _weaponAction.SetRemoteDriven(clientMirror);
            if (_combat) _combat.SetRemoteDriven(clientMirror);
            if (_throwable) _throwable.SetRemoteDriven(clientMirror);
        }
        if (dead)
        {
            SetSimulationEnabled(false);
        }
        else if (local && clientMirror)
        {
            if (_action) _action.enabled = true;
            if (_move) _move.enabled = true;
            if (_aim) _aim.enabled = true;
            if (_combat) _combat.enabled = true;
            if (_weaponAction) _weaponAction.enabled = true;
        }
        else if (local || replay)
        {
            SetSimulationEnabled(true);
        }
        else if (!clientMirror)
        {
            SetSimulationEnabled(true);
            if (_throwable) _throwable.SetRemoteDriven(false);
        }
        else
        {
            if (_action) _action.enabled = false;
            if (_move) _move.enabled = false;
            if (_aim) _aim.enabled = false;
            if (_weaponAction)
            {
                _weaponAction.enabled = true;
                _weaponAction.SetRemoteDriven(true);
            }
            if (_combat)
            {
                _combat.enabled = true;
                _combat.SetRemoteDriven(true);
            }
            if (_throwable)
            {
                _throwable.enabled = true;
                _throwable.SetRemoteDriven(true);
            }
        }

        bool cameraEnabled = !dead && (local || !clientMirror);
        if (_cameraController) _cameraController.enabled = cameraEnabled;
        if (_cameraMotion) _cameraMotion.enabled = cameraEnabled;
        if (_viewEndpoint)
        {
            _viewEndpoint.RefreshAuthorityOutput();
        }
        else
        {
            if (_viewCamera) _viewCamera.enabled = local;
            if (_audioListener) _audioListener.enabled = local;
        }
    }

    private void SetSimulationEnabled(bool enabled)
    {
        if (_action) _action.enabled = enabled;
        if (_move) _move.enabled = enabled;
        if (_aim) _aim.enabled = enabled;
        if (_combat) _combat.enabled = enabled;
        if (_weaponAction) _weaponAction.enabled = enabled;
    }

    private void CacheReferences()
    {
        if (!_authority) TryGetComponent(out _authority);
        if (!_life) TryGetComponent(out _life);
        if (!_input) TryGetComponent(out _input);
        if (!_action) TryGetComponent(out _action);
        if (!_move) TryGetComponent(out _move);
        if (!_aim) TryGetComponent(out _aim);
        if (!_throwable) TryGetComponent(out _throwable);
        if (!_combat) TryGetComponent(out _combat);
        if (!_weaponAction) TryGetComponent(out _weaponAction);
        if (!_ai) TryGetComponent(out _ai);
        if (!_cameraController) _cameraController = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        if (!_cameraMotion) _cameraMotion = GetComponentInChildren<FirstPersonCameraMotionCtrl>(true);
        if (!_viewCamera && _cameraController) _viewCamera = _cameraController.ViewCamera;
        if (!_audioListener && _viewCamera) _audioListener = _viewCamera.GetComponent<AudioListener>();
        if (!_viewEndpoint) TryGetComponent(out _viewEndpoint);
    }

    private static bool IsClientMirror()
    {
        NetworkMgr network = NetworkMgr.Existing;
        if (network == null || !network.IsClient)
        {
            return false;
        }
        MatchManager match = MatchManager.Current;
        return network.State == NetworkState.InMatch && match != null && match.IsNetworkMirror;
    }

    private void HandleAuthorityChanged(PlayerControlAuthority authority)
    {
        ApplyAuthority();
    }

    private void HandleRespawned()
    {
        ApplyAuthority();
    }
}
