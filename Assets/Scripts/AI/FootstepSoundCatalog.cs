using System;
using UnityEngine;

public sealed class FootstepSoundCatalog : ScriptableObject
{
    private const int ConcreteIndex = 0;
    private const int GrassIndex = 1;
    private const int GravelIndex = 2;
    private const int SandIndex = 3;
    private const float CombatWalkPitch = 1.18f;
    private const float CombatSprintPitch = 1.516f;
    private const float CombatWalkInterval = 0.544f;
    private const float CombatSprintInterval = 0.365f;
    private const float LobbyWalkPitch = 1.174f;
    private const float LobbySprintPitch = 1.529f;
    private const float LobbyWalkInterval = 0.547f;
    private const float LobbySprintInterval = 0.442f;

    [SerializeField] private FootstepSoundSet[] _soundSets;
    public int SoundSetCount => _soundSets?.Length ?? 0;

    public float GetPitch(bool running, bool lobby)
    {
        return lobby ? running ? LobbySprintPitch : LobbyWalkPitch
            : running ? CombatSprintPitch : CombatWalkPitch;
    }

    public float GetInterval(bool running, bool lobby)
    {
        return lobby ? running ? LobbySprintInterval : LobbyWalkInterval
            : running ? CombatSprintInterval : CombatWalkInterval;
    }

    public int GetSoundSetIndex(string sceneName)
    {
        return GetSoundSetIndex(sceneName, false);
    }

    public int GetSoundSetIndex(string sceneName, bool shootingRange)
    {
        if (shootingRange)
        {
            return SandIndex;
        }
        if (string.Equals(sceneName, "example", StringComparison.OrdinalIgnoreCase))
        {
            return SandIndex;
        }
        if (string.Equals(sceneName, "BattleField2", StringComparison.OrdinalIgnoreCase))
        {
            return SandIndex;
        }
        if (string.Equals(sceneName, "BattleField3", StringComparison.OrdinalIgnoreCase))
        {
            return GravelIndex;
        }
        return ConcreteIndex;
    }

    public string GetResourceId(bool running, int stepIndex)
    {
        return GetResourceId(string.Empty, running, stepIndex);
    }

    public string GetResourceId(string sceneName, bool running, int stepIndex)
    {
        return GetResourceId(sceneName, running, stepIndex, false);
    }

    public string GetResourceId(int soundSetIndex, bool running, bool crouching)
    {
        if (soundSetIndex < 0 || soundSetIndex >= SoundSetCount)
        {
            return string.Empty;
        }
        return _soundSets[soundSetIndex].GetResourceId(running, crouching);
    }

    public string GetResourceId(string sceneName, bool running, int stepIndex, bool shootingRange)
    {
        return GetResourceId(sceneName, running, stepIndex, shootingRange, false);
    }

    public string GetResourceId(string sceneName, bool running, int stepIndex,
        bool shootingRange, bool crouching)
    {
        if (SoundSetCount == 0)
        {
            return string.Empty;
        }
        int index = GetSoundSetIndex(sceneName, shootingRange);
        FootstepSoundSet set = index < SoundSetCount ? _soundSets[index] : null;
        return set != null ? set.GetResourceId(running, crouching) : string.Empty;
    }
}

