using UnityEngine;

[DefaultExecutionOrder(-10)]
public sealed class LobbyPlayerAnimationCtrl : MonoBehaviour
{
    [SerializeField] private LobbyPlayerMoveCtrl _moveCtrl;
    [SerializeField] private Animator _animator;
    private static readonly int MoveX = Animator.StringToHash("MoveX");
    private static readonly int MoveY = Animator.StringToHash("MoveY");
    private static readonly int Speed = Animator.StringToHash("Speed");
    private static readonly int Sprinting = Animator.StringToHash("Sprinting");
    private const float MaximumAimPitch = 85f;
    private const float PitchFollowSpeed = 900f;
    private const float PitchBlendSpeed = 8f;
    private bool _wasMoving;
    private bool _wasSprinting;
    private Vector2 _lastMoveDirection;
    private Vector2 _remoteInput;
    private float _remoteSpeed;
    private bool _remoteSprinting;
    private NetLobbyPoseState _remoteState = NetLobbyPoseState.Default;
    private float _idleVariantTimer;
    private float _idleVariantEndTime;
    private PlayerAnimationView _thirdPersonView;
    private PlayerAnimationCtrl _playerAnimation;
    private WeaponActionCtrl _weaponAction;
    private PlayerMoveCtrl _combatMove;
    private Animator _pitchAnimator;
    private Transform _spine;
    private Transform _chest;
    private Transform _upperChest;
    private float _upperBodyPitch;
    private float _upperBodyPitchWeight;

    public Animator CurrentAnimator => _animator;

    public bool RemoteDriven { get; set; }

    public void ApplyRemotePose(Vector2 input, float speed, bool sprinting, NetLobbyPoseState state)
    {
        _remoteInput = Vector2.ClampMagnitude(input, 1f);
        _remoteSpeed = Mathf.Clamp(speed, 0f, 12.75f);
        _remoteSprinting = sprinting;
        _remoteState = state;
    }

    public static void DriveFromVelocity(GameObject avatar, Vector3 velocity)
    {
        DriveFromVelocity(avatar, velocity, NetLobbyPoseState.Default);
    }

    public static void DriveFromVelocity(GameObject avatar, Vector3 velocity, NetLobbyPoseState pose)
    {
        if (!avatar || !avatar.TryGetComponent(out LobbyPlayerAnimationCtrl animation))
        {
            return;
        }
        Vector3 local = avatar.transform.InverseTransformDirection(velocity);
        Vector2 input = new Vector2(local.x, local.z);
        float speed = input.magnitude;
        if (speed > 0.001f)
        {
            input /= speed;
        }
        animation.RemoteDriven = true;
        animation.ApplyRemotePose(Vector2.ClampMagnitude(input, 1f),
            Mathf.Clamp(speed, 0f, 12.75f), speed > 5.5f, pose);
    }

    public static LobbyPlayerAnimationCtrl Attach(GameObject instance)
    {
        if (!instance)
        {
            return null;
        }
        LobbyPlayerAnimationCtrl animation = instance.GetComponent<LobbyPlayerAnimationCtrl>();
        if (!animation)
        {
            animation = instance.AddComponent<LobbyPlayerAnimationCtrl>();
        }
        animation.RemoteDriven = true;
        animation.ResolveReferences();
        Animator body = ResolveBodyAnimator(instance);
        if (body)
        {
            animation.SetAnimator(body);
        }
        animation.EnterRemoteDrive();
        return animation;
    }

    private static Animator ResolveBodyAnimator(GameObject instance)
    {
        PlayerCharacterModelCtrl combatModels = instance.GetComponent<PlayerCharacterModelCtrl>();
        if (combatModels && combatModels.CurrentBodyAnimator)
        {
            return combatModels.CurrentBodyAnimator;
        }
        LobbyCharacterModelCtrl lobbyModels = instance.GetComponent<LobbyCharacterModelCtrl>();
        if (lobbyModels && lobbyModels.CurrentBodyAnimator)
        {
            return lobbyModels.CurrentBodyAnimator;
        }
        return instance.GetComponentInChildren<Animator>(true);
    }

