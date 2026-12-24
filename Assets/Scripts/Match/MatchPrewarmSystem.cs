using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Profiling;

[DisallowMultipleComponent]
public sealed class MatchPrewarmSystem : MonoBehaviour
{
    private static readonly ProfilerMarker PoolWarmupMarker =
        new ProfilerMarker("GunDemo.MatchPrewarm.PoolWarmup");
    private const int SafetyMargin = 2;
    private const int TracerBudgetPerParticipant = 32;
    private const int FlameBudgetPerActiveThrowable = 30;
    private const int PoolWarmupBatchSize = 8;
    private const int GenericEffectBudgetPerParticipant = 2;

    private static readonly string[] ThrowableDataResourceIds =
    {
        "weapon.throwable.fragmentation.data",
        "weapon.throwable.incendiary.data",
        "weapon.throwable.flash.data",
        "weapon.throwable.stun.data",
        "weapon.throwable.impact.data",
        "weapon.throwable.electric_pulse.data"
    };

    private static readonly string[] CommonAssetPrefabResourceIds =
    {
        "character.player.prefab",
        "character.ai_player.prefab",
        "ui.signal.view",
        "effect.impact.decal",
        BloodMistVisual.ResourceId
    };

    private static readonly string[] CommonAssetSpriteResourceIds =
    {
        "ui.interaction.key.square"
    };

    private static readonly string[] CommonAudioResourceIds =
    {
        "audio.feedback.hit",
        "audio.feedback.kill",
        "audio.feedback.headshot-kill"
    };

    private static readonly string[] ImpactTextureResourceIds =
    {
        "effect.impact.texture.concrete",
        "effect.impact.texture.metal",
        "effect.impact.texture.wood",
        "effect.impact.texture.dirt",
        "effect.impact.texture.brick",
        "effect.impact.texture.glass"
    };

    private readonly List<GameObject> _warmedPrefabs = new List<GameObject>();
    private readonly Dictionary<string, UnityEngine.Object> _loadedAssets =
        new Dictionary<string, UnityEngine.Object>(StringComparer.Ordinal);
    private readonly HashSet<string> _preparedWeaponIds =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private ResourceScope _resources;
    private Task _preparationTask = Task.CompletedTask;
    private int _generation;
    private bool _started;
    public bool HasFailed { get; private set; }

    public Task PreparationTask
    {
        get { return _preparationTask ?? Task.CompletedTask; }
    }

    public bool IsPreparing
    {
        get
        {
            return _started && _preparationTask != null && !_preparationTask.IsCompleted;
        }
    }

    public bool IsReady
    {
        get
        {
            return _started && _preparationTask != null &&
                _preparationTask.IsCompletedSuccessfully && !HasFailed && HighlightHeat;
        }
    }

    public string CurrentStage { get; private set; } = "未开始";
    public float Progress01 { get { return _progress; } }
    public MatchHighlightHeatData HighlightHeat { get; private set; }
    private float _progress;

    private void SetProgress(float value)
    {
        _progress = Mathf.Clamp(Mathf.Max(_progress, value), 0f, 1f);
    }

    public void ResetForMatch()
    {
        Release();
    }

    public void Begin(int participantCount)
    {
        BeginInternal(null, null, Mathf.Max(1, participantCount));
    }

    public void Begin(IReadOnlyList<MatchParticipant> participants)
    {
        BeginInternal(participants, null,
            Mathf.Max(1, participants != null ? participants.Count : 1));
    }

    public void Begin(IReadOnlyList<MatchParticipant> participants, MatchConfig config)
    {
        BeginInternal(participants, config,
            Mathf.Max(1, participants != null ? participants.Count : 1));
    }

    private void BeginInternal(
        IReadOnlyList<MatchParticipant> participants,
        MatchConfig config,
        int fallbackCount)
    {
        _generation++;
        int generation = _generation;
        _started = true;
        HasFailed = false;
        HighlightHeat = null;
        _progress = 0f;
        _resources?.Dispose();
        _resources = ResourceMgr.instance ? new ResourceScope(ResourceMgr.instance) : null;
        ClearWarmedPools();
        _loadedAssets.Clear();
        _preparedWeaponIds.Clear();
        _preparationTask = _resources != null
            ? PrepareAsync(participants, config, fallbackCount, generation)
            : Task.CompletedTask;
    }

