public interface IInputActivationStorage
{
    bool TryLoad(string key, out int mode);
    void Save(string key, int mode);
    void Delete(string key);
}

public sealed class PlayerPrefsInputActivationStorage : IInputActivationStorage
{
    public bool TryLoad(string key, out int mode)
    {
        mode = UnityEngine.PlayerPrefs.GetInt(key);
        return UnityEngine.PlayerPrefs.HasKey(key);
    }

    public void Save(string key, int mode)
    {
        UnityEngine.PlayerPrefs.SetInt(key, mode);
        UnityEngine.PlayerPrefs.Save();
    }

    public void Delete(string key)
    {
        UnityEngine.PlayerPrefs.DeleteKey(key);
        UnityEngine.PlayerPrefs.Save();
    }
}
