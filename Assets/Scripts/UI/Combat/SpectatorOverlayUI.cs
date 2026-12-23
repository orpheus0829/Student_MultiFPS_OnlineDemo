using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[Serializable]
public struct SpectatorOverlayViewModel
{
    public string PlayerName;
    public float RespawnRemaining;
    public bool ShowRespawn;
    public bool CanSwitch;
    public bool CanPossess;

    public SpectatorOverlayViewModel(
        string playerName,
        float respawnRemaining,
        bool showRespawn,
        bool canSwitch,
        bool canPossess)
    {
        PlayerName = playerName;
        RespawnRemaining = respawnRemaining;
        ShowRespawn = showRespawn;
        CanSwitch = canSwitch;
        CanPossess = canPossess;
    }
}

[DisallowMultipleComponent]
public sealed class SpectatorOverlayUI : MonoBehaviour
{
    [SerializeField] private CanvasGroup _bannerGroup;
    [SerializeField] private TMP_Text _spectatorText;
    [SerializeField] private CanvasGroup _operationPrompt;
    [SerializeField] private CanvasGroup _switchPrompt;
    [SerializeField] private CanvasGroup _possessPrompt;
    [SerializeField] private TMP_Text _switchPromptText;
    [SerializeField] private TMP_Text _possessPromptText;
    [SerializeField] private Animator _animator;
    [SerializeField] private CanvasGroup _blackoutGroup;
    [SerializeField] private RectTransform _motionRoot;

    private static readonly int ShowState = Animator.StringToHash("Spectating");
    private static readonly int ExitState = Animator.StringToHash("RespawnExit");
    private static readonly int HiddenState = Animator.StringToHash("Hidden");

    public void Show(SpectatorOverlayViewModel model)
    {
        if (_blackoutGroup) _blackoutGroup.alpha = 0f;
        if (_motionRoot) _motionRoot.anchoredPosition = Vector2.zero;
        if (_bannerGroup) _bannerGroup.alpha = 1f;
        if (_spectatorText)
        {
            string prefix = string.IsNullOrWhiteSpace(model.PlayerName)
                ? string.Empty
                : "观战中：" + model.PlayerName;
            string countdown = model.ShowRespawn && model.RespawnRemaining >= 0f
                ? "复活：" + Mathf.Max(0, Mathf.CeilToInt(model.RespawnRemaining))
                : string.Empty;
            _spectatorText.text = string.IsNullOrEmpty(prefix)
                ? countdown
                : string.IsNullOrEmpty(countdown) ? prefix : prefix + "    " + countdown;
        }

        RefreshBindings(out bool hasSwitchBindings, out bool hasInteractBinding);
        bool showSwitch = model.CanSwitch && hasSwitchBindings;
        bool showPossess = model.CanPossess && hasInteractBinding;
        SetVisible(_switchPrompt, showSwitch);
        SetVisible(_possessPrompt, showPossess);
        SetVisible(_operationPrompt, showSwitch || showPossess);

        if (CanAnimate() &&
            !_animator.GetCurrentAnimatorStateInfo(0).IsName("Spectating"))
            _animator.Play(ShowState, 0, 0f);
    }

    public void Show(
        string playerName,
        float remaining,
        bool showRespawn,
        bool canSwitch,
        bool canPossess)
    {
        Show(new SpectatorOverlayViewModel(
            playerName,
            remaining,
            showRespawn,
            canSwitch,
            canPossess));
    }

    public void Show(string playerName, float remaining, bool canPossess)
    {
        Show(playerName, remaining, remaining >= 0f, false, canPossess);
    }

    public void BeginRespawnExit()
    {
        if (CanAnimate()) _animator.Play(ExitState, 0, 0f);
    }

    public void HideImmediate()
    {
        SetVisible(_operationPrompt, false);
        SetVisible(_switchPrompt, false);
        SetVisible(_possessPrompt, false);
        if (CanAnimate()) _animator.Play(HiddenState, 0, 0f);
        if (_bannerGroup) _bannerGroup.alpha = 0f;
        if (_blackoutGroup) _blackoutGroup.alpha = 0f;
        if (_motionRoot) _motionRoot.anchoredPosition = Vector2.zero;
    }

    private void RefreshBindings(out bool hasSwitchBindings, out bool hasInteractBinding)
    {
        hasSwitchBindings = false;
        hasInteractBinding = false;
        if (!InputMgr.instance) return;

        InputAction move = InputMgr.instance.GetAction(GJInputAction.Move);
        string left = string.Empty;
        string right = string.Empty;
        if (move != null)
        {
            for (int i = 0; i < move.bindings.Count; i++)
            {
                InputBinding binding = move.bindings[i];
                if (!binding.isPartOfComposite) continue;
                string display = move.GetBindingDisplayString(i);
                if (string.IsNullOrWhiteSpace(display)) continue;
                if (string.Equals(binding.name, "left", StringComparison.OrdinalIgnoreCase))
                    left = display;
                else if (string.Equals(binding.name, "right", StringComparison.OrdinalIgnoreCase))
                    right = display;
            }
        }

        hasSwitchBindings = _switchPromptText &&
            !string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right);
        if (hasSwitchBindings)
        {
            _switchPromptText.text = $"[{left}]/[{right}]切换观战";
            FitPromptWidth(_switchPromptText);
        }

        InputAction interact = InputMgr.instance.GetAction(GJInputAction.Interact);
        if (interact == null) return;
        for (int i = 0; i < interact.bindings.Count; i++)
        {
            InputBinding binding = interact.bindings[i];
            if (binding.isComposite || binding.isPartOfComposite) continue;
            string display = interact.GetBindingDisplayString(i);
            if (string.IsNullOrWhiteSpace(display)) continue;
            if (!_possessPromptText) continue;
            _possessPromptText.text = $"[{display}]附身";
            FitPromptWidth(_possessPromptText);
            hasInteractBinding = true;
            break;
        }
    }

    private static void FitPromptWidth(TMP_Text text)
    {
        if (!text) return;
        float width = Mathf.Ceil(text.preferredWidth);
        if (text.TryGetComponent(out LayoutElement textLayout))
            textLayout.preferredWidth = width;
        if (text.transform.parent &&
            text.transform.parent.TryGetComponent(out LayoutElement groupLayout))
            groupLayout.preferredWidth = width;
    }

    private static void SetVisible(CanvasGroup group, bool visible)
    {
        if (!group) return;
        group.alpha = visible ? 1f : 0f;
        group.gameObject.SetActive(visible);
    }

    private bool CanAnimate()
    {
        return _animator && _animator.isActiveAndEnabled &&
            _animator.gameObject.activeInHierarchy;
    }
}
