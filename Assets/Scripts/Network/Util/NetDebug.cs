using UnityEngine;

public static class NetDebug
{
    public static bool Enabled = false;

    public static void Log(string message)
    {
        if (Enabled)
        {
            Debug.Log("[Net] " + message);
        }
    }

    public static void Warn(string message)
    {
        if (Enabled)
        {
            Debug.LogWarning("[Net] " + message);
        }
    }
}
