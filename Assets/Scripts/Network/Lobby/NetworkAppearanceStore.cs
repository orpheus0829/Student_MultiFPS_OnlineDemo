using System;
using System.Collections.Generic;
using UnityEngine;

public static class NetworkAppearanceStore
{
    private static readonly Dictionary<string, NetAppearanceDetailMessage> Details =
        new Dictionary<string, NetAppearanceDetailMessage>(StringComparer.Ordinal);

    public static IReadOnlyDictionary<string, NetAppearanceDetailMessage> Entries
    {
        get { return Details; }
    }

    public static void Set(NetAppearanceDetailMessage detail)
    {
        if (detail == null || string.IsNullOrWhiteSpace(detail.ParticipantId))
        {
            return;
        }
        Details[detail.ParticipantId] = detail;
    }

    public static bool TryGet(string participantId, out NetAppearanceDetailMessage detail)
    {
        if (string.IsNullOrEmpty(participantId))
        {
            detail = null;
            return false;
        }
        return Details.TryGetValue(participantId, out detail);
    }

    public static T Deserialize<T>(string json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }
        try
        {
            return JsonUtility.FromJson<T>(json);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("联机外观快照解析失败：" + exception.Message);
            return null;
        }
    }

    public static void Clear()
    {
        Details.Clear();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        Details.Clear();
    }
}