    public void Release()
    {
        _generation++;
        _started = false;
        HasFailed = false;
        _preparationTask = Task.CompletedTask;
        ClearWarmedPools();
        _loadedAssets.Clear();
        _preparedWeaponIds.Clear();
        _resources?.Dispose();
        _resources = null;
        CurrentStage = "未开始";
        HighlightHeat = null;
        _progress = 0f;
    }

    private async Task PrepareAsync(
        IReadOnlyList<MatchParticipant> participants,
        MatchConfig config,
        int fallbackCount,
        int generation)
    {
        if (_resources == null)
        {
            return;
        }

        try
        {
            int participantCount = Mathf.Max(1,
                participants != null && participants.Count > 0
                    ? participants.Count : fallbackCount);

            CurrentStage = "全场最佳热度数据";
            SetProgress(0.02f);
            MatchHighlightHeatData heat = await LoadAssetAsync<MatchHighlightHeatData>(
                MatchHighlightHeatData.ResourceId);
            if (!IsCurrent(generation)) return;
            HighlightHeat = heat;
            if (!HighlightHeat)
            {
                throw new InvalidOperationException("未加载到正式的全场最佳热度数据盒。");
            }
            SetProgress(0.08f);

            CurrentStage = "公共资源";
            await PrepareCommonAssetsAsync(participants, config, participantCount, generation);
            if (!IsCurrent(generation)) return;
            SetProgress(0.25f);

            CurrentStage = "投掷物资源";
            await PrepareThrowableAssetsAsync(participants, participantCount, fallbackCount,
                config != null && config.Mode ? config.Mode.Kind : ModeKind.Solo, generation);
            if (!IsCurrent(generation)) return;
            SetProgress(0.40f);

            CurrentStage = "武器资源";
            await PrepareWeaponAssetsAsync(participants, participantCount, generation);
            if (!IsCurrent(generation)) return;
            SetProgress(0.90f);

            CurrentStage = "角色资源";
            await PrepareParticipantAssetsAsync(participants, generation);
            if (IsCurrent(generation))
            {
                CurrentStage = "完成";
                SetProgress(1f);
            }
        }
        catch (Exception exception)
        {
            if (this && IsCurrent(generation))
            {
                HasFailed = true;
                CurrentStage = "预热失败 " + exception.Message;
                Debug.LogWarning($"比赛资源预热失败：{exception.Message}", this);
            }
        }
    }

    private async Task PrepareCommonAssetsAsync(
        IReadOnlyList<MatchParticipant> participants,
        MatchConfig config,
        int participantCount,
        int generation)
    {
        for (int i = 0; i < CommonAssetPrefabResourceIds.Length; i++)
        {
            if (!IsCurrent(generation)) return;
            await LoadAssetAsync<GameObject>(CommonAssetPrefabResourceIds[i]);
            SetProgress(Mathf.Lerp(0.08f, 0.14f,
                (i + 1f) / Mathf.Max(1, CommonAssetPrefabResourceIds.Length)));
        }

        for (int i = 0; i < CommonAssetSpriteResourceIds.Length; i++)
        {
            if (!IsCurrent(generation)) return;
            await LoadAssetAsync<Sprite>(CommonAssetSpriteResourceIds[i]);
            SetProgress(Mathf.Lerp(0.14f, 0.16f,
                (i + 1f) / Mathf.Max(1, CommonAssetSpriteResourceIds.Length)));
        }

        for (int i = 0; i < CommonAudioResourceIds.Length; i++)
        {
            if (!IsCurrent(generation)) return;
            await LoadAssetAsync<AudioClip>(CommonAudioResourceIds[i]);
            SetProgress(Mathf.Lerp(0.16f, 0.20f,
                (i + 1f) / Mathf.Max(1, CommonAudioResourceIds.Length)));
        }

        ThrowableAnimationSO animation = await LoadAssetAsync<ThrowableAnimationSO>(
            "weapon.throwable.animation.data");
        if (animation)
        {
            await LoadAssetAsync<AnimationClip>(animation.FirstPersonClipResourceId);
            await LoadAssetAsync<GameObject>(animation.FirstPersonRigResourceId);
        }
        await LoadAssetAsync<Material>(PlayerThrowableCtrl.TrajectoryMaterialResourceId);

        await LoadAssetAsync<GameObject>("effect.impact.decal");
        await LoadAssetAsync<GameObject>(BloodMistVisual.ResourceId);
        for (int i = 0; i < ImpactTextureResourceIds.Length; i++)
        {
            await LoadAssetAsync<Texture2D>(ImpactTextureResourceIds[i]);
        }

        if (config != null)
        {
            if (config.Mode && !string.IsNullOrWhiteSpace(config.Mode.LogoResourceId))
            {
                await LoadAssetAsync<Texture2D>(config.Mode.LogoResourceId);
            }
            if (config.Map && !string.IsNullOrWhiteSpace(config.Map.PreviewResourceId))
            {
                await LoadAssetAsync<Sprite>(config.Map.PreviewResourceId);
            }
        }

        await PrepareFootstepAssetsAsync();
        await PrepareAvatarAssetsAsync(participants);

        if (config == null || !config.Mode || config.Mode.Kind != ModeKind.Bomb)
        {
            return;
        }

        string bombResourceId = config.Registry.GetString(
            "bomb.resourceId", BombRules.DefaultBombResourceId);
        await WarmPrefabAsync(bombResourceId, 1 + SafetyMargin, generation);

        string shopCatalogResourceId = config.Registry.GetString(
            "economy.shopCatalogResourceId", "economy.bomb.shop_catalog");
        BombShopCatalogSO catalog = await LoadAssetAsync<BombShopCatalogSO>(
            shopCatalogResourceId);
        if (!catalog)
        {
            return;
        }

        await LoadAssetAsync<GameObject>(catalog.ArmorCrateResourceId);
        await LoadAssetAsync<GameObject>(catalog.HelmetCrateResourceId);
        for (int i = 0; i < catalog.Items.Count; i++)
        {
            BombShopItemConfig item = catalog.Items[i];
            if (item == null || string.IsNullOrWhiteSpace(item.ResourceId))
            {
                continue;
            }
            if (item.Kind == BombShopItemKind.Sidearm ||
                item.Kind == BombShopItemKind.Primary)
            {
                await PrepareWeaponDefinitionAsync(item.ResourceId, participantCount,
                    generation, 1);
            }
        }
    }

