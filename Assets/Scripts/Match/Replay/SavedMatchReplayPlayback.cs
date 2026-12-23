using System;
using System.Collections.Generic;
using UnityEngine;

public static class SavedMatchReplayPlayback
{
    private static ResourceScope _resources;
    private static ModeDefinitionSO _mode;
    private static MatchPostGameStage _stage;
    private static bool _opening;

    public static bool IsActive { get { return _opening || _stage && _stage.IsSavedReplayActive; } }

    public static bool Play(AccountDataService account, AccountReplayRecord record,
        AccountReplayService library = null)
    {
        return Open(account, record, null, library);
    }

    public static bool Download(AccountDataService account, AccountReplayRecord record,
        AccountReplayService library = null)
    {
        if (record == null) return false;
        try
        {
            return Open(account, record, ReplayVideoExportSettings.CreateOutputPath(record), library);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("回放视频下载地址不可用：" + exception.Message);
            WordNote.ShowTransient("视频下载地址不可用，请重新设置下载目录。", 3f);
            return false;
        }
    }

    private static bool Open(AccountDataService account, AccountReplayRecord record, string videoPath,
        AccountReplayService library)
    {
        if (!MatchReplaySwitch.Enabled)
        {
            Debug.Log("游戏内回放系统已在战斗调试中关闭，忽略回放请求。");
            return false;
        }
        if (account == null || record == null || _opening || IsActive || SceneTransitionService.IsLoading)
            return false;
        library = library ?? AccountReplayService.CreateLocalService();
        if (!library.TryLoadClip(account.AccountId, record.ReplayId, out MatchReplayClip clip))
        {
            WordNote.ShowTransient("回放文件缺失、损坏或版本不兼容，无法播放。", 3f);
            return false;
        }
        string sceneName = clip.Bootstraps[0].SceneName;
        if (string.IsNullOrWhiteSpace(sceneName))
        {
            WordNote.ShowTransient("回放缺少地图信息，无法播放。", 3f);
            return false;
        }
        _opening = true;
        bool started = SceneTransitionService.LoadScene(string.IsNullOrWhiteSpace(clip.SceneResourceId)
            ? "scene." + sceneName.ToLowerInvariant() : clip.SceneResourceId,
            prepare: async scene =>
            {
                Release();
                _resources = new ResourceScope(ResourceMgr.instance);
                MatchReplayBootstrap bootstrap = clip.Bootstraps[0];
                _mode = ScriptableObject.CreateInstance<ModeDefinitionSO>();
                _mode.ConfigureBuiltIn(bootstrap.Mode, clip.ModeId, record.ModeName,
                    Mathf.Max(1, bootstrap.Actors.Count), 1, true, 0f,
                    bootstrap.Mode == ModeKind.Bomb ? WinConditionType.RoundWins : WinConditionType.Score,
                    1, 0f, string.Empty, string.Empty, clip.RuleSettings);
                List<MatchSlotConfig> slots = new List<MatchSlotConfig>();
                foreach (MatchReplayActorBootstrap actor in bootstrap.Actors)
                {
                    MatchSlotConfig slot = new MatchSlotConfig(actor.Slot, actor.Team,
                        actor.PlayerName, false, actor.Slot == clip.HighlightOwnerSlot,
                        actor.ModelId);
                    if (slot.IsLocalPlayer) slot.SetAvatarId(account.AvatarId);
                    slots.Add(slot);
                }
                MatchManager.Instance.ConfigureSavedReplay(new MatchConfig(_mode, slots));
                _stage = UnityEngine.Object.FindFirstObjectByType<MatchPostGameStage>(
                    FindObjectsInactive.Include);
                if (!_stage)
                {
                    GameObject stageObject = await _resources.InstantiateAsync("match.post_game.stage");
                    if (!stageObject || !stageObject.TryGetComponent(out _stage))
                        throw new InvalidOperationException("缺少回放展示舞台。");
                }
                _stage.gameObject.SetActive(true);
                await _stage.PrepareSavedReplayAsync(clip);
                SceneTransitionService.SceneReplacementStarting += Release;
            },
            onRevealed: () =>
            {
                _opening = false;
                _stage?.PlayPreparedSavedReplay(videoPath,
                    string.IsNullOrWhiteSpace(videoPath) ? null : path =>
                        library.SetDownloadedVideoPath(account.AccountId, record.ReplayId, path));
            },
            onFailed: exception =>
            {
                _opening = false;
                Release();
                Debug.LogWarning("最佳回放无法播放，返回大厅：" + exception.Message);
                SceneTransitionService.LoadScene(SceneTransitionService.LobbyResourceId,
                    onRevealed: () => WordNote.ShowTransient("回放加载失败，已返回大厅。", 3f),
                    onFailed: failure => WordNote.ShowTransient("回放加载失败，返回大厅也未成功，请重试。", 3f));
            });
        if (!started) _opening = false;
        return started;
    }

    private static void Release()
    {
        SceneTransitionService.SceneReplacementStarting -= Release;
        _stage = null;
        _resources?.Dispose();
        _resources = null;
        if (_mode) UnityEngine.Object.Destroy(_mode);
        _mode = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRuntime()
    {
        Release();
        _opening = false;
    }
}
