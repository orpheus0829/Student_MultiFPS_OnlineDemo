using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class SceneTransitionService
{
    public const string ViewResourceId = "ui.scene_loading.prefab";
    public const string LobbyResourceId = "scene.lobby";

    private static bool _isLoading;
    private static ResourceScope _resources;
    private static int _generation;

    public static bool IsLoading { get { return _isLoading; } }
    public static event Action SceneReplacementStarting;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRuntime()
    {
        _generation++;
        _resources?.Dispose();
        _resources = null;
        _isLoading = false;
        SceneReplacementStarting = null;
    }

    public static bool LoadScene(string sceneResourceId, Action<Scene> onLoaded = null,
        Func<Scene, Task> prepare = null, Action onRevealed = null,
        Action<Exception> onFailed = null, Action onCovered = null)
    {
        if (_isLoading || string.IsNullOrWhiteSpace(sceneResourceId))
        {
            return false;
        }

        _isLoading = true;
        _resources = new ResourceScope(ResourceMgr.instance);
        _ = RunTransitionAsync(sceneResourceId, onLoaded, prepare, onRevealed, onFailed, onCovered,
            _resources, _generation);
        return true;
    }

    private static async Task RunTransitionAsync(string sceneResourceId,
        Action<Scene> onLoaded, Func<Scene, Task> prepare, Action onRevealed,
        Action<Exception> onFailed, Action onCovered, ResourceScope resources, int generation)
    {
        GameObject instance = null;
        Exception failure = null;
        try
        {
            instance = await resources.InstantiateAsync(ViewResourceId);
            if (resources.IsDisposed || generation != _generation) return;
            if (!instance || !instance.TryGetComponent(out SceneTransitionView view))
            {
                throw new InvalidOperationException("场景加载界面预制体缺少 SceneTransitionView。");
            }

            UnityEngine.Object.DontDestroyOnLoad(instance);
            await view.PlayAsync(sceneResourceId, onLoaded, NotifySceneReplacementStarting,
                prepare, onCovered);
            onRevealed?.Invoke();
        }
        catch (Exception exception)
        {
            failure = exception;
            if (onFailed == null) Debug.LogException(exception);
        }
        finally
        {
            resources.Dispose();
            if (generation == _generation)
            {
                _resources = null;
                _isLoading = false;
                if (failure != null) onFailed?.Invoke(failure);
            }
        }
    }

    private static void NotifySceneReplacementStarting()
    {
        SceneReplacementStarting?.Invoke();
    }
}
