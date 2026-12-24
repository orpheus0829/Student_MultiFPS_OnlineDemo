using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerViewEndpoint : MonoBehaviour
{
    [SerializeField] private PlayerControlAuthorityCtrl _authority;
    [SerializeField] private FirstPersonCameraCtrl _cameraController;
    [SerializeField] private Camera _viewCamera;
    [SerializeField] private AudioListener _audioListener;
    [SerializeField] private PlayerWeaponViewCtrl _weaponView;
    [SerializeField] private FirstPersonWeaponOverlayCtrl _weaponOverlay;
    [SerializeField] private PlayerKinemationViewCtrl _kinemationView;

    private readonly HashSet<object> _observers = new HashSet<object>();
    private static readonly List<PlayerViewEndpoint> ActiveEndpoints = new List<PlayerViewEndpoint>();
    private static Camera _activeViewCamera;
    private bool _outputVisible;

    public Camera ViewCamera { get { return _viewCamera; } }
    public bool IsObserved { get { return _observers.Count > 0; } }
    public bool IsThirdPerson { get { return _cameraController && _cameraController.IsThirdPerson; } }
    public static Camera ActiveViewCamera
    {
        get
        {
            if (_activeViewCamera && _activeViewCamera.isActiveAndEnabled)
            {
                return _activeViewCamera;
            }
            return ResolveFallbackCamera();
        }
    }

    public static event Action<Camera> ActiveViewCameraChanged;

    private void Awake()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        CacheReferences();
        if (!ActiveEndpoints.Contains(this))
        {
            ActiveEndpoints.Add(this);
        }
        if (_authority) _authority.AuthorityChanged += HandleAuthorityChanged;
        RefreshAuthorityOutput();
    }

    private void OnDisable()
    {
        ActiveEndpoints.Remove(this);
        if (_authority) _authority.AuthorityChanged -= HandleAuthorityChanged;
        ApplyOutput(false);
        if (_weaponView) _weaponView.SetObservedPresentation(false);
    }

    private void LateUpdate()
    {
        if (GameplaySimulation.IsReplay(this)) return;
        if (_observers.Count > 0 &&
            (!_authority || !_authority.IsLocallyControlled) &&
            _cameraController)
        {
            _cameraController.RefreshExternalView();
        }
    }

    public void AcquireObservation(object owner)
    {
        if (owner == null) return;
        CacheReferences();
        _observers.Add(owner);
        ApplyOutput(true);
        RefreshPresentation();
    }

    public void AcquireSimulationObservation(object owner)
    {
        if (owner == null) return;
        CacheReferences();
        _observers.Add(owner);
        RefreshSimulationPresentation();
    }

    public void ReleaseObservation(object owner)
    {
        if (owner != null) _observers.Remove(owner);
        CacheReferences();
        bool replay = GameplaySimulation.IsReplay(this);
        bool local = _authority && _authority.IsLocallyControlled;
        ApplyOutput(!replay && (local || _observers.Count > 0));
        if (replay)
        {
            RefreshSimulationPresentation();
            return;
        }
        RefreshPresentation();
    }

    public void SetCameraOutput(bool visible)
    {
        CacheReferences();
        ApplyOutput(visible);
    }

    public void RefreshAuthorityOutput()
    {
        CacheReferences();
        if (GameplaySimulation.IsReplay(this))
        {
            ApplyOutput(false);
            RefreshSimulationPresentation();
            return;
        }
        bool local = _authority && _authority.IsLocallyControlled;
        ApplyOutput(local || _observers.Count > 0);
        RefreshPresentation();
    }

    public void RefreshPresentation()
    {
        bool observed = _observers.Count > 0;
        if (_kinemationView)
            _kinemationView.enabled = true;
        if (_weaponView) _weaponView.SetObservedPresentation(observed);
        if (_cameraController) _cameraController.RefreshExternalView();
    }

    private void RefreshSimulationPresentation()
    {
        if (_kinemationView) _kinemationView.enabled = true;
        if (_weaponView) _weaponView.SetObservedPresentation(_observers.Count > 0);
        if (_cameraController) _cameraController.RefreshCharacterVisibility();
    }

    private void ApplyOutput(bool visible)
    {
        _outputVisible = visible;
        if (_viewCamera) _viewCamera.enabled = visible;
        if (_weaponOverlay) _weaponOverlay.SetOutputEnabled(visible);
        if (_audioListener) _audioListener.enabled = visible;

        if (visible && _viewCamera)
        {
            SetActiveViewCamera(_viewCamera);
        }
        else if (!visible && _activeViewCamera == _viewCamera)
        {
            SetActiveViewCamera(ResolveFallbackCamera());
        }
    }

    private static Camera ResolveFallbackCamera()
    {
        for (int i = 0; i < ActiveEndpoints.Count; i++)
        {
            PlayerViewEndpoint endpoint = ActiveEndpoints[i];
            if (!endpoint || !endpoint._outputVisible || !endpoint._viewCamera ||
                !endpoint._viewCamera.enabled || !endpoint._viewCamera.gameObject.activeInHierarchy)
            {
                continue;
            }
            if (endpoint._authority && endpoint._authority.IsLocallyControlled)
            {
                return endpoint._viewCamera;
            }
        }
        for (int i = 0; i < ActiveEndpoints.Count; i++)
        {
            PlayerViewEndpoint endpoint = ActiveEndpoints[i];
            if (!endpoint || !endpoint._outputVisible || !endpoint._viewCamera ||
                !endpoint._viewCamera.enabled || !endpoint._viewCamera.gameObject.activeInHierarchy)
            {
                continue;
            }
            return endpoint._viewCamera;
        }
        return null;
    }

    private void CacheReferences()
    {
        if (!_authority) TryGetComponent(out _authority);
        if (!_cameraController) _cameraController = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        if (!_viewCamera && _cameraController) _viewCamera = _cameraController.ViewCamera;
        if (!_audioListener && _viewCamera) _audioListener = _viewCamera.GetComponent<AudioListener>();
        if (!_weaponView) TryGetComponent(out _weaponView);
        if (!_weaponOverlay && _viewCamera) _weaponOverlay =
            _viewCamera.GetComponent<FirstPersonWeaponOverlayCtrl>();
        if (!_kinemationView) TryGetComponent(out _kinemationView);
    }

    private void HandleAuthorityChanged(PlayerControlAuthority authority)
    {
        RefreshAuthorityOutput();
    }

    private static void SetActiveViewCamera(Camera camera)
    {
        if (_activeViewCamera == camera) return;
        _activeViewCamera = camera;
        ActiveViewCameraChanged?.Invoke(camera);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        ActiveEndpoints.Clear();
        _activeViewCamera = null;
        ActiveViewCameraChanged = null;
    }
}
