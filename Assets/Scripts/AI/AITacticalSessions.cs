using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum AITacticalRole
{
    Entry = 0,
    Support = 1,
    Anchor = 2,
    Scout = 3,
    Lurker = 4
}

public enum AIBombRoundPlan
{
    Default = 0,
    Eco = 1,
    RushA = 2,
    RushB = 3,
    FakeA = 4,
    FakeB = 5
}

public static class AITacticalCoordinator
{
    private sealed class TeamPlan
    {
        public int Round;
        public AIBombRoundPlan Plan;
    }

    private static readonly Dictionary<int, TeamPlan> BombPlans =
        new Dictionary<int, TeamPlan>();

    public static AITacticalRole GetRole(int slot)
    {
        return (AITacticalRole)Mathf.Abs(slot % 5);
    }

    public static AIBombRoundPlan EnsureBombPlan(
        int team,
        int round,
        float economyRatio,
        bool attacker)
    {
        if (BombPlans.TryGetValue(team, out TeamPlan existing) &&
            existing.Round == round)
        {
            return existing.Plan;
        }

        AIBombRoundPlan plan = ChooseBombPlan(team, round, economyRatio, attacker);
        BombPlans[team] = new TeamPlan { Round = round, Plan = plan };
        return plan;
    }

    public static AIBombRoundPlan GetBombPlan(int team)
    {
        return BombPlans.TryGetValue(team, out TeamPlan plan)
            ? plan.Plan
            : AIBombRoundPlan.Default;
    }

    public static void ClearMatchPlans()
    {
        BombPlans.Clear();
    }

    private static AIBombRoundPlan ChooseBombPlan(
        int team,
        int round,
        float economyRatio,
        bool attacker)
    {
        if (economyRatio < 0.42f)
        {
            return AIBombRoundPlan.Eco;
        }
        if (!attacker)
        {
            return AIBombRoundPlan.Default;
        }

        uint hash = (uint)(team * 73856093 ^ round * 19349663 ^ 0x5f3759df);
        int roll = (int)(hash % 100u);
        if (roll < 16) return AIBombRoundPlan.RushA;
        if (roll < 32) return AIBombRoundPlan.RushB;
        if (roll < 44) return AIBombRoundPlan.FakeA;
        if (roll < 56) return AIBombRoundPlan.FakeB;
        return AIBombRoundPlan.Default;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        ClearMatchPlans();
    }
}

public abstract class AITacticalSessionBase : IAIModePatchSession
{
    protected readonly AIPlayerCtrl Ai;
    protected readonly AIModeContext Context;
    protected readonly AITacticalRole Role;

    private float _nextIntelShareTime;

    protected AITacticalSessionBase(AIPlayerCtrl ai, AIModeContext context)
    {
        Ai = ai;
        Context = context;
        Role = AITacticalCoordinator.GetRole(context != null ? context.Slot : 0);
    }

    public virtual void OnMatchStart() { }
    public virtual void OnRoundStart(int roundIndex) { }
    public virtual void OnRoundEnd(bool won) { }
    public virtual void OnTargetKilled(PlayerInfo victim) { }

    public virtual void Tick()
    {
        ShareTeamIntel();
    }

    public virtual void ModifyIntent(ref AIIntent intent)
    {
        ApplySquadSeparation(ref intent);
    }

    public abstract AIUtilityBias GetUtilityBias();
    public abstract bool TryGetObjective(out AIObjective objective);

    protected bool IsAlly(AIPlayerCtrl other)
    {
        return other && other != Ai && other.IsAlive && Context != null &&
            Context.AllyFilter != null && Context.AllyFilter(other);
    }

    protected AICombatStanding GetStanding()
    {
        return Context != null && Context.StandingProvider != null
            ? Context.StandingProvider(Ai)
            : default;
    }

    protected bool TryGetContextObjective(out AIObjective objective)
    {
        AIObjective? value = Context != null && Context.ObjectiveProvider != null
            ? Context.ObjectiveProvider(Ai)
            : null;
        objective = value.GetValueOrDefault();
        return value.HasValue;
    }

    protected static Vector3 SampleNavMesh(Vector3 position, float radius = 5f)
    {
        return NavMesh.SamplePosition(
            position,
            out NavMeshHit hit,
            radius,
            NavMesh.AllAreas)
            ? hit.position
            : position;
    }

    private void ShareTeamIntel()
    {
        if (Context == null || Context.AllyFilter == null ||
            Ai.Profile.IntelShareConfidence <= 0f ||
            Ai.Profile.IntelShareRange <= 0f ||
            Time.time < _nextIntelShareTime)
        {
            return;
        }

        _nextIntelShareTime = Time.time + Mathf.Max(
            0.2f,
            Ai.Profile.IntelShareInterval);
        IReadOnlyList<AIPlayerCtrl> active = AIPlayerCtrl.All;
        for (int i = 0; i < active.Count; i++)
        {
            AIPlayerCtrl ally = active[i];
            if (!IsAlly(ally))
            {
                continue;
            }

            float distance = Vector3.Distance(
                ally.transform.position,
                Ai.transform.position);
            float radioRange = Mathf.Min(
                Ai.Profile.IntelShareRange,
                ally.Profile.IntelShareRange);
            if (radioRange <= 0f || distance > radioRange)
            {
                continue;
            }

            float radioConfidence = Ai.Profile.IntelShareConfidence * Mathf.Lerp(
                1f,
                0.72f,
                Mathf.Clamp01(distance / radioRange));
            if (HasRecentTeamIntel(Ai, Ai.Target))
            {
                ally.ReceiveSharedTarget(Ai.Target, radioConfidence);
            }
            if (HasRecentTeamIntel(ally, ally.Target))
            {
                Ai.ReceiveSharedTarget(ally.Target, radioConfidence);
            }
        }
    }

    private static bool HasRecentTeamIntel(
        AIPlayerCtrl source,
        AITrackedTarget target)
    {
        if (!source || !source.IsAlive ||
            target == null || target.Confidence < 0.2f)
        {
            return false;
        }

        float memory = source.Profile.Difficulty == AIDifficulty.Hard
            ? 3f
            : source.Profile.Difficulty == AIDifficulty.Normal ? 1.8f : 0.8f;
        return Time.time - target.LastSeenTime <= memory;
    }

    private void ApplySquadSeparation(ref AIIntent intent)
    {
        if (!intent.HasMoveDestination || Context == null ||
            Context.AllyFilter == null || intent.Target != null ||
            intent.CombatTactic == AICombatTactic.ShortStrafe ||
            intent.CombatTactic == AICombatTactic.Flank ||
            intent.CombatTactic == AICombatTactic.CoverHidden ||
            intent.CombatTactic == AICombatTactic.CoverPeek ||
            intent.CombatTactic == AICombatTactic.Withdraw)
        {
            return;
        }

        float radius = Mathf.Max(2.5f, Ai.Profile.SquadSeparationRadius);
        Vector3 separation = Vector3.zero;
        IReadOnlyList<AIPlayerCtrl> active = AIPlayerCtrl.All;
        for (int i = 0; i < active.Count; i++)
        {
            AIPlayerCtrl ally = active[i];
            if (!IsAlly(ally))
            {
                continue;
            }

            Vector3 away = Ai.transform.position - ally.transform.position;
            away.y = 0f;
            float distance = away.magnitude;
            if (distance <= 0.05f || distance >= radius)
            {
                continue;
            }
            if (ally.Info &&
                ally.Info.TryGetComponent(out CharacterHealth health) &&
                health.IsDead)
            {
                continue;
            }
            separation += away.normalized * (1f - distance / radius);
        }

        if (separation.sqrMagnitude > 0.001f)
        {
            intent.MoveDestination += separation.normalized *
                Mathf.Max(1.5f, Ai.Profile.SquadSeparationWeight);
        }
    }
}

public sealed class SoloTacticalSession : AITacticalSessionBase
{
    private readonly CharacterHealth _health;

