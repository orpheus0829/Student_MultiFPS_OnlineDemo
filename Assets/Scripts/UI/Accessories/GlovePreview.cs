using System;
using System.Threading.Tasks;
using KINEMATION.KAnimationCore.Runtime.Core;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[DefaultExecutionOrder(1700)]
public sealed class GlovePreview : MonoBehaviour
{
    [Header("独立第一人称展示")]
    [SerializeField] private RawImage _image;
    [SerializeField] private AccessoryPreviewStage _stage;
    [SerializeField] private Camera _camera;
    [SerializeField] private Transform _rig;
    [SerializeField] private Animator _arms;
    [SerializeField] private Transform _weaponRoot;
    [SerializeField] private SkinnedMeshRenderer _gloves;
    [SerializeField] private Transform[] _leftArm;
    [SerializeField] private Transform[] _rightArm;
    [SerializeField, Range(-1f, 1f)] private float _horizontalOffset = 0.28f;

    private ResourceScope _weaponResources;
    private ResourceScope _skinResources;
    private GameObject _weapon;
    private Animator _weaponAnimator;
    private WeaponDefinitionSO _definition;
    private WeaponActionSetSO _actions;
    private WeaponActionDefinition _action;
    private Transform _loadingRoot;
    private RenderTexture _texture;
    private Vector3 _restPosition;
    private Quaternion _restRotation;
    private Vector3 _cameraRestPosition;
    private Quaternion _cameraRestRotation;
    private Vector3 _cameraRecoilPosition;
    private Vector3 _cameraRecoilRotation;
    private Vector3 _cameraRecoilStartPosition;
    private Vector3 _cameraRecoilStartRotation;
    private Vector3 _cameraRecoilTargetPosition;
    private Vector3 _cameraRecoilTargetRotation;
    private float _cameraRecoilElapsed;
    private float _cameraKickDuration;
    private float _cameraReturnDuration;
    private bool _cameraRecoilActive;
    private bool _cameraReturning;
    private Vector3 _weaponRecoilPosition;
    private Vector3 _weaponRecoilRotation;
    private Vector3 _weaponRecoilPositionVelocity;
    private Vector3 _weaponRecoilRotationVelocity;
    private float _elapsed;
    private int _remainingRounds;
    private int _reloadRounds;
    private bool _firing;
    private bool _reloading;
    private int _weaponVersion;
    private int _skinVersion;
    private string _skinResourceId;
    private KTransform _defaultRightHandPose;
    private bool _hasRightHandWeight;
    private GameObject _muzzleFlash;
    private ParticleSystem[] _muzzleParticles = Array.Empty<ParticleSystem>();

    public bool IsReady { get { return _weapon && _actions && _arms; } }
    public bool IsFiring { get { return _firing; } }
    public int ShotsFired { get; private set; }
    public WeaponActionType CurrentAction { get { return _action == null ? WeaponActionType.None : _action.ActionType; } }
    public Transform WeaponRoot { get { return _weapon ? _weapon.transform : null; } }
    public string SkinResourceId { get { return _skinResourceId; } }

    private void Awake()
    {
        _restPosition = _rig.localPosition;
        _restRotation = _rig.localRotation;
        _cameraRestPosition = _camera.transform.localPosition;
        _cameraRestRotation = _camera.transform.localRotation;
        _loadingRoot = new GameObject("预览加载暂存").transform;
        _loadingRoot.SetParent(_stage.transform, false);
        _loadingRoot.gameObject.SetActive(false);
        _camera.enabled = false;
        _arms.enabled = false;
        _stage.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (!IsReady || !_stage.gameObject.activeSelf)
        {
            return;
        }
        float delta = Time.unscaledDeltaTime;
        _elapsed += delta;
        if (_firing)
        {
            float interval = GetShotInterval();
            while (_elapsed >= interval && _firing)
            {
                _elapsed -= interval;
                if (_remainingRounds > 0)
                {
                    FireRound();
                }
                else
                {
                    StopAction();
                }
            }
        }
        else if (_action != null && _elapsed >= _action.Duration)
        {
            AdvanceAction();
        }
        _arms.Update(delta);
        ApplyWeaponPose();
        if (_weaponAnimator)
        {
            _weaponAnimator.Update(delta);
        }
        _weaponRecoilPosition = Vector3.SmoothDamp(
            _weaponRecoilPosition, Vector3.zero, ref _weaponRecoilPositionVelocity,
            0.11f, Mathf.Infinity, delta);
        _weaponRecoilRotation = Vector3.SmoothDamp(
            _weaponRecoilRotation, Vector3.zero, ref _weaponRecoilRotationVelocity,
            0.14f, Mathf.Infinity, delta);
        _rig.localPosition = _restPosition + _weaponRecoilPosition;
        _rig.localRotation = _restRotation * Quaternion.Euler(_weaponRecoilRotation);
        EvaluateCameraRecoil(delta);
        RefreshTexture();
    }

