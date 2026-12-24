using System;
using System.Collections.Generic;
using UnityEngine;

public static class CombatDamage
{
    private const float DefaultHitScore = 10f;
    private const float DefaultKillBonus = 100f;
    private const float ScoreScale = 0.5f;
    private static readonly HashSet<CharacterHealth> ResolvingTargets =
        new HashSet<CharacterHealth>();

    public static event Action<DamageResult> DamageResolved;
    public static event Action<PlayerInfo, PlayerInfo, string> ThrowableEffectApplied;

    public static void RaiseThrowableEffectApplied(
        PlayerInfo instigator, PlayerInfo victim, string weaponId)
    {
        if (!instigator || !victim || GameplaySimulation.IsReplay(instigator) ||
            !GameplaySimulation.SameWorld(instigator, victim))
        {
            return;
        }
        ThrowableEffectApplied?.Invoke(instigator, victim, weaponId ?? string.Empty);
    }

    public static bool CanDamage(CharacterHealth target, PlayerInfo instigator = null)
    {
        return target && target.isActiveAndEnabled && !target.IsDead &&
            (!instigator || GameplaySimulation.SameWorld(instigator, target)) &&
            AllowsDamage(instigator, target.PlayerInfo) &&
            (!target.TryGetComponent(out PlayerSpawnProtectionCtrl protection) || !protection.IsProtected);
    }

    public static bool CanDamageAllowingFriendlyFire(CharacterHealth target, PlayerInfo instigator)
    {
        return target && target.isActiveAndEnabled && !target.IsDead &&
            (!instigator || GameplaySimulation.SameWorld(instigator, target)) &&
            (!target.TryGetComponent(out PlayerSpawnProtectionCtrl protection) || !protection.IsProtected);
    }

    private static bool AllowsDamage(PlayerInfo instigator, PlayerInfo victim)
    {
        return AllowsDamage(instigator, victim, false);
    }

    private static bool AllowsDamage(PlayerInfo instigator, PlayerInfo victim, bool allowFriendlyFire)
    {
        if (instigator && victim && !GameplaySimulation.SameWorld(instigator, victim))
        {
            return false;
        }
        if (RoomPlayerIdentity.IsProtectedTeammateDamage(instigator, victim))
        {
            return false;
        }
        GameplaySimulationContext context = GameplaySimulation.GetContext(victim);
        if (context != null && context.IsReplay)
        {
            if (allowFriendlyFire)
            {
                return true;
            }
            int attackerTeam = context.GetTeam(instigator);
            int victimTeam = context.GetTeam(victim);
            return context.Mode == ModeKind.Solo || !instigator || instigator == victim || attackerTeam < 0 ||
                victimTeam < 0 || attackerTeam != victimTeam;
        }
        if (allowFriendlyFire)
        {
            return true;
        }
        MatchManager match = MatchManager.Current;
        return !match || !instigator || !victim || match.CanDamage(instigator, victim);
    }

    public static DamageResult Apply(
        CharacterHealth target,
        float damage,
        PlayerInfo instigator = null)
    {
        DamageRequest request = new DamageRequest(target, damage);
        request.Instigator = instigator;
        request.BaseHitScore = DefaultHitScore;
        return Apply(request);
    }

    public static DamageResult Apply(DamageRequest request)
    {
        if (request == null || !request.Target)
        {
            return CreateIgnoredResult(request);
        }

        CharacterHealth target = request.Target;
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(target);
        if (simulation != null && simulation.IsReplay && simulation.AuthoritativeActorStates)
            return CreateIgnoredResult(request);
        if (request.Instigator && !GameplaySimulation.SameWorld(request.Instigator, target))
        {
            return CreateIgnoredResult(request);
        }
        if (NetworkLobbyDamageSync.TryForwardDamage(request))
        {
            return CreateIgnoredResult(request);
        }
        if (target.IsDead || !ResolvingTargets.Add(target))
        {
            return CreateIgnoredResult(request);
        }

        try
        {
            return Resolve(request, target);
        }
        finally
        {
            ResolvingTargets.Remove(target);
        }
    }

    public static DamageResult Kill(CharacterHealth target, PlayerInfo instigator = null)
    {
        DamageRequest request = new DamageRequest(target, target ? target.CurrentHealth : 0f);
        request.Instigator = instigator;
        request.BaseHitScore = DefaultHitScore;
        request.KillBonus = DefaultKillBonus;
        return Kill(request);
    }

    public static DamageResult Kill(DamageRequest request)
    {
        if (request == null)
        {
            return CreateIgnoredResult(null);
        }

        DamageRequest killRequest = new DamageRequest(request);
        killRequest.BaseDamage = killRequest.Target ? killRequest.Target.CurrentHealth : 0f;
        killRequest.BodyDamageFactor = 1f;
        killRequest.BypassArmor = true;
        return Apply(killRequest);
    }

