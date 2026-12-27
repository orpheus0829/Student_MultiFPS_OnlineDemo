using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

[DefaultExecutionOrder(500)]
[DisallowMultipleComponent]
public sealed class PlayerThrowableAnimationCtrl : MonoBehaviour
{
    public const string LayerName = "ThrowableUpperBody";
    public const string StateName = "ThrowableUpperBody.Close";
    public const string DefaultSettingsResourceId = "weapon.throwable.animation.data";

    private PlayerGloveSkinCtrl _glove;
    private SkinnedMeshRenderer _rigGlove;
    private PlayerAnimationCtrl _animation;
    private PlayerWeaponViewCtrl _weaponView;
    private FirstPersonCameraCtrl _camera;
    private PlayerViewEndpoint _viewEndpoint;
    private PlayerCharacterModelCtrl _models;
    private PlayerControlAuthorityCtrl _authority;
    private ThrowableAnimationSO _settings;
    private ThrowableWeaponDefinitionSO _definition;
    private GameObject _rig;
    private Animator _rigAnimator;
    private Transform _firstHand;
    private Transform _thirdHand;
    private Vector3 _firstPalm;
    private Vector3 _thirdPalm;
    private GameObject _firstHeld;
    private GameObject _thirdHeld;
    private GameObject _projectile;
    private Transform _normalRoot;
    private Vector3 _normalPosition;
    private Animator _body;
    private int _layer = -1;
    private PlayableGraph _graph;
    private AnimationClipPlayable _clip;
    private float _elapsed;
    private bool _active;
    private bool _released;
    private Renderer[] _rigRenderers;
    private Renderer[] _firstHeldRenderers;
    private Renderer[] _thirdHeldRenderers;
    private GameObject _rigPrefabSource;
    private Animator _clipAnimator;
    private AnimationClip _clipSource;
    private string _firstHeldKey;
    private string _thirdHeldKey;
    private bool _restoreWeaponModelsVisible = true;
    private bool _restoreArmsVisible = true;

    private Camera ViewCamera
    {
        get
        {
            if (_camera && _camera.ViewCamera) return _camera.ViewCamera;
            if (_viewEndpoint && _viewEndpoint.ViewCamera) return _viewEndpoint.ViewCamera;
            return GameplaySimulation.IsReplay(this) ? null : PlayerViewEndpoint.ActiveViewCamera;
        }
    }

    private bool IsThirdPersonView
    {
        get
        {
            if (_viewEndpoint) return _viewEndpoint.IsThirdPerson;
            return _camera && _camera.IsThirdPerson;
        }
    }

    private bool FirstPersonPresentation
    {
        get
        {
            return !IsThirdPersonView && (!_authority || _authority.IsLocallyControlled);
        }
    }
    public bool IsActive { get { return _active; } }
    public bool HasReleased { get { return _released; } }

    private void Awake()
    {
        TryGetComponent(out _glove);
        TryGetComponent(out _animation);
        TryGetComponent(out _weaponView);
        TryGetComponent(out _models);
        _camera = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        TryGetComponent(out _viewEndpoint);
        TryGetComponent(out _authority);
    }

    private void OnEnable()
    {
        if (_glove)
        {
            _glove.SkinApplied += RefreshGlove;
        }
    }

    private void LateUpdate()
    {
        if (!_active)
        {
            return;
        }
        ApplyPose();
    }

    private void OnDisable()
    {
        if (_glove)
        {
            _glove.SkinApplied -= RefreshGlove;
        }
        Finish();
    }

