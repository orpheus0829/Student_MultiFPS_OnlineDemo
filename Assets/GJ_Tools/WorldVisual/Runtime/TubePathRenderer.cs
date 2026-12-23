using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class TubePathRenderer : MonoBehaviour
{
    private const float PointEpsilonSquared = 0.000000000001f;
    private const float DirectionEpsilonSquared = 0.00000001f;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    [Header("圆管")]
    [SerializeField, Min(0f), InspectorName("世界直径（米）")] private float _width = 0.0012f;
    [SerializeField, Range(3, 32), InspectorName("截面边数")] private int _radialSegments = 12;
    [SerializeField, InspectorName("颜色")] private Color _color = Color.white;
    [SerializeField, InspectorName("材质")] private Material _sharedMaterial;
    [SerializeField, InspectorName("显示")] private bool _isVisible = true;
    [SerializeField, HideInInspector] private List<Vector3> _positions = new List<Vector3>(32);
    [SerializeField, HideInInspector] private MeshFilter _meshFilter;
    [SerializeField, HideInInspector] private MeshRenderer _meshRenderer;
    [SerializeField, HideInInspector] private Mesh _mesh;

    private readonly List<Vector3> _compactPositions = new List<Vector3>(32);
    private readonly List<Vector3> _vertices = new List<Vector3>(512);
    private readonly List<Vector3> _normals = new List<Vector3>(512);
    private readonly List<Vector2> _uvs = new List<Vector2>(512);
    private readonly List<int> _triangles = new List<int>(2048);
    private MaterialPropertyBlock _propertyBlock;
    private Vector2[] _circle;
    private Matrix4x4 _worldToLocal;
    private Matrix4x4 _normalToLocal;
    private Matrix4x4 _lastLocalToWorld;
    private Vector3 _firstNormal;
    private Vector3 _firstTangent;
    private Vector3 _minimum;
    private Vector3 _maximum;
    private bool _hasFrame;
    private bool _needsRebuild;

    public float Width
    {
        get
        {
            return _width;
        }
        set
        {
            if (!float.IsFinite(value) || value < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "圆管直径必须为有效的非负数。");
            }
            if (_width == value)
            {
                return;
            }
            _width = value;
            RebuildMesh();
        }
    }

    public int RadialSegments
    {
        get
        {
            return _radialSegments;
        }
        set
        {
            int segments = Mathf.Clamp(value, 3, 32);
            if (_radialSegments == segments)
            {
                return;
            }
            _radialSegments = segments;
            RebuildMesh();
        }
    }

    public Color Color
    {
        get
        {
            return _color;
        }
        set
        {
            _color = value;
            RefreshStyle();
        }
    }

    public Material SharedMaterial
    {
        get
        {
            return _sharedMaterial;
        }
        set
        {
            _sharedMaterial = value;
            RefreshStyle();
        }
    }

    public int PositionCount
    {
        get
        {
            return _positions.Count;
        }
    }

    public Mesh Mesh
    {
        get
        {
            return _mesh;
        }
    }

    public MeshRenderer MeshRenderer
    {
        get
        {
            EnsureComponents();
            return _meshRenderer;
        }
    }

    private void Awake()
    {
        EnsureComponents();
    }

    private void OnEnable()
    {
        RebuildMesh();
    }

    private void LateUpdate()
    {
        if (_needsRebuild || (_positions.Count > 0 && _lastLocalToWorld != transform.localToWorldMatrix))
        {
            RebuildMesh();
        }
    }

    private void OnDisable()
    {
        if (_meshRenderer)
        {
            _meshRenderer.enabled = false;
        }
    }

    private void OnDestroy()
    {
        if (!_mesh)
        {
            return;
        }
        if (_meshFilter && _meshFilter.sharedMesh == _mesh)
        {
            _meshFilter.sharedMesh = null;
        }
        if (Application.isPlaying)
        {
            Destroy(_mesh);
        }
        else
        {
            DestroyImmediate(_mesh);
        }
        _mesh = null;
    }

    public void SetPositions(Vector3[] worldPositions)
    {
        if (worldPositions == null)
        {
            Clear();
            return;
        }
        for (int i = 0; i < worldPositions.Length; i++)
        {
            if (!IsFinite(worldPositions[i]))
            {
                throw new ArgumentException("圆管路径必须是有效的世界坐标。", nameof(worldPositions));
            }
        }
        _positions.Clear();
        for (int i = 0; i < worldPositions.Length; i++)
        {
            _positions.Add(worldPositions[i]);
        }
        RebuildMesh();
    }

    public Vector3 GetPosition(int index)
    {
        return _positions[index];
    }

    public void SetVisible(bool visible)
    {
        _isVisible = visible;
        RefreshVisibility();
    }

    public void Clear()
    {
        _positions.Clear();
        _compactPositions.Clear();
        _hasFrame = false;
        ClearMesh();
    }

    private void EnsureComponents()
    {
        if (!_meshFilter)
        {
            TryGetComponent(out _meshFilter);
        }
        if (!_meshRenderer)
        {
            TryGetComponent(out _meshRenderer);
        }
        if (!_mesh)
        {
            _mesh = new Mesh();
            _mesh.name = "TubePathRenderer";
            _mesh.hideFlags = HideFlags.HideAndDontSave;
            _mesh.MarkDynamic();
        }
        if (_meshFilter && _meshFilter.sharedMesh != _mesh)
        {
            _meshFilter.sharedMesh = _mesh;
        }
    }

    private void RefreshStyle()
    {
        EnsureComponents();
        if (!_meshRenderer)
        {
            return;
        }
        if (_meshRenderer.sharedMaterial != _sharedMaterial)
        {
            _meshRenderer.sharedMaterial = _sharedMaterial;
        }
        if (_propertyBlock == null)
        {
            _propertyBlock = new MaterialPropertyBlock();
        }
        _meshRenderer.GetPropertyBlock(_propertyBlock);
        _propertyBlock.SetColor(BaseColorId, _color);
        _propertyBlock.SetColor(ColorId, _color);
        _meshRenderer.SetPropertyBlock(_propertyBlock);
        RefreshVisibility();
    }

    private void RefreshVisibility()
    {
        if (_meshRenderer)
        {
            _meshRenderer.enabled = _isVisible && isActiveAndEnabled && _mesh && _mesh.vertexCount > 0;
        }
    }

    private void ClearMesh()
    {
        if (_mesh)
        {
            _mesh.Clear();
        }
        RefreshVisibility();
    }

    private void RebuildMesh()
    {
        EnsureComponents();
        _needsRebuild = false;
        _lastLocalToWorld = transform.localToWorldMatrix;
        _compactPositions.Clear();
        for (int i = 0; i < _positions.Count; i++)
        {
            Vector3 point = _positions[i];
            if (!IsFinite(point))
            {
                ClearMesh();
                return;
            }
            if (_compactPositions.Count == 0 ||
                (point - _compactPositions[_compactPositions.Count - 1]).sqrMagnitude > PointEpsilonSquared)
            {
                _compactPositions.Add(point);
            }
        }
        float determinant = _lastLocalToWorld.determinant;
        if (_compactPositions.Count < 2 || !float.IsFinite(_width) || _width <= 0f ||
            !float.IsFinite(determinant) || Mathf.Abs(determinant) <= float.Epsilon)
        {
            ClearMesh();
            return;
        }
        _worldToLocal = _lastLocalToWorld.inverse;
        _normalToLocal = _lastLocalToWorld.transpose;
        _vertices.Clear();
        _normals.Clear();
        _uvs.Clear();
        _triangles.Clear();
        PrepareCircle();
        Vector3 tangent = (_compactPositions[1] - _compactPositions[0]).normalized;
        Vector3 normal = _hasFrame ? TransportNormal(_firstNormal, _firstTangent, tangent) : CreateNormal(tangent);
        _firstNormal = normal;
        _firstTangent = tangent;
        _hasFrame = true;
        int runStart = 0;
        for (int i = 1; i < _compactPositions.Count - 1; i++)
        {
            Vector3 incoming = (_compactPositions[i] - _compactPositions[i - 1]).normalized;
            Vector3 outgoing = (_compactPositions[i + 1] - _compactPositions[i]).normalized;
            if (Vector3.Dot(incoming, outgoing) < -0.9999f)
            {
                BuildRun(runStart, i, ref tangent, ref normal);
                runStart = i;
            }
        }
        BuildRun(runStart, _compactPositions.Count - 1, ref tangent, ref normal);
        _mesh.Clear();
        IndexFormat indexFormat = _vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        if (_mesh.indexFormat != indexFormat)
        {
            _mesh.indexFormat = indexFormat;
        }
        _mesh.SetVertices(_vertices);
        _mesh.SetNormals(_normals);
        _mesh.SetUVs(0, _uvs);
        _mesh.SetTriangles(_triangles, 0, false);
        _mesh.bounds = new Bounds((_minimum + _maximum) * 0.5f, _maximum - _minimum);
        RefreshStyle();
    }

    private void PrepareCircle()
    {
        _radialSegments = Mathf.Clamp(_radialSegments, 3, 32);
        if (_circle != null && _circle.Length == _radialSegments + 1)
        {
            return;
        }
        _circle = new Vector2[_radialSegments + 1];
        for (int i = 0; i < _radialSegments; i++)
        {
            float angle = i * (2f * Mathf.PI / _radialSegments);
            _circle[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        _circle[_radialSegments] = _circle[0];
    }

    private void BuildRun(int start, int end, ref Vector3 previousTangent, ref Vector3 normal)
    {
        int firstRing = _vertices.Count;
        int previousRing = -1;
        Vector3 startTangent = Vector3.zero;
        Vector3 endTangent = Vector3.zero;
        float distance = 0f;
        for (int i = start; i <= end; i++)
        {
            Vector3 tangent = GetTangent(i, start, end);
            normal = TransportNormal(normal, previousTangent, tangent);
            previousTangent = tangent;
            Vector3 binormal = Vector3.Cross(tangent, normal).normalized;
            if (i == start)
            {
                startTangent = tangent;
            }
            else
            {
                distance += Vector3.Distance(_compactPositions[i - 1], _compactPositions[i]);
            }
            int ring = _vertices.Count;
            for (int side = 0; side <= _radialSegments; side++)
            {
                Vector3 radial = normal * _circle[side].x + binormal * _circle[side].y;
                Vector3 worldPosition = _compactPositions[i] + radial * (_width * 0.5f);
                AddVertex(_worldToLocal.MultiplyPoint3x4(worldPosition), ToLocalNormal(radial),
                    new Vector2(side / (float)_radialSegments, distance));
            }
            if (previousRing >= 0)
            {
                for (int side = 0; side < _radialSegments; side++)
                {
                    AddTriangle(previousRing + side, previousRing + side + 1, ring + side);
                    AddTriangle(previousRing + side + 1, ring + side + 1, ring + side);
                }
            }
            previousRing = ring;
            endTangent = tangent;
        }
        AddCap(firstRing, _compactPositions[start], -startTangent, true);
        AddCap(previousRing, _compactPositions[end], endTangent, false);
    }

    private Vector3 GetTangent(int index, int start, int end)
    {
        if (index == start)
        {
            return (_compactPositions[index + 1] - _compactPositions[index]).normalized;
        }
        if (index == end)
        {
            return (_compactPositions[index] - _compactPositions[index - 1]).normalized;
        }
        Vector3 incoming = (_compactPositions[index] - _compactPositions[index - 1]).normalized;
        Vector3 outgoing = (_compactPositions[index + 1] - _compactPositions[index]).normalized;
        Vector3 combined = incoming + outgoing;
        return combined.sqrMagnitude > DirectionEpsilonSquared ? combined.normalized : incoming;
    }

    private void AddCap(int ring, Vector3 worldCenter, Vector3 worldNormal, bool start)
    {
        Vector3 normal = ToLocalNormal(worldNormal);
        int center = _vertices.Count;
        AddVertex(_worldToLocal.MultiplyPoint3x4(worldCenter), normal, Vector2.one * 0.5f);
        int capRing = _vertices.Count;
        for (int side = 0; side <= _radialSegments; side++)
        {
            AddVertex(_vertices[ring + side], normal, _circle[side] * 0.5f + Vector2.one * 0.5f);
        }
        for (int side = 0; side < _radialSegments; side++)
        {
            if (start)
            {
                AddTriangle(center, capRing + side + 1, capRing + side);
            }
            else
            {
                AddTriangle(center, capRing + side, capRing + side + 1);
            }
        }
    }

    private void AddVertex(Vector3 position, Vector3 normal, Vector2 uv)
    {
        if (_vertices.Count == 0)
        {
            _minimum = position;
            _maximum = position;
        }
        else
        {
            _minimum = Vector3.Min(_minimum, position);
            _maximum = Vector3.Max(_maximum, position);
        }
        _vertices.Add(position);
        _normals.Add(normal);
        _uvs.Add(uv);
    }

    private void AddTriangle(int first, int second, int third)
    {
        _triangles.Add(first);
        _triangles.Add(second);
        _triangles.Add(third);
    }

    private Vector3 ToLocalNormal(Vector3 worldNormal)
    {
        return _normalToLocal.MultiplyVector(worldNormal).normalized;
    }

    private static Vector3 TransportNormal(Vector3 normal, Vector3 previousTangent, Vector3 tangent)
    {
        Vector3 axis = Vector3.Cross(previousTangent, tangent);
        if (axis.sqrMagnitude > DirectionEpsilonSquared)
        {
            float angle = Mathf.Atan2(axis.magnitude, Mathf.Clamp(Vector3.Dot(previousTangent, tangent), -1f, 1f));
            normal = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis.normalized) * normal;
        }
        normal = Vector3.ProjectOnPlane(normal, tangent);
        return normal.sqrMagnitude > DirectionEpsilonSquared ? normal.normalized : CreateNormal(tangent);
    }

    private static Vector3 CreateNormal(Vector3 tangent)
    {
        Vector3 axis = Mathf.Abs(tangent.x) <= Mathf.Abs(tangent.y) && Mathf.Abs(tangent.x) <= Mathf.Abs(tangent.z)
            ? Vector3.right : Mathf.Abs(tangent.y) <= Mathf.Abs(tangent.z) ? Vector3.up : Vector3.forward;
        return Vector3.ProjectOnPlane(axis, tangent).normalized;
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }

    private void OnValidate()
    {
        _width = float.IsFinite(_width) ? Mathf.Max(0f, _width) : 0.0012f;
        _radialSegments = Mathf.Clamp(_radialSegments, 3, 32);
        _needsRebuild = true;
    }
}
