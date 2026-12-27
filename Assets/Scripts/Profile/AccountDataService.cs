using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

public enum AccountControlSensitivityKind
{
    LobbyLook = 0,
    LobbyZoom = 1,
    CombatFirstPersonLook = 2,
    CombatFirstPersonAim = 3,
    CombatThirdPersonLook = 4,
    CombatThirdPersonAim = 5
}


public interface IAccountDataStorage
{
    bool TryRead(string accountId, out string json);
    bool TryWrite(string accountId, string json);
}

public sealed class LocalAccountDataStorage : IAccountDataStorage
{
    private readonly string _directory;

    public LocalAccountDataStorage(string directory)
    {
        _directory = directory;
    }

    public bool TryRead(string accountId, out string json)
    {
        json = null;
        string path = GetPath(accountId);
        if (!File.Exists(path))
        {
            return true;
        }
        try
        {
            json = File.ReadAllText(path);
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError("读取账户数据失败，原文件保留：" + exception.Message);
            return false;
        }
    }

    public bool TryWrite(string accountId, string json)
    {
        string path = GetPath(accountId);
        string temporaryPath = path + ".tmp";
        try
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(temporaryPath, json);
            if (File.Exists(path))
            {
                File.Replace(temporaryPath, path, path + ".bak");
            }
            else
            {
                File.Move(temporaryPath, path);
            }
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError("保存账户数据失败，原文件保留：" + exception.Message);
            return false;
        }
    }

    private string GetPath(string accountId)
    {
        using (SHA256 algorithm = SHA256.Create())
        {
            byte[] hash = algorithm.ComputeHash(Encoding.UTF8.GetBytes(accountId));
            StringBuilder name = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
            {
                name.Append(hash[i].ToString("x2"));
            }
            return Path.Combine(_directory, name + ".json");
        }
    }
}

[Serializable]
public sealed class AccountIdentityData
{
    public string Nickname;
    public string LastModelId;
    public string AvatarId;
}

[Serializable]
public sealed class AccountInputActivationData
{
    public string Action;
    public int Mode;
}

[Serializable]
public sealed class AccountInputBindingData
{
    public string CatalogKey;
    public string OverridesJson;
}

[Serializable]
public sealed class AccountPreferencesData
{
    public int Version = 1;
    public List<AccountInputBindingData> Bindings =
        new List<AccountInputBindingData>();
    public List<AccountInputActivationData> ActivationModes =
        new List<AccountInputActivationData>();
    public float[] Volumes;
    public bool AutomaticAimOnFire = false;
    public float LobbyLookSensitivity = 1f;
    public float LobbyZoomSensitivity = 1f;
    public float CombatFirstPersonLookSensitivity = 1f;
    public float CombatFirstPersonAimSensitivity = 1f;
    public float CombatThirdPersonLookSensitivity = 1f;
    public float CombatThirdPersonAimSensitivity = 1f;
}

[Serializable]
public sealed class AccountRangeData
{
    public bool HasSavedLayout;
    public List<RangeTargetEditData> Targets = new List<RangeTargetEditData>();
}

[Serializable]
public sealed class AccountDataDocument
{
    public int Version = 1;
    public string AccountId;
    public AccountIdentityData Identity = new AccountIdentityData();
    public AccountPreferencesData Preferences = new AccountPreferencesData();
    public PlayerLoadoutProfile Loadout;
    public AccountAccessoryData Accessories = new AccountAccessoryData();
    public string GloveSkinResourceId;
    public AccountRangeData ShootingRange = new AccountRangeData();
    public List<MatchHistoryRecord> MatchHistory;
    public AccountCareerStatistics CareerStatistics;
    public AccountWeaponProficiencyData WeaponProficiency = new AccountWeaponProficiencyData();
}

public sealed class AccountDataService
{
    public const string OfflineAccountId = "offline.local";
    private static string _activeAccountId = OfflineAccountId;
    private static readonly Dictionary<string, AccountDataService> Accounts =
        new Dictionary<string, AccountDataService>(StringComparer.Ordinal);
    private static IAccountDataStorage _storage;

    private readonly string _accountId;
    private AccountDataDocument _data;
    private readonly bool _canSave;
    private bool _dirty;

