using UnityEngine;

public sealed class LobbyPlayerAnimationCtrl : MonoBehaviour
{
    [SerializeField] private LobbyPlayerMoveCtrl _moveCtrl;
    [SerializeField] private Animator _animator;
    private static readonly int MoveX = Animator.StringToHash("MoveX");
    private static readonly int MoveY = Animator.StringToHash("MoveY");
    private static readonly int Speed = Animator.StringToHash("Speed");
    private static readonly int Sprinting = Animator.StringToHash("Sprinting");
    private bool _wasMoving;
    private bool _wasSprinting;
    private Vector2 _lastMoveDirection;
    private Vector2 _remoteInput;
    private float _remoteSpeed;
    private bool _remoteSprinting;
    private float _idleVariantTimer;
    private float _idleVariantEndTime;
    private PlayerAnimationView _thirdPersonView;

    public Animator CurrentAnimator => _animator;

    public bool RemoteDriven { get; set; }

    public void ApplyRemoteMotion(Vector2 input, float speed, bool sprinting)
    {
        _remoteInput = Vector2.ClampMagnitude(input, 1f);
        _remoteSpeed = Mathf.Clamp(speed, 0f, 12.75f);
        _remoteSprinting = sprinting;
    }

    public static void DriveFromVelocity(GameObject avatar, Vector3 velocity)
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
        animation.ApplyRemoteMotion(Vector2.ClampMagnitude(input, 1f),
            Mathf.Clamp(speed, 0f, 12.75f), speed > 5.5f);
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
        if (!_moveCtrl) TryGetComponent(out _moveCtrl);
        if (!_animator) _animator = GetComponentInChildren<Animator>(true);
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

    private void LateUpdate()
    {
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
            _thirdPersonView.ApplyFrame(new PlayerAnimationFrame(
                input, speed, true, 0f, isSprinting, 0f, false, false, false, 1f));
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
