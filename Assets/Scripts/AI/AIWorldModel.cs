using System;
using System.Collections.Generic;
using UnityEngine;

[Flags]
public enum AIBodyPointMask
{
    None = 0,
    Feet = 1,
    Chest = 2,
    Head = 4
}

public sealed class AITrackedTarget
{
    public CharacterHealth Actor;
    public float Distance;
    public bool Visible;
    public Vector3 LastKnownPosition;
    public Vector3 LastKnownVelocity;
    public float LastSeenTime;
    public float VisibleSince;
    public float Confidence;
    public AIBodyPointMask VisiblePoints;
    public float ThreatScore;
    public float Vulnerability;
    public float UncertaintyRadius;
    public bool IsSignalOnly;
    public float SignalExpiresAt;
}

public sealed class AIWorldModel
{
    private readonly Dictionary<CharacterHealth, AITrackedTarget> _tracks =
        new Dictionary<CharacterHealth, AITrackedTarget>();
    private readonly Dictionary<CharacterHealth, AITrackedTarget> _signalTracks =
        new Dictionary<CharacterHealth, AITrackedTarget>();
    private readonly List<AITrackedTarget> _selectionTracks = new List<AITrackedTarget>();
    private readonly List<CharacterHealth> _expiredActors =
        new List<CharacterHealth>();
    private readonly RaycastHit[] _hits = new RaycastHit[32];
    private readonly CharacterHealth _self;
    private readonly Transform _transform;
    private LayerMask _sightMask;
    private AIDifficultyProfile _profile;
    private float _nextSenseTime;
    private Vector3 _noisePosition;
    private float _noiseTime = float.NegativeInfinity;
    private Func<CharacterHealth, bool> _targetFilter;
    private float _damagePressure;
    private float _lastDamageTime = float.NegativeInfinity;
    private Vector3 _visibleThrowablePosition;
    private ThrowableEffectType _visibleThrowableType;
    private float _visibleThrowableTime = float.NegativeInfinity;

    public AITrackedTarget CurrentTarget { get; private set; }
    public bool HasRecentNoise
    {
        get { return GameplaySimulation.Time(_self) - _noiseTime <= _profile.MemoryDuration; }
    }
    public Vector3 SuspiciousPosition { get { return _noisePosition; } }
    public float NoiseConfidence
    {
        get
        {
            if (!HasRecentNoise) return 0f;
            return 1f - Mathf.Clamp01(
                (GameplaySimulation.Time(_self) - _noiseTime) / Mathf.Max(0.1f, _profile.MemoryDuration));
        }
    }
    public float RecentDamagePressure { get { return _damagePressure; } }
    public float TimeSinceDamaged { get { return GameplaySimulation.Time(_self) - _lastDamageTime; } }
    public bool HasVisibleThrowable { get { return GameplaySimulation.Time(_self) - _visibleThrowableTime <= _profile.MemoryDuration; } }
    public Vector3 VisibleThrowablePosition { get { return _visibleThrowablePosition; } }
    public ThrowableEffectType VisibleThrowableType { get { return _visibleThrowableType; } }

    public AIWorldModel(
        CharacterHealth self,
        Transform transform,
        LayerMask sightMask,
        AIDifficultyProfile profile)
    {
        _self = self;
        _transform = transform;
        _sightMask = sightMask;
        _profile = profile;
    }

    public void SetProfile(AIDifficultyProfile profile)
    {
        _profile = profile;
        _nextSenseTime = 0f;
    }

    public void SetTargetFilter(Func<CharacterHealth, bool> targetFilter)
    {
        _targetFilter = targetFilter;
        if (CurrentTarget != null && !CanConsiderAsTarget(CurrentTarget.Actor))
        {
            CurrentTarget = null;
        }
    }

    public void Enable()
    {
        ResetMemory();
        GameplaySimulation.SubscribeDamage(_self, HandleDamageResolved);
        AINoiseBus.NoiseEmitted += HandleNoise;
        AIThrowableBus.Observed += HandleThrowableObserved;
    }

