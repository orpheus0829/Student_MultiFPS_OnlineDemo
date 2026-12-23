using System;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class ElectricPulseVisual : MonoBehaviour
{
    private ResourceScope _resources;
    private GameObject _visualPrefab;
    private GameObject _visualInstance;
    private ObjectPool _pool;
    private ElectricPulseDefinitionSO _definition;
    private Component _owner;
    private float _startedAt;
    private float _holdEnd;
    private float _sourceDiameter = 1f;
    private Vector3 _sourceRootScale = Vector3.one;
    private bool _initialized;

    public void Initialize(ElectricPulseDefinitionSO definition, Component owner)
    {
        _definition = definition;
        _owner = owner;
        _initialized = definition;
        if (_initialized)
        {
            _resources = new ResourceScope(ResourceMgr.instance);
            float totalLifetime = Mathf.Max(0.01f, _definition.VisualDuration) +
                Mathf.Max(0.1f, _definition.VisualShrinkDuration) + 0.2f;
            ThrowableEffectLifetime.Attach(
                gameObject,
                totalLifetime,
                _owner,
                "throwable_electric_visual");
            _startedAt = GameplaySimulation.Time(this);
            _ = LoadVisualAsync();
        }
    }

    private async Task LoadVisualAsync()
    {
        try
        {
            if (!_definition || string.IsNullOrWhiteSpace(_definition.VisualPrefabResourceId))
            {
                return;
            }
            _visualPrefab = await _resources.LoadAsync<GameObject>(
                _definition.VisualPrefabResourceId);
            if (!this || !_visualPrefab)
            {
                return;
            }

            _sourceDiameter = CalculateSourceDiameter(_visualPrefab);
            _sourceRootScale = _visualPrefab.transform.localScale;
            _pool = ObjectPool.instance;
            _pool?.Warmup(_visualPrefab, 1);
            _visualInstance = _pool
                ? _pool.Spawn(_visualPrefab, transform.position, Quaternion.identity)
                : Instantiate(_visualPrefab, transform.position, Quaternion.identity);
            if (!_visualInstance)
            {
                return;
            }

            _visualInstance.transform.SetParent(transform, false);
            _visualInstance.transform.localPosition = Vector3.zero;
            _visualInstance.transform.localRotation = Quaternion.identity;
            _visualInstance.transform.localScale = _sourceRootScale;
            Animator[] animators = _visualInstance.GetComponentsInChildren<Animator>(true);
            for (int index = 0; index < animators.Length; index++)
            {
                animators[index].Rebind();
                animators[index].Update(0f);
            }
            _visualInstance.transform.localScale = Vector3.zero;
            GameplaySimulation.RegisterPresentation(this, _visualInstance);
            _holdEnd = Mathf.Max(0.01f, _definition.VisualDuration);
        }
        catch (Exception exception)
        {
            if (this)
            {
                Debug.LogWarning($"{name} 无法加载闪电特效：{exception.Message}", this);
            }
        }
    }

    private static float CalculateSourceDiameter(GameObject prefab)
    {
        Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
        if (renderers == null || renderers.Length == 0)
        {
            return 1f;
        }

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }
        return Mathf.Max(0.001f, Mathf.Max(bounds.size.x,
            Mathf.Max(bounds.size.y, bounds.size.z)));
    }

    private void Update()
    {
        if (!_initialized || !_definition || !_visualInstance)
        {
            return;
        }
        float elapsed = Mathf.Max(0f, GameplaySimulation.Time(this) - _startedAt);
        float targetDiameter = _definition.PulseRadius * 2f *
            _definition.VisualRadiusMultiplier;
        float normalizedScale = targetDiameter / _sourceDiameter;
        if (elapsed <= _holdEnd)
        {
            float expand = 1f - Mathf.Exp(-_definition.VisualExpandSpeed * elapsed);
            _visualInstance.transform.localScale =
                _sourceRootScale * (normalizedScale * expand);
            return;
        }

        float progress = Mathf.Clamp01((elapsed - _holdEnd) / Mathf.Max(0.01f, _definition.VisualShrinkDuration));
        float accelerated = progress * progress * (3f - 2f * progress);
        _visualInstance.transform.localScale =
            _sourceRootScale * (normalizedScale * (1f - accelerated));
        if (progress >= 1f)
        {
            ReleaseVisual();
            Destroy(gameObject);
        }
    }

    private void ReleaseVisual()
    {
        GameObject visualInstance = _visualInstance;
        _visualInstance = null;
        if (!visualInstance)
        {
            return;
        }

        visualInstance.transform.SetParent(null, true);
        ThrowableEffectLifetime lifetime =
            visualInstance.GetComponent<ThrowableEffectLifetime>();
        if (lifetime)
        {
            lifetime.Expire();
        }
        else if (_pool)
        {
            _pool.Despawn(visualInstance);
        }
        else
        {
            Destroy(visualInstance);
        }
    }

    private void OnDisable()
    {
        ReleaseVisual();
        _resources?.Dispose();
        _resources = null;
    }
}
