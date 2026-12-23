using UnityEngine;
using UnityEngine.AI;

public enum AIBehaviorId
{
    Patrol = 0,
    Investigate = 1,
    Engage = 2,
    TakeCover = 3,
    Reposition = 4,
    Retreat = 5
}

public enum AIMobilityIntent
{
    None = 0,
    JumpVault = 1,
    Slide = 2
}

public enum AICombatTactic
{
    None = 0,
    HoldAngle = 1,
    Advance = 2,
    ShortStrafe = 3,
    Flank = 4,
    CoverHidden = 5,
    CoverPeek = 6,
    Suppress = 7,
    Withdraw = 8
}

public struct AIIntent
{
    public AIBehaviorId Behavior;
    public AICombatTactic CombatTactic;
    public Vector3 MoveDestination;
    public bool HasMoveDestination;
    public bool Sprint;
    public bool Crouch;
    public bool Aim;
    public bool Fire;
    public bool Reload;
    public bool SwitchWeapon;
    public bool Melee;
    public bool ProtectedByCover;
    public bool AllowMovingFire;
    public float CombatPressure;
    public AIMobilityIntent Mobility;
    public AITrackedTarget Target;
    public bool HasLookPosition;
    public Vector3 LookPosition;
}

public sealed class AIBehaviors
{
    private AIBehaviorId _behavior = AIBehaviorId.Patrol;
    private AICombatTactic _tactic;
    private AITrackedTarget _target;
    private Vector3 _lockedDestination;
    private float _tacticEndTime;
    private int _tacticSequence;
    private int _strafeSign = 1;
    private NavMeshPath _lateralPath;
    private AITrackedTarget _searchTarget;
    private int _searchStep = int.MinValue;
    private Vector3 _searchBasePosition;
    private Vector3 _searchPoint;

    public void Reset()
    {
        _behavior = AIBehaviorId.Patrol;
        _tactic = AICombatTactic.None;
        _target = null;
        _lockedDestination = Vector3.zero;
        _tacticEndTime = 0f;
        _tacticSequence = 0;
        _strafeSign = 1;
        _searchTarget = null;
        _searchStep = int.MinValue;
        _searchBasePosition = Vector3.zero;
        _searchPoint = Vector3.zero;
    }

    public AIIntent Build(
        AIBehaviorId behavior,
        AIWorldModel world,
        Transform owner,
        AIDifficultyProfile profile,
        Vector3 patrolPoint,
        Vector3 coverPoint,
        Vector3 coverPeekPoint,
        bool hasCover,
        int targetSlot,
        WeaponDefinitionSO weapon)
    {
        AITrackedTarget target = world.CurrentTarget;
        if (behavior != _behavior || target != _target)
        {
            EnterBehavior(behavior, target, owner, profile);
        }

        AIIntent intent = new AIIntent
        {
            Behavior = behavior,
            CombatTactic = _tactic,
            Target = target,
            CombatPressure = world.RecentDamagePressure
        };

        switch (behavior)
        {
            case AIBehaviorId.Patrol:
                intent.HasMoveDestination = true;
                intent.MoveDestination = patrolPoint;
                return intent;
            case AIBehaviorId.Investigate:
                return BuildInvestigate(intent, world, owner, profile);
            case AIBehaviorId.Engage:
                return BuildEngage(intent, owner, profile, targetSlot, weapon);
            case AIBehaviorId.TakeCover:
                return BuildTakeCover(
                    intent,
                    owner,
                    profile,
                    coverPoint,
                    coverPeekPoint,
                    hasCover);
            case AIBehaviorId.Reposition:
                return BuildReposition(intent, owner, profile, targetSlot, weapon);
            case AIBehaviorId.Retreat:
                return BuildRetreat(intent, owner, profile, coverPoint, hasCover);
            default:
                return intent;
        }
    }

