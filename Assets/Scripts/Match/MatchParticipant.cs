using UnityEngine;

public sealed class MatchParticipant
{
    private readonly int _slot;
    private readonly int _team;
    private readonly bool _isAI;
    private readonly bool _isLocalPlayer;
    private readonly string _participantId;
    private readonly string _configuredName;
    private readonly string _configuredModelId;
    private readonly string _avatarId;
    private readonly PlayerLoadoutSnapshot _loadout;
    private string _selectedPrimaryWeaponResourceId;
    private PlayerInfo _info;
    private CharacterHealth _health;
    private int _kills;
    private int _headshotKills;
    private int _currentKillStreak;
    private int _bestKillStreak;
    private int _deaths;
    private int _assists;
    private int _score;
    private long _scoreReachedSequence;
    private bool _isAlive;

    public int Slot { get { return _slot; } }
    public int Team { get { return _team; } }
    public bool IsAI { get { return _isAI; } }
    public bool IsLocalPlayer { get { return _isLocalPlayer; } }
    public string ParticipantId { get { return _participantId ?? string.Empty; } }
    public string ConfiguredName { get { return _configuredName; } }
    public string ConfiguredModelId { get { return _configuredModelId; } }
    public string AvatarId { get { return _avatarId; } }
    public string SelectedPrimaryWeaponResourceId
    {
        get { return _selectedPrimaryWeaponResourceId ?? string.Empty; }
    }
    public PlayerLoadoutSnapshot Loadout { get { return _loadout; } }
    public PlayerInfo Info { get { return _info; } }
    public CharacterHealth Health { get { return _health; } }
    public int Kills { get { return _kills; } }
    public int HeadshotKills { get { return _headshotKills; } }
    public int BestKillStreak { get { return _bestKillStreak; } }
    public int Deaths { get { return _deaths; } }
    public int Assists { get { return _assists; } }
    public int Score { get { return _score; } }
    public long ScoreReachedSequence { get { return _scoreReachedSequence; } }
    public bool IsAlive { get { return _isAlive; } }
    public bool IsBound { get { return _info; } }

    internal MatchParticipant(MatchSlotConfig slot)
    {
        _slot = slot.Slot;
        _team = slot.Team;
        _isAI = slot.IsAI;
        _isLocalPlayer = slot.IsLocalPlayer;
        _participantId = slot.ParticipantId ?? string.Empty;
        _configuredName = slot.DisplayName;
        _configuredModelId = slot.ModelId;
        _avatarId = slot.AvatarId;
        _loadout = slot.Loadout;
        _selectedPrimaryWeaponResourceId = !_isAI && _loadout != null
            ? _loadout.RegularPrimaryResourceId : string.Empty;
    }

    internal void CaptureSelectedPrimaryWeapon(string resourceId)
    {
        if (string.IsNullOrWhiteSpace(_selectedPrimaryWeaponResourceId))
            _selectedPrimaryWeaponResourceId = resourceId ?? string.Empty;
    }

    internal void Bind(PlayerInfo info, CharacterHealth health)
    {
        _info = info;
        _health = health;
        _isAlive = health && !health.IsDead;
    }

    internal void ApplyNetworkStats(int kills, int deaths, int assists, int score)
    {
        _kills = Mathf.Max(0, kills);
        _deaths = Mathf.Max(0, deaths);
        _assists = Mathf.Max(0, assists);
        _score = Mathf.Max(0, score);
    }

    internal void ApplyNetworkDetailedStats(int kills, int headshotKills,
        int bestKillStreak, int deaths, int assists, int score)
    {
        ApplyNetworkStats(kills, deaths, assists, score);
        _headshotKills = Mathf.Max(0, headshotKills);
        _bestKillStreak = Mathf.Max(0, bestKillStreak);
    }

    internal void Unbind()
    {
        _info = null;
        _health = null;
        _isAlive = false;
    }

    internal void AddKill(int score)
    {
        RecordKill(score, false);
    }

    internal void RecordKill(int score, bool headshot)
    {
        _kills++;
        if (headshot) _headshotKills++;
        _currentKillStreak++;
        _bestKillStreak = Mathf.Max(_bestKillStreak, _currentKillStreak);
        _score += Mathf.Max(0, score);
    }