    private void OnDisable()
    {
        ClearPreview();
    }

    private void OnDestroy()
    {
        ClearPreview();
        if (_stage)
        {
            Destroy(_stage.gameObject);
        }
    }

    public async Task<bool> ShowWeaponAsync(WeaponDefinitionSO definition)
    {
        ClearWeapon();
        if (!this || !isActiveAndEnabled || !definition)
        {
            return false;
        }
        int version = _weaponVersion;
        ResourceScope resources = new ResourceScope(ResourceMgr.instance);
        _weaponResources = resources;
        try
        {
            _stage.Prepare();
            _stage.gameObject.SetActive(true);
            Task<GameObject> weaponTask = resources.InstantiateAsync(definition.Resources.FirstPersonPrefabResourceId, _loadingRoot);
            Task<RuntimeAnimatorController> controllerTask = resources.LoadAsync<RuntimeAnimatorController>(definition.Animation.CharacterAnimatorControllerResourceId);
            Task<WeaponActionSetSO> actionsTask = resources.LoadAsync<WeaponActionSetSO>(definition.ActionSetResourceId);
            Task<GameObject> flashTask = string.IsNullOrWhiteSpace(definition.Effects.MuzzleFlashResourceId)
                ? Task.FromResult<GameObject>(null)
                : resources.InstantiateAsync(definition.Effects.MuzzleFlashResourceId, _loadingRoot);
            await Task.WhenAll(weaponTask, controllerTask, actionsTask, flashTask);
            if (!this || resources.IsDisposed || version != _weaponVersion)
            {
                return false;
            }
            if (!weaponTask.Result || !controllerTask.Result || !actionsTask.Result)
            {
                throw new InvalidOperationException("第一人称武器、动画或动作数据无法加载。");
            }
            _weapon = weaponTask.Result;
            PrepareWeapon(_weapon);
            _weapon.transform.SetParent(_weaponRoot, false);
            _weapon.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            _weaponAnimator = _weapon.GetComponentInChildren<Animator>(true);
            _arms.runtimeAnimatorController = controllerTask.Result;
            PrepareAnimator(_arms);
            PrepareAnimator(_weaponAnimator);
            _definition = definition;
            _actions = actionsTask.Result;
            PrepareMuzzleFlash(flashTask.Result);
            _weapon.SetActive(true);
            ResetAnimator(_arms);
            AnimationClip idle = WeaponAnimationClipResolver.GetFirstPersonIdle(_arms.runtimeAnimatorController);
            if (idle)
            {
                idle.SampleAnimation(_arms.gameObject, 0f);
            }
            _defaultRightHandPose = new KTransform(_rightArm[2]).GetRelativeTransform(new KTransform(_weaponRoot.parent), false);
            _hasRightHandWeight = false;
            foreach (AnimatorControllerParameter parameter in _arms.parameters)
            {
                _hasRightHandWeight |= parameter.name == "RightHandWeight";
            }
            RefreshTexture();
            _camera.enabled = true;
            PlayAction(WeaponActionType.Equip);
            return true;
        }
        catch
        {
            if (this && version == _weaponVersion)
            {
                ClearWeapon();
            }
            throw;
        }
        finally
        {
            if (!this || version != _weaponVersion)
            {
                resources.Dispose();
            }
        }
    }