    public SoloTacticalSession(AIPlayerCtrl ai, AIModeContext context)
        : base(ai, context)
    {
        if (ai.Info)
        {
            ai.Info.TryGetComponent(out _health);
        }
    }

    public override AIUtilityBias GetUtilityBias()
    {
        AICombatStanding standing = GetStanding();
        float kd = standing.Kills / Mathf.Max(1f, standing.Deaths);
        int deficit = standing.LeaderKills - standing.Kills;
        float healthRatio = _health
            ? _health.CurrentHealth / Mathf.Max(1f, _health.MaxHealth)
            : 1f;
        AIDifficulty difficulty = Ai.Profile.Difficulty;

        AIUtilityBias bias = new AIUtilityBias
        {
            Engage = 0.08f,
            TakeCover = difficulty == AIDifficulty.Hard ? 0.18f : 0.12f,
            Reposition = difficulty == AIDifficulty.Easy ? 0.08f : 0.16f,
            Retreat = healthRatio < 0.45f
                ? difficulty == AIDifficulty.Hard ? 0.48f
                : difficulty == AIDifficulty.Normal ? 0.38f : 0.28f
                : 0.08f
        };
        if (standing.Kills + standing.Deaths >= 3 &&
            kd >= 1.8f && deficit <= 1)
        {
            bias.Engage -= difficulty == AIDifficulty.Easy ? 0.08f : 0.16f;
            bias.TakeCover += difficulty == AIDifficulty.Hard ? 0.17f : 0.1f;
            bias.Reposition += difficulty == AIDifficulty.Hard ? 0.2f : 0.12f;
        }
        else if (deficit >= 3 || standing.Deaths >= 3 && kd <= 0.65f)
        {
            bias.Engage += difficulty == AIDifficulty.Easy ? 0.18f : 0.12f;
            bias.Investigate = difficulty == AIDifficulty.Hard ? 0.2f : 0.12f;
            bias.Reposition += difficulty == AIDifficulty.Hard ? 0.16f : 0.08f;
        }
        return bias;
    }

    public override bool TryGetObjective(out AIObjective objective)
    {
        objective = default;
        return false;
    }
}

public sealed class TeamTacticalSession : AITacticalSessionBase
{
    private const float SearchArrivalRadius = 2f;
    private const float SearchPlanDuration = 10f;
    private const float SearchAnchorRefreshInterval = 0.75f;
    private const float SearchRetryInterval = 1.5f;
    private const float MaximumSearchFloorDifference = 1.8f;

    private readonly NavMeshPath _routePath;
    private readonly NavMeshPath _candidatePath;
    private AIObjective? _searchAnchor;
    private Vector3 _searchDestination;
    private Vector3 _supportDestination;
    private float _nextAnchorRefresh;
    private float _nextSearchAttempt;
    private float _searchPlanExpiresAt;
    private float _supportPlanExpiresAt;
    private float _supportCooldownUntil;
    private int _searchStep;
    private bool _hasSearchDestination;
    private bool _hasSupportDestination;

    public TeamTacticalSession(AIPlayerCtrl ai, AIModeContext context)
        : base(ai, context)
    {
        _routePath = new NavMeshPath();
        _candidatePath = new NavMeshPath();
    }

    public override void OnMatchStart()
    {
        ResetSearchPlan();
    }

    public override void OnRoundStart(int roundIndex)
    {
        ResetSearchPlan();
    }

    public override AIUtilityBias GetUtilityBias()
    {
        switch (Role)
        {
            case AITacticalRole.Entry:
                return new AIUtilityBias { Engage = 0.22f, Reposition = 0.2f };
            case AITacticalRole.Anchor:
                return new AIUtilityBias { TakeCover = 0.28f, Engage = 0.06f };
            case AITacticalRole.Lurker:
                return new AIUtilityBias
                {
                    Investigate = 0.18f,
                    Reposition = 0.24f,
                    Engage = 0.08f
                };
            default:
                return new AIUtilityBias { Engage = 0.1f, Reposition = 0.16f };
        }
    }

    public override void ModifyIntent(ref AIIntent intent)
    {
        if (!IsVerifiedRouteDestination(intent))
        {
            base.ModifyIntent(ref intent);
        }
    }

    public override bool TryGetObjective(out AIObjective objective)
    {
        if (Ai.Target != null)
        {
            objective = default;
            return false;
        }

        if (TryGetSupportObjective(out objective))
        {
            return true;
        }

        return TryGetIndependentSearchObjective(out objective);
    }

    private bool TryGetSupportObjective(out AIObjective objective)
    {
        objective = default;
        AIDifficulty difficulty = Ai.Profile.Difficulty;
        if (Role != AITacticalRole.Support &&
            (Role != AITacticalRole.Anchor || difficulty != AIDifficulty.Hard) ||
            Time.time < _supportCooldownUntil)
        {
            return false;
        }

        AIPlayerCtrl fightingAlly = FindFightingAlly();
        if (!fightingAlly || Vector3.Distance(
                Ai.transform.position, fightingAlly.transform.position) < 8f)
        {
            _hasSupportDestination = false;
            return false;
        }

        if (Time.time >= _supportPlanExpiresAt)
        {
            _supportPlanExpiresAt = Time.time + 1.5f;
            _hasSupportDestination = false;
            Vector3 approach = fightingAlly.Target.LastKnownPosition -
                fightingAlly.transform.position;
            approach.y = 0f;
            if (approach.sqrMagnitude < 0.25f)
            {
                approach = fightingAlly.transform.forward;
            }

            Vector3 side = Vector3.Cross(Vector3.up, approach.normalized);
            int sign = Role == AITacticalRole.Anchor ? 1 : -1;
            Vector3 desired = fightingAlly.transform.position +
                approach.normalized * 4f + side * sign * 5f;
            if (!TryFindReachableDestination(
                    Ai.transform.position, desired, 3f, out _supportDestination))
            {
                return false;
            }
            _hasSupportDestination = true;
        }

        if (!_hasSupportDestination ||
            AIPathNavigator.IsWithinArrivalTolerance(
                Ai.transform.position, _supportDestination, 3f))
        {
            if (_hasSupportDestination)
            {
                _hasSupportDestination = false;
                _supportCooldownUntil = Time.time + 4f;
            }
            return false;
        }

        objective = new AIObjective(
            _supportDestination,
            AIObjectiveKind.Regroup,
            3f,
            true);
        return true;
    }

    private bool TryGetIndependentSearchObjective(out AIObjective objective)
    {
        objective = default;
        if (Context == null || Context.SearchObjectiveProvider == null)
        {
            return false;
        }

        if (Time.time >= _nextAnchorRefresh)
        {
            _searchAnchor = Context.SearchObjectiveProvider(Ai);
            _nextAnchorRefresh = Time.time + SearchAnchorRefreshInterval;
        }
        if (!_searchAnchor.HasValue)
        {
            return false;
        }

        Vector3 origin = Ai.transform.position;
        bool arrived = _hasSearchDestination &&
            AIPathNavigator.IsWithinArrivalTolerance(
                origin, _searchDestination, SearchArrivalRadius);
        if (arrived)
        {
            _hasSearchDestination = false;
            _searchStep++;
        }

        if (_hasSearchDestination && Time.time < _searchPlanExpiresAt &&
            Vector3.Distance(_searchDestination, origin) < 45f)
        {
            objective = BuildSearchObjective(_searchDestination);
            return true;
        }

        if (Time.time < _nextSearchAttempt)
        {
            return false;
        }

        if (!TryPlanSearchDestination(
                origin, _searchAnchor.Value.Position, out _searchDestination))
        {
            _hasSearchDestination = false;
            _nextSearchAttempt = Time.time + SearchRetryInterval;
            return false;
        }

        _hasSearchDestination = true;
        _searchPlanExpiresAt = Time.time + SearchPlanDuration;
        objective = BuildSearchObjective(_searchDestination);
        return true;
    }

