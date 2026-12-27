using System;
using UnityEngine;

public enum BombEntityState
{
    OnGround = 0,
    Carried = 1,
    Planted = 2,
    Defused = 3,
    Exploded = 4
}

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
[RequireComponent(typeof(Rigidbody))]
public sealed class BombEntity : MonoBehaviour
{
    private const float MinimumPulsePhase = -Mathf.PI * 0.5f;
    private const float NetworkFollowSpeed = 20f;
    private const int WorldLayer = 0;
    private const int ThirdPersonLayer = 8;

    [Header("炸弹")]
    [SerializeField, Min(0.1f), InspectorName("拾取半径")] private float _pickupRadius = 1.8f;
    [SerializeField, InspectorName("携带偏移")] private Vector3 _carrierOffset =
        new Vector3(0f, 1.05f, -0.22f);
    [SerializeField, InspectorName("背部携带旋转")] private Vector3 _carriedModelEuler =
        new Vector3(0f, 0f, 0f);
    [SerializeField, InspectorName("死亡原地放下角度 XYZ")] private Vector3 _deathDropEuler =
        new Vector3(45f, 45f, 45f);

    [Header("安装指示灯")]
    [SerializeField, InspectorName("红色点光源")] private Light _armedLight;
    [SerializeField, Min(0f), InspectorName("最低亮度")] private float _minimumLightIntensity = 0.12f;
    [SerializeField, Min(0f), InspectorName("最高亮度")] private float _maximumLightIntensity = 4.5f;
    [SerializeField, Min(0.01f), InspectorName("常规闪烁频率")] private float _normalPulseFrequency = 0.65f;
    [SerializeField, Min(0.01f), InspectorName("最后十秒闪烁频率")] private float _urgentPulseFrequency = 5f;

    [Header("拆弹表现")]
    [SerializeField] private BombDefuseWireView _defuseWires;

    private Renderer[] _renderers;
    private Collider[] _colliders;
    private Rigidbody _rigidbody;
    private CharacterHealth _carrierHealth;
    private BombEntityState _state = BombEntityState.OnGround;
    private PlayerInfo _carrier;
    private BombRules _rules;
    private BombSite _plantedSite;
    private float _fuseRemaining;
    private float _lightPulsePhase;
    private bool _fuseRunning;
    private bool _hasBeenDropped;
    private bool _firstPersonPlantPresentationActive;
    private Vector3 _plantPresentationTargetPosition;
    private Quaternion _plantPresentationTargetRotation;
    private float _plantPresentationSpeed;
    private Vector3 _defaultWorldScale;
    private bool _networkMirror;
    private Vector3 _networkTargetPosition;
    private Quaternion _networkTargetRotation = Quaternion.identity;
    private bool _localHidden;

    public BombEntityState State { get { return _state; } }
    public BombRules Rules { get { return _rules; } }
    public PlayerInfo Carrier { get { return _carrier; } }
    public BombSite PlantedSite { get { return _plantedSite; } }
    public float FuseRemaining { get { return _fuseRemaining; } }
    public float PickupRadius { get { return _pickupRadius; } }
    public bool HasBeenDropped { get { return _hasBeenDropped; } }
    public bool IsNetworkMirror { get { return _networkMirror; } }
    public Vector3 DefaultWorldScale { get { return _defaultWorldScale; } }

    public void SetLocalHidden(bool hidden)
    {
        if (_localHidden == hidden)
        {
            return;
        }
        _localHidden = hidden;
        ApplyRendererState(_state != BombEntityState.Exploded);
    }

    public event Action<BombEntity, PlayerInfo> PickedUp;
    public event Action<BombEntity, PlayerInfo> Dropped;
    public event Action<BombEntity, BombSite> Planted;
    public event Action<BombEntity, PlayerInfo> Defused;
    public event Action<BombEntity> Exploded;
    public event Action<BombEntity, float> FuseChanged;

