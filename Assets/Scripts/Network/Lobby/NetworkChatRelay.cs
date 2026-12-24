using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkChatRelay : MonoBehaviour
{
    public const string LobbyContext = "Lobby";
    public const string MatchContext = "Match";

    public static string ResolveContext(NetworkState state)
    {
        return state == NetworkState.InMatch ? MatchContext : LobbyContext;
    }

    private NetworkMgr _manager;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        _manager.HostPacketReceived += HandleHostPacketReceived;
        _manager.ClientPacketReceived += HandleClientPacketReceived;
        _manager.JoinedRoom += HandleJoinedRoom;
        _manager.Disconnected += HandleDisconnected;
    }

    private void OnDisable()
    {
        if (_manager == null)
        {
            return;
        }
        _manager.HostPacketReceived -= HandleHostPacketReceived;
        _manager.ClientPacketReceived -= HandleClientPacketReceived;
        _manager.JoinedRoom -= HandleJoinedRoom;
        _manager.Disconnected -= HandleDisconnected;
        _manager = null;
    }

    public static ChatEntry ToEntry(NetChatMessage message)
    {
        ChatChannel channel = ChatChannel.Global;
        if (message.Channel == (byte)ChatChannel.Team)
        {
            channel = ChatChannel.Team;
        }
        else if (message.Channel == (byte)ChatChannel.Notice)
        {
            channel = ChatChannel.Notice;
        }
        else if (message.Channel == (byte)ChatChannel.TeamNotice)
        {
            channel = ChatChannel.TeamNotice;
        }
        return new ChatEntry(message.SenderId, message.SenderName, message.Text,
            channel, message.Team, Time.unscaledTime);
    }

    public static NetChatMessage FromEntry(ChatEntry entry)
    {
        return new NetChatMessage(entry.SenderId, entry.SenderName, entry.Text,
            (byte)entry.Channel, entry.Team, entry.CreatedAt);
    }

    public static bool Submit(string context, string senderId, string senderName,
        string text, ChatChannel channel, int team)
    {
        NetworkMgr manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (manager == null || manager.Role == NetworkRole.Offline ||
            (!string.Equals(context, LobbyContext, StringComparison.Ordinal) &&
            !string.Equals(context, MatchContext, StringComparison.Ordinal)))
        {
            return false;
        }
        NetChatMessage message = new NetChatMessage(senderId, senderName, text,
            (byte)channel, team, Time.unscaledTime);
        byte[] payload = NetProtocol.EncodeChatMessage(message);
        if (manager.IsHost)
        {
            NetworkChatRelay relay = manager.GetComponent<NetworkChatRelay>();
            if (relay)
            {
                relay.Publish(context, message);
            }
            return true;
        }
        if (manager.IsClient)
        {
            return manager.SendToHost(NetMessageId.ChatSend, payload);
        }
        return false;
    }

    private void Publish(string context, NetChatMessage message)
    {
        LocalChatService.PublishFromHost(context, ToEntry(message));
        if (_manager != null)
        {
            _manager.BroadcastToParticipants(NetMessageId.ChatMessage,
                NetProtocol.EncodeChatMessage(message));
        }
    }

    private void HandleHostPacketReceived(NetworkParticipant participant, NetPacket packet)
    {
        if (participant == null || packet == null)
        {
            return;
        }
        if (packet.Type != NetMessageId.ChatSend)
        {
            return;
        }
        if (!NetProtocol.TryDecodeChatMessage(packet.Payload, 0,
            packet.Payload.Length, out NetChatMessage chat))
        {
            return;
        }
        NetChatMessage authoritative = new NetChatMessage(
            participant.ParticipantId, participant.DisplayName, chat.Text,
            chat.Channel, chat.Team, Time.unscaledTime);
        Publish(ResolveContext(_manager.State), authoritative);
    }

    private void HandleClientPacketReceived(NetPacket packet)
    {
        if (packet == null || packet.Type != NetMessageId.ChatMessage)
        {
            return;
        }
        if (!NetProtocol.TryDecodeChatMessage(packet.Payload, 0, packet.Payload.Length,
            out NetChatMessage message))
        {
            return;
        }
        LocalChatService.PublishFromHost(
            ResolveContext(_manager != null ? _manager.State : NetworkState.Lobby),
            ToEntry(message));
    }

    private void HandleJoinedRoom()
    {
        LocalChatService.Clear(LobbyContext);
        if (_manager != null && !string.IsNullOrWhiteSpace(_manager.RoomName))
        {
            LocalChatService.PublishNotice(LobbyContext, "已进入房间：" + _manager.RoomName);
        }
    }

    private void HandleDisconnected(NetDisconnectReason reason)
    {
        LocalChatService.Clear(LobbyContext);
        LocalChatService.Clear(MatchContext);
    }
}