    private static AIObjective BuildSearchObjective(Vector3 destination)
    {
        return new AIObjective(
            destination, AIObjectiveKind.Search, SearchArrivalRadius, true);
    }

    private bool IsVerifiedRouteDestination(AIIntent intent)
    {
        if (!intent.HasMoveDestination || intent.Target != null)
        {
            return false;
        }

        return _hasSearchDestination &&
                Vector3.SqrMagnitude(intent.MoveDestination - _searchDestination) < 0.01f ||
            _hasSupportDestination &&
                Vector3.SqrMagnitude(intent.MoveDestination - _supportDestination) < 0.01f;
    }

    private bool TryPlanSearchDestination(
        Vector3 origin, Vector3 anchorPosition, out Vector3 destination)
    {
        destination = Vector3.zero;
        if (!NavMesh.SamplePosition(
                origin, out NavMeshHit start, 3f, NavMesh.AllAreas) ||
            !NavMesh.SamplePosition(
                anchorPosition, out NavMeshHit anchor, 2.5f, NavMesh.AllAreas) ||
            !NavMesh.CalculatePath(
                start.position, anchor.position, NavMesh.AllAreas, _routePath) ||
            _routePath.status == NavMeshPathStatus.PathInvalid)
        {
            return false;
        }

        Vector3[] corners = _routePath.corners;
        float routeLength = CalculateRouteLength(corners);
        if (_routePath.status == NavMeshPathStatus.PathPartial &&
            routeLength < 8f)
        {
            return false;
        }
        if (routeLength < 8f)
        {
            return TryPlanLocalSearch(start.position, anchor.position,
                out destination);
        }

        float stepLength = Ai.Profile.Difficulty == AIDifficulty.Hard
            ? 19f : Ai.Profile.Difficulty == AIDifficulty.Normal ? 15f : 11f;
        float distanceAlongRoute = Mathf.Min(routeLength, stepLength);
        if (!TryGetRoutePoint(corners, distanceAlongRoute,
                out Vector3 routePoint, out Vector3 routeDirection))
        {
            return false;
        }

        float laneWidth = GetLaneWidth() * (Ai.Profile.Difficulty ==
            AIDifficulty.Hard ? 1.25f : Ai.Profile.Difficulty ==
            AIDifficulty.Normal ? 1f : 0.7f);
        Vector3 side = Vector3.Cross(Vector3.up, routeDirection);
        if (Mathf.Abs(laneWidth) > 0.1f)
        {
            Vector3 wide = routePoint + side * laneWidth;
            if (TryFindReachableDestination(
                    start.position, wide, 2.5f, out destination))
            {
                return true;
            }

            Vector3 narrow = routePoint + side * laneWidth * 0.5f;
            if (TryFindReachableDestination(
                    start.position, narrow, 2.5f, out destination))
            {
                return true;
            }
        }

        return TryFindReachableDestination(
            start.position, routePoint, 1.5f, out destination);
    }

    private bool TryPlanLocalSearch(
        Vector3 origin, Vector3 anchor, out Vector3 destination)
    {
        int slot = Context != null ? Context.Slot : 0;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            float angle = Mathf.Repeat(
                slot * 137.5f + (_searchStep + attempt) * 101f,
                360f);
            float radius = 7f + (slot + attempt) % 3 * 2.5f;
            Vector3 raw = anchor +
                Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius;
            if (TryFindReachableDestination(
                    origin, raw, 2.5f, out destination))
            {
                return true;
            }
        }

        destination = Vector3.zero;
        return false;
    }

    private bool TryFindReachableDestination(
        Vector3 origin, Vector3 desired, float sampleRadius,
        out Vector3 destination)
    {
        destination = Vector3.zero;
        if (!NavMesh.SamplePosition(
                origin, out NavMeshHit start, 2f, NavMesh.AllAreas) ||
            !NavMesh.SamplePosition(
                desired, out NavMeshHit sampled, sampleRadius, NavMesh.AllAreas) ||
            Mathf.Abs(sampled.position.y - desired.y) >
                MaximumSearchFloorDifference ||
            Vector3.Distance(start.position, sampled.position) < 4f ||
            !NavMesh.CalculatePath(
                start.position, sampled.position, NavMesh.AllAreas, _candidatePath) ||
            _candidatePath.status != NavMeshPathStatus.PathComplete)
        {
            return false;
        }

        destination = sampled.position;
        return true;
    }

    private float GetLaneWidth()
    {
        int slot = Context != null ? Context.Slot : 0;
        float duplicateOffset = Mathf.Abs(slot / 5) % 3 * 1.5f;
        switch (Role)
        {
            case AITacticalRole.Support: return -3.5f - duplicateOffset;
            case AITacticalRole.Anchor: return 3.5f + duplicateOffset;
            case AITacticalRole.Scout: return -7f - duplicateOffset;
            case AITacticalRole.Lurker: return 7f + duplicateOffset;
            default: return duplicateOffset;
        }
    }

    private static float CalculateRouteLength(Vector3[] corners)
    {
        float length = 0f;
        for (int i = 1; i < corners.Length; i++)
        {
            length += Vector3.Distance(corners[i - 1], corners[i]);
        }
        return length;
    }

    private static bool TryGetRoutePoint(
        Vector3[] corners, float distance,
        out Vector3 point, out Vector3 direction)
    {
        point = Vector3.zero;
        direction = Vector3.forward;
        for (int i = 1; i < corners.Length; i++)
        {
            Vector3 segment = corners[i] - corners[i - 1];
            float length = segment.magnitude;
            if (length < 0.01f)
            {
                continue;
            }

            if (distance <= length || i == corners.Length - 1)
            {
                direction = segment / length;
                point = corners[i - 1] + direction * Mathf.Min(distance, length);
                return true;
            }
            distance -= length;
        }
        return false;
    }

    private void ResetSearchPlan()
    {
        _searchAnchor = null;
        _searchDestination = Vector3.zero;
        _supportDestination = Vector3.zero;
        _nextAnchorRefresh = 0f;
        _nextSearchAttempt = 0f;
        _searchPlanExpiresAt = 0f;
        _supportPlanExpiresAt = 0f;
        _supportCooldownUntil = 0f;
        _searchStep = 0;
        _hasSearchDestination = false;
        _hasSupportDestination = false;
    }

    private AIPlayerCtrl FindFightingAlly()
    {
        AIPlayerCtrl nearest = null;
        float nearestDistance = float.PositiveInfinity;
        float supportRange = Ai.Profile.Difficulty == AIDifficulty.Hard
            ? 24f : Ai.Profile.Difficulty == AIDifficulty.Normal ? 18f : 12f;
        if (Role == AITacticalRole.Anchor)
        {
            supportRange *= 0.75f;
        }
        float supportRangeSquared = supportRange * supportRange;
        IReadOnlyList<AIPlayerCtrl> active = AIPlayerCtrl.All;
        for (int i = 0; i < active.Count; i++)
        {
            AIPlayerCtrl ally = active[i];
            if (!IsAlly(ally) || ally.Target == null ||
                ally.Target.Confidence < 0.25f)
            {
                continue;
            }

            float memory = Ai.Profile.Difficulty == AIDifficulty.Hard
                ? 2.5f
                : Ai.Profile.Difficulty == AIDifficulty.Normal ? 1.2f : 0.45f;
            if (Time.time - ally.Target.LastSeenTime > memory)
            {
                continue;
            }

            float distance = Vector3.SqrMagnitude(
                ally.transform.position - Ai.transform.position);
            if (distance <= supportRangeSquared && distance < nearestDistance)
            {
                nearest = ally;
                nearestDistance = distance;
            }
        }
        return nearest;
    }
}

