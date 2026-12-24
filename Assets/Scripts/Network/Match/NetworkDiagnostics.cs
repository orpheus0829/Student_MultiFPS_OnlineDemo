using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkDiagnostics : MonoBehaviour
{
    private const float PingInterval = 2f;
    private const float SampleInterval = 1f;

    private NetworkMgr _manager;
    private float _nextPing;
    private float _nextSample;
    private int _receivedBytes;
    private int _sentBytes;
    private int _receivedPackets;
    private uint _lastSnapshotSequence;
    private int _snapshotCount;
    private int _expectedSnapshots;

    public int DownloadBytesPerSecond { get; private set; }
    public int UploadBytesPerSecond { get; private set; }
    public int PacketsPerSecond { get; private set; }
    public int PingMs { get; private set; }
    public float PacketLossRate { get; private set; }

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager == null)
        {
            return;
        }
        _manager.ClientUdpPacketReceived += HandleClientUdp;
        _manager.HostUdpPacketReceived += HandleHostUdp;
        _manager.ClientPacketReceived += HandleClientTcp;
        _manager.HostPacketReceived += HandleHostTcp;
        _manager.StateChanged += HandleStateChanged;
    }

    private void OnDisable()
    {
        if (_manager == null)
        {
            return;
        }
        _manager.ClientUdpPacketReceived -= HandleClientUdp;
        _manager.HostUdpPacketReceived -= HandleHostUdp;
        _manager.ClientPacketReceived -= HandleClientTcp;
        _manager.HostPacketReceived -= HandleHostTcp;
        _manager.StateChanged -= HandleStateChanged;
        _manager = null;
    }

    private void Update()
    {
        if (_manager == null || _manager.Role == NetworkRole.Offline)
        {
            return;
        }
        if (_manager.IsHost && Time.unscaledTime >= _nextPing)
        {
            _nextPing = Time.unscaledTime + PingInterval;
            uint stamp = (uint)(NetTime.NowMs & 0xFFFFFFFFL);
            byte[] payload = NetProtocol.EncodePing(stamp);
            _manager.BroadcastUdp(NetMessageId.Ping, payload);
            _sentBytes += payload.Length + NetConstants.UdpHeaderLength;
        }
        if (Time.unscaledTime < _nextSample)
        {
            return;
        }
        _nextSample = Time.unscaledTime + SampleInterval;
        DownloadBytesPerSecond = _receivedBytes;
        UploadBytesPerSecond = _sentBytes;
        PacketsPerSecond = _receivedPackets;
        _receivedBytes = 0;
        _sentBytes = 0;
        _receivedPackets = 0;
        PacketLossRate = _expectedSnapshots > 0
            ? Mathf.Clamp01(1f - _snapshotCount / (float)_expectedSnapshots) : 0f;
        _snapshotCount = 0;
        _expectedSnapshots = Mathf.Max(0,
            Mathf.RoundToInt(SampleInterval / NetConstants.SnapshotInterval));
        PingMs = ResolveLocalLatency();
        NetDebug.Log("ping=" + PingMs + "ms loss=" +
            PacketLossRate.ToString("0.00") +
            " down=" + DownloadBytesPerSecond + "B/s up=" +
            UploadBytesPerSecond + "B/s pps=" + PacketsPerSecond);
    }

    private int ResolveLocalLatency()
    {
        if (_manager == null || !_manager.IsOnline)
        {
            return 0;
        }
        IReadOnlyList<NetParticipantEntry> roster = _manager.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            NetParticipantEntry entry = roster[i];
            if (entry != null && string.Equals(entry.ParticipantId,
                _manager.LocalParticipantId, StringComparison.Ordinal))
            {
                return entry.LatencyMs;
            }
        }
        return 0;
    }

    private void HandleClientUdp(NetUdpPacket packet)
    {
        AccountReceive(packet.Payload);
        if (packet.Type == NetMessageId.Ping)
        {
            byte[] payload = NetProtocol.EncodePing(0);
            if (NetProtocol.TryDecodePing(packet.Payload, 0,
                packet.Payload.Length, out uint stamp))
            {
                payload = NetProtocol.EncodePing(stamp);
            }
            if (_manager != null && _manager.SendUdpToHost(NetMessageId.Pong, payload))
            {
                _sentBytes += payload.Length + NetConstants.UdpHeaderLength;
            }
            return;
        }
        if (packet.Type == NetMessageId.Snapshot &&
            NetProtocol.TryDecodeSnapshot(packet.Payload, 0,
                packet.Payload.Length, out NetSnapshotMessage snapshot))
        {
            if (_lastSnapshotSequence != 0 && snapshot.Sequence > _lastSnapshotSequence)
            {
                _snapshotCount++;
            }
            _lastSnapshotSequence = snapshot.Sequence;
        }
    }

    private void HandleHostUdp(NetworkParticipant participant, NetUdpPacket packet)
    {
        AccountReceive(packet.Payload);
        if (packet.Type != NetMessageId.Pong || participant == null)
        {
            return;
        }
        if (!NetProtocol.TryDecodePing(packet.Payload, 0,
            packet.Payload.Length, out uint stamp))
        {
            return;
        }
        long now = NetTime.NowMs & 0xFFFFFFFFL;
        long elapsed = now - stamp;
        if (elapsed < 0)
        {
            elapsed += 0x100000000L;
        }
        if (_manager != null)
        {
            _manager.UpdateParticipantLatency(participant.ParticipantId,
                (ushort)Mathf.Clamp(elapsed, 0f, 65535f));
        }
    }

    private void HandleClientTcp(NetPacket packet)
    {
        if (packet != null)
        {
            AccountReceive(packet.Payload);
        }
    }

    private void HandleHostTcp(NetworkParticipant participant, NetPacket packet)
    {
        if (packet != null)
        {
            AccountReceive(packet.Payload);
        }
    }

    private void AccountReceive(byte[] payload)
    {
        _receivedBytes += (payload != null ? payload.Length : 0) +
            NetConstants.UdpHeaderLength;
        _receivedPackets++;
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current == NetworkState.Offline || current == NetworkState.Disconnected)
        {
            _receivedBytes = 0;
            _sentBytes = 0;
            _receivedPackets = 0;
            _lastSnapshotSequence = 0;
            _snapshotCount = 0;
            DownloadBytesPerSecond = 0;
            UploadBytesPerSecond = 0;
            PacketsPerSecond = 0;
            PingMs = 0;
            PacketLossRate = 0f;
        }
    }
}
