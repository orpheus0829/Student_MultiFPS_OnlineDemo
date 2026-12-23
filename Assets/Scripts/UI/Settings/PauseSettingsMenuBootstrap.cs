using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class PauseSettingsMenuBootstrap : MonoBehaviour
{
    private const string MenuResourceId = "ui.settings.pause_menu";
    private static PauseSettingsMenuBootstrap _instance;
    private GameObject _menu;
    private Task<PauseSettingsMenuUI> _loadingTask;

    public static Task<PauseSettingsMenuUI> GetOrCreateMenuAsync()
    {
        Initialize();
        return _instance.GetMenuAsync();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        if (_instance) return;
        GameObject host = new GameObject(nameof(PauseSettingsMenuBootstrap));
        DontDestroyOnLoad(host);
        _instance = host.AddComponent<PauseSettingsMenuBootstrap>();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
        TryLoad(SceneManager.GetActiveScene());
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TryLoad(scene);
    }

    private void TryLoad(Scene scene)
    {
        if (_menu ||
            (scene.name != "Lobby" && !scene.name.StartsWith("BattleField", StringComparison.Ordinal)))
            return;
        _ = GetMenuAsync();
    }

    private Task<PauseSettingsMenuUI> GetMenuAsync()
    {
        if (_menu) return Task.FromResult(_menu.GetComponent<PauseSettingsMenuUI>());
        if (_loadingTask == null || _loadingTask.IsCompleted)
            _loadingTask = LoadMenuAsync();
        return _loadingTask;
    }

    private async Task<PauseSettingsMenuUI> LoadMenuAsync()
    {
        try
        {
            _menu = await ResourceMgr.instance.InstantiateAsync(MenuResourceId);
            if (_menu)
            {
                DontDestroyOnLoad(_menu);
                if (!_menu.TryGetComponent(out PauseSettingsMenuUI menu))
                {
                    Debug.LogError("设置界面 Prefab 缺少 PauseSettingsMenuUI。", _menu);
                    ResourceMgr.instance.ReleaseInstance(_menu);
                    _menu = null;
                    return null;
                }
                return menu;
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        return null;
    }
}