    public void Disable()
    {
        GameplaySimulation.UnsubscribeDamage(_self, HandleDamageResolved);
        AINoiseBus.NoiseEmitted -= HandleNoise;
        AIThrowableBus.Observed -= HandleThrowableObserved;
        ResetMemory();
    }

    public void ResetMemory()
    {
        _tracks.Clear();
        _signalTracks.Clear();
        _selectionTracks.Clear();
        _expiredActors.Clear();
        CurrentTarget = null;
        _nextSenseTime = 0f;
        _noisePosition = _transform.position;
        _noiseTime = float.NegativeInfinity;
        _damagePressure = 0f;
        _lastDamageTime = float.NegativeInfinity;
        _visibleThrowablePosition = _transform.position;
        _visibleThrowableType = default;
        _visibleThrowableTime = float.NegativeInfinity;
    }

    public void Sense()
    {
        if (GameplaySimulation.Time(_self) < _nextSenseTime)
        {
            DecayTracks();
            return;
        }
        _nextSenseTime = GameplaySimulation.Time(_self) + _profile.SenseInterval;
        IReadOnlyList<CharacterHealth> actors = CharacterHealth.Actors;
        for (int i = 0; i < actors.Count; i++)
        {
            CharacterHealth actor = actors[i];
            if (!CanConsiderAsTarget(actor))
            {
                continue;
            }
            UpdateTrack(actor);
        }
        SelectTarget();
        DecayTracks();
    }

    public bool CanConsiderAsTarget(CharacterHealth actor)
    {
        if (!actor || actor.IsDead || actor == _self ||
            !GameplaySimulation.SameWorld(actor, _self) ||
            actor.transform.IsChildOf(_transform))
        {
            return false;
        }

        MatchManager match = MatchManager.Current;
        if (match && _self.PlayerInfo && actor.PlayerInfo &&
            match.IsFriendly(_self.PlayerInfo, actor.PlayerInfo))
        {
            return false;
        }

        return _targetFilter == null || _targetFilter(actor);
    }

    public Vector3 GetKnownTargetPosition()
    {
        return CurrentTarget != null ? CurrentTarget.LastKnownPosition : _transform.position;
    }

    public void ReceiveSharedTarget(AITrackedTarget source, float confidence)
    {
        if (source == null || source.IsSignalOnly || !CanConsiderAsTarget(source.Actor))
        {
            return;
        }

        if (!_tracks.TryGetValue(source.Actor, out AITrackedTarget track))
        {
            track = new AITrackedTarget { Actor = source.Actor };
            _tracks.Add(source.Actor, track);
        }

        float sharedConfidence = Mathf.Clamp01(confidence * source.Confidence);
        if (track.Visible || track.Confidence >= sharedConfidence)
        {
            return;
        }

        track.Visible = false;
        track.VisiblePoints = AIBodyPointMask.None;
        track.LastKnownPosition = source.LastKnownPosition;
        track.LastKnownVelocity = source.LastKnownVelocity;
        track.Distance = Vector3.Distance(_transform.position, source.LastKnownPosition);
        track.Confidence = sharedConfidence;
        track.LastSeenTime = GameplaySimulation.Time(_self) -
            (1f - sharedConfidence) * _profile.MemoryDuration;
        track.ThreatScore = Mathf.Max(track.ThreatScore, source.ThreatScore * 0.75f);
        track.Vulnerability = source.Vulnerability;
        track.UncertaintyRadius = Mathf.Max(1f, source.UncertaintyRadius + 1.5f);
    }

