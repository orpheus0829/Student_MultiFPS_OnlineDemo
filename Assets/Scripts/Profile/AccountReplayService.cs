using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

[Serializable]
public sealed class AccountReplayRecord
{
    public string ReplayId;
    public string MatchId;
    public string CreatedAtUtc;
    public string ModeId;
    public string ModeName;
    public string MapId;
    public string MapName;
    public string MapPreviewResourceId;
    public string ModelId;
    public MatchReplayKind Kind;
    public float Duration;
    public string DownloadedVideoPath;
}

public sealed class AccountReplayService
{
    public const int MaximumReplayCount = 5;

    [Serializable]
    private sealed class ReplayIndex
    {
        public int Version = 1;
        public string AccountId;
        public List<AccountReplayRecord> Records = new List<AccountReplayRecord>();
    }

    [Serializable]
    private sealed class ReplayDocument
    {
        public int Version = 1;
        public string AccountId;
        public string ReplayId;
        public string MatchId;
        public MatchReplayClip Clip;
    }

    private static readonly object StorageLock = new object();
    private readonly string _directory;

    public AccountReplayService(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
            throw new ArgumentException("回放目录不能为空。", nameof(directory));
        _directory = Path.GetFullPath(directory);
    }

    public static AccountReplayService CreateLocalService()
    {
        return new AccountReplayService(Path.Combine(
            Application.persistentDataPath, "Profiles", "Replays"));
    }

    public IReadOnlyList<AccountReplayRecord> GetRecords(string accountId)
    {
        lock (StorageLock)
        {
            if (!TryNormalizeAccount(accountId, out string normalizedId) ||
                !TryReadIndex(normalizedId, out ReplayIndex index))
                return Array.Empty<AccountReplayRecord>();
            return index.Records.AsReadOnly();
        }
    }