    private void Awake()
    {
        if (!_defuseWires)
        {
            _defuseWires = GetComponentInChildren<BombDefuseWireView>(true);
        }
        _defaultWorldScale = transform.lossyScale;
        if (!_armedLight)
        {
            _armedLight = GetComponentInChildren<Light>(true);
        }

        _renderers = GetComponentsInChildren<Renderer>(true);
        _colliders = GetComponentsInChildren<Collider>(true);
        if (!TryGetComponent(out _rigidbody))
        {
            _rigidbody = gameObject.AddComponent<Rigidbody>();
        }
        ConfigureRigidbody();
        SetArmedLightActive(false);
        ApplyWorldState(true, true);
        ApplyPhysicsState(true);
    }

    private void Update()
    {
        if (_networkMirror)
        {
            UpdateNetworkMirror();
            return;
        }
        if (!GameplaySimulation.BeginStep(this, nameof(Update)))
        {
            return;
        }
        UpdateFirstPersonPlantPresentation();
        if (_state != BombEntityState.Planted || !_fuseRunning)
        {
            return;
        }

        _fuseRemaining = Mathf.Max(0f, _fuseRemaining - GameplaySimulation.DeltaTime(this));
        UpdateArmedLight();
        FuseChanged?.Invoke(this, _fuseRemaining);
        if (_fuseRemaining <= 0f)
        {
            TryExplode();
        }
    }

    public void EnableNetworkMirror()
    {
        _networkMirror = true;
        _state = BombEntityState.OnGround;
        SetLayerRecursively(gameObject, WorldLayer);
        _fuseRunning = false;
        _fuseRemaining = 0f;
        _hasBeenDropped = false;
        UnsubscribeCarrier();
        _carrier = null;
        _plantedSite = null;
        _firstPersonPlantPresentationActive = false;
        if (_defuseWires)
        {
            _defuseWires.SetDefuser(null);
        }
        SetArmedLightActive(false);
        transform.SetParent(null, true);
        ApplyPhysicsState(false);
        ApplyWorldState(true, false);
    }

    public void ApplyNetworkState(BombEntityState state, PlayerInfo carrier,
        Vector3 position, Quaternion rotation, float fuseRemaining, PlayerInfo defuser)
    {
        if (!_networkMirror)
        {
            return;
        }
        _state = state;
        _fuseRemaining = Mathf.Max(0f, fuseRemaining);
        _fuseRunning = state == BombEntityState.Planted;
        _networkTargetPosition = position;
        _networkTargetRotation = rotation;
        bool carried = state == BombEntityState.Carried && carrier;
        if (carried)
        {
            _carrier = carrier;
            if (transform.parent != carrier.transform)
            {
                transform.SetParent(carrier.transform, false);
            }
            transform.localPosition = _carrierOffset;
            transform.localRotation = Quaternion.Euler(_carriedModelEuler);
            ApplyWorldScale(1f);
        }
        else
        {
            _carrier = null;
            if (transform.parent)
            {
                transform.SetParent(null, true);
                transform.position = position;
                transform.rotation = rotation;
            }
            ApplyWorldScale(1f);
        }
        ApplyWorldState(state != BombEntityState.Exploded, false);
        SetArmedLightActive(state == BombEntityState.Planted);
        if (_defuseWires)
        {
            _defuseWires.SetDefuser(state == BombEntityState.Planted ? defuser : null);
        }
    }

    private void UpdateNetworkMirror()
    {
        if (_state == BombEntityState.Carried && _carrier)
        {
            return;
        }
        if (_state == BombEntityState.Exploded)
        {
            return;
        }
        if (_state == BombEntityState.Planted && _fuseRunning)
        {
            _fuseRemaining = Mathf.Max(0f, _fuseRemaining - Time.deltaTime);
            UpdateArmedLight();
        }
        float weight = 1f - Mathf.Exp(-NetworkFollowSpeed * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, _networkTargetPosition, weight);
        transform.rotation = Quaternion.Slerp(transform.rotation, _networkTargetRotation, weight);
    }

    private void OnDisable()
    {
        SetDefuser(null);
        SetArmedLightActive(false);
        UnsubscribeCarrier();
    }