    private AIIntent BuildInvestigate(
        AIIntent intent,
        AIWorldModel world,
        Transform owner,
        AIDifficultyProfile profile)
    {
        AITrackedTarget target = intent.Target;
        bool canSuppress = target != null && !target.Visible && !target.IsSignalOnly &&
            target.Confidence >= 0.55f &&
            Time.time - target.LastSeenTime <= profile.SuppressionMemory;
        if (canSuppress)
        {
            if (_tactic != AICombatTactic.Suppress)
            {
                EnterTactic(AICombatTactic.Suppress, owner, profile);
            }
            if (Time.time < _tacticEndTime)
            {
                intent.CombatTactic = _tactic;
                intent.Aim = true;
                intent.Fire = target.Confidence >= 0.7f;
                return intent;
            }
        }

        if (_tactic != AICombatTactic.Advance)
        {
            EnterTactic(AICombatTactic.Advance, owner, profile);
        }
        Vector3 destination = target != null
            ? target.LastKnownPosition
            : world.SuspiciousPosition;
        if (target != null && !target.Visible &&
            target.UncertaintyRadius > 0.5f)
        {
            destination = BuildSearchPoint(owner, target);
        }
        intent.CombatTactic = AICombatTactic.Advance;
        intent.HasMoveDestination = true;
        intent.MoveDestination = destination;
        float distance = Vector3.Distance(owner.position, destination);
        if (distance <= 3f)
        {
            intent.HasLookPosition = true;
            intent.LookPosition = destination + Vector3.up * 1.15f;
        }
        intent.Sprint = distance > 8f &&
            (target == null || target.Confidence < 0.7f);
        return intent;
    }

    private AIIntent BuildEngage(
        AIIntent intent,
        Transform owner,
        AIDifficultyProfile profile,
        int targetSlot,
        WeaponDefinitionSO weapon)
    {
        AITrackedTarget target = intent.Target;
        if (target == null)
        {
            return intent;
        }

        float rangeError = target.Distance - profile.PreferredRange;
        if (rangeError > profile.RangeBand)
        {
            EnterAdvanceIfNeeded(owner, target, profile);
            intent.CombatTactic = AICombatTactic.Advance;
            intent.HasMoveDestination = true;
            intent.MoveDestination = _lockedDestination;
            bool canShoot = target.Visible && weapon &&
                target.Distance <= weapon.Damage.MaximumHitRange;
            intent.Sprint = !canShoot && target.Distance >
                profile.PreferredRange + profile.RangeBand * 3f;
            ApplyMovingFire(ref intent, profile, target, !intent.Sprint);
            return intent;
        }

        if (_tactic == AICombatTactic.ShortStrafe && Time.time >= _tacticEndTime)
        {
            EnterTactic(AICombatTactic.HoldAngle, owner, profile);
        }
        else if (_tactic == AICombatTactic.Advance ||
            _tactic == AICombatTactic.None ||
            _tactic == AICombatTactic.HoldAngle && Time.time >= _tacticEndTime)
        {
            SelectEngageTactic(owner, target, profile, targetSlot, intent.CombatPressure);
        }
        intent.CombatTactic = _tactic;
        if (_tactic == AICombatTactic.ShortStrafe)
        {
            intent.HasMoveDestination = true;
            intent.MoveDestination = _lockedDestination;
            intent.Aim = target.Visible;
            ApplyMovingFire(ref intent, profile, target, true);
            return intent;
        }

        intent.Aim = target.Visible;
        intent.Fire = target.Visible &&
            Time.time - target.VisibleSince >= profile.GetReactionTime(target.Distance);
        return intent;
    }

    private AIIntent BuildTakeCover(
        AIIntent intent,
        Transform owner,
        AIDifficultyProfile profile,
        Vector3 coverPoint,
        Vector3 coverPeekPoint,
        bool hasCover)
    {
        if (!hasCover)
        {
            return intent;
        }

        if (Vector3.Distance(owner.position, coverPoint) > 1.2f &&
            _tactic != AICombatTactic.CoverPeek)
        {
            intent.CombatTactic = AICombatTactic.Withdraw;
            intent.HasMoveDestination = true;
            intent.MoveDestination = coverPoint;
            float coverDistance = Vector3.Distance(owner.position, coverPoint);
            bool controlledWithdrawal = coverDistance <= 12f &&
                intent.Target != null && intent.Target.Visible;
            intent.Sprint = !controlledWithdrawal;
            if (controlledWithdrawal)
            {
                ApplyMovingFire(ref intent, profile, intent.Target, true);
            }
            return intent;
        }

        if (_tactic != AICombatTactic.CoverHidden &&
            _tactic != AICombatTactic.CoverPeek)
        {
            EnterTactic(AICombatTactic.CoverHidden, owner, profile);
        }
        else if (Time.time >= _tacticEndTime)
        {
            AICombatTactic next = _tactic == AICombatTactic.CoverHidden
                ? AICombatTactic.CoverPeek
                : AICombatTactic.CoverHidden;
            EnterTactic(next, owner, profile);
        }

        bool peeking = _tactic == AICombatTactic.CoverPeek;
        Vector3 stancePoint = peeking ? coverPeekPoint : coverPoint;
        intent.CombatTactic = _tactic;
        intent.Crouch = !peeking;
        intent.ProtectedByCover = !peeking;
        if (Vector3.Distance(owner.position, stancePoint) > 0.32f)
        {
            intent.HasMoveDestination = true;
            intent.MoveDestination = stancePoint;
            if (peeking)
            {
                ApplyMovingFire(ref intent, profile, intent.Target, true);
            }
            return intent;
        }

        AITrackedTarget target = intent.Target;
        intent.Aim = peeking && target != null && target.Visible;
        intent.Fire = peeking && target != null && target.Visible &&
            Time.time - target.VisibleSince >= profile.GetReactionTime(target.Distance);
        return intent;
    }

