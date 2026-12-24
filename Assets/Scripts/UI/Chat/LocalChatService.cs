using System;
using System.Collections.Generic;
using UnityEngine;

public enum ChatChannel
{
    Global,
    Team,
    Notice,
    TeamNotice
}

public readonly struct ChatEntry
{
    public readonly string SenderId;
    public readonly string SenderName;
    public readonly string Text;
    public readonly ChatChannel Channel;
    public readonly int Team;
    public readonly float CreatedAt;

    public ChatEntry(string senderId, string senderName, string text, ChatChannel channel,
        int team, float createdAt)
    {
        SenderId = senderId;
        SenderName = senderName;
        Text = text;
        Channel = channel;
        Team = team;
        CreatedAt = createdAt;
    }
}

public static class LocalChatService
{
    public const int MaxEntries = 15;
    private static readonly Dictionary<string, List<ChatEntry>> Records =
        new Dictionary<string, List<ChatEntry>>(StringComparer.Ordinal);

    public static event Action<string> Changed;

    public static Func<string, string, string, string, ChatChannel, int, bool> SubmitInterceptor;

    public static Func<string, string, int, bool> SignalInterceptor;

    public static IReadOnlyList<ChatEntry> GetRecords(string context)
    {
        return Records.TryGetValue(context, out List<ChatEntry> entries)
            ? entries : Array.Empty<ChatEntry>();
    }

    public static void SubmitLocal(string context, string senderId, string senderName,
        string text, ChatChannel channel, int team)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        string trimmed = text.Trim();
        if (SubmitInterceptor != null &&
            SubmitInterceptor(context, senderId, senderName, trimmed, channel, team))
        {
            return;
        }
        PublishFromHost(context, new ChatEntry(senderId, senderName,
            trimmed, channel, team, Time.unscaledTime));
    }

    public static void PublishNotice(string context, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        PublishFromHost(context, new ChatEntry(string.Empty, string.Empty,
            text.Trim(), ChatChannel.Notice, -1, Time.unscaledTime));
    }

    public static void PublishFromHost(string context, ChatEntry entry)
    {
        if (string.IsNullOrWhiteSpace(context) || string.IsNullOrWhiteSpace(entry.Text)) return;
        if (!Records.TryGetValue(context, out List<ChatEntry> entries))
        {
            entries = new List<ChatEntry>(MaxEntries);
            Records.Add(context, entries);
        }
        entries.Add(entry);
        if (entries.Count > MaxEntries) entries.RemoveAt(0);
        Changed?.Invoke(context);
    }

    public static void PublishSignalNotice(string context, string text, int team)
    {
        if (SignalInterceptor != null && SignalInterceptor(context, text, team))
        {
            return;
        }
        PublishFromHost(context, new ChatEntry(string.Empty, string.Empty, text,
            context == "Lobby" ? ChatChannel.Notice : ChatChannel.TeamNotice,
            team, Time.unscaledTime));
    }

    public static void Clear(string context)
    {
        if (Records.Remove(context)) Changed?.Invoke(context);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        Records.Clear();
        Changed = null;
        SubmitInterceptor = null;
        SignalInterceptor = null;
    }
}
