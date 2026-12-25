using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkReplayTransfer : MonoBehaviour
{
    private const byte BestChannel = 0;
    private const byte PersonalChannel = 1;

    private sealed class Incoming
    {
        public uint TotalLength;
        public byte[] Data;
    }

    private sealed class OutgoingChunk
    {
        public byte[] Payload;
        public string ParticipantId;
        public bool Complete;
    }

    private readonly Dictionary<byte, Incoming> _incoming =
        new Dictionary<byte, Incoming>();
    private readonly Queue<OutgoingChunk> _outgoing = new Queue<OutgoingChunk>();
    private NetworkMgr _manager;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager != null)
        {
            _manager.ClientPacketReceived += HandleClientPacket;
            _manager.StateChanged += HandleStateChanged;
        }
    }

    private void OnDisable()
    {
        if (_manager != null)
        {
            _manager.ClientPacketReceived -= HandleClientPacket;
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
        _incoming.Clear();
        _outgoing.Clear();
    }

    private void Update()
    {
        if (_outgoing.Count == 0 || _manager == null || !_manager.IsHost)
        {
            return;
        }
        int budget = 8;
        while (budget-- > 0 && _outgoing.Count > 0)
        {
            OutgoingChunk chunk = _outgoing.Dequeue();
            NetMessageId type = chunk.Complete
                ? NetMessageId.ReplayComplete : NetMessageId.ReplayChunk;
            if (string.IsNullOrEmpty(chunk.ParticipantId))
            {
                _manager.BroadcastToParticipants(type, chunk.Payload);
            }
            else
            {
                _manager.SendToParticipantId(chunk.ParticipantId,
                    type, chunk.Payload);
            }
        }
    }

    public void BeginHostTransfer()
    {
        if (_manager == null || !_manager.IsHost)
        {
            return;
        }
        MatchManager match = MatchManager.Instance;
        if (!match)
        {
            return;
        }
        _outgoing.Clear();
        MatchReplayClip best = match.BestReplayClip;
        if (best != null && best.IsValid)
        {
            Send(BestChannel, best, null);
        }
        else
        {
            SendComplete(BestChannel, null);
        }
        IReadOnlyDictionary<int, MatchReplayClip> personal = match.PersonalReplayClips;
        if (personal == null)
        {
            return;
        }
        IReadOnlyList<MatchParticipant> roster = match.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            MatchParticipant participant = roster[i];
            if (participant == null || participant.IsAI ||
                string.IsNullOrEmpty(participant.ParticipantId) ||
                !personal.TryGetValue(participant.Slot, out MatchReplayClip clip) ||
                clip == null || !clip.IsValid)
            {
                continue;
            }
            Send(PersonalChannel, clip, participant.ParticipantId);
        }
    }

    private void Send(byte channel, MatchReplayClip clip, string participantId)
    {
        byte[] data = Serialize(clip);
        if (data == null || data.Length == 0)
        {
            return;
        }
        int chunkSize = NetConstants.MaxReplayChunkSize;
        uint total = (uint)data.Length;
        uint offset = 0;
        while (offset < total)
        {
            int count = (int)Math.Min(chunkSize, total - offset);
            byte[] payload = NetProtocol.EncodeReplayChunk(channel, offset,
                total, data, (int)offset, count);
            _outgoing.Enqueue(new OutgoingChunk
            {
                Payload = payload,
                ParticipantId = participantId
            });
            offset += (uint)count;
        }
        SendComplete(channel, participantId);
    }

    private void SendComplete(byte channel, string participantId)
    {
        byte[] complete = NetProtocol.EncodeReplayComplete(channel);
        _outgoing.Enqueue(new OutgoingChunk
        {
            Payload = complete,
            ParticipantId = participantId,
            Complete = true
        });
    }

    private void HandleClientPacket(NetPacket packet)
    {
        if (packet == null || _manager == null || !_manager.IsClient)
        {
            return;
        }
        if (packet.Type == NetMessageId.ReplayChunk)
        {
            if (!NetProtocol.TryDecodeReplayChunk(packet.Payload, 0,
                packet.Payload.Length, out byte channel, out uint chunkOffset,
                out uint totalLength, out byte[] chunkData))
            {
                return;
            }
            if (totalLength == 0 || totalLength > 32 * 1024 * 1024)
            {
                return;
            }
            if (!_incoming.TryGetValue(channel, out Incoming incoming) ||
                incoming.TotalLength != totalLength)
            {
                incoming = new Incoming
                {
                    TotalLength = totalLength,
                    Data = new byte[totalLength]
                };
                _incoming[channel] = incoming;
            }
            if (chunkOffset + chunkData.Length > incoming.Data.Length)
            {
                return;
            }
            System.Buffer.BlockCopy(chunkData, 0, incoming.Data,
                (int)chunkOffset, chunkData.Length);
            return;
        }
        if (packet.Type != NetMessageId.ReplayComplete)
        {
            return;
        }
        if (!NetProtocol.TryDecodeReplayComplete(packet.Payload, 0,
            packet.Payload.Length, out byte completedChannel))
        {
            return;
        }
        _incoming.TryGetValue(completedChannel, out Incoming completed);
        if (completed != null)
        {
            _incoming.Remove(completedChannel);
        }
        MatchReplayClip clip = completed != null ? Deserialize(completed.Data) : null;
        if (clip != null && (!clip.IsValid || !clip.TryUpgradeForPlayback()))
        {
            clip = null;
        }
        MatchManager match = MatchManager.Instance;
        if (!match || !match.IsNetworkMirror)
        {
            return;
        }
        if (completedChannel == BestChannel)
        {
            match.ApplyNetworkBestReplayClip(clip);
        }
        else if (completedChannel == PersonalChannel && clip != null)
        {
            _ = match.ApplyNetworkPersonalReplay(clip);
        }
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current == NetworkState.Offline || current == NetworkState.Disconnected ||
            current == NetworkState.Lobby || current == NetworkState.InMatch)
        {
            _incoming.Clear();
            _outgoing.Clear();
        }
    }

    private static byte[] Serialize(MatchReplayClip clip)
    {
        try
        {
            using (MemoryStream output = new MemoryStream())
            {
                using (GZipStream gzip = new GZipStream(output,
                    System.IO.Compression.CompressionLevel.Optimal, true))
                using (StreamWriter writer = new StreamWriter(gzip,
                    new UTF8Encoding(false)))
                {
                    writer.Write(JsonUtility.ToJson(clip));
                }
                return output.ToArray();
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("回放片段序列化失败：" + exception.Message);
            return null;
        }
    }

    private static MatchReplayClip Deserialize(byte[] data)
    {
        try
        {
            using (MemoryStream input = new MemoryStream(data))
            using (GZipStream gzip = new GZipStream(input, CompressionMode.Decompress))
            using (StreamReader reader = new StreamReader(gzip, Encoding.UTF8))
            {
                return JsonUtility.FromJson<MatchReplayClip>(reader.ReadToEnd());
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("回放片段解析失败：" + exception.Message);
            return null;
        }
    }
}