    public void SetAnimator(Animator animator)
    {
        _animator = animator;
        ResolveThirdPersonView();
        _wasMoving = false;
        _wasSprinting = false;
        _lastMoveDirection = Vector2.zero;
        _idleVariantTimer = 0f;
        _idleVariantEndTime = 0f;
    }

    private void Awake()
    {
        ResolveReferences();
    }

    private void ResolveReferences()
    {
        if (!_moveCtrl) TryGetComponent(out _moveCtrl);
        if (!_animator) _animator = GetComponentInChildren<Animator>(true);
        if (!_playerAnimation) TryGetComponent(out _playerAnimation);
        if (!_weaponAction) TryGetComponent(out _weaponAction);
        if (!_combatMove) TryGetComponent(out _combatMove);
        ResolveThirdPersonView();
    }

    private void ResolveThirdPersonView()
    {
        if (_thirdPersonView)
        {
            return;
        }
        PlayerAnimationView[] views = GetComponentsInChildren<PlayerAnimationView>(true);
        for (int i = 0; i < views.Length; i++)
        {
            if (views[i] && views[i].ViewType == PlayerViewType.ThirdPerson)
            {
                _thirdPersonView = views[i];
                return;
            }
        }
    }

    private void EnterRemoteDrive()
    {
        if (!_playerAnimation)
        {
            return;
        }
        _playerAnimation.EnterRemoteDrive();
    }

    private void LateUpdate()
    {
        if (_playerAnimation)
        {
            if (!_playerAnimation.RemoteDriven)
            {
                EnterRemoteDrive();
            }
            if (RemoteDriven)
            {
                _playerAnimation.ApplyRemoteFrame(BuildFrame(), _remoteState.AimPitch, CanApplyRemotePitch());
            }
            return;
        }
        Animator animator = _thirdPersonView ? _thirdPersonView.CharacterAnimator : _animator;
        if (!animator || !animator.enabled)
        {
            return;
        }
        Vector2 input;
        float speed;
        bool isSprinting;
        if (RemoteDriven)
        {
            input = _remoteInput;
            speed = _remoteSpeed;
            isSprinting = _remoteSprinting;
        }
        else
        {
            if (!_moveCtrl)
            {
                return;
            }
            Vector3 localVelocity = _moveCtrl.LocalVelocity;
            input = new Vector2(localVelocity.x, localVelocity.z);
            if (input.sqrMagnitude > 0.0001f)
            {
                input /= Mathf.Max(_moveCtrl.Speed, 0.001f);
            }
            input = Vector2.ClampMagnitude(input, 1f);
            speed = _moveCtrl.Speed;
            isSprinting = _moveCtrl.IsSprinting;
        }
        if (_thirdPersonView)
        {
            _thirdPersonView.ApplyFrame(BuildFrame());
            RefreshUpperBodyPitch(animator, Time.deltaTime);
            return;
        }
        bool isMoving = speed > 0.15f && input.sqrMagnitude > 0.01f;
        animator.SetFloat(MoveX, input.x, 0.12f, Time.deltaTime);
        animator.SetFloat(MoveY, input.y, 0.12f, Time.deltaTime);
        animator.SetFloat(Speed, speed, 0.12f, Time.deltaTime);
        animator.SetBool(Sprinting, isSprinting);

        if (isMoving && !_wasMoving)
        {
            CrossFadeMotion(isSprinting ? "RunStart" : "WalkStart");
        }
        else if (isMoving && isSprinting != _wasSprinting)
        {
            CrossFadeMotion(isSprinting ? "RunStart" : "WalkStart");
        }
        else if (!isMoving && _wasMoving)
        {
            CrossFadeMotion(_wasSprinting ? "RunStop" : "WalkStop");
        }
        else if (isMoving && _lastMoveDirection.sqrMagnitude > 0.01f &&
                 Vector2.Dot(_lastMoveDirection.normalized, input.normalized) < 0.35f)
        {
            CrossFadeMotion(isSprinting ? "RunPivot" : "WalkPivot");
        }

        if (!isMoving)
        {
            UpdateIdleVariant();
        }
        else
        {
            _idleVariantTimer = 0f;
            _idleVariantEndTime = 0f;
        }

        _wasMoving = isMoving;
        _wasSprinting = isSprinting;
        if (input.sqrMagnitude > 0.01f) _lastMoveDirection = input;
        RefreshUpperBodyPitch(animator, Time.deltaTime);
    }

