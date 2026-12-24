using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CharacterHealth : MonoBehaviour
{
    private static readonly List<CharacterHealth> ActiveActors = new List<CharacterHealth>();
    [Header("生命值")]
    [SerializeField, Min(1f), InspectorName("生命上限")] private float _maxHealth = 100f;

    private PlayerInfo _playerInfo;
    private PlayerLifeCtrl _lifeCtrl;
    private float _currentHealth;
    private float _nextRecoveryTime = float.PositiveInfinity;
    private bool _recoveryEnabled = true;
    private bool _isDead;
    private bool _isResolvingDamage;

    public float MaxHealth
    {
        get
        {
            return _maxHealth;
        }
    }

    public bool PreventLethalThrowableDamage { get; set; }

    public float CurrentHealth
    {
        get
        {
            return _currentHealth;
        }
    }

    public bool IsDead
    {
        get
        {
            return _isDead;
        }
    }

    public bool IsRecovering
    {
        get
        {
            return _recoveryEnabled && !_isDead && _currentHealth < _maxHealth &&
                GameplaySimulation.Time(this) >= _nextRecoveryTime;
        }
    }

    public bool RecoveryEnabled
    {
        get { return _recoveryEnabled; }
    }

    public PlayerInfo PlayerInfo
    {
        get
        {
            return _playerInfo;
        }
    }

    public event Action<float, float> HealthChanged;
    public event Action Died;
    public event Action<float> DamageTaken;

    public static IReadOnlyList<CharacterHealth> Actors
    {
        get { return ActiveActors; }
    }

    private void Awake()
    {
        TryGetComponent(out _playerInfo);
        TryGetComponent(out _lifeCtrl);
        ResetHealth();
        if (!TryGetComponent<AINoiseEmitter>(out _))
        {
            gameObject.AddComponent<AINoiseEmitter>();
        }
    }

    private void OnEnable()
    {
        if (!ActiveActors.Contains(this))
        {
            ActiveActors.Add(this);
        }
    }

    private void OnDisable()
    {
        ActiveActors.Remove(this);
    }

    private void Update()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(Update)))
        {
            return;
        }
        if (!_recoveryEnabled || _isDead || _isResolvingDamage ||
            _currentHealth >= _maxHealth ||
            GameplaySimulation.Time(this) < _nextRecoveryTime)
        {
            return;
        }

        float recoveryPerSecond = _maxHealth / RecoveryDuration;
        float recoveredHealth = Mathf.MoveTowards(
            _currentHealth,
            _maxHealth,
            recoveryPerSecond * GameplaySimulation.DeltaTime(this));
        if (Mathf.Approximately(recoveredHealth, _currentHealth))
        {
            return;
        }

        _currentHealth = recoveredHealth;
        HealthChanged?.Invoke(_currentHealth, _maxHealth);
    }

    public void ApplyNetworkHealth(ushort health)
    {
        bool wasDead = _isDead;
        _currentHealth = Mathf.Clamp(health, 0f, _maxHealth);
        _isDead = _currentHealth <= 0f;
        HealthChanged?.Invoke(_currentHealth, _maxHealth);
        if (!wasDead && _isDead)
        {
            Died?.Invoke();
        }
    }

    public void ApplyNetworkDamage(float damage)
    {
        bool wasKilled;
        float remainingHealth;
        ApplyDamage(damage, out wasKilled, out remainingHealth);
    }

    public void ResetHealth()
    {
        if (_isResolvingDamage)
        {
            return;
        }

        _currentHealth = Mathf.Max(1f, _maxHealth);
        _isDead = false;
        _nextRecoveryTime = float.PositiveInfinity;
        HealthChanged?.Invoke(_currentHealth, _maxHealth);
    }

    public CharacterHealthSimulationState CaptureSimulationState()
    {
        bool hasRecoveryTime = !float.IsInfinity(_nextRecoveryTime);
        return new CharacterHealthSimulationState
        {
            MaximumHealth = _maxHealth,
            CurrentHealth = _currentHealth,
            IsDead = _isDead,
            RecoveryEnabled = _recoveryEnabled,
            HasRecoveryTime = hasRecoveryTime,
            RecoveryTimeRemaining = hasRecoveryTime
                ? _nextRecoveryTime - GameplaySimulation.Time(this) : 0f
        };
    }

    public void RestoreSimulationState(CharacterHealthSimulationState state)
    {
        if (state == null || _isResolvingDamage)
        {
            return;
        }
        RestoreStateFields(state);
        HealthChanged?.Invoke(_currentHealth, _maxHealth);
    }

    private void RestoreStateFields(CharacterHealthSimulationState state)
    {
        _maxHealth = Mathf.Max(1f, state.MaximumHealth);
        _isDead = state.IsDead;
        _currentHealth = _isDead ? 0f : Mathf.Clamp(state.CurrentHealth, 0.001f, _maxHealth);
        _recoveryEnabled = state.RecoveryEnabled;
        _nextRecoveryTime = state.HasRecoveryTime
            ? GameplaySimulation.Time(this) + state.RecoveryTimeRemaining : float.PositiveInfinity;
    }

    internal void ApplySimulationDamage(CharacterHealthSimulationState state, float appliedDamage, bool wasKilled)
    {
        if (state == null || _isResolvingDamage) throw new InvalidOperationException("回放伤害状态无效或重入。");
        _isResolvingDamage = true;
        try
        {
            RestoreStateFields(state);
            if (appliedDamage > 0f) DamageTaken?.Invoke(appliedDamage);
            HealthChanged?.Invoke(_currentHealth, _maxHealth);
            if (wasKilled) Died?.Invoke();
        }
        finally
        {
            _isResolvingDamage = false;
        }
    }

    public void InitializeSimulationState(float maximumHealth, float currentHealth, bool alive)
    {
        RestoreSimulationState(new CharacterHealthSimulationState
        {
            MaximumHealth = maximumHealth,
            CurrentHealth = currentHealth,
            IsDead = !alive,
            RecoveryEnabled = _recoveryEnabled,
            HasRecoveryTime = _recoveryEnabled && alive && currentHealth < Mathf.Max(1f, maximumHealth),
            RecoveryTimeRemaining = RecoveryDelay
        });
    }

    public void SetMaximumHealth(float maximumHealth, bool refill = true)
    {
        _maxHealth = Mathf.Max(1f, maximumHealth);
        if (refill || _currentHealth > _maxHealth)
        {
            _currentHealth = _maxHealth;
            _isDead = false;
            _nextRecoveryTime = float.PositiveInfinity;
        }
        HealthChanged?.Invoke(_currentHealth, _maxHealth);
    }

    public void SetRecoveryEnabled(bool enabledRecovery)
    {
        if (_recoveryEnabled == enabledRecovery)
        {
            return;
        }

        _recoveryEnabled = enabledRecovery;
        _nextRecoveryTime = enabledRecovery && !_isDead && _currentHealth < _maxHealth
            ? GameplaySimulation.Time(this) + RecoveryDelay
            : float.PositiveInfinity;
        HealthChanged?.Invoke(_currentHealth, _maxHealth);
    }

    internal float ApplyDamage(
        float damage,
        out bool wasKilled,
        out float remainingHealth)
    {
        wasKilled = false;
        remainingHealth = _currentHealth;
        if (_isDead || _isResolvingDamage || damage <= 0f)
        {
            return 0f;
        }

        _isResolvingDamage = true;
        float oldHealth = _currentHealth;
        _currentHealth = Mathf.Max(0f, _currentHealth - damage);
        float appliedDamage = oldHealth - _currentHealth;
        _nextRecoveryTime = _recoveryEnabled
            ? GameplaySimulation.Time(this) + RecoveryDelay
            : float.PositiveInfinity;
        if (_currentHealth <= 0f)
        {
            _isDead = true;
            wasKilled = true;
        }

        remainingHealth = _currentHealth;
        try
        {
            DamageTaken?.Invoke(appliedDamage);
            HealthChanged?.Invoke(_currentHealth, _maxHealth);
            if (wasKilled)
            {
                Died?.Invoke();
            }
        }
        finally
        {
            _isResolvingDamage = false;
        }

        return appliedDamage;
    }

    private void OnValidate()
    {
        _maxHealth = Mathf.Max(1f, _maxHealth);
    }

    private float RecoveryDelay
    {
        get
        {
            PlayerDataSO data = _lifeCtrl ? _lifeCtrl.PlayerData : null;
            return data ? Mathf.Max(0f, data.HealthRecoveryDelay) : 5f;
        }
    }

    private float RecoveryDuration
    {
        get
        {
            PlayerDataSO data = _lifeCtrl ? _lifeCtrl.PlayerData : null;
            return data ? Mathf.Max(0.1f, data.HealthRecoveryDuration) : 6f;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        ActiveActors.Clear();
    }
}
