using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class TestMatchLauncher : MonoBehaviour
{
    private const float LocalPlayerWaitTimeout = 5f;

    private MatchConfig _pendingConfig;

    public static bool Launch(MatchConfig config)
    {
        if (config == null || !config.Mode || !config.Map ||
            string.IsNullOrWhiteSpace(config.Map.SceneName))
        {
            return false;
        }

        GameObject launcherObject = new GameObject("TestMatchLauncher");
        DontDestroyOnLoad(launcherObject);
        TestMatchLauncher launcher = launcherObject.AddComponent<TestMatchLauncher>();
        launcher._pendingConfig = config;
        if (!SceneTransitionService.LoadScene(
            "scene." + config.Map.SceneName.ToLowerInvariant(),
            launcher.HandleSceneLoaded))
        {
            Destroy(launcherObject);
            return false;
        }
        return true;
    }

    private void HandleSceneLoaded(Scene scene)
    {
        StartCoroutine(StartMatchAfterSceneReady());
    }

    private IEnumerator StartMatchAfterSceneReady()
    {
        yield return null;

        float deadline = Time.realtimeSinceStartup + LocalPlayerWaitTimeout;
        while (!LocalPlayerLocator.TryGet(out _) &&
            Time.realtimeSinceStartup < deadline)
        {
            yield return null;
        }

        if (!LocalPlayerLocator.TryGet(out _))
        {
            Debug.LogError(
                $"地图 {_pendingConfig?.Map?.DisplayName} 缺少本地战斗玩家，已中止对局启动。",
                this);
            Destroy(gameObject);
            yield break;
        }

        MatchConfig config = _pendingConfig;
        _pendingConfig = null;
        bool started = MatchManager.Instance.StartMatch(config);
        if (!started)
        {
            Debug.LogError("测试大厅已加载地图，但对局配置启动失败。", this);
        }

        Destroy(gameObject);
    }

    private void OnDestroy()
    {
    }
}