public sealed class BombTacticalSession : AITacticalSessionBase
{
    private const int PostPlantGuardCandidateCount = 30;
    private const float PostPlantGuardFailureRetryInterval = 0.6f;
    private const float BombEscortRadius = 4.5f;
    private const float DroppedBombGuardRadius = 6f;
    private const float DefusePathCacheDuration = 0.35f;
    private const float DefusePathOriginToleranceSquared = 1f;
    private const float DefusePathGoalToleranceSquared = 0.0625f;
    private const float EstimatedSprintSpeed = 5.5f;
    private const float GuardMinimumRadius = 4.5f;
    private const float GuardMaximumRadius = 11f;
    private const float GuardDamageInterruptDuration = 2.75f;
    private const float SiteAnchorSampleRadius = 2f;
    private const float SiteCandidateSampleRadius = 2.4f;
    private const float SiteMaximumVerticalOffset = 1.8f;
    private const float SiteObjectiveCacheDuration = 1.25f;
    private const float SiteObjectiveOriginToleranceSquared = 16f;
    private const float SiteObjectiveDesiredToleranceSquared = 0.0625f;

    private struct DefusePathCacheEntry
    {
        public Vector3 Origin;
        public Vector3 Goal;
        public float ExpiresAt;
        public float Length;
        public bool Reachable;
    }

    private struct DroppedBombReport
    {
        public int BombId;
        public Vector3 Position;
        public float ObservedAt;
    }

    private struct SiteObjectiveCacheEntry
    {
        public BombSite Site;
        public Vector3 Origin;
        public Vector3 Desired;
        public Vector3 Position;
        public float ExpiresAt;
        public bool IsFormation;
        public bool IsValid;
    }

    private static readonly Dictionary<int, DefusePathCacheEntry> DefusePathCache =
        new Dictionary<int, DefusePathCacheEntry>();
    private static readonly Dictionary<int, DroppedBombReport> DroppedBombReports =
        new Dictionary<int, DroppedBombReport>();

    private readonly bool _attacker;
    private readonly RaycastHit[] _guardHits = new RaycastHit[12];
    private readonly NavMeshPath _guardPath;
    private readonly NavMeshPath _sitePath;
    private int _roundIndex;
    private AIBombRoundPlan _plan;
    private Vector3 _postPlantGuardPosition;
    private Vector3 _guardBombPosition;
    private bool _hasPostPlantGuardPosition;
    private Vector3 _failedGuardBombPosition;
    private float _nextPostPlantGuardRetryTime;
    private Vector3 _knownDroppedBombPosition;
    private float _droppedBombKnownUntil = float.NegativeInfinity;
    private BombEntity _observedBomb;
    private Collider _observedBombCollider;
    private float _nextDroppedBombShareTime;
    private SiteObjectiveCacheEntry _attackSiteObjectiveCache;
    private SiteObjectiveCacheEntry _defenseSiteObjectiveCache;

    public BombTacticalSession(
        AIPlayerCtrl ai,
        AIModeContext context,
        bool attacker)
        : base(ai, context)
    {
        _attacker = attacker;
        _guardPath = new NavMeshPath();
        _sitePath = new NavMeshPath();
    }

    public override void OnMatchStart()
    {
        ClearSharedCaches();
        ClearSiteObjectiveCaches();
        RefreshPlan();
    }

    public override void OnRoundStart(int roundIndex)
    {
        _roundIndex = roundIndex;
        _hasPostPlantGuardPosition = false;
        _nextPostPlantGuardRetryTime = 0f;
        _droppedBombKnownUntil = float.NegativeInfinity;
        _nextDroppedBombShareTime = 0f;
        ClearSharedCaches();
        ClearSiteObjectiveCaches();
        RefreshPlan();
    }

    public override void OnRoundEnd(bool won)
    {
        _hasPostPlantGuardPosition = false;
        _nextPostPlantGuardRetryTime = 0f;
        _droppedBombKnownUntil = float.NegativeInfinity;
        ClearSharedCaches();
        ClearSiteObjectiveCaches();
    }

    public override void Tick()
    {
        base.Tick();
        PrioritizeBombInteractor();
    }

    public override AIUtilityBias GetUtilityBias()
    {
        BombEntity bomb = GetBomb();
        bool planted = bomb && bomb.State == BombEntityState.Planted;
        if (planted)
        {
            return _attacker
                ? new AIUtilityBias { TakeCover = 0.3f, Reposition = 0.22f }
                : new AIUtilityBias { Engage = 0.22f, Reposition = 0.28f };
        }
        if (_plan == AIBombRoundPlan.Eco)
        {
            return new AIUtilityBias
            {
                Engage = 0.16f,
                TakeCover = 0.12f,
                Reposition = 0.2f,
                Retreat = -0.08f
            };
        }
        if (_plan == AIBombRoundPlan.RushA || _plan == AIBombRoundPlan.RushB)
        {
            return new AIUtilityBias
            {
                Engage = 0.28f,
                Investigate = 0.2f,
                Reposition = 0.16f,
                TakeCover = -0.1f
            };
        }
        return Role == AITacticalRole.Anchor
            ? new AIUtilityBias { TakeCover = 0.28f, Engage = 0.08f }
            : new AIUtilityBias { Engage = 0.12f, Reposition = 0.18f };
    }

    public override void ModifyIntent(ref AIIntent intent)
    {
        bool canFollowObjective = intent.Behavior != AIBehaviorId.Retreat &&
            (intent.Target == null || !intent.Target.Visible);
        if (TryGetObjective(out AIObjective objective) &&
            (canFollowObjective || objective.ForceCommit) &&
            (objective.AllowInteraction ||
             objective.Kind == AIObjectiveKind.RecoverBomb))
        {
            if (intent.HasMoveDestination)
            {
                intent.MoveDestination = objective.Position;
            }
            return;
        }

        base.ModifyIntent(ref intent);
        if ((_plan == AIBombRoundPlan.RushA ||
             _plan == AIBombRoundPlan.RushB) &&
            intent.HasMoveDestination && !intent.Fire)
        {
            intent.Sprint = true;
        }
    }

    public override bool TryGetObjective(out AIObjective objective)
    {
        BombEntity bomb = GetBomb();
        if (bomb && bomb.State == BombEntityState.OnGround)
        {
            if (_attacker || KnowsDroppedBomb(bomb))
            {
                return TryGetDroppedBombObjective(bomb, out objective);
            }
        }
        else
        {
            _droppedBombKnownUntil = float.NegativeInfinity;
            DroppedBombReports.Clear();
        }
        if (bomb && bomb.State == BombEntityState.Planted)
        {
            return TryGetPostPlantObjective(bomb, out objective);
        }

        IReadOnlyList<BombSite> sites = BombSite.Sites;
        if (sites.Count == 0)
        {
            return TryGetContextObjective(out objective);
        }

        if (_attacker)
        {
            BombSite site = SelectAttackSite(sites);
            bool isCarrier = IsBombCarrier();
            Vector3 desired = GetAttackObjectivePosition(
                site, isCarrier, out bool followsCarrier);
            Vector3 position;
            if (followsCarrier)
            {
                position = SampleNavMesh(desired);
            }
            else if (!TryResolveSiteObjective(
                site,
                desired,
                !isCarrier,
                ref _attackSiteObjectiveCache,
                out position))
            {
                objective = default;
                return false;
            }
            objective = new AIObjective(
                position,
                AIObjectiveKind.AttackSite,
                isCarrier ? Mathf.Max(0.8f, site.Radius * 0.35f) : 1.8f,
                _plan != AIBombRoundPlan.Default,
                isCarrier);
            return true;
        }

        int slot = Context != null ? Context.Slot : 0;
        int siteA = FindSiteIndex(sites, "site.a");
        int siteB = FindSiteIndex(sites, "site.b");
        if (siteA < 0)
        {
            siteA = 0;
        }
        if (siteB < 0)
        {
            siteB = Mathf.Min(1, sites.Count - 1);
        }
        if (sites.Count == 1 || slot % 5 < 2)
        {
            return BuildSiteDefense(sites[siteA], out objective);
        }
        if (slot % 5 < 4)
        {
            return BuildSiteDefense(sites[siteB], out objective);
        }

        Vector3 middle = (sites[siteA].Position + sites[siteB].Position) * 0.5f;
        objective = new AIObjective(
            SampleNavMesh(middle),
            AIObjectiveKind.Search,
            3f,
            true);
        return true;
    }