    private AIIntent BuildReposition(
        AIIntent intent,
        Transform owner,
        AIDifficultyProfile profile,
        int targetSlot,
        WeaponDefinitionSO weapon)
    {
        AITrackedTarget target = intent.Target;
        if (target == null)
        {
            return intent;
        }

        if (_tactic != AICombatTactic.Flank &&
            _tactic != AICombatTactic.HoldAngle)
        {
            EnterFlank(owner, target, profile, targetSlot);
        }
        else if (Time.time >= _tacticEndTime)
        {
            if (_tactic == AICombatTactic.Flank)
            {
                EnterTactic(AICombatTactic.HoldAngle, owner, profile);
            }
            else
            {
                EnterFlank(owner, target, profile, targetSlot);
            }
        }

        intent.CombatTactic = _tactic;
        if (_tactic == AICombatTactic.Flank)
        {
            intent.HasMoveDestination = true;
            intent.MoveDestination = _lockedDestination;
            bool canShoot = target.Visible && weapon &&
                target.Distance <= weapon.Damage.MaximumHitRange;
            intent.Sprint = !canShoot && target.Distance >
                profile.PreferredRange + profile.RangeBand * 2f &&
                intent.CombatPressure < 0.15f;
            if (!intent.Sprint)
            {
                ApplyMovingFire(ref intent, profile, target, true);
            }
            return intent;
        }

        intent.Aim = target.Visible;
        intent.Fire = target.Visible &&
            Time.time - target.VisibleSince >= profile.GetReactionTime(target.Distance);
        intent.Crouch = _tactic == AICombatTactic.HoldAngle;
        return intent;
    }

    private AIIntent BuildRetreat(
        AIIntent intent,
        Transform owner,
        AIDifficultyProfile profile,
        Vector3 coverPoint,
        bool hasCover)
    {
        intent.CombatTactic = AICombatTactic.Withdraw;
        if (hasCover && Vector3.Distance(owner.position, coverPoint) > 1.1f)
        {
            intent.HasMoveDestination = true;
            intent.MoveDestination = coverPoint;
            float coverDistance = Vector3.Distance(owner.position, coverPoint);
            bool canFightBack = intent.Target != null &&
                intent.Target.Visible && coverDistance <= 12f;
            intent.Sprint = !canFightBack;
            if (canFightBack)
            {
                ApplyMovingFire(ref intent, profile, intent.Target, true);
            }
        }
        else
        {
            AITrackedTarget target = intent.Target;
            intent.ProtectedByCover = hasCover &&
                (target == null || !target.Visible);
            intent.Crouch = intent.ProtectedByCover;
            intent.Aim = target != null && target.Visible;
            intent.Fire = intent.Aim &&
                Time.time - target.VisibleSince >= profile.GetReactionTime(target.Distance);
        }
        return intent;
    }

    private static void ApplyMovingFire(
        ref AIIntent intent,
        AIDifficultyProfile profile,
        AITrackedTarget target,
        bool allowed)
    {
        if (!allowed || target == null || !target.Visible ||
            Time.time - target.VisibleSince < profile.GetReactionTime(target.Distance))
        {
            return;
        }

        intent.AllowMovingFire = true;
        intent.Aim = true;
        intent.Fire = true;
    }

    private void EnterBehavior(
        AIBehaviorId behavior,
        AITrackedTarget target,
        Transform owner,
        AIDifficultyProfile profile)
    {
        _behavior = behavior;
        _target = target;
        _tacticSequence++;
        AICombatTactic tactic = behavior == AIBehaviorId.Retreat
            ? AICombatTactic.Withdraw
            : AICombatTactic.None;
        EnterTactic(tactic, owner, profile);
    }