    public void ReceiveSignalIntel(CharacterHealth actor, Vector3 position,
        float confidence, float expiresAt)
    {
        if (!CanConsiderAsTarget(actor) || GameplaySimulation.UnscaledTime(_self) >= expiresAt)
        {
            return;
        }
        if (!_signalTracks.TryGetValue(actor, out AITrackedTarget track))
        {
            track = new AITrackedTarget { Actor = actor, IsSignalOnly = true };
            _signalTracks.Add(actor, track);
            _nextSenseTime = 0f;
        }
        track.LastKnownPosition = position;
        track.LastKnownVelocity = Vector3.zero;
        track.Distance = Vector3.Distance(_transform.position, position);
        track.Confidence = Mathf.Clamp01(confidence);
        track.LastSeenTime = GameplaySimulation.Time(_self) - (1f - track.Confidence) * _profile.MemoryDuration;
        track.UncertaintyRadius = 1.5f;
        track.VisiblePoints = AIBodyPointMask.None;
        track.SignalExpiresAt = expiresAt;
    }

    public void ClearSignalIntel()
    {
        _signalTracks.Clear();
        if (CurrentTarget != null && CurrentTarget.IsSignalOnly)
        {
            CurrentTarget = null;
        }
    }

    public void ForgetSignalIntel(CharacterHealth actor)
    {
        if (!ReferenceEquals(actor, null) && _signalTracks.TryGetValue(actor, out AITrackedTarget track))
        {
            _signalTracks.Remove(actor);
            if (CurrentTarget == track)
            {
                CurrentTarget = null;
            }
        }
    }

    public bool PrioritizeModeTarget(CharacterHealth actor, float awarenessRange)
    {
        if (!CanConsiderAsTarget(actor))
        {
            return false;
        }

        Vector3 delta = actor.transform.position - _transform.position;
        float distance = delta.magnitude;
        if (distance > Mathf.Min(awarenessRange, _profile.SightRange))
        {
            return false;
        }

        float angle = Vector3.Angle(_transform.forward, delta);
        if (angle > _profile.FovDegrees * 0.5f &&
            distance > GetCloseAwarenessRange())
        {
            return false;
        }

        AIBodyPointMask points = CheckVisiblePoints(actor);
        if (points == AIBodyPointMask.None)
        {
            return false;
        }

        if (!_tracks.TryGetValue(actor, out AITrackedTarget track))
        {
            track = new AITrackedTarget { Actor = actor };
            _tracks.Add(actor, track);
        }

        bool wasVisible = track.Visible;
        track.Distance = distance;
        track.Visible = true;
        track.IsSignalOnly = false;
        track.VisiblePoints = points;
        if (track.Visible && !wasVisible)
        {
            track.VisibleSince = GameplaySimulation.Time(_self);
        }
        track.LastKnownPosition = actor.transform.position;
        track.LastKnownVelocity = Vector3.zero;
        track.LastSeenTime = GameplaySimulation.Time(_self);
        track.Confidence = 1f;
        track.ThreatScore = 1f;
        track.Vulnerability = 1f;
        track.UncertaintyRadius = 0f;
        CurrentTarget = track;
        return true;
    }

