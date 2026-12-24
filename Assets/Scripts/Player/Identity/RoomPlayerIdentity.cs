using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerInfo))]
[RequireComponent(typeof(CharacterHealth))]
public sealed class RoomPlayerIdentity : MonoBehaviour
{
    private static readonly List<RoomPlayerIdentity> ActivePlayers =
        new List<RoomPlayerIdentity>();

    private PlayerInfo _playerInfo;
    private CharacterHealth _health;

    [Header("房间身份")]
    [SerializeField, InspectorName("参与者 ID")] private string _participantId;

    public PlayerInfo PlayerInfo { get { return _playerInfo; } }
    public CharacterHealth Health { get { return _health; } }
    public string ParticipantId { get { return _participantId; } }
    public static IReadOnlyList<RoomPlayerIdentity> Active
    {
        get
        {
            RefreshActivePlayers();
            return ActivePlayers;
        }
    }
    public static event Action RosterChanged;

    private void Awake()
    {
        _playerInfo = GetComponent<PlayerInfo>();
        _health = GetComponent<CharacterHealth>();
        EnsureParticipantId();
    }

    private void OnEnable()
    {
        RegisterActive();
    }

    private void Start()
    {
        if (GameplaySimulation.IsReplay(this))
        {
            return;
        }
        RegisterActive();
        if (TryGetLocal(out RoomPlayerIdentity local) && local == this)
        {
            LocalPlayerNameService.ApplyToActiveLocalPlayer();
            RosterChanged?.Invoke();
        }
    }

    private void OnDisable()
    {
        if (ActivePlayers.Remove(this))
        {
            RosterChanged?.Invoke();
        }
    }

    public static RoomPlayerIdentity Ensure(GameObject player)
    {
        if (!player) return null;
        RoomPlayerIdentity identity = player.GetComponent<RoomPlayerIdentity>();
        return identity ? identity : player.AddComponent<RoomPlayerIdentity>();
    }

    public void CopyParticipantId(RoomPlayerIdentity source)
    {
        if (!source || string.IsNullOrWhiteSpace(source.ParticipantId) ||
            string.Equals(_participantId, source.ParticipantId, StringComparison.Ordinal))
        {
            return;
        }

        _participantId = source.ParticipantId;
        RosterChanged?.Invoke();
    }

    public void SetParticipantId(string participantId)
    {
        if (string.IsNullOrWhiteSpace(participantId) ||
            string.Equals(_participantId, participantId, StringComparison.Ordinal))
        {
            return;
        }

        _participantId = participantId;
        RosterChanged?.Invoke();
    }

    public static bool TryGetLocal(out RoomPlayerIdentity localPlayer)
    {
        RefreshActivePlayers();
        if (LocalPlayerLocator.TryGet(out GameObject localObject) && localObject &&
            localObject.TryGetComponent(out localPlayer))
        {
            return true;
        }

        for (int i = 0; i < ActivePlayers.Count; i++)
        {
            RoomPlayerIdentity candidate = ActivePlayers[i];
            if (candidate && candidate.TryGetComponent(out LobbyPlayerInputCtrl input) &&
                input.enabled)
            {
                localPlayer = candidate;
                return true;
            }
        }

        localPlayer = null;
        return false;
    }

    public static bool IsProtectedTeammateDamage(PlayerInfo attacker, PlayerInfo victim)
    {
        if (!attacker || !victim || attacker == victim ||
            SceneManager.GetActiveScene().name != "Lobby")
        {
            return false;
        }

        return attacker.TryGetComponent(out RoomPlayerIdentity first) &&
            victim.TryGetComponent(out RoomPlayerIdentity second) &&
            AreLobbyTeammates(first, second);
    }

    public static bool AreLobbyTeammates(RoomPlayerIdentity first, RoomPlayerIdentity second)
    {
        return first && second && first != second &&
            first.gameObject.scene == second.gameObject.scene &&
            first.gameObject.scene.name == "Lobby";
    }

    private void RegisterActive()
    {
        if (GameplaySimulation.IsReplay(this))
        {
            return;
        }
        if (ActivePlayers.Contains(this)) return;
        ActivePlayers.Add(this);
        RosterChanged?.Invoke();
    }

    private void EnsureParticipantId()
    {
        if (string.IsNullOrWhiteSpace(_participantId))
        {
            _participantId = "offline." + Guid.NewGuid().ToString("N");
        }
    }

    private static void RefreshActivePlayers()
    {
        for (int i = ActivePlayers.Count - 1; i >= 0; i--)
        {
            RoomPlayerIdentity player = ActivePlayers[i];
            if (!player || !player.isActiveAndEnabled || !player.gameObject.scene.IsValid())
                ActivePlayers.RemoveAt(i);
        }

        RoomPlayerIdentity[] scenePlayers = UnityEngine.Object.FindObjectsByType<RoomPlayerIdentity>(
            FindObjectsInactive.Exclude,
            FindObjectsSortMode.None);
        for (int i = 0; i < scenePlayers.Length; i++)
        {
            RoomPlayerIdentity player = scenePlayers[i];
            if (player && player.gameObject.scene.IsValid() && !GameplaySimulation.IsReplay(player) && !ActivePlayers.Contains(player))
                ActivePlayers.Add(player);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        ActivePlayers.Clear();
        RosterChanged = null;
    }
}
