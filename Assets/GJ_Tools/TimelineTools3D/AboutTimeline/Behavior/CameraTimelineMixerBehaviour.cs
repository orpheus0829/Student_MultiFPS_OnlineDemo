using UnityEngine;
using UnityEngine.Playables;

public class CameraTimelineMixerBehaviour : PlayableBehaviour
{
    private const float ActiveWeightThreshold = 0.0001f;

    private TimelineCamRig _rig;
    private bool _hasControl;
    private bool _warnedMissingRig;
    private bool _restoreOnEnd = true;
    private CameraTimelinePose _sequenceOrigin;

    public override void ProcessFrame(Playable playable, FrameData info, object playerData)
    {
        TimelineCamRig rig = ResolveRig(playerData);
        if (!rig)
        {
            return;
        }

        if (_rig && _rig != rig)
        {
            ReleaseControl();
        }
        _rig = rig;

        int inputCount = playable.GetInputCount();
        float weightSum = 0f;
        bool hasActiveClip = false;
        bool allowsManualCamera = false;
        for (int i = 0; i < inputCount; i++)
        {
            float weight = playable.GetInputWeight(i);
            ScriptPlayable<CameraTimelineBehaviour> input =
                (ScriptPlayable<CameraTimelineBehaviour>)playable.GetInput(i);
            CameraTimelineBehaviour behaviour = input.GetBehaviour();
            if (weight <= ActiveWeightThreshold || behaviour.Clip == null)
            {
                if (behaviour.IsActive)
                {
                    behaviour.Deactivate();
                }
                continue;
            }

            hasActiveClip = true;
            weightSum += weight;
            allowsManualCamera |= behaviour.Clip.allowManualCamera;
            _restoreOnEnd = behaviour.Clip.restoreOriginOnEnd;
        }

        if (!hasActiveClip)
        {
            ReleaseControl();
            return;
        }

        AcquireControl(rig);
        rig.userManualAllowed = allowsManualCamera;

        float baseWeight = Mathf.Max(0f, 1f - Mathf.Clamp01(weightSum));
        Vector3 blendedPosition = _sequenceOrigin.Position * baseWeight;
        Quaternion blendedRotation = _sequenceOrigin.Rotation;
        float accumulatedWeight = baseWeight;

        for (int i = 0; i < inputCount; i++)
        {
            float weight = playable.GetInputWeight(i);
            if (weight <= ActiveWeightThreshold)
            {
                continue;
            }

            ScriptPlayable<CameraTimelineBehaviour> input =
                (ScriptPlayable<CameraTimelineBehaviour>)playable.GetInput(i);
            CameraTimelineBehaviour behaviour = input.GetBehaviour();
            if (behaviour.Clip == null)
            {
                continue;
            }
            if (!behaviour.IsActive)
            {
                behaviour.Activate(rig);
            }

            CameraTimelinePose pose = behaviour.EvaluatePose(input, rig);
            blendedPosition += pose.Position * weight;
            float nextWeight = accumulatedWeight + weight;
            float rotationBlend = nextWeight > 0.0001f ? weight / nextWeight : 1f;
            blendedRotation = Quaternion.SlerpUnclamped(
                blendedRotation,
                pose.Rotation,
                rotationBlend);
            accumulatedWeight = nextWeight;
        }

        if (accumulatedWeight <= 0.0001f)
        {
            return;
        }

        if (!Mathf.Approximately(accumulatedWeight, 1f))
        {
            blendedPosition /= accumulatedWeight;
        }
        rig.transform.SetPositionAndRotation(blendedPosition, blendedRotation);
    }

    public override void OnGraphStop(Playable playable)
    {
        ReleaseControl();
    }

    public override void OnPlayableDestroy(Playable playable)
    {
        ReleaseControl();
    }

    private TimelineCamRig ResolveRig(object playerData)
    {
        TimelineCamRig rig = playerData as TimelineCamRig;
        if (rig)
        {
            _warnedMissingRig = false;
            return rig;
        }
        if (!_warnedMissingRig)
        {
            Debug.LogWarning("[CameraTimeline] Camera Track 未绑定 TimelineCamRig，运镜不会执行。");
            _warnedMissingRig = true;
        }
        return null;
    }

    private void AcquireControl(TimelineCamRig rig)
    {
        if (_hasControl)
        {
            return;
        }

        _hasControl = true;
        _sequenceOrigin = new CameraTimelinePose(
            rig.transform.position,
            rig.transform.rotation);
        rig.Acquire();
    }

    private void ReleaseControl()
    {
        if (!_hasControl || !_rig)
        {
            _hasControl = false;
            return;
        }

        _rig.userManualAllowed = false;
        _rig.userDriving = false;
        _rig.Release(_restoreOnEnd);
        _hasControl = false;
    }

}
