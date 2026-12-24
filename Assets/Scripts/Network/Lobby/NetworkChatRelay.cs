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
        LocalChatService.SubmitInterceptor = HandleSubmitRequested;
        LocalChatService.SignalInterceptor = HandleSignalNotice;
        _manager.HostPacketReceived += HandleHostPacketReceived;
        _manager.ClientPacketReceived += HandleClientPacketReceived;
        _manager.JoinedRoom += HandleJoinedRoom;
        _manager.Disconnected += HandleDisconnected;
    }

    private void OnDisable()
    {
        if (LocalChatService.SubmitInterceptor == HandleSubmitRequested)
        {
            LocalChatService.SubmitInterceptor = null;
        }
        if (LocalChatService.SignalInterceptor == HandleSignalNotice)
        {
            LocalChatService.SignalInterceptor = null;
        }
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

    private bool HandleSubmitRequested(string context, string senderId, string senderName,
        string text, ChatChannel channel, int team)
    {
        if (_manager == null || _manager.Role == NetworkRole.Offline ||
            (!string.Equals(context, LobbyContext, StringComparison.Ordinal) &&
            !string.Equals(context, MatchContext, StringComparison.Ordinal)))
        {
            return false;
        }
        if (_manager.IsHost)
        {
            Publish(context, senderId, senderName, text, channel, team);
            return true;
        }
        NetChatMessage message = new NetChatMessage(senderId, senderName, text,
            (byte)channel, team, Time.unscaledTime);
        return _manager.SendToHost(NetMessageId.ChatSend,
            NetProtocol.EncodeChatMessage(message));
    }

    private bool HandleSignalNotice(string context, string text, int team)
    {
        if (_manager == null || _manager.Role == NetworkRole.Offline ||
            (!string.Equals(context, LobbyContext, StringComparison.Ordinal) &&
            !string.Equals(context, MatchContext, StringComparison.Ordinal)))
        {
            return false;
        }
        ChatChannel channel = context == MatchContext
            ? ChatChannel.TeamNotice : ChatChannel.Notice;
        if (_manager.IsHost)
        {
            Publish(context, string.Empty, string.Empty, text, channel, team);
            return true;
        }
        NetChatMessage message = new NetChatMessage(string.Empty, string.Empty, text,
            (byte)channel, team, Time.unscaledTime);
        return _manager.SendToHost(NetMessageId.SignalRequest,
            NetProtocol.EncodeChatMessage(message));
    }

    private void Publish(string context, string senderId, string senderName,
        string text, ChatChannel channel, int team)
    {
        NetChatMessage message = new NetChatMessage(senderId, senderName, text,
            (byte)channel, team, Time.unscaledTime);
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
        if (packet.Type == NetMessageId.SignalRequest)
        {
            if (!NetProtocol.TryDecodeChatMessage(packet.Payload, 0,
                packet.Payload.Length, out NetChatMessage notice))
            {
                return;
            }
            ChatChannel channel = notice.Channel == (byte)ChatChannel.TeamNotice
                ? ChatChannel.TeamNotice : ChatChannel.Notice;
            Publish(ResolveContext(_manager.State), string.Empty, string.Empty,
                notice.Text, channel, notice.Team);
            return;
        }
        if (packet.Type != NetMessageId.ChatSend)
        {
            return;
        }
        string context = ResolveContext(_manager.State);
        if (NetProtocol.TryDecodeChatMessage(packet.Payload, 0,
            packet.Payload.Length, out NetChatMessage chat))
        {
            ChatChannel channel = chat.Channel == (byte)ChatChannel.Team
                ? ChatChannel.Team : ChatChannel.Global;
            Publish(context, participant.ParticipantId, participant.DisplayName,
                chat.Text, channel, chat.Team);
            return;
        }
        if (!NetProtocol.TryDecodeChatSend(packet.Payload, 0,
            packet.Payload.Length, out string text))
        {
            return;
        }
        Publish(context, participant.ParticipantId, participant.DisplayName,
            text, ChatChannel.Global, -1);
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
