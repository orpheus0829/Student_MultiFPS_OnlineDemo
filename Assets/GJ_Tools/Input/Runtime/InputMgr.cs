using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-10000)]
public class InputMgr : BaseMgr<InputMgr>
{
    public static Func<string, IInputBindingStorage> BindingStorageFactory;
    public static Func<IInputActivationStorage> ActivationStorageFactory;

    private readonly Dictionary<GJInputAction, InputAction> _actions = new Dictionary<GJInputAction, InputAction>();

    private InputActionCatalogSO _catalog;
    private InputActionAsset _asset;
    private InputBindingService _bindingService;
    private readonly Dictionary<GJInputAction, InputActivationMode> _activationOverrides =
        new Dictionary<GJInputAction, InputActivationMode>();
    private IInputActivationStorage _activationStorage;
    private readonly Dictionary<GJInputAction, Vector2> _virtualVectors = new Dictionary<GJInputAction, Vector2>();
    private readonly Dictionary<GJInputAction, Vector2> _virtualDeltas = new Dictionary<GJInputAction, Vector2>();
    private readonly HashSet<GJInputAction> _virtualButtons = new HashSet<GJInputAction>();
    private readonly Dictionary<GJInputAction, int> _virtualPressFrames = new Dictionary<GJInputAction, int>();
    private readonly Dictionary<GJInputAction, int> _virtualReleaseFrames = new Dictionary<GJInputAction, int>();

    protected override bool Ddol
    {
        get
        {
            return true;
        }
    }

    public InputActionAsset Asset
    {
        get
        {
            return _asset;
        }
    }

    public InputBindingService BindingService
    {
        get
        {
            return _bindingService;
        }
    }

    public void Configure(InputActionCatalogSO catalog)
    {
        if (_catalog == catalog && _asset)
        {
            return;
        }

        DisposeRuntime();
        _catalog = catalog;

        if (!_catalog)
        {
            _catalog = ScriptableObject.CreateInstance<InputActionCatalogSO>();
            _catalog.ResetToDefaults();
        }

        _asset = _catalog.BuildAsset();
        _activationStorage = ActivationStorageFactory != null
            ? ActivationStorageFactory() : new PlayerPrefsInputActivationStorage();
        LoadActivationModes();
        _bindingService = new InputBindingService(
            _asset,
            BindingStorageFactory != null
                ? BindingStorageFactory(_catalog.BindingStorageKey)
                : new PlayerPrefsInputBindingStorage(_catalog.BindingStorageKey));
        _actions.Clear();

        foreach (GJInputAction id in System.Enum.GetValues(typeof(GJInputAction)))
        {
            InputAction action = _asset.FindAction(id.ToString());
            if (action != null)
            {
                _actions[id] = action;
            }
        }

        _asset.Enable();
    }

    public Vector2 ReadVector2(GJInputAction id)
    {
        Vector2 value = GetAction(id)?.ReadValue<Vector2>() ?? Vector2.zero;
        if (_virtualVectors.TryGetValue(id, out Vector2 virtualVector))
        {
            value += virtualVector;
        }
        if (_virtualDeltas.TryGetValue(id, out Vector2 delta))
        {
            value += delta;
            _virtualDeltas[id] = Vector2.zero;
        }
        return value;
    }

    public bool IsPressed(GJInputAction id)
    {
        return (GetAction(id)?.IsPressed() ?? false) || _virtualButtons.Contains(id);
    }

    public bool WasPressedThisFrame(GJInputAction id)
    {
        return (GetAction(id)?.WasPressedThisFrame() ?? false) ||
            (_virtualPressFrames.TryGetValue(id, out int frame) && frame == Time.frameCount);
    }

    public bool WasReleasedThisFrame(GJInputAction id)
    {
        return (GetAction(id)?.WasReleasedThisFrame() ?? false) ||
            (_virtualReleaseFrames.TryGetValue(id, out int frame) && frame == Time.frameCount);
    }

