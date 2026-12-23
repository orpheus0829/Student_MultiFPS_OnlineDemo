using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class TriggerVeilVisual : MonoBehaviour
{
    private static readonly int WorldBottomYId = Shader.PropertyToID("_WorldBottomY");
    private static readonly int WorldHeightId = Shader.PropertyToID("_WorldHeight");

    [Header("结界来源")]
    [SerializeField] private Collider _sourceCollider;
    [SerializeField] private Material _material;

    [Header("显示")]
    [SerializeField] private bool _isVisible = true;

    [SerializeField, HideInInspector] private Transform _visualRoot;
    [SerializeField, HideInInspector] private MeshFilter _meshFilter;
    [SerializeField, HideInInspector] private MeshRenderer _meshRenderer;

    private MaterialPropertyBlock _propertyBlock;

    public Collider SourceCollider
    {
        get
        {
            return _sourceCollider;
        }
    }

    public Material Material
    {
        get
        {
            return _material;
        }
    }

    public Transform VisualRoot
    {
        get
        {
            return _visualRoot;
        }
    }

    public MeshFilter MeshFilter
    {
        get
        {
            return _meshFilter;
        }
    }

    public MeshRenderer MeshRenderer
    {
        get
        {
            return _meshRenderer;
        }
    }

    public bool IsVisible
    {
        get
        {
            return _isVisible;
        }
    }

    private void Reset()
    {
        TryGetComponent(out _sourceCollider);
    }

    private void Awake()
    {
        CacheSourceCollider();
    }

    private void OnEnable()
    {
        ApplyVisualState();
    }

    private void OnValidate()
    {
        CacheSourceCollider();
        ApplyVisualState();
    }

    public void SetVisible(bool isVisible)
    {
        _isVisible = isVisible;
        ApplyVisualState();
    }

    public void RefreshShaderBounds()
    {
        if (!_visualRoot || !_meshFilter || !_meshFilter.sharedMesh || !_meshRenderer)
        {
            return;
        }

        Bounds localBounds = _meshFilter.sharedMesh.bounds;
        Matrix4x4 localToWorld = _visualRoot.localToWorldMatrix;
        float bottomY = float.PositiveInfinity;
        float topY = float.NegativeInfinity;

        for (int x = 0; x < 2; x++)
        {
            for (int y = 0; y < 2; y++)
            {
                for (int z = 0; z < 2; z++)
                {
                    Vector3 corner = new Vector3(
                        x == 0 ? localBounds.min.x : localBounds.max.x,
                        y == 0 ? localBounds.min.y : localBounds.max.y,
                        z == 0 ? localBounds.min.z : localBounds.max.z);
                    float worldY = localToWorld.MultiplyPoint3x4(corner).y;
                    bottomY = Mathf.Min(bottomY, worldY);
                    topY = Mathf.Max(topY, worldY);
                }
            }
        }

        if (_propertyBlock == null)
        {
            _propertyBlock = new MaterialPropertyBlock();
        }

        _meshRenderer.GetPropertyBlock(_propertyBlock);
        _propertyBlock.SetFloat(WorldBottomYId, bottomY);
        _propertyBlock.SetFloat(WorldHeightId, Mathf.Max(0.001f, topY - bottomY));
        _meshRenderer.SetPropertyBlock(_propertyBlock);
    }

    public void ConfigureVisual(
        Collider sourceCollider,
        Transform visualRoot,
        MeshFilter meshFilter,
        MeshRenderer meshRenderer,
        Material material)
    {
        _sourceCollider = sourceCollider;
        _visualRoot = visualRoot;
        _meshFilter = meshFilter;
        _meshRenderer = meshRenderer;
        _material = material;
        ApplyVisualState();
    }

    private void CacheSourceCollider()
    {
        if (_sourceCollider)
        {
            return;
        }

        TryGetComponent(out _sourceCollider);
    }

    private void ApplyVisualState()
    {
        if (_meshRenderer && _material && _meshRenderer.sharedMaterial != _material)
        {
            _meshRenderer.sharedMaterial = _material;
        }

        if (_visualRoot && _visualRoot.gameObject.activeSelf != _isVisible)
        {
            _visualRoot.gameObject.SetActive(_isVisible);
        }

        RefreshShaderBounds();
    }
}
