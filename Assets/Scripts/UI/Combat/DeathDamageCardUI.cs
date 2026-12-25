using System;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class DeathDamageCardUI : MonoBehaviour
{
    [Header("卡片层级")]
    [SerializeField] private GameObject _cardRoot;
    [SerializeField] private Image _portrait;
    [SerializeField] private TMP_Text _portraitFallback;
    [SerializeField] private TMP_Text _killerName;
    [SerializeField, ResourceId(typeof(TMP_SpriteAsset))]
    private string _weaponSpriteAssetId = "ui.killfeed.sprite_asset";

    [Header("人体伤害")]
    [SerializeField] private Image _head;
    [SerializeField] private Image _upperBody;
    [SerializeField] private Image _lowerBody;
    [SerializeField] private TMP_Text _headDamage;
    [SerializeField] private TMP_Text _upperDamage;
    [SerializeField] private TMP_Text _lowerDamage;
    [SerializeField] private Color _damageColor = new Color(1f, 0.14f, 0.17f, 1f);
    [SerializeField, ResourceId(typeof(TMP_SpriteAsset))]
    private string _bloodDropSpriteAssetId = "ui.death_damage.blood_drop_sprite_asset";

    [Header("击杀者剩余生命")]
    [SerializeField] private RectTransform _healthTrack;
    [SerializeField] private RectTransform _healthFill;
    [SerializeField] private TMP_Text _healthText;

    [Header("头像目录")]
    [SerializeField, ResourceId(typeof(PlayerAvatarCatalogSO))]
    private string _portraitCatalogId = PlayerAvatarCatalogSO.ResourceId;

    private int _loadVersion;
    private string _loadedPortraitId;
    private string _loadedWeaponSpriteAssetId;
    private string _loadedDropId;
    private ResourceMgr _resources;
    private string _playerName;
    private string _weaponIconId;

    private void Awake()
    {
        Hide();
    }

    private void OnDestroy()
    {
        ReleaseLoadedResources();
    }

    public void Show(string playerName, string modelId, string avatarId,
        bool isAI, bool isLocalPlayer, string accountId, string participantId,
        string weaponIconId, float headDamage, float upperDamage, float lowerDamage,
        float remainingHealth, float maximumHealth)
    {
        Hide();
        if (!_cardRoot)
        {
            Debug.LogError("死亡伤害卡缺少卡片根节点。", this);
            return;
        }

        _cardRoot.SetActive(true);
        _playerName = string.IsNullOrWhiteSpace(playerName) ? "未知击杀者" : playerName;
        _weaponIconId = weaponIconId;
        if (_killerName) _killerName.text = _playerName;
        RefreshPart(_head, _headDamage, headDamage, maximumHealth);
        RefreshPart(_upperBody, _upperDamage, upperDamage, maximumHealth);
        RefreshPart(_lowerBody, _lowerDamage, lowerDamage, maximumHealth);
        RefreshHealth(remainingHealth, maximumHealth);
        int version = _loadVersion;
        _ = LoadVisualsAsync(modelId, avatarId, isAI, isLocalPlayer, accountId,
            participantId, weaponIconId, version);
    }

    public void Hide()
    {
        _loadVersion++;
        if (_cardRoot) _cardRoot.SetActive(false);
        ReleaseLoadedResources();
        if (_portrait)
        {
            _portrait.sprite = null;
            _portrait.enabled = false;
        }
        if (_killerName) _killerName.spriteAsset = null;
        if (_portraitFallback) _portraitFallback.gameObject.SetActive(true);
    }

    private void RefreshPart(Image part, TMP_Text label,
        float damage, float maximumHealth)
    {
        float fraction = Mathf.Clamp01(damage / Mathf.Max(1f, maximumHealth));
        if (part)
        {
            Color tint = _damageColor;
            tint.a = fraction;
            part.color = tint;
        }
        if (label)
        {
            label.text = Mathf.CeilToInt(Mathf.Max(0f, damage)) +
                " <sprite name=\"blood_drop\">";
        }
    }

    private void RefreshHealth(float remaining, float maximum)
    {
        float fraction = Mathf.Clamp01(remaining / Mathf.Max(1f, maximum));
        if (_healthFill && _healthTrack)
        {
            _healthFill.SetSizeWithCurrentAnchors(
                RectTransform.Axis.Horizontal, _healthTrack.rect.width * fraction);
        }
        if (_healthText)
        {
            _healthText.text = Mathf.CeilToInt(Mathf.Max(0f, remaining)) +
                " / " + Mathf.CeilToInt(Mathf.Max(1f, maximum));
        }
    }

    private async Task LoadVisualsAsync(string modelId, string avatarId, bool isAI,
        bool isLocalPlayer, string accountId, string participantId, string weaponIconId, int version)
    {
        try
        {
            ResourceMgr resources = ResourceMgr.instance;
            if (!resources) return;
            _resources = resources;

            if (!string.IsNullOrWhiteSpace(_bloodDropSpriteAssetId))
            {
                TMP_SpriteAsset drop = await resources.LoadAsync<TMP_SpriteAsset>(
                    _bloodDropSpriteAssetId);
                if (!this || version != _loadVersion)
                {
                    resources.Release<TMP_SpriteAsset>(_bloodDropSpriteAssetId);
                    return;
                }
                _loadedDropId = _bloodDropSpriteAssetId;
                if (_headDamage) _headDamage.spriteAsset = drop;
                if (_upperDamage) _upperDamage.spriteAsset = drop;
                if (_lowerDamage) _lowerDamage.spriteAsset = drop;
            }

            Sprite portrait = null;
            string portraitId = string.Empty;
            if (!isAI && PlayerAvatarLocalImage.IsImportedAvatar(avatarId))
            {
                portrait = isLocalPlayer
                    ? PlayerAvatarLocalImage.LoadImportedAvatar(accountId)
                    : PlayerAvatarLocalImage.ResolveImportedSprite(avatarId, participantId, false);
            }
            if (!portrait && (!string.IsNullOrWhiteSpace(avatarId) ||
                !string.IsNullOrWhiteSpace(modelId)))
            {
                PlayerAvatarCatalogSO catalog = await resources
                    .LoadAsync<PlayerAvatarCatalogSO>(_portraitCatalogId);
                if (!this || version != _loadVersion)
                {
                    resources.Release<PlayerAvatarCatalogSO>(_portraitCatalogId);
                    return;
                }
                portraitId = catalog
                    ? catalog.FindResourceId(avatarId, modelId, isAI) : string.Empty;
                resources.Release<PlayerAvatarCatalogSO>(_portraitCatalogId);
                if (!string.IsNullOrWhiteSpace(portraitId))
                {
                    portrait = await resources.LoadAsync<Sprite>(portraitId);
                    if (!this || version != _loadVersion)
                    {
                        resources.Release<Sprite>(portraitId);
                        return;
                    }
                    _loadedPortraitId = portraitId;
                }
            }
            if (_portrait)
            {
                _portrait.sprite = portrait;
                _portrait.enabled = portrait;
            }
            if (_portraitFallback) _portraitFallback.gameObject.SetActive(!portrait);

            if (!string.IsNullOrWhiteSpace(weaponIconId) &&
                !string.IsNullOrWhiteSpace(_weaponSpriteAssetId))
            {
                TMP_SpriteAsset weaponSprites = await resources
                    .LoadAsync<TMP_SpriteAsset>(_weaponSpriteAssetId);
                if (!this || version != _loadVersion)
                {
                    resources.Release<TMP_SpriteAsset>(_weaponSpriteAssetId);
                    return;
                }
                _loadedWeaponSpriteAssetId = _weaponSpriteAssetId;
                if (_killerName && weaponSprites &&
                    weaponSprites.GetSpriteIndexFromName(_weaponIconId) >= 0)
                {
                    _killerName.spriteAsset = weaponSprites;
                    _killerName.text = _playerName +
                        " <size=85%><sprite name=\"" + _weaponIconId +
                        "\"></size>";
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("加载死亡伤害卡资源失败：" + exception.Message, this);
        }
    }

    private void ReleaseLoadedResources()
    {
        ResourceMgr resources = _resources;
        if (!resources) return;
        if (!string.IsNullOrEmpty(_loadedPortraitId))
            resources.Release<Sprite>(_loadedPortraitId);
        if (!string.IsNullOrEmpty(_loadedWeaponSpriteAssetId))
            resources.Release<TMP_SpriteAsset>(_loadedWeaponSpriteAssetId);
        if (!string.IsNullOrEmpty(_loadedDropId))
            resources.Release<TMP_SpriteAsset>(_loadedDropId);
        _loadedPortraitId = null;
        _loadedWeaponSpriteAssetId = null;
        _loadedDropId = null;
    }
}
