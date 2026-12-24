using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

public static class GunDemoAddressableConfigurator
{
    private const string LocalCommonGroup = "Local_Common";
    private const string DependenciesGroup = "Local_Dependencies";
    private const string WeaponsGroup = "Weapons";
    private const string WeaponUiGroup = "Weapon_UI";
    private const string WeaponAudioGroup = "Weapon_Audio";
    private const string CharactersGroup = "Characters";
    private const string EffectsGroup = "Effects";
    private const string ThrowableAnimationDataPath =
        "Assets/SO/Weapons/Throwables/CloseAnimation.asset";
    private const string ThrowableAnimationRigPath =
        "Assets/Prefabs/Characters/FirstPerson/ThrowableArms.prefab";
    private const string ThrowableAnimationFirstPersonClipPath =
        "Assets/Resource/Animations/Throwables/CloseFirstPerson.anim";
    private const string ThrowableAnimationThirdPersonClipPath =
        "Assets/Resource/Animations/Throwables/CloseUpperBody.anim";
    private const string ThrowableTrajectoryMaterialPath =
        "Assets/Resource/Effects/Throwables/Materials/M_ThrowableTrajectoryPreview.mat";

    private const string WeaponDataFolder = "Assets/SO/Weapons/Data";
    private const string WeaponPrefabFolder = "Assets/Prefabs/Weapons";
    private const string WeaponSilhouetteFolder = "Assets/Resource/UI/WeaponSilhouettes";
    private const string WeaponResourceFolder = "Assets/Resource/Weapons";
    private const string FirstPersonCharacterFolder =
        "Assets/Resource/Animations/FirstPerson/KINEMATION/Weapons";
    private const string KinemationRecoilFolder =
        "Assets/Resource/Animations/FirstPerson/KINEMATION/Weapons";
    private const string MuzzleFlashPath =
        "Assets/Prefabs/Effects/Weapons/MuzzleFlash.prefab";
    private const string MuzzleFlashAddress = "effect.weapon.muzzle_flash";
    private const string BulletTracerPath =
        "Assets/Prefabs/Effects/Weapons/HovlBulletTracer.prefab";
    private const string BulletTracerAddress = "effect.weapon.bullet_tracer";
    private const string BombShopHostNotePath =
        "Assets/Resource/UI/BombShop/Decor/HostNote.jpg";
    private const string BombShopHostNoteAddress = "ui.bomb_shop.decor.host_note";
    private const string BombPrefabPath = "Assets/Prefabs/Props/Bomb.prefab";
    private const string BombPrefabAddress = "prop.bomb.prefab";
    private const string PostGameStagePath =
        "Assets/Prefabs/Match/PostGame/赛后展示点.prefab";
    private const string PostGameStageAddress = "match.post_game.stage";
    private const string PostGameNameplatePath =
        "Assets/Prefabs/UI/PostGame/MatchPostGameNameplate.prefab";
    private const string PostGameNameplateAddress = "ui.match.post_game.nameplate";
    private const string ReplayPortraitCatalogPath =
        "Assets/SO/PostGame/MatchReplayPortraitCatalog.asset";
    private const string MatchHistorySettingsPath =
        "Assets/SO/Match/MatchHistorySettings.asset";
    private const string LobbyScenePath = "Assets/A_Scenes/Lobby.unity";
    private const string LobbySceneAddress = "scene.lobby";
    private const string BulletImpactPrefabPath =
        "Assets/Prefabs/Effects/BulletImpacts/BulletImpactDecal.prefab";
    private const string BulletImpactTextureFolder =
        "Assets/Resource/Effects/BulletImpacts/Textures";
    private const string BloodMistPrefabPath =
        "Assets/Prefabs/Effects/BulletImpacts/BloodMist.prefab";
    private const string AudioSettingsPath = "Assets/SO/Audio/AudioSettings.asset";
    private const string CombatFeedbackAudioDataPath =
        "Assets/SO/Audio/CombatFeedbackAudio.asset";
    private const string FeedbackHitAudioPath =
        "Assets/Resource/Audio/Feedback/Hit.wav";
    private const string FeedbackKillAudioPath =
        "Assets/Resource/Audio/Feedback/Kill.wav";
    private const string FeedbackHeadshotKillAudioPath =
        "Assets/Resource/Audio/Feedback/HeadshotKill.wav";

    [MenuItem("工具/Gun Demo/资源/配置 Addressables")]
    public static void ConfigureFromMenu()
    {
        GunDemoAddressableConfigureReport report = Configure();
        EditorUtility.DisplayDialog(
            "Addressables 配置完成",
            $"已登记 {report.EntryCount} 个资源，发现 {report.Problems.Count} 个问题。",
            "确定");
    }

