using System;
using System.Collections;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class SceneTransitionView : MonoBehaviour
{
    [Header("RPG 移动遮罩")]
    [SerializeField] private RectTransform _movingMask;
    [SerializeField] private GameObject _blackCover;
    [SerializeField] private TMP_Text _loadingText;
    [SerializeField, Min(0.01f)] private float _dropDuration = 1.2f;
    [SerializeField, Min(0.01f)] private float _leaveDuration = 1.2f;
    [SerializeField, Min(3f)] private float _minimumLoadingSeconds = 3f;

    public void ShowEntryLoading()
    {
        gameObject.SetActive(true);
        transform.localScale = Vector3.one;
        if (_loadingText) _loadingText.text = "正在加载中...";
        if (_blackCover) _blackCover.SetActive(true);
        if (_movingMask)
        {
            _movingMask.gameObject.SetActive(true);
            _movingMask.localScale = Vector3.one;
            _movingMask.anchoredPosition = Vector2.zero;
        }
    }

    public Task FinishEntryLoadingAsync()
    {
        TaskCompletionSource<bool> completion = new TaskCompletionSource<bool>();
        StartCoroutine(FinishEntryLoading(completion));
        return completion.Task;
    }

    public void HideEntryLoading()
    {
        gameObject.SetActive(false);
    }

    private IEnumerator FinishEntryLoading(TaskCompletionSource<bool> completion)
    {
        if (_movingMask && _blackCover)
        {
            Canvas.ForceUpdateCanvases();
            float maskHeight = (_movingMask.rect.height +
                ((RectTransform)_movingMask.parent).rect.height) * 0.5f + 16f;
            _blackCover.SetActive(false);
            _movingMask.localScale = new Vector3(1f, -1f, 1f);
            yield return MoveMask(0f, -maskHeight, _leaveDuration);
        }
        completion.TrySetResult(true);
        HideEntryLoading();
    }

    public Task PlayAsync(string sceneResourceId, Action<Scene> onLoaded,
        Action beforeActivation, Func<Scene, Task> prepare = null, Action onCovered = null)
    {
        TaskCompletionSource<bool> completion = new TaskCompletionSource<bool>();
        StartCoroutine(Play(sceneResourceId, onLoaded, beforeActivation, prepare, onCovered, completion));
        return completion.Task;
    }

    private IEnumerator Play(string sceneResourceId, Action<Scene> onLoaded,
        Action beforeActivation, Func<Scene, Task> prepare, Action onCovered,
        TaskCompletionSource<bool> completion)
    {
        if (!_movingMask || !_blackCover || !_loadingText)
        {
            completion.TrySetException(new InvalidOperationException("场景加载界面引用不完整。"));
            yield break;
        }

        _loadingText.text = "正在加载中...";
        _blackCover.SetActive(false);
        _movingMask.gameObject.SetActive(true);
        _movingMask.localScale = Vector3.one;
        Canvas.ForceUpdateCanvases();
        float maskHeight = (_movingMask.rect.height +
            ((RectTransform)_movingMask.parent).rect.height) * 0.5f + 16f;
        _movingMask.anchoredPosition = new Vector2(0f, maskHeight);
        yield return MoveMask(maskHeight, 0f, _dropDuration);

        if (onCovered != null)
        {
            yield return new WaitForEndOfFrame();
            try { onCovered(); }
            catch (Exception exception) { Debug.LogException(exception); }
        }
        _blackCover.SetActive(true);
        float loadingStart = Time.realtimeSinceStartup;
        Task<SceneInstance> loading = ResourceMgr.instance.LoadSceneAsync(
            sceneResourceId, LoadSceneMode.Single, false);
        while (!loading.IsCompleted ||
            Time.realtimeSinceStartup - loadingStart < _minimumLoadingSeconds)
        {
            yield return null;
        }
        if (loading.IsFaulted)
        {
            completion.TrySetException(loading.Exception);
            yield break;
        }
        if (loading.IsCanceled)
        {
            completion.TrySetException(new InvalidOperationException(
                "目标场景未能完成异步加载：" + sceneResourceId));
            yield break;
        }

        SceneInstance destination = loading.Result;
        try
        {
            beforeActivation?.Invoke();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        AsyncOperation activation = destination.ActivateAsync();
        while (!activation.isDone)
        {
            yield return null;
        }
        Task preparation;
        try
        {
            onLoaded?.Invoke(destination.Scene);
            preparation = prepare?.Invoke(destination.Scene);
        }
        catch (Exception exception)
        {
            completion.TrySetException(exception);
            yield break;
        }
        while (preparation != null && !preparation.IsCompleted) yield return null;
        if (preparation != null && (preparation.IsFaulted || preparation.IsCanceled))
        {
            completion.TrySetException(preparation.Exception?.GetBaseException() ??
                new InvalidOperationException("目标场景准备已取消。"));
            yield break;
        }
        if (string.Equals(sceneResourceId, SceneTransitionService.LobbyResourceId, StringComparison.Ordinal) ||
            string.Equals(destination.Scene.name, "Lobby", StringComparison.Ordinal))
        {
            yield return WaitForLobbyEntry(destination.Scene);
        }
        _blackCover.SetActive(false);
        _movingMask.localScale = new Vector3(1f, -1f, 1f);
        yield return MoveMask(0f, -maskHeight, _leaveDuration);
        completion.TrySetResult(true);
    }

    private static IEnumerator WaitForLobbyEntry(Scene scene)
    {
        while (true)
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                yield return null;
                continue;
            }
            bool foundScreen = false;
            bool ready = true;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (LobbyStartScreen screen in root.GetComponentsInChildren<LobbyStartScreen>(true))
                {
                    if (!screen.isActiveAndEnabled) continue;
                    foundScreen = true;
                    if (!screen.IsEntryReady) ready = false;
                }
            }
            if (foundScreen && ready) yield break;
            yield return null;
        }
    }

    private IEnumerator MoveMask(float from, float to, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(elapsed / duration);
            _movingMask.anchoredPosition = new Vector2(0f, Mathf.Lerp(from, to, progress));
            yield return null;
        }
        _movingMask.anchoredPosition = new Vector2(0f, to);
    }
}
