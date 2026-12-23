using UnityEngine;

[DisallowMultipleComponent]
public sealed class BloodMistVisual : MonoBehaviour
{
    public const string ResourceId = "effect.impact.blood_mist";

    private ParticleSystem[] _particles;

    public bool IsAlive
    {
        get
        {
            if (_particles == null)
            {
                return false;
            }
            for (int i = 0; i < _particles.Length; i++)
            {
                if (_particles[i] && _particles[i].IsAlive(false))
                {
                    return true;
                }
            }
            return false;
        }
    }

    private void Awake()
    {
        _particles = GetComponentsInChildren<ParticleSystem>(true);
    }

    public void Play(Vector3 hitPoint)
    {
        _particles ??= GetComponentsInChildren<ParticleSystem>(true);
        uint seed = unchecked((uint)(Mathf.RoundToInt(hitPoint.x * 1000f) * 73856093 ^
            Mathf.RoundToInt(hitPoint.y * 1000f) * 19349663 ^
            Mathf.RoundToInt(hitPoint.z * 1000f) * 83492791));
        for (int i = 0; i < _particles.Length; i++)
        {
            ParticleSystem particle = _particles[i];
            particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            particle.useAutoRandomSeed = false;
            particle.randomSeed = (seed + (uint)i) | 1u;
            particle.Play(false);
        }
    }

    public static bool CanShow(DamageResult result)
    {
        return result != null && result.WasApplied && result.HasHitPoint;
    }
}
