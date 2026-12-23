using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

[TrackBindingType(typeof(TimelineCamRig))]
[TrackClipType(typeof(CameraTimelineClip))]
public class CameraTimelineTrack : TrackAsset
{
    public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount)
    {
        return ScriptPlayable<CameraTimelineMixerBehaviour>.Create(graph, inputCount);
    }
}
