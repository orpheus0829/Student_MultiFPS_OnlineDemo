using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class NameEntryForm : MonoBehaviour
{
    [Header("命名表单")]
    [SerializeField] private TMP_InputField _nameInput;
    [SerializeField] private Button _applyButton;
    [SerializeField] private TMP_Text _message;

    private Action _applied;
    private AccountDataService _account;

    private void Awake()
    {
        if (!_nameInput || !_applyButton || !_message)
        {
            Debug.LogError(name + " 命名表单引用不完整。", this);
            enabled = false;
            return;
        }
        _applyButton.onClick.AddListener(Apply);
        if (_nameInput)
        {
            _nameInput.shouldHideMobileInput = true;
            _nameInput.lineType = TMP_InputField.LineType.SingleLine;
        }
    }

    private void OnDestroy()
    {
        if (_applyButton)
        {
            _applyButton.onClick.RemoveListener(Apply);
        }
    }

    public void Configure(Action applied)
    {
        Configure(AccountDataService.Current, applied);
    }

    public void Configure(AccountDataService account, Action applied)
    {
        _account = account ?? AccountDataService.Current;
        _applied = applied;
        _nameInput.text = ReferenceEquals(_account, AccountDataService.Current)
            ? LocalPlayerNameService.CurrentName : _account.Nickname;
        _message.text = string.Empty;
        _nameInput.ActivateInputField();
        if (isActiveAndEnabled)
        {
            StartCoroutine(FocusInputNextFrame());
        }
    }

    private System.Collections.IEnumerator FocusInputNextFrame()
    {
        yield return null;
        if (!_nameInput || !isActiveAndEnabled)
        {
            yield break;
        }
        _nameInput.ActivateInputField();
        if (EventSystem.current)
        {
            EventSystem.current.SetSelectedGameObject(_nameInput.gameObject);
        }
    }

    private void Apply()
    {
        bool applied = _account == null || ReferenceEquals(_account, AccountDataService.Current)
            ? LocalPlayerNameService.TrySetName(_nameInput.text)
            : _account.SetNickname(_nameInput.text);
        if (!applied)
        {
            _message.text = "请输入 1～16 个字符的名字";
            return;
        }

        _message.text = string.Empty;
        _applied?.Invoke();
    }
}
