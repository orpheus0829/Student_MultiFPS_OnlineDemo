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
            if (participant == null || participant.IsAI || participant.IsLocalPlayer ||
                participant.IsBound || _pending.Contains(participant.Slot))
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
            _spawned.Add(instance);
            _spawnedSlots.Add(slot);
            Configure(instance, participant, _manager.IsHost);
            MatchManager match = MatchManager.Instance;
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
        PlayerControlAuthorityApplier applier =
            instance.GetComponent<PlayerControlAuthorityApplier>();
        if (applier)
        {
            applier.ApplyAuthority();
        }
        SetComponentEnabled<PlayerActionCtrl>(instance, hostAuthority);
        SetComponentEnabled<PlayerMoveCtrl>(instance, hostAuthority);
        SetComponentEnabled<PlayerAimCtrl>(instance, hostAuthority);
        SetComponentEnabled<WeaponCombatCtrl>(instance, hostAuthority);
        SetComponentEnabled<WeaponActionCtrl>(instance, hostAuthority);
        SetComponentEnabled<FirstPersonCameraCtrl>(instance, hostAuthority);
        CharacterController characterController =
            instance.GetComponent<CharacterController>();
        if (characterController)
        {
            characterController.enabled = hostAuthority;
        }
        if (!hostAuthority)
        {
            SetComponentEnabled<PlayerAnimationCtrl>(instance, false);
            AttachRemoteAnimation(instance);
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
    }

    private static void AttachRemoteAnimation(GameObject instance)
    {
        LobbyPlayerAnimationCtrl animation = instance.GetComponent<LobbyPlayerAnimationCtrl>();
        if (!animation)
        {
            animation = instance.AddComponent<LobbyPlayerAnimationCtrl>();
        }
        animation.RemoteDriven = true;
        PlayerCharacterModelCtrl models = instance.GetComponent<PlayerCharacterModelCtrl>();
        Animator body = models ? models.CurrentBodyAnimator : null;
        if (!body)
        {
            body = instance.GetComponentInChildren<Animator>(true);
        }
        if (body)
        {
            animation.SetAnimator(body);
        }
    }

    private static async Task ApplyRemoteModelAsync(PlayerCharacterModelCtrl models, string modelId)
    {
        if (!models || string.IsNullOrWhiteSpace(modelId))
        {
            return;
        }
        await models.SwitchModelAsync(modelId);
        if (models)
        {
            AttachRemoteAnimation(models.gameObject);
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
