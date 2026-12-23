using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

public static class FootstepAudioService
{
    private const string CatalogPath = "Combat/FootstepPreviewCatalog";
    private static readonly List<AudioSource> Sources = new List<AudioSource>();
    private static readonly HashSet<AudioSource> PendingSources = new HashSet<AudioSource>();
    private static readonly Dictionary<string, AudioClip> Clips =
        new Dictionary<string, AudioClip>(StringComparer.Ordinal);
    private static readonly Dictionary<string, List<PendingPlay>> PendingPlays =
        new Dictionary<string, List<PendingPlay>>(StringComparer.Ordinal);
    private static FootstepSoundCatalog _catalog;
    private static int _stepIndex;

    private readonly struct PendingPlay
    {
        public AudioSource Source { get; }
        public string ResourceId { get; }

        public PendingPlay(AudioSource source, string resourceId)
        {
            Source = source;
            ResourceId = resourceId;
        }
    }

    public static FootstepSoundCatalog Catalog
    {
        get
        {
            if (!_catalog)
            {
                _catalog = Resources.Load<FootstepSoundCatalog>(CatalogPath);
            }
            return _catalog;
        }
    }

    public static float GetStepInterval(bool running)
    {
        return GetStepInterval(running, false);
    }

    public static float GetStepInterval(bool running, bool lobby)
    {
        if (!Catalog)
        {
            return lobby ? running ? 0.442f : 0.547f
                : running ? 0.365f : 0.544f;
        }
        return Catalog.GetInterval(running, lobby);
    }

    public static float GetCrouchStepInterval(bool lobby)
    {
        return GetStepInterval(false, lobby);
    }

    public static void Play(Vector3 position, float radius, bool running, string sceneName)
    {
        Play(position, radius, running, sceneName, false, false, false, null);
    }

    public static void Play(Vector3 position, float radius, bool running,
        string sceneName, bool lobby)
    {
        Play(position, radius, running, sceneName, lobby, false, false, null);
    }

    public static void Play(Vector3 position, float radius, bool running,
        string sceneName, bool lobby, bool shootingRange)
    {
        Play(position, radius, running, sceneName, lobby, shootingRange, false, null);
    }

    public static void Play(Vector3 position, float radius, bool running,
        string sceneName, bool lobby, bool shootingRange, bool crouching,
        AudioListener selfListener = null)
    {
        FootstepSoundCatalog catalog = Catalog;
        string resourceId = catalog
            ? catalog.GetResourceId(sceneName, running, _stepIndex++, shootingRange, crouching)
            : string.Empty;
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            return;
        }

        AudioSource source = GetAvailableSource();
        source.transform.position = position;
        source.clip = null;
        source.spatialBlend = selfListener ? 0f : 1f;
        source.minDistance = 0.8f;
        source.maxDistance = radius;
        source.pitch = catalog ? catalog.GetPitch(running, lobby) : 1f;
        PendingSources.Add(source);
        if (Clips.TryGetValue(resourceId, out AudioClip clip) && clip)
        {
            Play(source, resourceId, clip);
            return;
        }
        if (!PendingPlays.TryGetValue(resourceId, out List<PendingPlay> requests))
        {
            requests = new List<PendingPlay>();
            PendingPlays.Add(resourceId, requests);
        }
        requests.Add(new PendingPlay(source, resourceId));
        if (requests.Count == 1)
        {
            _ = LoadAndPlayAsync(resourceId);
        }
    }

    private static AudioSource GetAvailableSource()
    {
        for (int i = 0; i < Sources.Count; i++)
        {
            if (!Sources[i])
            {
                Sources.RemoveAt(i--);
                continue;
            }
            if (!Sources[i].isPlaying && !PendingSources.Contains(Sources[i]))
            {
                return Sources[i];
            }
        }
        GameObject sourceObject = new GameObject("脚步音效");
        AudioSource source = sourceObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 0.8f;
        source.dopplerLevel = 0f;
        Sources.Add(source);
        return source;
    }

    private static async Task LoadAndPlayAsync(string resourceId)
    {
        AudioClip clip = null;
        try
        {
            clip = await ResourceMgr.instance.LoadAsync<AudioClip>(resourceId);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("读取脚步音效失败 [" + resourceId + "]: " + exception.Message);
        }
        if (clip)
        {
            Clips[resourceId] = clip;
        }
        if (!PendingPlays.TryGetValue(resourceId, out List<PendingPlay> requests))
        {
            if (!clip && ResourceMgr.instance)
            {
                ResourceMgr.instance.Release<AudioClip>(resourceId);
            }
            return;
        }
        PendingPlays.Remove(resourceId);
        for (int i = 0; i < requests.Count; i++)
        {
            PendingPlay request = requests[i];
            PendingSources.Remove(request.Source);
            if (clip && request.Source)
            {
                Play(request.Source, request.ResourceId, clip);
            }
        }
    }

    private static void Play(AudioSource source, string resourceId, AudioClip clip)
    {
        PendingSources.Remove(source);
        source.clip = clip;
        if (AudioMgr.instance)
        {
            AudioMgr.instance.PlayOneShot(source, clip, GJAudioBus.CombatSfx);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        _catalog = null;
        _stepIndex = 0;
        Sources.Clear();
        PendingSources.Clear();
        Clips.Clear();
        PendingPlays.Clear();
    }
}

