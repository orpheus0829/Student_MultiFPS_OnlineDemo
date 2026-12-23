using UnityEngine;
using UnityEngine.Playables;

public struct CameraTimelinePose
{
    public Vector3 Position;
    public Quaternion Rotation;

    public CameraTimelinePose(Vector3 position, Quaternion rotation)
    {
        Position = position;
        Rotation = rotation;
    }
}

public class CameraTimelineBehaviour : PlayableBehaviour
{
    public CameraTimelineClip Clip { get; set; }

    private bool _isActive;
    private bool _wasManualDriving;
    private Vector3 _originPosition;
    private Quaternion _originRotation;
    private Vector3 _originAnchorLocalPosition;
    private Vector3 _fallbackAnchorPosition;
    private Quaternion _fallbackAnchorRotation;
    private float _timeOffset;
    private float _speedDuration;

    public bool IsActive
    {
        get
        {
            return _isActive;
        }
    }

    public void Activate(TimelineCamRig rig)
    {
        _isActive = true;
        _wasManualDriving = false;
        _timeOffset = 0f;
        _fallbackAnchorPosition = rig.transform.position;
        _fallbackAnchorRotation = rig.transform.rotation;
        CaptureOrigin(rig, Clip.useLastFrameAsOrigin || Clip.cameraMoveMode == CamMoveMode.ResetOrigin);
        _speedDuration = CalculateSpeedDuration(rig);
    }

    public void Deactivate()
    {
        _isActive = false;
        _wasManualDriving = false;
        _timeOffset = 0f;
        _speedDuration = 0f;
    }

    public CameraTimelinePose EvaluatePose(Playable playable, TimelineCamRig rig)
    {
        float currentTime = Mathf.Max(0f, (float)playable.GetTime());
        float totalDuration = Mathf.Max(0.0001f, (float)playable.GetDuration());

        if (rig.userDriving && Clip.allowManualCamera)
        {
            _wasManualDriving = true;
            return new CameraTimelinePose(rig.transform.position, rig.transform.rotation);
        }

        if (_wasManualDriving)
        {
            _wasManualDriving = false;
            _timeOffset = currentTime;
            CaptureOrigin(rig, true);
            _speedDuration = CalculateSpeedDuration(rig);
        }

        float elapsed = Mathf.Max(0f, currentTime - _timeOffset);
        float remainingClipDuration = Mathf.Max(0.0001f, totalDuration - _timeOffset);
        float rawProgress = GetRawProgress(elapsed, remainingClipDuration);
        float progress = Clip.EvaluateProgress(rawProgress);
        return CalculatePose(rig, progress);
    }

    private void CaptureOrigin(TimelineCamRig rig, bool useCurrentPose)
    {
        GetAnchorPose(rig, out Vector3 anchorPosition, out Quaternion anchorRotation);
        if (useCurrentPose)
        {
            _originPosition = rig.transform.position;
            _originRotation = rig.transform.rotation;
        }
        else
        {
            _originPosition = rig.GetNormalOrbitPosition(rig.target);
            _originRotation = rig.NormalRotation;
        }

        _originAnchorLocalPosition = Quaternion.Inverse(anchorRotation) *
                                     (_originPosition - anchorPosition);
    }

    private float GetRawProgress(float elapsed, float clipDuration)
    {
        if (Clip.cameraMoveMode == CamMoveMode.Teleport ||
            (Clip.cameraMoveMode == CamMoveMode.ResetOrigin &&
             Clip.resetSubMode == ResetCamSubMode.Teleport))
        {
            return 1f;
        }

        if (Clip.timingMode == CameraTimelineTimingMode.WorldSpeed)
        {
            if (_speedDuration <= 0.0001f)
            {
                return 1f;
            }
            return Mathf.Clamp01(elapsed / _speedDuration);
        }

        return Mathf.Clamp01(elapsed / clipDuration);
    }