    private async Task PrepareFootstepAssetsAsync()
    {
        FootstepSoundCatalog catalog = FootstepAudioService.Catalog;
        if (!catalog)
        {
            return;
        }

        for (int soundSetIndex = 0; soundSetIndex < catalog.SoundSetCount; soundSetIndex++)
        {
            for (int running = 0; running < 2; running++)
            {
                string resourceId = catalog.GetResourceId(soundSetIndex, running != 0, false);
                await LoadAssetAsync<AudioClip>(resourceId);
            }
            string crouchResourceId = catalog.GetResourceId(soundSetIndex, false, true);
            await LoadAssetAsync<AudioClip>(crouchResourceId);
        }
    }

    private async Task PrepareAvatarAssetsAsync(IReadOnlyList<MatchParticipant> participants)
    {
        PlayerAvatarCatalogSO catalog = await LoadAssetAsync<PlayerAvatarCatalogSO>(
            PlayerAvatarCatalogSO.ResourceId);
        if (!catalog || participants == null)
        {
            return;
        }

        for (int i = 0; i < participants.Count; i++)
        {
            MatchParticipant participant = participants[i];
            if (participant == null)
            {
                continue;
            }
            string portraitId = catalog.FindResourceId(
                participant.AvatarId, participant.ConfiguredModelId, participant.IsAI);
            await LoadAssetAsync<Sprite>(portraitId);
            SetProgress(Mathf.Lerp(0.90f, 1f,
                (i + 1f) / Mathf.Max(1, participants.Count)));
        }
    }

