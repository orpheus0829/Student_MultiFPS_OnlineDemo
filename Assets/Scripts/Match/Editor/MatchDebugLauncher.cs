using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class MatchDebugLauncher
{
    public static readonly string[] ModeNames = { "个人竞技", "短团队竞技", "爆破模式" };
    public static readonly string[] ModePaths =
    {
        MatchContentConfigurator.SoloModePath,
        MatchContentConfigurator.TdmModePath,
        MatchContentConfigurator.BombModePath
    };

    public static ModeDefinitionSO LoadBuiltinMode(int index)
    {
        int clamped = Mathf.Clamp(index, 0, ModePaths.Length - 1);
        return AssetDatabase.LoadAssetAtPath<ModeDefinitionSO>(ModePaths[clamped]);
    }

    public static bool StartBuiltinMatch(int modeIndex, bool healthRecoveryEnabled)
    {
        ModeDefinitionSO mode = LoadBuiltinMode(modeIndex);
        if (!mode)
        {
            Debug.LogError("缺少内置模式资产，请先运行配置内置模式命令。");
            return false;
        }

        return StartConfiguredMatch(mode, healthRecoveryEnabled);
    }

    public static bool StartConfiguredMatch(
        ModeDefinitionSO mode,
        bool healthRecoveryEnabled = true)
    {
        if (!EditorApplication.isPlaying || !mode)
        {
            return false;
        }

        if (!LocalPlayerLocator.TryGet(out GameObject localPlayer) ||
            !localPlayer.TryGetComponent(out PlayerInfo localInfo))
        {
            Debug.LogError("正式对局需要场景中存在本地玩家。");
            return false;
        }

        MapCatalogSO catalog = AssetDatabase.LoadAssetAtPath<MapCatalogSO>(
            MatchContentConfigurator.MapCatalogPath);
        MapDefinitionSO map = catalog
            ? catalog.FindByScene(SceneManager.GetActiveScene().name)
            : null;
        if (map && !map.SupportsMode(mode.Kind))
        {
            Debug.LogError($"地图 {map.DisplayName} 不支持模式 {mode.DisplayName}。");
            return false;
        }

        List<MatchSlotConfig> slots = new List<MatchSlotConfig>();
        int participantCount = Mathf.Max(1, mode.TeamCount * mode.TeamSize);
        for (int slot = 0; slot < participantCount; slot++)
        {
            int team = mode.Kind == ModeKind.Solo
                ? slot
                : slot % Mathf.Max(1, mode.TeamCount);
            bool isLocalPlayer = slot == 0;
            slots.Add(new MatchSlotConfig(
                slot,
                team,
                isLocalPlayer ? localInfo.PlayerName : $"AI 玩家 {slot}",
                !isLocalPlayer,
                isLocalPlayer,
                string.Empty,
                AIDifficulty.Normal));
        }

        MatchConfig config = new MatchConfig(mode, slots, map);
        config.Registry.Set(
            "combat.healthRecoveryEnabled",
            mode.Kind != ModeKind.Bomb && healthRecoveryEnabled);
        return MatchManager.Instance.StartMatch(config);
    }
}
