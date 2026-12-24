using System;

public static class NetworkAppearanceSync
{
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
}
