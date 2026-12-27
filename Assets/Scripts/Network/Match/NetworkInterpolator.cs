using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NetworkInterpolator : MonoBehaviour
{
    private struct Sample
    {
        public float Time;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    private sealed class Track
    {
        public readonly List<Sample> Samples = new List<Sample>();
        public Vector3 LatestPosition;
        public Quaternion LatestRotation;
        public NetLobbyPoseState LatestPose = NetLobbyPoseState.Default;
        public bool HasValue;
    }

    private const float SmoothRate = 14f;
    private const float SnapDistance = 6f;
    private const float MaxExtrapolationSpeed = 30f;

    private readonly Dictionary<int, Track> _tracks = new Dictionary<int, Track>();
    private readonly List<int> _keys = new List<int>();
    private NetEntityRegistry _registry;
    private NetworkMgr _manager;
    private int _localSlot = -1;

    public int TrackedCount { get { return _tracks.Count; } }
    public bool SkipLocalPlayer { get; set; }

    private void OnEnable()
    {
        _registry = GetComponent<NetEntityRegistry>();
        _manager = NetworkMgr.Existing != null ? NetworkMgr.Existing : NetworkMgr.instance;
        if (_manager != null)
        {
            _manager.StateChanged += HandleStateChanged;
        }
    }

    private void OnDisable()
    {
        if (_manager != null)
        {
            _manager.StateChanged -= HandleStateChanged;
            _manager = null;
        }
        Clear();
    }

    private void Update()
    {
        if (_manager == null || !_manager.IsClient ||
            _manager.State != NetworkState.InMatch || _registry == null)
        {
            return;
        }
        if (_localSlot < 0)
        {
            MatchManager match = MatchManager.Instance;
            MatchParticipant local = match ? match.LocalParticipant : null;
            if (local != null)
            {
                _localSlot = local.Slot;
            }
        }
        float rate = 1f - Mathf.Exp(-SmoothRate * Time.unscaledDeltaTime);
        float renderTime = Time.unscaledTime - NetConstants.InterpolationDelay;
        _keys.Clear();
        foreach (KeyValuePair<int, Track> pair in _tracks)
        {
            _keys.Add(pair.Key);
        }
        for (int i = 0; i < _keys.Count; i++)
        {
            int slot = _keys[i];
            Track track = _tracks[slot];
            if (!track.HasValue || !_registry.TryGet(slot, out GameObject actor) || !actor)
            {
                continue;
            }
            if (IsDeadActor(actor))
            {
                continue;
            }
            Transform transform = actor.transform;
            bool local = slot == _localSlot;
            if (local && SkipLocalPlayer)
            {
                continue;
            }
            Vector3 before = transform.position;
            Vector3 position;
            Quaternion rotation;
            if (local)
            {
                position = track.LatestPosition;
                rotation = track.LatestRotation;
            }
            else
            {
                Evaluate(track, renderTime, out position, out rotation);
            }
            if ((transform.position - position).sqrMagnitude > SnapDistance * SnapDistance)
            {
                if (local)
                {
                    transform.position = position;
                }
                else
                {
                    transform.SetPositionAndRotation(position, rotation);
                }
                if (!local)
                {
                    DriveAnimation(actor, before, track.LatestPose);
                }
                continue;
            }
            transform.position = Vector3.Lerp(transform.position, position, rate);
            if (!local)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, rotation, rate);
                DriveAnimation(actor, before, track.LatestPose);
            }
        }
    }

    private static void DriveAnimation(GameObject actor, Vector3 previousPosition, NetLobbyPoseState pose)
    {
        if (!actor) return;
        Vector3 velocity = (actor.transform.position - previousPosition) /
            Mathf.Max(0.0001f, Time.unscaledDeltaTime);
        LobbyPlayerAnimationCtrl.DriveFromVelocity(actor, velocity, pose);
    }

    private static bool IsDeadActor(GameObject actor)
    {
        if (actor.TryGetComponent(out PlayerLifeCtrl life) && life.IsDead)
        {
            return true;
        }
        return actor.TryGetComponent(out CharacterHealth health) && health.IsDead;
    }

    private static void Evaluate(Track track, float renderTime,
        out Vector3 position, out Quaternion rotation)
    {
        List<Sample> samples = track.Samples;
        if (samples.Count == 0)
        {
            position = track.LatestPosition;
            rotation = track.LatestRotation;
            return;
        }
        if (renderTime <= samples[0].Time)
        {
            position = samples[0].Position;
            rotation = samples[0].Rotation;
            return;
        }
        int last = samples.Count - 1;
        if (renderTime >= samples[last].Time)
        {
            position = samples[last].Position;
            rotation = samples[last].Rotation;
            float stale = renderTime - samples[last].Time;
            if (last > 0 && stale <= NetConstants.ExtrapolationLimit)
            {
                float delta = samples[last].Time - samples[last - 1].Time;
                if (delta > 0.0001f)
                {
                    Vector3 velocity = (samples[last].Position -
                        samples[last - 1].Position) / delta;
                    velocity = Vector3.ClampMagnitude(velocity, MaxExtrapolationSpeed);
                    position += velocity * stale;
                }
            }
            return;
        }
        for (int i = 0; i < last; i++)
        {
            Sample from = samples[i];
            Sample to = samples[i + 1];
            if (renderTime > to.Time)
            {
                continue;
            }
            float duration = to.Time - from.Time;
            float t = duration > 0.0001f
                ? Mathf.Clamp01((renderTime - from.Time) / duration) : 1f;
            position = Vector3.Lerp(from.Position, to.Position, t);
            rotation = Quaternion.Slerp(from.Rotation, to.Rotation, t);
            return;
        }
        position = samples[last].Position;
        rotation = samples[last].Rotation;
    }

    public void SetTarget(byte slot, Vector3 position, ushort yaw)
    {
        SetTarget(slot, position, yaw, NetLobbyPoseState.Default);
    }

    public void SetTarget(byte slot, Vector3 position, ushort yaw, NetLobbyPoseState pose)
    {
        if (!_tracks.TryGetValue(slot, out Track track))
        {
            track = new Track();
            _tracks[slot] = track;
        }
        Sample sample = new Sample
        {
            Time = Time.unscaledTime,
            Position = position,
            Rotation = Quaternion.Euler(0f, NetProtocol.DequantizeYaw(yaw), 0f)
        };
        track.Samples.Add(sample);
        if (track.Samples.Count > NetConstants.SnapshotBufferSize)
        {
            track.Samples.RemoveAt(0);
        }
        track.LatestPosition = sample.Position;
        track.LatestRotation = sample.Rotation;
        track.LatestPose = pose;
        track.HasValue = true;
    }

    public void RemoveTarget(byte slot)
    {
        _tracks.Remove(slot);
    }

    public void Clear()
    {
        _tracks.Clear();
        _localSlot = -1;
        SkipLocalPlayer = false;
    }

    private void HandleStateChanged(NetworkState previous, NetworkState current)
    {
        if (current != NetworkState.InMatch)
        {
            Clear();
        }
    }
}
