using System;

public enum KillFeedKind
{
    Neutral = 0,
    LocalKill = 1,
    Assist = 2
}

public enum KillFeedNameRelation
{
    Neutral,
    Self,
    Friendly,
    Hostile
}

[Serializable]
public struct KillFeedMessage
{
    private readonly PlayerInfo _killer;
    private readonly PlayerInfo _victim;
    private readonly string _killerName;
    private readonly string _victimName;
    private readonly string _weaponSpriteToken;
    private readonly DamageKillReason _killReasons;
    private readonly KillFeedKind _kind;
    private readonly KillFeedNameRelation _killerRelation;
    private readonly KillFeedNameRelation _victimRelation;

    public PlayerInfo Killer { get { return _killer; } }
    public PlayerInfo Victim { get { return _victim; } }

    public string KillerName
    {
        get
        {
            return _killerName;
        }
    }

    public string VictimName
    {
        get
        {
            return _victimName;
        }
    }

    public string WeaponSpriteToken
    {
        get
        {
            return _weaponSpriteToken;
        }
    }

    public bool IsHeadshot
    {
        get
        {
            return (_killReasons & DamageKillReason.Headshot) != 0;
        }
    }

    public DamageKillReason KillReasons { get { return _killReasons; } }

    public KillFeedKind Kind { get { return _kind; } }
    public KillFeedNameRelation KillerRelation { get { return _killerRelation; } }
    public KillFeedNameRelation VictimRelation { get { return _victimRelation; } }
    public KillFeedMessage(
        string killerName,
        string victimName,
        string weaponSpriteToken,
        bool isHeadshot)
    {
        _killer = null;
        _victim = null;
        _killerName = killerName;
        _victimName = victimName;
        _weaponSpriteToken = weaponSpriteToken;
        _killReasons = isHeadshot ? DamageKillReason.Headshot : DamageKillReason.None;
        _kind = KillFeedKind.Neutral;
        _killerRelation = KillFeedNameRelation.Neutral;
        _victimRelation = KillFeedNameRelation.Neutral;
    }

    public KillFeedMessage(
        string killerName,
        string victimName,
        string weaponSpriteToken,
        bool isHeadshot,
        KillFeedKind kind)
    {
        _killer = null;
        _victim = null;
        _killerName = killerName;
        _victimName = victimName;
        _weaponSpriteToken = weaponSpriteToken;
        _killReasons = isHeadshot ? DamageKillReason.Headshot : DamageKillReason.None;
        _kind = kind;
        _killerRelation = KillFeedNameRelation.Neutral;
        _victimRelation = KillFeedNameRelation.Neutral;
    }

    public KillFeedMessage(
        PlayerInfo killer,
        PlayerInfo victim,
        string weaponSpriteToken,
        bool isHeadshot,
        KillFeedKind kind)
    {
        _killer = killer;
        _victim = victim;
        _killerName = killer ? killer.PlayerName : string.Empty;
        _victimName = victim ? victim.PlayerName : string.Empty;
        _weaponSpriteToken = weaponSpriteToken;
        _killReasons = isHeadshot ? DamageKillReason.Headshot : DamageKillReason.None;
        _kind = kind;
        _killerRelation = KillFeedNameRelation.Neutral;
        _victimRelation = KillFeedNameRelation.Neutral;
    }

    public KillFeedMessage(
        string killerName,
        string victimName,
        string weaponSpriteToken,
        bool isHeadshot,
        KillFeedNameRelation killerRelation,
        KillFeedNameRelation victimRelation)
    {
        _killer = null;
        _victim = null;
        _killerName = killerName;
        _victimName = victimName;
        _weaponSpriteToken = weaponSpriteToken;
        _killReasons = isHeadshot ? DamageKillReason.Headshot : DamageKillReason.None;
        _kind = KillFeedKind.Neutral;
        _killerRelation = killerRelation;
        _victimRelation = victimRelation;
    }

    public KillFeedMessage(
        string killerName,
        string victimName,
        string weaponSpriteToken,
        DamageKillReason killReasons,
        KillFeedNameRelation killerRelation,
        KillFeedNameRelation victimRelation)
    {
        _killer = null;
        _victim = null;
        _killerName = killerName;
        _victimName = victimName;
        _weaponSpriteToken = weaponSpriteToken;
        _killReasons = killReasons;
        _kind = KillFeedKind.Neutral;
        _killerRelation = killerRelation;
        _victimRelation = victimRelation;
    }

    public KillFeedMessage(
        PlayerInfo killer,
        PlayerInfo victim,
        string weaponSpriteToken,
        DamageKillReason killReasons,
        KillFeedKind kind)
    {
        _killer = killer;
        _victim = victim;
        _killerName = killer ? killer.PlayerName : string.Empty;
        _victimName = victim ? victim.PlayerName : string.Empty;
        _weaponSpriteToken = weaponSpriteToken;
        _killReasons = killReasons;
        _kind = kind;
        _killerRelation = KillFeedNameRelation.Neutral;
        _victimRelation = KillFeedNameRelation.Neutral;
    }
}