    public string GetDownloadedVideoPath(string accountId, string replayId)
    {
        if (!TryNormalizeAccount(accountId, out string normalizedId) ||
            string.IsNullOrWhiteSpace(replayId)) return string.Empty;
        lock (StorageLock)
        {
            if (!TryReadIndex(normalizedId, out ReplayIndex index)) return string.Empty;
            AccountReplayRecord record = index.Records.Find(value =>
                string.Equals(value.ReplayId, replayId, StringComparison.Ordinal));
            if (record == null || string.IsNullOrWhiteSpace(record.DownloadedVideoPath))
                return string.Empty;
            string path;
            try
            {
                path = Path.GetFullPath(record.DownloadedVideoPath);
                if (!string.Equals(Path.GetExtension(path), ".avi", StringComparison.OrdinalIgnoreCase) ||
                    !File.Exists(path) || Directory.Exists(path))
                {
                    record.DownloadedVideoPath = string.Empty;
                    TryWriteIndex(normalizedId, index);
                    return string.Empty;
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("读取已下载回放视频路径失败：" + exception.Message);
                record.DownloadedVideoPath = string.Empty;
                TryWriteIndex(normalizedId, index);
                return string.Empty;
            }
            return path;
        }
    }

    public bool SetDownloadedVideoPath(string accountId, string replayId, string videoPath)
    {
        if (!TryNormalizeAccount(accountId, out string normalizedId) ||
            string.IsNullOrWhiteSpace(replayId) || string.IsNullOrWhiteSpace(videoPath))
            return false;
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(videoPath);
            if (!string.Equals(Path.GetExtension(fullPath), ".avi", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(fullPath) || Directory.Exists(fullPath)) return false;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("登记回放视频路径失败：" + exception.Message);
            return false;
        }
        lock (StorageLock)
        {
            if (!TryReadIndex(normalizedId, out ReplayIndex index)) return false;
            AccountReplayRecord record = index.Records.Find(value =>
                string.Equals(value.ReplayId, replayId, StringComparison.Ordinal));
            if (record == null) return false;
            string previousPath = record.DownloadedVideoPath;
            record.DownloadedVideoPath = fullPath;
            if (TryWriteIndex(normalizedId, index)) return true;
            record.DownloadedVideoPath = previousPath;
            return false;
        }
    }

    public bool RemoveReplay(string accountId, string replayId, out string removedVideoPath)
    {
        removedVideoPath = string.Empty;
        if (!TryNormalizeAccount(accountId, out string normalizedId) ||
            string.IsNullOrWhiteSpace(replayId)) return false;
        lock (StorageLock)
        {
            if (!TryReadIndex(normalizedId, out ReplayIndex index)) return false;
            int recordIndex = index.Records.FindIndex(value =>
                string.Equals(value.ReplayId, replayId, StringComparison.Ordinal));
            if (recordIndex < 0) return false;
            AccountReplayRecord record = index.Records[recordIndex];
            string videoPath = GetDownloadedVideoPath(normalizedId, replayId);
            string clipPath = GetClipPath(normalizedId, replayId);
            bool indexChanged = false;
            try
            {
                using (FileStream video = string.IsNullOrWhiteSpace(videoPath) ? null :
                    new FileStream(videoPath, FileMode.Open, FileAccess.Read, FileShare.Delete))
                using (FileStream clip = File.Exists(clipPath) ?
                    new FileStream(clipPath, FileMode.Open, FileAccess.Read, FileShare.Delete) : null)
                {
                    index.Records.RemoveAt(recordIndex);
                    if (!TryWriteIndex(normalizedId, index)) return false;
                    indexChanged = true;
                    if (video != null) File.Delete(videoPath);
                    if (clip != null) File.Delete(clipPath);
                }
            }
            catch (Exception exception)
            {
                if (indexChanged)
                {
                    index.Records.Insert(recordIndex, record);
                    TryWriteIndex(normalizedId, index);
                }
                Debug.LogWarning("无法删除回放文件，回放记录仍保留：" + exception.Message);
                return false;
            }
            removedVideoPath = videoPath;
            return true;
        }
    }

    public bool SaveReplay(string accountId, AccountReplayRecord record, MatchReplayClip clip)
    {
        if (!TryNormalizeAccount(accountId, out string normalizedId) || record == null ||
            !IsRecordValid(record) || clip == null || !clip.IsValid ||
            record.Kind != clip.Kind ||
            !string.Equals(record.ModeId, clip.ModeId, StringComparison.Ordinal) ||
            !string.Equals(record.MapId, clip.MapId, StringComparison.Ordinal))
            return false;
        lock (StorageLock)
        {
            if (!TryReadIndex(normalizedId, out ReplayIndex index)) return false;
            for (int i = 0; i < index.Records.Count; i++)
            {
                AccountReplayRecord existing = index.Records[i];
                if (string.Equals(existing.MatchId, record.MatchId, StringComparison.Ordinal))
                    return true;
                if (string.Equals(existing.ReplayId, record.ReplayId, StringComparison.Ordinal))
                    return false;
            }
            AccountReplayRecord snapshot = JsonUtility.FromJson<AccountReplayRecord>(
                JsonUtility.ToJson(record));
            snapshot.Duration = clip.Duration;
            index.Records.Insert(0, snapshot);
            List<AccountReplayRecord> removed = TrimOldest(index.Records);
            if (!index.Records.Contains(snapshot)) return true;
            index.Records.Sort(CompareNewestFirst);
            string clipPath = GetClipPath(normalizedId, record.ReplayId);
            ReplayDocument document = new ReplayDocument
            {
                AccountId = normalizedId,
                ReplayId = record.ReplayId,
                MatchId = record.MatchId,
                Clip = clip
            };
            if (!TryWriteDocument(clipPath, document)) return false;
            if (!TryWriteIndex(normalizedId, index))
            {
                TryDelete(clipPath);
                return false;
            }
            for (int i = 0; i < removed.Count; i++)
                TryDelete(GetClipPath(normalizedId, removed[i].ReplayId));
            return true;
        }
    }

    public Task<bool> SaveReplayAsync(string accountId, AccountReplayRecord record, MatchReplayClip clip)
    {
        AccountReplayRecord snapshot = record == null ? null :
            JsonUtility.FromJson<AccountReplayRecord>(JsonUtility.ToJson(record));
        return Task.Run(() => SaveReplay(accountId, snapshot, clip));
    }

    public Task<MatchReplayClip> LoadClipAsync(string accountId, string replayId)
    {
        return Task.Run(() => TryLoadClip(accountId, replayId, out MatchReplayClip clip) ? clip : null);
    }

    public bool TryLoadClip(string accountId, string replayId, out MatchReplayClip clip)
    {
        clip = null;
        if (!TryNormalizeAccount(accountId, out string normalizedId) ||
            string.IsNullOrWhiteSpace(replayId)) return false;
        lock (StorageLock)
        {
            if (!TryReadIndex(normalizedId, out ReplayIndex index)) return false;
            AccountReplayRecord record = index.Records.Find(value =>
                string.Equals(value.ReplayId, replayId, StringComparison.Ordinal));
            if (record == null) return false;
            try
            {
                string path = GetClipPath(normalizedId, replayId);
                if (!File.Exists(path)) return false;
                using (FileStream file = File.OpenRead(path))
                using (GZipStream compressed = new GZipStream(file, CompressionMode.Decompress))
                using (StreamReader reader = new StreamReader(compressed, Encoding.UTF8))
                {
                    ReplayDocument document = JsonUtility.FromJson<ReplayDocument>(reader.ReadToEnd());
                    if (document == null || document.Version != 1 ||
                        !string.Equals(document.AccountId, normalizedId, StringComparison.Ordinal) ||
                        !string.Equals(document.ReplayId, replayId, StringComparison.Ordinal) ||
                        !string.Equals(document.MatchId, record.MatchId, StringComparison.Ordinal) ||
                        document.Clip == null || !document.Clip.TryUpgradeForPlayback() ||
                        document.Clip.Kind != record.Kind ||
                        !string.Equals(document.Clip.ModeId, record.ModeId, StringComparison.Ordinal) ||
                        !string.Equals(document.Clip.MapId, record.MapId, StringComparison.Ordinal))
                        return false;
                    clip = document.Clip;
                    return true;
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("读取最佳回放失败，原文件保留：" + exception.Message);
                return false;
            }
        }
    }

    private bool TryReadIndex(string accountId, out ReplayIndex index)
    {
        index = new ReplayIndex { AccountId = accountId };
        try
        {
            string path = GetIndexPath(accountId);
            if (!File.Exists(path)) return true;
            ReplayIndex loaded = JsonUtility.FromJson<ReplayIndex>(File.ReadAllText(path));
            if (loaded == null || loaded.Version != 1 || loaded.Records == null ||
                loaded.Records.Count > MaximumReplayCount ||
                !string.Equals(loaded.AccountId, accountId, StringComparison.Ordinal))
                return RejectIndex();
            HashSet<string> replayIds = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> matchIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < loaded.Records.Count; i++)
            {
                AccountReplayRecord record = loaded.Records[i];
                if (!IsRecordValid(record) || !replayIds.Add(record.ReplayId) ||
                    !matchIds.Add(record.MatchId)) return RejectIndex();
            }
            loaded.Records.Sort(CompareNewestFirst);
            index = loaded;
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("读取最佳回放目录失败，原文件保留：" + exception.Message);
            return false;
        }
    }

    private bool TryWriteIndex(string accountId, ReplayIndex index)
    {
        string path = GetIndexPath(accountId);
        string temporaryPath = path + ".tmp";
        try
        {
            Directory.CreateDirectory(GetAccountDirectory(accountId));
            File.WriteAllText(temporaryPath, JsonUtility.ToJson(index), new UTF8Encoding(false));
            CommitFile(temporaryPath, path);
            return true;
        }
        catch (Exception exception)
        {
            TryDelete(temporaryPath);
            Debug.LogWarning("保存最佳回放目录失败，原文件保留：" + exception.Message);
            return false;
        }
    }

    private static bool TryWriteDocument(string path, ReplayDocument document)
    {
        string temporaryPath = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (FileStream file = File.Create(temporaryPath))
            using (GZipStream compressed = new GZipStream(file,
                System.IO.Compression.CompressionLevel.Optimal))
            using (StreamWriter writer = new StreamWriter(compressed, new UTF8Encoding(false)))
                writer.Write(JsonUtility.ToJson(document));
            CommitFile(temporaryPath, path);
            return true;
        }
        catch (Exception exception)
        {
            TryDelete(temporaryPath);
            Debug.LogWarning("保存最佳回放失败，原文件保留：" + exception.Message);
            return false;
        }
    }

