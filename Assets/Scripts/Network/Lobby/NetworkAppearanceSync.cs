using System;
using System.Collections.Generic;
using UnityEngine;

public static class NetworkAppearanceSync
{
    private static string _lastSignature = string.Empty;

    public static bool Report(string modelId)
    {
        if (!NetworkRoomHost.IsAllowedModelId(modelId))
        {
            return false;
        }
        NetworkMgr mgr = NetworkMgr.Existing;
        if (mgr == null || mgr.Role == NetworkRole.Offline ||
            !mgr.IsInRoomLobby)
        {
            return false;
        }
        if (mgr.IsHost)
        {
            return mgr.UpdateHostModel(modelId);
        }
        return mgr.SendToHost(NetMessageId.AppearanceUpdate,
            NetProtocol.EncodeAppearanceUpdate(modelId));
    }

    public static bool TryReportDisplayName()
    {
        NetworkMgr mgr = NetworkMgr.Existing;
        if (mgr == null || mgr.Role == NetworkRole.Offline ||
            !mgr.IsInRoomLobby || string.IsNullOrWhiteSpace(mgr.LocalParticipantId))
        {
            return false;
        }
        string name = LocalPlayerNameService.CurrentName;
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }
        IReadOnlyList<NetParticipantEntry> roster = mgr.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            NetParticipantEntry entry = roster[i];
            if (entry != null &&
                string.Equals(entry.ParticipantId, mgr.LocalParticipantId, StringComparison.Ordinal) &&
                string.Equals(entry.DisplayName, name.Trim(), StringComparison.Ordinal))
            {
                return false;
            }
        }
        return mgr.UpdateDisplayName(name);
    }

    public static bool TryReportDetail()
    {
        NetworkMgr mgr = NetworkMgr.Existing;
        if (mgr == null || mgr.Role == NetworkRole.Offline ||
            !mgr.IsInRoomLobby)
        {
            return false;
        }
        string modelId = ResolveReportModelId();
        NetAppearanceDetailMessage detail = BuildLocalDetail(mgr, modelId);
        byte[] payload = NetProtocol.EncodeAppearanceDetail(detail);
        string signature = Convert.ToBase64String(payload);
        if (string.Equals(signature, _lastSignature, StringComparison.Ordinal))
        {
            return false;
        }
        _lastSignature = signature;
        if (mgr.IsHost)
        {
            mgr.UpdateHostAvatarId(detail.AvatarId);
            NetworkAppearanceRelay.ApplyLocal(detail);
            mgr.BroadcastToParticipants(NetMessageId.AppearanceDetail, payload);
            return true;
        }
        return mgr.SendToHost(NetMessageId.AppearanceDetail, payload);
    }

    private static string ResolveReportModelId()
    {
        AccountDataService account = AccountDataService.Current;
        string savedModelId = account != null ? account.LastModelId : string.Empty;
        if (NetworkRoomHost.IsAllowedModelId(savedModelId))
        {
            return savedModelId;
        }
        LobbyCharacterModelCtrl models =
            UnityEngine.Object.FindFirstObjectByType<LobbyCharacterModelCtrl>();
        if (models && NetworkRoomHost.IsAllowedModelId(models.CurrentModelId))
        {
            return models.CurrentModelId;
        }
        return NetworkRoomHost.ResolveAllowedModelId(null);
    }

    private static NetAppearanceDetailMessage BuildLocalDetail(
        NetworkMgr mgr,
        string modelId)
    {
        string accessories = string.Empty;
        string loadout = string.Empty;
        try
        {
            accessories = JsonUtility.ToJson(AccountDataService.Current.Accessories);
            loadout = JsonUtility.ToJson(
                PlayerLoadoutProfileService.Instance.CreateSnapshot());
        }
        catch (Exception exception)
        {
            Debug.LogWarning("联机外观快照生成失败：" + exception.Message);
        }
        return new NetAppearanceDetailMessage(
            mgr.LocalParticipantId,
            modelId,
            AccountDataService.Current.GloveSkinResourceId,
            accessories,
            loadout,
            AccountDataService.Current.AvatarId);
    }

    public static void NotifyProfileChanged()
    {
        Reset();
        TryReportDisplayName();
        TryReportDetail();
    }

    public static void Reset()
    {
        _lastSignature = string.Empty;
    }
}