    public void SetVirtualVector(GJInputAction id, Vector2 value)
    {
        if (value.sqrMagnitude <= 0.000001f)
            _virtualVectors.Remove(id);
        else
            _virtualVectors[id] = value;
    }

    public void AddVirtualDelta(GJInputAction id, Vector2 delta)
    {
        if (delta.sqrMagnitude <= 0.000001f)
            return;
        _virtualDeltas.TryGetValue(id, out Vector2 current);
        _virtualDeltas[id] = current + delta;
    }

    public void SetVirtualButton(GJInputAction id, bool pressed)
    {
        if (pressed)
        {
            if (_virtualButtons.Add(id))
            {
                _virtualPressFrames[id] = Time.frameCount + 1;
                _virtualReleaseFrames.Remove(id);
            }
            return;
        }
        if (_virtualButtons.Remove(id))
        {
            int releaseFrame = Time.frameCount + 1;
            if (_virtualPressFrames.TryGetValue(id, out int pressFrame) && pressFrame >= releaseFrame)
                releaseFrame = pressFrame + 1;
            _virtualReleaseFrames[id] = releaseFrame;
        }
        else if (_virtualPressFrames.TryGetValue(id, out int pendingPress) && pendingPress >= Time.frameCount)
        {
            _virtualReleaseFrames[id] = Mathf.Max(Time.frameCount + 1, pendingPress + 1);
        }
    }

    public void ClearVirtualInputs()
    {
        _virtualVectors.Clear();
        _virtualDeltas.Clear();
        _virtualButtons.Clear();
        _virtualPressFrames.Clear();
        _virtualReleaseFrames.Clear();
    }

    public InputActivationMode GetActivationMode(GJInputAction id)
    {
        return _activationOverrides.TryGetValue(id, out InputActivationMode mode)
            ? mode : _catalog?.Find(id)?.ActivationMode ?? InputActivationMode.Press;
    }

    public bool SetActivationMode(GJInputAction id, InputActivationMode mode)
    {
        if (!CanChangeActivationMode(id) ||
            (mode != InputActivationMode.Hold && mode != InputActivationMode.Toggle))
        {
            return false;
        }
        _activationOverrides[id] = mode;
        _activationStorage.Save(ActivationKey(id), (int)mode);
        return true;
    }

    public static bool CanChangeActivationMode(GJInputAction id)
    {
        return id == GJInputAction.Sprint || id == GJInputAction.Aim ||
            id == GJInputAction.Slide || id == GJInputAction.Scoreboard || id == GJInputAction.Interact;
    }

    public void ResetActivationModes()
    {
        foreach (GJInputAction id in System.Enum.GetValues(typeof(GJInputAction)))
        {
            if (CanChangeActivationMode(id)) _activationStorage.Delete(ActivationKey(id));
        }
        _activationOverrides.Clear();
    }

    private void LoadActivationModes()
    {
        _activationOverrides.Clear();
        foreach (GJInputAction id in System.Enum.GetValues(typeof(GJInputAction)))
        {
            if (!CanChangeActivationMode(id) ||
                !_activationStorage.TryLoad(ActivationKey(id), out int saved)) continue;
            if (saved == (int)InputActivationMode.Hold || saved == (int)InputActivationMode.Toggle)
                _activationOverrides[id] = (InputActivationMode)saved;
        }
    }

    private string ActivationKey(GJInputAction id)
    {
        return "GunDemo.InputActivation." + _catalog.BindingStorageKey + "." + id;
    }

    public InputAction GetAction(GJInputAction id)
    {
        if (!_asset)
        {
            Configure(_catalog);
        }

        return _actions.TryGetValue(id, out InputAction action) ? action : null;
    }

    private void OnDestroy()
    {
        DisposeRuntime();
    }

    private void DisposeRuntime()
    {
        _bindingService?.Dispose();
        _bindingService = null;

        if (_asset)
        {
            _asset.Disable();
            if (Application.isPlaying)
            {
                Destroy(_asset);
            }
            else
            {
                DestroyImmediate(_asset);
            }
            _asset = null;
        }

        _actions.Clear();
        ClearVirtualInputs();
    }
}