    public bool Begin(ThrowableAnimationSO settings, AnimationClip clip, GameObject rigPrefab,
        ThrowableWeaponDefinitionSO definition, GameObject projectile)
    {
        if (_active || !_animation || !settings || !clip || !rigPrefab || !projectile)
        {
            return false;
        }
        bool firstPerson = FirstPersonPresentation;
        Camera viewCamera = firstPerson ? ViewCamera : null;
        if (firstPerson && !viewCamera)
        {
            return false;
        }
        _settings = settings;
        _definition = definition;
        _projectile = projectile;
        _released = false;
        _elapsed = 0f;
        if (_weaponView)
        {
            _restoreWeaponModelsVisible = _weaponView.WeaponModelsVisible;
            _restoreArmsVisible = _weaponView.FirstPersonArmsVisible;
        }
        _normalRoot = firstPerson && _animation.FirstPersonView
            ? _animation.FirstPersonView.transform : null;
        _normalPosition = _normalRoot ? _normalRoot.localPosition : Vector3.zero;
        _body = _models ? _models.CurrentBodyAnimator : _animation.ThirdPersonView.CharacterAnimator;
        _layer = _body ? _body.GetLayerIndex(LayerName) : -1;
        if (firstPerson)
        {
            if (_rig && _rigPrefabSource != rigPrefab)
            {
                Destroy(_rig);
                _rig = null;
                _rigPrefabSource = null;
                _rigGlove = null;
                _clipAnimator = null;
            }
            if (!_rig)
            {
                _rig = Instantiate(rigPrefab, viewCamera.transform, false);
                _rigPrefabSource = rigPrefab;
                GameplaySimulation.RegisterPresentation(this, _rig);
                _rigAnimator = _rig.GetComponent<Animator>();
                _firstHand = FindBone(_rig.transform, "hand_l");
                _firstPalm = GetPalm(_firstHand, FindBone(_rig.transform, "index_01_l"), FindBone(_rig.transform, "pinky_01_l"));
                _rigRenderers = _rig.GetComponentsInChildren<Renderer>(true);
                _rigGlove = null;
                SkinnedMeshRenderer currentArms = _models ? _models.GetCurrentArmsRenderer() : null;
                foreach (Renderer renderer in _rigRenderers)
                {
                    if (currentArms && renderer.name == currentArms.name)
                    {
                        _rigGlove = renderer as SkinnedMeshRenderer;
                    }
                }
                _clipAnimator = null;
            }
            else
            {
                if (!_rig.activeSelf) _rig.SetActive(true);
                if (_rig.transform.parent != viewCamera.transform)
                {
                    _rig.transform.SetParent(viewCamera.transform, false);
                }
            }
            _rig.transform.localPosition = settings.ArmsPosition;
            _rig.transform.localRotation = Quaternion.Euler(settings.ArmsRotation);
            RefreshGlove();
        }
        else
        {
            if (_rig && _rig.activeSelf) _rig.SetActive(false);
            _firstHand = null;
            _firstPalm = Vector3.zero;
        }
        _thirdHand = _body && _body.isHuman ? _body.GetBoneTransform(HumanBodyBones.LeftHand) : null;
        _thirdPalm = _thirdHand ? GetPalm(_thirdHand, _body.GetBoneTransform(HumanBodyBones.LeftIndexProximal),
            _body.GetBoneTransform(HumanBodyBones.LeftLittleProximal)) : Vector3.zero;
        string heldKey = _definition ? _definition.ProjectilePrefabResourceId : projectile.name;
        if (firstPerson)
        {
            _firstHeld = EnsureVisual(_firstHeld, ref _firstHeldKey, ref _firstHeldRenderers, heldKey,
                projectile, "第一人称手持投掷物");
        }
        if (_thirdHand)
        {
            _thirdHeld = EnsureVisual(_thirdHeld, ref _thirdHeldKey, ref _thirdHeldRenderers, heldKey,
                projectile, "第三人称手持投掷物");
        }
        projectile.SetActive(false);
        if (firstPerson && (!_graph.IsValid() || _clipAnimator != _rigAnimator || _clipSource != clip))
        {
            if (_graph.IsValid()) _graph.Destroy();
            _graph = PlayableGraph.Create("第一人称投掷");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            _clip = AnimationClipPlayable.Create(_graph, clip);
            _clip.SetSpeed(0d);
            AnimationPlayableOutput output = AnimationPlayableOutput.Create(_graph, "Close", _rigAnimator);
            output.SetSourcePlayable(_clip);
            _graph.Play();
            _clipAnimator = _rigAnimator;
            _clipSource = clip;
        }
        _active = true;
        ApplyPose();
        return true;
    }

    public void SetElapsed(float elapsed)
    {
        _elapsed = elapsed;
        ApplyPose();
    }

    public Pose GetReleasePose()
    {
        bool thirdPerson = !FirstPersonPresentation;
        Transform hand = thirdPerson ? _thirdHand : _firstHand;
        Vector3 palm = thirdPerson ? _thirdPalm : _firstPalm;
        if (!hand || !_definition)
        {
            Camera viewCamera = ViewCamera;
            Transform fallback = viewCamera ? viewCamera.transform : transform;
            return new Pose(fallback.position + fallback.forward * 0.35f, fallback.rotation);
        }
        Vector3 position = thirdPerson ? _definition.ThirdPersonGripPosition : _definition.FirstPersonGripPosition;
        Vector3 rotation = thirdPerson ? _definition.ThirdPersonGripRotation : _definition.FirstPersonGripRotation;
        return new Pose(hand.TransformPoint(palm) + hand.rotation * position,
            hand.rotation * Quaternion.Euler(rotation));
    }

    public Pose GetReleasePoseAt(float elapsed)
    {
        if (!_active)
        {
            return GetReleasePose();
        }

        float previousElapsed = _elapsed;
        SetElapsed(elapsed);
        Pose pose = GetReleasePose();
        SetElapsed(previousElapsed);
        return pose;
    }
    public void MarkReleased()
    {
        _released = true;
        if (_firstHeld)
        {
            _firstHeld.SetActive(false);
        }
        if (_thirdHeld)
        {
            _thirdHeld.SetActive(false);
        }
    }

    public void Finish()
    {
        if (!_active)
        {
            return;
        }
        _active = false;
        if (_body && _layer >= 0)
        {
            _body.SetLayerWeight(_layer, 0f);
        }
        if (_normalRoot)
        {
            _normalRoot.localPosition = _normalPosition;
        }
        if (_weaponView)
        {
            _weaponView.SetFirstPersonArmsVisible(_restoreArmsVisible);
            _weaponView.SetWeaponModelsVisible(_restoreWeaponModelsVisible);
        }
        if (_rig) _rig.SetActive(false);
        if (_firstHeld) _firstHeld.SetActive(false);
        if (_thirdHeld) _thirdHeld.SetActive(false);
        _projectile = null;
    }

