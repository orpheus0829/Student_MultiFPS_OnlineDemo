using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkAvatarFactory : MonoBehaviour
{
    private const string RemotePlayerResourceId = "character.ai_player.prefab";
    private const float SyncInterval = 0.25f;

    private readonly List<GameObject> _spawned = new List<GameObject>();
    private readonly List<int> _spawnedSlots = new List<int>();
    private readonly HashSet<int> _pending = new HashSet<int>();
    private NetworkMgr _manager;
    private NetEntityRegistry _registry;
    private float _nextSync;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        _registry = GetComponent<NetEntityRegistry>();
        _manager.StateChanged += HandleStateChanged;
    }

    private void OnDisable()
    {
        if (_manager != null)
        {
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
        ClearSpawned();
    }

    private void Update()
    {
        if (_manager == null || _manager.State != NetworkState.InMatch)
        {
            return;
        }
        if (Time.unscaledTime < _nextSync)
        {
            return;
        }
        _nextSync = Time.unscaledTime + SyncInterval;
        MatchManager match = MatchManager.Instance;
        if (!match || match.Config == null)
        {
            return;
        }
        IReadOnlyList<MatchParticipant> roster = match.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            MatchParticipant participant = roster[i];
            if (participant == null || participant.IsLocalPlayer ||
                participant.IsBound || _pending.Contains(participant.Slot) ||
                (participant.IsAI && _manager.IsHost))
            {
                continue;
            }
            _pending.Add(participant.Slot);
            _ = SpawnAsync(participant);
        }
    }

    private async Task SpawnAsync(MatchParticipant participant)
    {
        int slot = participant.Slot;
        try
        {
            Vector3 position = Vector3.zero;
            if (LocalPlayerLocator.TryGet(out GameObject local))
            {
                position = local.transform.position + Vector3.right * 2f;
            }
            GameObject instance = await ResourceMgr.instance.InstantiateAsync(
                RemotePlayerResourceId, position, Quaternion.identity);
            if (!instance || !this || _manager == null ||
                _manager.State != NetworkState.InMatch)
            {
                if (instance)
                {
                    ResourceMgr.instance.ReleaseInstance(instance);
                }
                return;
            }
            MatchManager match = MatchManager.Instance;
            if (!match || match.GetParticipantBySlot(slot) == null)
            {
                ResourceMgr.instance.ReleaseInstance(instance);
                return;
            }
            _spawned.Add(instance);
            _spawnedSlots.Add(slot);
            Configure(instance, participant, _manager.IsHost);
            CharacterHealth health = instance.GetComponent<CharacterHealth>();
            if (match && health)
            {
                match.BindParticipant(slot, health);
            }
            if (_registry)
            {
                _registry.Register(slot, instance);
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("远程玩家实体生成失败：" + exception.Message);
        }
        finally
        {
            _pending.Remove(slot);
        }
    }

    private static void Configure(GameObject instance, MatchParticipant participant,
        bool hostAuthority)
    {
        AIPlayerCtrl ai = instance.GetComponent<AIPlayerCtrl>();
        if (ai)
        {
            ai.enabled = false;
            Destroy(ai);
        }
        PlayerControlAuthorityCtrl authority =
            instance.GetComponent<PlayerControlAuthorityCtrl>();
        if (authority)
        {
            authority.SetAuthority(PlayerControlAuthority.RemotePlayer);
        }
        FirstPersonCameraCtrl cameraController =
            instance.GetComponentInChildren<FirstPersonCameraCtrl>(true);
        if (cameraController)
        {
            cameraController.SetThirdPerson(true);
        }
        PlayerControlAuthorityApplier applier =
            instance.GetComponent<PlayerControlAuthorityApplier>();
        if (applier)
        {
            applier.ApplyAuthority();
        }
        CharacterController characterController =
            instance.GetComponent<CharacterController>();
        if (characterController)
        {
            characterController.enabled = hostAuthority;
        }
        if (!hostAuthority)
        {
            SetComponentEnabled<PlayerViewEndpoint>(instance, false);
            LobbyPlayerAnimationCtrl.Attach(instance);
        }
        PlayerInfo info = instance.GetComponent<PlayerInfo>();
        if (info)
        {
            info.SetPlayerName(participant.ConfiguredName);
        }
        PlayerCharacterModelCtrl models = instance.GetComponent<PlayerCharacterModelCtrl>();
        if (models && !string.IsNullOrWhiteSpace(participant.ConfiguredModelId))
        {
            if (hostAuthority)
            {
                _ = models.SwitchModelAsync(participant.ConfiguredModelId);
            }
            else
            {
                _ = ApplyRemoteModelAsync(models, participant.ConfiguredModelId);
            }
        }
        ApplyAppearance(instance, participant.ParticipantId);
    }

    private static void ApplyAppearance(GameObject instance, string participantId)
    {
        if (!instance || string.IsNullOrEmpty(participantId) ||
            !NetworkAppearanceStore.TryGet(participantId, out NetAppearanceDetailMessage detail))
        {
            return;
        }
        if (!string.IsNullOrWhiteSpace(detail.AccessoriesJson) &&
            instance.TryGetComponent(out WeaponAccessoryCtrl accessories))
        {
            AccountAccessoryData data =
                NetworkAppearanceStore.Deserialize<AccountAccessoryData>(detail.AccessoriesJson);
            if (data != null)
            {
                accessories.ApplyEquipmentSnapshot(data);
            }
        }
        if (instance.TryGetComponent(out PlayerGloveSkinCtrl gloves))
        {
            gloves.ApplySkinSnapshot(detail.GloveSkinResourceId ?? string.Empty);
        }
    }

    private static Task ApplyRemoteModelAsync(PlayerCharacterModelCtrl models, string modelId)
    {
        if (!models || string.IsNullOrWhiteSpace(modelId))
        {
            return Task.CompletedTask;
        }
        return ApplyRemoteModelCoreAsync(models, modelId);
    }

    private static async Task ApplyRemoteModelCoreAsync(PlayerCharacterModelCtrl models, string modelId)
    {
        await models.SwitchModelAsync(modelId);
        if (models)
        {
            LobbyPlayerAnimationCtrl.Attach(models.gameObject);
        }
    }

    private static void SetComponentEnabled<T>(GameObject instance, bool enabled)
        where T : MonoBehaviour
    {
        T component = instance.GetComponent<T>();
        if (component)
        {
            component.enabled = enabled;
        }
    }

    public void RemoveSlot(int slot)
    {
        _pending.Remove(slot);
        NetworkInterpolator interpolator = GetComponent<NetworkInterpolator>();
        if (interpolator)
        {
            interpolator.RemoveTarget((byte)slot);
        }
        for (int i = _spawnedSlots.Count - 1; i >= 0; i--)
        {
            if (_spawnedSlots[i] != slot)
            {
                continue;
            }
            GameObject instance = _spawned[i];
            if (instance && _registry)
            {
                _registry.Unregister(slot);
            }
            if (instance)
            {
                ResourceMgr.instance.ReleaseInstance(instance);
            }
            _spawned.RemoveAt(i);
            _spawnedSlots.RemoveAt(i);
        }
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.InMatch)
        {
            ClearSpawned();
        }
    }

    private void ClearSpawned()
    {
        for (int i = 0; i < _spawned.Count; i++)
        {
            GameObject instance = _spawned[i];
            if (instance && _registry && i < _spawnedSlots.Count)
            {
                _registry.Unregister(_spawnedSlots[i]);
            }
            if (instance)
            {
                ResourceMgr.instance.ReleaseInstance(instance);
            }
        }
        _spawned.Clear();
        _spawnedSlots.Clear();
        _pending.Clear();
        if (_registry)
        {
            _registry.Clear();
        }
    }
}
