using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[ExecuteAlways]
[RequireComponent(typeof(CanvasRenderer))]
public sealed class RadialSliceGraphic : MaskableGraphic
{
    [SerializeField, Min(1)] private int _sliceCount = 6;
    [SerializeField, Min(0)] private int _sliceIndex;
    [SerializeField, Range(0f, 0.8f)] private float _innerRadius = 0.26f;
    [SerializeField, Range(0f, 15f)] private float _gapDegrees = 3.5f;
    [SerializeField, Range(0f, 24f)] private float _cornerRadius = 10f;
    [SerializeField] private Color _highlightColor = new Color(0.9f, 0.95f, 1f, 0.82f);
    private float _highlight;
    private float _spread;
    private readonly List<Vector2> _outline = new List<Vector2>();
    private readonly List<Vector2> _rounded = new List<Vector2>();

    public void Configure(int index, int count)
    {
        _sliceCount = Mathf.Max(1, count);
        _sliceIndex = index;
        SetVerticesDirty();
    }

    public void SetHighlight(float amount, float spread)
    {
        amount = Mathf.Clamp01(amount);
        spread = Mathf.Clamp01(spread);
        if (Mathf.Approximately(_highlight, amount) && Mathf.Approximately(_spread, spread))
        {
            return;
        }
        _highlight = amount;
        _spread = spread;
        SetVerticesDirty();
    }

    public static int FindSlice(Vector2 pointer, int count, float deadZone)
    {
        if (count < 1 || pointer.magnitude < deadZone)
        {
            return -1;
        }
        float angle = Mathf.Repeat(Mathf.Atan2(pointer.x, pointer.y) * Mathf.Rad2Deg + 180f / count, 360f);
        return Mathf.Min(count - 1, Mathf.FloorToInt(angle / (360f / count)));
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        float radius = Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) * 0.5f;
        if (radius <= 0f)
        {
            return;
        }
        _outline.Clear();
        _rounded.Clear();
        float step = 360f / Mathf.Max(1, _sliceCount);
        float half = Mathf.Max(0.1f, step - Mathf.Min(_gapDegrees, step * 0.2f)) * 0.5f;
        float center = 90f - _sliceIndex * step;
        int segments = Mathf.Max(4, Mathf.CeilToInt(half / 4f));
        for (int i = 0; i <= segments; i++)
        {
            _outline.Add(Point(center - half + 2f * half * i / segments, radius));
        }
        for (int i = segments; i >= 0; i--)
        {
            _outline.Add(Point(center - half + 2f * half * i / segments, radius * _innerRadius));
        }
        for (int i = 0; i < _outline.Count; i++)
        {
            Vector2 previous = _outline[(i + _outline.Count - 1) % _outline.Count];
            Vector2 current = _outline[i];
            Vector2 next = _outline[(i + 1) % _outline.Count];
            float cut = Mathf.Min(_cornerRadius, Mathf.Min((previous - current).magnitude,
                (next - current).magnitude) * 0.4f);
            Vector2 a = Vector2.MoveTowards(current, previous, cut);
            Vector2 b = Vector2.MoveTowards(current, next, cut);
            for (int j = 0; j < 4; j++)
            {
                float t = j / 3f;
                _rounded.Add((1f - t) * (1f - t) * a + 2f * t * (1f - t) * current + t * t * b);
            }
        }
        Vector2 pivot = rectTransform.rect.center;
        List<int> remaining = new List<int>(_rounded.Count);
        Vector2 waveOrigin = Point(center, radius * _innerRadius);
        for (int i = 0; i < _rounded.Count; i++)
        {
            float distance = Vector2.Distance(_rounded[i], waveOrigin) / (radius * 1.3f);
            float wave = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_spread - distance) * 8f));
            vh.AddVert(_rounded[i] + pivot, Color.Lerp(color, _highlightColor, _highlight * wave), Vector2.zero);
            remaining.Add(i);
        }
        int attempts = remaining.Count * remaining.Count;
        while (remaining.Count > 2 && attempts-- > 0)
        {
            bool clipped = false;
            for (int i = 0; i < remaining.Count; i++)
            {
                int a = remaining[(i + remaining.Count - 1) % remaining.Count];
                int b = remaining[i];
                int c = remaining[(i + 1) % remaining.Count];
                if (Cross(_rounded[b] - _rounded[a], _rounded[c] - _rounded[b]) <= 0.0001f)
                {
                    continue;
                }
                bool contains = false;
                for (int j = 0; j < remaining.Count; j++)
                {
                    int p = remaining[j];
                    if (p != a && p != b && p != c && Inside(_rounded[p], _rounded[a], _rounded[b], _rounded[c]))
                    {
                        contains = true;
                        break;
                    }
                }
                if (contains)
                {
                    continue;
                }
                vh.AddTriangle(a, b, c);
                remaining.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped)
            {
                break;
            }
        }
    }

    private static Vector2 Point(float degrees, float radius)
    {
        return new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad)) * radius;
    }

    private static float Cross(Vector2 a, Vector2 b)
    {
        return a.x * b.y - a.y * b.x;
    }

    private static bool Inside(Vector2 point, Vector2 a, Vector2 b, Vector2 c)
    {
        return Cross(b - a, point - a) > 0.0001f && Cross(c - b, point - b) > 0.0001f &&
            Cross(a - c, point - c) > 0.0001f;
    }
}