    private CameraTimelinePose CalculatePose(TimelineCamRig rig, float progress)
    {
        GetAnchorPose(rig, out Vector3 anchorPosition, out Quaternion anchorRotation);
        Vector3 targetPosition;
        Quaternion targetRotation;

        if (Clip.cameraMoveMode == CamMoveMode.ResetOrigin)
        {
            targetPosition = rig.NormalPosition;
            targetRotation = rig.NormalRotation;
        }
        else if (Clip.useSurroundMode)
        {
            targetPosition = CalculateOrbitPosition(anchorPosition, anchorRotation, progress);
            targetRotation = anchorRotation * Quaternion.Euler(Clip.cameraTargetEuler);
        }
        else
        {
            targetPosition = anchorPosition + anchorRotation * Clip.cameraTargetLocalPos;
            targetRotation = anchorRotation * Quaternion.Euler(Clip.cameraTargetEuler);
        }

        Vector3 position;
        if (Clip.useSurroundMode && Clip.cameraMoveMode != CamMoveMode.ResetOrigin)
        {
            position = targetPosition;
        }
        else
        {
            position = Vector3.LerpUnclamped(_originPosition, targetPosition, progress);
        }

        Quaternion rotation;
        if (Clip.lockLookAtPlayer)
        {
            Vector3 lookPoint = anchorPosition + Vector3.up * rig.lookHeight;
            Vector3 lookDirection = lookPoint - position;
            rotation = lookDirection.sqrMagnitude > 0.000001f
                ? Quaternion.LookRotation(lookDirection, Vector3.up)
                : _originRotation;
        }
        else
        {
            rotation = Quaternion.SlerpUnclamped(_originRotation, targetRotation, progress);
        }

        return new CameraTimelinePose(position, rotation);
    }

    private Vector3 CalculateOrbitPosition(
        Vector3 anchorPosition,
        Quaternion anchorRotation,
        float progress)
    {
        Vector3 originLocal = _originAnchorLocalPosition;
        float startRadius = new Vector2(originLocal.x, originLocal.z).magnitude;
        float startAngle = Mathf.Atan2(originLocal.x, originLocal.z) * Mathf.Rad2Deg;
        float angle = startAngle + Clip.surroundTotalAngle * progress;
        float radius = Mathf.LerpUnclamped(startRadius, Clip.surroundRadius, progress);
        float height = Mathf.LerpUnclamped(originLocal.y, Clip.surroundFixedHeight, progress);
        float radians = angle * Mathf.Deg2Rad;
        Vector3 localPosition = new Vector3(
            Mathf.Sin(radians) * radius,
            height,
            Mathf.Cos(radians) * radius);
        return anchorPosition + anchorRotation * localPosition;
    }

    private float CalculateSpeedDuration(TimelineCamRig rig)
    {
        GetAnchorPose(rig, out Vector3 anchorPosition, out Quaternion anchorRotation);
        if (Clip.cameraMoveMode == CamMoveMode.ResetOrigin)
        {
            float moveTime = Vector3.Distance(_originPosition, rig.NormalPosition) /
                             Mathf.Max(0.01f, Clip.returnSpeed);
            float rotateTime = Quaternion.Angle(_originRotation, rig.NormalRotation) /
                               Mathf.Max(0.01f, Clip.rotationSpeed);
            return Mathf.Max(moveTime, rotateTime);
        }

        if (Clip.useSurroundMode)
        {
            float angleTime = Mathf.Abs(Clip.surroundTotalAngle) /
                              Mathf.Max(0.01f, Clip.orbitAngularSpeed);
            float startRadius = new Vector2(
                _originAnchorLocalPosition.x,
                _originAnchorLocalPosition.z).magnitude;
            float radialDistance = Mathf.Abs(Clip.surroundRadius - startRadius);
            float heightDistance = Mathf.Abs(
                Clip.surroundFixedHeight - _originAnchorLocalPosition.y);
            float shiftTime = Mathf.Max(radialDistance, heightDistance) /
                              Mathf.Max(0.01f, Clip.moveSpeed);
            return Mathf.Max(angleTime, shiftTime);
        }

        Vector3 targetPosition = anchorPosition + anchorRotation * Clip.cameraTargetLocalPos;
        Quaternion targetRotation = anchorRotation * Quaternion.Euler(Clip.cameraTargetEuler);
        float positionTime = Vector3.Distance(_originPosition, targetPosition) /
                             Mathf.Max(0.01f, Clip.moveSpeed);
        float rotationTime = Clip.lockLookAtPlayer
            ? 0f
            : Quaternion.Angle(_originRotation, targetRotation) /
              Mathf.Max(0.01f, Clip.rotationSpeed);
        return Mathf.Max(positionTime, rotationTime);
    }

    private void GetAnchorPose(
        TimelineCamRig rig,
        out Vector3 anchorPosition,
        out Quaternion anchorRotation)
    {
        if (rig.target)
        {
            anchorPosition = rig.target.position;
            anchorRotation = rig.target.rotation;
            return;
        }

        anchorPosition = _fallbackAnchorPosition;
        anchorRotation = _fallbackAnchorRotation;
    }
}