    internal void RecordScoreReached(long sequence)
    {
        _scoreReachedSequence = sequence;
    }

    internal void AddDeath()
    {
        _deaths++;
        _currentKillStreak = 0;
    }

    internal void MarkDead()
    {
        _isAlive = false;
    }

    internal void AddAssist(int score)
    {
        _assists++;
        _score += Mathf.Max(0, score);
    }

    internal void AddScore(int score)
    {
        _score += score;
    }

    internal void MarkAlive()
    {
        _isAlive = _health && !_health.IsDead;
    }

    internal void ApplyNetworkAliveState(bool alive)
    {
        _isAlive = alive && (!_health || !_health.IsDead);
    }
}

public sealed class KillAwardedEvent
{
    public MatchParticipant Killer { get; private set; }
    public MatchParticipant KillerActor { get; private set; }
    public MatchParticipant Victim { get; private set; }
    public string WeaponName { get; private set; }
    public string WeaponId { get; private set; }
    public bool WasHeadshot { get; private set; }
    public DamageKillReason KillReasons { get; private set; }
    public WeaponCategory? WeaponCategory { get; private set; }
    public float HitDistance { get; private set; }
    public double OccurredAt { get; private set; }
    public int RoundIndex { get; private set; }

    public KillAwardedEvent(
        MatchParticipant killer,
        MatchParticipant victim,
        string weaponId,
        string weaponName,
        bool wasHeadshot,
        WeaponCategory? weaponCategory = null,
        float hitDistance = 0f,
        double occurredAt = 0d,
        int roundIndex = 0)
        : this(killer, victim, weaponId, weaponName, wasHeadshot,
            weaponCategory, hitDistance, occurredAt, roundIndex, killer, DamageKillReason.None)
    {
    }

    public KillAwardedEvent(
        MatchParticipant killer,
        MatchParticipant victim,
        string weaponId,
        string weaponName,
        bool wasHeadshot,
        WeaponCategory? weaponCategory,
        float hitDistance,
        double occurredAt,
        int roundIndex,
        DamageKillReason killReasons)
        : this(killer, victim, weaponId, weaponName, wasHeadshot,
            weaponCategory, hitDistance, occurredAt, roundIndex, killer, killReasons)
    {
    }

    public KillAwardedEvent(
        MatchParticipant killer,
        MatchParticipant victim,
        string weaponId,
        string weaponName,
        bool wasHeadshot,
        WeaponCategory? weaponCategory,
        float hitDistance,
        double occurredAt,
        int roundIndex,
        MatchParticipant killerActor)
        : this(killer, victim, weaponId, weaponName, wasHeadshot,
            weaponCategory, hitDistance, occurredAt, roundIndex, killerActor,
            DamageKillReason.None)
    {
    }

    public KillAwardedEvent(
        MatchParticipant killer,
        MatchParticipant victim,
        string weaponId,
        string weaponName,
        bool wasHeadshot,
        WeaponCategory? weaponCategory,
        float hitDistance,
        double occurredAt,
        int roundIndex,
        MatchParticipant killerActor,
        DamageKillReason killReasons)
    {
        Killer = killer;
        KillerActor = killerActor ?? killer;
        Victim = victim;
        WeaponId = weaponId ?? string.Empty;
        WeaponName = weaponName ?? string.Empty;
        WasHeadshot = wasHeadshot;
        KillReasons = killReasons | (wasHeadshot ? DamageKillReason.Headshot : DamageKillReason.None);
        WeaponCategory = weaponCategory;
        HitDistance = Mathf.Max(0f, hitDistance);
        OccurredAt = occurredAt;
        RoundIndex = Mathf.Max(0, roundIndex);
    }
}

public sealed class AssistAwardedEvent
{
    public PlayerInfo Assister { get; private set; }
    public PlayerInfo Victim { get; private set; }
    public string WeaponName { get; private set; }

    public AssistAwardedEvent(PlayerInfo assister, PlayerInfo victim, string weaponName)
    {
        Assister = assister;
        Victim = victim;
        WeaponName = weaponName ?? string.Empty;
    }
}
