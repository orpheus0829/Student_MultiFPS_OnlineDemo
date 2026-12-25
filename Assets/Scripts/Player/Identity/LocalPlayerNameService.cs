using System;
using UnityEngine;

public static class LocalPlayerNameService
{
    private const string PlayerPrefsKey = "gundemo.local_player.name.v1";
    private const int MaxLength = 16;

    public static event Action<string> Changed;

    public static string CurrentName
    {
        get
        {
            AccountDataService account = AccountDataService.Current;
            if (string.IsNullOrWhiteSpace(account.Nickname) &&
                account.AccountId == AccountDataService.OfflineAccountId &&
                PlayerPrefs.HasKey(PlayerPrefsKey))
            {
                account.SetNickname(PlayerPrefs.GetString(PlayerPrefsKey));
            }
            return account.Nickname;
        }
    }

    public static bool HasName
    {
        get { return !string.IsNullOrWhiteSpace(CurrentName); }
    }

    public static bool TrySetName(string value)
    {
        string normalized = value == null ? string.Empty : value.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > MaxLength)
        {
            return false;
        }

        AccountDataService account = AccountDataService.Current;
        if (!account.SetNickname(normalized)) return false;
        ApplyToActiveLocalPlayer();
        Changed?.Invoke(normalized);
        NetworkAppearanceSync.NotifyProfileChanged();
        return true;
    }

    public static void ApplyToActiveLocalPlayer()
    {
        if (!HasName || !RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity identity) ||
            !identity.PlayerInfo)
        {
            return;
        }

        identity.PlayerInfo.SetPlayerName(CurrentName);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRuntime()
    {
        Changed = null;
    }
}
