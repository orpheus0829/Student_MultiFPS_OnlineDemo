using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

[Serializable]
public sealed class PlayerAvatarEntry
{
    [SerializeField, InspectorName("稳定头像 ID")] private string _avatarId;
    [SerializeField, InspectorName("显示名称")] private string _displayName;
    [SerializeField, ResourceId(typeof(Sprite)), InspectorName("头像资源 ID")]
    private string _spriteResourceId;

    public string AvatarId { get { return _avatarId ?? string.Empty; } }
    public string DisplayName { get { return _displayName ?? string.Empty; } }
    public string SpriteResourceId { get { return _spriteResourceId ?? string.Empty; } }
}

[CreateAssetMenu(fileName = "PlayerAvatarCatalog", menuName = "GunDemo/账户/玩家头像目录")]
public sealed class PlayerAvatarCatalogSO : ScriptableObject
{
    public const string ResourceId = "profile.avatar.catalog";

    [SerializeField, InspectorName("可选玩家头像")]
    private PlayerAvatarEntry[] _entries = Array.Empty<PlayerAvatarEntry>();
    [SerializeField, InspectorName("角色默认头像目录")]
    private MatchReplayPortraitCatalogSO _characterPortraits;

    public IReadOnlyList<PlayerAvatarEntry> Entries { get { return _entries; } }
    public MatchReplayPortraitCatalogSO CharacterPortraits { get { return _characterPortraits; } }

    public PlayerAvatarEntry Find(string avatarId)
    {
        if (string.IsNullOrWhiteSpace(avatarId) || _entries == null) return null;
        for (int i = 0; i < _entries.Length; i++)
        {
            PlayerAvatarEntry entry = _entries[i];
            if (entry != null && string.Equals(entry.AvatarId, avatarId, StringComparison.Ordinal))
                return entry;
        }
        return null;
    }

    public string FindResourceId(string avatarId, string modelId, bool isAI = false)
    {
        PlayerAvatarEntry entry = isAI ? null : Find(avatarId);
        if (entry != null && !string.IsNullOrWhiteSpace(entry.SpriteResourceId))
            return entry.SpriteResourceId;
        return FindCharacterResourceId(modelId);
    }

    public string FindCharacterResourceId(string modelId)
    {
        return _characterPortraits ? _characterPortraits.FindResourceId(modelId) : string.Empty;
    }
}

public static class PlayerAvatarLocalImage
{
    public const string ImportedAvatarId = "avatar.imported.local";

    private static readonly Dictionary<string, Sprite> Sprites =
        new Dictionary<string, Sprite>(StringComparer.Ordinal);
    private static readonly Dictionary<string, Texture2D> Textures =
        new Dictionary<string, Texture2D>(StringComparer.Ordinal);

    public static bool IsImportedAvatar(string avatarId)
    {
        return string.Equals(avatarId, ImportedAvatarId, StringComparison.Ordinal);
    }

    public static Sprite ResolveLocalImportedSprite(string avatarId, bool isLocalPlayer)
    {
        if (!isLocalPlayer || !IsImportedAvatar(avatarId))
        {
            return null;
        }
        AccountDataService account = AccountDataService.Current;
        if (account == null || string.IsNullOrWhiteSpace(account.AccountId))
        {
            return null;
        }
        return LoadImportedAvatar(account.AccountId);
    }

    public static string GetImportedAvatarPath(string accountId)
    {
        byte[] hash;
        using (SHA256 algorithm = SHA256.Create())
        {
            hash = algorithm.ComputeHash(Encoding.UTF8.GetBytes(accountId ?? string.Empty));
        }
        StringBuilder fileName = new StringBuilder(hash.Length * 2);
        for (int i = 0; i < hash.Length; i++)
        {
            fileName.Append(hash[i].ToString("x2"));
        }
        return Path.Combine(Application.persistentDataPath, "Profiles", "Avatars", fileName + ".png");
    }

    public static Sprite LoadImportedAvatar(string accountId)
    {
        string key = accountId ?? string.Empty;
        if (Sprites.TryGetValue(key, out Sprite cached))
        {
            if (cached)
            {
                return cached;
            }
            Sprites.Remove(key);
            Textures.Remove(key);
        }
        string path = GetImportedAvatarPath(key);
        if (!File.Exists(path))
        {
            return null;
        }
        try
        {
            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, File.ReadAllBytes(path), false))
            {
                UnityEngine.Object.Destroy(texture);
                return null;
            }
            int side = Mathf.Min(texture.width, texture.height);
            Rect crop = new Rect((texture.width - side) * 0.5f,
                (texture.height - side) * 0.5f, side, side);
            Sprite sprite = Sprite.Create(texture, crop, new Vector2(0.5f, 0.5f));
            Sprites[key] = sprite;
            Textures[key] = texture;
            return sprite;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("本地头像读取失败：" + exception.Message);
            return null;
        }
    }

    public static Sprite ReloadImportedAvatar(string accountId)
    {
        string key = accountId ?? string.Empty;
        if (Sprites.TryGetValue(key, out Sprite sprite) && sprite)
        {
            UnityEngine.Object.Destroy(sprite);
        }
        if (Textures.TryGetValue(key, out Texture2D texture) && texture)
        {
            UnityEngine.Object.Destroy(texture);
        }
        Sprites.Remove(key);
        Textures.Remove(key);
        return LoadImportedAvatar(key);
    }
}