    private async Task PrepareThrowableAssetsAsync(
        IReadOnlyList<MatchParticipant> participants,
        int participantCount,
        int fallbackCount,
        ModeKind mode,
        int generation)
    {
        for (int i = 0; i < ThrowableDataResourceIds.Length; i++)
        {
            if (!IsCurrent(generation)) return;
            ThrowableWeaponDefinitionSO definition = await LoadAssetAsync<ThrowableWeaponDefinitionSO>(
                ThrowableDataResourceIds[i]);
            if (!definition)
            {
                continue;
            }

            await LoadAssetAsync<Sprite>(definition.Basic.SilhouetteResourceId);
            await LoadAssetAsync<Sprite>(definition.WarningIconResourceId);
            await LoadAssetAsync<GameObject>(definition.ModelResourceId);
            await LoadThrowableAudioAsync(definition);
            SetProgress(Mathf.Lerp(0.25f, 0.40f,
                (i + 1f) / Mathf.Max(1, ThrowableDataResourceIds.Length)));

            int carrierCount = CountCarriers(definition, ThrowableDataResourceIds[i],
                participants, mode);
            int activeThrowableCount = carrierCount > 0
                ? carrierCount * Mathf.Max(1, definition.CarryCount)
                : participants == null
                    ? fallbackCount * Mathf.Max(1, definition.CarryCount)
                    : 0;
            if (activeThrowableCount <= 0)
            {
                continue;
            }

            await WarmPrefabAsync(definition.ProjectilePrefabResourceId,
                activeThrowableCount + SafetyMargin, generation);

            if (definition is IncendiaryBottleDefinitionSO incendiary)
            {
                int flameBudget = Mathf.Min(FlameBudgetPerActiveThrowable,
                    Mathf.Max(1, incendiary.TargetFlameCount));
                await WarmPrefabAsync(incendiary.FlameVisualResourceId,
                    Mathf.Max(SafetyMargin, activeThrowableCount * flameBudget), generation);
            }
            else if (definition is ElectricPulseDefinitionSO electric)
            {
                await WarmPrefabAsync(electric.VisualPrefabResourceId,
                    activeThrowableCount + SafetyMargin, generation);
            }
        }
    }

    private async Task LoadThrowableAudioAsync(ThrowableWeaponDefinitionSO definition)
    {
        if (!definition || definition.Audio == null ||
            definition.Audio.EffectSoundResourceIds == null)
        {
            return;
        }

        IReadOnlyList<string> ids = definition.Audio.EffectSoundResourceIds;
        for (int i = 0; i < ids.Count; i++)
        {
            await LoadAssetAsync<AudioClip>(ids[i]);
        }
    }

    private async Task PrepareWeaponAssetsAsync(
        IReadOnlyList<MatchParticipant> participants,
        int participantCount,
        int generation)
    {
        HashSet<string> weaponIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> carrierCounts =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int aiCount = 0;
        if (participants != null)
        {
            for (int i = 0; i < participants.Count; i++)
            {
                MatchParticipant participant = participants[i];
                if (participant == null)
                {
                    continue;
                }

                if (participant.IsAI) aiCount++;
                HashSet<string> participantWeaponIds =
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (participant.Info)
                {
                    PlayerWeaponInventoryCtrl inventory =
                        participant.Info.GetComponent<PlayerWeaponInventoryCtrl>();
                    if (inventory)
                        AddParticipantWeaponIds(participantWeaponIds,
                            inventory.WeaponResourceIds);
                }

                if (participant.Loadout != null)
                {
                    AddParticipantWeaponId(participantWeaponIds,
                        participant.Loadout.RegularPrimaryResourceId);
                    AddParticipantWeaponId(participantWeaponIds,
                        participant.Loadout.RegularSidearmResourceId);
                }
                AddParticipantWeaponId(participantWeaponIds,
                    participant.SelectedPrimaryWeaponResourceId);

                foreach (string weaponId in participantWeaponIds)
                {
                    weaponIds.Add(weaponId);
                    carrierCounts.TryGetValue(weaponId, out int count);
                    carrierCounts[weaponId] = count + 1;
                }
            }
        }

        AddWeaponId(weaponIds, "weapon.melee-fist.data");
        if (aiCount > 0)
        {
            WeaponCatalogSO catalog = await LoadAssetAsync<WeaponCatalogSO>("weapon.catalog");
            if (catalog)
            {
                for (int i = 0; i < catalog.WeaponResourceIds.Count; i++)
                {
                    string resourceId = catalog.WeaponResourceIds[i];
                    if (!catalog.IsSelectableResourceId(resourceId)) continue;
                    weaponIds.Add(resourceId);
                    carrierCounts.TryGetValue(resourceId, out int current);
                    carrierCounts[resourceId] = Mathf.Max(1,
                        current + Mathf.CeilToInt((float)aiCount /
                            Mathf.Max(1, catalog.WeaponResourceIds.Count)));
                }
            }
        }
        int weaponIndex = 0;
        float weaponTotal = Mathf.Max(1, weaponIds.Count);
        foreach (string weaponId in weaponIds)
        {
            if (!IsCurrent(generation)) return;
            carrierCounts.TryGetValue(weaponId, out int carrierCount);
            await PrepareWeaponDefinitionAsync(weaponId, participantCount, generation,
                Mathf.Max(1, carrierCount));
            weaponIndex++;
            SetProgress(Mathf.Lerp(0.40f, 0.90f, weaponIndex / weaponTotal));
        }
    }

