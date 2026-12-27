using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RoomTeammateStatusUI : MonoBehaviour
{
    [SerializeField, InspectorName("队友头顶状态预制体")]
    private RoomTeammateNameplateView _nameplatePrefab;

    private readonly Dictionary<PlayerInfo, RoomTeammateNameplateView> _plates =
        new Dictionary<PlayerInfo, RoomTeammateNameplateView>();
    private readonly List<PlayerInfo> _remove = new List<PlayerInfo>();
    private readonly Dictionary<PlayerInfo, bool> _friendlyPlates = new Dictionary<PlayerInfo, bool>();
    private MatchManager _match;
    private PlayerInfo _localPlayer;
    private PlayerInfo _viewOwner;
    private Camera _camera;
    private float _nextRefreshTime;

    private void OnEnable()
    {
        RoomPlayerIdentity.RosterChanged += RefreshRoster;
        PlayerViewEndpoint.ActiveViewCameraChanged += HandleActiveViewCameraChanged;
        BindMatch();
        RefreshRoster();
    }

    private void OnDisable()
    {
        RoomPlayerIdentity.RosterChanged -= RefreshRoster;
        PlayerViewEndpoint.ActiveViewCameraChanged -= HandleActiveViewCameraChanged;
        UnbindMatch();
        Clear();
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextRefreshTime) return;
        _nextRefreshTime = Time.unscaledTime + 0.25f;
        if (!_match) BindMatch();
        RefreshRoster();
    }

    private void BindMatch()
    {
        MatchManager manager = MatchManager.Current;
        if (!manager) manager = MatchManager.Instance;
        if (_match == manager) return;
        UnbindMatch();
        _match = manager;
        if (!_match) return;
        _match.RosterChanged += RefreshRoster;
        _match.RoundStateChanged += HandleRoundStateChanged;
        _match.BombCarrierChanged += HandleBombCarrierChanged;
    }

    private void UnbindMatch()
    {
        if (!_match) return;
        _match.RosterChanged -= RefreshRoster;
        _match.RoundStateChanged -= HandleRoundStateChanged;
        _match.BombCarrierChanged -= HandleBombCarrierChanged;
        _match = null;
    }

    private void HandleRoundStateChanged(MatchState state)
    {
        RefreshRoster();
    }

    private void HandleBombCarrierChanged(PlayerInfo carrier)
    {
        RefreshBombCarrierIcons(carrier);
    }

    private void HandleActiveViewCameraChanged(Camera viewCamera)
    {
        SetViewCamera(viewCamera);
        RefreshRoster();
    }

    private void RefreshRoster()
    {
        ResolveLocalReferences();
        RemoveInvalidPlates();
        if (!_nameplatePrefab || !_localPlayer || !_camera) return;

        if (_match && _match.State != MatchState.Idle)
        {
            AddMatchTeammates();
        }
        else
        {
            AddRoomTeammates();
        }
        RefreshBombCarrierIcons(_match ? _match.BombCarrier : null);
    }

    private void AddMatchTeammates()
    {
        IReadOnlyList<MatchParticipant> roster = _match.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            MatchParticipant participant = roster[i];
            PlayerInfo player = participant.Info;
            if (!player || player == _localPlayer || player == _viewOwner ||
                !participant.Health)
            {
                continue;
            }
            AddPlate(player, participant.Health,
                _match.IsFriendly(_localPlayer, player));
        }
    }

    private void AddRoomTeammates()
    {
        IReadOnlyList<RoomPlayerIdentity> players = RoomPlayerIdentity.Active;
        for (int i = 0; i < players.Count; i++)
        {
            RoomPlayerIdentity roomPlayer = players[i];
            if (!roomPlayer || !roomPlayer.PlayerInfo ||
                roomPlayer.PlayerInfo == _localPlayer || roomPlayer.PlayerInfo == _viewOwner)
                continue;
            AddPlate(roomPlayer.PlayerInfo, roomPlayer.Health);
        }
    }

    private void AddPlate(PlayerInfo player, CharacterHealth health, bool friendly = true)
    {
        if (_plates.ContainsKey(player)) return;
        RoomTeammateNameplateView plate = Instantiate(_nameplatePrefab);
        plate.name = "队友状态_" + player.PlayerName;
        plate.Bind(player, health, _camera);
        plate.SetSideColor(friendly);
        _friendlyPlates[player] = friendly;
        plate.SetBombCarrier(friendly && _match && player == _match.BombCarrier);
        _plates.Add(player, plate);
    }

    private void RefreshBombCarrierIcons(PlayerInfo carrier)
    {
        foreach (KeyValuePair<PlayerInfo, RoomTeammateNameplateView> pair in _plates)
        {
            bool friendly = true;
            _friendlyPlates.TryGetValue(pair.Key, out friendly);
            if (pair.Value) pair.Value.SetBombCarrier(friendly && pair.Key == carrier);
        }
    }

    private void RemoveInvalidPlates()
    {
        _remove.Clear();
        foreach (PlayerInfo player in _plates.Keys)
        {
            if (!ShouldDisplay(player)) _remove.Add(player);
        }
        for (int i = 0; i < _remove.Count; i++) RemovePlate(_remove[i]);
    }

    private bool ShouldDisplay(PlayerInfo player)
    {
        if (!player || player == _localPlayer || player == _viewOwner ||
            !player.gameObject.activeInHierarchy) return false;
        if (_match && _match.State != MatchState.Idle)
            return true;
        return player.TryGetComponent(out RoomPlayerIdentity _);
    }

    private void ResolveLocalReferences()
    {
        GameObject localObject = null;
        if (!LocalPlayerLocator.TryGet(out localObject) &&
            RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity roomPlayer))
        {
            localObject = roomPlayer.gameObject;
        }

        PlayerInfo resolved = localObject ? localObject.GetComponent<PlayerInfo>() : null;
        if (_localPlayer != resolved)
        {
            _localPlayer = resolved;
            Clear();
        }
        Camera activeView = PlayerViewEndpoint.ActiveViewCamera;
        if (!activeView || !activeView.enabled)
            activeView = Camera.main;
        if (!activeView && localObject)
            activeView = localObject.GetComponentInChildren<Camera>(true);
        SetViewCamera(activeView);
    }

    private void SetViewCamera(Camera viewCamera)
    {
        _camera = viewCamera;
        _viewOwner = _camera ? _camera.GetComponentInParent<PlayerInfo>() : null;
        foreach (RoomTeammateNameplateView plate in _plates.Values)
            if (plate) plate.SetViewCamera(_camera);
    }

    private void RemovePlate(PlayerInfo player)
    {
        if (!_plates.TryGetValue(player, out RoomTeammateNameplateView plate)) return;
        if (plate) Destroy(plate.gameObject);
        _plates.Remove(player);
        _friendlyPlates.Remove(player);
    }

    private void Clear()
    {
        foreach (RoomTeammateNameplateView plate in _plates.Values)
            if (plate) Destroy(plate.gameObject);
        _plates.Clear();
        _friendlyPlates.Clear();
        _remove.Clear();
    }
}