    private void OnDestroy()
    {
        if (_graph.IsValid())
        {
            _graph.Destroy();
        }
        if (_rig)
        {
            Destroy(_rig);
            _rig = null;
        }
        if (_firstHeld)
        {
            Destroy(_firstHeld);
            _firstHeld = null;
        }
        if (_thirdHeld)
        {
            Destroy(_thirdHeld);
            _thirdHeld = null;
        }
    }

    private void RefreshGlove()
    {
        if (_rigGlove && _models)
        {
            _rigGlove.sharedMaterials = _models.GetCurrentArmsRenderer().sharedMaterials;
        }
    }

    private void ApplyPose()
    {
        float time = Mathf.Clamp(_elapsed - _settings.HolsterDuration, 0f, _settings.Duration);
        bool throwing = _elapsed >= _settings.HolsterDuration &&
            _elapsed < _settings.HolsterDuration + _settings.Duration;
        float lowering = Mathf.Clamp01(_elapsed / _settings.HolsterDuration);
        bool firstPerson = FirstPersonPresentation;

        if (_normalRoot)
        {
            _normalRoot.localPosition = _normalPosition + Vector3.down * (0.35f * lowering);
        }
        if (_weaponView)
        {
            _weaponView.SetFirstPersonArmsVisible(throwing ? false : _restoreArmsVisible);
            _weaponView.SetWeaponModelsVisible(throwing ? false : _restoreWeaponModelsVisible);
        }
        if (_graph.IsValid() && _clip.IsValid())
        {
            _clip.SetTime(time);
            _graph.Evaluate(0f);
        }
        if (_body && _layer >= 0)
        {
            float blendIn = Mathf.Clamp01((time + 0.06f) / 0.06f);
            float blendOut = Mathf.Clamp01((_settings.Duration - time) / 0.09f);
            _body.SetLayerWeight(_layer, throwing ? Mathf.Min(blendIn, blendOut) : 0f);
            _body.Play(StateName, _layer, time / Mathf.Max(0.001f, _settings.Duration));
        }
        SetVisible(_rigRenderers, throwing && firstPerson && _rig);
        if (_released)
        {
            return;
        }
        if (firstPerson)
        {
            if (_firstHeld)
            {
                Attach(_firstHeld.transform, _firstHand, _firstPalm, _definition.FirstPersonGripPosition,
                    _definition.FirstPersonGripRotation);
            }
        }
        else if (_thirdHeld)
        {
            Attach(_thirdHeld.transform, _thirdHand, _thirdPalm, _definition.ThirdPersonGripPosition,
                _definition.ThirdPersonGripRotation);
        }
        SetVisible(_firstHeldRenderers, throwing && firstPerson);
        SetVisible(_thirdHeldRenderers, throwing && !firstPerson);
    }

    private void Attach(Transform visual, Transform hand, Vector3 palm, Vector3 position, Vector3 rotation)
    {
        if (!hand)
        {
            return;
        }
        visual.SetPositionAndRotation(hand.TransformPoint(palm) + hand.rotation * position,
            hand.rotation * Quaternion.Euler(rotation));
        visual.localScale = Vector3.one * _definition.ModelScale;
    }

    private static Vector3 GetPalm(Transform hand, Transform index, Transform little)
    {
        if (!hand || !index || !little)
        {
            return Vector3.zero;
        }
        return hand.InverseTransformPoint((hand.position + index.position + little.position) / 3f);
    }

    private static Transform FindBone(Transform root, string boneName)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == boneName)
            {
                return child;
            }
        }
        return null;
    }

    private GameObject EnsureVisual(GameObject visual, ref string key, ref Renderer[] renderers,
        string heldKey, GameObject projectile, string visualName)
    {
        if (visual && key == heldKey)
        {
            if (!visual.activeSelf) visual.SetActive(true);
            return visual;
        }
        if (visual)
        {
            Destroy(visual);
        }
        GameObject created = CreateVisual(projectile, visualName);
        key = heldKey;
        renderers = created.GetComponentsInChildren<Renderer>(true);
        return created;
    }

    private GameObject CreateVisual(GameObject prefab, string visualName)
    {
        GameObject visual = Instantiate(prefab);
        visual.name = visualName;
        foreach (MonoBehaviour script in visual.GetComponentsInChildren<MonoBehaviour>(true))
        {
            script.enabled = false;
        }
        foreach (Rigidbody body in visual.GetComponentsInChildren<Rigidbody>(true))
        {
            body.isKinematic = true;
            body.detectCollisions = false;
        }
        foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true))
        {
            collider.enabled = false;
        }
        visual.SetActive(true);
        GameplaySimulation.RegisterPresentation(this, visual);
        return visual;
    }

    private static void SetVisible(Renderer[] renderers, bool visible)
    {
        if (renderers == null)
        {
            return;
        }
        foreach (Renderer renderer in renderers)
        {
            if (renderer)
            {
                renderer.enabled = visible;
            }
        }
    }
}


