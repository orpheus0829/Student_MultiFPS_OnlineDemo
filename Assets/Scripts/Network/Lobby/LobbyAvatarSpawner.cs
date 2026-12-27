using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class LobbyAvatarSpawner : MonoBehaviour
{
    public const string RemoteAvatarResourceId = "character.lobby_remote_player";
    public const string CombatAvatarResourceId = "character.player.prefab";
    private const string LobbySceneName = "Lobby";
    private const string AvatarNamePrefix = "RoomAvatar_";

    private readonly Dictionary<string, GameObject> _avatars = new Dictionary<string, GameObject>();
    private readonly Dictionary<string, string> _avatarNames = new Dictionary<string, string>();
    private readonly Dictionary<string, string> _avatarModels = new Dictionary<string, string>();
    private readonly Dictionary<string, byte> _avatarModes = new Dictionary<string, byte>();
    private readonly Dictionary<Collider, CharacterController> _ignoredAvatarColliders =
        new Dictionary<Collider, CharacterController>();
    private CharacterController _localLobbyController;
    private readonly Dictionary<string, string> _pending = new Dictionary<string, string>();
    private readonly List<string> _scratch = new List<string>();
    private NetworkMgr _manager;
    private LobbyMovementRelay _relay;

    public event Action<string, GameObject> AvatarSpawned;
    public event Action<string> AvatarDespawned;

    public IReadOnlyDictionary<string, GameObject> Avatars { get { return _avatars; } }

    private void Awake()
    {
        _manager = GetComponent<NetworkMgr>();
        _relay = GetComponent<LobbyMovementRelay>();
    }

    private void OnDisable()
    {
        ClearAll();
    }

    private void Update()
    {
        if (_relay == null)
        {
            _relay = GetComponent<LobbyMovementRelay>();
        }
        if (_manager == null)
        {
            return;
        }
        bool active = _manager.Role != NetworkRole.Offline &&
            _manager.IsInRoomLobby &&
            SceneManager.GetActiveScene().name == LobbySceneName;
        if (!active)
        {
            if (_avatars.Count > 0 || _pending.Count > 0)
            {
                ClearAll();
            }
            return;
        }
        RefreshLocalCollisionIgnore();
        SyncRoster();
    }

    private CharacterController ResolveLocalLobbyController()
    {
        if (!RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity local) || !local)
        {
            return null;
        }
        local.TryGetComponent(out CharacterController controller);
        return controller;
    }

    private void RefreshLocalCollisionIgnore()
    {
        CharacterController localController = ResolveLocalLobbyController();
        if (localController == _localLobbyController)
        {
            return;
        }
        _localLobbyController = localController;
        if (!localController)
        {
            return;
        }
        foreach (KeyValuePair<string, GameObject> pair in _avatars)
        {
            IgnoreAvatarCollisions(pair.Value);
        }
    }

    private void IgnoreAvatarCollisions(GameObject avatar)
    {
        CharacterController localController = ResolveLocalLobbyController();
        if (!localController || !avatar)
        {
            return;
        }
        Collider[] colliders = avatar.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider collider = colliders[i];
            if (!collider || collider == localController)
            {
                continue;
            }
            if (_ignoredAvatarColliders.TryGetValue(collider, out CharacterController ignoredFor) &&
                ignoredFor == localController)
            {
                continue;
            }
            Physics.IgnoreCollision(localController, collider, true);
            _ignoredAvatarColliders[collider] = localController;
        }
    }

    public bool TryGetAvatar(string participantId, out GameObject avatar)
    {
        if (string.IsNullOrEmpty(participantId))
        {
            avatar = null;
            return false;
        }
        if (_avatars.TryGetValue(participantId, out avatar) && avatar)
        {
            return true;
        }
        avatar = null;
        return false;
    }

    public void ClearAll()
    {
        _pending.Clear();
        _scratch.Clear();
        foreach (KeyValuePair<string, GameObject> pair in _avatars)
        {
            _scratch.Add(pair.Key);
        }
        for (int i = 0; i < _scratch.Count; i++)
        {
            RemoveAvatar(_scratch[i]);
        }
        _avatars.Clear();
        _avatarNames.Clear();
        _avatarModels.Clear();
        _avatarModes.Clear();
        _ignoredAvatarColliders.Clear();
        _localLobbyController = null;
    }

    private byte ResolveMode(string participantId)
    {
        if (_relay != null && _relay.TryGetMotion(participantId, out NetLobbyPosition motion))
        {
            return motion.Mode;
        }
        return (byte)LobbyCombatModeInteraction.ActiveMode;
    }

    private void SyncRoster()
    {
        IReadOnlyList<NetParticipantEntry> roster = _manager.Roster;
        string localId = _manager.LocalParticipantId ?? string.Empty;
        _scratch.Clear();

        for (int i = 0; i < roster.Count; i++)
        {
            NetParticipantEntry entry = roster[i];
            if (entry == null || string.IsNullOrEmpty(entry.ParticipantId))
            {
                continue;
            }
            if (string.Equals(entry.ParticipantId, localId, StringComparison.Ordinal))
            {
                continue;
            }
            byte desiredMode = ResolveMode(entry.ParticipantId);
            if (_avatars.TryGetValue(entry.ParticipantId, out GameObject avatar) && avatar)
            {
                byte currentMode;
                if (_avatarModes.TryGetValue(entry.ParticipantId, out currentMode) &&
                    currentMode != desiredMode)
                {
                    RemoveAvatar(entry.ParticipantId);
                    if (!_pending.ContainsKey(entry.ParticipantId))
                    {
                        SpawnAvatar(entry, desiredMode);
                    }
                }
                else
                {
                    UpdateAvatar(entry, avatar);
                }
                continue;
            }
            if (!_pending.ContainsKey(entry.ParticipantId))
            {
                SpawnAvatar(entry, desiredMode);
            }
        }

        if (_avatars.Count == 0)
        {
            return;
        }
        foreach (KeyValuePair<string, GameObject> pair in _avatars)
        {
            if (pair.Value && !ContainsParticipant(roster, pair.Key, localId))
            {
                _scratch.Add(pair.Key);
            }
        }
        for (int i = 0; i < _scratch.Count; i++)
        {
            RemoveAvatar(_scratch[i]);
        }

        if (_pending.Count > 0)
        {
            _scratch.Clear();
            foreach (KeyValuePair<string, string> pair in _pending)
            {
                if (!ContainsParticipant(roster, pair.Key, localId))
                {
                    _scratch.Add(pair.Key);
                }
            }
            for (int i = 0; i < _scratch.Count; i++)
            {
                _pending.Remove(_scratch[i]);
            }
        }
    }

    private async void SpawnAvatar(NetParticipantEntry entry, byte mode)
    {
        string participantId = entry.ParticipantId;
        _pending[participantId] = entry.ModelId ?? string.Empty;
        string resourceId = mode == 1 ? CombatAvatarResourceId : RemoteAvatarResourceId;
        GameObject instance = null;
        try
        {
            instance = await ResourceMgr.instance.InstantiateAsync(resourceId);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[Net] 生成远端角色失败：" + exception.Message, this);
        }
        if (!_pending.Remove(participantId))
        {
            if (instance)
            {
                ResourceMgr.instance.ReleaseInstance(instance);
            }
            return;
        }
        if (!instance)
        {
            return;
        }
        if (_manager == null || !IsParticipantActive(participantId))
        {
            ResourceMgr.instance.ReleaseInstance(instance);
            return;
        }

        instance.name = AvatarNamePrefix + participantId;
        ConfigureAvatar(instance, entry, mode);
        _avatars[participantId] = instance;
        _avatarNames[participantId] = entry.DisplayName ?? string.Empty;
        _avatarModels[participantId] = entry.ModelId ?? string.Empty;
        _avatarModes[participantId] = mode;
        AvatarSpawned?.Invoke(participantId, instance);
    }

    private static void DisableBehaviour<T>(GameObject instance) where T : Behaviour
    {
        T component = instance.GetComponent<T>();
        if (component)
        {
            component.enabled = false;
        }
    }

    private void ConfigureAvatar(GameObject instance, NetParticipantEntry entry, byte mode)
    {
        DisableBehaviour<LobbyPlayerInputCtrl>(instance);
        DisableBehaviour<LobbyPlayerMoveCtrl>(instance);
        DisableBehaviour<LobbyPlayerCameraCtrl>(instance);
        Camera[] cameras = instance.GetComponentsInChildren<Camera>(true);
        for (int i = 0; i < cameras.Length; i++)
        {
            if (cameras[i])
            {
                cameras[i].gameObject.SetActive(false);
            }
        }
        if (instance.TryGetComponent(out PlayerControlAuthorityCtrl authority))
        {
            authority.SetAuthority(PlayerControlAuthority.RemotePlayer);
        }
        PlayerControlAuthorityApplier applier = instance.GetComponent<PlayerControlAuthorityApplier>();
        if (applier)
        {
            applier.ApplyAuthority();
            applier.enabled = false;
        }
        DisableBehaviour<AIPlayerCtrl>(instance);
        DisableBehaviour<PlayerActionCtrl>(instance);
        DisableBehaviour<PlayerMoveCtrl>(instance);
        DisableBehaviour<PlayerAimCtrl>(instance);
        DisableBehaviour<WeaponCombatCtrl>(instance);
        if (instance.TryGetComponent(out PlayerThrowableCtrl throwable))
        {
            throwable.SetRemoteDriven(true);
            throwable.enabled = true;
        }
        DisableBehaviour<PlayerInteractionCtrl>(instance);
        DisableBehaviour<FirstPersonCameraCtrl>(instance);
        DisableBehaviour<FirstPersonCameraMotionCtrl>(instance);
        DisableBehaviour<PlayerCollisionCtrl>(instance);
        DisableBehaviour<PlayerViewEndpoint>(instance);
        DisableBehaviour<PlayerSignalCtrl>(instance);
        if (instance.TryGetComponent(out WeaponActionCtrl weaponAction))
        {
            weaponAction.SetRemoteDriven(true);
        }
        if (instance.TryGetComponent(out CharacterController controller))
        {
            controller.enabled = false;
        }
        EnsureAvatarCollider(instance);
        RoomPlayerIdentity identity = RoomPlayerIdentity.Ensure(instance);
        if (identity)
        {
            identity.SetParticipantId(entry.ParticipantId);
        }
        if (instance.TryGetComponent(out PlayerInfo info))
        {
            info.SetPlayerName(entry.DisplayName);
        }
        if (mode == (byte)LobbyCombatMode.ShootingRange &&
            instance.TryGetComponent(out CharacterHealth rangeHealth))
        {
            rangeHealth.PreventLethalThrowableDamage = true;
        }
        LobbyPlayerAnimationCtrl.Attach(instance);
        PlaceAtSpawnPoint(entry.ParticipantId, instance);
        ApplyModel(instance, entry.ModelId, mode);
        IgnoreAvatarCollisions(instance);
    }

    private static void EnsureAvatarCollider(GameObject instance)
    {
        if (instance.TryGetComponent(out CharacterController _) ||
            instance.GetComponentInChildren<Collider>(true))
        {
            return;
        }
        CapsuleCollider body = instance.AddComponent<CapsuleCollider>();
        body.center = new Vector3(0f, 0.9f, 0f);
        body.height = 1.8f;
        body.radius = 0.35f;
        Rigidbody physics = instance.AddComponent<Rigidbody>();
        physics.isKinematic = true;
        physics.useGravity = false;
    }

    private async void ApplyModel(GameObject avatar, string modelId, byte mode)
    {
        if (!avatar || string.IsNullOrWhiteSpace(modelId))
        {
            return;
        }
        try
        {
            if (mode == 1)
            {
                PlayerCharacterModelCtrl combatModel = avatar.GetComponent<PlayerCharacterModelCtrl>();
                if (combatModel)
                {
                    await combatModel.SwitchModelAsync(modelId);
                    LobbyPlayerAnimationCtrl.Attach(avatar);
                    IgnoreAvatarCollisions(avatar);
                    return;
                }
            }
            LobbyCharacterModelCtrl lobbyModel = avatar.GetComponent<LobbyCharacterModelCtrl>();
            if (lobbyModel)
            {
                await lobbyModel.SwitchModelAsync(modelId);
                LobbyPlayerAnimationCtrl.Attach(avatar);
                IgnoreAvatarCollisions(avatar);
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[Net] 切换远端角色模型失败：" + exception.Message, this);
        }
    }

    private void UpdateAvatar(NetParticipantEntry entry, GameObject avatar)
    {
        if (_avatarNames.TryGetValue(entry.ParticipantId, out string name) &&
            !string.Equals(name, entry.DisplayName, StringComparison.Ordinal))
        {
            _avatarNames[entry.ParticipantId] = entry.DisplayName ?? string.Empty;
            if (avatar.TryGetComponent(out PlayerInfo info))
            {
                info.SetPlayerName(entry.DisplayName);
            }
        }
        if (_avatarModels.TryGetValue(entry.ParticipantId, out string modelId) &&
            !string.Equals(modelId, entry.ModelId, StringComparison.Ordinal))
        {
            _avatarModels[entry.ParticipantId] = entry.ModelId ?? string.Empty;
            byte mode;
            if (!_avatarModes.TryGetValue(entry.ParticipantId, out mode))
            {
                mode = ResolveMode(entry.ParticipantId);
            }
            ApplyModel(avatar, entry.ModelId, mode);
        }
    }

    private void PlaceAtSpawnPoint(string participantId, GameObject avatar)
    {
        if (_relay != null && _relay.TryGetTarget(participantId, out Vector3 position, out float yaw))
        {
            avatar.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            return;
        }
        if (LocalPlayerLocator.TryGet(out GameObject local) && local)
        {
            int index = _avatars.Count + _pending.Count + 1;
            float angle = index * 60f * Mathf.Deg2Rad;
            Vector3 origin = local.transform.position;
            Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 2.5f;
            Vector3 spawnPosition = origin + offset;
            if (Physics.Raycast(spawnPosition + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 8f,
                    ~0, QueryTriggerInteraction.Ignore))
            {
                spawnPosition = hit.point;
            }
            avatar.transform.SetPositionAndRotation(spawnPosition, local.transform.rotation);
            return;
        }
        avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
    }

    private void RemoveAvatar(string participantId)
    {
        if (!_avatars.TryGetValue(participantId, out GameObject avatar))
        {
            return;
        }
        _avatars.Remove(participantId);
        _avatarNames.Remove(participantId);
        _avatarModels.Remove(participantId);
        _avatarModes.Remove(participantId);
        if (!avatar)
        {
            return;
        }
        if (ResourceMgr.instance != null)
        {
            ResourceMgr.instance.ReleaseInstance(avatar);
        }
        else
        {
            Destroy(avatar);
        }
        AvatarDespawned?.Invoke(participantId);
    }

    private bool IsParticipantActive(string participantId)
    {
        if (_manager == null || _manager.Role == NetworkRole.Offline ||
            !_manager.IsInRoomLobby ||
            SceneManager.GetActiveScene().name != LobbySceneName)
        {
            return false;
        }
        return ContainsParticipant(_manager.Roster, participantId, _manager.LocalParticipantId ?? string.Empty);
    }

    private static bool ContainsParticipant(
        IReadOnlyList<NetParticipantEntry> roster,
        string participantId,
        string localId)
    {
        if (string.Equals(participantId, localId, StringComparison.Ordinal))
        {
            return false;
        }
        for (int i = 0; i < roster.Count; i++)
        {
            NetParticipantEntry entry = roster[i];
            if (entry != null && string.Equals(entry.ParticipantId, participantId, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }
}