    public static GunDemoAddressableConfigureReport Configure()
    {
        WeaponActionConfigureReport actionReport = WeaponActionSetConfigurator.Configure();
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
        Dictionary<string, AddressableAssetGroup> groups = CreateGroups(settings);
        GunDemoAddressableConfigureReport report = new GunDemoAddressableConfigureReport();
        report.MigratedFieldCount += actionReport.MigratedFieldCount;
        report.Problems.AddRange(actionReport.Problems);
        report.Problems.AddRange(BombCarryAnimationConfigurator.Configure());
        Dictionary<string, string> configuredGuids = new Dictionary<string, string>();
        RemoveEntriesByAddressPrefix(settings, "animation.lobby_idle.", null);
        RemoveEntriesByAddressPrefix(settings, "animation.lobby.timeline.", null);
        RemoveEntriesByAddressPrefix(settings, "animation.leisure.", null);
        RemoveEntriesByAddressPrefix(settings, "animation.post_game.", null);
        RemoveEntriesByAddressPrefix(settings, "animation.bomb.carry", null);
        RemoveEntriesByAddressPrefix(settings, "ui.lobby.shortcut.", null);
        RemoveEntriesByAddressPrefix(settings, "ui.player-status.avatar.", null);
        RemoveEntriesByAddressPrefix(settings, "ui.profile.avatar.", null);
        RemoveEntriesByAddressPrefix(settings, "ui.settings.close_icon", null);
        RemoveEntriesByAddressPrefix(settings, "ui.interaction.tablet.civilian", null);
        RemoveEntriesByAddressPrefix(settings, "ui.interaction.key.wide", null);
        RemoveEntriesByAddressPrefix(settings, "ui.combat.c4-carrier", null);
        RemoveEntriesByAddressPrefix(settings, "character.lobby_player.prefab", null);
        RemoveEntriesByAddressPrefix(settings, "player.leisure.controller", null);
        RemoveEntriesByAddressPrefix(settings, "player.leisure.movement.data", null);
        RemoveEntriesByAddressPrefix(settings, "mode.", null);
        RemoveEntriesByAddressPrefix(settings, "map.", null);
        RemoveEntriesByAddressPrefix(settings, "ui.loadout.editor.tablet", null);
        RemoveEntriesByAddressPrefix(settings, "ui.match.setup.tablet", null);
        RemoveEntriesByAddressPrefix(settings, "effect.melee.hit-burst", null);
        RemoveEntriesByAddressPrefix(settings, "ui.killfeed.melee-fist.sprite_asset", null);
        RemoveEntriesByAddressPrefix(settings, "ui.brand.game.logo", null);
        RemoveEntriesByAddressPrefix(settings, "ui.character_select.arrow.", null);
        RemoveEntriesByAddressPrefix(settings, "ui.character_select.button.apply", null);
        RemoveEntriesByAddressPrefix(settings, "ui.kill.skull.", null);
        RemoveEntriesByAddressPrefix(settings, "audio.music.", null);
        ConfigureThrowables(settings, groups[WeaponsGroup], configuredGuids, report);
        ConfigureThrowableVisuals(settings, groups[EffectsGroup], configuredGuids, report);
        ConfigureThrowableIcons(settings, groups[WeaponUiGroup], configuredGuids, report);
        ConfigureSharedEffects(settings, groups[EffectsGroup], configuredGuids, report);
        ConfigureSignals(settings, groups[LocalCommonGroup], configuredGuids, report);
        ConfigureAccessories(settings, groups[CharactersGroup], groups[WeaponUiGroup], configuredGuids, report);
        ConfigureGloves(settings, groups[CharactersGroup], configuredGuids, report);
        Register(settings, groups[EffectsGroup],
            "Assets/Resource/Effects/Outlines/DeathKillerOutline.mat",
            DeathKillerOutline.MaterialResourceId,
            new[] { "type.material", "effect.combat" }, configuredGuids, report);
        Register(settings, groups[EffectsGroup],
            ThrowableTrajectoryMaterialPath,
            PlayerThrowableCtrl.TrajectoryMaterialResourceId,
            new[] { "type.material", "effect.throwable" }, configuredGuids, report);
        ConfigureKinemationRecoil(
            settings,
            groups[CharactersGroup],
            configuredGuids,
            report);
        Register(
            settings,
            groups[CharactersGroup],
            "Assets/Prefabs/Characters/Player.prefab",
            "character.player.prefab",
            new[] { "type.prefab", "type.character" },
            configuredGuids,
            report);
        Register(
            settings,
            groups[CharactersGroup],
            "Assets/Prefabs/Characters/IdleAIPlayer.prefab",
            "character.ai_player.prefab",
            new[] { "type.prefab", "type.character" },
            configuredGuids,
            report);
        Register(
            settings,
            groups[CharactersGroup],
            "Assets/Prefabs/Characters/LobbyRemotePlayer.prefab",
            "character.lobby_remote_player",
            new[] { "type.prefab", "type.character" },
            configuredGuids,
            report);
        Register(
            settings,
            groups[LocalCommonGroup],
            PostGameStagePath,
            PostGameStageAddress,
            new[] { "type.prefab", "type.match" },
            configuredGuids,
            report);
        Register(
            settings,
            groups[LocalCommonGroup],
            PostGameNameplatePath,
            PostGameNameplateAddress,
            new[] { "type.prefab", "type.match", "type.ui" },
            configuredGuids,
            report);
        RegisterReplayPortraits(settings, groups[CharactersGroup],
            groups[LocalCommonGroup], configuredGuids, report);
        Register(settings, groups[LocalCommonGroup],
            MatchHistorySettingsPath, MatchHistoryService.SettingsResourceId,
            new[] { "type.data", "type.match" }, configuredGuids, report);
        Register(settings, groups[LocalCommonGroup],
            "Assets/Resource/UI/DeathDamage/BloodDropSpriteAsset.asset",
            "ui.death_damage.blood_drop_sprite_asset",
            new[] { "type.ui", "type.match" }, configuredGuids, report);
        Register(
            settings,
            groups[LocalCommonGroup],
            LobbyScenePath,
            LobbySceneAddress,
            new[] { "type.scene", "type.lobby" },
            configuredGuids,
            report);
        for (int mapNumber = 1; mapNumber <= 5; mapNumber++)
        {
            Register(settings, groups[LocalCommonGroup],
                $"Assets/A_Scenes/BattleField{mapNumber}.unity",
                $"scene.battlefield{mapNumber}",
                new[] { "type.scene", "type.match" }, configuredGuids, report);
        }
        Register(settings, groups[LocalCommonGroup],
            "Assets/Prefabs/UI/SceneLoading/SceneTransition.prefab",
            SceneTransitionService.ViewResourceId,
            new[] { "type.prefab", "type.ui" }, configuredGuids, report);
        Register(settings, groups[LocalCommonGroup],
            "Assets/Prefabs/UI/Profile/NameChangeTablet.prefab",
            "ui.name_change.tablet",
            new[] { "type.prefab", "type.ui" }, configuredGuids, report);
        Register(settings, groups[LocalCommonGroup],
            "Assets/Prefabs/UI/Profile/MyProfileMenu.prefab",
            MyProfileMenuUI.ResourceId,
            new[] { "type.prefab", "type.ui" }, configuredGuids, report);
        Register(settings, groups[LocalCommonGroup],
            "Assets/SO/Profile/PlayerAvatarCatalog.asset",
            PlayerAvatarCatalogSO.ResourceId,
            new[] { "type.data", "type.ui" }, configuredGuids, report);
        ConfigureProfileAvatars(
            settings,
            groups[LocalCommonGroup],
            configuredGuids,
            report);
        Register(settings, groups[LocalCommonGroup],
            "Assets/Prefabs/UI/Accessories/WeaponCharmTablet.prefab",
            WeaponCharmTabletUI.ResourceId,
            new[] { "type.prefab", "type.ui" }, configuredGuids, report);
        Register(settings, groups[LocalCommonGroup],
            "Assets/Resource/UI/LobbyButtons/Lobby_Charm.png",
            "ui.lobby.shortcut.charm",
            new[] { "type.sprite", "type.ui" }, configuredGuids, report);
        Register(settings, groups[LocalCommonGroup],
            "Assets/Resource/UI/LobbyButtons/Lobby_ReturnWorld.png",
            "ui.lobby.shortcut.world",
            new[] { "type.sprite", "type.ui" }, configuredGuids, report);
        Register(settings, groups[LocalCommonGroup],
            "Assets/Prefabs/UI/Network/WorldEntryTablet.prefab",
            WorldModeSelectPanel.ResourceId,
            new[] { "type.prefab", "type.ui" }, configuredGuids, report);
        Register(settings, groups[LocalCommonGroup],
            "Assets/Prefabs/UI/Settings/PauseSettingsMenu.prefab",
            "ui.settings.pause_menu",
            new[] { "type.prefab", "type.ui" }, configuredGuids, report);
        Register(
            settings,
            groups[LocalCommonGroup],
            BombPrefabPath,
            BombPrefabAddress,
            new[] { "type.prefab", "type.match" },
            configuredGuids,
            report);
        RegisterBombShopResources(
            settings,
            groups,
            configuredGuids,
            report);
        RegisterMatchLogo(
            settings, groups[LocalCommonGroup], configuredGuids, report,
            "Assets/Resource/UI/Match/Mode_Solo.png", "ui.match.mode.solo.logo");
        RegisterMatchLogo(
            settings, groups[LocalCommonGroup], configuredGuids, report,
            "Assets/Resource/UI/Match/Mode_Tdm.png", "ui.match.mode.tdm.logo");
        RegisterMatchLogo(
            settings, groups[LocalCommonGroup], configuredGuids, report,
            "Assets/Resource/UI/Match/Mode_Bomb.png", "ui.match.mode.bomb.logo");
        string[] mapPreviewFiles =
        {
            "Town.png", "Desert.png", "Office.png", "Garage.png", "TrainStation.png"
        };
        for (int i = 0; i < mapPreviewFiles.Length; i++)
        {
            Register(
                settings,
                groups[LocalCommonGroup],
                "Assets/Resource/UI/Match/Maps/" + mapPreviewFiles[i],
                $"ui.match.map.battlefield{i + 1}.preview",
                new[] { "type.ui", "type.map" },
                configuredGuids,
                report);
        }
        RegisterInteractionUi(
            settings,
            groups[LocalCommonGroup],
            configuredGuids,
            report);
        ConfigureSharedAudio(
            settings,
            groups[LocalCommonGroup],
            configuredGuids,
            report);
        RegisterLobbyPresentationResources(
            settings,
            groups[CharactersGroup],
            groups[LocalCommonGroup],
            configuredGuids,
            report);
        Register(
            settings,
            groups[CharactersGroup],
            "Assets/SO/Player/Voice/AnbiCombatVoice.asset",
            "character.anbi.voice",
            new[] { "type.character", "type.voice" },
            configuredGuids,
            report);
        string[] voiceCharacters = { "Ellen", "ZhuYuan", "Belle" };
        string[] voiceIds = { "ellen", "zhuyuan", "belle" };
        for (int i = 0; i < voiceCharacters.Length; i++)
        {
            Register(
                settings,
                groups[CharactersGroup],
                "Assets/Prefabs/Characters/Models/" + voiceCharacters[i] + ".prefab",
                "character." + voiceIds[i] + ".prefab",
                new[] { "type.prefab", "type.character" },
                configuredGuids,
                report);
            Register(
                settings,
                groups[CharactersGroup],
                "Assets/Prefabs/Characters/Arms/" + voiceCharacters[i] + ".prefab",
                "character." + voiceIds[i] + ".arms",
                new[] { "type.prefab", "type.character" },
                configuredGuids,
                report);
            Register(
                settings,
                groups[CharactersGroup],
                "Assets/SO/Player/Voice/" + voiceCharacters[i] + "CombatVoice.asset",
                "character." + voiceIds[i] + ".voice",
                new[] { "type.character", "type.voice" },
                configuredGuids,
                report);
        }

        string[] weaponGuids = AssetDatabase.FindAssets(
            "t:WeaponDefinitionSO",
            new[] { WeaponDataFolder });
        Array.Sort(weaponGuids, CompareAssetGuidsByPath);

        for (int i = 0; i < weaponGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(weaponGuids[i]);
            WeaponDefinitionSO weapon = AssetDatabase.LoadAssetAtPath<WeaponDefinitionSO>(path);
            if (!weapon || weapon.Basic == null || string.IsNullOrWhiteSpace(weapon.Basic.WeaponId))
            {
                report.Problems.Add(path + " 缺少枪械 ID");
                continue;
            }

            MigrateSharedTracerId(weapon, report);
            ConfigureWeapon(settings, groups, weapon, configuredGuids, report);
        }

        ConfigureCatalog(settings, groups[LocalCommonGroup], configuredGuids, report);
        ConfigureKillIcons(settings, groups[WeaponUiGroup], configuredGuids, report);
        RegisterProjectAssets(settings, groups, configuredGuids, report);
        ReserializeWeaponData();

        settings.SetDirty(
            AddressableAssetSettings.ModificationEvent.BatchModification,
            null,
            true,
            true);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        report.EntryCount = configuredGuids.Count;
        report.WeaponCount = weaponGuids.Length;
        report.Passed = report.Problems.Count == 0;
        return report;
    }

