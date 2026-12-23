using UnityEngine;
using UnityEngine.AI;

public sealed class AICoverEvaluator
{
    private const int CandidateCount = 24;
    private const float CandidateSampleDistance = 1.25f;
    private const float PeekSampleDistance = 0.75f;
    private readonly RaycastHit[] _hits = new RaycastHit[16];
    private readonly NavMeshPath _path = new NavMeshPath();
    private readonly NavMeshPath _peekPath = new NavMeshPath();

    public bool TryFind(
        Vector3 origin,
        Vector3 threat,
        float radius,
        LayerMask mask,
        float preferredRange,
        CharacterHealth threatActor,
        out Vector3 bestPosition,
        out Vector3 bestPeekPosition)
    {
        bestPosition = origin;
        bestPeekPosition = origin;
        if (!NavMesh.SamplePosition(origin, out NavMeshHit start, 1.5f, NavMesh.AllAreas))
        {
            return false;
        }

        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < CandidateCount; i++)
        {
            float angle = i * 360f / CandidateCount;
            float distance = Mathf.Lerp(radius * 0.35f, radius, (i % 4) / 3f);
            Vector3 raw = origin + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance;
            if (!NavMesh.SamplePosition(
                    raw,
                    out NavMeshHit sample,
                    CandidateSampleDistance,
                    NavMesh.AllAreas) ||
                !NavMesh.CalculatePath(
                    start.position,
                    sample.position,
                    NavMesh.AllAreas,
                    _path) ||
                _path.status != NavMeshPathStatus.PathComplete)
            {
                continue;
            }

            float pathLength = CalculatePathLength(_path);
            if (pathLength > radius * 1.8f ||
                Vector3.Distance(sample.position, threat) <
                Mathf.Max(2.5f, preferredRange * 0.25f))
            {
                continue;
            }

            Vector3 eye = sample.position + Vector3.up * 1.15f;
            Vector3 toThreat = threat + Vector3.up * 1.15f - eye;
            if (!HasBlockingHit(eye, toThreat, mask, threatActor))
            {
                continue;
            }

            Vector3 peekPosition = FindPeekPosition(sample.position, threat, mask, threatActor);
            if (Vector3.SqrMagnitude(peekPosition - sample.position) <= 0.05f)
            {
                continue;
            }

            float range = 1f - Mathf.Clamp01(
                Mathf.Abs(Vector3.Distance(sample.position, threat) - preferredRange) /
                Mathf.Max(1f, preferredRange));
            float travel = 1f - Mathf.Clamp01(pathLength / Mathf.Max(1f, radius * 1.6f));
            float score = range * 0.55f + travel * 0.45f;
            if (score > bestScore)
            {
                bestScore = score;
                bestPosition = sample.position;
                bestPeekPosition = peekPosition;
            }
        }
        return bestScore > float.NegativeInfinity;
    }

    private Vector3 FindPeekPosition(
        Vector3 coverPosition,
        Vector3 threat,
        LayerMask mask,
        CharacterHealth threatActor)
    {
        Vector3 away = coverPosition - threat;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
        {
            return coverPosition;
        }

        Vector3 side = Vector3.Cross(Vector3.up, away.normalized);
        for (int step = 0; step < 2; step++)
        {
            float offset = step == 0 ? 0.9f : 1.5f;
            for (int direction = -1; direction <= 1; direction += 2)
            {
                Vector3 raw = coverPosition + side * direction * offset;
                if (!NavMesh.SamplePosition(
                        raw,
                        out NavMeshHit sample,
                        PeekSampleDistance,
                        NavMesh.AllAreas) ||
                    !NavMesh.CalculatePath(
                        coverPosition,
                        sample.position,
                        NavMesh.AllAreas,
                        _peekPath) ||
                    _peekPath.status != NavMeshPathStatus.PathComplete ||
                    CalculatePathLength(_peekPath) > 3.2f)
                {
                    continue;
                }

                Vector3 eye = sample.position + Vector3.up * 1.35f;
                Vector3 toThreat = threat + Vector3.up * 1.15f - eye;
                if (!HasBlockingHit(eye, toThreat, mask, threatActor))
                {
                    return sample.position;
                }
            }
        }

        return coverPosition;
    }

    private bool HasBlockingHit(
        Vector3 origin,
        Vector3 direction,
        LayerMask mask,
        CharacterHealth threatActor)
    {
        int count = Physics.RaycastNonAlloc(
            origin,
            direction.normalized,
            _hits,
            direction.magnitude,
            mask,
            QueryTriggerInteraction.Ignore);
        float nearestDistance = float.PositiveInfinity;
        Transform nearest = null;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _hits[i];
            if (!hit.transform || hit.distance >= nearestDistance)
            {
                continue;
            }

            if (threatActor && hit.transform.IsChildOf(threatActor.transform))
            {
                continue;
            }

            if (hit.transform.GetComponentInParent<CharacterHealth>() ||
                hit.transform.GetComponentInParent<DoorRotationInteraction>())
            {
                continue;
            }
            nearestDistance = hit.distance;
            nearest = hit.transform;
        }

        return nearest && (!threatActor || !nearest.IsChildOf(threatActor.transform));
    }

    private static float CalculatePathLength(NavMeshPath path)
    {
        float length = 0f;
        Vector3[] corners = path.corners;
        for (int i = 1; i < corners.Length; i++)
        {
            length += Vector3.Distance(corners[i - 1], corners[i]);
        }
        return length;
    }
}
