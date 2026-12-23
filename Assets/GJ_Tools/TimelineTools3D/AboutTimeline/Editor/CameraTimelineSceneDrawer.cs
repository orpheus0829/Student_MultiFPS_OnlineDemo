using UnityEditor;
using UnityEditor.Timeline;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

[InitializeOnLoad]
public static class CameraTimelineSceneDrawer
{
    private const int PathSegments = 32;

    static CameraTimelineSceneDrawer()
    {
        SceneView.duringSceneGui += DrawScene;
    }

    private static void DrawScene(SceneView sceneView)
    {
        if (!TryGetContext(out CameraTimelineClip clip, out TimelineCamRig rig))
        {
            return;
        }

        Transform anchor = rig.target;
        if (!anchor)
        {
            TimelineSceneStyle.Tag(
                "TimelineCamRig 未指定跟随目标",
                rig.transform.position + Vector3.up * 0.4f,
                TimelineSceneStyle.Warn);
            return;
        }

        Vector3 originPosition = clip.useLastFrameAsOrigin
            ? rig.transform.position
            : rig.GetNormalOrbitPosition(anchor);
        if (clip.cameraMoveMode == CamMoveMode.ResetOrigin)
        {
            DrawReturnPath(originPosition, rig.NormalPosition);
            DrawCameraFrustum(rig, rig.NormalPosition, rig.NormalRotation);
            return;
        }

        if (clip.useSurroundMode)
        {
            DrawOrbitPath(clip, rig, anchor, originPosition);
            return;
        }

        DrawDirectPath(clip, rig, anchor, originPosition);
    }

    private static bool TryGetContext(
        out CameraTimelineClip clip,
        out TimelineCamRig rig)
    {
        clip = null;
        rig = null;
        TimelineClip selectedClip = TimelineEditor.selectedClip;
        PlayableDirector director = TimelineEditor.inspectedDirector;
        if (selectedClip == null || director == null)
        {
            return false;
        }

        clip = selectedClip.asset as CameraTimelineClip;
        TrackAsset track = selectedClip.GetParentTrack();
        if (!clip || !track)
        {
            return false;
        }

        rig = director.GetGenericBinding(track) as TimelineCamRig;
        return rig;
    }

    private static void DrawDirectPath(
        CameraTimelineClip clip,
        TimelineCamRig rig,
        Transform anchor,
        Vector3 originPosition)
    {
        Vector3 targetPosition = anchor.TransformPoint(clip.cameraTargetLocalPos);
        Quaternion targetRotation = anchor.rotation * Quaternion.Euler(clip.cameraTargetEuler);
        DrawCurveSamples(clip, originPosition, targetPosition);
        DrawCameraFrustum(rig, targetPosition, targetRotation);

        EditorGUI.BeginChangeCheck();
        Vector3 newTargetPosition = Handles.PositionHandle(targetPosition, anchor.rotation);
        Quaternion newTargetRotation = clip.lockLookAtPlayer
            ? targetRotation
            : Handles.RotationHandle(targetRotation, targetPosition);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(clip, "修改 Camera Timeline 目标机位");
            clip.cameraTargetLocalPos = anchor.InverseTransformPoint(newTargetPosition);
            if (!clip.lockLookAtPlayer)
            {
                clip.cameraTargetEuler = (
                    Quaternion.Inverse(anchor.rotation) * newTargetRotation).eulerAngles;
            }
            EditorUtility.SetDirty(clip);
        }