    public bool TryPickUp(PlayerInfo carrier)
    {
        if (_state != BombEntityState.OnGround || !carrier ||
            !GameplaySimulation.SameWorld(this, carrier))
        {
            return false;
        }

        _carrier = carrier;
        _state = BombEntityState.Carried;
        SetArmedLightActive(false);
        ApplyPhysicsState(false);
        transform.SetParent(carrier.transform, false);
        transform.localPosition = _carrierOffset;
        transform.localRotation = Quaternion.Euler(_carriedModelEuler);
        ApplyWorldScale(1f);
        SubscribeCarrier(carrier);
        ApplyWorldState(false, false);
        PickedUp?.Invoke(this, carrier);
        return true;
    }

    public bool TryDrop(Vector3 worldPosition)
    {
        Quaternion facing = _carrier ? _carrier.transform.rotation : Quaternion.identity;
        return TryDrop(WorldDropPlacement.Place(
            worldPosition, facing, _deathDropEuler));
    }

    public bool TryDrop(Vector3 worldPosition, Vector3 impulse)
    {
        Quaternion facing = _carrier ? _carrier.transform.rotation : Quaternion.identity;
        return TryDrop(WorldDropPlacement.Throw(
            worldPosition, facing, Vector3.zero, impulse));
    }

    public bool TryDrop(WorldDropPlacement placement)
    {
        if (_state != BombEntityState.Carried)
        {
            return false;
        }

        PlayerInfo previousCarrier = _carrier;
        UnsubscribeCarrier();
        _carrier = null;
        _state = BombEntityState.OnGround;
        _hasBeenDropped = true;
        SetArmedLightActive(false);
        transform.SetParent(null, true);
        transform.SetPositionAndRotation(placement.Position, placement.Rotation);
        ApplyWorldScale(1f);
        SetLayerRecursively(gameObject, WorldLayer);
        _firstPersonPlantPresentationActive = false;
        ApplyWorldState(true, true);
        ApplyPhysicsState(true);
        _rigidbody.linearVelocity = placement.Velocity;
        Dropped?.Invoke(this, previousCarrier);
        return true;
    }

    public bool TryPlant(PlayerInfo planter, BombSite site, Vector3 worldPosition, float fuseDuration)
    {
        return TryPlant(planter, site, worldPosition, transform.rotation, fuseDuration);
    }

    public bool TryPlant(
        PlayerInfo planter,
        BombSite site,
        Vector3 worldPosition,
        Quaternion worldRotation,
        float fuseDuration)
    {
        if (_state != BombEntityState.Carried || _carrier != planter || !site ||
            !GameplaySimulation.SameWorld(this, planter) || !GameplaySimulation.SameWorld(this, site))
        {
            return false;
        }

        UnsubscribeCarrier();
        _carrier = null;
        _plantedSite = site;
        _state = BombEntityState.Planted;
        _fuseRemaining = Mathf.Max(0.1f, fuseDuration);
        _fuseRunning = true;
        _lightPulsePhase = MinimumPulsePhase;
        transform.SetParent(null, true);
        transform.SetPositionAndRotation(worldPosition, worldRotation);
        ApplyWorldScale(1f);
        SetLayerRecursively(gameObject, WorldLayer);
        _firstPersonPlantPresentationActive = false;
        ApplyPhysicsState(false);
        ApplyWorldState(true, true);
        SetArmedLightActive(true);
        Planted?.Invoke(this, site);
        FuseChanged?.Invoke(this, _fuseRemaining);
        return true;
    }

    public bool TryDefuse(PlayerInfo defuser)
    {
        if (_state != BombEntityState.Planted || !defuser || !GameplaySimulation.SameWorld(this, defuser))
        {
            return false;
        }

        _fuseRunning = false;
        _state = BombEntityState.Defused;
        SetArmedLightActive(false);
        Defused?.Invoke(this, defuser);
        return true;
    }

    public bool TryExplode()
    {
        if (_state != BombEntityState.Planted)
        {
            return false;
        }

        _fuseRunning = false;
        _fuseRemaining = 0f;
        _state = BombEntityState.Exploded;
        SetArmedLightActive(false);
        Exploded?.Invoke(this);
        return true;
    }

    public void PauseFuse(bool paused)
    {
        _fuseRunning = _state == BombEntityState.Planted && !paused;
        SetArmedLightActive(_fuseRunning);
    }

    public void ConfigureArmedLight(Light armedLight)
    {
        _armedLight = armedLight;
        SetArmedLightActive(false);
    }

