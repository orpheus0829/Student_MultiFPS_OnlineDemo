using UnityEngine;

public static class MatchReplaySwitch
{
    public const string EnabledKey = "GunDemo.Game.MatchReplaySystem";

    public static bool Enabled
    {
        get { return PlayerPrefs.GetInt(EnabledKey, 1) != 0; }
    }

    public static void SetEnabled(bool enabled)
    {
        PlayerPrefs.SetInt(EnabledKey, enabled ? 1 : 0);
        PlayerPrefs.Save();
    }
}