    public async Task<bool> ShowSkinAsync(string resourceId, GloveSkinDefinitionSO definition)
    {
        int version = ++_skinVersion;
        ResourceScope resources = new ResourceScope(ResourceMgr.instance);
        try
        {
            Material material = await resources.LoadAsync<Material>(definition.MaterialResourceId);
            if (!this || !isActiveAndEnabled || version != _skinVersion)
            {
                return false;
            }
            if (!material)
            {
                throw new InvalidOperationException("手套材质无法加载。");
            }
            _gloves.sharedMaterial = material;
            _skinResourceId = resourceId;
            _skinResources?.Dispose();
            _skinResources = resources;
            resources = null;
            return true;
        }
        finally
        {
            resources?.Dispose();
        }
    }

    public void PlayAction(WeaponActionType type)
    {
        if (!IsReady)
        {
            return;
        }
        StopAction();
        if (type == WeaponActionType.Fire)
        {
            _firing = true;
            ShotsFired = 0;
            _remainingRounds = Mathf.Max(1, _definition.Ammo.MagazineCapacity);
            FireRound();
            return;
        }
        if ((type == WeaponActionType.Reload || type == WeaponActionType.EmptyReload) &&
            _definition.Ammo.ReloadStyle == WeaponReloadStyle.PerRound)
        {
            _reloading = true;
            _reloadRounds = type == WeaponActionType.EmptyReload ? _definition.Ammo.MagazineCapacity : 1;
            StartAction(_actions.PerRoundStart);
            return;
        }
        if (_actions.TryGetAction(type, out WeaponActionDefinition action))
        {
            StartAction(action);
        }
    }