    private static DamageResult Resolve(DamageRequest request, CharacterHealth target)
    {
        PlayerInfo victim = target.PlayerInfo;
        if (!AllowsDamage(request.Instigator, victim, request.AllowFriendlyFire))
        {
            return CreateIgnoredResult(request);
        }
        if (target.TryGetComponent(out PlayerSpawnProtectionCtrl protection) &&
            protection.IsProtected)
        {
            DamageResult protectedResult = CreateProtectedResult(request);
            protection.NotifyProtectedHit(request);
            PublishResolved(protectedResult);
            return protectedResult;
        }

        float requestedDamage = Mathf.Max(0f, request.BaseDamage) *
            Mathf.Max(0f, request.BodyDamageFactor);
        if (requestedDamage <= 0f)
        {
            return CreateIgnoredResult(request);
        }

        if (!request.BypassArmor && target.TryGetComponent(out PlayerArmorCtrl armor))
        {
            requestedDamage = armor.Mitigate(requestedDamage, request.BodyPart);
        }

        bool wasKilled;
        float remainingHealth;
        float appliedDamage = target.ApplyDamage(
            requestedDamage,
            out wasKilled,
            out remainingHealth);
        if (appliedDamage <= 0f)
        {
            return CreateIgnoredResult(request);
        }

        int hitScore = 0;
        int killScore = 0;
        if (CanAwardScore(request, target))
        {
            hitScore = CalculateHitScore(request, appliedDamage);
            if (wasKilled)
            {
                killScore = Mathf.Max(0, Mathf.RoundToInt(request.KillBonus * ScoreScale));
            }
        }

        DamageOutcome outcome = wasKilled ? DamageOutcome.Kill : DamageOutcome.Hit;
        DamageResult result = new DamageResult(
            outcome,
            request,
            target.PlayerInfo,
            requestedDamage,
            appliedDamage,
            remainingHealth,
            hitScore,
            killScore);
        PublishResolved(result);
        return result;
    }

    private static void PublishResolved(DamageResult result)
    {
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(result.Target);
        if (simulation != null && !simulation.IsReplay && !simulation.IsBootstrapping &&
            simulation.AuthoritativeActorStates)
        {
            bool hasArmor = result.Target.TryGetComponent(out PlayerArmorCtrl armor);
            simulation.RecordOperation(result.Target.gameObject, new GameplayOperation
            {
                Kind = GameplayOperationKind.DamageState,
                Damage = new CombatDamageSimulationState
                {
                    TargetId = simulation.GetObjectId(result.Target.gameObject),
                    InstigatorId = result.Instigator ? simulation.GetObjectId(result.Instigator.gameObject) : string.Empty,
                    Outcome = result.Outcome,
                    Health = result.Target.CaptureSimulationState(),
                    HasArmor = hasArmor,
                    Armor = hasArmor ? armor.Armor : 0f,
                    HasHelmet = hasArmor && armor.HasHelmet,
                    HelmetDurability = hasArmor ? armor.HelmetDurability : 0f,
                    SourceId = result.SourceId,
                    SourceName = result.SourceName,
                    SourceIconId = result.SourceIconId,
                    AllowFriendlyFire = result.AllowFriendlyFire,
                    HasWeaponCategory = result.SourceWeaponCategory.HasValue,
                    WeaponCategory = result.SourceWeaponCategory.GetValueOrDefault(),
                    KillReasons = result.KillReasons,
                    BodyPart = result.BodyPart,
                    RequestedDamage = result.RequestedDamage,
                    AppliedDamage = result.AppliedDamage,
                    RagdollImpulse = result.RagdollImpulse,
                    HasRagdollImpulse = true,
                    RemainingHealth = result.RemainingHealth,
                    HitDistance = result.HitDistance,
                    HasHitPoint = result.HasHitPoint,
                    HitPoint = result.HitPoint,
                    HitDirection = result.HitDirection,
                    HitScore = result.HitScore,
                    KillScore = result.KillScore
                }
            });
        }
        GameplaySimulation.PublishDamage(result);
        if (!GameplaySimulation.IsReplay(result.Target))
        {
            DamageResolved?.Invoke(result);
        }
    }

