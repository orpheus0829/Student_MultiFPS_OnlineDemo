using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class BombExplosionEffect : MonoBehaviour
{
    private const float LifetimeSeconds = 6f;
    private const int MaxPooledInstances = 6;
    private const string FlashObjectName = "C4_Explosion";
    private const string ExplosionChannel = "throwable_explosion";

    private static readonly Stack<BombExplosionEffect> Pool = new Stack<BombExplosionEffect>();
    private static Shader _cachedParticleShader;
    private static Texture2D _sharedParticleTexture;
    private static Material _sharedFireMaterial;
    private static Material _sharedSmokeMaterial;
    private static Material _sharedSparkMaterial;
    private static bool _sharedAssetsReady;

    private ParticleSystem _fireball;
    private ParticleSystem _smoke;
    private ParticleSystem _sparks;
    private ParticleSystem _shockwave;
    private Light _flashLight;
    private float _flashStartedAt;
    private bool _canPool;
    private System.Action _releaseHandler;

    private void Update()
    {
        if (!_flashLight || !_flashLight.enabled) return;
        float elapsed = GameplaySimulation.Time(this) - _flashStartedAt;
        float normalized = Mathf.Clamp01(1f - elapsed / 0.45f);
        _flashLight.intensity = 26000f * normalized * normalized;
        _flashLight.range = Mathf.Lerp(12f, 38f, normalized);
        if (normalized <= 0f) _flashLight.enabled = false;
    }

    public static void Spawn(Vector3 worldPosition, float scale, Component owner = null)
    {
        ThrowableEffectBase throwable = owner as ThrowableEffectBase;
        if (!GameplaySimulation.IsReplay(owner) &&
            !(throwable && throwable.IsRemoteDriven))
        {
            NetRoomFxTransport.Publish(NetRoomFxKind.Explosion, owner,
                worldPosition, Vector3.zero, scale: Mathf.Max(0.01f, scale));
        }
        SpawnInstance(worldPosition, scale, owner);
    }

    public static void ApplyRemote(Vector3 worldPosition, float scale)
    {
        SpawnInstance(worldPosition, scale, null);
    }

    private static void SpawnInstance(Vector3 worldPosition, float scale, Component owner)
    {
        float clampedScale = Mathf.Max(0.01f, scale);
        bool allowPool = !owner || GameplaySimulation.GetContext(owner) == null;

        BombExplosionEffect effect = null;
        if (allowPool)
        {
            while (Pool.Count > 0)
            {
                BombExplosionEffect candidate = Pool.Pop();
                if (candidate)
                {
                    effect = candidate;
                    break;
                }
            }
        }

        Vector3 position = worldPosition + Vector3.up * 0.3f;
        if (effect)
        {
            effect.transform.position = position;
            effect._canPool = true;
            effect.Replay(clampedScale, owner);
            return;
        }

        GameObject root = new GameObject(FlashObjectName);
        if (owner)
        {
            SceneManager.MoveGameObjectToScene(root, GameplaySimulation.GetScene(owner));
        }
        root.transform.position = position;
        effect = root.AddComponent<BombExplosionEffect>();
        effect._canPool = allowPool;
        effect._releaseHandler = effect.ReturnToPool;
        effect.Build(clampedScale);
    }

    private void Build(float scale)
    {
        EnsureSharedAssets();
        _fireball = CreateSystem("Fireball", _sharedFireMaterial);
        _smoke = CreateSystem("Smoke", _sharedSmokeMaterial);
        _sparks = CreateSystem("Sparks", _sharedSparkMaterial);
        _shockwave = CreateSystem("Shockwave", _sharedFireMaterial);
        _shockwave.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        _flashLight = gameObject.AddComponent<Light>();
        _flashLight.type = LightType.Point;
        _flashLight.color = new Color(1f, 0.31f, 0.055f, 1f);
        _flashLight.shadows = LightShadows.None;
        ApplyScale(scale);
        PlayParticles();
        AttachLifetime(null);
    }

    private void Replay(float scale, Component owner)
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }
        if (owner)
        {
            Scene ownerScene = GameplaySimulation.GetScene(owner);
            if (ownerScene.IsValid() && gameObject.scene != ownerScene)
            {
                SceneManager.MoveGameObjectToScene(gameObject, ownerScene);
            }
        }
        ApplyScale(scale);
        PlayParticles();
        AttachLifetime(owner);
    }

    private void AttachLifetime(Component owner)
    {
        ThrowableEffectLifetime lifetime = ThrowableEffectLifetime.Attach(
            gameObject, LifetimeSeconds, owner, ExplosionChannel);
        if (lifetime && _canPool && _releaseHandler != null)
        {
            lifetime.SetReleaseHandler(_releaseHandler);
        }
    }

    private void ReturnToPool()
    {
        if (!this) return;
        if (_flashLight) _flashLight.enabled = false;
        StopParticles();
        if (_canPool && Pool.Count < MaxPooledInstances)
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
            Pool.Push(this);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void ApplyScale(float scale)
    {
        if (_fireball)
        {
            ParticleSystem.MainModule main = _fireball.main;
            main.duration = 1.2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f * scale, 11f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(4f * scale, 10f * scale);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.78f, 0.14f, 1f),
                new Color(1f, 0.08f, 0.01f, 0.92f));
            main.maxParticles = 100;

            ParticleSystem.ShapeModule shape = _fireball.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1.7f * scale;

            SetBurst(_fireball, 86);
            SetFadeGradient(
                _fireball,
                new Color(1f, 0.82f, 0.18f, 1f),
                new Color(0.72f, 0.04f, 0.005f, 0f));
        }

        if (_smoke)
        {
            ParticleSystem.MainModule main = _smoke.main;
            main.duration = 2.8f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.6f, 4.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f * scale, 7f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(5f * scale, 13f * scale);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.24f, 0.21f, 0.18f, 0.8f),
                new Color(0.055f, 0.05f, 0.045f, 0.72f));
            main.gravityModifier = -0.22f;
            main.maxParticles = 80;

            ParticleSystem.ShapeModule shape = _smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 2.1f * scale;

            SetBurst(_smoke, 58);
            SetFadeGradient(
                _smoke,
                new Color(0.25f, 0.2f, 0.16f, 0.72f),
                new Color(0.03f, 0.03f, 0.03f, 0f));
        }

        if (_sparks)
        {
            ParticleSystem.MainModule main = _sparks.main;
            main.duration = 1.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(12f * scale, 30f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f * scale, 0.38f * scale);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.92f, 0.42f, 1f),
                new Color(1f, 0.2f, 0.015f, 1f));
            main.gravityModifier = 1.6f;
            main.maxParticles = 180;

            ParticleSystem.ShapeModule shape = _sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.9f * scale;

            SetBurst(_sparks, 150);
            SetFadeGradient(
                _sparks,
                new Color(1f, 0.9f, 0.32f, 1f),
                new Color(1f, 0.08f, 0.005f, 0f));
        }

        if (_shockwave)
        {
            ParticleSystem.MainModule main = _shockwave.main;
            main.duration = 0.7f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(22f * scale, 32f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(1.2f * scale, 2.8f * scale);
            main.startColor = new Color(1f, 0.56f, 0.09f, 0.82f);
            main.maxParticles = 100;

            ParticleSystem.ShapeModule shape = _shockwave.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 1.3f * scale;
            shape.radiusThickness = 0f;

            SetBurst(_shockwave, 84);
            SetFadeGradient(
                _shockwave,
                new Color(1f, 0.72f, 0.18f, 0.82f),
                new Color(1f, 0.1f, 0.01f, 0f));
        }

        if (_flashLight)
        {
            _flashLight.intensity = 26000f * scale;
            _flashLight.range = 38f * scale;
            _flashLight.enabled = true;
            _flashStartedAt = GameplaySimulation.Time(this);
        }
    }

    private void PlayParticles()
    {
        PlaySystem(_fireball);
        PlaySystem(_smoke);
        PlaySystem(_sparks);
        PlaySystem(_shockwave);
    }

    private void StopParticles()
    {
        StopSystem(_fireball);
        StopSystem(_smoke);
        StopSystem(_sparks);
        StopSystem(_shockwave);
    }

    private static void PlaySystem(ParticleSystem particles)
    {
        if (!particles) return;
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        particles.Play(true);
    }

    private static void StopSystem(ParticleSystem particles)
    {
        if (!particles) return;
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private ParticleSystem CreateSystem(string objectName, Material material)
    {
        GameObject child = new GameObject(objectName);
        child.transform.SetParent(transform, false);
        ParticleSystem particles = child.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = particles.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.None;

        ParticleSystemRenderer particleRenderer =
            child.GetComponent<ParticleSystemRenderer>();
        particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        particleRenderer.material = material;
        return particles;
    }

    private static void SetBurst(ParticleSystem particles, short count)
    {
        ParticleSystem.EmissionModule emission = particles.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, count) });
    }

    private static void SetFadeGradient(
        ParticleSystem particles,
        Color startColor,
        Color endColor)
    {
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(startColor, 0f),
                new GradientColorKey(endColor, 1f)
            },
            new[]
            {
                new GradientAlphaKey(startColor.a, 0f),
                new GradientAlphaKey(endColor.a, 1f)
            });
        ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
        color.enabled = true;
        color.color = new ParticleSystem.MinMaxGradient(gradient);
    }

    private static void EnsureSharedAssets()
    {
        if (_sharedAssetsReady) return;
        _sharedAssetsReady = true;

        _cachedParticleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (!_cachedParticleShader)
        {
            _cachedParticleShader = Shader.Find("Particles/Standard Unlit");
        }
        if (!_cachedParticleShader)
        {
            _cachedParticleShader = Shader.Find("Sprites/Default");
        }
        if (!_cachedParticleShader)
        {
            return;
        }

        _sharedParticleTexture = CreateSoftParticleTexture();
        _sharedFireMaterial = CreateSharedMaterial("C4 Fire", new Color(1f, 0.22f, 0.015f, 1f));
        _sharedSmokeMaterial = CreateSharedMaterial("C4 Smoke", new Color(0.12f, 0.1f, 0.085f, 0.78f));
        _sharedSparkMaterial = CreateSharedMaterial("C4 Sparks", new Color(1f, 0.58f, 0.08f, 1f));
    }

    private static Material CreateSharedMaterial(string materialName, Color color)
    {
        Material material = new Material(_cachedParticleShader);
        material.name = materialName;
        material.color = color;
        material.mainTexture = _sharedParticleTexture;
        if (material.HasProperty("_BaseMap"))
        {
            material.SetTexture("_BaseMap", _sharedParticleTexture);
        }
        material.renderQueue = 3100;
        return material;
    }

    private static Texture2D CreateSoftParticleTexture()
    {
        const int size = 64;
        Texture2D texture = new Texture2D(
            size,
            size,
            TextureFormat.RGBA32,
            false,
            true);
        texture.name = "C4 Explosion Soft Particle";
        texture.wrapMode = TextureWrapMode.Clamp;
        Color[] pixels = new Color[size * size];
        Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
        float inverseRadius = 2f / size;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float distance = Vector2.Distance(new Vector2(x, y), center) * inverseRadius;
                float alpha = Mathf.Clamp01(1f - distance);
                alpha = alpha * alpha * (3f - 2f * alpha);
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return texture;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCachedAssets()
    {
        Pool.Clear();
        _cachedParticleShader = null;
        _sharedParticleTexture = null;
        _sharedFireMaterial = null;
        _sharedSmokeMaterial = null;
        _sharedSparkMaterial = null;
        _sharedAssetsReady = false;
    }
}
