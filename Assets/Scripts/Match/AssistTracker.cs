using System.Collections.Generic;
using UnityEngine;

public sealed class AssistTracker
{
    private const float AssistThreshold = 0.25f;

    private readonly Dictionary<MatchParticipant, VictimDamageLedger> _damageByVictim =
        new Dictionary<MatchParticipant, VictimDamageLedger>();
    private readonly List<MatchParticipant> _resolved = new List<MatchParticipant>();

    public void RecordDamage(
        MatchParticipant attacker,
        MatchParticipant victim,
        float appliedDamage,
        float victimMaxHealth)
    {
        if (attacker == null || victim == null || attacker == victim ||
            appliedDamage <= 0f || victimMaxHealth <= 0f)
        {
            return;
        }

        if (!_damageByVictim.TryGetValue(victim, out VictimDamageLedger ledger))
        {
            ledger = new VictimDamageLedger(victimMaxHealth);
            _damageByVictim.Add(victim, ledger);
        }

        ledger.MaxHealth = Mathf.Max(ledger.MaxHealth, victimMaxHealth);
        ledger.Attackers.TryGetValue(attacker, out float totalDamage);
        ledger.Attackers[attacker] = totalDamage + Mathf.Min(appliedDamage, victimMaxHealth);
    }

    public IReadOnlyList<MatchParticipant> ResolveAssists(
        MatchParticipant killer,
        MatchParticipant victim)
    {
        _resolved.Clear();
        if (victim == null || !_damageByVictim.TryGetValue(
            victim, out VictimDamageLedger ledger))
        {
            return _resolved;
        }

        float threshold = ledger.MaxHealth * AssistThreshold;
        foreach (KeyValuePair<MatchParticipant, float> entry in ledger.Attackers)
        {
            if (entry.Key == killer || entry.Value < threshold)
            {
                continue;
            }

            _resolved.Add(entry.Key);
        }

        _damageByVictim.Remove(victim);
        return _resolved;
    }

    private sealed class VictimDamageLedger
    {
        public readonly Dictionary<MatchParticipant, float> Attackers =
            new Dictionary<MatchParticipant, float>();
        public float MaxHealth;

        public VictimDamageLedger(float maxHealth)
        {
            MaxHealth = maxHealth;
        }
    }

    public void ClearVictim(MatchParticipant victim)
    {
        if (victim != null)
        {
            _damageByVictim.Remove(victim);
        }
    }

    public void Clear()
    {
        _damageByVictim.Clear();
        _resolved.Clear();
    }
}