    private void EnterAdvanceIfNeeded(
        Transform owner,
        AITrackedTarget target,
        AIDifficultyProfile profile)
    {
        if (_tactic == AICombatTactic.Advance && Time.time < _tacticEndTime)
        {
            return;
        }
        EnterTactic(AICombatTactic.Advance, owner, profile);
        _lockedDestination = target.LastKnownPosition;
    }

    private void SelectEngageTactic(
        Transform owner,
        AITrackedTarget target,
        AIDifficultyProfile profile,
        int targetSlot,
        float combatPressure)
    {
        float strafeChance = profile.Difficulty == AIDifficulty.Easy
            ? 0.08f
            : profile.Difficulty == AIDifficulty.Normal ? 0.16f : 0.24f;
        float targetMotion = Mathf.Clamp01(
            Vector3.ProjectOnPlane(target.LastKnownVelocity, Vector3.up).magnitude / 5f);
        strafeChance += target.ThreatScore *
            (profile.Difficulty == AIDifficulty.Hard ? 0.24f : 0.12f);
        strafeChance += combatPressure *
            (profile.Difficulty == AIDifficulty.Hard ? 0.3f : 0.18f);
        strafeChance += targetMotion *
            (profile.Difficulty == AIDifficulty.Hard ? 0.12f : 0.05f);
        strafeChance = Mathf.Clamp(strafeChance, 0.04f, 0.72f);
        float choice = Hash01(owner.GetInstanceID(), _tacticSequence + 47);
        _tacticSequence++;
        if (choice >= strafeChance)
        {
            EnterTactic(AICombatTactic.HoldAngle, owner, profile);
            return;
        }

        EnterTactic(AICombatTactic.ShortStrafe, owner, profile);
        if (!BuildLateralDestination(owner, target, profile, targetSlot, 2.2f))
        {
            EnterTactic(AICombatTactic.HoldAngle, owner, profile);
        }
    }

    private void EnterFlank(
        Transform owner,
        AITrackedTarget target,
        AIDifficultyProfile profile,
        int targetSlot)
    {
        EnterTactic(AICombatTactic.Flank, owner, profile);
        float distance = profile.Difficulty == AIDifficulty.Hard
            ? 7f
            : profile.Difficulty == AIDifficulty.Normal ? 4.5f : 2.5f;
        if (!BuildLateralDestination(owner, target, profile, targetSlot, distance))
        {
            EnterTactic(AICombatTactic.HoldAngle, owner, profile);
        }
    }

    private bool BuildLateralDestination(
        Transform owner,
        AITrackedTarget target,
        AIDifficultyProfile profile,
        int targetSlot,
        float lateralDistance)
    {
        if (!NavMesh.SamplePosition(
            owner.position, out NavMeshHit origin, 1.2f, NavMesh.AllAreas))
        {
            return false;
        }
        if (_lateralPath == null)
        {
            _lateralPath = new NavMeshPath();
        }
        Vector3 away = owner.position - target.LastKnownPosition;
        away.y = 0f;
        away = away.sqrMagnitude > 0.01f ? away.normalized : -owner.forward;
        Vector3 side = Vector3.Cross(Vector3.up, away);
        float slotOffset = (targetSlot % 3 - 1) * 1.4f;
        float rangeError = target.Distance - profile.PreferredRange;
        int preferredSign = -_strafeSign;
        for (int choice = 0; choice < 2; choice++)
        {
            int sign = choice == 0 ? preferredSign : -preferredSign;
            Vector3 raw = owner.position +
                side * (sign * lateralDistance * profile.StrafeScale + slotOffset) -
                away * Mathf.Clamp(rangeError, -4f, 4f);
            if (profile.Difficulty == AIDifficulty.Hard)
            {
                raw += Vector3.ProjectOnPlane(
                    target.LastKnownVelocity, Vector3.up) * 0.25f;
            }
            if (!NavMesh.SamplePosition(
                raw, out NavMeshHit destination, 1.5f, NavMesh.AllAreas) ||
                Vector3.SqrMagnitude(destination.position - origin.position) < 1f ||
                !NavMesh.CalculatePath(
                    origin.position,
                    destination.position,
                    NavMesh.AllAreas,
                    _lateralPath) ||
                _lateralPath.status != NavMeshPathStatus.PathComplete)
            {
                continue;
            }

            _strafeSign = sign;
            _lockedDestination = destination.position;
            return true;
        }

        return false;
    }

