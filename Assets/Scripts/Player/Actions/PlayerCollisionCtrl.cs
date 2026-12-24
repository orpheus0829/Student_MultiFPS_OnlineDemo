using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-200)]
[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController), typeof(PlayerInfo))]
public sealed class PlayerCollisionCtrl : MonoBehaviour
{
    private static readonly List<PlayerCollisionCtrl> ActivePlayers =
        new List<PlayerCollisionCtrl>();

    private readonly List<PlayerCollisionCtrl> _ignoredPlayers =
        new List<PlayerCollisionCtrl>();
    private CharacterController _controller;
    private PlayerInfo _info;
    private RoomPlayerIdentity _roomIdentity;

    private void Awake()
    {
        _controller = GetComponent<CharacterController>();
        _info = GetComponent<PlayerInfo>();
        TryGetComponent(out _roomIdentity);
    }

    private void OnEnable()
    {
        if (!ActivePlayers.Contains(this))
        {
            ActivePlayers.Add(this);
        }
        RefreshCollisions();
    }

    private void Start()
    {
        TryGetComponent(out _roomIdentity);
        RefreshCollisions();
    }

    private void Update()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(Update)))
        {
            return;
        }
        RefreshCollisions();
    }

    private void OnDisable()
    {
        ActivePlayers.Remove(this);
        for (int i = 0; i < ActivePlayers.Count; i++)
        {
            if (ActivePlayers[i])
            {
                ActivePlayers[i].RestoreCollision(this);
            }
        }
        for (int i = _ignoredPlayers.Count - 1; i >= 0; i--)
        {
            RestoreCollision(_ignoredPlayers[i]);
        }
    }

    public void RefreshCollisions()
    {
        if (!_controller || !isActiveAndEnabled)
        {
            return;
        }
        int index = ActivePlayers.IndexOf(this);
        for (int i = 0; i < index; i++)
        {
            PlayerCollisionCtrl other = ActivePlayers[i];
            if (!other || !other._controller ||
                gameObject.scene != other.gameObject.scene || !AreTeammates(other))
            {
                RestoreCollision(other);
                continue;
            }
            if (!Physics.GetIgnoreCollision(_controller, other._controller))
            {
                Physics.IgnoreCollision(_controller, other._controller, true);
                if (!_ignoredPlayers.Contains(other))
                {
                    _ignoredPlayers.Add(other);
                }
            }
        }
    }

    private bool AreTeammates(PlayerCollisionCtrl other)
    {
        GameplaySimulationContext context = GameplaySimulation.GetContext(this);
        if (context != null && context.IsReplay)
        {
            int team = context.GetTeam(_info);
            return context.Mode != ModeKind.Solo && team >= 0 &&
                team == context.GetTeam(other._info);
        }
        MatchManager match = MatchManager.Current;
        if (match && match.Config != null && match.State != MatchState.Idle)
        {
            MatchParticipant first = match.GetParticipant(_info);
            MatchParticipant second = match.GetParticipant(other._info);
            return first != null && second != null && first.Team >= 0 && second.Team >= 0 &&
                match.AreFriendlyParticipants(first, second);
        }
        return RoomPlayerIdentity.AreLobbyTeammates(ResolveRoomIdentity(), other.ResolveRoomIdentity());
    }

    private RoomPlayerIdentity ResolveRoomIdentity()
    {
        if (!_roomIdentity)
        {
            TryGetComponent(out _roomIdentity);
        }
        return _roomIdentity;
    }

    private void RestoreCollision(PlayerCollisionCtrl other)
    {
        if (!_ignoredPlayers.Remove(other))
        {
            return;
        }
        if (_controller && other && other._controller)
        {
            Physics.IgnoreCollision(_controller, other._controller, false);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        ActivePlayers.Clear();
    }
}
