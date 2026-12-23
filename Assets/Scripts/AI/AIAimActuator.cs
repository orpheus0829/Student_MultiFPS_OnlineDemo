using System;
using UnityEngine;

public sealed class AIAimActuator
{
    private const float TravelLookResponseTime = 0.16f;
    private readonly FirstPersonCameraCtrl _camera;
    private readonly Transform _owner;
    private readonly Action<Vector3> _submitAim;
    private AIDifficultyProfile _profile;
    private AITrackedTarget _target;
    private Vector2 _trackingBias;
    private Vector2 _burstOffset;
    private float _acquiredTime;
    private float _nextBurstSampleTime;
    private float _headAimValue;
    private int _burstSequence;

    public float AngularError { get; private set; }

    public AIAimActuator(
        FirstPersonCameraCtrl camera,
        Transform owner,
        AIDifficultyProfile profile,
        Action<Vector3> submitAim)
    {
        _camera = camera;
        _owner = owner;
        _profile = profile;
        _submitAim = submitAim;
    }

    public void SetProfile(AIDifficultyProfile profile)
    {
        _profile = profile;
    }

    public void Reset()
    {
        _target = null;
        _trackingBias = Vector2.zero;
        _burstOffset = Vector2.zero;
        _acquiredTime = 0f;
        _nextBurstSampleTime = 0f;
        _burstSequence = 0;
        AngularError = 180f;
    }

    public void Tick(AIIntent intent, WeaponDefinitionSO weapon, float deltaTime)
    {
        Ray currentAim = _camera.GetCenterAimRay();
        Vector3 currentDirection = _camera.GetLookDirection();
        deltaTime = Mathf.Max(0f, deltaTime);
        bool trackingTarget = intent.Target != null &&
            (intent.Aim || intent.Fire || intent.Melee) &&
            (intent.Target.Visible || intent.CombatTactic == AICombatTactic.Suppress);
        if (!trackingTarget)
        {
            _target = null;
            Vector3 direction = intent.HasLookPosition
                ? intent.LookPosition - currentAim.origin
                : Vector3.ProjectOnPlane(currentDirection, Vector3.up);
            if (direction.sqrMagnitude > 0.01f)
            {
                Vector3 lookDirection = TurnTowards(currentDirection, direction.normalized,
                    _profile.TurnRate, TravelLookResponseTime, deltaTime);
                _submitAim(lookDirection);
            }
            AngularError = 180f;
            return;
        }
        if (_target != intent.Target)
        {
            _target = intent.Target;
            _acquiredTime = Time.time;
            _nextBurstSampleTime = 0f;
            int targetId = _target.Actor ? _target.Actor.GetInstanceID() : 0;
            uint hash = (uint)(_owner.GetInstanceID() * 397) ^ (uint)targetId;
            _headAimValue = (hash & 0x00ffffffu) / 16777215f;
            _trackingBias = new Vector2(
                HashSigned(hash ^ 0x9e3779b9u),
                HashSigned(hash ^ 0x85ebca6bu)) * 0.3f;
            _burstSequence = 0;
        }
        Vector3 origin = currentAim.origin;
        float height = GetVisibleAimHeight(_target);
        Vector3 point = _target.LastKnownPosition + Vector3.up * height;
        if (weapon && weapon.Damage.ProjectileSpeed > 0f)
        {
            float flightTime = _target.Distance / weapon.Damage.ProjectileSpeed;
            point += _target.LastKnownVelocity * flightTime * _profile.LeadFactor;
        }
        float settle = Mathf.Clamp01((Time.time - _acquiredTime) /
            Mathf.Max(0.01f, _profile.AimSettleTime));
        float error = Mathf.Lerp(_profile.AimErrorInitial, _profile.AimErrorSettled, settle);
        RefreshBurstOffset(intent);
        float pressureResistance = _profile.Difficulty == AIDifficulty.Hard
            ? 0.55f
            : _profile.Difficulty == AIDifficulty.Normal ? 0.85f : 1.25f;
        float pressureError = intent.CombatPressure * pressureResistance * 3.5f;
        error += pressureError;
        if (intent.CombatTactic == AICombatTactic.Suppress)
        {
            error += _profile.Difficulty == AIDifficulty.Hard ? 0.8f : 1.6f;
        }
        float compensation = 1f - Mathf.Clamp01(_profile.RecoilCompensation) * 0.65f;
        float horizontalError = (_trackingBias.x + _burstOffset.x) * error;
        float verticalError = (_trackingBias.y + _burstOffset.y) * error * compensation;
        Vector3 desired = Quaternion.Euler(verticalError, horizontalError, 0f) *
            (point - origin).normalized;
        Vector3 aimDirection = TurnTowards(currentDirection, desired,
            _profile.TrackingTurnRate, _profile.TrackingResponseTime, deltaTime);
        _submitAim(aimDirection);
        Ray actualAim = _camera.GetCenterAimRay();
        AngularError = Vector3.Angle(
            actualAim.direction,
            (point - actualAim.origin).normalized);
    }

