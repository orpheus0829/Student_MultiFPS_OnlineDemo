using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkAppearanceRelay : MonoBehaviour
{
    private NetworkMgr _manager;
    private float _nextReport;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager != null)
        {
            _manager.ClientPacketReceived += HandlePacket;
            _manager.StateChanged += HandleStateChanged;
        }
    }

    private void OnDisable()
    {
        if (_manager != null)
        {
            _manager.ClientPacketReceived -= HandlePacket;
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
    }

    private void Update()
    {
        if (_manager == null || _manager.Role == NetworkRole.Offline ||
            !_manager.IsInRoomLobby ||
            Time.unscaledTime < _nextReport)
        {
            return;
        }
        _nextReport = Time.unscaledTime + NetConstants.AppearanceReportInterval;
        NetworkAppearanceSync.TryReportDisplayName();
        NetworkAppearanceSync.TryReportDetail();
    }

    private void HandlePacket(NetPacket packet)
    {
        if (packet == null || packet.Type != NetMessageId.AppearanceDetail)
        {
            return;
        }
        if (!NetProtocol.TryDecodeAppearanceDetail(packet.Payload, 0,
            packet.Payload.Length, out NetAppearanceDetailMessage detail))
        {
            return;
        }
        ApplyLocal(detail);
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current == NetworkState.Hosting || current == NetworkState.Lobby ||
            current == NetworkState.Offline || current == NetworkState.Disconnected)
        {
            NetworkAppearanceSync.Reset();
        }
    }

    public static void ApplyLocal(NetAppearanceDetailMessage detail)
    {
        if (detail == null)
        {
            return;
        }
        NetworkRoomSync sync = Object.FindFirstObjectByType<NetworkRoomSync>();
        if (sync)
        {
            sync.ApplyAppearanceDetail(detail);
        }
    }
}
