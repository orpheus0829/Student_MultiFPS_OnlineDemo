using System;
using UnityEngine;
using UnityEngine.AI;

public sealed class AIMotionActuator
{
    private const float SlideClearanceDistance = 2.8f;
    private const float DestinationChangeDistance = 0.6f;

    private readonly Action<GJInputAction, PlayerInputPhase, Vector2> _send;
    private readonly Transform _owner;
    private readonly FirstPersonCameraCtrl _camera;
    private readonly PlayerMoveCtrl _move;
    private readonly AIPathNavigator _navigator = new AIPathNavigator();
    private readonly RaycastHit[] _slideHits = new RaycastHit[12];
    private readonly CharacterController _characterController;
    private Vector3 _destination;
    private Vector3 _lastSamplePosition;
    private float _nextPathRetryTime;
    private float _nextStuckSample;
    private float _nextMobilityTime;
    private int _stuckSamples;
    private bool _hasDestination;
    private bool _hasRequestedDestination;
    private bool _sprintHeld;
    private bool _crouchHeld;

    public int StuckRecoveryCount { get; private set; }
    public int PathFailureCount { get; private set; }

    public bool IsOnCurrentPath(Vector3 position, float radius)
    {
        return _hasDestination && _navigator.PassesNear(position, radius);
    }

    public bool IsPathUnavailableFor(Vector3 destination)
    {
        return _hasRequestedDestination && !_hasDestination &&
            Vector3.Distance(_destination, destination) <= DestinationChangeDistance;
    }

    public AIMotionActuator(
        Action<GJInputAction, PlayerInputPhase, Vector2> send,
        Transform owner,
        FirstPersonCameraCtrl camera,
        PlayerMoveCtrl move)
    {
        _send = send;
        _owner = owner;
        _camera = camera;
        _move = move;
        _characterController = owner.GetComponent<CharacterController>();
        _lastSamplePosition = owner.position;
        _nextStuckSample = Time.time + 0.5f;
    }

    public void PrepareLook(ref AIIntent intent)
    {
        if (intent.HasLookPosition || !TryGetTravelDirection(intent, out Vector3 direction))
        {
            return;
        }
        intent.HasLookPosition = true;
        intent.LookPosition = _camera.GetCenterAimRay().origin + direction * 8f;
    }

    public void Tick(AIIntent intent, AIDifficultyProfile profile)
    {
        if (!intent.HasMoveDestination)
        {
            Stop();
            return;
        }
        if (!TryGetTravelDirection(intent, out Vector3 world))
        {
            HoldPosition();
            return;
        }
        Vector3 forward = _camera.GetPlanarLookDirection();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector2 input = new Vector2(Vector3.Dot(world, right), Vector3.Dot(world, forward));
        _send(GJInputAction.Move, PlayerInputPhase.Performed, Vector2.ClampMagnitude(input, 1f));
        SetSprinting(intent.Sprint && !intent.Aim && !intent.Fire);
        SetCrouching(intent.Crouch && !intent.Sprint);
        TryMobility(intent, profile, world);
        TickStuckRecovery();
    }

    private bool TryGetTravelDirection(AIIntent intent, out Vector3 direction)
    {
        direction = Vector3.zero;
        if (!intent.HasMoveDestination)
        {
            return false;
        }
        bool destinationChanged = !_hasRequestedDestination ||
            Vector3.Distance(_destination, intent.MoveDestination) > DestinationChangeDistance;
        if (destinationChanged)
        {
            _destination = intent.MoveDestination;
            _hasRequestedDestination = true;
            CalculatePath();
        }
        else if (!_hasDestination && Time.time >= _nextPathRetryTime)
        {
            CalculatePath();
        }
        float stoppingDistance = intent.CombatTactic == AICombatTactic.CoverHidden ||
            intent.CombatTactic == AICombatTactic.CoverPeek
            ? 0.28f
            : 0.8f;
        if (!_hasDestination ||
            _navigator.HasArrived(_owner.position, stoppingDistance))
        {
            return false;
        }
        direction = _navigator.GetDirection(_owner.position);
        return direction.sqrMagnitude > 0.001f;
    }

