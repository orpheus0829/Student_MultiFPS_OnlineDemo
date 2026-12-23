using System;

public sealed class NetworkClock
{
    private const float RttSmoothing = 0.2f;

    private float _accumulator;
    private float _elapsed;
    private uint _tick;
    private float _lastRttMs;
    private float _smoothedRttMs;
    private bool _hasSample;

    public uint Tick { get { return _tick; } }

    public float Elapsed { get { return _elapsed; } }

    public float LastRttMs { get { return _lastRttMs; } }

    public float SmoothedRttMs { get { return _smoothedRttMs; } }

    public bool HasSample { get { return _hasSample; } }

    public void Reset()
    {
        _accumulator = 0f;
        _elapsed = 0f;
        _tick = 0;
        _lastRttMs = 0f;
        _smoothedRttMs = 0f;
        _hasSample = false;
    }

    public void Advance(float deltaTime)
    {
        if (deltaTime <= 0f)
        {
            return;
        }

        _elapsed += deltaTime;
        _accumulator += deltaTime;
        while (_accumulator >= NetConstants.SnapshotInterval)
        {
            _accumulator -= NetConstants.SnapshotInterval;
            _tick++;
        }
    }

    public void UpdateRtt(float sampleMs)
    {
        if (sampleMs < 0f)
        {
            return;
        }

        _lastRttMs = sampleMs;
        if (!_hasSample)
        {
            _smoothedRttMs = sampleMs;
            _hasSample = true;
            return;
        }
        _smoothedRttMs = _smoothedRttMs + (sampleMs - _smoothedRttMs) * RttSmoothing;
    }

    public ushort SmoothedRttRounded
    {
        get
        {
            if (_smoothedRttMs <= 0f)
            {
                return 0;
            }
            if (_smoothedRttMs >= ushort.MaxValue)
            {
                return ushort.MaxValue;
            }
            return (ushort)Math.Round(_smoothedRttMs);
        }
    }
}
