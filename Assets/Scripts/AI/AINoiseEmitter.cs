using UnityEngine;

[DisallowMultipleComponent]
public sealed class AINoiseEmitter : MonoBehaviour
{
    private const float WalkNoiseRadius = 3f;
    private const float SprintNoiseRadius = WalkNoiseRadius * 1.35f;
    private const float SlideNoiseRadius = 10f;
    private const float SlideNoiseInterval = 0.6f;

    private WeaponCombatCtrl _combat;
    private PlayerWeaponViewCtrl _weaponView;
    private PlayerMoveCtrl _move;
    private LobbyPlayerMoveCtrl _lobbyMove;
    private AudioListener _selfAudioListener;
    private PlayerInfo _playerInfo;
    private float _nextMovementNoiseTime;

    private void Awake()
    {
        TryGetComponent(out _combat);
        TryGetComponent(out _weaponView);
        TryGetComponent(out _move);
        TryGetComponent(out _lobbyMove);
        TryGetComponent(out _playerInfo);
        if (TryGetComponent(out PlayerInputCtrl _))
        {
            _selfAudioListener = GetComponentInChildren<AudioListener>(true);
        }
    }

    private void OnEnable()
    {
        if (_combat)
        {
            _combat.ShotFired += HandleShotFired;
        }
    }

    private void Update()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(Update)))
        {
            return;
        }
        if ((!_move && !_lobbyMove) || GameplaySimulation.Time(this) < _nextMovementNoiseTime)
        {
            return;
        }
        if (_move && _move.IsSliding)
        {
            AINoiseBus.Emit(transform.position, SlideNoiseRadius, 1.8f, transform);
            _nextMovementNoiseTime = GameplaySimulation.Time(this) + SlideNoiseInterval;
        }
        else if (_move && _move.IsCrouching && _move.IsMoving && _move.IsGrounded)
        {
            EmitStep(WalkNoiseRadius * 0.3f, 0.8f * 0.3f, false, false, true);
            _nextMovementNoiseTime = GameplaySimulation.Time(this) +
                FootstepAudioService.GetCrouchStepInterval(false);
        }
        else if (_move && _move.IsSprinting && _move.IsGrounded ||
            _lobbyMove && _lobbyMove.IsSprinting && _lobbyMove.IsGrounded)
        {
            bool lobby = _lobbyMove && !_move;
            EmitStep(SprintNoiseRadius, 1.25f, true, lobby);
            _nextMovementNoiseTime = GameplaySimulation.Time(this) +
                FootstepAudioService.GetStepInterval(true, lobby);
        }
        else if (_move && _move.IsMoving && _move.IsGrounded ||
            _lobbyMove && _lobbyMove.Speed > 0.1f && _lobbyMove.IsGrounded)
        {
            bool lobby = _lobbyMove && !_move;
            EmitStep(WalkNoiseRadius, 0.8f, false, lobby);
            _nextMovementNoiseTime = GameplaySimulation.Time(this) +
                FootstepAudioService.GetStepInterval(false, lobby);
        }
    }

    private void OnDisable()
    {
        if (_combat)
        {
            _combat.ShotFired -= HandleShotFired;
        }
    }

    private void EmitStep(float radius, float uncertainty, bool running, bool lobby,
        bool crouching = false)
    {
        AINoiseBus.Emit(transform.position, radius, uncertainty, transform);
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (simulation != null && (simulation.IsReplay || simulation.PresentationSuppressed))
        {
            return;
        }
        bool shootingRange = LobbyCombatModeInteraction.ActiveMode == LobbyCombatMode.ShootingRange;
        if (ShouldMuteLocalFootstep(lobby)) return;
        FootstepAudioService.Play(transform.position, radius, running,
            gameObject.scene.name, lobby, shootingRange, crouching, _selfAudioListener);
    }

    private bool ShouldMuteLocalFootstep(bool lobby)
    {
        if (lobby || _selfAudioListener != null) return false;
        MatchManager match = MatchManager.Current;
        if (!match || !_playerInfo) return false;
        if (!LocalPlayerLocator.TryGet(out GameObject local) || !local) return false;
        if (!local.TryGetComponent(out PlayerInfo localInfo) || localInfo == _playerInfo) return false;
        return match.IsFriendly(localInfo, _playerInfo);
    }

    private void HandleShotFired(WeaponDefinitionSO weapon)
    {
        Transform muzzle = _weaponView && _weaponView.ThirdPersonMuzzlePoint
            ? _weaponView.ThirdPersonMuzzlePoint
            : transform;
        AINoiseBus.Emit(muzzle.position, GetGunshotRadius(weapon), 0.75f, transform);
    }

    private static float GetGunshotRadius(WeaponDefinitionSO weapon)
    {
        if (!weapon)
        {
            return 32f;
        }
        if ((weapon.Basic.Tags & WeaponTag.Suppressed) != 0)
        {
            return 16f;
        }
        switch (weapon.Basic.Category)
        {
            case WeaponCategory.SniperRifle:
            case WeaponCategory.Shotgun:
                return 60f;
            case WeaponCategory.Pistol:
            case WeaponCategory.SubmachineGun:
                return 34f;
            default:
                return 48f;
        }
    }
}