    private async Task PrepareWeaponDefinitionAsync(
        string weaponResourceId,
        int participantCount,
        int generation,
        int carrierCount = 1)
    {
        if (!IsCurrent(generation) || string.IsNullOrWhiteSpace(weaponResourceId) ||
            weaponResourceId == PlayerWeaponInventoryCtrl.BombSlotResourceId ||
            !_preparedWeaponIds.Add(weaponResourceId.Trim()))
        {
            return;
        }

        WeaponDefinitionSO definition = await LoadAssetAsync<WeaponDefinitionSO>(
            weaponResourceId);
        if (!definition)
        {
            return;
        }

        await LoadAssetAsync<Sprite>(definition.Basic.SilhouetteResourceId);
        await LoadAssetAsync<WeaponActionSetSO>(definition.ActionSetResourceId);
        await LoadAssetAsync<GameObject>(definition.Resources.FirstPersonPrefabResourceId);
        await LoadAssetAsync<GameObject>(definition.Resources.WorldModelPrefabResourceId);
        await LoadAssetAsync<RuntimeAnimatorController>(
            definition.Animation.CharacterAnimatorControllerResourceId);
        await LoadAssetAsync<RuntimeAnimatorController>(
            definition.Animation.WeaponAnimatorControllerResourceId);
        await LoadAssetAsync<RuntimeAnimatorController>(
            definition.Animation.ThirdPersonAnimatorControllerResourceId);
        await LoadAssetAsync<RuntimeAnimatorController>(
            definition.Animation.ThirdPersonWeaponAnimatorControllerResourceId);
        await LoadAssetAsync<AnimationClip>(definition.Special.SpecialAnimationResourceId);

        await LoadWeaponAudioAsync(definition);

        int tracerBudget = Mathf.Max(TracerBudgetPerParticipant,
            Mathf.Max(1, definition.Fire.PelletsPerShot) * 8) *
            Mathf.Max(1, carrierCount) + SafetyMargin;
        int effectBudget = Mathf.Max(1, carrierCount) *
            GenericEffectBudgetPerParticipant + SafetyMargin;
        await WarmPrefabAsync(definition.Effects.TracerResourceId, tracerBudget, generation);
        await WarmPrefabAsync(definition.Effects.MuzzleFlashResourceId, effectBudget, generation);
        await WarmPrefabAsync(definition.Effects.MuzzleSmokeResourceId, effectBudget, generation);
        await WarmPrefabAsync(definition.Effects.ShellResourceId, effectBudget, generation);
        await WarmPrefabAsync(definition.Effects.ImpactEffectResourceId, effectBudget, generation);

        if (participantCount > 0)
        {
            await PrepareAccessoryAssetsAsync(definition);
        }
    }

    private async Task LoadWeaponAudioAsync(WeaponDefinitionSO definition)
    {
        await LoadAudioListAsync(definition.Audio.FireSoundResourceIds);
        await LoadAudioListAsync(definition.Audio.WeaponEventSoundResourceIds);
        await LoadAssetAsync<AudioClip>(definition.Audio.DryFireSoundResourceId);
        await LoadAssetAsync<AudioClip>(definition.Audio.EquipSoundResourceId);
        await LoadAssetAsync<AudioClip>(definition.Audio.UnequipSoundResourceId);
        await LoadAudioListAsync(definition.Audio.ReloadSoundResourceIds);
        await LoadAudioListAsync(definition.Audio.MechanicalSoundResourceIds);
    }

    private async Task LoadAudioListAsync(IReadOnlyList<string> ids)
    {
        if (ids == null)
        {
            return;
        }
        for (int i = 0; i < ids.Count; i++)
        {
            await LoadAssetAsync<AudioClip>(ids[i]);
        }
    }

    private async Task PrepareAccessoryAssetsAsync(WeaponDefinitionSO definition)
    {
        if (!definition)
        {
            return;
        }

        PlayerInfo[] players = FindObjectsByType<PlayerInfo>(FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            PlayerInfo player = players[i];
            if (!player || !player.TryGetComponent(out WeaponAccessoryCtrl accessories))
            {
                continue;
            }

            AccountAccessoryData data = accessories.CaptureEquipment();
            List<AccessoryEquipmentData> bindings =
                data.GetEffectiveBindings(definition.Basic.WeaponId);
            for (int bindingIndex = 0; bindingIndex < bindings.Count; bindingIndex++)
            {
                await PrepareAccessoryDefinitionAsync(bindings[bindingIndex].DefinitionResourceId);
            }
        }
    }

