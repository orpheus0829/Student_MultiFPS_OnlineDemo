using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class ThrowableEffectAudio : MonoBehaviour
{
    private readonly List<string> _loadedResourceIds = new List<string>();
    private ResourceMgr _resources;
    private AudioSource _audioSource;
    private ThrowableEffectLifetime _lifetime;
    private ThrowableAudioData _data;
    private int _version;

    public static void Play(ThrowableWeaponDefinitionSO definition, Vector3 position,
        Component registrationOwner, Transform noiseSource)
    {
        if (!definition)
        {
            return;
        }


        GameObject instance = new GameObject("投掷物特效音效");
        instance.transform.position = position;
        if (registrationOwner)
        {
            Scene ownerScene = GameplaySimulation.GetScene(registrationOwner);
            if (ownerScene.IsValid() && instance.scene != ownerScene)
            {
                SceneManager.MoveGameObjectToScene(instance, ownerScene);
            }
        }
        ThrowableEffectAudio audio = instance.AddComponent<ThrowableEffectAudio>();
        audio.Initialize(definition, registrationOwner, noiseSource);
    }

    private void Initialize(ThrowableWeaponDefinitionSO definition, Component registrationOwner, Transform noiseSource)
    {
        _data = definition.Audio;
        Transform source = noiseSource ? noiseSource : registrationOwner ? registrationOwner.transform : null;
        if (!GameplaySimulation.IsReplay(this))
        {
            AINoiseBus.Emit(transform.position, _data != null ? _data.MaxAudibleDistance : 48f, 0.75f, source);
        }
        _audioSource = gameObject.AddComponent<AudioSource>();
        _audioSource.playOnAwake = false;
        _audioSource.spatialBlend = 1f;
        _audioSource.rolloffMode = AudioRolloffMode.Logarithmic;
        _audioSource.minDistance = Mathf.Max(0.01f, _data != null ? _data.MinAudibleDistance : 2f);
        _audioSource.maxDistance = Mathf.Max(_audioSource.minDistance, _data != null ? _data.MaxAudibleDistance : 48f);
        _audioSource.dopplerLevel = 0f;
        _lifetime = ThrowableEffectLifetime.Attach(gameObject, 10f, registrationOwner,
            "throwable_audio");
        _ = LoadAndPlayAsync(++_version);
    }

    private async Task LoadAndPlayAsync(int version)
    {
        _resources = ResourceMgr.instance;
        if (!_resources || _data == null || _data.EffectSoundResourceIds == null ||
            _data.EffectSoundResourceIds.Count == 0)
        {
            if (_lifetime) _lifetime.SetDuration(0.2f);
            return;
        }

        for (int index = 0; index < _data.EffectSoundResourceIds.Count; index++)
        {
            string resourceId = _data.EffectSoundResourceIds[index];
            if (string.IsNullOrWhiteSpace(resourceId))
            {
                continue;
            }

            AudioClip clip;
            try
            {
                clip = await GameplaySimulation.AwaitAsync(this,
                    _resources.LoadAsync<AudioClip>(resourceId),
                    "ThrowableEffectAudio.await",
                    abandoned =>
                    {
                        if (abandoned && _resources)
                        {
                            _resources.Release<AudioClip>(resourceId);
                        }
                    });
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"读取投掷物特效音效失败 [{resourceId}]：{exception.Message}", this);
                continue;
            }

            if (!this || version != _version)
            {
                if (clip && _resources)
                {
                    _resources.Release<AudioClip>(resourceId);
                }
                return;
            }

            if (clip)
            {
                _loadedResourceIds.Add(resourceId);
                PlayClip(clip);
                return;
            }
        }

        if (this && _lifetime)
        {
            _lifetime.SetDuration(0.2f);
        }
    }

    private void PlayClip(AudioClip clip)
    {
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (simulation != null && simulation.PresentationSuppressed)
        {
            if (_lifetime)
            {
                _lifetime.SetDuration(0.2f);
            }
            return;
        }

        float pitch = GameplaySimulation.RangePresentation(this,
            _data.PitchRange.x, _data.PitchRange.y);
        float volume = GameplaySimulation.RangePresentation(this,
            _data.VolumeRange.x, _data.VolumeRange.y);
        _audioSource.pitch = pitch;
        if (AudioMgr.Existing)
        {
            AudioMgr.Existing.PlayOneShot(_audioSource, clip, _data.AudioBus, volume);
        }
        if (_lifetime)
        {
            _lifetime.SetDuration(Mathf.Max(0.2f, clip.length + 0.1f));
        }
    }

    private void OnDestroy()
    {
        _version++;
        if (_resources)
        {
            for (int index = 0; index < _loadedResourceIds.Count; index++)
            {
                _resources.Release<AudioClip>(_loadedResourceIds[index]);
            }
        }
        _loadedResourceIds.Clear();
    }
}