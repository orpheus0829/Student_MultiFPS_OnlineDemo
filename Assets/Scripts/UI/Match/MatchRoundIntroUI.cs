using System;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MatchRoundIntroUI : MonoBehaviour
{
    private const float CountdownEnterDuration = 0.18f;
    private const float CountdownHoldDuration = 0.66f;
    private const float CountdownExitDuration = 0.16f;
    private const float StartEnterDuration = 0.28f;
    private const float StartHoldDuration = 0.85f;
    private const float StartExitDuration = 0.24f;
    private const float StartTextWithLogoY = -294f;

    [Header("回合开场（Prefab 原生层级）")]
    [SerializeField] private GameObject _root;
    [SerializeField] private CanvasGroup _countdownGroup;
    [SerializeField] private RectTransform _countdownRoot;
    [SerializeField] private TMP_Text _countdownText;
    [SerializeField] private CanvasGroup _startGroup;
    [SerializeField] private RectTransform _startRoot;
    [SerializeField] private RawImage _modeLogo;
    [SerializeField] private TMP_Text _modeNameText;
    [SerializeField] private TMP_Text _startText;
    private MatchManager _manager;
    private ResourceMgr _resources;
    private string _loadedLogoId;
    private int _sequenceVersion;
    private bool _objectiveSignalActive;

    private void Awake()
    {
        if (!_root || !_countdownGroup || !_countdownRoot || !_countdownText ||
            !_startGroup || !_startRoot || !_modeLogo || !_modeNameText || !_startText)
        {
            Debug.LogError("PlayerHUD Prefab 缺少回合开场提示的真实 UI 层级。", this);
            enabled = false;
            return;
        }

        HideImmediate();
    }

    private void OnEnable()
    {
        _manager = MatchManager.Instance;
        _manager.RoundStateChanged += HandleRoundStateChanged;
        _manager.BombPlanted += HandleBombPlanted;
        _manager.BombDefused += HandleBombDefused;
        _resources = ResourceMgr.instance;
    }

    private void OnDisable()
    {
        _sequenceVersion++;
        if (_manager)
        {
            _manager.RoundStateChanged -= HandleRoundStateChanged;
            _manager.BombPlanted -= HandleBombPlanted;
            _manager.BombDefused -= HandleBombDefused;
            _manager = null;
        }

        ReleaseLogo();
        _objectiveSignalActive = false;
        HideImmediate();
    }

    private void HandleRoundStateChanged(MatchState state)
    {
        if (state == MatchState.Preparing || state == MatchState.Idle)
        {
            _sequenceVersion++;
            _objectiveSignalActive = false;
            ReleaseLogo();
            HideImmediate();
            return;
        }

        if ((state == MatchState.RoundOver || state == MatchState.MatchOver) &&
            _objectiveSignalActive)
        {
            return;
        }

        _sequenceVersion++;
        _objectiveSignalActive = false;
        HideImmediate();
        if (state == MatchState.Countdown)
        {
            PlayCountdown(_sequenceVersion);
            return;
        }

        if (state == MatchState.InRound)
        {
            bool sideSwap = _manager.Config != null && _manager.Config.Mode &&
                _manager.Config.Mode.Kind == ModeKind.Bomb &&
                _manager.LastBombSideSwapRoundCount == _manager.CompletedRoundCount;
            PlayStartSignal(_sequenceVersion, sideSwap || _manager.RoundIndex == 1,
                sideSwap ? "换边" : "开始对战", !sideSwap);
        }
    }

    private void HandleBombPlanted()
    {
        PlayObjectiveSignal("炸弹已被安放");
    }

    private void HandleBombDefused()
    {
        PlayObjectiveSignal("炸弹已拆除");
    }

    private void PlayObjectiveSignal(string message)
    {
        if (!_manager || _manager.State != MatchState.InRound)
        {
            return;
        }

        _sequenceVersion++;
        _objectiveSignalActive = true;
        ReleaseLogo();
        HideImmediate();
        PlayStartSignal(_sequenceVersion, true, message);
    }

    private async void PlayCountdown(int version)
    {
        try
        {
            for (int number = 5; number >= 1; number--)
            {
                if (!CanContinue(version, MatchState.Countdown))
                {
                    return;
                }

                _countdownText.text = number.ToString();
                _countdownGroup.gameObject.SetActive(true);
                await Animate(
                    _countdownGroup,
                    _countdownRoot,
                    1.65f,
                    1f,
                    0f,
                    1f,
                    CountdownEnterDuration,
                    version);
                await WaitUnscaled(
                    CountdownHoldDuration,
                    version,
                    MatchState.Countdown);
                await Animate(
                    _countdownGroup,
                    _countdownRoot,
                    1f,
                    0.68f,
                    1f,
                    0f,
                    CountdownExitDuration,
                    version);
                _countdownGroup.gameObject.SetActive(false);
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
            HideImmediate();
        }
    }

    private async void PlayStartSignal(int version, bool showModeLogo, string message,
        bool showModeName = true)
    {
        try
        {
            if (!CanContinue(version, MatchState.InRound))
            {
                return;
            }

            await LoadModeLogo(showModeLogo, version);
            if (!CanContinue(version, MatchState.InRound))
            {
                return;
            }

            _startText.text = message;
            _modeLogo.gameObject.SetActive(showModeLogo && _modeLogo.texture);
            _modeNameText.gameObject.SetActive(showModeLogo && showModeName);
            _modeNameText.text = showModeLogo && _manager &&
                _manager.Config != null && _manager.Config.Mode
                ? _manager.Config.Mode.DisplayName
                : string.Empty;
            _startText.rectTransform.anchoredPosition = showModeLogo
                ? new Vector2(0f, StartTextWithLogoY)
                : Vector2.zero;
            _startGroup.gameObject.SetActive(true);
            await Animate(
                _startGroup,
                _startRoot,
                1.55f,
                1f,
                0f,
                1f,
                StartEnterDuration,
                version);
            await WaitUnscaled(StartHoldDuration, version, MatchState.InRound);
            await Animate(
                _startGroup,
                _startRoot,
                1f,
                0.7f,
                1f,
                0f,
                StartExitDuration,
                version);
            _startGroup.gameObject.SetActive(false);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
            HideImmediate();
        }
        finally
        {
            if (version == _sequenceVersion)
            {
                _objectiveSignalActive = false;
                if (showModeLogo)
                {
                    ReleaseLogo();
                }
            }
        }
    }

    private async Task LoadModeLogo(bool showModeLogo, int version)
    {
        _modeLogo.texture = null;
        if (!showModeLogo || !_manager || _manager.Config == null ||
            !_manager.Config.Mode || string.IsNullOrWhiteSpace(_manager.Config.Mode.LogoResourceId))
        {
            return;
        }

        string resourceId = _manager.Config.Mode.LogoResourceId;
        Texture2D texture = await _resources.LoadAsync<Texture2D>(resourceId);
        if (!CanContinue(version, MatchState.InRound))
        {
            _resources.Release<Texture2D>(resourceId);
            return;
        }

        _loadedLogoId = resourceId;
        _modeLogo.texture = texture;
    }

    private async Task Animate(
        CanvasGroup group,
        RectTransform target,
        float fromScale,
        float toScale,
        float fromAlpha,
        float toAlpha,
        float duration,
        int version)
    {
        float elapsed = 0f;
        MatchState expectedState = group == _countdownGroup
            ? MatchState.Countdown
            : MatchState.InRound;
        while (elapsed < duration && CanContinue(version, expectedState))
        {
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
            float eased = 1f - Mathf.Pow(1f - progress, 3f);
            target.localScale = Vector3.one * Mathf.LerpUnclamped(fromScale, toScale, eased);
            group.alpha = Mathf.Lerp(fromAlpha, toAlpha, eased);
            await Task.Yield();
        }

        if (!CanContinue(version, expectedState))
        {
            return;
        }

        target.localScale = Vector3.one * toScale;
        group.alpha = toAlpha;
    }

    private async Task WaitUnscaled(
        float duration,
        int version,
        MatchState expectedState)
    {
        float elapsed = 0f;
        while (elapsed < duration && CanContinue(version, expectedState))
        {
            elapsed += Time.unscaledDeltaTime;
            await Task.Yield();
        }
    }

    private bool CanContinue(int version, MatchState expectedState)
    {
        return this && isActiveAndEnabled && version == _sequenceVersion &&
            _manager && (_manager.State == expectedState ||
            (_objectiveSignalActive && expectedState == MatchState.InRound &&
                (_manager.State == MatchState.RoundOver ||
                 _manager.State == MatchState.MatchOver)));
    }

    private void ReleaseLogo()
    {
        if (!string.IsNullOrWhiteSpace(_loadedLogoId) && _resources)
        {
            _resources.Release<Texture2D>(_loadedLogoId);
        }

        _loadedLogoId = string.Empty;
        if (_modeLogo)
        {
            _modeLogo.texture = null;
        }
    }

    private void HideImmediate()
    {
        if (_countdownGroup)
        {
            _countdownGroup.alpha = 0f;
            _countdownGroup.gameObject.SetActive(false);
        }

        if (_startGroup)
        {
            _startGroup.alpha = 0f;
            _startGroup.gameObject.SetActive(false);
        }
    }

}
