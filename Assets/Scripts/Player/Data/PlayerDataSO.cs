using UnityEngine;

[CreateAssetMenu(fileName = "PlayerData", menuName = "Gun Demo/玩家/玩家数据")]
public class PlayerDataSO : ScriptableObject
{
    [Header("移动")]
    [SerializeField] private float _moveSpeed = 5f;
    [SerializeField] private float _sprintSpeed = 8f;
    [SerializeField, Min(0f), InspectorName("蹲下移动速度")] private float _crouchSpeed = 2.5f;
    [SerializeField, Range(0.2f, 1f), InspectorName("蹲下身高比例")] private float _crouchHeightScale = 0.58f;
    [SerializeField, Min(0f), InspectorName("蹲下镜头降低")] private float _crouchCameraDrop = 0.38f;
    [SerializeField, Min(0.05f), InspectorName("蹲下 / 起身过渡时长（秒）")] private float _crouchTransitionDuration = 0.22f;

    [Header("跳跃与重力")]
    [SerializeField, Min(0f)] private float _jumpHeight = 1.2f;
    [SerializeField] private float _gravity = -25f;
    [SerializeField] private float _groundedForce = -2f;

    [Header("翻越检测")]
    [SerializeField, Min(0f)] private float _vaultDistance = 0.9f;
    [SerializeField, Min(0f)] private float _vaultLowHeight = 0.45f;
    [SerializeField, Min(0f)] private float _vaultHighHeight = 1.4f;
    [SerializeField, Min(0f), InspectorName("落点前移距离")] private float _vaultLandingForwardOffset = 0.2f;
    [SerializeField, Range(0f, 60f), InspectorName("落点最大坡度")] private float _vaultMaxSurfaceAngle = 45f;
    [SerializeField, Min(0f), InspectorName("站立空间余量")] private float _vaultClearancePadding = 0.03f;
    [SerializeField] private LayerMask _vaultMask = ~0;

    [Header("第一人称视角")]
    [SerializeField] private float _lookSensitivity = 0.1f;
    [SerializeField] private float _minPitch = -85f;
    [SerializeField] private float _maxPitch = 85f;

    [Header("死亡与复活")]
    [SerializeField, Min(0.1f), InspectorName("死亡后复活间隔（秒）")]
    private float _respawnDelay = 5f;

    [Header("投掷物")]
    [SerializeField, Min(0f), InspectorName("投掷力度")] private float _throwForce = 12f;
    [SerializeField, Range(0f, 80f), InspectorName("投掷弧度角")] private float _throwArcAngle = 35f;
    [SerializeField, Min(0f), InspectorName("第一人称投掷段长按停留时间（秒）")] private float _firstPersonThrowableHoldTime = 0.315f;
    [SerializeField, Min(0f), InspectorName("第三人称投掷段长按停留时间（秒）")] private float _thirdPersonThrowableHoldTime = 0.315f;
    [SerializeField, Min(0f), InspectorName("屏幕边缘投掷物警示距离（米）")]
    private float _throwableWarningUiDistance = 20f;

    [Header("受伤回血")]
    [SerializeField, Min(0f), InspectorName("受伤后回血冷却（秒）")]
    private float _healthRecoveryDelay = 5f;
    [SerializeField, Min(0.1f), InspectorName("从空血回满耗时（秒）")]
    private float _healthRecoveryDuration = 6f;

    public float MoveSpeed
    {
        get
        {
            return _moveSpeed;
        }
    }

    public float CrouchSpeed { get { return _crouchSpeed; } }

    public float CrouchHeightScale { get { return _crouchHeightScale; } }

    public float CrouchCameraDrop { get { return _crouchCameraDrop; } }

    public float CrouchTransitionDuration { get { return Mathf.Max(0.05f, _crouchTransitionDuration); } }

    public float SprintSpeed
    {
        get
        {
            return _sprintSpeed;
        }
    }

    public float JumpHeight
    {
        get
        {
            return _jumpHeight;
        }
    }

    public float Gravity
    {
        get
        {
            return _gravity;
        }
    }

    public float GroundedForce
    {
        get
        {
            return _groundedForce;
        }
    }

    public float VaultDistance
    {
        get
        {
            return _vaultDistance;
        }
    }

    public float VaultLowHeight
    {
        get
        {
            return _vaultLowHeight;
        }
    }

    public float VaultHighHeight
    {
        get
        {
            return _vaultHighHeight;
        }
    }

    public float VaultLandingForwardOffset
    {
        get
        {
            return _vaultLandingForwardOffset;
        }
    }

    public float VaultMaxSurfaceAngle
    {
        get
        {
            return _vaultMaxSurfaceAngle;
        }
    }

    public float VaultClearancePadding
    {
        get
        {
            return _vaultClearancePadding;
        }
    }

    public LayerMask VaultMask
    {
        get
        {
            return _vaultMask;
        }
    }

    public float LookSensitivity
    {
        get
        {
            return _lookSensitivity;
        }
    }

    public float MinPitch
    {
        get
        {
            return _minPitch;
        }
    }

    public float MaxPitch
    {
        get
        {
            return _maxPitch;
        }
    }

    public float RespawnDelay
    {
        get
        {
            return _respawnDelay;
        }
    }

    public float ThrowForce
    {
        get
        {
            return _throwForce;
        }
    }

    public float ThrowArcAngle
    {
        get
        {
            return _throwArcAngle;
        }
    }
    public float FirstPersonThrowableHoldTime
    {
        get { return _firstPersonThrowableHoldTime; }
    }

    public float ThirdPersonThrowableHoldTime
    {
        get { return _thirdPersonThrowableHoldTime; }
    }

    public float ThrowableWarningUiDistance { get { return _throwableWarningUiDistance; } }

    public float HealthRecoveryDelay
    {
        get
        {
            return _healthRecoveryDelay;
        }
    }

    public float HealthRecoveryDuration
    {
        get
        {
            return _healthRecoveryDuration;
        }
    }
}