    private async Task PrepareAccessoryDefinitionAsync(string resourceId)
    {
        AccessoryDefinitionSO definition = await LoadAssetAsync<AccessoryDefinitionSO>(resourceId);
        if (!definition)
        {
            return;
        }

        await LoadAssetAsync<GameObject>(definition.PrefabResourceId);
        await LoadAssetAsync<GameObject>(definition.SocketPrefabResourceId);
        await LoadAssetAsync<Material>(definition.CordMaterialResourceId);
        await LoadAssetAsync<Sprite>(definition.SilhouetteResourceId);
    }

    private async Task PrepareParticipantAssetsAsync(
        IReadOnlyList<MatchParticipant> participants,
        int generation)
    {
        if (participants == null)
        {
            return;
        }

        for (int i = 0; i < participants.Count; i++)
        {
            if (!IsCurrent(generation)) return;
            MatchParticipant participant = participants[i];
            if (participant == null || !participant.Info)
            {
                continue;
            }

            PlayerInfo info = participant.Info;
            PlayerCharacterModelCtrl models = info.GetComponent<PlayerCharacterModelCtrl>();
            if (models)
            {
                await LoadAssetAsync<GameObject>(models.GetCurrentBodyResourceId());
                await LoadAssetAsync<GameObject>(models.GetCurrentArmsResourceId());
            }

            CombatVoiceCtrl voice = info.GetComponent<CombatVoiceCtrl>();
            if (voice)
            {
                await PrepareVoiceAssetsAsync(voice.VoiceResourceId);
            }

            PlayerGloveSkinCtrl gloves = info.GetComponent<PlayerGloveSkinCtrl>();
            if (gloves)
            {
                await PrepareGloveAssetsAsync(gloves.SkinResourceId);
            }
        }
    }

    private async Task PrepareVoiceAssetsAsync(string resourceId)
    {
        CombatVoiceSO profile = await LoadAssetAsync<CombatVoiceSO>(resourceId);
        if (!profile || profile.Groups == null)
        {
            return;
        }

        IReadOnlyList<CombatVoiceGroup> groups = profile.Groups;
        for (int groupIndex = 0; groupIndex < groups.Count; groupIndex++)
        {
            CombatVoiceGroup group = groups[groupIndex];
            if (group == null || group.Lines == null)
            {
                continue;
            }
            CombatVoiceLine[] lines = group.Lines;
            for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
            {
                CombatVoiceLine line = lines[lineIndex];
                if (line != null)
                {
                    await LoadAssetAsync<AudioClip>(line.AudioResourceId);
                }
            }
        }
    }
    private async Task PrepareGloveAssetsAsync(string resourceId)
    {
        string normalized = GloveSkinDefinitionSO.NormalizeResourceId(resourceId);
        if (string.Equals(normalized, GloveSkinDefinitionSO.DefaultResourceId,
            StringComparison.Ordinal))
        {
            return;
        }

        GloveSkinDefinitionSO definition = await LoadAssetAsync<GloveSkinDefinitionSO>(
            normalized);
        if (definition)
        {
            await LoadAssetAsync<Material>(definition.MaterialResourceId);
        }
    }

    private static void AddWeaponId(HashSet<string> ids, string resourceId)
    {
        if (!string.IsNullOrWhiteSpace(resourceId) &&
            !string.Equals(resourceId, PlayerWeaponInventoryCtrl.BombSlotResourceId,
                StringComparison.Ordinal))
        {
            ids.Add(resourceId.Trim());
        }
    }

    private static void AddParticipantWeaponIds(HashSet<string> ids,
        IReadOnlyList<string> resourceIds)
    {
        if (resourceIds == null) return;
        for (int i = 0; i < resourceIds.Count; i++)
            AddParticipantWeaponId(ids, resourceIds[i]);
    }

    private static void AddParticipantWeaponId(HashSet<string> ids, string resourceId)
    {
        if (!string.IsNullOrWhiteSpace(resourceId) &&
            resourceId != PlayerWeaponInventoryCtrl.BombSlotResourceId)
        {
            ids.Add(resourceId.Trim());
        }
    }

