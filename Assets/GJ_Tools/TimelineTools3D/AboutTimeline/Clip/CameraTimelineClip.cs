using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

public enum CamMoveMode
{
    [InspectorName("平滑运镜")]
    SmoothLerp,
    [InspectorName("瞬移切镜")]
    Teleport,
    [InspectorName("返回默认机位")]
    ResetOrigin
}

public enum ResetCamSubMode
{
    [InspectorName("瞬间返回")]
    Teleport,
    [InspectorName("平滑返回")]
    SmoothLerp
}

public enum CameraTimelineTimingMode
{
    [InspectorName("跟随片段时长")]
    ClipDuration,
    [InspectorName("使用真实速度")]
    WorldSpeed
}

public class CameraTimelineClip : PlayableAsset, ITimelineClipAsset
{
    [Header("运镜类型")]
    [Tooltip("平滑到目标、瞬间切镜，或返回 Timeline 接管前的默认机位")]
    public CamMoveMode cameraMoveMode = CamMoveMode.SmoothLerp;

    [Header("起点与路径")]
    [Tooltip("开启后从片段激活瞬间的相机姿态开始；关闭则从 Timeline 接管前的默认机位开始")]
    public bool useLastFrameAsOrigin = true;
    [Tooltip("沿目标周围的圆弧移动；关闭时走直线路径")]
    public bool useSurroundMode;
    [Min(0.01f)]
    [Tooltip("圆弧结束时相机到目标的水平半径，单位为米")]
    public float surroundRadius = 3.2f;
    [Tooltip("圆弧扫过角度，正数与负数代表相反方向，单位为度")]
    public float surroundTotalAngle = 90f;
    [Tooltip("圆弧结束时相对目标脚底的高度，单位为米")]
    public float surroundFixedHeight = 1.5f;

    [Header("目标机位")]
    [Tooltip("目标机位相对跟随目标的位置，单位为米")]
    public Vector3 cameraTargetLocalPos = new Vector3(0f, 1.5f, -4f);
    [Tooltip("目标机位相对跟随目标的欧拉角，单位为度")]
    public Vector3 cameraTargetEuler;
    [Tooltip("开启后始终看向跟随目标；关闭后按目标机位朝向插值")]
    public bool lockLookAtPlayer = true;

    [Header("时间与速度")]
    [Tooltip("按片段时长时保证片段末尾到达；按真实速度时可能提前到达或在片段结束前尚未到达")]
    public CameraTimelineTimingMode timingMode = CameraTimelineTimingMode.ClipDuration;
    [Tooltip("归一化进度曲线：横轴是时间/路程进度，纵轴是实际运镜进度；允许轻微超调")]
    public AnimationCurve progressCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Min(0.01f)]
    [Tooltip("直线移动速度，单位为米/秒。100 表示每秒移动 100 米")]
    public float moveSpeed = 5f;
    [Min(0.01f)]
    [Tooltip("机位朝向变化速度，单位为度/秒")]
    public float rotationSpeed = 180f;
    [Min(0.01f)]
    [Tooltip("圆弧运动角速度，单位为度/秒")]
    public float orbitAngularSpeed = 90f;
    [Min(0.01f)]
    [Tooltip("返回默认机位时的移动速度，单位为米/秒")]
    public float returnSpeed = 6f;

    [Header("返回默认机位")]
    [Tooltip("返回默认机位时瞬间完成或平滑完成")]
    public ResetCamSubMode resetSubMode = ResetCamSubMode.SmoothLerp;

    [Header("交接与收尾")]
    [Tooltip("最后一个连续运镜片段结束后，恢复 Timeline 接管前的默认机位")]
    public bool restoreOriginOnEnd = true;
    [Tooltip("允许 OrbitCameraControl 在本片段内临时接管；松手后会从当前机位继续")]
    public bool allowManualCamera;

    [HideInInspector] public float resetLerpFactor = 10f;
    [HideInInspector] public float smoothLerpFactor = 10f;
    [HideInInspector] public bool useVariableSpeed;
    [HideInInspector] public float startSpeed = 1f;
    [HideInInspector] public float endSpeed = 3f;

    public ClipCaps clipCaps
    {
        get
        {
            return ClipCaps.Blending;
        }
    }

    public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
    {
        CameraTimelineBehaviour behaviour = new CameraTimelineBehaviour();
        behaviour.Clip = this;
        return ScriptPlayable<CameraTimelineBehaviour>.Create(graph, behaviour);
    }

    public float EvaluateProgress(float normalizedProgress)
    {
        float progress = Mathf.Clamp01(normalizedProgress);
        if (progressCurve == null || progressCurve.length == 0)
        {
            return progress;
        }
        return progressCurve.Evaluate(progress);
    }

    private void OnValidate()
    {
        surroundRadius = Mathf.Max(0.01f, surroundRadius);
        moveSpeed = Mathf.Max(0.01f, moveSpeed);
        rotationSpeed = Mathf.Max(0.01f, rotationSpeed);
        orbitAngularSpeed = Mathf.Max(0.01f, orbitAngularSpeed);
        returnSpeed = Mathf.Max(0.01f, returnSpeed);
        if (progressCurve == null || progressCurve.length == 0)
        {
            progressCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        }
    }
}