    public void Stop()
    {
        HoldPosition();
        _hasRequestedDestination = false;
        _hasDestination = false;
        _nextPathRetryTime = 0f;
    }

    private void HoldPosition()
    {
        _send(GJInputAction.Move, PlayerInputPhase.Performed, Vector2.zero);
        SetSprinting(false);
        _stuckSamples = 0;
        _lastSamplePosition = _owner.position;
        _nextStuckSample = Time.time + 0.5f;
    }

    private void CalculatePath()
    {
        _hasDestination = _navigator.Calculate(_owner.position, _destination);
        if (_hasDestination)
        {
            return;
        }

        PathFailureCount++;
        _nextPathRetryTime = Time.time + 0.5f;
    }

    private void TickStuckRecovery()
    {
        if (Time.time < _nextStuckSample) return;
        _nextStuckSample = Time.time + 0.5f;
        Vector3 movement = _owner.position - _lastSamplePosition;
        movement.y = 0f;
        float moved = movement.magnitude;
        _lastSamplePosition = _owner.position;
        _stuckSamples = moved < 0.1f ? _stuckSamples + 1 : 0;
        if (_stuckSamples < 2) return;
        _stuckSamples = 0;
        StuckRecoveryCount++;
        CalculatePath();
    }

    private void TryMobility(
        AIIntent intent,
        AIDifficultyProfile profile,
        Vector3 movementDirection)
    {
        if (Time.time < _nextMobilityTime || !_move.IsGrounded || intent.Aim || intent.Fire)
        {
            return;
        }
        float distance = Vector3.Distance(_owner.position, _destination);
        if (profile.CanTacticalSlide && _sprintHeld && distance > 5f &&
            (intent.Behavior == AIBehaviorId.Retreat ||
             intent.Behavior == AIBehaviorId.Reposition) &&
            CanSlideSafely(movementDirection))
        {
            _nextMobilityTime = Time.time + 2.2f;
            SetCrouching(false);
            _send(GJInputAction.Slide, PlayerInputPhase.Started, Vector2.zero);
            return;
        }
        if (profile.CanCombatJump && intent.Behavior == AIBehaviorId.Reposition &&
            distance >= 2.5f && distance <= 8f)
        {
            _nextMobilityTime = Time.time +
                (profile.Difficulty == AIDifficulty.Hard ? 2.4f : 4.5f);
            _send(GJInputAction.JumpVault, PlayerInputPhase.Started, Vector2.zero);
        }
    }

    private bool CanSlideSafely(Vector3 movementDirection)
    {
        movementDirection.y = 0f;
        if (!_characterController || movementDirection.sqrMagnitude < 0.01f)
        {
            return false;
        }

        Vector3 direction = movementDirection.normalized;
        Vector3 start = _owner.position;
        if (NavMesh.Raycast(
            start,
            start + direction * SlideClearanceDistance,
            out _,
            NavMesh.AllAreas))
        {
            return false;
        }

        Bounds bounds = _characterController.bounds;
        float radius = Mathf.Max(0.1f, _characterController.radius * 0.82f);
        float slideHeight = Mathf.Max(radius * 2f, bounds.size.y * 0.55f);
        float segment = Mathf.Max(0f, slideHeight * 0.5f - radius);
        Vector3 bottom = bounds.center - Vector3.up * segment;
        Vector3 top = bounds.center + Vector3.up * segment;
        int count = Physics.CapsuleCastNonAlloc(
            bottom,
            top,
            radius,
            direction,
            _slideHits,
            SlideClearanceDistance,
            Physics.AllLayers,
            QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Transform hit = _slideHits[i].transform;
            if (!hit || hit == _owner || hit.IsChildOf(_owner))
            {
                continue;
            }

            return false;
        }

        return true;
    }

    private void SetCrouching(bool active)
    {
        if (_crouchHeld == active) return;
        _crouchHeld = active;
        _send(GJInputAction.Slide,
            active ? PlayerInputPhase.Started : PlayerInputPhase.Canceled, Vector2.zero);
    }

    private void SetSprinting(bool active)
    {
        if (_sprintHeld == active) return;
        _sprintHeld = active;
        _send(GJInputAction.Sprint,
            active ? PlayerInputPhase.Started : PlayerInputPhase.Canceled, Vector2.zero);
    }
}