    public string AccountId { get { return _accountId; } }
    public bool CanSave { get { return _canSave; } }
    public static string ActiveAccountId { get { return _activeAccountId; } }
    public string Nickname { get { return _data.Identity.Nickname ?? string.Empty; } }
    public string LastModelId { get { return _data.Identity.LastModelId ?? string.Empty; } }
    public string AvatarId { get { return _data.Identity.AvatarId ?? string.Empty; } }
    public AccountIdentityData Identity
    {
        get
        {
            return new AccountIdentityData
            {
                Nickname = Nickname,
                LastModelId = LastModelId,
                AvatarId = AvatarId
            };
        }
    }
    public AccountPreferencesData Preferences { get { return Clone(_data.Preferences); } }
    public bool AutomaticAimOnFire { get { return _data.Preferences != null && _data.Preferences.AutomaticAimOnFire; } }
    public AccountRangeData ShootingRange { get { return Clone(_data.ShootingRange); } }
    public PlayerLoadoutProfile Loadout { get { return Clone(_data.Loadout); } }
    public AccountAccessoryData Accessories { get { return _data.Accessories.Clone(); } }
    public int AccessoryRevision { get; private set; }
    public string GloveSkinResourceId
    {
        get { return GloveSkinDefinitionSO.NormalizeResourceId(_data.GloveSkinResourceId); }
    }
    public List<MatchHistoryRecord> MatchHistory { get { return Clone(_data).MatchHistory; } }
    public AccountCareerStatistics CareerStatistics
    {
        get
        {
            return _data.CareerStatistics != null && _data.CareerStatistics.IsInitialized
                ? Clone(_data.CareerStatistics) : AccountCareerStatistics.FromRecords(_data.MatchHistory);
        }
    }
    public IReadOnlyList<AccountWeaponProficiency> WeaponProficiencies
    {
        get
        {
            AccountWeaponProficiencyData data = _data.WeaponProficiency ??
                new AccountWeaponProficiencyData();
            return data.Clone().Weapons;
        }
    }
    public AccountCareerProfileSnapshot CreateCareerProfileSnapshot()
    {
        return new AccountCareerProfileSnapshot(CareerStatistics, WeaponProficiencies);
    }

    public static AccountDataService Current
    {
        get { return ForAccount(ActiveAccountId); }
    }