    private void UpdateTrack(CharacterHealth actor)
    {
        _tracks.TryGetValue(actor, out AITrackedTarget track);
        Vector3 delta = actor.transform.position - _transform.position;
        float distance = delta.magnitude;
        AIBodyPointMask points = CheckVisiblePointsWithinAwareness(actor, distance);
        if (points == AIBodyPointMask.None)
        {
            if (track != null)
            {
                track.Distance = Vector3.Distance(
                    _transform.position,
                    track.LastKnownPosition);
                track.Visible = false;
                track.VisiblePoints = AIBodyPointMask.None;
            }
            return;
        }

        if (track == null)
        {
            track = new AITrackedTarget { Actor = actor };
            _tracks.Add(actor, track);
        }
        track.Distance = distance;
        bool wasVisible = track.Visible;
        track.Visible = true;
        track.IsSignalOnly = false;
        track.VisiblePoints = points;
        float elapsed = Mathf.Max(0.02f, GameplaySimulation.Time(_self) - track.LastSeenTime);
        if (!wasVisible)
        {
            track.VisibleSince = GameplaySimulation.Time(_self);
        }
        Vector3 position = actor.transform.position;
        track.LastKnownVelocity = track.LastSeenTime > 0f
            ? Vector3.ClampMagnitude(
                (position - track.LastKnownPosition) / elapsed, 12f)
            : Vector3.zero;
        track.LastKnownPosition = position;
        track.LastSeenTime = GameplaySimulation.Time(_self);
        track.Confidence = 1f;
        WeaponActionCtrl actions = actor.GetComponent<WeaponActionCtrl>();
        PlayerActionCtrl playerActions = actor.GetComponent<PlayerActionCtrl>();
        bool reloading = actions && actions.CurrentAction != null &&
            IsReloadAction(actions.CurrentAction.ActionType);
        float lowHealth = 1f - Mathf.Clamp01(
            actor.CurrentHealth / Mathf.Max(1f, actor.MaxHealth));
        track.Vulnerability = Mathf.Clamp01(
            lowHealth * 0.55f + (reloading ? 0.55f : 0f) +
            (actor.IsRecovering ? 0.45f : 0f));
        Vector3 threatDirection = _transform.position - actor.transform.position;
        threatDirection.y = 0f;
        float facingThreat = threatDirection.sqrMagnitude > 0.01f
            ? Mathf.Clamp01(Vector3.Dot(
                actor.transform.forward,
                threatDirection.normalized))
            : 1f;
        float activeThreat = playerActions && playerActions.IsFiring
            ? 0.75f
            : playerActions && playerActions.IsAiming ? 0.4f : 0f;
        track.ThreatScore = Mathf.Max(
            track.ThreatScore,
            Mathf.Clamp01(activeThreat * Mathf.Lerp(0.45f, 1f, facingThreat)));
    }

    private AIBodyPointMask CheckVisiblePoints(CharacterHealth actor)
    {
        AIBodyPointMask result = AIBodyPointMask.None;
        if (CanSee(actor, 0.3f)) result |= AIBodyPointMask.Feet;
        if (CanSee(actor, 1.15f)) result |= AIBodyPointMask.Chest;
        if (CanSee(actor, 1.6f)) result |= AIBodyPointMask.Head;
        return result;
    }

    private AIBodyPointMask CheckVisiblePointsWithinAwareness(
        CharacterHealth actor,
        float distance)
    {
        if (distance > _profile.SightRange)
        {
            return AIBodyPointMask.None;
        }
        Vector3 direction = actor.transform.position - _transform.position;
        float angle = Vector3.Angle(_transform.forward, direction);
        return angle <= _profile.FovDegrees * 0.5f ||
            distance <= GetCloseAwarenessRange()
            ? CheckVisiblePoints(actor)
            : AIBodyPointMask.None;
    }