        TimelineSceneStyle.Tag(
            "目标机位",
            targetPosition + Vector3.up * 0.25f,
            TimelineSceneStyle.CamLine);
        TimelineSceneStyle.Tag(
            "片段起点",
            originPosition + Vector3.up * 0.25f,
            TimelineSceneStyle.CamLine);
    }

    private static void DrawOrbitPath(
        CameraTimelineClip clip,
        TimelineCamRig rig,
        Transform anchor,
        Vector3 originPosition)
    {
        Vector3 originLocal = anchor.InverseTransformPoint(originPosition);
        float startRadius = new Vector2(originLocal.x, originLocal.z).magnitude;
        float startAngle = Mathf.Atan2(originLocal.x, originLocal.z) * Mathf.Rad2Deg;
        Vector3 previous = originPosition;
        Handles.color = TimelineSceneStyle.CamLine;
        for (int i = 1; i <= PathSegments; i++)
        {
            float normalized = i / (float)PathSegments;
            float progress = clip.EvaluateProgress(normalized);
            Vector3 point = EvaluateOrbitPoint(
                anchor,
                originLocal,
                startRadius,
                startAngle,
                clip,
                progress);
            Handles.DrawLine(previous, point, TimelineSceneStyle.MainLineWidth);
            previous = point;
        }

        Vector3 targetPosition = EvaluateOrbitPoint(
            anchor,
            originLocal,
            startRadius,
            startAngle,
            clip,
            clip.EvaluateProgress(1f));
        Quaternion targetRotation = anchor.rotation * Quaternion.Euler(clip.cameraTargetEuler);
        if (clip.lockLookAtPlayer)
        {
            Vector3 direction = anchor.position + Vector3.up * rig.lookHeight - targetPosition;
            if (direction.sqrMagnitude > 0.000001f)
            {
                targetRotation = Quaternion.LookRotation(direction, Vector3.up);
            }
        }
        DrawCameraFrustum(rig, targetPosition, targetRotation);

        EditorGUI.BeginChangeCheck();
        Vector3 newTargetPosition = Handles.PositionHandle(targetPosition, anchor.rotation);
        if (EditorGUI.EndChangeCheck())
        {
            Vector3 newLocal = anchor.InverseTransformPoint(newTargetPosition);
            float endAngle = Mathf.Atan2(newLocal.x, newLocal.z) * Mathf.Rad2Deg;
            float angleDelta = Mathf.DeltaAngle(startAngle, endAngle);
            Undo.RecordObject(clip, "修改 Camera Timeline 环绕终点");
            clip.surroundRadius = Mathf.Max(
                0.01f,
                new Vector2(newLocal.x, newLocal.z).magnitude);
            clip.surroundFixedHeight = newLocal.y;
            clip.surroundTotalAngle = angleDelta;
            EditorUtility.SetDirty(clip);
        }

        TimelineSceneStyle.Tag(
            "环绕终点（拖动可同时修改半径、高度、角度）",
            targetPosition + Vector3.up * 0.25f,
            TimelineSceneStyle.CamLine);
        TimelineSceneStyle.Tag(
            "环绕起点",
            originPosition + Vector3.up * 0.25f,
            TimelineSceneStyle.CamLine);
    }

    private static Vector3 EvaluateOrbitPoint(
        Transform anchor,
        Vector3 originLocal,
        float startRadius,
        float startAngle,
        CameraTimelineClip clip,
        float progress)
    {
        float angle = startAngle + clip.surroundTotalAngle * progress;
        float radius = Mathf.LerpUnclamped(startRadius, clip.surroundRadius, progress);
        float height = Mathf.LerpUnclamped(
            originLocal.y,
            clip.surroundFixedHeight,
            progress);
        float radians = angle * Mathf.Deg2Rad;
        Vector3 localPosition = new Vector3(
            Mathf.Sin(radians) * radius,
            height,
            Mathf.Cos(radians) * radius);
        return anchor.TransformPoint(localPosition);
    }

    private static void DrawCurveSamples(
        CameraTimelineClip clip,
        Vector3 originPosition,
        Vector3 targetPosition)
    {
        Handles.color = TimelineSceneStyle.CamLine;
        Vector3 previous = originPosition;
        for (int i = 1; i <= PathSegments; i++)
        {
            float normalized = i / (float)PathSegments;
            float progress = clip.EvaluateProgress(normalized);
            Vector3 point = Vector3.LerpUnclamped(
                originPosition,
                targetPosition,
                progress);
            Handles.DrawLine(previous, point, TimelineSceneStyle.MainLineWidth);
            previous = point;
        }
    }

    private static void DrawReturnPath(Vector3 originPosition, Vector3 targetPosition)
    {
        Handles.color = TimelineSceneStyle.CamLine;
        Handles.DrawDottedLine(originPosition, targetPosition, 5f);
        TimelineSceneStyle.Tag(
            "返回默认机位",
            targetPosition + Vector3.up * 0.25f,
            TimelineSceneStyle.CamLine);
    }

    private static void DrawCameraFrustum(
        TimelineCamRig rig,
        Vector3 position,
        Quaternion rotation)
    {
        Camera camera = rig.GetComponent<Camera>();
        float fieldOfView = camera ? camera.fieldOfView : 60f;
        float aspect = camera ? camera.aspect : 16f / 9f;
        float length = 3f;
        float halfHeight = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) * length;
        float halfWidth = halfHeight * aspect;
        Vector3 topLeft = new Vector3(-halfWidth, halfHeight, length);
        Vector3 topRight = new Vector3(halfWidth, halfHeight, length);
        Vector3 bottomRight = new Vector3(halfWidth, -halfHeight, length);
        Vector3 bottomLeft = new Vector3(-halfWidth, -halfHeight, length);
        Handles.color = TimelineSceneStyle.CamCone;
        using (new Handles.DrawingScope(Matrix4x4.TRS(position, rotation, Vector3.one)))
        {
            Handles.DrawLine(Vector3.zero, topLeft, TimelineSceneStyle.ThinLineWidth);
            Handles.DrawLine(Vector3.zero, topRight, TimelineSceneStyle.ThinLineWidth);
            Handles.DrawLine(Vector3.zero, bottomRight, TimelineSceneStyle.ThinLineWidth);
            Handles.DrawLine(Vector3.zero, bottomLeft, TimelineSceneStyle.ThinLineWidth);
            Handles.DrawLine(topLeft, topRight, TimelineSceneStyle.ThinLineWidth);
            Handles.DrawLine(topRight, bottomRight, TimelineSceneStyle.ThinLineWidth);
            Handles.DrawLine(bottomRight, bottomLeft, TimelineSceneStyle.ThinLineWidth);
            Handles.DrawLine(bottomLeft, topLeft, TimelineSceneStyle.ThinLineWidth);
        }
    }
}