    private static Vector3 TurnTowards(Vector3 current, Vector3 desired,
        float turnRate, float responseTime, float deltaTime)
    {
        float response = 1f - Mathf.Exp(-deltaTime / responseTime);
        float turnStep = Mathf.Min(turnRate * deltaTime,
            Vector3.Angle(current, desired) * response);
        return Vector3.RotateTowards(current, desired, turnStep * Mathf.Deg2Rad, 0f);
    }

    private void RefreshBurstOffset(AIIntent intent)
    {
        if (!intent.Fire)
        {
            _nextBurstSampleTime = 0f;
            _burstOffset = Vector2.zero;
            return;
        }

        if (Time.time < _nextBurstSampleTime)
        {
            return;
        }

        float interval = _profile.Difficulty == AIDifficulty.Hard
            ? 0.5f
            : _profile.Difficulty == AIDifficulty.Normal ? 0.68f : 0.9f;
        _nextBurstSampleTime = Time.time + interval;
        _burstSequence++;
        int targetId = _target != null && _target.Actor
            ? _target.Actor.GetInstanceID()
            : 0;
        uint hash = (uint)(_owner.GetInstanceID() * 397) ^
            (uint)(targetId * 7919) ^ (uint)(_burstSequence * 104729);
        float x = HashSigned(hash ^ 0xc2b2ae35u);
        float y = HashSigned(hash ^ 0x27d4eb2fu);
        float scale = _profile.Difficulty == AIDifficulty.Hard
            ? 0.2f
            : _profile.Difficulty == AIDifficulty.Normal ? 0.3f : 0.42f;
        _burstOffset = new Vector2(x, y) * scale;
    }

    private bool ShouldAimHead(AITrackedTarget target)
    {
        return target.Visible &&
            (target.VisiblePoints & AIBodyPointMask.Head) != 0 &&
            _headAimValue < _profile.HeadshotChance;
    }

    private float GetVisibleAimHeight(AITrackedTarget target)
    {
        if (!target.Visible)
        {
            return 1.15f;
        }

        AIBodyPointMask points = target.VisiblePoints;
        bool head = (points & AIBodyPointMask.Head) != 0;
        bool chest = (points & AIBodyPointMask.Chest) != 0;
        bool feet = (points & AIBodyPointMask.Feet) != 0;
        if (head && !chest && !feet)
        {
            return 1.6f;
        }
        if (feet && !chest && !head)
        {
            return 0.3f;
        }
        if (head && ShouldAimHead(target))
        {
            return 1.6f;
        }
        return chest ? 1.15f : feet ? 0.3f : head ? 1.6f : 1.15f;
    }

    private static float HashSigned(uint value)
    {
        value ^= value >> 16;
        value *= 2246822519u;
        value ^= value >> 13;
        return ((value & 0x00ffffffu) / 16777215f) * 2f - 1f;
    }
}