    private bool CanSee(CharacterHealth actor, float height)
    {
        Vector3 origin = _transform.position + Vector3.up * 1.35f;
        Vector3 point = actor.transform.position + Vector3.up * height;
        Vector3 direction = point - origin;
        int count = GameplaySimulationPhysics.RaycastNonAlloc(_self, origin, direction.normalized, _hits,
            direction.magnitude, _sightMask, QueryTriggerInteraction.Collide);
        float nearest = float.PositiveInfinity;
        CharacterHealth seen = null;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _hits[i];
            if (hit.transform.IsChildOf(_transform))
            {
                continue;
            }
            BodyHitbox hitbox = hit.collider.GetComponent<BodyHitbox>();
            CharacterHealth candidate = hitbox
                ? hitbox.CharacterHealth
                : hit.collider.GetComponentInParent<CharacterHealth>();
            if (hit.collider.isTrigger && !candidate)
            {
                continue;
            }
            if (hit.distance >= nearest)
            {
                continue;
            }
            nearest = hit.distance;
            seen = candidate;
        }
        return seen == actor;
    }

    private void SelectTarget()
    {
        AITrackedTarget best = null;
        float bestScore = float.NegativeInfinity;
        AITrackedTarget bestCloseVisible = null;
        float bestCloseVisibleScore = float.NegativeInfinity;
        const float closeRange = 6f;
        _selectionTracks.Clear();
        foreach (AITrackedTarget own in _tracks.Values)
        {
            if (own.Visible || !_signalTracks.TryGetValue(own.Actor, out AITrackedTarget signal) ||
                GameplaySimulation.UnscaledTime(_self) >= signal.SignalExpiresAt)
            {
                _selectionTracks.Add(own);
            }
        }
        foreach (AITrackedTarget signal in _signalTracks.Values)
        {
            if (!_tracks.TryGetValue(signal.Actor, out AITrackedTarget own) || !own.Visible)
            {
                _selectionTracks.Add(signal);
            }
        }
        foreach (AITrackedTarget track in _selectionTracks)
        {
            if (!CanConsiderAsTarget(track.Actor) || track.Confidence <= 0f ||
                track.IsSignalOnly && GameplaySimulation.UnscaledTime(_self) >= track.SignalExpiresAt)
            {
                continue;
            }
            Vector3 direction = track.LastKnownPosition - _transform.position;
            float distanceScore = 1f - Mathf.Clamp01(direction.magnitude / _profile.SightRange);
            float angleScore = 1f - Vector3.Angle(_transform.forward, direction) / 180f;
            float score = distanceScore * _profile.DistanceWeight +
                angleScore * _profile.AngleWeight +
                track.ThreatScore * _profile.ThreatWeight +
                track.Vulnerability * _profile.VulnerabilityWeight +
                (track == CurrentTarget ? _profile.StickyTargetWeight : 0f);
            score *= Mathf.Lerp(0.2f, 1f, track.Confidence);
            if (track.Visible)
            {
                score += 0.3f;
            }
            if (score > bestScore)
            {
                bestScore = score;
                best = track;
            }
            if (track.Visible && track.Distance <= closeRange &&
                score > bestCloseVisibleScore)
            {
                bestCloseVisibleScore = score;
                bestCloseVisible = track;
            }
        }
        bool closeThreatTakesPriority = bestCloseVisible != null &&
            (best == null || !best.Visible ||
             best.Distance - bestCloseVisible.Distance >= 4f);
        CurrentTarget = closeThreatTakesPriority
            ? bestCloseVisible
            : best;
    }

    private void DecayTracks()
    {
        _expiredActors.Clear();
        foreach (AITrackedTarget track in _signalTracks.Values)
        {
            if (!CanConsiderAsTarget(track.Actor) || GameplaySimulation.UnscaledTime(_self) >= track.SignalExpiresAt)
            {
                track.Confidence = 0f;
                _expiredActors.Add(track.Actor);
            }
        }
        for (int i = 0; i < _expiredActors.Count; i++)
        {
            _signalTracks.Remove(_expiredActors[i]);
        }
        _damagePressure = Mathf.MoveTowards(
            _damagePressure,
            0f,
            GameplaySimulation.DeltaTime(_self) * 0.22f);
        _expiredActors.Clear();
        foreach (AITrackedTarget track in _tracks.Values)
        {
            if (!CanConsiderAsTarget(track.Actor))
            {
                track.Confidence = 0f;
                _expiredActors.Add(track.Actor);
                continue;
            }
            if (track.Visible)
            {
                continue;
            }
            float age = GameplaySimulation.Time(_self) - track.LastSeenTime;
            track.Confidence = Mathf.Min(
                track.Confidence,
                1f - Mathf.Clamp01(age / Mathf.Max(0.1f, _profile.MemoryDuration)));
            if (track.Confidence <= 0f)
            {
                _expiredActors.Add(track.Actor);
                continue;
            }
            track.UncertaintyRadius = Mathf.Lerp(0f, 7f, 1f - track.Confidence);
            track.ThreatScore = Mathf.MoveTowards(track.ThreatScore, 0f, GameplaySimulation.DeltaTime(_self) * 0.12f);
        }
        for (int i = 0; i < _expiredActors.Count; i++)
        {
            _tracks.Remove(_expiredActors[i]);
        }
        if (CurrentTarget != null && CurrentTarget.Confidence <= 0f)
        {
            CurrentTarget = null;
        }
        if (CurrentTarget != null && !CanConsiderAsTarget(CurrentTarget.Actor))
        {
            CurrentTarget = null;
        }
    }

    private void HandleDamageResolved(DamageResult result)
    {
        if (result == null || result.Target != _self || !result.WasApplied)
        {
            return;
        }
        CharacterHealth attacker = result.Instigator
            ? result.Instigator.GetComponent<CharacterHealth>()
            : null;
        _lastDamageTime = GameplaySimulation.Time(_self);
        _damagePressure = Mathf.Clamp01(
            _damagePressure + result.AppliedDamage / Mathf.Max(1f, _self.MaxHealth));
        if (CanConsiderAsTarget(attacker))
        {
            if (!_tracks.TryGetValue(attacker, out AITrackedTarget track))
            {
                track = new AITrackedTarget { Actor = attacker };
                _tracks.Add(attacker, track);
            }
            float attackerDistance = Vector3.Distance(
                _transform.position, attacker.transform.position);
            AIBodyPointMask visiblePoints = CheckVisiblePointsWithinAwareness(
                attacker, attackerDistance);
            bool wasVisible = track.Visible;
            track.IsSignalOnly = false;
            track.Visible = visiblePoints != AIBodyPointMask.None;
            track.VisiblePoints = visiblePoints;
            if (track.Visible)
            {
                if (!wasVisible)
                {
                    track.VisibleSince = GameplaySimulation.Time(_self);
                }
                track.LastKnownPosition = attacker.transform.position;
                track.Confidence = 1f;
                track.UncertaintyRadius = 0f;
            }
            else
            {
                Vector3 incoming = result.HitDirection;
                incoming.y = 0f;
                if (incoming.sqrMagnitude > 0.01f)
                {
                    float estimatedDistance = result.HitDistance > 0f
                        ? Mathf.Round(result.HitDistance / 10f) * 10f
                        : 12f;
                    Vector3 side = Vector3.Cross(Vector3.up, incoming.normalized);
                    track.LastKnownPosition = _transform.position -
                        incoming.normalized * Mathf.Clamp(
                            estimatedDistance + UnityEngine.Random.Range(-4f, 4f),
                            4f,
                            _profile.SightRange) +
                        side * UnityEngine.Random.Range(-3f, 3f);
                }
                else
                {
                    track.LastKnownPosition = _transform.position -
                        _transform.forward * 8f;
                }
                track.Confidence = Mathf.Max(track.Confidence, 0.65f);
                track.UncertaintyRadius = Mathf.Max(track.UncertaintyRadius, 3f);
                track.LastKnownVelocity = Vector3.zero;
            }
            track.Distance = Vector3.Distance(
                _transform.position, track.LastKnownPosition);
            track.LastSeenTime = track.Visible
                ? GameplaySimulation.Time(_self)
                : GameplaySimulation.Time(_self) -
                    (1f - track.Confidence) * _profile.MemoryDuration;
            track.ThreatScore = Mathf.Clamp01(
                track.ThreatScore + result.AppliedDamage / Mathf.Max(1f, _self.MaxHealth));
            CurrentTarget = track;
        }
        else
        {
            _noisePosition = result.HitPoint - result.HitDirection * 4f;
            _noiseTime = GameplaySimulation.Time(_self);
        }
    }

    private void HandleThrowableObserved(AIThrowableObservation observation)
    {
        if (!observation.Source || !GameplaySimulation.SameWorld(observation.Source, _self) ||
            observation.Source.IsChildOf(_transform))
        {
            return;
        }

        Vector3 origin = _transform.position + Vector3.up * 1.35f;
        Vector3 direction = observation.Position - origin;
        float distance = direction.magnitude;
        if (distance <= 0.01f || distance > _profile.SightRange ||
            Vector3.Angle(_transform.forward, direction) > _profile.FovDegrees * 0.5f)
        {
            return;
        }

        int count = GameplaySimulationPhysics.RaycastNonAlloc(_self, origin,
            direction / distance, _hits, distance, _sightMask, QueryTriggerInteraction.Collide);
        float nearest = float.PositiveInfinity;
        for (int index = 0; index < count; index++)
        {
            RaycastHit hit = _hits[index];
            if (!hit.collider || hit.transform.IsChildOf(_transform) || hit.distance >= nearest)
            {
                continue;
            }
            nearest = hit.distance;
            if (hit.transform != observation.Source && !hit.transform.IsChildOf(observation.Source))
            {
                return;
            }
        }

        _visibleThrowablePosition = observation.Position;
        _visibleThrowableType = observation.EffectType;
        _visibleThrowableTime = GameplaySimulation.Time(_self);
        _noisePosition = observation.Position;
        _noiseTime = _visibleThrowableTime;
    }
    private void HandleNoise(AINoise noise)
    {
        if (noise.Source && !GameplaySimulation.SameWorld(noise.Source, _self))
        {
            return;
        }
        if (noise.Source && noise.Source.IsChildOf(_transform))
        {
            return;
        }

        CharacterHealth sourceActor = noise.Source
            ? noise.Source.GetComponentInParent<CharacterHealth>()
            : null;
        if (sourceActor && !CanConsiderAsTarget(sourceActor))
        {
            return;
        }

        float distance = Vector3.Distance(_transform.position, noise.Position);
        if (distance > Mathf.Min(_profile.HearingRadius, noise.Radius))
        {
            return;
        }
        float hearingFraction = distance /
            Mathf.Max(0.1f, Mathf.Min(_profile.HearingRadius, noise.Radius));
        Vector2 error = UnityEngine.Random.insideUnitCircle *
            noise.Uncertainty * Mathf.Lerp(0.45f, 1.35f, hearingFraction);
        _noisePosition = noise.Position + new Vector3(error.x, 0f, error.y);
        _noiseTime = GameplaySimulation.Time(_self);

        if (!noise.Source)
        {
            return;
        }

        if (!CanConsiderAsTarget(sourceActor))
        {
            return;
        }

        if (!_tracks.TryGetValue(sourceActor, out AITrackedTarget track))
        {
            track = new AITrackedTarget { Actor = sourceActor };
            _tracks.Add(sourceActor, track);
        }

        if (track.Visible)
        {
            return;
        }

        float confidence = _profile.Difficulty == AIDifficulty.Hard
            ? 0.68f
            : _profile.Difficulty == AIDifficulty.Normal ? 0.52f : 0.38f;
        if (track.Confidence > confidence &&
            GameplaySimulation.Time(_self) - track.LastSeenTime < 1f)
        {
            return;
        }
        track.Visible = false;
        track.IsSignalOnly = false;
        track.VisiblePoints = AIBodyPointMask.None;
        track.LastKnownPosition = _noisePosition;
        track.LastKnownVelocity = Vector3.zero;
        track.Distance = distance;
        track.Confidence = Mathf.Max(track.Confidence, confidence);
        track.UncertaintyRadius = Mathf.Max(1f, noise.Uncertainty);
        track.LastSeenTime = GameplaySimulation.Time(_self) - (1f - track.Confidence) * _profile.MemoryDuration;
    }

    private static bool IsReloadAction(WeaponActionType actionType)
    {
        return actionType == WeaponActionType.Reload ||
            actionType == WeaponActionType.EmptyReload ||
            actionType == WeaponActionType.PerRoundStart ||
            actionType == WeaponActionType.PerRoundInsert ||
            actionType == WeaponActionType.PerRoundEnd;
    }

    private float GetCloseAwarenessRange()
    {
        return _profile.Difficulty == AIDifficulty.Hard
            ? 12f
            : _profile.Difficulty == AIDifficulty.Normal ? 10f : 8f;
    }
}