    public void ConfigurePickupRadius(float radius)
    {
        _pickupRadius = Mathf.Max(0.1f, radius);
    }

    internal void SetRules(BombRules rules)
    {
        _rules = rules && GameplaySimulation.SameWorld(this, rules) ? rules : null;
    }

    public void CaptureSimulationState(MatchReplayBombBootstrap state, GameplaySimulationContext context)
    {
        state.State = _state;
        state.CarrierObjectId = _carrier ? context.GetObjectId(_carrier.gameObject) : string.Empty;
        state.SiteObjectId = _plantedSite ? context.GetObjectId(_plantedSite.gameObject) : string.Empty;
        state.Position = transform.position;
        state.Rotation = transform.rotation;
        state.WorldScale = transform.lossyScale;
        state.Velocity = _rigidbody && !_rigidbody.isKinematic ? _rigidbody.linearVelocity : Vector3.zero;
        state.AngularVelocity = _rigidbody && !_rigidbody.isKinematic ? _rigidbody.angularVelocity : Vector3.zero;
        state.FuseRemaining = _fuseRemaining;
        state.LightPulsePhase = _lightPulsePhase;
        state.FuseRunning = _fuseRunning;
        state.HasBeenDropped = _hasBeenDropped;
    }

    public void InitializeSimulationState(MatchReplayBombBootstrap state, GameplaySimulationContext context)
    {
        UnsubscribeCarrier();
        _state = state.State;
        _fuseRemaining = state.FuseRemaining;
        _lightPulsePhase = state.LightPulsePhase;
        _fuseRunning = state.FuseRunning;
        _hasBeenDropped = state.HasBeenDropped;
        GameObject carrier = context.ResolveObject(state.CarrierObjectId);
        _carrier = carrier ? carrier.GetComponent<PlayerInfo>() : null;
        GameObject site = context.ResolveObject(state.SiteObjectId);
        _plantedSite = site ? site.GetComponent<BombSite>() : null;
        transform.SetParent(null, true);
        transform.SetPositionAndRotation(state.Position, state.Rotation);
        _defaultWorldScale = state.WorldScale;
        transform.localScale = state.WorldScale;
        _firstPersonPlantPresentationActive = false;
        bool carried = _state == BombEntityState.Carried && _carrier;
        ApplyPhysicsState(_state == BombEntityState.OnGround);
        if (carried)
        {
            transform.SetParent(_carrier.transform, true);
            SubscribeCarrier(_carrier);
        }
        if (_rigidbody && !_rigidbody.isKinematic)
        {
            _rigidbody.linearVelocity = state.Velocity;
            _rigidbody.angularVelocity = state.AngularVelocity;
        }
        ApplyWorldState(true, !carried);
        SetLayerRecursively(gameObject, WorldLayer);
        SetArmedLightActive(_state == BombEntityState.Planted && _fuseRunning);
    }

    public void SetDefuser(PlayerInfo defuser)
    {
        if (_defuseWires)
        {
            _defuseWires.SetDefuser(defuser);
        }
    }

    public bool BeginFirstPersonPlantPresentation(
        Transform cameraTransform,
        Vector3 targetPosition,
        Vector3 targetEuler,
        Vector3 enterOffset,
        float presentationSpeed)
    {
        if (_state != BombEntityState.Carried || !_carrier || !cameraTransform)
        {
            return false;
        }

        _firstPersonPlantPresentationActive = false;
        ApplyPhysicsState(false);
        _plantPresentationTargetPosition = targetPosition;
        _plantPresentationTargetRotation = Quaternion.Euler(targetEuler);
        _plantPresentationSpeed = Mathf.Max(0.01f, presentationSpeed);
        Vector3 startPosition = targetPosition + enterOffset;
        Quaternion startRotation = _plantPresentationTargetRotation *
            Quaternion.Euler(12f, 0f, 0f);
        transform.SetParent(cameraTransform, false);
        transform.SetLocalPositionAndRotation(startPosition, startRotation);
        ApplyWorldScale(1f);
        SetLayerRecursively(gameObject, WorldLayer);
        ApplyWorldState(true, false);
        _firstPersonPlantPresentationActive = true;
        return true;
    }

