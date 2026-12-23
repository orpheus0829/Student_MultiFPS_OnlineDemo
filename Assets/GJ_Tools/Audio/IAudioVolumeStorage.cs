public interface IAudioVolumeStorage
{
    bool TryLoad(GJAudioVolumeChannel channel, out float volume);
    void Save(GJAudioVolumeChannel channel, float volume);
    void Flush();
}

public sealed class PlayerPrefsAudioVolumeStorage : IAudioVolumeStorage
{
    private const string PrefsPrefix = "GunDemo.Audio.";

    public bool TryLoad(GJAudioVolumeChannel channel, out float volume)
    {
        string key = PrefsPrefix + channel;
        volume = UnityEngine.PlayerPrefs.GetFloat(key);
        return UnityEngine.PlayerPrefs.HasKey(key);
    }

    public void Save(GJAudioVolumeChannel channel, float volume)
    {
        UnityEngine.PlayerPrefs.SetFloat(PrefsPrefix + channel, volume);
    }

    public void Flush()
    {
        UnityEngine.PlayerPrefs.Save();
    }
}
