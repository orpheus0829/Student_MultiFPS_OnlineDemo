public sealed class AccountInputBindingStorage : IInputBindingStorage
{
    private readonly AccountDataService _account;
    private readonly string _catalogKey;

    public AccountInputBindingStorage(AccountDataService account, string catalogKey)
    {
        _account = account;
        _catalogKey = catalogKey;
    }

    public bool TryLoad(out string json)
    {
        if (_account.TryGetInputBinding(_catalogKey, out json))
        {
            return !string.IsNullOrWhiteSpace(json);
        }

        if (_account.AccountId != AccountDataService.OfflineAccountId) return false;

        PlayerPrefsInputBindingStorage legacy =
            new PlayerPrefsInputBindingStorage(_catalogKey);
        if (!legacy.TryLoad(out json)) return false;
        Save(json);
        return true;
    }

    public void Save(string json)
    {
        _account.SetInputBinding(_catalogKey, json);
    }

    public void Delete()
    {
        Save(string.Empty);
    }

}

public sealed class AccountInputActivationStorage : IInputActivationStorage
{
    private readonly AccountDataService _account;

    public AccountInputActivationStorage(AccountDataService account)
    {
        _account = account;
    }

    public bool TryLoad(string key, out int mode)
    {
        if (_account.TryGetInputActivation(key, out mode))
        {
            return mode >= 0;
        }

        if (_account.AccountId != AccountDataService.OfflineAccountId) return false;

        PlayerPrefsInputActivationStorage legacy =
            new PlayerPrefsInputActivationStorage();
        if (!legacy.TryLoad(key, out mode)) return false;
        Save(key, mode);
        return true;
    }

    public void Save(string key, int mode)
    {
        _account.SetInputActivation(key, mode);
    }

    public void Delete(string key)
    {
        Save(key, -1);
    }

}

public sealed class AccountAudioVolumeStorage : IAudioVolumeStorage
{
    private readonly AccountDataService _account;

    public AccountAudioVolumeStorage(AccountDataService account)
    {
        _account = account;
    }

    public bool TryLoad(GJAudioVolumeChannel channel, out float volume)
    {
        if (_account.TryGetVolume(channel, out volume)) return true;
        if (_account.AccountId != AccountDataService.OfflineAccountId) return false;

        PlayerPrefsAudioVolumeStorage legacy = new PlayerPrefsAudioVolumeStorage();
        if (!legacy.TryLoad(channel, out volume)) return false;
        Save(channel, volume);
        return true;
    }

    public void Save(GJAudioVolumeChannel channel, float volume)
    {
        _account.SetVolume(channel, volume);
    }

    public void Flush()
    {
        _account.Save();
    }
}