    public bool BeginFirstPersonCarryPresentation(
        Transform cameraTransform,
        Vector3 localPosition,
        Vector3 localEuler)
    {
        if (_state != BombEntityState.Carried || !_carrier || !cameraTransform)
        {
            return false;
        }

        ApplyPhysicsState(false);
        _plantPresentationTargetPosition = localPosition;
        _plantPresentationTargetRotation = Quaternion.Euler(localEuler);
        _plantPresentationSpeed = 1000f;
        transform.SetParent(cameraTransform, false);
        transform.SetLocalPositionAndRotation(
            _plantPresentationTargetPosition,
            _plantPresentationTargetRotation);
        ApplyWorldScale(1f);
        SetLayerRecursively(gameObject, WorldLayer);
        ApplyWorldState(true, false);
        _firstPersonPlantPresentationActive = true;
        return true;
    }

    public bool BeginThirdPersonCarryPresentation(
        Transform anchor,
        Vector3 localPosition,
        Vector3 localEuler,
        float presentationScale)
    {
        if (_state != BombEntityState.Carried || !_carrier || !anchor)
        {
            return false;
        }

        _firstPersonPlantPresentationActive = false;
        ApplyPhysicsState(false);
        transform.SetParent(anchor, false);
        transform.SetLocalPositionAndRotation(
            localPosition,
            Quaternion.Euler(localEuler));
        ApplyWorldScale(Mathf.Max(0.01f, presentationScale));
        SetLayerRecursively(gameObject, ThirdPersonLayer);
        ApplyWorldState(true, false);
        return true;
    }

    public void CancelFirstPersonPlantPresentation()
    {
        if (_state != BombEntityState.Carried)
        {
            _firstPersonPlantPresentationActive = false;
            return;
        }

        _firstPersonPlantPresentationActive = false;
        SetLayerRecursively(gameObject, WorldLayer);
        transform.SetParent(_carrier ? _carrier.transform : null, false);
        transform.localPosition = _carrierOffset;
        transform.localRotation = Quaternion.Euler(_carriedModelEuler);
        ApplyWorldScale(1f);
        ApplyWorldState(false, false);
    }

    public void CancelCarryPresentation()
    {
        CancelFirstPersonPlantPresentation();
    }

    public void RefreshPresentationVisibility()
    {
        if (_state == BombEntityState.Carried || _state == BombEntityState.Planted)
        {
            ApplyWorldState(true, _state == BombEntityState.Planted);
        }
    }

    private void SubscribeCarrier(PlayerInfo carrier)
    {
        _carrierHealth = carrier.GetComponent<CharacterHealth>();
        if (_carrierHealth)
        {
            _carrierHealth.Died += HandleCarrierDied;
        }
    }

    private void UnsubscribeCarrier()
    {
        if (_carrierHealth)
        {
            _carrierHealth.Died -= HandleCarrierDied;
        }
        _carrierHealth = null;
    }

    private void HandleCarrierDied()
    {
        Vector3 dropPosition = _carrier ? _carrier.transform.position : transform.position;
        Quaternion facing = _carrier ? _carrier.transform.rotation : Quaternion.identity;
        TryDrop(WorldDropPlacement.Place(dropPosition, facing, _deathDropEuler));
    }

    private void UpdateArmedLight()
    {
        if (!_armedLight)
        {
            return;
        }

        float frequency = _normalPulseFrequency;
        if (_fuseRemaining <= 10f)
        {
            float urgency = 1f - Mathf.Clamp01(_fuseRemaining / 10f);
            frequency = Mathf.Lerp(
                _normalPulseFrequency,
                _urgentPulseFrequency,
                urgency * urgency);
        }

        _lightPulsePhase += GameplaySimulation.DeltaTime(this) * frequency * Mathf.PI * 2f;
        float pulse = (Mathf.Sin(_lightPulsePhase) + 1f) * 0.5f;
        _armedLight.intensity = Mathf.Lerp(
            _minimumLightIntensity,
            _maximumLightIntensity,
            pulse);
    }

