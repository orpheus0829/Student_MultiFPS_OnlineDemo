using UnityEditor;
using UnityEditor.Timeline;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

[CustomEditor(typeof(CameraTimelineClip))]
public class CameraTimelineClipInspector : Editor
{
    private static readonly string[] PathModeNames = { "直线", "圆弧环绕" };

    private SerializedProperty _cameraMoveMode;
    private SerializedProperty _useLastFrameAsOrigin;
    private SerializedProperty _useSurroundMode;
    private SerializedProperty _surroundRadius;
    private SerializedProperty _surroundTotalAngle;
    private SerializedProperty _surroundFixedHeight;
    private SerializedProperty _cameraTargetLocalPos;
    private SerializedProperty _cameraTargetEuler;
    private SerializedProperty _lockLookAtPlayer;
    private SerializedProperty _timingMode;
    private SerializedProperty _progressCurve;
    private SerializedProperty _moveSpeed;
    private SerializedProperty _rotationSpeed;
    private SerializedProperty _orbitAngularSpeed;
    private SerializedProperty _returnSpeed;
    private SerializedProperty _resetSubMode;
    private SerializedProperty _restoreOriginOnEnd;
    private SerializedProperty _allowManualCamera;

    private void OnEnable()
    {
        _cameraMoveMode = serializedObject.FindProperty("cameraMoveMode");
        _useLastFrameAsOrigin = serializedObject.FindProperty("useLastFrameAsOrigin");
        _useSurroundMode = serializedObject.FindProperty("useSurroundMode");
        _surroundRadius = serializedObject.FindProperty("surroundRadius");
        _surroundTotalAngle = serializedObject.FindProperty("surroundTotalAngle");
        _surroundFixedHeight = serializedObject.FindProperty("surroundFixedHeight");
        _cameraTargetLocalPos = serializedObject.FindProperty("cameraTargetLocalPos");
        _cameraTargetEuler = serializedObject.FindProperty("cameraTargetEuler");
        _lockLookAtPlayer = serializedObject.FindProperty("lockLookAtPlayer");
        _timingMode = serializedObject.FindProperty("timingMode");
        _progressCurve = serializedObject.FindProperty("progressCurve");
        _moveSpeed = serializedObject.FindProperty("moveSpeed");
        _rotationSpeed = serializedObject.FindProperty("rotationSpeed");
        _orbitAngularSpeed = serializedObject.FindProperty("orbitAngularSpeed");
        _returnSpeed = serializedObject.FindProperty("returnSpeed");
        _resetSubMode = serializedObject.FindProperty("resetSubMode");
        _restoreOriginOnEnd = serializedObject.FindProperty("restoreOriginOnEnd");
        _allowManualCamera = serializedObject.FindProperty("allowManualCamera");
    }