    private void EnterTactic(
        AICombatTactic tactic,
        Transform owner,
        AIDifficultyProfile profile)
    {
        _tactic = tactic;
        float duration;
        switch (tactic)
        {
            case AICombatTactic.HoldAngle:
                duration = StableRange(
                    owner,
                    _tacticSequence + 11,
                    profile.CombatHoldMin,
                    profile.CombatHoldMax);
                break;
            case AICombatTactic.ShortStrafe:
                duration = profile.ShortStrafeDuration;
                break;
            case AICombatTactic.Flank:
                duration = profile.FlankMoveDuration;
                break;
            case AICombatTactic.CoverHidden:
                duration = profile.CoverHideDuration;
                break;
            case AICombatTactic.CoverPeek:
                duration = profile.CoverPeekDuration;
                break;
            case AICombatTactic.Suppress:
                duration = profile.SuppressionMemory;
                break;
            case AICombatTactic.Advance:
                duration = 1.25f;
                break;
            default:
                duration = 0f;
                break;
        }
        _tacticEndTime = Time.time + duration;
    }

    private Vector3 BuildSearchPoint(Transform owner, AITrackedTarget target)
    {
        int searchStep = Mathf.FloorToInt(Time.time / 1.6f);
        if (_searchTarget == target && _searchStep == searchStep &&
            Vector3.SqrMagnitude(_searchBasePosition - target.LastKnownPosition) < 0.25f)
        {
            return _searchPoint;
        }

        _searchTarget = target;
        _searchStep = searchStep;
        _searchBasePosition = target.LastKnownPosition;
        _searchPoint = owner.position;
        if (!NavMesh.SamplePosition(
            owner.position, out NavMeshHit start, 1.5f, NavMesh.AllAreas))
        {
            return _searchPoint;
        }
        if (_lateralPath == null)
        {
            _lateralPath = new NavMeshPath();
        }

        Vector3 approach = target.LastKnownPosition - owner.position;
        approach.y = 0f;
        if (approach.sqrMagnitude < 0.01f)
        {
            approach = owner.forward;
        }

        for (int attempt = 0; attempt < 6; attempt++)
        {
            int salt = searchStep * 23 + attempt * 37;
            float angle = Mathf.Lerp(
                -110f, 110f, Hash01(owner.GetInstanceID(), salt + 73));
            float radius = target.UncertaintyRadius * Mathf.Lerp(
                0.35f, 1f, Hash01(owner.GetInstanceID(), salt + 137));
            Vector3 direction = Quaternion.Euler(0f, angle, 0f) * approach.normalized;
            Vector3 raw = target.LastKnownPosition + direction * radius;
            if (TryGetSearchDestination(start.position, raw, out _searchPoint))
            {
                return _searchPoint;
            }
        }

        if (TryGetSearchDestination(
            start.position, target.LastKnownPosition, out _searchPoint))
        {
            return _searchPoint;
        }

        for (int step = 3; step >= 1; step--)
        {
            Vector3 raw = Vector3.Lerp(
                owner.position, target.LastKnownPosition, step * 0.25f);
            if (TryGetSearchDestination(start.position, raw, out _searchPoint))
            {
                return _searchPoint;
            }
        }

        _searchPoint = owner.position;
        return _searchPoint;
    }

    private bool TryGetSearchDestination(
        Vector3 start,
        Vector3 raw,
        out Vector3 destination)
    {
        destination = Vector3.zero;
        if (!NavMesh.SamplePosition(
            raw, out NavMeshHit sample, 1.25f, NavMesh.AllAreas) ||
            !NavMesh.CalculatePath(
                start, sample.position, NavMesh.AllAreas, _lateralPath) ||
            _lateralPath.status != NavMeshPathStatus.PathComplete)
        {
            return false;
        }

        destination = sample.position;
        return true;
    }

    private static float StableRange(
        Transform owner,
        int salt,
        float minimum,
        float maximum)
    {
        return Mathf.Lerp(minimum, maximum, Hash01(owner.GetInstanceID(), salt));
    }

    private static float Hash01(int value, int salt)
    {
        unchecked
        {
            uint hash = (uint)(value * 397) ^ (uint)(salt * 7919);
            hash ^= hash >> 16;
            hash *= 2246822519u;
            hash ^= hash >> 13;
            return (hash & 0x00ffffffu) / 16777215f;
        }
    }
}