    private static bool RejectIndex()
    {
        Debug.LogWarning("最佳回放目录内容无效，已保留原文件。");
        return false;
    }

    private static void CommitFile(string temporaryPath, string path)
    {
        if (File.Exists(path)) File.Replace(temporaryPath, path, null);
        else File.Move(temporaryPath, path);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("清理过期回放文件失败：" + exception.Message);
        }
    }

    private static List<AccountReplayRecord> TrimOldest(List<AccountReplayRecord> records)
    {
        List<AccountReplayRecord> removed = new List<AccountReplayRecord>();
        while (records.Count > MaximumReplayCount)
        {
            int oldest = 0;
            for (int i = 1; i < records.Count; i++)
            {
                bool candidateIsMatchBest = records[i].Kind == MatchReplayKind.MatchBest;
                bool oldestIsMatchBest = records[oldest].Kind == MatchReplayKind.MatchBest;
                if (oldestIsMatchBest && !candidateIsMatchBest ||
                    oldestIsMatchBest == candidateIsMatchBest &&
                    GetCreatedTicks(records[i]) < GetCreatedTicks(records[oldest]))
                    oldest = i;
            }
            removed.Add(records[oldest]);
            records.RemoveAt(oldest);
        }
        return removed;
    }

    private static int CompareNewestFirst(AccountReplayRecord first, AccountReplayRecord second)
    {
        int order = GetCreatedTicks(second).CompareTo(GetCreatedTicks(first));
        return order != 0 ? order : string.CompareOrdinal(first.ReplayId, second.ReplayId);
    }

    private static long GetCreatedTicks(AccountReplayRecord record)
    {
        DateTimeOffset.TryParse(record.CreatedAtUtc, CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind, out DateTimeOffset created);
        return created.UtcDateTime.Ticks;
    }

    private static bool IsRecordValid(AccountReplayRecord record)
    {
        return record != null && !string.IsNullOrWhiteSpace(record.ReplayId) &&
            !string.IsNullOrWhiteSpace(record.MatchId) &&
            !string.IsNullOrWhiteSpace(record.ModeId) &&
            !string.IsNullOrWhiteSpace(record.MapId) &&
            (record.Kind == MatchReplayKind.MatchBest || record.Kind == MatchReplayKind.PersonalBest) &&
            DateTimeOffset.TryParse(record.CreatedAtUtc, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out _);
    }

    private static bool TryNormalizeAccount(string accountId, out string normalizedId)
    {
        normalizedId = accountId == null ? string.Empty : accountId.Trim();
        return !string.IsNullOrWhiteSpace(normalizedId);
    }

    private string GetIndexPath(string accountId)
    {
        return Path.Combine(GetAccountDirectory(accountId), "index.json");
    }

    private string GetClipPath(string accountId, string replayId)
    {
        return Path.Combine(GetAccountDirectory(accountId), Hash(replayId) + ".replay.gz");
    }

    private string GetAccountDirectory(string accountId)
    {
        return Path.Combine(_directory, Hash(accountId));
    }

    private static string Hash(string value)
    {
        using (SHA256 algorithm = SHA256.Create())
        {
            byte[] hash = algorithm.ComputeHash(Encoding.UTF8.GetBytes(value));
            StringBuilder name = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++) name.Append(hash[i].ToString("x2"));
            return name.ToString();
        }
    }
}