    private bool TryGetDroppedBombObjective(
        BombEntity bomb,
        out AIObjective objective)
    {
        Vector3 bombPosition = _attacker
            ? bomb.transform.position
            : _knownDroppedBombPosition;
        if (_attacker && IsNearestBombRetriever(bombPosition))
        {
            float pickupSampleRadius = Mathf.Clamp(
                bomb.PickupRadius * 0.25f,
                0.1f,
                0.35f);
            objective = new AIObjective(
                SampleNavMesh(bombPosition, pickupSampleRadius),
                AIObjectiveKind.RecoverBomb,
                Mathf.Clamp(bomb.PickupRadius * 0.45f, 0.5f, 0.8f),
                true);
            return true;
        }

        float radius = _attacker ? BombEscortRadius : DroppedBombGuardRadius;
        Vector3 direction = GetFormationDirection(23f);
        Vector3 guardPosition = SampleNavMesh(
            bombPosition + direction * radius,
            4f);
        objective = new AIObjective(
            guardPosition,
            _attacker ? AIObjectiveKind.DefendSite : AIObjectiveKind.Search,
            1.8f,
            true);
        return true;
    }

    private bool KnowsDroppedBomb(BombEntity bomb)
    {
        if (IsLivingAI(Ai) && CanObserveDroppedBomb(bomb))
        {
            _knownDroppedBombPosition = bomb.transform.position;
            _droppedBombKnownUntil = Time.time + GetDroppedBombMemory();
            ShareObservedDroppedBomb(bomb);
            return true;
        }

        if (DroppedBombReports.TryGetValue(
                Ai.GetInstanceID(), out DroppedBombReport report))
        {
            DroppedBombReports.Remove(Ai.GetInstanceID());
            if (report.BombId == bomb.GetInstanceID())
            {
                float knownUntil = report.ObservedAt + GetDroppedBombMemory();
                if (knownUntil > _droppedBombKnownUntil)
                {
                    _knownDroppedBombPosition = report.Position;
                    _droppedBombKnownUntil = knownUntil;
                }
            }
        }

        return Time.time <= _droppedBombKnownUntil &&
            Vector3.SqrMagnitude(
                bomb.transform.position - _knownDroppedBombPosition) <= 6.25f;
    }

    private float GetDroppedBombMemory()
    {
        return Ai.Profile.Difficulty == AIDifficulty.Hard
            ? 30f
            : Ai.Profile.Difficulty == AIDifficulty.Normal ? 16f : 8f;
    }

    private void ShareObservedDroppedBomb(BombEntity bomb)
    {
        if (Time.time < _nextDroppedBombShareTime ||
            Ai.Profile.IntelShareRange <= 0f ||
            Ai.Profile.IntelShareConfidence <= 0f)
        {
            return;
        }

        _nextDroppedBombShareTime = Time.time + Mathf.Max(
            0.2f, Ai.Profile.IntelShareInterval);
        IReadOnlyList<AIPlayerCtrl> active = AIPlayerCtrl.All;
        for (int i = 0; i < active.Count; i++)
        {
            AIPlayerCtrl ally = active[i];
            if (!IsLivingAlly(ally))
            {
                continue;
            }

            float radioRange = Mathf.Min(
                Ai.Profile.IntelShareRange,
                ally.Profile.IntelShareRange);
            if (radioRange <= 0f ||
                Vector3.SqrMagnitude(
                    ally.transform.position - Ai.transform.position) >
                radioRange * radioRange)
            {
                continue;
            }

            DroppedBombReports[ally.GetInstanceID()] = new DroppedBombReport
            {
                BombId = bomb.GetInstanceID(),
                Position = _knownDroppedBombPosition,
                ObservedAt = Time.time
            };
        }
    }