    public void StopAction()
    {
        _action = null;
        _elapsed = 0f;
        _firing = false;
        _reloading = false;
        _remainingRounds = 0;
        _reloadRounds = 0;
        for (int i = 0; i < _muzzleParticles.Length; i++)
        {
            _muzzleParticles[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        if (_muzzleFlash)
        {
            _muzzleFlash.SetActive(false);
        }
        if (_rig)
        {
            _rig.SetLocalPositionAndRotation(_restPosition, _restRotation);
        }
        _weaponRecoilPosition = Vector3.zero;
        _weaponRecoilRotation = Vector3.zero;
        _weaponRecoilPositionVelocity = Vector3.zero;
        _weaponRecoilRotationVelocity = Vector3.zero;
        ResetAnimator(_arms);
        ResetAnimator(_weaponAnimator);
        ApplyWeaponPose();
    }

    public void ClearPreview()
    {
        ClearWeapon();
        _skinVersion++;
        if (_gloves)
        {
            _gloves.sharedMaterial = null;
        }
        _skinResourceId = null;
        _skinResources?.Dispose();
        _skinResources = null;
        if (_camera)
        {
            _camera.enabled = false;
            _camera.targetTexture = null;
        }
        if (_image)
        {
            _image.texture = null;
        }
        if (_texture)
        {
            _texture.Release();
            Destroy(_texture);
            _texture = null;
        }
        if (_stage)
        {
            _stage.gameObject.SetActive(false);
        }
    }

    private void ClearWeapon()
    {
        _weaponVersion++;
        StopAction();
        if (_weapon)
        {
            _weapon.SetActive(false);
        }
        _weapon = null;
        _muzzleFlash = null;
        _muzzleParticles = Array.Empty<ParticleSystem>();
        _weaponAnimator = null;
        _definition = null;
        _actions = null;
        if (_arms)
        {
            _arms.runtimeAnimatorController = null;
        }
        _weaponResources?.Dispose();
        _weaponResources = null;
        ResetCameraRecoil();
        if (_camera)
        {
            _camera.enabled = false;
        }
    }

    private void StartAction(WeaponActionDefinition action)
    {
        _action = action;
        _elapsed = 0f;
        ResetAnimator(_arms);
        ResetAnimator(_weaponAnimator);
        if (action == null)
        {
            return;
        }
        string state = action.ActionType == WeaponActionType.Equip
            ? "Equip_Override" : action.GetFirstPersonStateName(false);
        PlayState(_arms, state, action.FirstPersonPlaybackSpeed);
        PlayState(_weaponAnimator, state, action.WeaponPlaybackSpeed);
        ApplyWeaponPose();
    }

    private void ApplyWeaponPose()
    {
        if (!_definition || !_weapon)
        {
            return;
        }
        Transform bone = _weaponRoot.parent;
        KTransform weapon = new KTransform(bone);
        KTransform right = new KTransform(_rightArm[2]);
        KTransform left = new KTransform(_leftArm[2]);
        float weight = _hasRightHandWeight ? _arms.GetFloat("RightHandWeight") : 0f;
        weapon = KTransform.Lerp(weapon, right.GetWorldTransform(_defaultRightHandPose, false), weight);
        weapon.rotation *= _definition.Ik.WeaponRotationOffset;
        Vector3 offset = _arms.transform.TransformVector(_definition.Ik.WeaponPositionOffset);
        weapon.position += offset;
        right.position += offset;
        left.position += offset;
        _rightArm[0].position += _arms.transform.TransformVector(_definition.Ik.RightClavicleOffset);
        _leftArm[0].position += _arms.transform.TransformVector(_definition.Ik.LeftClavicleOffset);
        bone.SetPositionAndRotation(weapon.position, weapon.rotation);
        SolveArm(_rightArm, right);
        SolveArm(_leftArm, left);
    }

    private static void SolveArm(Transform[] arm, KTransform target)
    {
        KTwoBoneIkData data = new KTwoBoneIkData
        {
            root = new KTransform(arm[0]),
            mid = new KTransform(arm[1]),
            tip = new KTransform(arm[2]),
            target = target,
            posWeight = 1f,
            rotWeight = 1f
        };
        KTwoBoneIK.Solve(ref data);
        arm[0].rotation = data.root.rotation;
        arm[1].rotation = data.mid.rotation;
        arm[2].rotation = data.tip.rotation;
    }

    private void AdvanceAction()
    {
        if (!_reloading)
        {
            StopAction();
            return;
        }
        if (_action.ActionType == WeaponActionType.PerRoundEnd)
        {
            StopAction();
            return;
        }
        if (_reloadRounds > 0)
        {
            _reloadRounds--;
            StartAction(_actions.PerRoundInsert);
        }
        else
        {
            StartAction(_actions.PerRoundEnd);
        }
    }

    private void FireRound()
    {
        _remainingRounds--;
        ShotsFired++;
        float elapsed = _elapsed;
        StartAction(_actions.Fire);
        _elapsed = elapsed;
        if (_muzzleFlash)
        {
            _muzzleFlash.SetActive(true);
            for (int i = 0; i < _muzzleParticles.Length; i++)
            {
                _muzzleParticles[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                _muzzleParticles[i].Play(false);
            }
        }
        WeaponOriginalRecoilData weaponRecoil = _definition.OriginalRecoil;
        float variation = Mathf.Repeat(ShotsFired * 0.6180339f, 1f);
        float kickback = Mathf.Lerp(weaponRecoil.Kickback.x, weaponRecoil.Kickback.y, variation);
        float kickUp = Mathf.Lerp(weaponRecoil.KickUp.x, weaponRecoil.KickUp.y, variation);
        float kickRight = Mathf.Lerp(weaponRecoil.KickRight.x, weaponRecoil.KickRight.y, variation);
        float pitch = Mathf.Lerp(weaponRecoil.Pitch.x, weaponRecoil.Pitch.y, variation);
        _weaponRecoilPosition += new Vector3(kickRight, kickUp, kickback);
        _weaponRecoilRotation += new Vector3(pitch, 0f, 0f);
        _weaponRecoilPosition = Vector3.ClampMagnitude(_weaponRecoilPosition, 0.12f);
        _weaponRecoilRotation = Vector3.ClampMagnitude(_weaponRecoilRotation, 8f);
        StartCameraRecoil();
    }

    private void StartCameraRecoil()
    {
        WeaponCameraFeedbackData feedback = _definition.CameraFeedback;
        WeaponGameplayRecoilData recoil = _definition.GameplayRecoil;
        float variation = Mathf.Repeat(ShotsFired * 0.6180339f, 1f);
        float pitch = Mathf.Lerp(recoil.VerticalRecoil.x, recoil.VerticalRecoil.y, variation);
        float yaw = Mathf.Lerp(recoil.HorizontalRecoil.x, recoil.HorizontalRecoil.y, variation);
        Vector3 rotation = feedback.CameraKickRotation + new Vector3(-pitch * 0.35f, yaw * 0.3f, -yaw * 0.12f);
        Vector3 position = feedback.CameraKickPosition;
        _cameraRecoilStartPosition = _cameraRecoilPosition;
        _cameraRecoilStartRotation = _cameraRecoilRotation;
        _cameraRecoilTargetPosition = Vector3.ClampMagnitude(_cameraRecoilPosition + position, 0.04f);
        Vector3 target = _cameraRecoilRotation + rotation;
        _cameraRecoilTargetRotation = new Vector3(
            Mathf.Clamp(target.x, -6f, 2f),
            Mathf.Clamp(target.y, -2.5f, 2.5f),
            Mathf.Clamp(target.z, -1.5f, 1.5f));
        _cameraKickDuration = Mathf.Max(0.01f, feedback.CameraKickDuration);
        _cameraReturnDuration = Mathf.Max(0.01f, feedback.CameraReturnDuration);
        _cameraRecoilElapsed = 0f;
        _cameraReturning = false;
        _cameraRecoilActive = true;
    }

    private void EvaluateCameraRecoil(float delta)
    {
        if (_cameraRecoilActive)
        {
            _cameraRecoilElapsed += delta;
            if (!_cameraReturning)
            {
                float progress = Mathf.Clamp01(_cameraRecoilElapsed / _cameraKickDuration);
                float eased = 1f - (1f - progress) * (1f - progress);
                _cameraRecoilPosition = Vector3.Lerp(_cameraRecoilStartPosition, _cameraRecoilTargetPosition, eased);
                _cameraRecoilRotation = Vector3.Lerp(_cameraRecoilStartRotation, _cameraRecoilTargetRotation, eased);
                if (progress >= 1f)
                {
                    _cameraReturning = true;
                    _cameraRecoilElapsed = 0f;
                }
            }
            else
            {
                float progress = Mathf.Clamp01(_cameraRecoilElapsed / _cameraReturnDuration);
                float weight = 1f - Mathf.SmoothStep(0f, 1f, progress);
                _cameraRecoilPosition = _cameraRecoilTargetPosition * weight;
                _cameraRecoilRotation = _cameraRecoilTargetRotation * weight;
                if (progress >= 1f)
                {
                    _cameraRecoilPosition = Vector3.zero;
                    _cameraRecoilRotation = Vector3.zero;
                    _cameraRecoilActive = false;
                }
            }
        }
        _camera.transform.SetLocalPositionAndRotation(
            _cameraRestPosition + _cameraRecoilPosition,
            _cameraRestRotation * Quaternion.Euler(_cameraRecoilRotation));
    }

    private void ResetCameraRecoil()
    {
        _cameraRecoilActive = false;
        _cameraReturning = false;
        _cameraRecoilElapsed = 0f;
        _cameraRecoilPosition = Vector3.zero;
        _cameraRecoilRotation = Vector3.zero;
        if (_camera)
        {
            _camera.transform.SetLocalPositionAndRotation(_cameraRestPosition, _cameraRestRotation);
        }
    }

    private void PrepareMuzzleFlash(GameObject flash)
    {
        if (!flash)
        {
            return;
        }
        Transform muzzle = _weapon.transform.Find(_definition.Ik.MuzzlePointPath);
        if (!muzzle)
        {
            throw new InvalidOperationException("手套预览武器缺少枪口节点。");
        }
        PrepareWeapon(flash);
        flash.transform.SetParent(muzzle, false);
        flash.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        _muzzleFlash = flash;
        _muzzleParticles = flash.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < _muzzleParticles.Length; i++)
        {
            ParticleSystem.MainModule main = _muzzleParticles[i].main;
            main.useUnscaledTime = true;
            main.playOnAwake = false;
            main.stopAction = ParticleSystemStopAction.None;
        }
        flash.SetActive(false);
    }

    private float GetShotInterval()
    {
        WeaponFireData fire = _definition.Fire;
        float rpm = fire.DefaultMode == WeaponFireMode.Automatic ? fire.AutomaticRpm : fire.SemiAutomaticRpm;
        return Mathf.Max(60f / Mathf.Max(1f, rpm), _actions.Fire.Duration);
    }

    private void RefreshTexture()
    {
        Rect rect = _image.rectTransform.rect;
        float aspect = rect.width > 1f && rect.height > 1f ? rect.width / rect.height : 1.5f;
        int width = aspect >= 1f ? 1536 : Mathf.Max(1, Mathf.RoundToInt(1536 * aspect));
        int height = aspect <= 1f ? 1536 : Mathf.Max(1, Mathf.RoundToInt(1536 / aspect));
        if (!_texture || _texture.width != width || _texture.height != height)
        {
            _camera.targetTexture = null;
            _image.texture = null;
            if (_texture)
            {
                _texture.Release();
                Destroy(_texture);
            }
            _texture = new RenderTexture(width, height, 24) { name = "手套第一人称预览", antiAliasing = 4 };
            _texture.Create();
            _camera.targetTexture = _texture;
            _image.texture = _texture;
        }
        _camera.aspect = aspect;
        Matrix4x4 projection = Matrix4x4.Perspective(_camera.fieldOfView, aspect, _camera.nearClipPlane, _camera.farClipPlane);
        projection.m02 = _horizontalOffset;
        _camera.projectionMatrix = projection;
    }

    private static void PrepareAnimator(Animator animator)
    {
        if (!animator)
        {
            return;
        }
        animator.applyRootMotion = false;
        animator.fireEvents = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.enabled = false;
    }

    private static void ResetAnimator(Animator animator)
    {
        if (!animator || !animator.runtimeAnimatorController || !animator.gameObject.activeInHierarchy)
        {
            return;
        }
        animator.Rebind();
        animator.speed = 1f;
        PlayState(animator, "Idle", 1f);
    }

    private static void PlayState(Animator animator, string state, float speed)
    {
        if (!animator || !animator.runtimeAnimatorController)
        {
            return;
        }
        for (int i = 0; i < animator.layerCount; i++)
        {
            int hash = Animator.StringToHash(animator.GetLayerName(i) + "." + state);
            if (animator.HasState(i, hash))
            {
                animator.speed = speed;
                animator.Play(hash, i, 0f);
                animator.Update(0f);
                return;
            }
        }
    }

    private static void PrepareWeapon(GameObject weapon)
    {
        Transform[] transforms = weapon.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < transforms.Length; i++)
        {
            transforms[i].gameObject.layer = 31;
        }
        MonoBehaviour[] behaviours = weapon.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            behaviours[i].enabled = false;
        }
        Renderer[] renderers = weapon.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].forceRenderingOff = false;
            if (renderers[i] is SkinnedMeshRenderer skinned)
            {
                skinned.updateWhenOffscreen = true;
            }
        }
        Collider[] colliders = weapon.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = false;
        }
        AudioSource[] audio = weapon.GetComponentsInChildren<AudioSource>(true);
        for (int i = 0; i < audio.Length; i++)
        {
            audio[i].Stop();
            audio[i].enabled = false;
        }
        ParticleSystem[] particles = weapon.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particles.Length; i++)
        {
            particles[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