    private AccountDataService(string accountId)
    {
        _accountId = accountId;
        if (Storage.TryRead(accountId, out string json))
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                _data = new AccountDataDocument { AccountId = accountId };
                _canSave = true;
            }
            else
            {
                try
                {
                    AccountDataDocument loaded = JsonUtility.FromJson<AccountDataDocument>(json);
                    if (loaded != null && loaded.Version == 1 &&
                        string.Equals(loaded.AccountId, accountId, StringComparison.Ordinal) &&
                        AccountAccessoryData.TryReadAccountJson(json, out AccountAccessoryData migrated))
                    {
                        loaded.Accessories = migrated;
                        _data = loaded;
                        _canSave = true;
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogError("账户数据无法解析，原文件保留：" + exception.Message);
                }
            }
        }
        if (_data == null)
        {
            Debug.LogError("账户数据未能安全加载，本次禁止覆盖存档：" + accountId);
            _data = new AccountDataDocument { AccountId = accountId };
        }
        if (_data.Identity == null) _data.Identity = new AccountIdentityData();
        if (_data.Preferences == null) _data.Preferences = new AccountPreferencesData();
        if (_data.Preferences.Version < 1)
        {
            _data.Preferences.AutomaticAimOnFire = false;
            _data.Preferences.Version = 1;
            _dirty = true;
        }
        if (_data.Preferences.ActivationModes == null)
            _data.Preferences.ActivationModes = new List<AccountInputActivationData>();
        if (_data.Preferences.Bindings == null)
            _data.Preferences.Bindings = new List<AccountInputBindingData>();
        if (_data.ShootingRange == null) _data.ShootingRange = new AccountRangeData();
        if (_data.ShootingRange.Targets == null)
            _data.ShootingRange.Targets = new List<RangeTargetEditData>();
        if (_data.Accessories == null) _data.Accessories = new AccountAccessoryData();
        if (_data.Accessories.Bindings == null)
            _data.Accessories.Bindings = new List<AccessoryEquipmentData>();
        if (_data.Accessories.Hosts == null)
            _data.Accessories.Hosts = new List<AccessoryHostEquipmentData>();
        if (_data.WeaponProficiency == null)
            _data.WeaponProficiency = new AccountWeaponProficiencyData();
        if (_data.WeaponProficiency.Weapons == null)
            _data.WeaponProficiency.Weapons = new List<AccountWeaponProficiency>();
        if (_data.CareerStatistics != null && _data.CareerStatistics.IsInitialized)
            _data.CareerStatistics.InitializeModeMatchCounts(_data.MatchHistory);
    }

    public static AccountDataService ForAccount(string accountId)
    {
        string key = string.IsNullOrWhiteSpace(accountId)
            ? OfflineAccountId : accountId.Trim();
        if (!Accounts.TryGetValue(key, out AccountDataService service))
        {
            service = new AccountDataService(key);
            Accounts.Add(key, service);
        }
        return service;
    }

    public static void SetActiveAccountId(string accountId)
    {
        if (string.IsNullOrWhiteSpace(accountId))
        {
            throw new ArgumentException("账户 ID 不能为空。", nameof(accountId));
        }
        _activeAccountId = accountId.Trim();
    }

    public bool SetNickname(string nickname)
    {
        string normalized = nickname == null ? string.Empty : nickname.Trim();
        if (!_canSave || string.IsNullOrWhiteSpace(normalized) || normalized.Length > 16)
        {
            return false;
        }
        AccountDataDocument next = Clone(_data);
        next.Identity.Nickname = normalized;
        return CommitDocument(next);
    }

    public bool SetLastModelId(string modelId)
    {
        if (!_canSave || string.IsNullOrWhiteSpace(modelId))
        {
            return false;
        }
        AccountDataDocument next = Clone(_data);
        next.Identity.LastModelId = modelId.Trim();
        return CommitDocument(next);
    }

    public bool SetAvatarId(string avatarId)
    {
        if (!_canSave) return false;
        string normalized = avatarId == null ? string.Empty : avatarId.Trim();
        for (int i = 0; i < normalized.Length; i++)
            if (char.IsControl(normalized[i])) return false;
        AccountDataDocument next = Clone(_data);
        next.Identity.AvatarId = normalized;
        return CommitDocument(next);
    }

    public static void ConfigureStorage(IAccountDataStorage storage)
    {
        if (storage == null) throw new ArgumentNullException(nameof(storage));
        if (Accounts.Count != 0)
            throw new InvalidOperationException("账户已加载，不能中途更换存储端。");
        _storage = storage;
    }

    public bool Save()
    {
        if (!_canSave) return false;
        if (!_dirty) return true;
        if (!Storage.TryWrite(_accountId, JsonUtility.ToJson(_data, true))) return false;
        _dirty = false;
        return true;
    }

    public bool SaveChanged()
    {
        _dirty = true;
        return Save();
    }

    public bool SetLoadout(PlayerLoadoutProfile profile, bool saveImmediately = true)
    {
        if (profile == null || !_canSave) return false;
        AccountDataDocument next = Clone(_data);
        next.Loadout = Clone(profile);
        return CommitDocument(next, saveImmediately);
    }

    public bool SetMatchHistory(List<MatchHistoryRecord> records)
    {
        if (records == null || !_canSave) return false;
        AccountDataDocument next = Clone(_data);
        next.MatchHistory = records;
        if (next.CareerStatistics == null || !next.CareerStatistics.IsInitialized)
        {
            next.CareerStatistics = AccountCareerStatistics.FromRecords(records);
        }
        return CommitDocument(Clone(next));
    }

    public bool SettleMatch(MatchHistoryRecord record, int maximumCount)
    {
        if (!_canSave || record == null || string.IsNullOrWhiteSpace(record.MatchId)) return false;
        AccountDataDocument next = Clone(_data);
        next.CareerStatistics = CareerStatistics;
        if (!next.CareerStatistics.Record(record)) return true;
        next.CareerStatistics.InitializeModeMatchCounts(null);
        if (next.WeaponProficiency == null)
            next.WeaponProficiency = new AccountWeaponProficiencyData();
        MatchHistoryPlayerRecord localPlayer = null;
        if (record.Players != null)
        {
            for (int i = 0; i < record.Players.Count; i++)
            {
                if (record.Players[i] != null && record.Players[i].Slot == record.LocalSlot)
                {
                    localPlayer = record.Players[i];
                    break;
                }
            }
        }
        if (localPlayer != null)
            next.WeaponProficiency.AddMatch(localPlayer.WeaponStatistics);
        if (next.MatchHistory == null) next.MatchHistory = new List<MatchHistoryRecord>();
        next.MatchHistory.Insert(0, record);
        int retained = Math.Max(0, maximumCount);
        if (next.MatchHistory.Count > retained)
        {
            next.MatchHistory.RemoveRange(retained, next.MatchHistory.Count - retained);
        }
        return CommitDocument(Clone(next));
    }

    public bool SetAccessoryBindings(List<AccessoryEquipmentData> bindings)
    {
        if (!_canSave || !AccountAccessoryData.TryCreate(bindings, out AccountAccessoryData accessories))
        {
            return false;
        }
        AccountAccessoryData next = _data.Accessories.Clone();
        next.Bindings = accessories.Bindings;
        return CommitAccessories(next);
    }

    public bool SetAccessoryHostBindings(string hostId, List<AccessoryEquipmentData> bindings)
    {
        if (!_canSave || !AccountAccessoryData.IsWeaponId(hostId) || bindings == null)
        {
            return false;
        }
        AccountAccessoryData accessories = _data.Accessories.Clone();
        string normalizedId = hostId.Trim();
        RemoveAccessoryHost(accessories, normalizedId);
        accessories.Hosts.Add(new AccessoryHostEquipmentData
        {
            HostId = normalizedId,
            Bindings = bindings
        });
        return CommitAccessories(accessories);
    }

    public bool ResetAccessoryHostBindings(string hostId)
    {
        if (!_canSave || !AccountAccessoryData.IsWeaponId(hostId))
        {
            return false;
        }
        AccountAccessoryData accessories = _data.Accessories.Clone();
        RemoveAccessoryHost(accessories, hostId.Trim());
        return CommitAccessories(accessories);
    }

    public bool SetGloveSkin(string resourceId)
    {
        string normalized = GloveSkinDefinitionSO.NormalizeResourceId(resourceId);
        if (!normalized.StartsWith("character.glove.", StringComparison.Ordinal) ||
            !normalized.EndsWith(".data", StringComparison.Ordinal))
        {
            return false;
        }
        AccountDataDocument next = Clone(_data);
        next.GloveSkinResourceId = normalized;
        return CommitDocument(next);
    }

    public bool ClearAccessories()
    {
        return CommitAccessories(new AccountAccessoryData());
    }

    public bool SetAccessories(AccountAccessoryData accessories)
    {
        return CommitAccessories(accessories);
    }

    public bool SetRangeLayout(List<RangeTargetEditData> targets)
    {
        if (targets == null || !_canSave) return false;
        AccountDataDocument next = Clone(_data);
        next.ShootingRange.Targets = targets;
        next.ShootingRange.HasSavedLayout = true;
        return CommitDocument(Clone(next));
    }

    public bool TryGetInputBinding(string catalogKey, out string json)
    {
        foreach (AccountInputBindingData entry in _data.Preferences.Bindings)
        {
            if (entry != null && string.Equals(entry.CatalogKey, catalogKey, StringComparison.Ordinal))
            {
                json = entry.OverridesJson;
                return true;
            }
        }
        json = null;
        return false;
    }

    public bool SetInputBinding(string catalogKey, string json)
    {
        if (!_canSave || string.IsNullOrWhiteSpace(catalogKey)) return false;
        AccountDataDocument next = Clone(_data);
        AccountInputBindingData target = null;
        foreach (AccountInputBindingData entry in next.Preferences.Bindings)
        {
            if (entry != null && string.Equals(entry.CatalogKey, catalogKey, StringComparison.Ordinal))
            {
                target = entry;
                break;
            }
        }
        if (target == null)
        {
            target = new AccountInputBindingData { CatalogKey = catalogKey };
            next.Preferences.Bindings.Add(target);
        }
        target.OverridesJson = json ?? string.Empty;
        return CommitDocument(next);
    }

    public bool TryGetInputActivation(string key, out int mode)
    {
        foreach (AccountInputActivationData entry in _data.Preferences.ActivationModes)
        {
            if (entry != null && string.Equals(entry.Action, key, StringComparison.Ordinal))
            {
                mode = entry.Mode;
                return true;
            }
        }
        mode = -1;
        return false;
    }

    public bool SetInputActivation(string key, int mode)
    {
        if (!_canSave || string.IsNullOrWhiteSpace(key)) return false;
        AccountDataDocument next = Clone(_data);
        AccountInputActivationData target = null;
        foreach (AccountInputActivationData entry in next.Preferences.ActivationModes)
        {
            if (entry != null && string.Equals(entry.Action, key, StringComparison.Ordinal))
            {
                target = entry;
                break;
            }
        }
        if (target == null)
        {
            target = new AccountInputActivationData { Action = key };
            next.Preferences.ActivationModes.Add(target);
        }
        target.Mode = mode;
        return CommitDocument(next);
    }

    public bool TryGetVolume(GJAudioVolumeChannel channel, out float volume)
    {
        int index = (int)channel;
        float[] values = _data.Preferences.Volumes;
        volume = values != null && index >= 0 && index < values.Length ? values[index] : -1f;
        return volume >= 0f;
    }

    public bool SetVolume(GJAudioVolumeChannel channel, float volume)
    {
        int index = (int)channel;
        if (!_canSave || index < 0 || index > 31 || float.IsNaN(volume) || float.IsInfinity(volume)) return false;
        AccountDataDocument next = Clone(_data);
        float[] old = next.Preferences.Volumes;
        if (old == null || old.Length <= index)
        {
            float[] values = new float[Math.Max(index + 1, 6)];
            for (int i = 0; i < values.Length; i++) values[i] = -1f;
            if (old != null) Array.Copy(old, values, old.Length);
            next.Preferences.Volumes = values;
        }
        next.Preferences.Volumes[index] = Mathf.Clamp01(volume);
        return CommitDocument(next);
    }

    public float GetControlSensitivity(AccountControlSensitivityKind kind)
    {
        AccountPreferencesData preferences = _data.Preferences;
        float value;
        switch (kind)
        {
            case AccountControlSensitivityKind.LobbyLook: value = preferences.LobbyLookSensitivity; break;
            case AccountControlSensitivityKind.LobbyZoom: value = preferences.LobbyZoomSensitivity; break;
            case AccountControlSensitivityKind.CombatFirstPersonLook: value = preferences.CombatFirstPersonLookSensitivity; break;
            case AccountControlSensitivityKind.CombatFirstPersonAim: value = preferences.CombatFirstPersonAimSensitivity; break;
            case AccountControlSensitivityKind.CombatThirdPersonLook: value = preferences.CombatThirdPersonLookSensitivity; break;
            case AccountControlSensitivityKind.CombatThirdPersonAim: value = preferences.CombatThirdPersonAimSensitivity; break;
            default: value = 1f; break;
        }
        return value > 0f && !float.IsNaN(value) && !float.IsInfinity(value) ? value : 1f;
    }

    public bool SetControlSensitivity(AccountControlSensitivityKind kind, float value)
    {
        if (!_canSave || float.IsNaN(value) || float.IsInfinity(value)) return false;
        AccountDataDocument next = Clone(_data);
        float normalized = Mathf.Clamp(value, 0.25f, 2.5f);
        switch (kind)
        {
            case AccountControlSensitivityKind.LobbyLook: next.Preferences.LobbyLookSensitivity = normalized; break;
            case AccountControlSensitivityKind.LobbyZoom: next.Preferences.LobbyZoomSensitivity = normalized; break;
            case AccountControlSensitivityKind.CombatFirstPersonLook: next.Preferences.CombatFirstPersonLookSensitivity = normalized; break;
            case AccountControlSensitivityKind.CombatFirstPersonAim: next.Preferences.CombatFirstPersonAimSensitivity = normalized; break;
            case AccountControlSensitivityKind.CombatThirdPersonLook: next.Preferences.CombatThirdPersonLookSensitivity = normalized; break;
            case AccountControlSensitivityKind.CombatThirdPersonAim: next.Preferences.CombatThirdPersonAimSensitivity = normalized; break;
            default: return false;
        }
        return CommitDocument(next);
    }

    public bool SetAutomaticAimOnFire(bool enabled)
    {
        if (!_canSave) return false;
        AccountDataDocument next = Clone(_data);
        next.Preferences.AutomaticAimOnFire = enabled;
        return CommitDocument(next);
    }

    private bool CommitDocument(AccountDataDocument next, bool saveImmediately = true)
    {
        if (!_canSave) return false;
        if (saveImmediately && !Storage.TryWrite(_accountId, JsonUtility.ToJson(next, true))) return false;
        _data = next;
        _dirty = !saveImmediately;
        return true;
    }

    private bool CommitAccessories(AccountAccessoryData source)
    {
        if (!_canSave || !AccountAccessoryData.TryCreateEquipment(source, out AccountAccessoryData accessories))
        {
            return false;
        }
        AccountDataDocument next = Clone(_data);
        next.Accessories = accessories;
        if (!CommitDocument(next))
        {
            return false;
        }
        AccessoryRevision++;
        return true;
    }

    private static void RemoveAccessoryHost(AccountAccessoryData accessories, string hostId)
    {
        for (int i = accessories.Hosts.Count - 1; i >= 0; i--)
        {
            AccessoryHostEquipmentData host = accessories.Hosts[i];
            if (host != null && string.Equals(host.HostId, hostId, StringComparison.Ordinal))
            {
                accessories.Hosts.RemoveAt(i);
            }
        }
    }

    private static T Clone<T>(T value) where T : class
    {
        if (value == null) return null;
        T copy = JsonUtility.FromJson<T>(JsonUtility.ToJson(value));
        if (value is AccountDataDocument source && copy is AccountDataDocument document)
        {
            if (source.MatchHistory == null) document.MatchHistory = null;
            if (source.Loadout == null) document.Loadout = null;
            document.Accessories = source.Accessories == null
                ? new AccountAccessoryData() : source.Accessories.Clone();
        }
        return copy;
    }

    public static void SaveAll()
    {
        foreach (AccountDataService service in Accounts.Values)
        {
            service.Save();
        }
    }

    public static void ClearCache()
    {
        Application.quitting -= SaveAll;
        Accounts.Clear();
        _activeAccountId = OfflineAccountId;
        _storage = null;
        InputMgr.BindingStorageFactory = null;
        InputMgr.ActivationStorageFactory = null;
        AudioMgr.VolumeStorageFactory = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        _ = Current;
        InputMgr.BindingStorageFactory = CreateInputBindingStorage;
        InputMgr.ActivationStorageFactory = CreateInputActivationStorage;
        AudioMgr.VolumeStorageFactory = CreateAudioVolumeStorage;
        Application.quitting -= SaveAll;
        Application.quitting += SaveAll;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRuntime()
    {
        Application.quitting -= SaveAll;
        Accounts.Clear();
        _activeAccountId = OfflineAccountId;
        _storage = null;
        InputMgr.BindingStorageFactory = null;
        InputMgr.ActivationStorageFactory = null;
        AudioMgr.VolumeStorageFactory = null;
    }

    private static IInputBindingStorage CreateInputBindingStorage(string catalogKey)
    {
        return new AccountInputBindingStorage(Current, catalogKey);
    }

    private static IInputActivationStorage CreateInputActivationStorage()
    {
        return new AccountInputActivationStorage(Current);
    }

    private static IAudioVolumeStorage CreateAudioVolumeStorage()
    {
        return new AccountAudioVolumeStorage(Current);
    }

    private static IAccountDataStorage Storage
    {
        get
        {
            if (_storage == null)
            {
                _storage = new LocalAccountDataStorage(Path.Combine(
                    Application.persistentDataPath, "Profiles", "Accounts"));
            }
            return _storage;
        }
    }
}
