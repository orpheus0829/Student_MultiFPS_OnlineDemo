using System.Collections.Generic;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerAliveCountUI : MonoBehaviour
{
    [SerializeField, InspectorName("人数栏根节点")] private RectTransform _root;
    [SerializeField, InspectorName("蓝方人数")] private TMP_Text _friendlyCountText;
    [SerializeField, InspectorName("红方栏目")] private RectTransform _hostileGroup;
    [SerializeField, InspectorName("红方人数")] private TMP_Text _hostileCountText;

    private MatchManager _match;
    private float _nextRefreshTime;
    private bool _replayOverride;

    public void BeginReplayOverride()
    {
        _replayOverride = true;
        if (_root) _root.gameObject.SetActive(true);
        if (_hostileGroup) _hostileGroup.gameObject.SetActive(true);
    }

    public void ApplyReplaySnapshot(int friendlyAlive, int hostileAlive)
    {
        if (!_replayOverride) return;
        if (_friendlyCountText) _friendlyCountText.text = Mathf.Max(0, friendlyAlive).ToString("00");
        if (_hostileCountText) _hostileCountText.text = Mathf.Max(0, hostileAlive).ToString("00");
    }

    public void EndReplayOverride()
    {
        if (!_replayOverride) return;
        _replayOverride = false;
        Refresh();
    }

    private void OnEnable()
    {
        RoomPlayerIdentity.RosterChanged += Refresh;
        BindMatch();
        Refresh();
    }

    private void OnDisable()
    {
        RoomPlayerIdentity.RosterChanged -= Refresh;
        UnbindMatch();
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextRefreshTime) return;
        _nextRefreshTime = Time.unscaledTime + 0.25f;
        if (!_match) BindMatch();
        Refresh();
    }

    private void BindMatch()
    {
        MatchManager manager = MatchManager.Current;
        if (!manager) manager = MatchManager.Instance;
        if (_match == manager) return;
        UnbindMatch();
        _match = manager;
        if (!_match) return;
        _match.RosterChanged += Refresh;
        _match.ParticipantStatChanged += HandleParticipantChanged;
        _match.RoundStateChanged += HandleRoundStateChanged;
    }

    private void UnbindMatch()
    {
        if (!_match) return;
        _match.RosterChanged -= Refresh;
        _match.ParticipantStatChanged -= HandleParticipantChanged;
        _match.RoundStateChanged -= HandleRoundStateChanged;
        _match = null;
    }

    private void HandleParticipantChanged(MatchParticipant participant)
    {
        Refresh();
    }

    private void HandleRoundStateChanged(MatchState state)
    {
        Refresh();
    }

    private void Refresh()
    {
        if (_replayOverride) return;
        if (!_root || !_friendlyCountText || !_hostileGroup || !_hostileCountText) return;
        bool inMatch = _match && _match.State != MatchState.Idle && _match.Roster.Count > 0;
        if (inMatch)
        {
            RefreshMatchCounts();
            _hostileGroup.gameObject.SetActive(true);
        }
        else
        {
            _friendlyCountText.text = CountRoomPlayers().ToString("00");
            _hostileCountText.text = "00";
            _hostileGroup.gameObject.SetActive(false);
        }
    }

    private void RefreshMatchCounts()
    {
        IReadOnlyList<MatchParticipant> roster = _match.Roster;
        int friendlyAlive = 0;
        int hostileAlive = 0;
        for (int i = 0; i < roster.Count; i++)
        {
            MatchParticipant participant = roster[i];
            if (!participant.IsBound || !participant.Health || participant.Health.IsDead) continue;
            bool friendly = _match.IsFriendlyToLocal(participant);
            if (friendly) friendlyAlive++;
            else hostileAlive++;
        }

        _friendlyCountText.text = friendlyAlive.ToString("00");
        _hostileCountText.text = hostileAlive.ToString("00");
    }

    private static int CountRoomPlayers()
    {
        IReadOnlyList<RoomPlayerIdentity> players = RoomPlayerIdentity.Active;
        int count = 0;
        for (int i = 0; i < players.Count; i++)
        {
            if (players[i] && players[i].gameObject.activeInHierarchy) count++;
        }
        if (count == 0 && LocalPlayerLocator.TryGet(out GameObject localPlayer) && localPlayer)
            count = 1;
        return count;
    }
}
