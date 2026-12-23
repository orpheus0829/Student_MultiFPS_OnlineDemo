using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

[Serializable]
public sealed class MatchHistoryDocument
{
    [SerializeField] private string _accountId;
    [SerializeField] private List<MatchHistoryRecord> _records =
        new List<MatchHistoryRecord>();

    public string AccountId { get { return _accountId; } }
    public List<MatchHistoryRecord> Records { get { return _records; } }

    public MatchHistoryDocument(string accountId)
    {
        _accountId = accountId;
    }
}

public sealed class MatchHistoryService
{
    public const string SettingsResourceId = "match.history.settings";
    public const int DefaultMaximumMatchCount = 20;
    public const string OfflineAccountId = AccountDataService.OfflineAccountId;

    private readonly string _directory;
    private readonly bool _useAccountData;

    public static string ActiveAccountId { get { return AccountDataService.ActiveAccountId; } }

    public MatchHistoryService(string directory)
        : this(directory, false)
    {
    }

    private MatchHistoryService(string directory, bool useAccountData)
    {
        _directory = directory;
        _useAccountData = useAccountData;
    }

    public static void SetActiveAccountId(string accountId)
    {
        AccountDataService.SetActiveAccountId(accountId);
    }

    public static async Task<bool> SettleMatchAsync(
        string accountId,
        MatchHistoryRecord record)
    {
        MatchHistoryService service = CreateLocalService();
        if (!service.AddRecord(accountId, record, int.MaxValue))
        {
            return false;
        }

        int maximumCount = await LoadMaximumCountAsync();
        service.GetRecords(accountId, maximumCount);
        return true;
    }

    public static async Task<IReadOnlyList<MatchHistoryRecord>>
        GetLocalRecordsAsync(string accountId)
    {
        int maximumCount = await LoadMaximumCountAsync();
        MatchHistoryService service = CreateLocalService();
        return service.GetRecords(accountId, maximumCount);
    }

    public bool AddRecord(
        string accountId,
        MatchHistoryRecord record,
        int maximumCount)
    {
        if (record == null || string.IsNullOrWhiteSpace(accountId))
        {
            return false;
        }
        string normalizedId = accountId.Trim();
        if (_useAccountData)
        {
            AccountDataService account = AccountDataService.ForAccount(normalizedId);
            if (!account.CanSave) return false;
            List<MatchHistoryRecord> records = GetAccountRecords(account);
            if (records == null) return false;
            return account.SettleMatch(record, maximumCount);
        }
        if (!TryLoad(normalizedId, out MatchHistoryDocument document))
        {
            return false;
        }
        for (int i = 0; i < document.Records.Count; i++)
        {
            if (string.Equals(document.Records[i].MatchId,
                record.MatchId, StringComparison.Ordinal))
            {
                return true;
            }
        }
        document.Records.Insert(0, record);
        TrimOldest(document.Records, maximumCount);
        return Save(normalizedId, document);
    }

    public IReadOnlyList<MatchHistoryRecord> GetRecords(
        string accountId,
        int maximumCount)
    {
        if (_useAccountData && !string.IsNullOrWhiteSpace(accountId))
        {
            AccountDataService account = AccountDataService.ForAccount(accountId.Trim());
            if (!account.CanSave) return Array.Empty<MatchHistoryRecord>();
            List<MatchHistoryRecord> records = GetAccountRecords(account);
            if (records == null) return Array.Empty<MatchHistoryRecord>();
            if (TrimOldest(records, maximumCount)) account.SetMatchHistory(records);
            return records.AsReadOnly();
        }
        if (string.IsNullOrWhiteSpace(accountId) ||
            !TryLoad(accountId.Trim(), out MatchHistoryDocument document))
        {
            return Array.Empty<MatchHistoryRecord>();
        }
        if (TrimOldest(document.Records, maximumCount))
        {
            Save(accountId.Trim(), document);
        }
        return document.Records.AsReadOnly();
    }

    private static MatchHistoryService CreateLocalService()
    {
        return new MatchHistoryService(Path.Combine(
            Application.persistentDataPath, "Profiles", "MatchHistory"), true);
    }

    private List<MatchHistoryRecord> GetAccountRecords(AccountDataService account)
    {
        if (account.MatchHistory != null) return account.MatchHistory;
        if (!TryLoad(account.AccountId, out MatchHistoryDocument legacy)) return null;
        if (!account.SetMatchHistory(legacy.Records)) return null;
        return account.MatchHistory;
    }

    private static async Task<int> LoadMaximumCountAsync()
    {
        MatchHistorySettingsSO settings = null;
        try
        {
            settings = await ResourceMgr.instance.LoadAsync<MatchHistorySettingsSO>(
                SettingsResourceId);
            return settings ? settings.MaximumMatchCount : DefaultMaximumMatchCount;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("读取战绩保留场次配置失败，使用默认值：" + exception.Message);
            return DefaultMaximumMatchCount;
        }
        finally
        {
            if (settings)
            {
                ResourceMgr.instance.Release<MatchHistorySettingsSO>(
                    SettingsResourceId);
            }
        }
    }

    private bool TryLoad(string accountId, out MatchHistoryDocument document)
    {
        document = new MatchHistoryDocument(accountId);
        try
        {
            string path = GetPath(accountId);
            if (!File.Exists(path))
            {
                return true;
            }
            MatchHistoryDocument loaded = JsonUtility.FromJson<MatchHistoryDocument>(
                File.ReadAllText(path));
            if (loaded == null || loaded.Records == null ||
                !string.Equals(loaded.AccountId, accountId, StringComparison.Ordinal))
            {
                Debug.LogWarning("战绩文件内容无效，已保留原文件：" + path);
                return false;
            }
            document = loaded;
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("读取战绩失败，已保留原文件：" + exception.Message);
            return false;
        }
    }

    private bool Save(string accountId, MatchHistoryDocument document)
    {
        try
        {
            Directory.CreateDirectory(_directory);
            string path = GetPath(accountId);
            string temporaryPath = path + ".tmp";
            File.WriteAllText(temporaryPath, JsonUtility.ToJson(document, true));
            if (File.Exists(path))
            {
                File.Replace(temporaryPath, path, null);
            }
            else
            {
                File.Move(temporaryPath, path);
            }
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("保存战绩失败：" + exception.Message);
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

    private static bool TrimOldest(
        List<MatchHistoryRecord> records,
        int maximumCount)
    {
        int limit = Mathf.Max(1, maximumCount);
        if (records.Count <= limit)
        {
            return false;
        }
        records.RemoveRange(limit, records.Count - limit);
        return true;
    }
}
