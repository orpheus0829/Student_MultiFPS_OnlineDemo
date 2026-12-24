using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class CombatDebugWindow : EditorWindow
{
    private enum DebugTab
    {
        Match,
        Player,
        Performance,
        Tools,
        Data
    }

    private const string AiPrefabId = "character.ai_player.prefab";
    private const string PostGameStagePrefabId = "match.post_game.stage";
    private static readonly string[] TabLabels = { "对局", "玩家", "性能", "工具", "数据" };
    private static readonly List<GameObject> SpawnedAi = new List<GameObject>();
    private DebugTab _tab;
    private int _modeIndex;
    private bool _healthRecoveryEnabled = true;
    private int _selectedModelIndex;
    private string _switchMessage;
    private float _selfDamagePercent = 30f;
    private Vector2 _scrollPosition;
    private double _nextRepaintTime;
    private string _dataClearMessage = string.Empty;

    [MenuItem("工具/Gun Demo/战斗调试")]
    private static void OpenWindow()
    {
        GetWindow<CombatDebugWindow>("战斗调试");
    }

    private void OnEnable()
    {
        EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
        EditorApplication.update += TickRepaint;
    }

    private void OnDisable()
    {
        EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
        EditorApplication.update -= TickRepaint;
    }

    private void HandlePlayModeStateChanged(PlayModeStateChange state)
    {
        Repaint();
    }

    private void TickRepaint()
    {
        if (!EditorApplication.isPlaying)
        {
            return;
        }

        if (EditorApplication.timeSinceStartup < _nextRepaintTime)
        {
            return;
        }

        _nextRepaintTime = EditorApplication.timeSinceStartup + 0.25;
        Repaint();
    }

    private void OnGUI()
    {
        DrawStatusBanner();
        _tab = (DebugTab)GUILayout.Toolbar((int)_tab, TabLabels);
        EditorGUILayout.Space(4f);
        _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);
        switch (_tab)
        {
            case DebugTab.Match:
                DrawMatchTab();
                break;
            case DebugTab.Player:
                DrawPlayerTab();
                break;
            case DebugTab.Performance:
                DrawPerformanceTab();
                break;
            case DebugTab.Tools:
                DrawToolsTab();
                break;
            case DebugTab.Data:
                DrawDataTab();
                break;
        }

        EditorGUILayout.EndScrollView();
    }

    private static void DrawStatusBanner()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        string stateLine = EditorApplication.isPlaying
            ? "Play Mode：调试按钮只作用于当前运行实例，不写入 Prefab、ScriptableObject、场景或存档（数据页清空除外）。"
            : "Edit Mode：运行类按钮已禁用，进入 Play Mode 后可在当前场景直接调试。";
        EditorGUILayout.HelpBox("当前场景：" + sceneName + "\n" + stateLine, MessageType.Info);
    }

    private void DrawMatchTab()
    {
        DrawMatchStatus();
        EditorGUILayout.Space(6f);
        DrawMatchLaunchControls();
        EditorGUILayout.Space(6f);
        DrawPostGameControls();
    }

    private static void DrawMatchStatus()
    {
        EditorGUILayout.LabelField("对局状态", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        MatchManager match = MatchManager.Current;
        if (!match || match.State == MatchState.Idle)
        {
            EditorGUILayout.LabelField("当前对局", "未开始（Idle）");
            EditorGUILayout.EndVertical();
            return;
        }

        string modeName = match.Config != null && match.Config.Mode
            ? match.Config.Mode.DisplayName
            : "未知模式";
        EditorGUILayout.LabelField("模式 / 状态", modeName + " / " + match.State);
        EditorGUILayout.LabelField("回合进度", (match.RoundIndex + 1) + " / " + match.TotalRoundCount);
        EditorGUILayout.LabelField("名册人数", match.Roster.Count.ToString());
        EditorGUILayout.LabelField(
            "击杀比分",
            match.GetFriendlyTeamScore() + " : " + match.GetHostileTeamScore());
        EditorGUILayout.LabelField(
            "回合胜场",
            match.GetFriendlyTeamRoundWins() + " : " + match.GetHostileTeamRoundWins());
        if (match.HasRoundTimeLimit)
        {
            EditorGUILayout.LabelField(
                "剩余时间",
                Mathf.Max(0f, match.RoundTimeRemaining).ToString("0.0") + " 秒");
        }
        EditorGUILayout.LabelField(
            "全场最佳候选",
            match.BestHighlight != null
                ? match.BestHighlight.PlayerName
                : "尚无有效击杀（结束时会跳过历史回放）");
        EditorGUILayout.EndVertical();
    }

    private void DrawMatchLaunchControls()
    {
        EditorGUILayout.LabelField("模式与开局", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        _modeIndex = EditorGUILayout.Popup("模式", _modeIndex, MatchDebugLauncher.ModeNames);
        bool isBombMode = _modeIndex == (int)ModeKind.Bomb;
        using (new EditorGUI.DisabledScope(isBombMode))
        {
            bool displayedRecovery = EditorGUILayout.Toggle(
                "呼吸回血",
                !isBombMode && _healthRecoveryEnabled);
            if (!isBombMode)
            {
                _healthRecoveryEnabled = displayedRecovery;
            }
        }
        if (isBombMode)
        {
            EditorGUILayout.HelpBox("赏金爆破固定禁用呼吸回血。", MessageType.None);
        }

        MatchManager match = MatchManager.Current;
        bool matchActive = IsMatchActive(match);
        using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || matchActive))
        {
            if (GUILayout.Button("开始对局", GUILayout.Height(30f)))
            {
                MatchDebugLauncher.StartBuiltinMatch(
                    _modeIndex,
                    !isBombMode && _healthRecoveryEnabled);
            }
        }

        using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || !matchActive))
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("下一回合", GUILayout.Height(26f)))
            {
                MatchManager.Instance.BeginRound();
            }
            if (GUILayout.Button("停止对局", GUILayout.Height(26f)))
            {
                MatchManager.Instance.StopMatch();
            }
            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.HelpBox(
            "场景直接 Play 仍保持 Idle 空名册，只有点击“开始对局”才会启动对局。",
            MessageType.None);
        EditorGUILayout.EndVertical();
    }

    private static void DrawPostGameControls()
    {
        EditorGUILayout.LabelField("赛后与全场最佳", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        MatchManager match = MatchManager.Current;
        using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || !IsMatchActive(match)))
        {
            if (GUILayout.Button("瞬间结束比赛", GUILayout.Height(26f)))
            {
                FinishMatchImmediately();
            }
        }
        if (GUILayout.Button("打开全场最佳热度数据", GUILayout.ExpandWidth(false)))
        {
            SelectHighlightHeatData();
        }
        EditorGUILayout.HelpBox(
            "按本地玩家所属队伍作为胜方并走正式赛后流程。若地图尚未放置“赛后展示点”，调试窗口会加载真实赛后展示 Prefab；先完成一次有效击杀即可同时查看全场最佳历史回放。",
            MessageType.None);
        EditorGUILayout.EndVertical();
    }

    private void DrawPlayerTab()
    {
        PlayerInputCtrl localPlayer = FindLocalPlayer();
        DrawLocalPlayerStatus(localPlayer);
        EditorGUILayout.Space(6f);
        DrawModelControls(localPlayer);
        EditorGUILayout.Space(6f);
        DrawHealthControls();
        EditorGUILayout.Space(6f);
        DrawAiControls();
        EditorGUILayout.Space(6f);
        DrawVoiceControls();
    }

    private static void DrawLocalPlayerStatus(PlayerInputCtrl localPlayer)
    {
        EditorGUILayout.LabelField("本地玩家", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        if (!localPlayer)
        {
            EditorGUILayout.HelpBox(
                EditorApplication.isPlaying
                    ? "未找到启用中的本地玩家。"
                    : "进入 Play Mode 后显示本地玩家状态。",
                MessageType.Info);
            EditorGUILayout.EndVertical();
            return;
        }

        PlayerInfo info = localPlayer.GetComponent<PlayerInfo>();
        CharacterHealth health = localPlayer.GetComponent<CharacterHealth>();
        PlayerWeaponInventoryCtrl inventory = localPlayer.GetComponent<PlayerWeaponInventoryCtrl>();
        EditorGUILayout.LabelField("玩家名", info ? info.PlayerName : localPlayer.name);
        MatchManager match = MatchManager.Current;
        int team = match && info ? match.GetTeam(info) : -1;
        EditorGUILayout.LabelField("所属队伍", team >= 0 ? team.ToString() : "未编入对局");
        if (health)
        {
            EditorGUILayout.LabelField(
                "生命",
                health.IsDead
                    ? "已阵亡"
                    : Mathf.CeilToInt(health.CurrentHealth) + " / " +
                      Mathf.CeilToInt(health.MaxHealth));
        }
        else
        {
            EditorGUILayout.LabelField("生命", "无 CharacterHealth 组件");
        }
        if (inventory)
        {
            EditorGUILayout.LabelField("当前武器", FormatWeapon(inventory.CurrentWeaponResourceId));
            EditorGUILayout.LabelField("主武器", FormatWeapon(inventory.PrimaryWeaponResourceId));
            EditorGUILayout.LabelField(
                "副武器",
                FormatWeapon(inventory.GetWeaponResourceId(PlayerWeaponInventoryCtrl.SidearmSlot)));
        }
        else
        {
            EditorGUILayout.LabelField("武器", "无 PlayerWeaponInventoryCtrl 组件");
        }
        EditorGUILayout.EndVertical();
    }

    private static string FormatWeapon(string resourceId)
    {
        return string.IsNullOrWhiteSpace(resourceId) ? "空" : resourceId;
    }

    private void DrawModelControls(PlayerInputCtrl localPlayer)
    {
        EditorGUILayout.LabelField("角色模型", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        PlayerCharacterModelCtrl models = localPlayer
            ? localPlayer.GetComponent<PlayerCharacterModelCtrl>()
            : null;
        if (!models || models.ModelCount == 0)
        {
            EditorGUILayout.LabelField("状态", "未找到角色模型组件或模型列表为空。");
            EditorGUILayout.EndVertical();
            return;
        }

        EditorGUILayout.LabelField("当前角色 ID", models.CurrentModelId);
        if (!string.IsNullOrWhiteSpace(_switchMessage))
        {
            EditorGUILayout.HelpBox(_switchMessage, MessageType.None);
        }
        string[] names = new string[models.ModelCount];
        for (int i = 0; i < names.Length; i++)
        {
            names[i] = models.GetModelName(i);
        }
        _selectedModelIndex = Mathf.Clamp(_selectedModelIndex, 0, names.Length - 1);
        _selectedModelIndex = EditorGUILayout.Popup("切换为", _selectedModelIndex, names);
        using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || models.IsSwitching))
        {
            if (GUILayout.Button("切换角色", GUILayout.ExpandWidth(false)))
            {
                SwitchLocalModel(models, models.GetModelId(_selectedModelIndex));
            }
        }
        EditorGUILayout.HelpBox(
            "只影响当前对局运行中的本地角色，不会写回 Prefab 或任何默认配置。",
            MessageType.None);
        EditorGUILayout.EndVertical();
    }

    private void DrawHealthControls()
    {
        EditorGUILayout.LabelField("生命与伤害", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
        {
            _selfDamagePercent = EditorGUILayout.Slider(
                "对自己造成伤害（最大生命百分比）", _selfDamagePercent, 1f, 100f);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button($"给自己扣血 {_selfDamagePercent:0}%"))
            {
                DamageLocalPlayer(_selfDamagePercent);
            }
            if (GUILayout.Button("快速测试 30%"))
            {
                _selfDamagePercent = 30f;
                DamageLocalPlayer(_selfDamagePercent);
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("自杀"))
            {
                KillLocalPlayer();
            }
            if (GUILayout.Button("补满生命"))
            {
                RestoreLocalHealth();
            }
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndVertical();
    }

    private static void DrawAiControls()
    {
        EditorGUILayout.LabelField("AI 调试", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        int aliveAi;
        int totalAi = CountAiActors(out aliveAi);
        EditorGUILayout.LabelField("AI 数量", "存活 " + aliveAi + " / 总计 " + totalAi);
        using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
        {
            if (GUILayout.Button("在前方生成站桩 AI"))
            {
                SpawnAiInFront();
            }
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("击杀最近的 AI"))
            {
                KillNearestAi();
            }
            if (GUILayout.Button("击杀全部 AI"))
            {
                KillAllAi();
            }
            EditorGUILayout.EndHorizontal();
            if (GUILayout.Button("清理调试生成的 AI", GUILayout.ExpandWidth(false)))
            {
                ClearSpawnedAi();
            }
        }
        EditorGUILayout.HelpBox(
            "以上操作只作用于当前对局实例；生成的 AI 不受场景复活区管理，退出 Play Mode 后自动消失。",
            MessageType.None);
        EditorGUILayout.EndVertical();
    }

    private static void DrawVoiceControls()
    {
        EditorGUILayout.LabelField("战斗字幕 / 语音测试", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
        {
            if (GUILayout.Button("本地玩家播放换弹语音"))
            {
                SpeakLocalVoice();
            }
            if (GUILayout.Button("最近 AI 播放受伤语音"))
            {
                SpeakNearestAiVoice();
            }
        }
        EditorGUILayout.EndVertical();
    }

    private static void DrawPerformanceTab()
    {
        EditorGUILayout.LabelField("资源与性能监测", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        bool monitoring = CombatResourceMonitor.IsEnabled;
        if (GUILayout.Button(
            monitoring ? "关闭资源监测" : "开启资源监测",
            GUILayout.Height(28f), GUILayout.ExpandWidth(false)))
        {
            CombatResourceMonitor.SetEnabled(!monitoring);
        }
        EditorGUILayout.HelpBox(monitoring
                ? CombatResourceMonitor.IsActive
                    ? "比赛监测中。停止 Play Mode 后在 Console 输出慢帧、内存、GC、资源加载及对象池创建耗时。"
                    : "监测已开启，会在下一场比赛开始时自动采样。"
                : "开启后会在比赛开始时记录慢帧和资源占用，退出 Play Mode 时输出结果。",
            MessageType.None);
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("运行时概况", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("场景", SceneManager.GetActiveScene().name);
        EditorGUILayout.LabelField("运行状态", EditorApplication.isPlaying ? "Play Mode" : "Edit Mode");
        if (EditorApplication.isPlaying)
        {
            EditorGUILayout.LabelField("帧数", Time.frameCount.ToString());
            EditorGUILayout.LabelField("时间缩放", Time.timeScale.ToString("0.##"));
            int aliveAi;
            int totalAi = CountAiActors(out aliveAi);
            EditorGUILayout.LabelField("AI 存活 / 总计", aliveAi + " / " + totalAi);
            MatchManager match = MatchManager.Current;
            EditorGUILayout.LabelField("对局状态", match ? match.State.ToString() : "未开始");
        }
        EditorGUILayout.EndVertical();
    }

    private static void DrawToolsTab()
    {
        EditorGUILayout.LabelField("数据与路径", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        if (GUILayout.Button("打开全场最佳热度数据", GUILayout.ExpandWidth(false)))
        {
            SelectHighlightHeatData();
        }
        if (GUILayout.Button("打开 PersistentDataPath 存档目录", GUILayout.ExpandWidth(false)))
        {
            EditorUtility.RevealInFinder(Application.persistentDataPath);
        }
        EditorGUILayout.SelectableLabel(
            Application.persistentDataPath,
            EditorStyles.textField,
            GUILayout.Height(18f));
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("关联工具", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        if (GUILayout.Button("打开按键映射窗口", GUILayout.ExpandWidth(false)))
        {
            InputBindingEditorWindow.Open();
        }
        EditorGUILayout.HelpBox(
            "按键映射窗口负责编辑键位；本窗口只负责对局与运行时调试。",
            MessageType.None);
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("隔离约定", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.HelpBox(
            "除「数据」页的清空操作外，战斗调试窗口不注册运行时回调，不写入 Prefab、ScriptableObject、场景、存档或玩家配置；所有调试效果都先通过 FindObjectsByType / MatchManager.Current 单向查找当前运行实例，再对实例执行操作。",
            MessageType.None);
        EditorGUILayout.EndVertical();
    }

    private void DrawDataTab()
    {
        EditorGUILayout.LabelField("账户与自定义数据", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.HelpBox(
            "清空本机保存的全部账户档案、战绩与熟练度、回放、战备与配件、按键映射、音量与画面设置、" +
            "靶场与移动端布局等所有自定义数据，并清空 PlayerPrefs。此操作不可撤销。",
            MessageType.Warning);
        EditorGUILayout.LabelField("存档目录", Application.persistentDataPath);
        EditorGUILayout.SelectableLabel(
            Application.persistentDataPath,
            EditorStyles.textField,
            GUILayout.Height(18f));
        using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
        {
            Color previous = GUI.backgroundColor;
            try
            {
                GUI.backgroundColor = new Color(0.95f, 0.45f, 0.45f);
                if (GUILayout.Button("清空所有账户数据与自定义数据", GUILayout.Height(32f)))
                {
                    ClearAllAccountData();
                }
            }
            finally
            {
                GUI.backgroundColor = previous;
            }
        }
        if (EditorApplication.isPlaying)
        {
            EditorGUILayout.HelpBox(
                "请先退出 Play Mode，避免运行中的内存实例重新写回旧数据。",
                MessageType.Info);
        }
        if (!string.IsNullOrEmpty(_dataClearMessage))
        {
            EditorGUILayout.HelpBox(_dataClearMessage, MessageType.Info);
        }
        EditorGUILayout.EndVertical();
    }

    private void ClearAllAccountData()
    {
        string root = Application.persistentDataPath;
        bool confirmed = EditorUtility.DisplayDialog(
            "清空所有账户数据",
            "将永久删除全部账户档案、战绩、熟练度、回放、按键映射、音量与画面设置、" +
            "靶场与移动端布局等所有自定义数据，并清空 PlayerPrefs。\n\n目录：" + root +
            "\n\n确定继续吗？",
            "清空", "取消");
        if (!confirmed)
        {
            return;
        }

        int deletedFiles = 0;
        int deletedDirectories = 0;
        List<string> failures = new List<string>();
        try
        {
            if (Directory.Exists(root))
            {
                string[] directories = Directory.GetDirectories(root);
                for (int i = 0; i < directories.Length; i++)
                {
                    try
                    {
                        Directory.Delete(directories[i], true);
                        deletedDirectories++;
                    }
                    catch (Exception exception)
                    {
                        failures.Add(directories[i] + "：" + exception.Message);
                    }
                }
                string[] files = Directory.GetFiles(root);
                for (int i = 0; i < files.Length; i++)
                {
                    try
                    {
                        File.Delete(files[i]);
                        deletedFiles++;
                    }
                    catch (Exception exception)
                    {
                        failures.Add(files[i] + "：" + exception.Message);
                    }
                }
            }
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
            AccountDataService.ClearCache();
        }
        catch (Exception exception)
        {
            failures.Add(exception.Message);
        }

        _dataClearMessage = failures.Count == 0
            ? "已清空：删除 " + deletedDirectories + " 个目录、" + deletedFiles +
              " 个文件，并重置 PlayerPrefs 与账户缓存。"
            : "部分数据清理失败（" + failures.Count + " 项）：" + failures[0];
        Debug.Log("战斗调试：" + _dataClearMessage);
    }

    private static bool IsMatchActive(MatchManager match)
    {
        return match && match.State != MatchState.Idle && match.State != MatchState.MatchOver;
    }

    private static void SelectHighlightHeatData()
    {
        MatchHighlightHeatData data = AssetDatabase.LoadAssetAtPath<MatchHighlightHeatData>(
            MatchHighlightHeatData.AssetPath);
        Selection.activeObject = data;
        EditorGUIUtility.PingObject(data);
    }

    private static async void SpawnAiInFront()
    {
        PlayerInputCtrl player = FindLocalPlayer();
        if (!player)
        {
            Debug.LogWarning("战斗调试：没有找到正在操作的玩家。");
            return;
        }

        Camera camera = player.GetComponentInChildren<Camera>(true);
        Vector3 forward = camera ? camera.transform.forward : player.transform.forward;
        forward.y = 0f;
        forward.Normalize();
        Vector3 position = player.transform.position + forward * 5f;
        if (Physics.Raycast(position + Vector3.up * 5f, Vector3.down,
            out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore))
        {
            position = hit.point + Vector3.up * 0.15f;
        }

        try
        {
            GameObject instance = await ResourceMgr.instance.InstantiateAsync(
                AiPrefabId, position, Quaternion.LookRotation(-forward));
            if (!instance)
            {
                Debug.LogError($"战斗调试：找不到 AI 资源 {AiPrefabId}。");
                return;
            }

            SpawnedAi.Add(instance);
            PlayerInfo info = instance.GetComponent<PlayerInfo>();
            if (info)
            {
                info.SetPlayerName("调试 AI " + SpawnedAi.Count);
            }
        }
        catch (Exception exception)
        {
            Debug.LogError($"战斗调试：生成 AI 失败。{exception}");
        }
    }

    private static void KillLocalPlayer()
    {
        PlayerInputCtrl player = FindLocalPlayer();
        CharacterHealth health = player ? player.GetComponent<CharacterHealth>() : null;
        if (health)
        {
            CombatDamage.Kill(health);
        }
    }

    private static void DamageLocalPlayer(float maximumHealthPercent)
    {
        PlayerInputCtrl player = FindLocalPlayer();
        CharacterHealth health = player ? player.GetComponent<CharacterHealth>() : null;
        if (!health || health.IsDead)
        {
            Debug.LogWarning("战斗调试：本地玩家不存在或已经死亡，无法扣血。");
            return;
        }

        float damage = health.MaxHealth * Mathf.Clamp(maximumHealthPercent, 1f, 100f) / 100f;
        CombatDamage.Apply(health, damage);
    }

    private static void KillNearestAi()
    {
        PlayerInputCtrl player = FindLocalPlayer();
        if (!player)
        {
            return;
        }

        PlayerLifeCtrl[] actors = FindObjectsByType<PlayerLifeCtrl>(FindObjectsSortMode.None);
        CharacterHealth nearest = null;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < actors.Length; i++)
        {
            if (!IsAiActor(actors[i]))
            {
                continue;
            }

            CharacterHealth health = actors[i].GetComponent<CharacterHealth>();
            if (!health || health.IsDead)
            {
                continue;
            }

            float distance = (actors[i].transform.position - player.transform.position).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                nearest = health;
            }
        }

        if (nearest)
        {
            CombatDamage.Kill(nearest, player.GetComponent<PlayerInfo>());
        }
    }

    private static void KillAllAi()
    {
        PlayerInputCtrl player = FindLocalPlayer();
        PlayerInfo killer = player ? player.GetComponent<PlayerInfo>() : null;
        PlayerLifeCtrl[] actors = FindObjectsByType<PlayerLifeCtrl>(FindObjectsSortMode.None);
        int killed = 0;
        for (int i = 0; i < actors.Length; i++)
        {
            if (!IsAiActor(actors[i]))
            {
                continue;
            }

            CharacterHealth health = actors[i].GetComponent<CharacterHealth>();
            if (!health || health.IsDead)
            {
                continue;
            }

            CombatDamage.Kill(health, killer);
            killed++;
        }

        if (killed == 0)
        {
            Debug.LogWarning("战斗调试：当前没有存活的 AI 可击杀。");
        }
    }

    private static int CountAiActors(out int alive)
    {
        alive = 0;
        PlayerLifeCtrl[] actors = FindObjectsByType<PlayerLifeCtrl>(FindObjectsSortMode.None);
        int total = 0;
        for (int i = 0; i < actors.Length; i++)
        {
            if (!IsAiActor(actors[i]))
            {
                continue;
            }

            total++;
            CharacterHealth health = actors[i].GetComponent<CharacterHealth>();
            if (health && !health.IsDead)
            {
                alive++;
            }
        }
        return total;
    }

    private static bool IsAiActor(PlayerLifeCtrl actor)
    {
        PlayerInputCtrl input = actor ? actor.GetComponent<PlayerInputCtrl>() : null;
        return !input || !input.enabled;
    }

    private static void RestoreLocalHealth()
    {
        PlayerInputCtrl player = FindLocalPlayer();
        CharacterHealth health = player ? player.GetComponent<CharacterHealth>() : null;
        if (health && !health.IsDead)
        {
            health.ResetHealth();
        }
    }

    private static async void FinishMatchImmediately()
    {
        MatchManager match = MatchManager.Current;
        if (!IsMatchActive(match))
        {
            Debug.LogWarning("战斗调试：当前没有可结束的比赛。");
            return;
        }

        MatchPostGameStage stage = FindFirstObjectByType<MatchPostGameStage>(
            FindObjectsInactive.Include);
        if (!stage)
        {
            try
            {
                await ResourceMgr.instance.InitializeAsync();
                PlayerInputCtrl player = FindLocalPlayer();
                Vector3 debugPosition = player
                    ? player.transform.position + Vector3.up * 80f
                    : Vector3.up * 80f;
                GameObject stageObject = await ResourceMgr.instance.InstantiateAsync(
                    PostGameStagePrefabId,
                    debugPosition,
                    Quaternion.identity);
                stage = stageObject
                    ? stageObject.GetComponent<MatchPostGameStage>()
                    : null;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        if (!stage)
        {
            Debug.LogError(
                "战斗调试：无法加载赛后展示点，请检查 Addressable ID " +
                PostGameStagePrefabId + "。");
            return;
        }
        if (!stage.gameObject.activeSelf)
        {
            stage.gameObject.SetActive(true);
        }

        await System.Threading.Tasks.Task.Yield();
        if (IsMatchActive(match))
        {
            match.FinishMatch(match.LocalTeam);
            Debug.Log("战斗调试：已按本地队伍胜利触发正式赛后流程。", stage);
        }
    }

    private async void SwitchLocalModel(PlayerCharacterModelCtrl models, string modelId)
    {
        _switchMessage = "正在切换为 " + modelId + "……";
        Repaint();
        bool switched = models && await models.SwitchModelAsync(modelId);
        _switchMessage = switched
            ? "已切换为 " + modelId
            : "切换失败：检查 Console 中的资源或骨架提示。";
        Repaint();
        if (!switched)
        {
            Debug.LogWarning("战斗调试：角色模型切换失败，检查模型骨架与资源 ID。");
        }
    }

    private static void SpeakLocalVoice()
    {
        PlayerInputCtrl player = FindLocalPlayer();
        CombatVoiceCtrl voice = player ? player.GetComponent<CombatVoiceCtrl>() : null;
        if (voice)
        {
            voice.Speak(CombatVoiceCue.Reload);
        }
    }

    private static void SpeakNearestAiVoice()
    {
        PlayerInputCtrl player = FindLocalPlayer();
        if (!player)
        {
            return;
        }
        CombatVoiceCtrl[] voices = FindObjectsByType<CombatVoiceCtrl>(FindObjectsSortMode.None);
        CombatVoiceCtrl nearest = null;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < voices.Length; i++)
        {
            PlayerInputCtrl input = voices[i].GetComponent<PlayerInputCtrl>();
            if (input && input.enabled)
            {
                continue;
            }
            float distance = (voices[i].transform.position - player.transform.position).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                nearest = voices[i];
            }
        }
        if (nearest)
        {
            nearest.Speak(CombatVoiceCue.Hurt);
        }
    }

    private static void ClearSpawnedAi()
    {
        for (int i = SpawnedAi.Count - 1; i >= 0; i--)
        {
            if (SpawnedAi[i])
            {
                ResourceMgr.instance.ReleaseInstance(SpawnedAi[i]);
            }
        }
        SpawnedAi.Clear();
    }

    private static PlayerInputCtrl FindLocalPlayer()
    {
        PlayerInputCtrl[] players = FindObjectsByType<PlayerInputCtrl>(FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i].enabled)
            {
                return players[i];
            }
        }
        return null;
    }
}
