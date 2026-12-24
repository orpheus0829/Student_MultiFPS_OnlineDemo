using System;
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
            mgr.State != NetworkState.Lobby)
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

    public static bool TryReportDetail()
    {
        NetworkMgr mgr = NetworkMgr.Existing;
        if (mgr == null || mgr.Role == NetworkRole.Offline ||
            mgr.State != NetworkState.Lobby)
        {
            return false;
        }
        string modelId = AccountDataService.Current.LastModelId;
        if (!NetworkRoomHost.IsAllowedModelId(modelId))
        {
            return false;
        }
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
            NetworkAppearanceRelay.ApplyLocal(detail);
            mgr.BroadcastToParticipants(NetMessageId.AppearanceDetail, payload);
            return true;
        }
        return mgr.SendToHost(NetMessageId.AppearanceDetail, payload);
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
            loadout);
    }

    public static void Reset()
    {
        _lastSignature = string.Empty;
    }
}
