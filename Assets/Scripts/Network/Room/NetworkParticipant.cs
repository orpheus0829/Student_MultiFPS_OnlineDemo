using System.Net;

public sealed class NetworkParticipant
{
    private readonly string _participantId;
    private string _displayName;
    private string _modelId;
    private string _avatarId;
    private readonly bool _isHost;
    private readonly ushort _key;
    private readonly NetConnection _connection;
    private IPEndPoint _udpEndPoint;
    private ushort _latencyMs;

    public string ParticipantId { get { return _participantId; } }

    public string DisplayName { get { return _displayName; } }

    public string ModelId { get { return _modelId; } }

    public string AvatarId { get { return _avatarId; } }

    public bool IsHost { get { return _isHost; } }

    public ushort Key { get { return _key; } }

    public NetConnection Connection { get { return _connection; } }

    public IPEndPoint UdpEndPoint
    {
        get { return _udpEndPoint; }
        set { _udpEndPoint = value; }
    }

    public ushort LatencyMs
    {
        get { return _latencyMs; }
        set { _latencyMs = value; }
    }

    public bool IsRemote { get { return _connection != null; } }

    public NetworkParticipant(
        string participantId,
        string displayName,
        string modelId,
        bool isHost,
        ushort key,
        NetConnection connection,
        string avatarId = "")
    {
        _participantId = participantId ?? string.Empty;
        _displayName = displayName ?? string.Empty;
        _modelId = modelId ?? string.Empty;
        _avatarId = avatarId ?? string.Empty;
        _isHost = isHost;
        _key = key;
        _connection = connection;
    }

    public void SetDisplayName(string displayName)
    {
        _displayName = displayName ?? string.Empty;
    }

    public void SetModelId(string modelId)
    {
        _modelId = modelId ?? string.Empty;
    }

    public void SetAvatarId(string avatarId)
    {
        _avatarId = avatarId ?? string.Empty;
    }

    public NetParticipantEntry ToEntry()
    {
        return new NetParticipantEntry(_participantId, _displayName, _modelId, _isHost,
            _latencyMs, _avatarId);
    }
}
