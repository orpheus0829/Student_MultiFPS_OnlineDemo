using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

public sealed class LobbyStartIdleAnimation : IDisposable
{
    private readonly PlayableDirector _director;
    private readonly TimelineClip[] _segments;
    private int _currentSegment = -1;
    private double _segmentTime;
    private bool _disposed;

    public AnimationClip CurrentClip { get; private set; }

    public LobbyStartIdleAnimation(PlayableDirector director, AnimationTrack track, AnimationClip[] clips)
    {
        _director = director;
        _segments = FindSegments(track, clips);
        if (!_director || !_director.playableAsset || _segments.Length == 0)
        {
            return;
        }

        _director.timeUpdateMode = DirectorUpdateMode.Manual;
        SelectNextSegment();
        _director.Play();
        Evaluate();
    }

    public void Tick(float unscaledDeltaTime)
    {
        if (_disposed || !_director || _currentSegment < 0 || unscaledDeltaTime <= 0f ||
            float.IsNaN(unscaledDeltaTime) || float.IsInfinity(unscaledDeltaTime))
        {
            return;
        }

        double remaining = unscaledDeltaTime;
        while (remaining > 0d)
        {
            double duration = _segments[_currentSegment].duration;
            double step = Math.Min(remaining, duration - _segmentTime);
            _segmentTime += step;
            remaining -= step;
            if (_segmentTime >= duration)
            {
                SelectNextSegment();
            }
        }

        Evaluate();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_director)
        {
            _director.Stop();
        }

        CurrentClip = null;
    }

    private void SelectNextSegment()
    {
        int next = _segments.Length == 1
            ? 0
            : UnityEngine.Random.Range(0, _segments.Length - (_currentSegment >= 0 ? 1 : 0));
        if (_currentSegment >= 0 && _segments.Length > 1 && next >= _currentSegment)
        {
            next++;
        }

        _currentSegment = next;
        _segmentTime = 0d;
        CurrentClip = ((AnimationPlayableAsset)_segments[next].asset).clip;
    }

    private void Evaluate()
    {
        _director.time = _segments[_currentSegment].start + _segmentTime;
        _director.Evaluate();
    }

    private static TimelineClip[] FindSegments(AnimationTrack track, AnimationClip[] clips)
    {
        if (!track || track.mutedInHierarchy || clips == null || clips.Length == 0)
        {
            return Array.Empty<TimelineClip>();
        }

        var candidates = new HashSet<AnimationClip>();
        foreach (AnimationClip clip in clips)
        {
            if (clip) candidates.Add(clip);
        }

        var result = new List<TimelineClip>();
        foreach (TimelineClip segment in track.GetClips())
        {
            if (segment.asset is AnimationPlayableAsset animation && animation.clip &&
                segment.duration > 0d && !double.IsNaN(segment.duration) &&
                !double.IsInfinity(segment.duration) && candidates.Remove(animation.clip))
            {
                result.Add(segment);
            }
        }

        return result.ToArray();
    }
}
