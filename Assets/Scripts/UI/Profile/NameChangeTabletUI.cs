using UnityEngine;

[DisallowMultipleComponent]
public sealed class NameChangeTabletUI : MonoBehaviour
{
    [Header("公共平板")]
    [SerializeField] private TabletPresentation _presentation;
    [SerializeField] private NameEntryForm _form;

    private GameplayModalSession _modal;

    private void Update()
    {
        if (_presentation && _presentation.IsOpen && !_presentation.IsTransitioning &&
            InputMgr.instance && InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings))
        {
            Close();
        }
    }

    public void Open(GameObject interactor)
    {
        if (!_presentation || !_form || !interactor)
        {
            Debug.LogError(name + " 更名平板缺少必要引用。", this);
            return;
        }

        _modal = new GameplayModalSession(this, interactor);
        _modal.Acquire();
        _form.Configure(Close);
        _presentation.Closed += HandleClosed;
        _presentation.Open(true);
    }

    private void OnDestroy()
    {
        if (_presentation)
        {
            _presentation.Closed -= HandleClosed;
        }
        _modal?.Release();
    }

    private void Close()
    {
        _presentation.Close();
    }

    private void HandleClosed()
    {
        _presentation.Closed -= HandleClosed;
        _modal?.Release();
        ResourceMgr.instance.ReleaseInstance(gameObject);
    }
}