    private bool CanObserveDroppedBomb(BombEntity bomb)
    {
        if (_observedBomb != bomb)
        {
            _observedBomb = bomb;
            bomb.TryGetComponent(out _observedBombCollider);
        }

        Vector3 origin = Ai.transform.position + Vector3.up * 1.35f;
        Vector3 point = _observedBombCollider
            ? _observedBombCollider.bounds.center
            : bomb.transform.position + Vector3.up * 0.07f;
        Vector3 direction = point - origin;
        float distance = direction.magnitude;
        if (distance > Ai.Profile.SightRange ||
            !IsInSightCone(direction, distance))
        {
            return false;
        }

        int count = Physics.RaycastNonAlloc(
            origin,
            direction.normalized,
            _guardHits,
            distance + 0.3f,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
        float nearestDistance = float.PositiveInfinity;
        Transform nearest = null;
        for (int i = 0; i < count; i++)
        {
            Collider collider = _guardHits[i].collider;
            if (!collider || collider.transform.IsChildOf(Ai.transform) ||
                _guardHits[i].distance >= nearestDistance)
            {
                continue;
            }

            nearestDistance = _guardHits[i].distance;
            nearest = collider.transform;
        }

        return nearest && nearest.IsChildOf(bomb.transform);
    }

    private bool IsInSightCone(Vector3 direction, float distance)
    {
        float closeAwareness = Ai.Profile.Difficulty == AIDifficulty.Hard
            ? 12f
            : Ai.Profile.Difficulty == AIDifficulty.Normal ? 8f : 4f;
        return distance <= closeAwareness ||
            Vector3.Angle(Ai.transform.forward, direction) <=
            Ai.Profile.FovDegrees * 0.5f;
    }

    private bool TryGetPostPlantObjective(BombEntity bomb, out AIObjective objective)
    {
        if (_attacker && ShouldInterruptPostPlantGuard())
        {
            _hasPostPlantGuardPosition = false;
            objective = default;
            return false;
        }

        BombRules rules = MatchManager.Current
            ? MatchManager.Current.BombRuntime
            : null;
        PlayerInfo activeDefuser = rules ? rules.ActiveDefuser : null;
        float defuseDuration = Context != null &&
            Context.BombDefuseDurationProvider != null
            ? Context.BombDefuseDurationProvider()
            : 5f;
        bool urgent = bomb.FuseRemaining <= defuseDuration + 12f;
        if (!_attacker &&
            ((activeDefuser && activeDefuser == Ai.Info) ||
             (!activeDefuser && IsNearestDefuser(
                 bomb.transform.position,
                 urgent,
                 bomb.FuseRemaining,
                 defuseDuration))))
        {
            float travelTime = activeDefuser == Ai.Info
                ? 0f
                : GetDefuseTravelTime(bomb.transform.position);
            float safetyMargin = Ai.Profile.Difficulty == AIDifficulty.Hard
                ? 2.25f
                : Ai.Profile.Difficulty == AIDifficulty.Normal ? 1.5f : 0.75f;
            bool forceCommit = bomb.FuseRemaining <=
                travelTime + defuseDuration + safetyMargin;
            objective = new AIObjective(
                bomb.transform.position,
                AIObjectiveKind.Bomb,
                1.35f,
                true,
                true,
                forceCommit);
            return true;
        }

        if (_attacker && TryGetPostPlantGuardPosition(bomb, out Vector3 guardPosition))
        {
            objective = new AIObjective(
                guardPosition,
                AIObjectiveKind.DefendSite,
                1.35f,
                true);
            return true;
        }

        float radius = _attacker ? 7f : 5f;
        int slot = Context != null ? Context.Slot : 0;
        int searchStep = _attacker ? 0 : Mathf.FloorToInt(Time.time / 7f);
        float angle = slot * 137.5f + (_attacker ? 35f : 0f) +
            searchStep * 41f;
        Vector3 direction = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
        Vector3 position = SampleNavMesh(bomb.transform.position + direction * radius);
        objective = new AIObjective(
            position,
            _attacker ? AIObjectiveKind.DefendSite : AIObjectiveKind.Search,
            2f,
            true);
        return true;
    }

    private float GetDefuseTravelTime(Vector3 bombPosition)
    {
        return TryGetDefusePathLength(Ai, bombPosition, out float length)
            ? length / EstimatedSprintSpeed
            : float.PositiveInfinity;
    }

    private bool ShouldInterruptPostPlantGuard()
    {
        if (Ai.TimeSinceDamaged <= GuardDamageInterruptDuration ||
            Ai.RecentDamagePressure >= 0.16f)
        {
            return true;
        }

        AITrackedTarget target = Ai.Target;
        if (target == null)
        {
            return false;
        }

        float confidenceThreshold = Ai.Profile.Difficulty == AIDifficulty.Hard
            ? 0.42f
            : Ai.Profile.Difficulty == AIDifficulty.Normal ? 0.58f : 0.76f;
        return target.Visible || target.Confidence >= confidenceThreshold;
    }

    private bool TryGetPostPlantGuardPosition(
        BombEntity bomb,
        out Vector3 guardPosition)
    {
        Vector3 bombPosition = bomb.transform.position;
        if (_hasPostPlantGuardPosition &&
            Vector3.SqrMagnitude(_guardBombPosition - bombPosition) <= 1f)
        {
            guardPosition = _postPlantGuardPosition;
            return true;
        }
        if (Time.time < _nextPostPlantGuardRetryTime &&
            Vector3.SqrMagnitude(_failedGuardBombPosition - bombPosition) <= 1f)
        {
            guardPosition = bombPosition;
            return false;
        }

        int slot = Context != null ? Context.Slot : 0;
        float preferredAngle = slot * 137.5f + (int)Role * 23f +
            _roundIndex * 11f;
        Vector3 preferredDirection = Quaternion.Euler(
            0f,
            preferredAngle,
            0f) * Vector3.forward;
        float bestScore = float.NegativeInfinity;
        Vector3 bestPosition = bombPosition;
        for (int i = 0; i < PostPlantGuardCandidateCount; i++)
        {
            int ring = i % 3;
            int spoke = i / 3;
            float radius = Mathf.Lerp(
                GuardMinimumRadius,
                GuardMaximumRadius,
                ring / 2f);
            float angle = preferredAngle + spoke * 36f + ring * 13f;
            Vector3 direction = Quaternion.Euler(0f, angle, 0f) *
                Vector3.forward;
            Vector3 rawPosition = bombPosition + direction * radius;
            if (!NavMesh.SamplePosition(
                    rawPosition,
                    out NavMeshHit sample,
                    1.8f,
                    NavMesh.AllAreas) ||
                !NavMesh.CalculatePath(
                    Ai.transform.position,
                    sample.position,
                    NavMesh.AllAreas,
                    _guardPath) ||
                _guardPath.status != NavMeshPathStatus.PathComplete)
            {
                continue;
            }

            float score = ScorePostPlantGuardPosition(
                sample.position,
                bomb,
                preferredDirection,
                radius,
                _guardPath);
            if (score <= bestScore)
            {
                continue;
            }

            bestScore = score;
            bestPosition = sample.position;
        }

        if (float.IsNegativeInfinity(bestScore))
        {
            _failedGuardBombPosition = bombPosition;
            _nextPostPlantGuardRetryTime = Time.time +
                PostPlantGuardFailureRetryInterval;
            guardPosition = bombPosition;
            return false;
        }

        _nextPostPlantGuardRetryTime = 0f;
        _postPlantGuardPosition = bestPosition;
        _guardBombPosition = bombPosition;
        _hasPostPlantGuardPosition = true;
        guardPosition = bestPosition;
        return true;
    }

    private float ScorePostPlantGuardPosition(
        Vector3 position,
        BombEntity bomb,
        Vector3 preferredDirection,
        float radius,
        NavMeshPath path)
    {
        Vector3 bombPosition = bomb.transform.position;
        Vector3 fromBomb = position - bombPosition;
        fromBomb.y = 0f;
        Vector3 outward = fromBomb.sqrMagnitude > 0.01f
            ? fromBomb.normalized
            : preferredDirection;
        int coverDirections = CountGuardCoverDirections(position, bomb);
        float enclosure = coverDirections / 8f;
        float outwardCover = HasGuardBlocker(
            position + Vector3.up * 1.15f,
            outward,
            5f,
            bomb)
            ? 1f
            : 0f;
        Vector3 toBomb = bombPosition + Vector3.up * 1.1f -
            (position + Vector3.up * 1.15f);
        float bombVisibility = HasGuardBlocker(
            position + Vector3.up * 1.15f,
            toBomb.normalized,
            toBomb.magnitude,
            bomb)
            ? 0.12f
            : 0.35f;
        float threatCover = 0f;
        AITrackedTarget target = Ai.Target;
        if (target != null)
        {
            Vector3 toThreat = target.LastKnownPosition + Vector3.up * 1.15f -
                (position + Vector3.up * 1.15f);
            if (HasGuardBlocker(
                    position + Vector3.up * 1.15f,
                    toThreat.normalized,
                    toThreat.magnitude,
                    bomb))
            {
                threatCover = 0.65f;
            }
        }

        float directionScore = Mathf.Clamp01(
            (Vector3.Dot(outward, preferredDirection.normalized) + 1f) * 0.5f);
        float preferredRadius = Role == AITacticalRole.Anchor ? 5.5f :
            Role == AITacticalRole.Lurker ? 9.5f : 7.5f;
        float radiusScore = 1f - Mathf.Clamp01(
            Mathf.Abs(radius - preferredRadius) /
            (GuardMaximumRadius - GuardMinimumRadius));
        float pathLength = CalculateGuardPathLength(path);
        float travelScore = 1f - Mathf.Clamp01(pathLength / 24f);
        float separationPenalty = GetGuardSeparationPenalty(position);
        float exposedPenalty = coverDirections == 0 ? 0.85f : 0f;
        return enclosure * 1.7f + outwardCover * 0.65f + bombVisibility +
            threatCover + directionScore * 0.55f + radiusScore * 0.35f +
            travelScore * 0.3f - separationPenalty - exposedPenalty;
    }

    private int CountGuardCoverDirections(Vector3 position, BombEntity bomb)
    {
        int blockedDirections = 0;
        Vector3 origin = position + Vector3.up * 1.15f;
        for (int i = 0; i < 8; i++)
        {
            Vector3 direction = Quaternion.Euler(0f, i * 45f, 0f) *
                Vector3.forward;
            if (HasGuardBlocker(origin, direction, 2.8f, bomb))
            {
                blockedDirections++;
            }
        }
        return blockedDirections;
    }

    private bool HasGuardBlocker(
        Vector3 origin,
        Vector3 direction,
        float distance,
        BombEntity bomb)
    {
        if (direction.sqrMagnitude <= 0.0001f || distance <= 0.01f)
        {
            return false;
        }

        int count = Physics.RaycastNonAlloc(
            origin,
            direction.normalized,
            _guardHits,
            distance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider collider = _guardHits[i].collider;
            if (!collider || collider.transform.IsChildOf(Ai.transform) ||
                collider.GetComponentInParent<CharacterHealth>() ||
                bomb && collider.transform.IsChildOf(bomb.transform))
            {
                continue;
            }
            return true;
        }
        return false;
    }

    private float GetGuardSeparationPenalty(Vector3 position)
    {
        float penalty = 0f;
        IReadOnlyList<AIPlayerCtrl> active = AIPlayerCtrl.All;
        for (int i = 0; i < active.Count; i++)
        {
            AIPlayerCtrl ally = active[i];
            if (!IsLivingAlly(ally))
            {
                continue;
            }

            float distance = Vector3.Distance(position, ally.transform.position);
            if (distance < 4.5f)
            {
                penalty += (1f - distance / 4.5f) * 0.9f;
            }
        }
        return penalty;
    }

    private static float CalculateGuardPathLength(NavMeshPath path)
    {
        float length = 0f;
        Vector3[] corners = path.corners;
        for (int i = 1; i < corners.Length; i++)
        {
            length += Vector3.Distance(corners[i - 1], corners[i]);
        }
        return length;
    }

    private BombSite SelectAttackSite(IReadOnlyList<BombSite> sites)
    {
        int realIndex = GetRealAttackSiteIndex(sites);
        int fakeIndex = realIndex == FindSiteIndex(sites, "site.a")
            ? FindSiteIndex(sites, "site.b")
            : FindSiteIndex(sites, "site.a");
        if (fakeIndex < 0)
        {
            fakeIndex = realIndex == 0 ? Mathf.Min(1, sites.Count - 1) : 0;
        }
        bool fakePlan = _plan == AIBombRoundPlan.FakeA ||
            _plan == AIBombRoundPlan.FakeB;
        bool isCarrier = IsBombCarrier();
        int slot = Context != null ? Context.Slot : 0;
        bool isDecoy = fakePlan && !isCarrier &&
            Ai.Profile.Difficulty != AIDifficulty.Easy &&
            slot % 5 < (Ai.Profile.Difficulty == AIDifficulty.Hard ? 2 : 1);
        bool defaultLurk = _plan == AIBombRoundPlan.Default && !isCarrier &&
            Ai.Profile.Difficulty != AIDifficulty.Easy &&
            (Role == AITacticalRole.Lurker ||
             Ai.Profile.Difficulty == AIDifficulty.Hard &&
             Role == AITacticalRole.Scout && slot % 2 == 0);
        int selected = isDecoy || defaultLurk ? fakeIndex : realIndex;
        return sites[Mathf.Clamp(selected, 0, sites.Count - 1)];
    }

    private int GetRealAttackSiteIndex(IReadOnlyList<BombSite> sites)
    {
        int safeCount = Mathf.Max(1, sites.Count);
        int defaultIndex = Mathf.Abs((Context != null ? Context.Team : 0) * 17 +
            _roundIndex * 31) % safeCount;
        int siteA = FindSiteIndex(sites, "site.a");
        int siteB = FindSiteIndex(sites, "site.b");
        int realIndex = _plan == AIBombRoundPlan.RushA ||
            _plan == AIBombRoundPlan.FakeB ? siteA :
            _plan == AIBombRoundPlan.RushB ||
            _plan == AIBombRoundPlan.FakeA ? siteB : defaultIndex;
        if (realIndex < 0)
        {
            realIndex = defaultIndex;
        }
        return Mathf.Clamp(realIndex, 0, safeCount - 1);
    }

    private static int FindSiteIndex(IReadOnlyList<BombSite> sites, string siteId)
    {
        for (int i = 0; i < sites.Count; i++)
        {
            if (sites[i] && string.Equals(
                    sites[i].SiteId,
                    siteId,
                    StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private bool BuildSiteDefense(BombSite site, out AIObjective objective)
    {
        Vector3 offset = GetFormationOffset(site.transform.forward, 5.5f);
        if (!TryResolveSiteObjective(
            site,
            site.Position + offset,
            true,
            ref _defenseSiteObjectiveCache,
            out Vector3 position))
        {
            objective = default;
            return false;
        }

        objective = new AIObjective(
            position,
            AIObjectiveKind.DefendSite,
            2f,
            true);
        return true;
    }

    private bool TryResolveSiteObjective(
        BombSite site,
        Vector3 desired,
        bool isFormation,
        ref SiteObjectiveCacheEntry cache,
        out Vector3 position)
    {
        Vector3 origin = Ai.transform.position;
        if (cache.Site == site && cache.IsFormation == isFormation &&
            Time.time < cache.ExpiresAt &&
            Vector3.SqrMagnitude(cache.Origin - origin) <=
                SiteObjectiveOriginToleranceSquared &&
            Vector3.SqrMagnitude(cache.Desired - desired) <=
                SiteObjectiveDesiredToleranceSquared)
        {
            position = cache.Position;
            return cache.IsValid;
        }

        cache = new SiteObjectiveCacheEntry
        {
            Site = site,
            Origin = origin,
            Desired = desired,
            IsFormation = isFormation,
            ExpiresAt = Time.time + SiteObjectiveCacheDuration
        };
        position = Vector3.zero;
        if (!site ||
            !NavMesh.SamplePosition(
                site.Position,
                out NavMeshHit anchor,
                SiteAnchorSampleRadius,
                NavMesh.AllAreas) ||
            Mathf.Abs(anchor.position.y - site.Position.y) >
                SiteMaximumVerticalOffset ||
            !site.Contains(anchor.position) ||
            !NavMesh.SamplePosition(
                origin,
                out NavMeshHit start,
                3f,
                NavMesh.AllAreas) ||
            !NavMesh.CalculatePath(
                start.position,
                anchor.position,
                NavMesh.AllAreas,
                _sitePath) ||
            _sitePath.status != NavMeshPathStatus.PathComplete)
        {
            return false;
        }

        position = anchor.position;
        if (isFormation &&
            NavMesh.SamplePosition(
                desired,
                out NavMeshHit candidate,
                SiteCandidateSampleRadius,
                NavMesh.AllAreas) &&
            NavMesh.CalculatePath(
                anchor.position,
                candidate.position,
                NavMesh.AllAreas,
                _sitePath) &&
            _sitePath.status == NavMeshPathStatus.PathComplete &&
            IsSuitableSiteFormation(
                site.Radius,
                desired,
                anchor.position,
                candidate.position,
                CalculateGuardPathLength(_sitePath)))
        {
            position = candidate.position;
        }

        cache.Position = position;
        cache.IsValid = true;
        return true;
    }

    private static bool IsSuitableSiteFormation(
        float siteRadius,
        Vector3 desired,
        Vector3 anchor,
        Vector3 candidate,
        float pathLength)
    {
        float horizontalSnap = Vector2.Distance(
            new Vector2(desired.x, desired.z),
            new Vector2(candidate.x, candidate.z));
        float maximumSnap = Mathf.Clamp(siteRadius * 0.45f, 1.5f, 2.25f);
        if (horizontalSnap > maximumSnap ||
            Mathf.Abs(candidate.y - anchor.y) > SiteMaximumVerticalOffset ||
            Mathf.Abs(candidate.y - desired.y) > SiteCandidateSampleRadius)
        {
            return false;
        }

        float directDistance = Vector3.Distance(anchor, candidate);
        float maximumPathLength = Mathf.Max(8f, siteRadius * 2.5f,
            directDistance * 2.5f);
        return pathLength <= maximumPathLength;
    }

    private void ClearSiteObjectiveCaches()
    {
        _attackSiteObjectiveCache = default;
        _defenseSiteObjectiveCache = default;
    }

    private Vector3 GetFormationOffset(Vector3 forward, float radius)
    {
        int slot = Context != null ? Context.Slot : 0;
        float angle = slot * 111f + (int)Role * 29f;
        return Quaternion.Euler(0f, angle, 0f) * forward.normalized * radius;
    }

    private Vector3 GetAttackObjectivePosition(
        BombSite site,
        bool isCarrier,
        out bool followsCarrier)
    {
        followsCarrier = false;
        if (isCarrier)
        {
            return site.Position;
        }

        PlayerInfo carrier = GetBombCarrier();
        IReadOnlyList<BombSite> sites = BombSite.Sites;
        BombSite realSite = sites.Count > 0
            ? sites[GetRealAttackSiteIndex(sites)]
            : null;
        if (!carrier || realSite != site ||
            Vector3.Distance(carrier.transform.position, site.Position) <= 8f)
        {
            return site.Position + GetFormationOffset(
                site.transform.forward,
                Mathf.Min(BombEscortRadius, site.Radius * 0.5f));
        }

        followsCarrier = true;
        return carrier.transform.position +
            GetFormationDirection(71f) * BombEscortRadius;
    }

    private Vector3 GetFormationDirection(float salt)
    {
        int slot = Context != null ? Context.Slot : 0;
        float angle = slot * 137.5f + (int)Role * 31f + salt;
        return Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
    }

    private bool IsNearestBombRetriever(Vector3 bombPosition)
    {
        if (!CanRecoverBomb(Ai))
        {
            return false;
        }

        float ownDistance = Vector3.SqrMagnitude(
            Ai.transform.position - bombPosition);
        IReadOnlyList<AIPlayerCtrl> active = AIPlayerCtrl.All;
        for (int i = 0; i < active.Count; i++)
        {
            AIPlayerCtrl ally = active[i];
            if (!IsLivingAlly(ally) || !CanRecoverBomb(ally))
            {
                continue;
            }

            float distance = Vector3.SqrMagnitude(
                ally.transform.position - bombPosition);
            if (distance < ownDistance - 0.01f ||
                Mathf.Abs(distance - ownDistance) <= 0.01f &&
                ally.GetInstanceID() < Ai.GetInstanceID())
            {
                return false;
            }
        }
        return true;
    }

    private static bool CanRecoverBomb(AIPlayerCtrl ai)
    {
        return ai && ai.CurrentBehavior != AIBehaviorId.Retreat &&
            (ai.Target == null || !ai.Target.Visible);
    }

    private bool IsNearestDefuser(
        Vector3 bombPosition,
        bool urgent,
        float fuseRemaining,
        float defuseDuration)
    {
        AIPlayerCtrl available = null;
        AIPlayerCtrl feasible = null;
        AIPlayerCtrl shortestAttempt = null;
        float availablePathLength = float.PositiveInfinity;
        float feasiblePathLength = float.PositiveInfinity;
        float shortestAttemptPathLength = float.PositiveInfinity;
        IReadOnlyList<AIPlayerCtrl> active = AIPlayerCtrl.All;
        for (int i = 0; i < active.Count; i++)
        {
            AIPlayerCtrl candidate = active[i];
            bool availableNow = CanDefuseNow(candidate);
            if ((candidate != Ai && !IsLivingAlly(candidate)) ||
                !IsLivingAI(candidate) ||
                (!availableNow && !urgent) ||
                !TryGetDefusePathLength(
                    candidate, bombPosition, out float pathLength))
            {
                continue;
            }

            if (urgent)
            {
                if (HasShorterDefusePath(
                        candidate,
                        pathLength,
                        shortestAttempt,
                        shortestAttemptPathLength))
                {
                    shortestAttempt = candidate;
                    shortestAttemptPathLength = pathLength;
                }

                if (pathLength / EstimatedSprintSpeed + defuseDuration <=
                        fuseRemaining &&
                    HasShorterDefusePath(
                        candidate,
                        pathLength,
                        feasible,
                        feasiblePathLength))
                {
                    feasible = candidate;
                    feasiblePathLength = pathLength;
                }
                continue;
            }

            if (HasShorterDefusePath(
                    candidate,
                    pathLength,
                    available,
                    availablePathLength))
            {
                available = candidate;
                availablePathLength = pathLength;
            }
        }

        return urgent
            ? (feasible ? feasible == Ai : shortestAttempt == Ai)
            : available == Ai;
    }

    private static bool HasShorterDefusePath(
        AIPlayerCtrl candidate,
        float pathLength,
        AIPlayerCtrl incumbent,
        float incumbentPathLength)
    {
        return pathLength < incumbentPathLength - 0.01f ||
            Mathf.Abs(pathLength - incumbentPathLength) <= 0.01f &&
            (!incumbent || candidate.GetInstanceID() < incumbent.GetInstanceID());
    }

    private bool TryGetDefusePathLength(
        AIPlayerCtrl candidate,
        Vector3 bombPosition,
        out float length)
    {
        int candidateId = candidate.GetInstanceID();
        Vector3 origin = candidate.transform.position;
        if (DefusePathCache.TryGetValue(
                candidateId, out DefusePathCacheEntry cached) &&
            Time.time < cached.ExpiresAt &&
            Vector3.SqrMagnitude(origin - cached.Origin) <=
                DefusePathOriginToleranceSquared &&
            Vector3.SqrMagnitude(bombPosition - cached.Goal) <=
                DefusePathGoalToleranceSquared)
        {
            length = cached.Length;
            return cached.Reachable;
        }

        DefusePathCacheEntry entry = new DefusePathCacheEntry
        {
            Origin = origin,
            Goal = bombPosition,
            ExpiresAt = Time.time + DefusePathCacheDuration
        };
        if (NavMesh.SamplePosition(
                origin, out NavMeshHit startHit, 3f, NavMesh.AllAreas) &&
            NavMesh.SamplePosition(
                bombPosition, out NavMeshHit goalHit, 1.75f, NavMesh.AllAreas) &&
            NavMesh.CalculatePath(
                startHit.position,
                goalHit.position,
                NavMesh.AllAreas,
                _guardPath) &&
            _guardPath.status == NavMeshPathStatus.PathComplete)
        {
            entry.Length = Vector3.Distance(origin, startHit.position) +
                CalculateGuardPathLength(_guardPath) +
                Vector3.Distance(goalHit.position, bombPosition);
            entry.Reachable = true;
        }

        DefusePathCache[candidateId] = entry;
        length = entry.Length;
        return entry.Reachable;
    }

    private static bool CanDefuseNow(AIPlayerCtrl ai)
    {
        return ai && ai.CurrentBehavior != AIBehaviorId.Retreat &&
            (ai.Target == null || !ai.Target.Visible);
    }

    private bool IsLivingAlly(AIPlayerCtrl ally)
    {
        return IsAlly(ally) && IsLivingAI(ally);
    }

    private static bool IsLivingAI(AIPlayerCtrl ai)
    {
        return ai && ai.Info &&
            ai.Info.TryGetComponent(out CharacterHealth health) &&
            !health.IsDead;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearSharedCaches()
    {
        DefusePathCache.Clear();
        DroppedBombReports.Clear();
    }

    private void PrioritizeBombInteractor()
    {
        IReadOnlyList<BombInteractCtrl> interactions = BombInteractCtrl.Active;
        float nearestDistance = float.PositiveInfinity;
        for (int i = 0; i < interactions.Count; i++)
        {
            BombInteractCtrl interaction = interactions[i];
            if (!interaction || !interaction.IsInteracting || !interaction.Player ||
                !interaction.Player.TryGetComponent(out CharacterHealth health) ||
                health.IsDead || Context == null || Context.TargetFilter == null ||
                !Context.TargetFilter(health))
            {
                continue;
            }

            Vector3 direction = health.transform.position - Ai.transform.position;
            float distance = direction.magnitude;
            if (distance > Ai.Profile.SightRange ||
                !IsInSightCone(direction, distance) ||
                distance * distance >= nearestDistance ||
                !Ai.PrioritizeModeTarget(health, Ai.Profile.SightRange))
            {
                continue;
            }

            nearestDistance = distance * distance;
        }
    }

    private BombEntity GetBomb()
    {
        return Context != null && Context.BombProvider != null
            ? Context.BombProvider()
            : null;
    }

    private bool IsBombCarrier()
    {
        PlayerInfo carrier = GetBombCarrier();
        return carrier && carrier == Ai.Info;
    }

    private PlayerInfo GetBombCarrier()
    {
        return Context != null && Context.BombCarrierProvider != null
            ? Context.BombCarrierProvider()
            : null;
    }

    private void RefreshPlan()
    {
        float economy = Context != null && Context.TeamEconomyProvider != null
            ? Context.TeamEconomyProvider(Context.Team)
            : 1f;
        _plan = AITacticalCoordinator.EnsureBombPlan(
            Context != null ? Context.Team : 0,
            _roundIndex,
            economy,
            _attacker);
    }
}
