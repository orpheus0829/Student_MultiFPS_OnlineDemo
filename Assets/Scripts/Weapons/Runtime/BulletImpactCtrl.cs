using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class BulletImpactCtrl : MonoBehaviour
{
    private const string DecalResourceId = "effect.impact.decal";
    private const string ConcreteResourceId = "effect.impact.texture.concrete";
    private const string MetalResourceId = "effect.impact.texture.metal";
    private const string WoodResourceId = "effect.impact.texture.wood";
    private const string DirtResourceId = "effect.impact.texture.dirt";
    private const string BrickResourceId = "effect.impact.texture.brick";
    private const string GlassResourceId = "effect.impact.texture.glass";
    private static readonly List<BulletImpactCtrl> ActiveControllers =
        new List<BulletImpactCtrl>();

    [Header("弹孔")]
    [SerializeField, Min(1)] private int _maximumDecals = 80;
    [SerializeField, Min(0.01f)] private float _decalLifetime = 5f;
    [SerializeField, Min(0f), InspectorName("结束渐隐时间")]
    private float _decalFadeDuration = 1.5f;
    [SerializeField, Min(0.01f)] private float _decalSize = 0.11f;
    [SerializeField, Min(0.001f)] private float _surfaceOffset = 0.006f;

    [Header("受伤血雾")]
    [SerializeField, Min(1), InspectorName("最多同时存在的血雾")]
    private int _maximumBloodMists = 32;

    private readonly Dictionary<ImpactSurfaceType, Texture2D> _textures =
        new Dictionary<ImpactSurfaceType, Texture2D>();
    private readonly Queue<ActiveDecal> _decals = new Queue<ActiveDecal>();
    private readonly Queue<BloodMistVisual> _bloodMists = new Queue<BloodMistVisual>();
    private ResourceMgr _resourceMgr;
    private ResourceScope _assets;
    private Task _loadTask;
    private int _loadVersion;

    public Task PreparationTask
    {
        get { return _loadTask ?? Task.CompletedTask; }
    }

    private void OnEnable()
    {
        _resourceMgr = ResourceMgr.instance;
        _assets = new ResourceScope(_resourceMgr);
        _loadTask = LoadAssetsAsync(_assets, ++_loadVersion);
        ActiveControllers.Add(this);
        GameplaySimulation.SubscribeDamage(this, HandleDamageResolved);
    }

    private void Update()
    {
        while (_bloodMists.Count > 0 &&
            (!_bloodMists.Peek() || !_bloodMists.Peek().IsAlive))
        {
            ReleaseOldestBloodMist();
        }

        float now = GameplaySimulation.Time(this);
        while (_decals.Count > 0 &&
            (!_decals.Peek().Instance || _decals.Peek().ExpireTime <= now))
        {
            ReleaseOldest();
        }

        float fadeDuration = Mathf.Min(_decalFadeDuration, _decalLifetime);
        if (fadeDuration <= 0f)
        {
            return;
        }

        foreach (ActiveDecal decal in _decals)
        {
            if (decal.Visual && now >= decal.ExpireTime - fadeDuration)
            {
                decal.Visual.SetAlpha((decal.ExpireTime - now) / fadeDuration);
            }
        }
    }

    private void OnDisable()
    {
        ActiveControllers.Remove(this);
        GameplaySimulation.UnsubscribeDamage(this, HandleDamageResolved);
        _loadVersion++;
        while (_decals.Count > 0)
        {
            ReleaseOldest();
        }
        while (_bloodMists.Count > 0)
        {
            ReleaseOldestBloodMist();
        }

        _assets?.Dispose();
        _assets = null;

        _textures.Clear();
        _loadTask = null;
    }

    public void ShowImpact(RaycastHit hit)
    {
        ShowImpact(hit.collider, hit.point, hit.normal);
    }

    public void ShowImpact(Collider hitCollider, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (!isActiveAndEnabled || !hitCollider ||
            hitCollider.GetComponentInParent<DroppedEquipmentEntity>() ||
            hitCollider.GetComponentInParent<BombEntity>() ||
            hitCollider.GetComponentInParent<ThrowableEffectBase>())
        {
            return;
        }

        ImpactSurfaceType surface = ResolveSurface(hitCollider);
        Vector3 position = hitPoint + hitNormal * _surfaceOffset;
        Quaternion rotation = Quaternion.LookRotation(hitNormal) *
            Quaternion.Euler(0f, 0f, GameplaySimulation.RangePresentation(this, 0f, 360f));
        _ = ShowImpactAsync(surface, position, rotation, hitCollider.transform, _loadVersion);
        NetRoomFxTransport.Publish(NetRoomFxKind.Impact, this,
            position, hitNormal, surface: (int)surface);
    }

    public void ShowDamageImpact(DamageResult result)
    {
        if (!isActiveAndEnabled || !BloodMistVisual.CanShow(result))
        {
            return;
        }
        _ = ShowBloodMistAsync(result.HitPoint, result.HitDirection, _loadVersion);
        NetRoomFxTransport.Publish(NetRoomFxKind.BloodMist, this,
            result.HitPoint, result.HitDirection);
    }

    public static void ApplyRemoteImpact(Vector3 position, Vector3 normal, int surface)
    {
        if (ActiveControllers.Count == 0) return;
        BulletImpactCtrl controller = ActiveControllers[0];
        if (!controller) return;
        controller.ApplyRemoteImpactInstance(position, normal, surface);
    }

    private void ApplyRemoteImpactInstance(Vector3 position, Vector3 normal, int surface)
    {
        if (!isActiveAndEnabled || normal.sqrMagnitude <= 0.000001f)
        {
            return;
        }
        ImpactSurfaceType type = (ImpactSurfaceType)Mathf.Clamp(
            surface, 0, (int)ImpactSurfaceType.Glass);
        Quaternion rotation = Quaternion.LookRotation(normal) *
            Quaternion.Euler(0f, 0f, GameplaySimulation.RangePresentation(this, 0f, 360f));
        _ = ShowImpactAsync(type, position, rotation, null, _loadVersion);
    }

    public static void ApplyRemoteBloodMist(Vector3 position, Vector3 direction)
    {
        if (ActiveControllers.Count == 0) return;
        BulletImpactCtrl controller = ActiveControllers[0];
        if (controller) controller.ApplyRemoteBloodMistInstance(position, direction);
    }

    private void ApplyRemoteBloodMistInstance(Vector3 position, Vector3 direction)
    {
        if (!isActiveAndEnabled)
        {
            return;
        }
        _ = ShowBloodMistAsync(position, direction, _loadVersion);
    }

    private void HandleDamageResolved(DamageResult result)
    {
        if (!BloodMistVisual.CanShow(result) || !result.Target)
        {
            return;
        }
        for (int i = 0; i < ActiveControllers.Count; i++)
        {
            BulletImpactCtrl controller = ActiveControllers[i];
            if (controller && controller.isActiveAndEnabled &&
                controller.gameObject.scene == result.Target.gameObject.scene)
            {
                if (controller == this)
                {
                    ShowDamageImpact(result);
                }
                return;
            }
        }
    }

    private async Task ShowBloodMistAsync(
        Vector3 position, Vector3 direction, int loadVersion)
    {
        if (_loadTask == null)
        {
            return;
        }
        try
        {
            await _loadTask;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (loadVersion != _loadVersion || !this || !isActiveAndEnabled)
        {
            return;
        }
        GameObject instance = null;
        try
        {
            instance = await _resourceMgr.InstantiateAsync(
                BloodMistVisual.ResourceId, position, Quaternion.LookRotation(
                    direction.sqrMagnitude > 0.0001f ? -direction : Vector3.up),
                GameplaySimulation.GetPreparationRoot(this));
            if (!instance)
            {
                return;
            }
            GameplaySimulation.RegisterPresentation(this, instance);
            if (loadVersion != _loadVersion || !this || !isActiveAndEnabled ||
                !instance.TryGetComponent(out BloodMistVisual visual))
            {
                _resourceMgr.ReleaseInstance(instance);
                return;
            }
            instance.transform.SetParent(null, true);
            visual.Play(position);
            while (_bloodMists.Count >= _maximumBloodMists)
            {
                ReleaseOldestBloodMist();
            }
            _bloodMists.Enqueue(visual);
        }
        catch (Exception exception)
        {
            if (instance)
            {
                _resourceMgr.ReleaseInstance(instance);
            }
            if (!(exception is OperationCanceledException))
            {
                Debug.LogError($"{name} 生成血雾失败：{exception.Message}", this);
            }
        }
    }

    private void ReleaseOldestBloodMist()
    {
        BloodMistVisual visual = _bloodMists.Dequeue();
        if (visual && _resourceMgr)
        {
            _resourceMgr.ReleaseInstance(visual.gameObject);
        }
    }

    private async Task LoadAssetsAsync(ResourceScope assets, int loadVersion)
    {
        try
        {
            await assets.LoadAsync<GameObject>(DecalResourceId);
            await assets.LoadAsync<GameObject>(BloodMistVisual.ResourceId);
            await LoadTextureAsync(assets, ImpactSurfaceType.Concrete, ConcreteResourceId, loadVersion);
            await LoadTextureAsync(assets, ImpactSurfaceType.Metal, MetalResourceId, loadVersion);
            await LoadTextureAsync(assets, ImpactSurfaceType.Wood, WoodResourceId, loadVersion);
            await LoadTextureAsync(assets, ImpactSurfaceType.Dirt, DirtResourceId, loadVersion);
            await LoadTextureAsync(assets, ImpactSurfaceType.Brick, BrickResourceId, loadVersion);
            await LoadTextureAsync(assets, ImpactSurfaceType.Glass, GlassResourceId, loadVersion);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            Debug.LogError($"{name} 加载弹孔资源失败：{exception.Message}", this);
        }
    }

    private async Task LoadTextureAsync(
        ResourceScope assets,
        ImpactSurfaceType surface,
        string resourceId,
        int loadVersion)
    {
        Texture2D texture = await assets.LoadAsync<Texture2D>(resourceId);
        if (texture && loadVersion == _loadVersion && this)
        {
            _textures[surface] = texture;
        }
    }

    private async Task ShowImpactAsync(
        ImpactSurfaceType surface,
        Vector3 position,
        Quaternion rotation,
        Transform hitTransform,
        int loadVersion)
    {
        if (_loadTask == null)
        {
            return;
        }

        try
        {
            await _loadTask;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (loadVersion != _loadVersion || !this || !isActiveAndEnabled)
        {
            return;
        }

        if (!_textures.TryGetValue(surface, out Texture2D texture))
        {
            _textures.TryGetValue(ImpactSurfaceType.Concrete, out texture);
        }
        if (!texture)
        {
            return;
        }

        GameObject instance = null;
        try
        {
            instance = await _resourceMgr.InstantiateAsync(
                DecalResourceId, position, rotation, GameplaySimulation.GetPreparationRoot(this));
            if (!instance)
            {
                return;
            }
            GameplaySimulation.RegisterPresentation(this, instance);
            if (loadVersion != _loadVersion || !this || !isActiveAndEnabled)
            {
                _resourceMgr.ReleaseInstance(instance);
                return;
            }

            if (hitTransform)
            {
                instance.transform.SetParent(hitTransform, true);
            }
            else
            {
                instance.transform.SetParent(null, true);
            }
            instance.transform.localScale = Vector3.one * _decalSize;
            BulletImpactVisual visual = null;
            if (instance.TryGetComponent(out visual))
            {
                visual.SetTexture(texture);
            }

            while (_decals.Count >= _maximumDecals)
            {
                ReleaseOldest();
            }
            _decals.Enqueue(new ActiveDecal(instance, visual,
                GameplaySimulation.Time(this) + _decalLifetime));
        }
        catch (Exception exception)
        {
            if (instance)
            {
                _resourceMgr.ReleaseInstance(instance);
            }
            if (!(exception is OperationCanceledException))
            {
                Debug.LogError($"{name} 生成弹孔失败：{exception.Message}", this);
            }
        }
    }

    private ImpactSurfaceType ResolveSurface(Collider hitCollider)
    {
        SurfaceImpactTag tag = hitCollider.GetComponentInParent<SurfaceImpactTag>();
        if (tag)
        {
            return tag.SurfaceType;
        }

        Renderer renderer = hitCollider.GetComponent<Renderer>();
        if (!renderer)
        {
            renderer = hitCollider.GetComponentInChildren<Renderer>();
        }

        string materialName = renderer && renderer.sharedMaterial
            ? renderer.sharedMaterial.name
            : hitCollider.sharedMaterial ? hitCollider.sharedMaterial.name : string.Empty;
        materialName = materialName.ToLowerInvariant();
        if (materialName.Contains("metal") || materialName.Contains("steel") ||
            materialName.Contains("iron"))
        {
            return ImpactSurfaceType.Metal;
        }
        if (materialName.Contains("wood") || materialName.Contains("timber") ||
            materialName.Contains("bark"))
        {
            return ImpactSurfaceType.Wood;
        }
        if (materialName.Contains("glass") || materialName.Contains("window"))
        {
            return ImpactSurfaceType.Glass;
        }
        if (materialName.Contains("dirt") || materialName.Contains("soil") ||
            materialName.Contains("sand") || materialName.Contains("grass"))
        {
            return ImpactSurfaceType.Dirt;
        }
        if (materialName.Contains("brick") || materialName.Contains("tile"))
        {
            return ImpactSurfaceType.Brick;
        }

        return ImpactSurfaceType.Concrete;
    }

    private void ReleaseOldest()
    {
        ActiveDecal decal = _decals.Dequeue();
        if (decal.Instance && _resourceMgr != null)
        {
            _resourceMgr.ReleaseInstance(decal.Instance);
        }
    }

    private readonly struct ActiveDecal
    {
        public GameObject Instance { get; }
        public BulletImpactVisual Visual { get; }
        public float ExpireTime { get; }

        public ActiveDecal(GameObject instance, BulletImpactVisual visual, float expireTime)
        {
            Instance = instance;
            Visual = visual;
            ExpireTime = expireTime;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        ActiveControllers.Clear();
    }
}
