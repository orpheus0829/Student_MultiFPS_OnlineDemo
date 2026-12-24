using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class NetworkRoomLobbyFx : MonoBehaviour
{
    private const string LobbySceneName = "Lobby";
    private const string CatalogResourceId = "weapon.catalog";

    private NetworkMgr _manager;
    private GameObject _boundPlayer;
    private WeaponCombatCtrl _boundCombat;
    private PlayerThrowableCtrl _boundThrowable;
    private readonly Dictionary<CharacterHealth, TargetDeathWatcher> _boundTargets =
        new Dictionary<CharacterHealth, TargetDeathWatcher>();
    private readonly Dictionary<string, ThrowableWeaponDefinitionSO> _throwableDefinitions =
        new Dictionary<string, ThrowableWeaponDefinitionSO>(StringComparer.Ordinal);
    private Task _catalogTask;
    private float _targetScanTimer;
    private bool _subscribed;
    private bool _suppressEvents;
    private bool _suppressTargetBroadcast;

    private void OnEnable()
    {
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager == null)
        {
            return;
        }
        _manager.HostPacketReceived += HandleHostPacket;
        _manager.ClientPacketReceived += HandleClientPacket;
        _manager.StateChanged += HandleStateChanged;
        BulletImpactCtrl.ImpactCreated += HandleImpactCreated;
        BulletImpactCtrl.BloodMistCreated += HandleBloodMistCreated;
        PlayerMeleeCombatCtrl.MeleeEffectCreated += HandleMeleeEffectCreated;
        ThrowableEffectBase.NetworkDetonated += HandleThrowableDetonated;
        BombExplosionEffect.ExplosionSpawned += HandleBombExplosion;
        _subscribed = true;
    }

    private void OnDisable()
    {
        if (_subscribed && _manager != null)
        {
            _manager.HostPacketReceived -= HandleHostPacket;
            _manager.ClientPacketReceived -= HandleClientPacket;
            _manager.StateChanged -= HandleStateChanged;
            _subscribed = false;
        }
        BulletImpactCtrl.ImpactCreated -= HandleImpactCreated;
        BulletImpactCtrl.BloodMistCreated -= HandleBloodMistCreated;
        PlayerMeleeCombatCtrl.MeleeEffectCreated -= HandleMeleeEffectCreated;
        ThrowableEffectBase.NetworkDetonated -= HandleThrowableDetonated;
        BombExplosionEffect.ExplosionSpawned -= HandleBombExplosion;
        UnbindLocalPlayer();
        UnbindTargets();
    }

    private void Update()
    {
        if (!IsSessionActive())
        {
            UnbindLocalPlayer();
            UnbindTargets();
            return;
        }
        if (!IsRoomLobby())
        {
            UnbindTargets();
            return;
        }
        BindLocalPlayer();
        _targetScanTimer -= Time.unscaledDeltaTime;
        if (_targetScanTimer <= 0f)
        {
            _targetScanTimer = 0.5f;
            BindTargets();
        }
    }

    private bool IsSessionActive()
    {
        if (_manager == null || _manager.Role == NetworkRole.Offline)
        {
            return false;
        }
        if (_manager.State == NetworkState.Hosting ||
            _manager.State == NetworkState.Lobby)
        {
            return SceneManager.GetActiveScene().name == LobbySceneName;
        }
        return _manager.State == NetworkState.InMatch;
    }

    private bool IsRoomLobby()
    {
        return _manager != null && _manager.IsInRoomLobby &&
            SceneManager.GetActiveScene().name == LobbySceneName;
    }

    private bool CanPublishLocalFx()
    {
        if (_suppressEvents || !IsSessionActive() ||
            string.IsNullOrWhiteSpace(_manager.LocalParticipantId))
        {
            return false;
        }
        if (_manager.State == NetworkState.InMatch)
        {
            return _manager.IsHost;
        }
        return _manager.IsHost || _manager.IsClient;
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (!IsSessionActive())
        {
            UnbindLocalPlayer();
            UnbindTargets();
        }
    }

    private void BindLocalPlayer()
    {
        GameObject local;
        if (!LocalPlayerLocator.TryGet(out local) || !local)
        {
            UnbindLocalPlayer();
            return;
        }
        if (local == _boundPlayer)
        {
            return;
        }
        UnbindLocalPlayer();
        _boundPlayer = local;
        _boundCombat = local.GetComponent<WeaponCombatCtrl>();
        if (_boundCombat)
        {
            _boundCombat.ShotFired += HandleShotFired;
            _boundCombat.ProjectileLaunched += HandleProjectileLaunched;
        }
        _boundThrowable = local.GetComponent<PlayerThrowableCtrl>();
        if (_boundThrowable)
        {
            _boundThrowable.ProjectileLaunched += HandleProjectileLaunched;
        }
    }

    private void UnbindLocalPlayer()
    {
        if (_boundCombat)
        {
            _boundCombat.ShotFired -= HandleShotFired;
            _boundCombat.ProjectileLaunched -= HandleProjectileLaunched;
        }
        if (_boundThrowable)
        {
            _boundThrowable.ProjectileLaunched -= HandleProjectileLaunched;
        }
        _boundPlayer = null;
        _boundCombat = null;
        _boundThrowable = null;
    }

    private void BindTargets()
    {
        RangeTargetManagerInteraction manager = FindFirstObjectByType<RangeTargetManagerInteraction>();
        if (!manager)
        {
            UnbindTargets();
            return;
        }
        IReadOnlyList<RangeTargetCtrl> targets = manager.GetTargets();
        if (targets == null || targets.Count == 0)
        {
            UnbindTargets();
            return;
        }
        List<CharacterHealth> active = new List<CharacterHealth>();
        for (int i = 0; i < targets.Count; i++)
        {
            if (!targets[i]) continue;
            CharacterHealth health = targets[i].GetComponent<CharacterHealth>();
            if (!health) continue;
            active.Add(health);
            if (!_boundTargets.ContainsKey(health))
            {
                _boundTargets[health] = new TargetDeathWatcher(this, targets[i], health);
            }
        }
        List<CharacterHealth> stale = new List<CharacterHealth>();
        foreach (CharacterHealth health in _boundTargets.Keys)
        {
            if (!active.Contains(health)) stale.Add(health);
        }
        for (int i = 0; i < stale.Count; i++)
        {
            TargetDeathWatcher watcher;
            if (_boundTargets.TryGetValue(stale[i], out watcher))
            {
                watcher.Dispose();
                _boundTargets.Remove(stale[i]);
            }
        }
    }

    private void UnbindTargets()
    {
        foreach (TargetDeathWatcher watcher in _boundTargets.Values)
        {
            watcher.Dispose();
        }
        _boundTargets.Clear();
    }

    private void HandleShotFired(WeaponDefinitionSO definition)
    {
        if (!CanPublishLocalFx() || !_boundPlayer)
        {
            return;
        }
        Vector3 position = _boundPlayer.transform.position + Vector3.up * 1.4f +
            _boundPlayer.transform.forward * 0.6f;
        PlayerWeaponViewCtrl view = _boundPlayer.GetComponent<PlayerWeaponViewCtrl>();
        if (view && view.ThirdPersonMuzzlePoint)
        {
            position = view.ThirdPersonMuzzlePoint.position;
        }
        string resourceId = definition && definition.Effects != null
            ? definition.Effects.MuzzleFlashResourceId : string.Empty;
        Publish(new NetRoomFxMessage(NetRoomFxKind.Shot, _manager.LocalParticipantId,
            position, _boundPlayer.transform.forward, resourceId, 0f, -1));
    }

    private void HandleProjectileLaunched(
        ThrowableWeaponDefinitionSO definition,
        Vector3 position,
        Vector3 velocity)
    {
        if (!CanPublishLocalFx() || !definition)
        {
            return;
        }
        Publish(new NetRoomFxMessage(NetRoomFxKind.Throw, _manager.LocalParticipantId,
            position, velocity, definition.Basic.WeaponId, definition.FuseDuration, -1));
    }

    private void HandleProjectileLaunched(
        WeaponDefinitionSO definition,
        WeaponProjectileCtrl projectile,
        Ray shotRay)
    {
        if (!CanPublishLocalFx() || !projectile || !_boundCombat ||
            string.IsNullOrWhiteSpace(_boundCombat.ProjectileResourceId))
        {
            return;
        }
        Publish(new NetRoomFxMessage(NetRoomFxKind.Projectile, _manager.LocalParticipantId,
            shotRay.origin, shotRay.direction, _boundCombat.ProjectileResourceId,
            definition && definition.Damage != null ? definition.Damage.ProjectileSpeed : 0f,
            -1, definition && definition.Damage != null ? definition.Damage.MaximumHitRange : 0f));
    }

    private void HandleImpactCreated(
        BulletImpactCtrl controller,
        Vector3 position,
        Vector3 normal,
        int surface)
    {
        if (!CanPublishLocalFx())
        {
            return;
        }
        if (IsRoomLobby() && !IsLocalPlayerController(controller))
        {
            return;
        }
        Publish(new NetRoomFxMessage(NetRoomFxKind.Impact, _manager.LocalParticipantId,
            position, normal, string.Empty, 0f, -1, 1f, surface));
    }

    private void HandleBloodMistCreated(
        BulletImpactCtrl controller,
        Vector3 position,
        Vector3 direction)
    {
        if (!CanPublishLocalFx())
        {
            return;
        }
        if (IsRoomLobby() && !IsLocalPlayerController(controller))
        {
            return;
        }
        Publish(new NetRoomFxMessage(NetRoomFxKind.BloodMist, _manager.LocalParticipantId,
            position, direction, string.Empty, 0f, -1));
    }

    private void HandleMeleeEffectCreated(
        PlayerMeleeCombatCtrl controller,
        Vector3 position,
        Vector3 direction,
        float scale)
    {
        if (!CanPublishLocalFx() || !controller)
        {
            return;
        }
        if (IsRoomLobby() && !IsLocalPlayerController(controller))
        {
            return;
        }
        Publish(new NetRoomFxMessage(NetRoomFxKind.Melee, _manager.LocalParticipantId,
            position, direction, string.Empty, 0f, -1, scale));
    }

    private void HandleThrowableDetonated(
        ThrowableEffectBase effect,
        Vector3 position,
        string weaponId)
    {
        if (!CanPublishLocalFx() || !effect || string.IsNullOrWhiteSpace(weaponId))
        {
            return;
        }
        if (IsRoomLobby() && !IsLocalPlayerController(effect))
        {
            return;
        }
        Publish(new NetRoomFxMessage(NetRoomFxKind.ThrowableDetonate,
            _manager.LocalParticipantId, position, Vector3.zero, weaponId, 0f, -1));
    }

    private void HandleBombExplosion(Vector3 worldPosition, float scale)
    {
        if (!CanPublishLocalFx())
        {
            return;
        }
        Publish(new NetRoomFxMessage(NetRoomFxKind.Explosion,
            _manager.LocalParticipantId, worldPosition, Vector3.zero,
            string.Empty, 0f, -1, scale));
    }

    private bool IsLocalPlayerController(Component component)
    {
        if (!component || !_boundPlayer)
        {
            return false;
        }
        return component.gameObject == _boundPlayer ||
            component.transform.IsChildOf(_boundPlayer.transform);
    }

    private void NotifyTargetDied(RangeTargetCtrl target)
    {
        if (_suppressTargetBroadcast ||
            !IsRoomLobby() ||
            string.IsNullOrWhiteSpace(_manager.LocalParticipantId))
        {
            return;
        }
        int index = -1;
        RangeTargetManagerInteraction manager = FindFirstObjectByType<RangeTargetManagerInteraction>();
        if (manager)
        {
            IReadOnlyList<RangeTargetCtrl> targets = manager.GetTargets();
            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i] == target)
                {
                    index = i;
                    break;
                }
            }
        }
        Publish(new NetRoomFxMessage(NetRoomFxKind.TargetDied, _manager.LocalParticipantId,
            target.transform.position, Vector3.zero, string.Empty, 0f, index));
    }

    private void Publish(NetRoomFxMessage message)
    {
        if (message == null || !IsSessionActive() || _suppressEvents)
        {
            return;
        }
        byte[] payload = NetProtocol.EncodeRoomFx(message);
        if (_manager.IsHost)
        {
            _manager.BroadcastToParticipants(NetMessageId.RoomFx, payload);
        }
        else if (_manager.IsClient)
        {
            _manager.SendToHost(NetMessageId.RoomFx, payload);
        }
    }

    private void HandleHostPacket(NetworkParticipant participant, NetPacket packet)
    {
        if (packet == null || packet.Type != NetMessageId.RoomFx ||
            !_manager || !_manager.IsHost || !IsSessionActive())
        {
            return;
        }
        NetRoomFxMessage message;
        if (!NetProtocol.TryDecodeRoomFx(packet.Payload, 0, packet.Payload.Length, out message))
        {
            return;
        }
        if (!string.Equals(participant.ParticipantId, message.ParticipantId, StringComparison.Ordinal))
        {
            return;
        }
        _manager.BroadcastToParticipants(NetMessageId.RoomFx, packet.Payload);
    }

    private void HandleClientPacket(NetPacket packet)
    {
        if (packet == null || packet.Type != NetMessageId.RoomFx ||
            !_manager || !_manager.IsClient || !IsSessionActive())
        {
            return;
        }
        NetRoomFxMessage message;
        if (!NetProtocol.TryDecodeRoomFx(packet.Payload, 0, packet.Payload.Length, out message))
        {
            return;
        }
        if (_manager.State != NetworkState.InMatch &&
            string.Equals(message.ParticipantId, _manager.LocalParticipantId, StringComparison.Ordinal))
        {
            return;
        }
        ApplyFx(message);
    }

    private void ApplyFx(NetRoomFxMessage message)
    {
        if (!IsSessionActive() || message == null)
        {
            return;
        }
        _suppressEvents = true;
        try
        {
            if (message.Kind == NetRoomFxKind.Shot)
            {
                _ = PlayMuzzleFlashAsync(message.Position, message.Direction, message.ResourceId);
            }
            else if (message.Kind == NetRoomFxKind.Throw)
            {
                _ = PlayThrowableAsync(message.Position, message.Direction,
                    message.ResourceId, message.Fuse);
            }
            else if (message.Kind == NetRoomFxKind.TargetDied)
            {
                KillTarget(message.TargetIndex, message.Position);
            }
            else if (message.Kind == NetRoomFxKind.Impact)
            {
                ApplyImpact(message.Position, message.Direction, message.Surface);
            }
            else if (message.Kind == NetRoomFxKind.BloodMist)
            {
                ApplyBloodMist(message.Position, message.Direction);
            }
            else if (message.Kind == NetRoomFxKind.Melee)
            {
                PlayerMeleeCombatCtrl.ApplyRemoteMeleeEffect(
                    message.Position, message.Direction, message.Scale);
            }
            else if (message.Kind == NetRoomFxKind.Projectile)
            {
                _ = PlayProjectileAsync(message.Position, message.ResourceId, message.Fuse);
            }
            else if (message.Kind == NetRoomFxKind.Explosion)
            {
                BombExplosionEffect.Spawn(message.Position, message.Scale, null, false);
            }
            else if (message.Kind == NetRoomFxKind.ThrowableDetonate)
            {
                _ = PlayThrowableDetonationAsync(message.Position, message.ResourceId);
            }
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private static void ApplyImpact(Vector3 position, Vector3 normal, int surface)
    {
        BulletImpactCtrl[] controllers = FindObjectsByType<BulletImpactCtrl>(FindObjectsSortMode.None);
        for (int i = 0; i < controllers.Length; i++)
        {
            if (controllers[i] && controllers[i].isActiveAndEnabled)
            {
                controllers[i].ApplyRemoteImpact(position, normal, surface);
                return;
            }
        }
    }

    private static void ApplyBloodMist(Vector3 position, Vector3 direction)
    {
        BulletImpactCtrl[] controllers = FindObjectsByType<BulletImpactCtrl>(FindObjectsSortMode.None);
        for (int i = 0; i < controllers.Length; i++)
        {
            if (controllers[i] && controllers[i].isActiveAndEnabled)
            {
                controllers[i].ApplyRemoteBloodMist(position, direction);
                return;
            }
        }
    }

    private async Task PlayMuzzleFlashAsync(Vector3 position, Vector3 direction, string resourceId)
    {
        ResourceMgr resources = ResourceMgr.instance;
        if (!resources || string.IsNullOrWhiteSpace(resourceId))
        {
            return;
        }
        GameObject flash;
        try
        {
            Quaternion rotation = direction.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(direction.normalized) : Quaternion.identity;
            flash = await resources.InstantiateAsync(resourceId, position, rotation);
        }
        catch (Exception)
        {
            return;
        }
        if (!flash || !this) return;
        ParticleSystem[] particles = flash.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particles.Length; i++)
        {
            particles[i].Play(true);
        }
        StartCoroutine(ReleaseAfter(flash, 0.12f));
    }

    private async Task PlayProjectileAsync(
        Vector3 position,
        string resourceId,
        float speed)
    {
        ResourceMgr resources = ResourceMgr.instance;
        if (!resources || string.IsNullOrWhiteSpace(resourceId))
        {
            return;
        }
        GameObject instance;
        try
        {
            instance = await resources.InstantiateAsync(resourceId, position, Quaternion.identity);
        }
        catch (Exception)
        {
            return;
        }
        if (!instance || !this)
        {
            if (instance) resources.ReleaseInstance(instance);
            return;
        }
        if (!instance.TryGetComponent(out WeaponProjectileCtrl projectile))
        {
            resources.ReleaseInstance(instance);
            return;
        }
        projectile.VisualOnly = true;
        StartCoroutine(ReleaseAfter(instance, 0.25f));
    }

    private async Task PlayThrowableAsync(
        Vector3 position,
        Vector3 velocity,
        string weaponId,
        float fuse)
    {
        ResourceMgr resources = ResourceMgr.instance;
        if (!resources || string.IsNullOrWhiteSpace(weaponId))
        {
            return;
        }
        ThrowableWeaponDefinitionSO definition = await ResolveThrowableDefinition(weaponId);
        if (!definition || !this || string.IsNullOrWhiteSpace(definition.ProjectilePrefabResourceId))
        {
            return;
        }
        GameObject instance;
        try
        {
            instance = await resources.InstantiateAsync(
                definition.ProjectilePrefabResourceId, position, Quaternion.identity);
        }
        catch (Exception)
        {
            return;
        }
        if (!instance || !this)
        {
            if (instance) resources.ReleaseInstance(instance);
            return;
        }
        ThrowableEffectBase effect;
        if (!instance.TryGetComponent(out effect))
        {
            resources.ReleaseInstance(instance);
            return;
        }
        effect.VisualOnly = true;
        effect.Launch(definition, null, velocity);
        StartCoroutine(ReleaseAfter(instance, Mathf.Max(1f, fuse + 3f)));
    }

    private async Task PlayThrowableDetonationAsync(Vector3 position, string weaponId)
    {
        ResourceMgr resources = ResourceMgr.instance;
        if (!resources || string.IsNullOrWhiteSpace(weaponId))
        {
            return;
        }
        ThrowableWeaponDefinitionSO definition = await ResolveThrowableDefinition(weaponId);
        if (!definition || !this || string.IsNullOrWhiteSpace(definition.ProjectilePrefabResourceId))
        {
            return;
        }
        GameObject instance;
        try
        {
            instance = await resources.InstantiateAsync(
                definition.ProjectilePrefabResourceId, position, Quaternion.identity);
        }
        catch (Exception)
        {
            return;
        }
        if (!instance || !this)
        {
            if (instance) resources.ReleaseInstance(instance);
            return;
        }
        ThrowableEffectBase effect;
        if (!instance.TryGetComponent(out effect))
        {
            resources.ReleaseInstance(instance);
            return;
        }
        effect.Launch(definition, null, Vector3.zero);
        effect.DetonateVisualOnlyNow();
        StartCoroutine(ReleaseAfter(instance, 6f));
    }

    private async Task<ThrowableWeaponDefinitionSO> ResolveThrowableDefinition(string weaponId)
    {
        ThrowableWeaponDefinitionSO cached;
        if (_throwableDefinitions.TryGetValue(weaponId, out cached))
        {
            return cached;
        }
        if (_catalogTask == null || _catalogTask.IsCompleted)
        {
            _catalogTask = LoadCatalogAsync();
        }
        try
        {
            await _catalogTask;
        }
        catch (Exception)
        {
            return null;
        }
        return _throwableDefinitions.TryGetValue(weaponId, out cached) ? cached : null;
    }

    private async Task LoadCatalogAsync()
    {
        ResourceMgr resources = ResourceMgr.instance;
        if (!resources) return;
        WeaponCatalogSO catalog;
        try
        {
            catalog = await resources.LoadAsync<WeaponCatalogSO>(CatalogResourceId);
        }
        catch (Exception)
        {
            return;
        }
        if (!catalog) return;
        IReadOnlyList<string> ids = catalog.ThrowableResourceIds;
        for (int i = 0; i < ids.Count; i++)
        {
            ThrowableWeaponDefinitionSO definition;
            try
            {
                definition = await resources.LoadAsync<ThrowableWeaponDefinitionSO>(ids[i]);
            }
            catch (Exception)
            {
                continue;
            }
            if (definition && !string.IsNullOrWhiteSpace(definition.Basic.WeaponId) &&
                !_throwableDefinitions.ContainsKey(definition.Basic.WeaponId))
            {
                _throwableDefinitions[definition.Basic.WeaponId] = definition;
            }
        }
        resources.Release<WeaponCatalogSO>(CatalogResourceId);
    }

    private void KillTarget(int targetIndex, Vector3 position)
    {
        RangeTargetManagerInteraction manager = FindFirstObjectByType<RangeTargetManagerInteraction>();
        if (!manager) return;
        IReadOnlyList<RangeTargetCtrl> targets = manager.GetTargets();
        if (targets == null || targets.Count == 0) return;
        RangeTargetCtrl target = null;
        if (targetIndex >= 0 && targetIndex < targets.Count)
        {
            target = targets[targetIndex];
        }
        if (!target || Vector3.Distance(target.transform.position, position) > 4f)
        {
            float best = 4f;
            for (int i = 0; i < targets.Count; i++)
            {
                if (!targets[i]) continue;
                float distance = Vector3.Distance(targets[i].transform.position, position);
                if (distance < best)
                {
                    best = distance;
                    target = targets[i];
                }
            }
        }
        if (!target) return;
        CharacterHealth health = target.GetComponent<CharacterHealth>();
        if (!health || health.IsDead) return;
        _suppressTargetBroadcast = true;
        try
        {
            health.ApplyNetworkDamage(99999f);
        }
        finally
        {
            _suppressTargetBroadcast = false;
        }
    }

    private IEnumerator ReleaseAfter(GameObject instance, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        if (!instance) yield break;
        if (ResourceMgr.instance != null)
        {
            ResourceMgr.instance.ReleaseInstance(instance);
        }
        else
        {
            Destroy(instance);
        }
    }

    private sealed class TargetDeathWatcher
    {
        private readonly NetworkRoomLobbyFx _owner;
        private readonly RangeTargetCtrl _target;
        private readonly CharacterHealth _health;

        public TargetDeathWatcher(
            NetworkRoomLobbyFx owner,
            RangeTargetCtrl target,
            CharacterHealth health)
        {
            _owner = owner;
            _target = target;
            _health = health;
            _health.Died += HandleDied;
        }

        private void HandleDied()
        {
            _owner.NotifyTargetDied(_target);
        }

        public void Dispose()
        {
            if (_health) _health.Died -= HandleDied;
        }
    }
}