    private void RefreshUpperBodyPitch(Animator animator, float deltaTime)
    {
        if (!animator)
        {
            return;
        }
        if (animator != _pitchAnimator)
        {
            _pitchAnimator = animator;
            _spine = null;
            _chest = null;
            _upperChest = null;
            _upperBodyPitch = 0f;
            _upperBodyPitchWeight = 0f;
            if (animator.isHuman)
            {
                _spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                _chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                _upperChest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
            }
        }
        if (!_pitchAnimator.isHuman || !animator.enabled)
        {
            return;
        }
        bool canApply = RemoteDriven && CanApplyRemotePitch();
        float targetPitch = Mathf.Clamp(_remoteState.AimPitch, -MaximumAimPitch, MaximumAimPitch);
        _upperBodyPitchWeight = Mathf.MoveTowards(_upperBodyPitchWeight,
            canApply ? 1f : 0f, PitchBlendSpeed * deltaTime);
        if (_upperBodyPitchWeight <= 0f)
        {
            _upperBodyPitch = 0f;
            return;
        }
        _upperBodyPitch = Mathf.MoveTowardsAngle(_upperBodyPitch, targetPitch,
            PitchFollowSpeed * deltaTime);
        PlayerAnimationCtrl.ApplyPresentationUpperBodyPitch(_pitchAnimator.transform,
            _spine, _chest, _upperChest, -_upperBodyPitch * _upperBodyPitchWeight);
    }

    private PlayerAnimationFrame BuildFrame()
    {
        return new PlayerAnimationFrame(
            _remoteInput,
            _remoteSpeed,
            _remoteState.Grounded,
            _remoteState.VerticalSpeed,
            _remoteSprinting,
            _remoteState.AimProgress,
            _remoteState.Vaulting,
            _remoteState.Sliding,
            _remoteState.Crouching,
            CrouchTransitionSpeed());
    }

    private float CrouchTransitionSpeed()
    {
        if (!_combatMove || !_combatMove.PlayerData)
        {
            return 1f;
        }
        return 1f / Mathf.Max(0.0001f, _combatMove.PlayerData.CrouchTransitionDuration);
    }

    private bool CanApplyRemotePitch()
    {
        if (!_remoteState.Grounded || _remoteSprinting || _remoteState.Vaulting)
        {
            return false;
        }
        WeaponActionDefinition action = _weaponAction ? _weaponAction.CurrentAction : null;
        if (action != null && !PlayerAnimationCtrl.AllowsStationaryUpperBodyPitch(action.ActionType))
        {
            return false;
        }
        return true;
    }

    private void UpdateIdleVariant()
    {
        AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
        if (state.IsName("Idle_LookLeft") || state.IsName("Idle_LookHands") ||
            state.IsName("Idle_LookFeet") || state.IsName("Idle_Waiting") ||
            state.IsName("Idle_LookingBack"))
        {
            if (state.normalizedTime >= 0.95f) CrossFadeMotion("Idle");
            return;
        }

        _idleVariantTimer += Time.deltaTime;
        if (_idleVariantTimer < 8f || Time.time < _idleVariantEndTime) return;
        _idleVariantTimer = 0f;
        string[] variants = { "Idle_LookLeft", "Idle_LookHands", "Idle_LookFeet", "Idle_Waiting", "Idle_LookingBack" };
        string stateName = variants[Random.Range(0, variants.Length)];
        CrossFadeMotion(stateName);
        _idleVariantEndTime = Time.time + 3f;
    }

    private void CrossFadeMotion(string stateName)
    {
        int hash = Animator.StringToHash(stateName);
        if (_animator.HasState(0, hash)) _animator.CrossFadeInFixedTime(hash, 0.32f);
    }
}
