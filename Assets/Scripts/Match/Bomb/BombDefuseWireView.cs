using UnityEngine;

[DisallowMultipleComponent]
public sealed class BombDefuseWireView : MonoBehaviour
{
    [Header("拆弹线路")]
    [SerializeField] private LineRenderer _blueWire;
    [SerializeField] private LineRenderer _redWireLeft;
    [SerializeField] private LineRenderer _redWireRight;
    [SerializeField, Min(0f)] private float _handHeightFallback = 1.15f;
    [SerializeField, Min(0f)] private float _sag = 0.11f;
    [SerializeField, Min(0f)] private float _sway = 0.025f;
    [SerializeField, Min(0f)] private float _swaySpeed = 2.8f;
    [SerializeField, Min(0.001f)] private float _wireWidth = 0.009f;

    private PlayerInfo _defuser;
    private Transform _leftHand;
    private Transform _rightHand;

    private void Awake()
    {
        ConfigureLine(_blueWire, new Color(0.12f, 0.56f, 1f));
        ConfigureLine(_redWireLeft, new Color(0.95f, 0.12f, 0.16f));
        ConfigureLine(_redWireRight, new Color(0.95f, 0.12f, 0.16f));
        SetLinesVisible(false);
    }

    private void LateUpdate()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(LateUpdate)) || !_defuser)
        {
            return;
        }

        Vector3 handMidpoint = _leftHand && _rightHand
            ? (_leftHand.position + _rightHand.position) * 0.5f
            : _defuser.transform.position + Vector3.up * _handHeightFallback;
        Vector3 bombPoint = transform.position + transform.up * 0.12f;
        Vector3 side = Vector3.Cross(Vector3.up, bombPoint - handMidpoint).normalized;
        if (side.sqrMagnitude < 0.01f)
        {
            side = transform.right;
        }

        UpdateLine(_blueWire, handMidpoint, bombPoint, side, 0f, 0f);
        UpdateLine(_redWireLeft, handMidpoint, bombPoint, side, -0.035f, 1.8f);
        UpdateLine(_redWireRight, handMidpoint, bombPoint, side, 0.035f, 3.6f);
    }

    private void OnDisable()
    {
        SetDefuser(null);
    }

    public void SetDefuser(PlayerInfo defuser)
    {
        _defuser = defuser;
        _leftHand = null;
        _rightHand = null;
        if (_defuser && _defuser.TryGetComponent(out PlayerAnimationCtrl animationCtrl))
        {
            Animator animator = animationCtrl.ThirdPersonView
                ? animationCtrl.ThirdPersonView.CharacterAnimator
                : null;
            if (animator && animator.isHuman)
            {
                _leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                _rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            }
        }
        SetLinesVisible(_defuser);
    }

    private void ConfigureLine(LineRenderer line, Color color)
    {
        if (!line)
        {
            return;
        }

        line.useWorldSpace = true;
        line.positionCount = 9;
        line.startWidth = _wireWidth;
        line.endWidth = _wireWidth;
        line.startColor = color;
        line.endColor = color;
        line.numCapVertices = 3;
        line.numCornerVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
    }

    private void UpdateLine(
        LineRenderer line,
        Vector3 start,
        Vector3 end,
        Vector3 side,
        float lateralOffset,
        float phase)
    {
        if (!line)
        {
            return;
        }

        for (int i = 0; i < 9; i++)
        {
            float t = i / 8f;
            float arch = 4f * t * (1f - t);
            float drift = Mathf.Sin(GameplaySimulation.Time(this) * _swaySpeed + t * 4f + phase) * _sway;
            Vector3 point = Vector3.Lerp(start, end, t) - Vector3.up * (_sag * arch) +
                side * ((lateralOffset + drift) * arch);
            line.SetPosition(i, point);
        }
    }

    private void SetLinesVisible(bool visible)
    {
        if (_blueWire) _blueWire.enabled = visible;
        if (_redWireLeft) _redWireLeft.enabled = visible;
        if (_redWireRight) _redWireRight.enabled = visible;
    }
}