    private static int CountCarriers(
        ThrowableWeaponDefinitionSO definition,
        string resourceId,
        IReadOnlyList<MatchParticipant> participants,
        ModeKind mode)
    {
        if (!definition || participants == null)
        {
            return 0;
        }

        int count = 0;
        int aiCount = 0;
        for (int i = 0; i < participants.Count; i++)
        {
            MatchParticipant participant = participants[i];
            if (participant == null) continue;
            if (participant.IsAI)
            {
                aiCount++;
                continue;
            }
            PlayerThrowableCtrl throwable = participant.Info
                ? participant.Info.GetComponent<PlayerThrowableCtrl>() : null;
            bool carries = throwable && throwable.CarriesDefinition(definition);
            PlayerLoadoutSnapshot loadout = participant.Loadout;
            if (!carries && loadout != null)
            {
                if (mode == ModeKind.Bomb)
                {
                    carries = Contains(loadout.BombTacticalThrowableResourceIds,
                        resourceId) ||
                        Contains(loadout.BombDamageThrowableResourceIds, resourceId);
                }
                else
                {
                    carries = string.Equals(loadout.RegularTacticalThrowableResourceId,
                            resourceId, StringComparison.Ordinal) ||
                        string.Equals(loadout.RegularDamageThrowableResourceId,
                            resourceId, StringComparison.Ordinal);
                }
            }
            if (carries) count++;
        }
        return count + Mathf.CeilToInt(aiCount / 3f);
    }

    private static bool Contains(IReadOnlyList<string> ids, string resourceId)
    {
        if (ids == null || string.IsNullOrWhiteSpace(resourceId)) return false;
        for (int i = 0; i < ids.Count; i++)
            if (string.Equals(ids[i], resourceId, StringComparison.Ordinal)) return true;
        return false;
    }

    private async Task<T> LoadAssetAsync<T>(string resourceId)
        where T : UnityEngine.Object
    {
        if (string.IsNullOrWhiteSpace(resourceId) || _resources == null)
        {
            return null;
        }

        string normalized = resourceId.Trim();
        int generation = _generation;
        ResourceScope resources = _resources;
        string key = typeof(T).FullName + "|" + normalized;
        if (_loadedAssets.TryGetValue(key, out UnityEngine.Object cached))
        {
            return cached as T;
        }

        try
        {
            T asset = await resources.LoadAsync<T>(normalized);
            if (!IsCurrent(generation) || _resources != resources) return null;
            if (asset)
            {
                _loadedAssets[key] = asset;
            }
            return asset;
        }
        catch (Exception exception)
        {
            if (this)
            {
                Debug.LogWarning($"比赛预热资源加载失败 {normalized}：{exception.Message}", this);
            }
            return null;
        }
    }

    private async Task WarmPrefabAsync(string resourceId, int count, int generation)
    {
        if (string.IsNullOrWhiteSpace(resourceId) || _resources == null || count <= 0)
        {
            return;
        }

        GameObject prefab = await LoadAssetAsync<GameObject>(resourceId);
        if (!prefab || !IsCurrent(generation))
        {
            return;
        }

        ObjectPool pool = ObjectPool.instance;
        if (!pool)
        {
            return;
        }

        int remaining = Mathf.Max(0, count - pool.GetIdleCount(prefab));
        if (!_warmedPrefabs.Contains(prefab))
        {
            _warmedPrefabs.Add(prefab);
        }
        CurrentStage = "对象池 " + prefab.name + " " + count;
        while (remaining > 0)
        {
            int batch = Mathf.Min(PoolWarmupBatchSize, remaining);
            using (PoolWarmupMarker.Auto())
            {
                pool.Warmup(prefab, pool.GetIdleCount(prefab) + batch);
            }
            remaining -= batch;
            await Task.Yield();
            if (!IsCurrent(generation)) return;
        }
    }

    private bool IsCurrent(int generation)
    {
        return this && generation == _generation && _resources != null &&
            !_resources.IsDisposed;
    }

    private void ClearWarmedPools()
    {
        ObjectPool pool = ObjectPool.instance;
        if (pool)
        {
            for (int i = 0; i < _warmedPrefabs.Count; i++)
            {
                if (_warmedPrefabs[i])
                {
                    pool.ClearPool(_warmedPrefabs[i]);
                }
            }
        }
        _warmedPrefabs.Clear();
    }

    private void OnDestroy()
    {
        Release();
    }
}