    private static void ConfigureThrowables(AddressableAssetSettings settings, AddressableAssetGroup group,
        Dictionary<string, string> configuredGuids, GunDemoAddressableConfigureReport report)
    {
        string[] names = { "FragmentationGrenade", "IncendiaryBottle", "FlashDevice", "StunDevice", "ImpactGrenade", "ElectricPulse" };
        string[] ids = { "fragmentation", "incendiary", "flash", "stun", "impact", "electric_pulse" };
        for (int index = 0; index < names.Length; index++)
        {
            string prefix = "weapon.throwable." + ids[index];
            Register(settings, group, "Assets/SO/Weapons/Throwables/" + names[index] + ".asset",
                prefix + ".data", new[] { "type.data", "weapon.throwable" }, configuredGuids, report);
            Register(settings, group, "Assets/Prefabs/Gameplay/Throwables/" + names[index] + ".prefab",
                prefix + ".prefab", new[] { "type.prefab", "weapon.throwable" }, configuredGuids, report);
            Register(settings, group, "Assets/Resource/Weapons/Throwables/Models/" + names[index] + ".fbx",
                prefix + ".model", new[] { "type.model", "weapon.throwable" }, configuredGuids, report);
        }
        Register(settings, group, ThrowableAnimationDataPath,
            "weapon.throwable.animation.data", new[] { "type.data", "weapon.throwable" }, configuredGuids, report);
        Register(settings, group, ThrowableAnimationRigPath,
            "weapon.throwable.animation.arms", new[] { "type.prefab", "weapon.throwable" }, configuredGuids, report);
        Register(settings, group, ThrowableAnimationFirstPersonClipPath,
            "weapon.throwable.animation.first_person", new[] { "type.animation", "weapon.throwable" }, configuredGuids, report);
        Register(settings, group, ThrowableAnimationThirdPersonClipPath,
            "weapon.throwable.animation.third_person", new[] { "type.animation", "weapon.throwable" }, configuredGuids, report);
    }
    private static void ConfigureThrowableVisuals(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        const string root = "Assets/Prefabs/Effects/Throwables/";
        Register(
            settings,
            group,
            root + "低多边形火焰_循环.prefab",
            "effect.throwable.incendiary.flame",
            new[] { "type.prefab", "type.effect", "effect.throwable" },
            configuredGuids,
            report);
        Register(
            settings,
            group,
            root + "脉冲电流球_单次.prefab",
            "effect.throwable.electric_pulse.visual",
            new[] { "type.prefab", "type.effect", "effect.throwable" },
            configuredGuids,
            report);
    }
    private static void ConfigureThrowableIcons(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        string[] names =
        {
            "ElectricPulse", "FlashDevice", "FragmentationGrenade", "ImpactGrenade",
            "IncendiaryBottle", "StunDevice"
        };
        string[] ids = { "electric_pulse", "flash", "fragmentation", "impact", "incendiary", "stun" };
        for (int index = 0; index < names.Length; index++)
        {
            string silhouettePath = "Assets/Resource/UI/ThrowableIcons/Silhouettes/" +
                names[index] + "_Silhouette.png";
            string warningPath = "Assets/Resource/UI/ThrowableIcons/Warnings/" +
                names[index] + "_Warning.png";
            ConfigureThrowableIconImporter(silhouettePath, report);
            ConfigureThrowableIconImporter(warningPath, report);
            Register(settings, group, silhouettePath,
                "ui.throwable." + ids[index] + ".silhouette",
                new[] { "type.sprite", "type.ui", "weapon.throwable" },
                configuredGuids, report);
            Register(settings, group, warningPath,
                "ui.throwable." + ids[index] + ".warning",
                new[] { "type.sprite", "type.ui", "weapon.throwable" },
                configuredGuids, report);
        }
    }