    public static void RestoreSimulationState(GameplaySimulationContext simulation, CombatDamageSimulationState state)
    {
        if (simulation == null || !simulation.IsReplay || !simulation.AuthoritativeActorStates ||
            state == null || state.Health == null)
            throw new InvalidOperationException("回放缺少有效的伤害状态。");
        GameObject targetObject = simulation.ResolveObject(state.TargetId);
        if (!targetObject || !targetObject.TryGetComponent(out CharacterHealth target) ||
            GameplaySimulation.GetContext(target) != simulation)
            throw new InvalidOperationException("回放伤害对象不存在：" + state.TargetId);
        GameObject instigatorObject = simulation.ResolveObject(state.InstigatorId);
        PlayerInfo instigator = instigatorObject ? instigatorObject.GetComponent<PlayerInfo>() : null;
        if (!string.IsNullOrEmpty(state.InstigatorId) && !instigator)
            throw new InvalidOperationException("回放伤害来源不存在：" + state.InstigatorId);
        if (!ResolvingTargets.Add(target)) throw new InvalidOperationException("回放伤害重入。");
        try
        {
            DamageRequest request = new DamageRequest(target, state.RequestedDamage)
            {
                Instigator = instigator,
                SourceId = state.SourceId,
                SourceName = state.SourceName,
                SourceIconId = state.SourceIconId,
                AllowFriendlyFire = state.AllowFriendlyFire,
                SourceWeaponCategory = state.HasWeaponCategory ? (WeaponCategory?)state.WeaponCategory : null,
                RagdollImpulse = state.RagdollImpulse,
                RagdollImpulseFinalized = state.HasRagdollImpulse,
                KillReasons = state.KillReasons,
                BodyPart = state.BodyPart,
                HitDistance = state.HitDistance,
                HitDirection = state.HitDirection
            };
            if (state.HasHitPoint) request.HitPoint = state.HitPoint;
            if (state.HasArmor && target.TryGetComponent(out PlayerArmorCtrl armor))
                armor.RestoreSimulationState(state.Armor, state.HasHelmet,
                    state.HelmetDurability > 0f ? state.HelmetDurability : -1f);
            target.ApplySimulationDamage(state.Health, state.AppliedDamage, state.Outcome == DamageOutcome.Kill);
            if (state.Outcome == DamageOutcome.Protected &&
                target.TryGetComponent(out PlayerSpawnProtectionCtrl protection)) protection.NotifyProtectedHit(request);
            PublishResolved(new DamageResult(state.Outcome, request, target.PlayerInfo, state.RequestedDamage,
                state.AppliedDamage, state.RemainingHealth, state.HitScore, state.KillScore));
        }
        finally
        {
            ResolvingTargets.Remove(target);
        }
    }

    private static bool CanAwardScore(DamageRequest request, CharacterHealth target)
    {
        if (!request.Instigator)
        {
            return false;
        }

        PlayerInfo victim = target.PlayerInfo;
        return !victim || CanCreditKill(request.Instigator, victim);
    }

    internal static bool CanCreditKill(PlayerInfo instigator, PlayerInfo victim)
    {
        if (!instigator || !victim || instigator == victim)
        {
            return false;
        }

        GameplaySimulationContext simulation = GameplaySimulation.GetContext(victim);
        if (simulation != null)
        {
            if (simulation.Mode == ModeKind.Solo)
            {
                return true;
            }

            int attackerTeam = simulation.GetTeam(instigator);
            int victimTeam = simulation.GetTeam(victim);
            return attackerTeam < 0 || victimTeam < 0 || attackerTeam != victimTeam;
        }

        MatchManager match = MatchManager.Current;
        if (match && match.State != MatchState.Idle)
        {
            MatchParticipant attacker = match.GetParticipant(instigator);
            MatchParticipant target = match.GetParticipant(victim);
            if (attacker == null || target == null)
            {
                return true;
            }

            return match.Config == null || !match.Config.Mode ||
                match.Config.Mode.Kind == ModeKind.Solo || attacker.Team != target.Team;
        }

        return true;
    }

    private static int CalculateHitScore(DamageRequest request, float appliedDamage)
    {
        float score = (Mathf.Max(0f, request.BaseHitScore) +
            Mathf.Max(0f, appliedDamage) * Mathf.Max(0f, request.DamageScorePerHealth)) *
            Mathf.Max(0f, request.WeaponScoreFactor) *
            Mathf.Max(0f, request.DistanceScoreFactor) *
            Mathf.Max(0f, request.BodyScoreFactor);
        return Mathf.Max(0, Mathf.RoundToInt(score * ScoreScale));
    }

    private static DamageResult CreateIgnoredResult(DamageRequest request)
    {
        CharacterHealth target = request != null ? request.Target : null;
        PlayerInfo victim = target ? target.PlayerInfo : null;
        float remainingHealth = target ? target.CurrentHealth : 0f;
        return new DamageResult(
            DamageOutcome.Ignored,
            request,
            victim,
            0f,
            0f,
            remainingHealth,
            0,
            0);
    }

    private static DamageResult CreateProtectedResult(DamageRequest request)
    {
        CharacterHealth target = request != null ? request.Target : null;
        PlayerInfo victim = target ? target.PlayerInfo : null;
        float requestedDamage = request != null
            ? Mathf.Max(0f, request.BaseDamage) * Mathf.Max(0f, request.BodyDamageFactor)
            : 0f;
        return new DamageResult(
            DamageOutcome.Protected,
            request,
            victim,
            requestedDamage,
            0f,
            target ? target.CurrentHealth : 0f,
            0,
            0);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        DamageResolved = null;
        ThrowableEffectApplied = null;
        ResolvingTargets.Clear();
    }
}
