using System;
using UnityEngine;
using UnityEngine.AI;

public sealed class AIPathNavigator
{
    private const float CornerReachedDistance = 0.65f;
    private const float DestinationSampleDistance = 1.75f;
    private const float ArrivalHeightTolerance = 1.2f;
    private readonly NavMeshPath _path = new NavMeshPath();
    private Vector3[] _corners = Array.Empty<Vector3>();
    private int _cornerIndex;
    private Vector3 _lastOrigin;
    private Vector3 _lastDestination;
    private float _nextCalculationTime;

    public bool HasPath
    {
        get
        {
            return _path.status == NavMeshPathStatus.PathComplete && _corners.Length > 0;
        }
    }

    public bool Calculate(Vector3 origin, Vector3 destination)
    {
        if (Time.time < _nextCalculationTime &&
            Vector3.Distance(origin, _lastOrigin) < 1f &&
            Vector3.Distance(destination, _lastDestination) < 0.45f)
        {
            return HasPath;
        }
        _nextCalculationTime = Time.time + 0.2f;
        _lastOrigin = origin;
        _lastDestination = destination;
        _path.ClearCorners();
        _corners = Array.Empty<Vector3>();
        _cornerIndex = 0;
        if (!NavMesh.SamplePosition(origin, out NavMeshHit start, 3f, NavMesh.AllAreas) ||
            !NavMesh.SamplePosition(
                destination,
                out NavMeshHit end,
                DestinationSampleDistance,
                NavMesh.AllAreas))
        {
            return false;
        }

        if (Vector3.Distance(destination, end.position) > DestinationSampleDistance ||
            !NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, _path) ||
            _path.status != NavMeshPathStatus.PathComplete)
        {
            return false;
        }

        _corners = _path.corners;
        _cornerIndex = _corners.Length > 1 ? 1 : 0;
        return HasPath;
    }

    public Vector3 GetDirection(Vector3 position)
    {
        if (!HasPath)
        {
            return Vector3.zero;
        }

        while (_cornerIndex < _corners.Length - 1 &&
            Vector3.Distance(position, _corners[_cornerIndex]) <= CornerReachedDistance)
        {
            _cornerIndex++;
        }

        Vector3 direction = _corners[_cornerIndex] - position;
        direction.y = 0f;
        return direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.zero;
    }

    public bool HasArrived(Vector3 position, float stoppingDistance)
    {
        if (!HasPath)
        {
            return false;
        }

        Vector3 destination = _corners[_corners.Length - 1];
        return IsWithinArrivalTolerance(position, destination, stoppingDistance);
    }

    public static bool IsWithinArrivalTolerance(
        Vector3 position, Vector3 destination, float stoppingDistance)
    {
        if (Mathf.Abs(position.y - destination.y) > ArrivalHeightTolerance)
        {
            return false;
        }

        destination.y = position.y;
        return Vector3.Distance(position, destination) <= stoppingDistance;
    }

    public bool PassesNear(Vector3 position, float radius)
    {
        if (!HasPath || _corners.Length < 2)
        {
            return false;
        }

        position.y = 0f;
        float radiusSquared = radius * radius;
        for (int i = Mathf.Max(1, _cornerIndex); i < _corners.Length; i++)
        {
            Vector3 start = _corners[i - 1];
            Vector3 end = _corners[i];
            start.y = 0f;
            end.y = 0f;
            Vector3 segment = end - start;
            float lengthSquared = segment.sqrMagnitude;
            float fraction = lengthSquared > 0.001f
                ? Mathf.Clamp01(Vector3.Dot(position - start, segment) / lengthSquared)
                : 0f;
            if ((position - (start + segment * fraction)).sqrMagnitude <= radiusSquared)
            {
                return true;
            }
        }

        return false;
    }
}
