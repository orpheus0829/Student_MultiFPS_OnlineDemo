using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class ThrowableEffectLifetime : MonoBehaviour
{
    private float _expiresAt;
    private bool _initialized;
    private bool _returnToPool;
    private System.Action _releaseHandler;

    public void SetReleaseHandler(System.Action handler)
    {
        _releaseHandler = handler;
    }

    public static ThrowableEffectLifetime Attach(GameObject instance, float duration,
        Component owner = null, string channel = "throwable_effect", bool returnToPool = false)
    {
        if (!instance)
        {
            return null;
        }

        ThrowableEffectLifetime lifetime = instance.GetComponent<ThrowableEffectLifetime>();
        if (!lifetime)
        {
            lifetime = instance.AddComponent<ThrowableEffectLifetime>();
        }
        lifetime.Initialize(duration, owner, channel, returnToPool);
        return lifetime;
    }

    public void Initialize(float duration, Component owner = null,
        string channel = "throwable_effect", bool returnToPool = false)
    {
        _returnToPool = returnToPool;
        if (owner)
        {
            Scene ownerScene = GameplaySimulation.GetScene(owner);
            if (ownerScene.IsValid() && gameObject.scene != ownerScene)
            {
                SceneManager.MoveGameObjectToScene(gameObject, ownerScene);
            }
            if (returnToPool) GameplaySimulation.RegisterPresentation(owner, gameObject);
            else GameplaySimulation.RegisterSpawn(owner, gameObject, channel);
        }
        SetDuration(duration);
    }

    public void SetDuration(float duration)
    {
        _expiresAt = GameplaySimulation.Time(this) + Mathf.Max(0.01f, duration);
        _initialized = true;
    }

    public void Expire()
    {
        if (this)
        {
            ReleaseObject();
        }
    }

    private void Update()
    {
        if (_initialized && GameplaySimulation.Time(this) >= _expiresAt)
        {
            ReleaseObject();
        }
    }

    private void ReleaseObject()
    {
        _initialized = false;
        System.Action handler = _releaseHandler;
        if (handler != null)
        {
            _releaseHandler = null;
            handler();
            return;
        }
        if (_returnToPool && ObjectPool.instance)
        {
            ObjectPool.instance.Despawn(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }
}
