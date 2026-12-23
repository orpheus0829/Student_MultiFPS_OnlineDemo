using UnityEngine;

public sealed class DamageResult
{
    private readonly DamageOutcome _outcome;
    private readonly CharacterHealth _target;
    private readonly PlayerInfo _victim;
    private readonly PlayerInfo _instigator;
    private readonly string _sourceId;
    private readonly string _sourceName;
    private readonly string _sourceIconId;
    private readonly WeaponCategory? _sourceWeaponCategory;
    private readonly DamageKillReason _killReasons;
    private readonly BodyPart _bodyPart;
    private readonly float _requestedDamage;
    private readonly float _appliedDamage;
    private readonly float _ragdollImpulse;
    private readonly float _remainingHealth;
    private readonly float _hitDistance;
    private readonly Vector3 _hitPoint;
    private readonly bool _hasHitPoint;
    private readonly Vector3 _hitDirection;
    private readonly int _hitScore;
    private readonly int _killScore;
    private readonly bool _allowFriendlyFire;

    public DamageOutcome Outcome
    {
        get
        {
            return _outcome;
        }
    }

    public bool WasApplied
    {
        get
        {
            return _outcome == DamageOutcome.Hit || _outcome == DamageOutcome.Kill;
        }
    }

    public bool WasProtected
    {
        get { return _outcome == DamageOutcome.Protected; }
    }

    public bool WasKill
    {
        get
        {
            return _outcome == DamageOutcome.Kill;
        }
    }

    public bool IsCreditedKill
    {
        get { return WasKill && CombatDamage.CanCreditKill(_instigator, _victim); }
    }

    public bool WasHeadshot
    {
        get
        {
            return (_killReasons & DamageKillReason.Headshot) != 0;
        }
    }

    public DamageKillReason KillReasons
    {
        get { return _killReasons; }
    }

    public CharacterHealth Target
    {
        get
        {
            return _target;
        }
    }

    public PlayerInfo Victim
    {
        get
        {
            return _victim;
        }
    }

    public PlayerInfo Instigator
    {
        get
        {
            return _instigator;
        }
    }

    public string SourceId
    {
        get
        {
            return _sourceId;
        }
    }

    public string SourceName
    {
        get
        {
            return _sourceName;
        }
    }

    public string SourceIconId
    {
        get
        {
            return _sourceIconId;
        }
    }

    public WeaponCategory? SourceWeaponCategory
    {
        get { return _sourceWeaponCategory; }
    }

    public BodyPart BodyPart
    {
        get
        {
            return _bodyPart;
        }
    }

    public float RequestedDamage
    {
        get
        {
            return _requestedDamage;
        }
    }

    public float AppliedDamage
    {
        get
        {
            return _appliedDamage;
        }
    }

    public float RagdollImpulse
    {
        get { return _ragdollImpulse; }
    }

    public float RemainingHealth
    {
        get
        {
            return _remainingHealth;
        }
    }

    public float HitDistance
    {
        get
        {
            return _hitDistance;
        }
    }

    public Vector3 HitPoint
    {
        get
        {
            return _hitPoint;
        }
    }

    public bool HasHitPoint
    {
        get { return _hasHitPoint; }
    }

    public Vector3 HitDirection
    {
        get
        {
            return _hitDirection;
        }
    }

    public int HitScore
    {
        get
        {
            return _hitScore;
        }
    }

    public int KillScore
    {
        get
        {
            return _killScore;
        }
    }

    public int AwardedScore
    {
        get
        {
            return _hitScore + _killScore;
        }
    }

    public bool AllowFriendlyFire
    {
        get { return _allowFriendlyFire; }
    }

    internal DamageResult(
        DamageOutcome outcome,
        DamageRequest request,
        PlayerInfo victim,
        float requestedDamage,
        float appliedDamage,
        float remainingHealth,
        int hitScore,
        int killScore)
    {
        _outcome = outcome;
        _target = request != null ? request.Target : null;
        _victim = victim;
        _instigator = request != null ? request.Instigator : null;
        _sourceId = request != null ? request.SourceId : string.Empty;
        _sourceName = request != null ? request.SourceName : string.Empty;
        _sourceIconId = request != null ? request.SourceIconId : string.Empty;
        _sourceWeaponCategory = request != null ? request.SourceWeaponCategory : null;
        _bodyPart = request != null ? request.BodyPart : BodyPart.None;
        _killReasons = (request != null ? request.KillReasons : DamageKillReason.None) |
            KillReasonRegistry.EvaluateImpact(_bodyPart);
        _requestedDamage = requestedDamage;
        _appliedDamage = appliedDamage;
        if (request == null || request.RagdollImpulseFinalized)
        {
            _ragdollImpulse = request != null ? request.RagdollImpulse : 21f;
        }
        else if (request.SourceWeaponCategory == WeaponCategory.Throwable)
        {
            _ragdollImpulse = request.RagdollImpulse;
        }
        else
        {
            _ragdollImpulse = request.RagdollImpulse *
                Mathf.Clamp(appliedDamage / 35f, 0.45f, 1.5f);
        }
        _remainingHealth = remainingHealth;
        _hitDistance = request != null ? request.HitDistance : 0f;
        _hitPoint = request != null ? request.HitPoint : Vector3.zero;
        _hasHitPoint = request != null && request.HasHitPoint;
        _hitDirection = request != null ? request.HitDirection : Vector3.zero;
        _hitScore = hitScore;
        _killScore = killScore;
        _allowFriendlyFire = request != null && request.AllowFriendlyFire;
    }
}