    private static void ConfigureThrowableIconImporter(
        string assetPath,
        GunDemoAddressableConfigureReport report)
    {
        AssetImporter importer = AssetImporter.GetAtPath(assetPath);
        if (!(importer is TextureImporter textureImporter))
        {
            report.Problems.Add(assetPath + " 缺少可导入的纹理资源");
            return;
        }

        bool changed = textureImporter.textureType != TextureImporterType.Sprite ||
            textureImporter.spriteImportMode != SpriteImportMode.Single ||
            !textureImporter.alphaIsTransparency;
        if (!changed)
        {
            return;
        }

        textureImporter.textureType = TextureImporterType.Sprite;
        textureImporter.spriteImportMode = SpriteImportMode.Single;
        textureImporter.alphaIsTransparency = true;
        textureImporter.SaveAndReimport();
    }
    private static void ConfigureGloves(AddressableAssetSettings settings, AddressableAssetGroup group,
        Dictionary<string, string> configuredGuids, GunDemoAddressableConfigureReport report)
    {
        foreach (string guid in AssetDatabase.FindAssets("t:GloveSkinDefinitionSO", new[] { "Assets/SO/Gloves" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string name = Path.GetFileNameWithoutExtension(path);
            string prefix = "character.glove." + name.ToLowerInvariant();
            GloveSkinDefinitionSO definition = AssetDatabase.LoadAssetAtPath<GloveSkinDefinitionSO>(path);
            Register(settings, group, path, prefix + ".data",
                new[] { "type.data", "type.glove" }, configuredGuids, report);
            string materialPath = name == "Default"
                ? "Assets/Resource/Animations/FirstPerson/Arms/Materials/M_Glove_Anime.mat"
                : "Assets/Resource/Characters/Gloves/Materials/" + name + ".mat";
            if (definition.MaterialResourceId != prefix + ".material")
            {
                report.Problems.Add("手套材质 ID 与数据盒不一致：" + path);
            }
            Register(settings, group, materialPath, prefix + ".material",
                new[] { "type.material", "type.glove" }, configuredGuids, report);
            if (definition.ThumbnailResourceId != prefix + ".thumbnail")
            {
                report.Problems.Add("手套配色缩略图 ID 与数据盒不一致：" + path);
            }
            Register(settings, group, "Assets/Resource/UI/Gloves/Palettes/" + name + ".png",
                prefix + ".thumbnail", new[] { "type.sprite", "type.glove", "type.ui" },
                configuredGuids, report);
        }
    }

    private static void ConfigureAccessories(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        AddressableAssetGroup uiGroup,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        string[] names = { "C4_Pocket", "Guitar", "Headphone", "Medallion",
            "Heart_Pixel", "Dice", "Cross", "Sigma_Orbs" };
        string[] ids = { "c4_pocket", "guitar", "headphone", "medallion",
            "heart_pixel", "dice", "cross", "sigma_orbs" };
        string[] silhouettes = { "C4Pocket", "Guitar", "Headphone", "Medallion",
            "HeartPixel", "Dice", "Cross", "SigmaOrbs" };
        for (int i = 0; i < names.Length; i++)
        {
            Register(settings, group,
                "Assets/Prefabs/Characters/Accessories/" + names[i] + "_Charm.prefab",
                "character.accessory." + ids[i] + ".prefab",
                new[] { "type.prefab", "type.accessory" }, configuredGuids, report);
            Register(settings, group,
                "Assets/SO/Accessories/" + names[i] + "_Charm.asset",
                "character.accessory." + ids[i] + ".data",
                new[] { "type.data", "type.accessory" }, configuredGuids, report);
            Register(settings, uiGroup,
                "Assets/Resource/UI/Accessories/Silhouettes/LobbyCharm_" + silhouettes[i] + ".png",
                "character.accessory." + ids[i] + ".silhouette",
                new[] { "type.sprite", "type.accessory" }, configuredGuids, report);
        }

        Register(settings, group,
            "Assets/SO/Accessories/SharedMountSettings.asset",
            AccessoryMountSettingsSO.DefaultResourceId,
            new[] { "type.data", "type.accessory" }, configuredGuids, report);
        Register(settings, group,
            "Assets/Resource/Characters/Accessories/Materials/AccessoryCord.mat",
            "character.accessory.cord.material",
            new[] { "type.material", "type.accessory" }, configuredGuids, report);
        Register(settings, group,
            "Assets/Prefabs/Characters/Accessories/AccessoryCordSocket.prefab",
            "character.accessory.socket.prefab",
            new[] { "type.prefab", "type.accessory" }, configuredGuids, report);
    }

    private static void RegisterInteractionUi(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        Register(
            settings,
            group,
            "Assets/Resource/UI/Interaction/Key_Square.png",
            "ui.interaction.key.square",
            new[] { "type.ui", "type.interaction" },
            configuredGuids,
            report);
        Register(
            settings,
            group,
            "Assets/Prefabs/UI/BombShop/BombShopTablet.prefab",
            "ui.bomb_shop.tablet",
            new[] { "type.ui", "type.prefab", "mode.bomb" },
            configuredGuids,
            report);
        Register(
            settings,
            group,
            "Assets/Prefabs/Gameplay/BombShop/BombShopWorldStage.prefab",
            "gameplay.bomb_shop.stage",
            new[] { "type.prefab", "mode.bomb" },
            configuredGuids,
            report);
    }

    public static void ConfigureFromBatchMode()
    {
        GunDemoAddressableConfigureReport report = Configure();
        if (!report.Passed)
        {
            throw new InvalidOperationException(
                "Addressables 配置失败：" + string.Join("；", report.Problems));
        }

        Debug.Log(
            $"Addressables 配置完成：{report.WeaponCount} 把枪，登记 {report.EntryCount} 个资源。");
    }

    private static void RegisterReplayPortraits(
        AddressableAssetSettings settings,
        AddressableAssetGroup characterGroup,
        AddressableAssetGroup commonGroup,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        Register(settings, commonGroup,
            ReplayPortraitCatalogPath,
            "ui.match.replay.portrait_catalog",
            new[] { "type.data", "type.ui", "type.post_game" },
            configuredGuids, report);
        string[] models = { "anbi", "ellen", "zhuyuan", "belle" };
        string[] files = { "Anbi", "Ellen", "ZhuYuan", "Belle" };
        for (int i = 0; i < models.Length; i++)
        {
            Register(settings, characterGroup,
                "Assets/Resource/UI/PostGame/Portraits/" + files[i] + ".png",
                "ui.match.replay.portrait." + models[i],
                new[] { "type.ui", "type.character", "type.post_game" },
                configuredGuids, report);
        }
    }

    private static void ReserializeWeaponData()
    {
        List<string> paths = new List<string>();
        string[] weaponGuids = AssetDatabase.FindAssets("t:WeaponDefinitionSO", new[] { WeaponDataFolder });
        for (int i = 0; i < weaponGuids.Length; i++)
        {
            paths.Add(AssetDatabase.GUIDToAssetPath(weaponGuids[i]));
        }

        string[] catalogGuids = AssetDatabase.FindAssets("t:WeaponCatalogSO", new[] { "Assets/SO/Weapons/Catalog" });
        for (int i = 0; i < catalogGuids.Length; i++)
        {
            paths.Add(AssetDatabase.GUIDToAssetPath(catalogGuids[i]));
        }

        string[] actionGuids = AssetDatabase.FindAssets(
            "t:WeaponActionSetSO",
            new[] { WeaponActionSetConfigurator.WeaponActionFolder });
        for (int i = 0; i < actionGuids.Length; i++)
        {
            paths.Add(AssetDatabase.GUIDToAssetPath(actionGuids[i]));
        }

        AssetDatabase.ForceReserializeAssets(paths, ForceReserializeAssetsOptions.ReserializeAssets);
    }

    private static Dictionary<string, AddressableAssetGroup> CreateGroups(AddressableAssetSettings settings)
    {
        Dictionary<string, AddressableAssetGroup> groups = new Dictionary<string, AddressableAssetGroup>();
        string[] names =
        {
            LocalCommonGroup,
            DependenciesGroup,
            WeaponsGroup,
            WeaponUiGroup,
            WeaponAudioGroup,
            CharactersGroup,
            EffectsGroup
        };

        for (int i = 0; i < names.Length; i++)
        {
            string name = names[i];
            AddressableAssetGroup group = settings.FindGroup(name);
            if (!group)
            {
                group = settings.CreateGroup(
                    name,
                    false,
                    false,
                    false,
                    null,
                    typeof(ContentUpdateGroupSchema),
                    typeof(BundledAssetGroupSchema));
            }

            BundledAssetGroupSchema schema = group.GetSchema<BundledAssetGroupSchema>();
            if (schema != null)
            {
                schema.BuildPath.SetVariableByName(settings, AddressableAssetSettings.kLocalBuildPath);
                schema.LoadPath.SetVariableByName(settings, AddressableAssetSettings.kLocalLoadPath);
            }

            groups.Add(name, group);
        }

        return groups;
    }

    private static void ConfigureWeapon(
        AddressableAssetSettings settings,
        Dictionary<string, AddressableAssetGroup> groups,
        WeaponDefinitionSO weapon,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        string weaponId = weapon.Basic.WeaponId.Trim().ToLowerInvariant();
        string weaponLabel = "weapon." + weaponId;
        string dataPath = AssetDatabase.GetAssetPath(weapon);
        string fileName = Path.GetFileNameWithoutExtension(dataPath);

        Register(settings, groups[WeaponsGroup], dataPath, "weapon." + weaponId + ".data", new[] { weaponLabel, "type.data" }, configuredGuids, report);
        RegisterResourceId(
            settings,
            groups[WeaponsGroup],
            WeaponActionSetConfigurator.GetActionSetPath(weapon),
            weapon.ActionSetResourceId,
            new[] { weaponLabel, "type.data", "type.weapon_action" },
            configuredGuids,
            report);
        ConfigureUi(settings, groups[WeaponUiGroup], weapon, fileName, weaponLabel, configuredGuids, report);
        ConfigurePrefabs(settings, groups[WeaponsGroup], weapon, fileName, weaponLabel, configuredGuids, report);
        ConfigureControllers(settings, groups, weapon, fileName, weaponLabel, configuredGuids, report);
        ConfigureAudio(settings, groups[WeaponAudioGroup], weapon, weaponLabel, configuredGuids, report);
        ConfigureOptionalResources(settings, groups, weapon, weaponLabel, configuredGuids, report);
    }

    private static void ConfigureUi(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        WeaponDefinitionSO weapon,
        string fileName,
        string weaponLabel,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        string silhouettePath = WeaponSilhouetteFolder + "/" + fileName + ".png";
        RegisterResourceId(settings, group, silhouettePath, weapon.Basic.SilhouetteResourceId, new[] { weaponLabel, "type.ui" }, configuredGuids, report);

        if (string.Equals(weapon.Basic.IconResourceId, weapon.Basic.SilhouetteResourceId, StringComparison.Ordinal))
        {
            return;
        }

        string iconPath = "Assets/Resource/UI/WeaponIcons/" + fileName + ".png";
        RegisterResourceId(settings, group, iconPath, weapon.Basic.IconResourceId, new[] { weaponLabel, "type.ui" }, configuredGuids, report);
    }

    private static void ConfigurePrefabs(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        WeaponDefinitionSO weapon,
        string fileName,
        string weaponLabel,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        string firstPersonPath = WeaponPrefabFolder + "/" + fileName + ".prefab";
        RegisterResourceId(settings, group, firstPersonPath, weapon.Resources.FirstPersonPrefabResourceId, new[] { weaponLabel, "type.prefab" }, configuredGuids, report);

        if (string.Equals(weapon.Resources.WorldModelPrefabResourceId, weapon.Resources.FirstPersonPrefabResourceId, StringComparison.Ordinal))
        {
            return;
        }

        string worldPath = WeaponPrefabFolder + "/World/" + fileName + ".prefab";
        RegisterResourceId(settings, group, worldPath, weapon.Resources.WorldModelPrefabResourceId, new[] { weaponLabel, "type.prefab" }, configuredGuids, report);
    }

    private static void ConfigureControllers(
        AddressableAssetSettings settings,
        Dictionary<string, AddressableAssetGroup> groups,
        WeaponDefinitionSO weapon,
        string fileName,
        string weaponLabel,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        string weaponFolder = WeaponResourceFolder + "/" + fileName + "/Weapon";
        string weaponControllerPath = FindFirstAssetWithExtension(weaponFolder, ".overrideController");
        RegisterResourceId(settings, groups[WeaponsGroup], weaponControllerPath, weapon.Animation.WeaponAnimatorControllerResourceId, new[] { weaponLabel, "type.animator" }, configuredGuids, report);

        string characterFolder = FirstPersonCharacterFolder + "/" + fileName + "/Character";
        string characterControllerPath = FindFirstAssetWithExtension(
            characterFolder,
            ".overrideController");
        RegisterResourceId(settings, groups[CharactersGroup], characterControllerPath, weapon.Animation.CharacterAnimatorControllerResourceId, new[] { weaponLabel, "type.animator" }, configuredGuids, report);
        RegisterExistingResourceId(settings, groups[CharactersGroup], weapon.Animation.ThirdPersonAnimatorControllerResourceId, new[] { weaponLabel, "type.animator" }, configuredGuids, report);
        RegisterExistingResourceId(settings, groups[WeaponsGroup], weapon.Animation.ThirdPersonWeaponAnimatorControllerResourceId, new[] { weaponLabel, "type.animator" }, configuredGuids, report);
    }

    private static void ConfigureKinemationRecoil(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        string[] recoilGuids = AssetDatabase.FindAssets(
            "t:RecoilAnimData",
            new[] { KinemationRecoilFolder });
        for (int i = 0; i < recoilGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(recoilGuids[i]);
            string address = "weapon.kinemation.recoil." +
                Normalize(Path.GetFileNameWithoutExtension(path));
            Register(
                settings,
                group,
                path,
                address,
                new[] { "type.animation", "type.recoil" },
                configuredGuids,
                report);
        }
    }

    private static void ConfigureAudio(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        WeaponDefinitionSO weapon,
        string weaponLabel,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        HashSet<string> requestedIds = new HashSet<string>(StringComparer.Ordinal);
        AddResourceIds(requestedIds, weapon.Audio.FireSoundResourceIds);
        AddResourceIds(requestedIds, weapon.Audio.WeaponEventSoundResourceIds);
        AddResourceId(requestedIds, weapon.Audio.DryFireSoundResourceId);
        AddResourceId(requestedIds, weapon.Audio.EquipSoundResourceId);
        AddResourceId(requestedIds, weapon.Audio.UnequipSoundResourceId);
        AddResourceIds(requestedIds, weapon.Audio.ReloadSoundResourceIds);
        AddResourceIds(requestedIds, weapon.Audio.MechanicalSoundResourceIds);

        if (requestedIds.Count == 0)
        {
            return;
        }

        HashSet<string> foundIds = new HashSet<string>(StringComparer.Ordinal);
        string[] audioGuids = AssetDatabase.FindAssets("t:AudioClip", new[] { WeaponResourceFolder });
        for (int i = 0; i < audioGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(audioGuids[i]);
            string address = GetAudioAddress(path);
            if (!requestedIds.Contains(address))
            {
                continue;
            }

            string label = address.StartsWith("weapon.common.", StringComparison.Ordinal) ? "weapon.common" : weaponLabel;
            Register(settings, group, path, address, new[] { label, "type.audio" }, configuredGuids, report);
            foundIds.Add(address);
        }

        foreach (string requestedId in requestedIds)
        {
            if (!foundIds.Contains(requestedId))
            {
                report.Problems.Add(weapon.name + " 的音频 ID 找不到资源：" + requestedId);
            }
        }
    }

    private static void ConfigureOptionalResources(
        AddressableAssetSettings settings,
        Dictionary<string, AddressableAssetGroup> groups,
        WeaponDefinitionSO weapon,
        string weaponLabel,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        RegisterExistingResourceId(settings, groups[EffectsGroup], weapon.Effects.MuzzleFlashResourceId, new[] { weaponLabel, "type.effect" }, configuredGuids, report);
        RegisterExistingResourceId(settings, groups[EffectsGroup], weapon.Effects.MuzzleSmokeResourceId, new[] { weaponLabel, "type.effect" }, configuredGuids, report);
        RegisterExistingResourceId(settings, groups[EffectsGroup], weapon.Effects.ShellResourceId, new[] { weaponLabel, "type.effect" }, configuredGuids, report);
        RegisterExistingResourceId(settings, groups[EffectsGroup], weapon.Effects.TracerResourceId, new[] { weaponLabel, "type.effect" }, configuredGuids, report);
        RegisterExistingResourceId(settings, groups[EffectsGroup], weapon.Effects.ImpactEffectResourceId, new[] { weaponLabel, "type.effect" }, configuredGuids, report);
        RegisterExistingResourceId(settings, groups[WeaponsGroup], weapon.Special.SpecialAnimationResourceId, new[] { weaponLabel, "type.animation" }, configuredGuids, report);
    }

    private static void ConfigureCatalog(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        string[] guids = AssetDatabase.FindAssets("t:WeaponCatalogSO", new[] { "Assets/SO/Weapons/Catalog" });
        for (int i = 0; i < guids.Length; i++)
        {
            Register(settings, group, AssetDatabase.GUIDToAssetPath(guids[i]), "weapon.catalog", new[] { "type.data" }, configuredGuids, report);
        }
    }

    private static void ConfigureKillIcons(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {        KillFeedSpriteBuildReport spriteBuild = KillFeedSpriteAssetBuilder.Rebuild();
        if (!spriteBuild.Success)
        {
            report.Problems.Add(spriteBuild.Message);
        }

        string spriteAssetPath = "Assets/Resource/UI/KillFeed/KillFeedSpriteAsset.asset";
        if (!string.IsNullOrWhiteSpace(AssetDatabase.AssetPathToGUID(spriteAssetPath)))
        {
            Register(settings, group, spriteAssetPath, "ui.killfeed.sprite_asset", new[] { "type.ui" }, configuredGuids, report);
        }
    }

    private static void ConfigureSharedAudio(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        EnsureAudioDataAssets();
        Register(
            settings,
            group,
            AudioSettingsPath,
            "audio.settings",
            new[] { "type.audio", "type.data" },
            configuredGuids,
            report);
        Register(
            settings,
            group,
            CombatFeedbackAudioDataPath,
            "audio.combat-feedback.data",
            new[] { "type.audio", "type.data", "audio.feedback" },
            configuredGuids,
            report);
        Register(
            settings,
            group,
            FeedbackHitAudioPath,
            "audio.feedback.hit",
            new[] { "type.audio", "audio.feedback" },
            configuredGuids,
            report);
        Register(
            settings,
            group,
            FeedbackKillAudioPath,
            "audio.feedback.kill",
            new[] { "type.audio", "audio.feedback" },
            configuredGuids,
            report);
        Register(
            settings,
            group,
            FeedbackHeadshotKillAudioPath,
            "audio.feedback.headshot-kill",
            new[] { "type.audio", "audio.feedback" },
            configuredGuids,
            report);
        RegisterFootstepAudio(settings, group, configuredGuids, report);
    }

    private static void ConfigureProfileAvatars(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        const string folder = "Assets/Resource/UI/Profile/Avatars";
        const string catalogPath = "Assets/SO/Profile/PlayerAvatarCatalog.asset";
        if (!AssetDatabase.IsValidFolder(folder))
        {
            report.Problems.Add(folder + " 不存在，无法登记头像");
            return;
        }
        PlayerAvatarCatalogSO catalog = AssetDatabase.LoadAssetAtPath<PlayerAvatarCatalogSO>(catalogPath);
        if (!catalog)
        {
            report.Problems.Add(catalogPath + " 不存在，无法读取头像登记清单");
            return;
        }

        HashSet<string> requestedResources = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < catalog.Entries.Count; i++)
        {
            PlayerAvatarEntry entry = catalog.Entries[i];
            if (entry != null && entry.SpriteResourceId.StartsWith(
                "ui.profile.avatar.", StringComparison.Ordinal))
            {
                requestedResources.Add(entry.SpriteResourceId);
            }
        }

        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
        Array.Sort(guids, CompareAssetGuidsByPath);
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            string fileName = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            string address = "ui.profile.avatar." + fileName;
            if (!requestedResources.Remove(address))
            {
                continue;
            }
            Register(
                settings,
                group,
                path,
                address,
                new[] { "type.ui", "type.profile", "profile.avatar" },
                configuredGuids,
                report);
        }
        foreach (string missing in requestedResources)
        {
            report.Problems.Add(missing + " 在头像目录中没有对应资源");
        }
    }

    private static void RegisterFootstepAudio(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        const string folder = "Assets/Resource/Audio/Footsteps";
        string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { folder });
        Array.Sort(guids, CompareAssetGuidsByPath);
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]).Replace('\\', '/');
            string relative = path.Substring((folder + "/").Length);
            string[] parts = relative.Split('/');
            if (parts.Length < 2) continue;
            string surface = Normalize(parts[0]);
            string fileName = Normalize(Path.GetFileNameWithoutExtension(path));
            string gait = "sprint";
            if (fileName.Contains("crouch", StringComparison.Ordinal))
            {
                gait = "crouch";
            }
            else if (fileName.Contains("walking", StringComparison.Ordinal))
            {
                gait = "walk";
            }
            Register(
                settings,
                group,
                path,
                "audio.footstep." + surface + "." + gait + "." + fileName,
                new[] { "type.audio", "audio.footstep" },
                configuredGuids,
                report);
        }
    }

    private static void RegisterLobbyPresentationResources(
        AddressableAssetSettings settings,
        AddressableAssetGroup characterGroup,
        AddressableAssetGroup commonGroup,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        const string animationFolder = "Assets/Resource/Animations/LobbyIdle";
        string[] clips =
        {
            "MCU_am_WallLean_Idle_Loop_01.anim",
            "MCU_am_WallLean_Idle_Loop_02_LookAround.anim",
            "MCU_am_WallLean_Idle_Loop_03_LookLeft.anim",
            "MCU_am_WallLean_Idle_Loop_04_TapLeg.anim",
            "MCU_am_WallLean_Idle_Loop_06_LookDown.anim",
            "MCU_am_WallLean_Trans_Stand.anim"
        };
        for (int i = 0; i < clips.Length; i++)
        {
            string path = animationFolder + "/" + clips[i];
            string slug = Normalize(Path.GetFileNameWithoutExtension(clips[i]));
            Register(settings, characterGroup, path, "animation.lobby_idle." + slug,
                new[] { "type.animation", "type.lobby" }, configuredGuids, report);
        }
        Register(settings, commonGroup,
            "Assets/Timelines/LobbyStart/LobbyStartIdle.playable",
            "animation.lobby.timeline.idle",
            new[] { "type.animation", "type.lobby" }, configuredGuids, report);
        Register(settings, commonGroup,
            "Assets/Timelines/LobbyStart/LobbyStartEnter.playable",
            "animation.lobby.timeline.enter",
            new[] { "type.animation", "type.lobby" }, configuredGuids, report);
    }

    private static void RegisterBombShopResources(
        AddressableAssetSettings settings,
        Dictionary<string, AddressableAssetGroup> groups,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        Register(
            settings,
            groups[LocalCommonGroup],
            BombShopHostNotePath,
            BombShopHostNoteAddress,
            new[] { "type.ui", "type.shop", "mode.bomb" },
            configuredGuids,
            report);
        Register(
            settings,
            groups[LocalCommonGroup],
            BombShopContentConfigurator.CatalogPath,
            "economy.bomb.shop_catalog",
            new[] { "type.data", "type.match", "type.shop" },
            configuredGuids,
            report);
        Register(
            settings,
            groups[LocalCommonGroup],
            BombShopContentConfigurator.ArmorDataPath,
            "equipment.armor.data",
            new[] { "type.data", "type.equipment" },
            configuredGuids,
            report);
        Register(
            settings,
            groups[LocalCommonGroup],
            BombShopContentConfigurator.HelmetDataPath,
            "equipment.helmet.data",
            new[] { "type.data", "type.equipment" },
            configuredGuids,
            report);
        Register(
            settings,
            groups[LocalCommonGroup],
            BombShopContentConfigurator.ArmorCratePrefabPath,
            "prop.equipment.armor_crate",
            new[] { "type.prefab", "type.equipment" },
            configuredGuids,
            report);
        Register(
            settings,
            groups[LocalCommonGroup],
            BombShopContentConfigurator.HelmetCratePrefabPath,
            "prop.equipment.helmet_crate",
            new[] { "type.prefab", "type.equipment" },
            configuredGuids,
            report);
        Register(
            settings,
            groups[WeaponUiGroup],
            BombShopContentConfigurator.ArmorSilhouettePath,
            "ui.equipment.armor.silhouette",
            new[] { "type.ui", "type.equipment" },
            configuredGuids,
            report);
        Register(
            settings,
            groups[WeaponUiGroup],
            BombShopContentConfigurator.HelmetSilhouettePath,
            "ui.equipment.helmet.silhouette",
            new[] { "type.ui", "type.equipment" },
            configuredGuids,
            report);
    }

    private static void EnsureAudioDataAssets()
    {
        const string folder = "Assets/SO/Audio";
        if (!AssetDatabase.IsValidFolder(folder))
        {
            AssetDatabase.CreateFolder("Assets/SO", "Audio");
        }

        if (!AssetDatabase.LoadAssetAtPath<AudioSettingsSO>(AudioSettingsPath))
        {
            AudioSettingsSO settings = ScriptableObject.CreateInstance<AudioSettingsSO>();
            AssetDatabase.CreateAsset(settings, AudioSettingsPath);
        }

        if (!AssetDatabase.LoadAssetAtPath<CombatFeedbackAudioSO>(CombatFeedbackAudioDataPath))
        {
            CombatFeedbackAudioSO feedback =
                ScriptableObject.CreateInstance<CombatFeedbackAudioSO>();
            AssetDatabase.CreateAsset(feedback, CombatFeedbackAudioDataPath);
        }
    }

    private static void ConfigureSignals(AddressableAssetSettings settings, AddressableAssetGroup group,
        Dictionary<string, string> configuredGuids, GunDemoAddressableConfigureReport report)
    {
        Register(settings, group, "Assets/SO/Signals/SignalCatalog.asset", SignalCatalogSO.ResourceId,
            new[] { "type.data", "type.signal" }, configuredGuids, report);
        Register(settings, group, "Assets/Prefabs/UI/Signals/SignalView.prefab", SignalViewUI.ResourceId,
            new[] { "type.prefab", "type.ui", "type.signal" }, configuredGuids, report);
        string[] icons = { "enemy", "location", "attack", "defend", "weapon", "unknown" };
        for (int i = 0; i < icons.Length; i++)
        {
            Register(settings, group, "Assets/Resource/UI/Signals/" + icons[i] + ".png",
                "ui.signal.icon." + icons[i], new[] { "type.ui", "type.signal" }, configuredGuids, report);
        }
        Register(settings, group, "Assets/Resource/UI/Combat/C4_Carrier.png", "ui.signal.icon.bomb",
            new[] { "type.ui", "type.signal" }, configuredGuids, report);
    }

    private static void ConfigureSharedEffects(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        Register(
            settings,
            group,
            MuzzleFlashPath,
            MuzzleFlashAddress,
            new[] { "type.effect", "effect.weapon" },
            configuredGuids,
            report);

        Register(
            settings,
            group,
            BulletTracerPath,
            BulletTracerAddress,
            new[] { "type.effect", "effect.weapon", "effect.projectile" },
            configuredGuids,
            report);

        Register(
            settings,
            group,
            BulletImpactPrefabPath,
            "effect.impact.decal",
            new[] { "type.effect", "effect.impact" },
            configuredGuids,
            report);

        Register(
            settings,
            group,
            BloodMistPrefabPath,
            BloodMistVisual.ResourceId,
            new[] { "type.effect", "effect.impact" },
            configuredGuids,
            report);

        string[] textureFiles =
        {
            "DirtBulletDecal2.png",
            "MetalBulletDecal.png",
            "WoodDecal2.png",
            "DirtBulletDecal3.png",
            "BrickBulletDecal3.png",
            "BrokenGlassDecal.png"
        };
        string[] surfaceNames =
        {
            "concrete", "metal", "wood", "dirt", "brick", "glass"
        };
        for (int i = 0; i < textureFiles.Length; i++)
        {
            Register(
                settings,
                group,
                BulletImpactTextureFolder + "/" + textureFiles[i],
                "effect.impact.texture." + surfaceNames[i],
                new[] { "type.effect", "effect.impact" },
                configuredGuids,
                report);
        }
    }

    private static void MigrateSharedTracerId(
        WeaponDefinitionSO weapon,
        GunDemoAddressableConfigureReport report)
    {
        SerializedObject serializedWeapon = new SerializedObject(weapon);
        SerializedProperty tracerId = serializedWeapon.FindProperty(
            "_effects._tracerResourceId");
        if (tracerId == null || !string.IsNullOrWhiteSpace(tracerId.stringValue))
        {
            return;
        }

        tracerId.stringValue = BulletTracerAddress;
        serializedWeapon.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(weapon);
        report.MigratedFieldCount++;
    }

    private static void RegisterResourceId(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        string expectedPath,
        string address,
        string[] labels,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(expectedPath) && !string.IsNullOrWhiteSpace(AssetDatabase.AssetPathToGUID(expectedPath)))
        {
            Register(settings, group, expectedPath, address, labels, configuredGuids, report);
            return;
        }

        RegisterExistingResourceId(settings, group, address, labels, configuredGuids, report);
    }

    private static void RegisterExistingResourceId(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        string address,
        string[] labels,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return;
        }

        AddressableAssetEntry entry = FindEntryByAddress(settings, address);
        if (entry == null)
        {
            report.Problems.Add("资源 ID 找不到已登记资源：" + address);
            return;
        }

        Register(settings, group, AssetDatabase.GUIDToAssetPath(entry.guid), address, labels, configuredGuids, report);
    }

    private static AddressableAssetEntry FindEntryByAddress(AddressableAssetSettings settings, string address)
    {
        for (int groupIndex = 0; groupIndex < settings.groups.Count; groupIndex++)
        {
            AddressableAssetGroup group = settings.groups[groupIndex];
            if (!group)
            {
                continue;
            }

            foreach (AddressableAssetEntry entry in group.entries)
            {
                if (string.Equals(entry.address, address, StringComparison.Ordinal))
                {
                    return entry;
                }
            }
        }

        return null;
    }

    private static string FindFirstAssetWithExtension(string folder, string extension)
    {
        if (!AssetDatabase.IsValidFolder(folder))
        {
            return string.Empty;
        }

        string[] guids = AssetDatabase.FindAssets(string.Empty, new[] { folder });
        Array.Sort(guids, CompareAssetGuidsByPath);
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }
        }

        return string.Empty;
    }

    private static void AddResourceIds(HashSet<string> result, IReadOnlyList<string> values)
    {
        for (int i = 0; i < values.Count; i++)
        {
            AddResourceId(result, values[i]);
        }
    }

    private static void AddResourceId(HashSet<string> result, string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            result.Add(value);
        }
    }

    private static string GetAudioAddress(string assetPath)
    {
        string path = assetPath.Replace('\\', '/');
        string scope;
        if (path.Contains("/Shared/Audio/"))
        {
            scope = "weapon.common.audio.";
        }
        else
        {
            string prefix = WeaponResourceFolder + "/";
            int start = path.IndexOf(prefix, StringComparison.Ordinal);
            int end = start >= 0 ? path.IndexOf('/', start + prefix.Length) : -1;
            string folder = start >= 0 && end > start ? path.Substring(start + prefix.Length, end - start - prefix.Length) : "unknown";
            scope = "weapon." + Normalize(folder) + ".audio.";
        }

        return scope + Normalize(Path.GetFileNameWithoutExtension(path));
    }

    private static string Register(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        string assetPath,
        string address,
        string[] labels,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        string guid = AssetDatabase.AssetPathToGUID(assetPath);
        if (string.IsNullOrWhiteSpace(guid))
        {
            report.Problems.Add(assetPath + " 不存在，无法登记 Addressables");
            return string.Empty;
        }

        if (configuredGuids.TryGetValue(guid, out string existingAddress))
        {
            AddressableAssetEntry existingEntry = settings.FindAssetEntry(guid);
            for (int i = 0; i < labels.Length; i++)
            {
                existingEntry.SetLabel(labels[i], true, true, false);
            }

            if (!string.Equals(existingAddress, address, StringComparison.Ordinal))
            {
                report.Problems.Add(assetPath + " 同时配置了两个资源 ID：" + existingAddress + " / " + address);
            }
            return existingAddress;
        }

        AddressableAssetEntry entry = settings.CreateOrMoveEntry(guid, group, false, false);
        entry.SetAddress(address, false);
        configuredGuids.Add(guid, address);

        for (int i = 0; i < labels.Length; i++)
        {
            entry.SetLabel(labels[i], true, true, false);
        }
        return address;
    }

    internal static IEnumerable<string> ProjectAssetPaths()
    {
        string[] paths = AssetDatabase.GetAllAssetPaths();
        Array.Sort(paths, StringComparer.Ordinal);
        foreach (string path in paths)
        {
            if (!path.StartsWith("Assets/", StringComparison.Ordinal) ||
                path.StartsWith("Assets/source_unselected/", StringComparison.Ordinal) ||
                path.StartsWith("Assets/skill_folder/", StringComparison.Ordinal) ||
                path.StartsWith("Assets/AddressableAssetsData/", StringComparison.Ordinal) ||
                path.StartsWith("Assets/InitTestScene", StringComparison.Ordinal) ||
                path.StartsWith("Assets/StreamingAssets/", StringComparison.Ordinal) ||
                path.StartsWith("Assets/Addressables_Temp/", StringComparison.Ordinal) ||
                path.StartsWith("Assets/Plugins/Android/", StringComparison.Ordinal) ||
                path.Contains("/Editor/") || path == "Assets/Readme.asset" || AssetDatabase.IsValidFolder(path))
            {
                continue;
            }

            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".cs": case ".asmdef": case ".asmref": case ".dll": case ".ps1":
                case ".md": case ".wlt": case ".cginc": case ".hlsl": case ".preset":
                    continue;
                case ".txt" when !path.Contains("/Resources/"):
                    continue;
            }
            yield return path;
        }
    }

    private static void RegisterProjectAssets(AddressableAssetSettings settings,
        Dictionary<string, AddressableAssetGroup> groups, Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report)
    {
        AddressableAssetGroup dependencies = groups[DependenciesGroup];
        dependencies.GetSchema<BundledAssetGroupSchema>().BundleMode =
            BundledAssetGroupSchema.BundlePackingMode.PackTogetherByLabel;
        settings.AddLabel("type.weapon_ui", false);
        Register(settings, groups[LocalCommonGroup], "Assets/A_Scenes/example.unity", "scene.example",
            new[] { "type.scene" }, configuredGuids, report);
        Register(settings, groups[LocalCommonGroup], "Assets/Resources/Combat/FootstepPreviewCatalog.asset",
            "audio.footstep.catalog", new[] { "type.data" }, configuredGuids, report);

        foreach (string path in ProjectAssetPaths())
        {
            string guid = AssetDatabase.AssetPathToGUID(path);
            AddressableAssetEntry entry = settings.FindAssetEntry(guid);
            if (entry != null)
            {
                configuredGuids[guid] = entry.address;
                continue;
            }

            string extension = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
            string[] parts = path.Split('/');
            string category = parts[1] == "Resource" && parts.Length > 3 ? parts[2] : parts[1];
            if (category == "Maps" && parts.Length > 4)
            {
                category = parts[3];
            }
            string bundleLabel = "bundle." + Normalize(category);
            Register(settings, dependencies, path, $"asset.{extension}.{guid}",
                new[] { bundleLabel }, configuredGuids, report);
        }
    }

    private static void RemoveEntriesByAddressPrefix(AddressableAssetSettings settings, string prefix, string keepPrefix)
    {
        var remove = new List<string>();
        foreach (AddressableAssetGroup group in settings.groups)
        {
            if (!group) continue;
            foreach (AddressableAssetEntry entry in group.entries)
                if (entry.address.StartsWith(prefix, StringComparison.Ordinal) &&
                    (string.IsNullOrEmpty(keepPrefix) || !entry.address.StartsWith(keepPrefix, StringComparison.Ordinal)))
                {
                    remove.Add(entry.guid);
                }
        }
        foreach (string guid in remove) settings.RemoveAssetEntry(guid);
    }

    private static string Normalize(string value)
    {
        value = value.Trim().ToLowerInvariant();
        char[] result = new char[value.Length];
        int count = 0;
        bool lastWasSeparator = false;
        for (int i = 0; i < value.Length; i++)
        {
            char character = value[i];
            if (char.IsLetterOrDigit(character))
            {
                result[count++] = character;
                lastWasSeparator = false;
            }
            else if (!lastWasSeparator && count > 0)
            {
                result[count++] = '_';
                lastWasSeparator = true;
            }
        }

        if (count > 0 && result[count - 1] == '_')
        {
            count--;
        }
        return new string(result, 0, count);
    }

    private static void RegisterMatchLogo(
        AddressableAssetSettings settings,
        AddressableAssetGroup group,
        Dictionary<string, string> configuredGuids,
        GunDemoAddressableConfigureReport report,
        string path,
        string address)
    {
        Register(
            settings,
            group,
            path,
            address,
            new[] { "type.texture", "type.ui", "type.match" },
            configuredGuids,
            report);
    }

    private static int CompareAssetGuidsByPath(string left, string right)
    {
        return string.CompareOrdinal(AssetDatabase.GUIDToAssetPath(left), AssetDatabase.GUIDToAssetPath(right));
    }
}

[Serializable]
public sealed class GunDemoAddressableConfigureReport
{
    public bool Passed { get; set; }
    public int WeaponCount { get; set; }
    public int EntryCount { get; set; }
    public int MigratedFieldCount { get; set; }
    public List<string> Problems { get; set; } = new List<string>();
}