    public override void OnInspectorGUI()
    {
        TimelineHelp.DrawBoxFor(target);
        serializedObject.Update();

        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));
        }

        DrawModeSection();
        CamMoveMode moveMode = (CamMoveMode)_cameraMoveMode.enumValueIndex;
        if (moveMode == CamMoveMode.ResetOrigin)
        {
            DrawReturnSection();
        }
        else
        {
            DrawPathSection(moveMode);
            DrawTargetSection();
        }

        if (moveMode != CamMoveMode.Teleport &&
            !(moveMode == CamMoveMode.ResetOrigin &&
              _resetSubMode.enumValueIndex == (int)ResetCamSubMode.Teleport))
        {
            DrawTimingSection(moveMode);
        }
        DrawHandoffSection();

        bool changed = serializedObject.ApplyModifiedProperties();
        if (changed)
        {
            SceneView.RepaintAll();
            TimelineEditor.Refresh(RefreshReason.ContentsModified);
        }
    }

    private void DrawModeSection()
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("运镜类型", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(_cameraMoveMode, new GUIContent("模式"));
        CamMoveMode mode = (CamMoveMode)_cameraMoveMode.enumValueIndex;
        string description = mode switch
        {
            CamMoveMode.SmoothLerp => "从起点按时间曲线移动到目标机位，可直线或环绕。",
            CamMoveMode.Teleport => "片段第 0 帧立即切到目标机位，不再等待进度大于 0。",
            _ => "返回本次 Camera Track 接管前保存的默认机位。"
        };
        EditorGUILayout.HelpBox(description, MessageType.None);
        EditorGUILayout.EndVertical();
    }

    private void DrawPathSection(CamMoveMode moveMode)
    {
        EditorGUILayout.Space(3f);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("起点与路径", EditorStyles.boldLabel);
        if (moveMode == CamMoveMode.SmoothLerp)
        {
            EditorGUILayout.PropertyField(
                _useLastFrameAsOrigin,
                new GUIContent("起点使用上一帧", "连续片段会无缝继承上一段实际输出的相机姿态"));
        }
        EditorGUILayout.LabelField("移动路径", EditorStyles.miniBoldLabel);
        int pathMode = _useSurroundMode.boolValue ? 1 : 0;
        int newPathMode = GUILayout.Toolbar(pathMode, PathModeNames);
        _useSurroundMode.boolValue = newPathMode == 1;
        if (_useSurroundMode.boolValue)
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(_surroundRadius, new GUIContent("结束半径 (m)"));
            EditorGUILayout.PropertyField(_surroundFixedHeight, new GUIContent("结束高度 (m)"));
            EditorGUILayout.PropertyField(_surroundTotalAngle, new GUIContent("扫过角度 (°)"));
            EditorGUI.indentLevel--;
            EditorGUILayout.HelpBox(
                "圆弧会从实际起点的半径、高度和方位连续过渡，不会在片段开始时吸附到圆上。",
                MessageType.Info);
        }
        EditorGUILayout.EndVertical();
    }

    private void DrawTargetSection()
    {
        EditorGUILayout.Space(3f);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("目标机位与朝向", EditorStyles.boldLabel);
        if (!_useSurroundMode.boolValue)
        {
            EditorGUILayout.PropertyField(_cameraTargetLocalPos, new GUIContent("相对位置 (m)"));
        }
        EditorGUILayout.PropertyField(_lockLookAtPlayer, new GUIContent("持续看向目标"));
        if (!_lockLookAtPlayer.boolValue)
        {
            EditorGUILayout.PropertyField(_cameraTargetEuler, new GUIContent("相对朝向 (°)"));
        }

        TimelineCamRig rig = FindBoundRig();
        using (new EditorGUI.DisabledScope(!rig || !rig.target))
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("记录当前相机为目标"))
            {
                RecordCurrentCamera(rig);
            }
            if (GUILayout.Button("预览目标机位"))
            {
                PreviewTargetCamera(rig);
            }
            EditorGUILayout.EndHorizontal();
        }
        if (!rig || !rig.target)
        {
            EditorGUILayout.HelpBox(
                "Camera Track 需要绑定带 TimelineCamRig 的相机，并为 Rig 指定跟随目标，才能使用机位记录按钮。",
                MessageType.Warning);
        }
        EditorGUILayout.EndVertical();
    }

    private void DrawReturnSection()
    {
        EditorGUILayout.Space(3f);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("返回默认机位", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(_resetSubMode, new GUIContent("返回方式"));
        EditorGUILayout.PropertyField(_lockLookAtPlayer, new GUIContent("返回时看向目标"));
        EditorGUILayout.HelpBox(
            "默认机位是 Camera Track 第一次接管相机时保存的世界位置与旋转，不是世界原点。",
            MessageType.Info);
        EditorGUILayout.EndVertical();
    }

    private void DrawTimingSection(CamMoveMode moveMode)
    {
        EditorGUILayout.Space(3f);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("时间、速度与曲线", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(_timingMode, new GUIContent("推进方式"));
        CameraTimelineTimingMode timingMode =
            (CameraTimelineTimingMode)_timingMode.enumValueIndex;
        if (timingMode == CameraTimelineTimingMode.WorldSpeed)
        {
            if (moveMode == CamMoveMode.ResetOrigin)
            {
                EditorGUILayout.PropertyField(_returnSpeed, new GUIContent("返回速度 (m/s)"));
            }
            else if (_useSurroundMode.boolValue)
            {
                EditorGUILayout.PropertyField(_orbitAngularSpeed, new GUIContent("环绕角速度 (°/s)"));
                EditorGUILayout.PropertyField(_moveSpeed, new GUIContent("半径/高度速度 (m/s)"));
            }
            else
            {
                EditorGUILayout.PropertyField(_moveSpeed, new GUIContent("移动速度 (m/s)"));
            }
            if (!_lockLookAtPlayer.boolValue)
            {
                EditorGUILayout.PropertyField(_rotationSpeed, new GUIContent("旋转速度 (°/s)"));
            }
            EditorGUILayout.HelpBox(
                "这些是真实单位：100 m/s 会非常快，180 °/s 表示半秒旋转 90°。片段结束仍会截断运动。",
                MessageType.None);
        }
        else
        {
            EditorGUILayout.HelpBox(
                "片段左、右边界决定总时长；无论距离多远，末帧都会到达目标。",
                MessageType.None);
        }

        EditorGUILayout.PropertyField(_progressCurve, new GUIContent("进度曲线"), GUILayout.Height(42f));
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("线性"))
        {
            _progressCurve.animationCurveValue = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        }
        if (GUILayout.Button("平滑"))
        {
            _progressCurve.animationCurveValue = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        }
        if (GUILayout.Button("快速启动"))
        {
            _progressCurve.animationCurveValue = new AnimationCurve(
                new Keyframe(0f, 0f, 2.2f, 2.2f),
                new Keyframe(1f, 1f, 0f, 0f));
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();
    }

    private void DrawHandoffSection()
    {
        EditorGUILayout.Space(3f);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("手动接管与收尾", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(
            _allowManualCamera,
            new GUIContent("允许手动控制", "松手后会以当前姿态为新起点，在剩余片段时间内继续"));
        EditorGUILayout.PropertyField(
            _restoreOriginOnEnd,
            new GUIContent("连续运镜结束后恢复", "相邻或重叠 Clip 之间不会中途恢复，只在整段连续运镜真正结束后执行"));
        EditorGUILayout.EndVertical();
    }

    private TimelineCamRig FindBoundRig()
    {
        TimelineClip selectedClip = TimelineEditor.selectedClip;
        PlayableDirector director = TimelineEditor.inspectedDirector;
        if (selectedClip == null || director == null || selectedClip.asset != target)
        {
            return null;
        }
        TrackAsset track = selectedClip.GetParentTrack();
        return track ? director.GetGenericBinding(track) as TimelineCamRig : null;
    }

    private void RecordCurrentCamera(TimelineCamRig rig)
    {
        if (!rig || !rig.target)
        {
            return;
        }

        Undo.RecordObject(target, "记录 Camera Timeline 目标机位");
        CameraTimelineClip clip = (CameraTimelineClip)target;
        clip.cameraTargetLocalPos = rig.target.InverseTransformPoint(rig.transform.position);
        clip.cameraTargetEuler = (
            Quaternion.Inverse(rig.target.rotation) * rig.transform.rotation).eulerAngles;
        EditorUtility.SetDirty(clip);
        serializedObject.Update();
        SceneView.RepaintAll();
    }

    private void PreviewTargetCamera(TimelineCamRig rig)
    {
        if (!rig || !rig.target)
        {
            return;
        }

        CameraTimelineClip clip = (CameraTimelineClip)target;
        Undo.RecordObject(rig.transform, "预览 Camera Timeline 目标机位");
        Vector3 position = rig.target.TransformPoint(clip.cameraTargetLocalPos);
        Quaternion rotation = rig.target.rotation * Quaternion.Euler(clip.cameraTargetEuler);
        if (clip.lockLookAtPlayer)
        {
            Vector3 lookPoint = rig.target.position + Vector3.up * rig.lookHeight;
            Vector3 direction = lookPoint - position;
            if (direction.sqrMagnitude > 0.000001f)
            {
                rotation = Quaternion.LookRotation(direction, Vector3.up);
            }
        }
        rig.transform.SetPositionAndRotation(position, rotation);
        SceneView.RepaintAll();
    }
}
