using UnityEngine;

public readonly struct SignalTarget
{
    public readonly Vector3 Position;
    public readonly PlayerInfo Enemy;
    public readonly string WeaponResourceId;
    public readonly bool Recognized;
    public readonly Transform FollowTarget;

    public SignalTarget(Vector3 position, bool recognized = false,
        PlayerInfo enemy = null, string weaponResourceId = null, Transform followTarget = null)
    {
        Position = position;
        Recognized = recognized;
        Enemy = enemy;
        WeaponResourceId = weaponResourceId;
        FollowTarget = followTarget;
    }
}

public static class SignalTargetResolver
{
    private const int DetectionMask = ~((1 << 2) | (1 << 9));

    public static bool CanObserve(PlayerInfo sender, PlayerInfo viewer)
    {
        if (!sender || !viewer || sender.gameObject.scene != viewer.gameObject.scene)
        {
            return false;
        }
        if (sender == viewer)
        {
            return true;
        }
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(sender);
        if (simulation != null && simulation.IsReplay)
        {
            int senderTeam = simulation.GetTeam(sender);
            return simulation.Mode != ModeKind.Solo && senderTeam >= 0 &&
                senderTeam == simulation.GetTeam(viewer);
        }
        MatchManager match = MatchManager.Current;
        if (match && match.Config != null && match.State != MatchState.Idle)
        {
            MatchParticipant first = match.GetParticipant(sender);
            MatchParticipant second = match.GetParticipant(viewer);
            return first != null && second != null && first.Team >= 0 && second.Team >= 0 &&
                match.AreFriendlyParticipants(first, second);
        }
        return sender.TryGetComponent(out RoomPlayerIdentity a) &&
            viewer.TryGetComponent(out RoomPlayerIdentity b) && RoomPlayerIdentity.AreLobbyTeammates(a, b);
    }

    public static SignalTarget Resolve(PlayerInfo sender, Ray ray, SignalDefinition definition)
    {
        Vector3 fallback = FindSurface(sender, ray, definition.Range);
        if (definition.TargetKind == SignalTargetKind.Location)
        {
            return new SignalTarget(fallback, true);
        }
        RaycastHit[] hits = GameplaySimulationPhysics.SphereCastAll(sender, ray, Mathf.Max(0.01f, definition.RecognitionRadius),
            definition.Range, DetectionMask, QueryTriggerInteraction.Collide);
        float nearest = float.PositiveInfinity;
        SignalTarget target = new SignalTarget(fallback);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider collider = hits[i].collider;
            if (!collider || collider.transform.IsChildOf(sender.transform))
            {
                continue;
            }
            PlayerInfo enemy = null;
            string weaponId = null;
            Transform root = null;
            if (definition.TargetKind == SignalTargetKind.Enemy)
            {
                BodyHitbox hitbox = collider.GetComponent<BodyHitbox>();
                CharacterHealth health = hitbox ? hitbox.CharacterHealth : collider.GetComponentInParent<CharacterHealth>();
                if (!health || health.PlayerInfo == sender || hitbox && hitbox.DamageFactor <= 0f ||
                    !CombatDamage.CanDamage(health, sender))
                {
                    continue;
                }
                enemy = health.PlayerInfo;
                root = health.transform;
            }
            else if (definition.TargetKind == SignalTargetKind.Bomb)
            {
                BombEntity bomb = collider.GetComponentInParent<BombEntity>();
                if (!bomb || bomb.State != BombEntityState.OnGround && bomb.State != BombEntityState.Planted)
                {
                    continue;
                }
                root = bomb.transform;
            }
            else if (definition.TargetKind == SignalTargetKind.Weapon)
            {
                DroppedEquipmentEntity weapon = collider.GetComponentInParent<DroppedEquipmentEntity>();
                if (!weapon || !weapon.IsWeapon)
                {
                    continue;
                }
                weaponId = weapon.WeaponResourceId;
                root = weapon.transform;
            }
            if (!root || root.gameObject.scene != sender.gameObject.scene)
            {
                continue;
            }
            Vector3 point = collider.ClosestPoint(ray.GetPoint(Mathf.Max(0f, hits[i].distance)));
            float distance = Vector3.Dot(point - ray.origin, ray.direction);
            if (distance < 0f || distance >= nearest || !IsVisible(sender, root, ray.origin, point))
            {
                continue;
            }
            nearest = distance;
            target = new SignalTarget(point, true, enemy, weaponId, root);
        }
        return target;
    }

    public static SignalDefinition ResolveQuick(SignalCatalogSO catalog, PlayerInfo sender,
        Ray ray, out SignalTarget target)
    {
        SignalDefinition selected = null;
        target = default;
        for (int i = 0; i < catalog.Signals.Count; i++)
        {
            SignalDefinition definition = catalog.Signals[i];
            if (definition == null || !definition.ShowInWheel || definition.QuickPriority <= 0 ||
                selected != null && definition.QuickPriority <= selected.QuickPriority)
            {
                continue;
            }
            SignalTarget candidate = Resolve(sender, ray, definition);
            if (candidate.Recognized)
            {
                selected = definition;
                target = candidate;
            }
        }
        if (selected == null)
        {
            selected = catalog.Find(catalog.QuickFallbackId);
            if (selected != null && selected.ShowInWheel)
            {
                target = Resolve(sender, ray, selected);
            }
            else
            {
                selected = null;
            }
        }
        return selected;
    }

    public static string GetModelId(PlayerInfo player)
    {
        if (player && player.TryGetComponent(out PlayerCharacterModelCtrl battle))
        {
            return battle.CurrentModelId;
        }
        if (player && player.TryGetComponent(out LobbyCharacterModelCtrl lobby))
        {
            return lobby.CurrentModelId;
        }
        return string.Empty;
    }

    private static Vector3 FindSurface(PlayerInfo sender, Ray ray, float range)
    {
        RaycastHit[] hits = GameplaySimulationPhysics.RaycastAll(sender, ray, range, DetectionMask, QueryTriggerInteraction.Ignore);
        float nearest = range;
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].collider && !hits[i].collider.transform.IsChildOf(sender.transform))
            {
                nearest = Mathf.Min(nearest, hits[i].distance);
            }
        }
        return ray.GetPoint(nearest);
    }

    private static bool IsVisible(PlayerInfo sender, Transform target, Vector3 origin, Vector3 point)
    {
        Vector3 delta = point - origin;
        RaycastHit[] hits = GameplaySimulationPhysics.RaycastAll(sender, origin, delta.normalized, delta.magnitude - 0.015f,
            DetectionMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Transform hit = hits[i].collider.transform;
            DroppedEquipmentEntity equipment = hit.GetComponentInParent<DroppedEquipmentEntity>();
            if (hit.GetComponent<BodyHitbox>() || equipment && equipment.IsWeapon || hit.GetComponentInParent<BombEntity>() ||
                hit.GetComponentInParent<CharacterHealth>())
            {
                continue;
            }
            if (!hit.IsChildOf(sender.transform) && !hit.IsChildOf(target))
            {
                return false;
            }
        }
        return true;
    }
}