    private void UpdateFirstPersonPlantPresentation()
    {
        if (!_firstPersonPlantPresentationActive ||
            _state != BombEntityState.Carried)
        {
            return;
        }

        float weight = 1f - Mathf.Exp(-_plantPresentationSpeed * GameplaySimulation.DeltaTime(this));
        transform.localPosition = Vector3.Lerp(
            transform.localPosition,
            _plantPresentationTargetPosition,
            weight);
        transform.localRotation = Quaternion.Slerp(
            transform.localRotation,
            _plantPresentationTargetRotation,
            weight);
    }

    private void SetArmedLightActive(bool active)
    {
        if (!_armedLight)
        {
            return;
        }

        _armedLight.enabled = active;
        _armedLight.intensity = active
            ? _minimumLightIntensity
            : 0f;
        if (!active)
        {
            _lightPulsePhase = MinimumPulsePhase;
        }
    }

    private void ApplyWorldState(bool rendererVisible, bool colliderVisible)
    {
        ApplyRendererState(rendererVisible);

        _colliders = GetComponentsInChildren<Collider>(true);
        if (_colliders != null)
        {
            for (int i = 0; i < _colliders.Length; i++)
            {
                _colliders[i].enabled = colliderVisible;
            }
        }
    }

    private void ApplyRendererState(bool rendererVisible)
    {
        bool visible = rendererVisible && !_localHidden;
        _renderers = GetComponentsInChildren<Renderer>(true);
        if (_renderers == null)
        {
            return;
        }
        for (int i = 0; i < _renderers.Length; i++)
        {
            if (_renderers[i] is LineRenderer)
            {
                continue;
            }
            _renderers[i].enabled = visible;
            _renderers[i].forceRenderingOff = !visible;
        }
    }

    private void ConfigureRigidbody()
    {
        if (!_rigidbody)
        {
            return;
        }

        _rigidbody.mass = 2.5f;
        _rigidbody.linearDamping = 0.05f;
        _rigidbody.angularDamping = 0.5f;
        _rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
        _rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
    }

    private void ApplyPhysicsState(bool dynamic)
    {
        if (!_rigidbody)
        {
            return;
        }

        if (dynamic)
        {
            _rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
            _rigidbody.isKinematic = false;
            _rigidbody.useGravity = true;
            _rigidbody.linearVelocity = Vector3.zero;
            _rigidbody.angularVelocity = Vector3.zero;
            return;
        }

        if (!_rigidbody.isKinematic)
        {
            _rigidbody.linearVelocity = Vector3.zero;
            _rigidbody.angularVelocity = Vector3.zero;
        }
        _rigidbody.interpolation = RigidbodyInterpolation.None;
        _rigidbody.useGravity = false;
        _rigidbody.isKinematic = true;
    }

    private void ApplyWorldScale(float multiplier)
    {
        Vector3 targetScale = _defaultWorldScale * multiplier;
        Transform parent = transform.parent;
        if (!parent)
        {
            transform.localScale = targetScale;
            return;
        }

        Vector3 parentScale = parent.lossyScale;
        transform.localScale = new Vector3(
            DivideScale(targetScale.x, parentScale.x),
            DivideScale(targetScale.y, parentScale.y),
            DivideScale(targetScale.z, parentScale.z));
    }

    private static float DivideScale(float target, float parentScale)
    {
        return Mathf.Abs(parentScale) > 0.00001f
            ? target / parentScale
            : target;
    }

    private static void SetLayerRecursively(GameObject root, int layer)
    {
        root.layer = layer;
        Transform rootTransform = root.transform;
        for (int i = 0; i < rootTransform.childCount; i++)
        {
            SetLayerRecursively(rootTransform.GetChild(i).gameObject, layer);
        }
    }

    private void OnValidate()
    {
        _pickupRadius = Mathf.Max(0.1f, _pickupRadius);
        _minimumLightIntensity = Mathf.Max(0f, _minimumLightIntensity);
        _maximumLightIntensity = Mathf.Max(
            _minimumLightIntensity,
            _maximumLightIntensity);
        _normalPulseFrequency = Mathf.Max(0.01f, _normalPulseFrequency);
        _urgentPulseFrequency = Mathf.Max(
            _normalPulseFrequency,
            _urgentPulseFrequency);
    }
}
