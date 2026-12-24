using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PlayerCombatHudUI : MonoBehaviour
{
    private const float LowHealthThreshold = 0.85f;

    [Header("可替换美术素材")]
    [SerializeField, InspectorName("弹药底板")] private Sprite _ammoPanelSprite;
    [SerializeField, InspectorName("屏幕血污")] private Sprite _bloodOverlaySprite;
    [SerializeField, InspectorName("濒死红色辉光")] private Sprite _redGlowSprite;

    [Header("左下角携带与防护（Prefab 原生层级）")]
    [SerializeField, InspectorName("携带与防护根节点")] private RectTransform _equipmentStatusRoot;
    [SerializeField, InspectorName("C4 携带图标")] private Image _bombCarriedIcon;
    [SerializeField, InspectorName("头盔耐久剪影")] private Image _helmetDurabilityFill;
    [SerializeField, InspectorName("护甲耐久剪影")] private Image _armorDurabilityFill;

    [Header("低血量表现")]
    [SerializeField, Range(0f, 1f), InspectorName("血污最大透明度")] private float _maximumBloodAlpha = 0.85f;
    [SerializeField, Range(0f, 1f), InspectorName("辉光最大透明度")] private float _maximumGlowAlpha = 0.95f;
    [SerializeField, Range(0f, 1f), InspectorName("半血以下灰幕最大透明度")] private float _maximumGrayAlpha = 0.48f;
    [SerializeField, Min(0.01f), InspectorName("淡入淡出速度")] private float _overlayFollowSpeed = 5f;
    [SerializeField, Min(0.01f), InspectorName("濒死心跳频率")] private float _breathingFrequency = 1.15f;
    [SerializeField, Range(0f, 0.5f), InspectorName("濒死心跳幅度")] private float _breathingAmplitude = 0.26f;

    private CanvasGroup _hudGroup;
    private RectTransform _offscreenWarningRoot;
    private Slider _healthSlider;
    private Image _healthBackground;
    private Image _healthFill;
    private Image _healthFrame;
    private Image _ammoPanel;
    private Image _weaponSilhouette;
    private TMP_Text _magazineText;
    private TMP_Text _reserveText;
    private Image _bloodOverlay;
    private Image _redGlow;
    private Image _grayOverlay;
    private Sprite _fallbackBloodSprite;
    private Sprite _fallbackGlowSprite;

    private CharacterHealth _health;
    private PlayerLifeCtrl _life;
    private WeaponActionCtrl _weaponAction;
    private WeaponCombatCtrl _weaponCombat;
    private PlayerArmorCtrl _armor;
    private PlayerThrowableCtrl _throwable;
    private GameObject _boundPlayer;
    private MatchManager _matchManager;
    private ResourceMgr _resources;
    private string _loadedSilhouetteId;
    private ResourceScope _throwableResources;
    private readonly List<Image> _throwableIcons = new List<Image>(4);
    private readonly List<string> _throwableDisplayIds = new List<string>(4);
    private readonly List<string> _loadedThrowableIds = new List<string>(4);
    private readonly List<Image> _offscreenThrowableWarnings = new List<Image>(8);
    private readonly List<Image> _offscreenThrowableArrows = new List<Image>(8);
    private int _throwableIconVersion;
    private float _nextThrowableIconRefresh;
    private int _silhouetteLoadVersion;
    private float _targetDamageSeverity;
    private float _displayedDamageSeverity;
    private float _healthNormalized = 1f;
    private bool _isBound;
    private bool _hasExplicitBindingRequest;
    private bool _postMatchHidden;
    private bool _replayOverride;
    private string _replayWeaponResourceId;
    private float _prePostMatchAlpha = 1f;
    private bool _prePostMatchInteractable;
    private bool _prePostMatchBlocksRaycasts;

    public bool IsHudVisible { get { return _hudGroup && _hudGroup.alpha > 0.5f; } }
    public float HealthNormalized { get { return _healthSlider ? _healthSlider.value : 0f; } }
    public float DamageSeverity { get { return _displayedDamageSeverity; } }
    public Slider HealthSlider { get { return _healthSlider; } }
    public Image WeaponSilhouette { get { return _weaponSilhouette; } }
    public TMP_Text MagazineText { get { return _magazineText; } }
    public TMP_Text ReserveText { get { return _reserveText; } }
    public Image BloodOverlay { get { return _bloodOverlay; } }
    public Image RedGlow { get { return _redGlow; } }

    public void SetPostMatchHidden(bool hidden)
    {
        if (_postMatchHidden == hidden)
        {
            return;
        }
        _postMatchHidden = hidden;
        if (!_hudGroup)
        {
            return;
        }
        if (hidden)
        {
            _prePostMatchAlpha = _hudGroup.alpha;
            _prePostMatchInteractable = _hudGroup.interactable;
            _prePostMatchBlocksRaycasts = _hudGroup.blocksRaycasts;
            _hudGroup.alpha = 0f;
            _hudGroup.interactable = false;
            _hudGroup.blocksRaycasts = false;
        }
        else
        {
            _hudGroup.alpha = _prePostMatchAlpha;
            _hudGroup.interactable = _prePostMatchInteractable;
            _hudGroup.blocksRaycasts = _prePostMatchBlocksRaycasts;
        }
    }

    public void SetBombCarried(bool carried)
    {
        if (_bombCarriedIcon)
        {
            _bombCarriedIcon.gameObject.SetActive(carried);
        }
    }

    public void BeginReplayOverride()
    {
        _replayOverride = true;
        _replayWeaponResourceId = string.Empty;
        SetPostMatchHidden(false);
        SetAlive(true);
    }

    public void ApplyReplaySnapshot(MatchReplayActorFrame actor)
    {
        if (!_replayOverride || actor == null) return;
        HandleHealthChanged(Mathf.Clamp01(actor.HealthNormalized), 1f);
        HandleAmmoChanged(actor.MagazineAmmo, actor.ReserveAmmo);
        SetBombCarried(actor.IsBombSelected);
        float armor = Mathf.Clamp01(actor.ArmorNormalized);
        if (_armorDurabilityFill)
        {
            _armorDurabilityFill.fillAmount = armor;
            SetQueuedIconVisible(_armorDurabilityFill, armor > 0f);
        }
        float helmet = Mathf.Clamp01(actor.HelmetNormalized);
        if (_helmetDurabilityFill)
        {
            _helmetDurabilityFill.fillAmount = helmet;
            SetQueuedIconVisible(_helmetDurabilityFill, helmet > 0f && actor.HasHelmet);
        }
        SetAlive(actor.IsAlive);
        if (!string.Equals(
            _replayWeaponResourceId,
            actor.WeaponResourceId,
            StringComparison.Ordinal))
        {
            _replayWeaponResourceId = actor.WeaponResourceId ?? string.Empty;
            _ = ApplyReplayWeaponAsync(_replayWeaponResourceId);
        }
    }

    public void EndReplayOverride()
    {
        if (!_replayOverride) return;
        _replayOverride = false;
        _replayWeaponResourceId = string.Empty;
        if (_health) HandleHealthChanged(_health.CurrentHealth, _health.MaxHealth);
        if (_weaponCombat) HandleAmmoChanged(
            _weaponCombat.MagazineAmmo,
            _weaponCombat.ReserveAmmo);
        SetAlive(_health && !_health.IsDead && _life && !_life.IsDead);
        RefreshBombCarried();
        RefreshProtectionVisuals();
    }

    private async System.Threading.Tasks.Task ApplyReplayWeaponAsync(string resourceId)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            HandleWeaponChanged(null);
            return;
        }
        ResourceMgr resources = ResourceMgr.instance;
        WeaponDefinitionSO weapon = await resources.LoadAsync<WeaponDefinitionSO>(resourceId);
        if (!this || !_replayOverride ||
            !string.Equals(_replayWeaponResourceId, resourceId, StringComparison.Ordinal))
        {
            if (weapon) resources.Release<WeaponDefinitionSO>(resourceId);
            return;
        }
        HandleWeaponChanged(weapon);
        resources.Release<WeaponDefinitionSO>(resourceId);
    }

    private void Awake()
    {
        BuildInterface();
        if (!TryGetComponent<MatchFeedbackBinding>(out _))
        {
            gameObject.AddComponent<MatchFeedbackBinding>();
        }
        ApplyConfiguredSprites();
        SetAlive(false);
    }

    private void Start()
    {
        BindMatchEvents();
        if (!_isBound && !_hasExplicitBindingRequest)
        {
            LocalPlayerLocator.TryGet(out GameObject player);
            Bind(player);
        }
    }

    private void Update()
    {
        if (_isBound && !_armor) TryBindArmor();
        float follow = 1f - Mathf.Exp(-_overlayFollowSpeed * Time.unscaledDeltaTime);
        _displayedDamageSeverity = Mathf.Lerp(
            _displayedDamageSeverity, _targetDamageSeverity, follow);
        if (_displayedDamageSeverity < 0.001f && _targetDamageSeverity <= 0f)
        {
            _displayedDamageSeverity = 0f;
        }

        UpdateDamageOverlays();
        if (Time.unscaledTime >= _nextThrowableIconRefresh)
        {
            _nextThrowableIconRefresh = Time.unscaledTime + 0.2f;
            RefreshThrowableIcons();
        }
    }

    private void LateUpdate()
    {
        RefreshOffscreenThrowableWarnings();
    }

    private void OnDestroy()
    {
        UnbindMatchEvents();
        Unbind();
        ReleaseSilhouette();
        _throwableResources?.Dispose();
        _throwableResources = null;
        DestroyRuntimeSprite(_fallbackBloodSprite);
        DestroyRuntimeSprite(_fallbackGlowSprite);
    }

    public void Bind(GameObject localPlayer)
    {
        _hasExplicitBindingRequest = true;
        Unbind();
        if (!localPlayer)
        {
            SetAlive(false);
            return;
        }

        _health = localPlayer.GetComponent<CharacterHealth>();
        _life = localPlayer.GetComponent<PlayerLifeCtrl>();
        _weaponAction = localPlayer.GetComponent<WeaponActionCtrl>();
        _weaponCombat = localPlayer.GetComponent<WeaponCombatCtrl>();
        _throwable = localPlayer.GetComponent<PlayerThrowableCtrl>();
        _boundPlayer = localPlayer;
        if (!_health || !_life || !_weaponAction || !_weaponCombat)
        {
            Unbind();
            SetAlive(false);
            return;
        }

        _health.HealthChanged += HandleHealthChanged;
        _health.Died += HandleDied;
        _life.Respawned += HandleRespawned;
        _weaponAction.WeaponChanged += HandleWeaponChanged;
        _weaponCombat.AmmoChanged += HandleAmmoChanged;
        TryBindArmor();
        _isBound = true;

        HandleHealthChanged(_health.CurrentHealth, _health.MaxHealth);
        HandleWeaponChanged(_weaponAction.CurrentWeaponData);
        HandleAmmoChanged(_weaponCombat.MagazineAmmo, _weaponCombat.ReserveAmmo);
        SetAlive(!_health.IsDead && !_life.IsDead);
        RefreshBombCarried();
        RefreshProtectionVisuals();
    }

    public void ApplyArtSprites(
        Sprite healthBackground,
        Sprite healthFill,
        Sprite healthFrame,
        Sprite ammoPanel,
        Sprite bloodOverlay,
        Sprite redGlow)
    {
        _ammoPanelSprite = ammoPanel;
        _bloodOverlaySprite = bloodOverlay;
        _redGlowSprite = redGlow;
        ApplyConfiguredSprites();
    }

    private void Unbind()
    {
        if (_health)
        {
            _health.HealthChanged -= HandleHealthChanged;
            _health.Died -= HandleDied;
        }
        if (_life)
        {
            _life.Respawned -= HandleRespawned;
        }
        if (_weaponAction)
        {
            _weaponAction.WeaponChanged -= HandleWeaponChanged;
        }
        if (_weaponCombat)
        {
            _weaponCombat.AmmoChanged -= HandleAmmoChanged;
        }
        if (_armor) _armor.ArmorChanged -= HandleArmorChanged;

        _health = null;
        _life = null;
        _weaponAction = null;
        _weaponCombat = null;
        _throwable = null;
        _armor = null;
        _boundPlayer = null;
        _isBound = false;
        ClearDamageScreen();
        SetBombCarried(false);
        RefreshProtectionVisuals();
        RefreshThrowableIcons();
    }

    private void BindMatchEvents()
    {
        if (_matchManager)
        {
            return;
        }

        _matchManager = MatchManager.Instance;
        _matchManager.BombCarrierChanged += HandleBombCarrierChanged;
        _matchManager.RoundStateChanged += HandleMatchStateChanged;
        RefreshBombCarried();
    }

    private void UnbindMatchEvents()
    {
        if (!_matchManager)
        {
            return;
        }

        _matchManager.BombCarrierChanged -= HandleBombCarrierChanged;
        _matchManager.RoundStateChanged -= HandleMatchStateChanged;
        _matchManager = null;
    }

    private void HandleBombCarrierChanged(PlayerInfo carrier)
    {
        SetBombCarried(_health && carrier && carrier == _health.PlayerInfo);
    }

    private void HandleMatchStateChanged(MatchState state)
    {
        RefreshBombCarried();
    }

    private void RefreshBombCarried()
    {
        MatchConfig config = _matchManager ? _matchManager.Config : null;
        if (config == null || _matchManager.State == MatchState.Idle ||
            !config.Mode || config.Mode.Kind != ModeKind.Bomb)
        {
            SetBombCarried(false);
            return;
        }

        HandleBombCarrierChanged(_matchManager.BombCarrier);
    }

    private void HandleHealthChanged(float current, float maximum)
    {
        float normalized = maximum > 0f ? Mathf.Clamp01(current / maximum) : 0f;
        _healthNormalized = normalized;
        if (_healthSlider)
        {
            _healthSlider.SetValueWithoutNotify(normalized);
        }

        float linearSeverity = normalized < LowHealthThreshold && normalized > 0f
            ? Mathf.InverseLerp(LowHealthThreshold, 0f, normalized)
            : 0f;
        float fullSeverityPoint = Mathf.InverseLerp(LowHealthThreshold, 0f, 0.5f);
        _targetDamageSeverity = Mathf.Clamp01(linearSeverity / fullSeverityPoint);
        if (_health && _health.IsDead)
        {
            SetAlive(false);
        }
    }

    private void TryBindArmor()
    {
        if (_armor || !_boundPlayer) return;
        _armor = _boundPlayer.GetComponent<PlayerArmorCtrl>();
        if (!_armor) return;
        _armor.ArmorChanged += HandleArmorChanged;
        RefreshProtectionVisuals();
    }

    private void HandleArmorChanged(float current, float maximum)
    {
        RefreshProtectionVisuals();
    }

    private void RefreshProtectionVisuals()
    {
        float normalized = _armor
            ? Mathf.Clamp01(_armor.Armor / Mathf.Max(1f, _armor.MaximumArmor))
            : 0f;
        float helmetNormalized = _armor
            ? Mathf.Clamp01(_armor.HelmetDurability / Mathf.Max(1f, _armor.MaximumHelmetDurability))
            : 0f;
        if (_armorDurabilityFill)
        {
            _armorDurabilityFill.fillAmount = normalized;
            SetQueuedIconVisible(_armorDurabilityFill, normalized > 0f);
        }
        if (_helmetDurabilityFill)
        {
            _helmetDurabilityFill.fillAmount = helmetNormalized;
            SetQueuedIconVisible(_helmetDurabilityFill,
                _armor && _armor.HasHelmet && helmetNormalized > 0f);
        }
    }

    private static void SetQueuedIconVisible(Image image, bool visible)
    {
        if (!image) return;
        image.gameObject.SetActive(visible);
    }

    private void RefreshThrowableIcons()
    {
        if (!_throwable || !_equipmentStatusRoot) return;
        List<string> ids = new List<string>(4);
        _throwable.CollectThrowableSilhouetteResourceIds(ids);
        if (ids.Count > 4) ids.RemoveRange(4, ids.Count - 4);
        if (SameIds(ids, _loadedThrowableIds)) return;
        _loadedThrowableIds.Clear();
        _loadedThrowableIds.AddRange(ids);
        _ = LoadThrowableIconsAsync(ids, ++_throwableIconVersion);
    }

    private Transform ResolveThrowableIconContainer()
    {
        if (_equipmentStatusRoot)
        {
            if (_equipmentStatusRoot.GetComponent<HorizontalLayoutGroup>())
                return _equipmentStatusRoot;
            Transform content = _equipmentStatusRoot.Find("Content");
            if (content && content.GetComponent<HorizontalLayoutGroup>())
                return content;
        }
        return _equipmentStatusRoot;
    }

    private async System.Threading.Tasks.Task LoadThrowableIconsAsync(List<string> ids, int version)
    {
        _throwableResources?.Dispose();
        _throwableResources = null;
        for (int index = 0; index < _throwableIcons.Count; index++)
            if (_throwableIcons[index]) _throwableIcons[index].gameObject.SetActive(false);
        if (ids.Count == 0 || !this) return;
        ResourceMgr manager = ResourceMgr.instance;
        if (!manager) return;
        ResourceScope scope = new ResourceScope(manager);
        _throwableResources = scope;
        for (int index = 0; index < ids.Count; index++)
        {
            if (version != _throwableIconVersion || scope.IsDisposed) return;
            Sprite sprite = await scope.LoadAsync<Sprite>(ids[index]);
            if (!this || version != _throwableIconVersion || scope.IsDisposed) return;
            Image icon = index < _throwableIcons.Count ? _throwableIcons[index] : null;
            if (!icon)
            {
                Transform container = ResolveThrowableIconContainer();
                GameObject objectInstance = CreateUiObject("投掷物剪影_" + index, container);
                icon = objectInstance.AddComponent<Image>();
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                RectTransform rect = icon.rectTransform;
                rect.anchorMin = new Vector2(0f, 0.5f);
                rect.anchorMax = new Vector2(0f, 0.5f);
                rect.pivot = new Vector2(0f, 0.5f);
                rect.sizeDelta = new Vector2(34f, 34f);
                LayoutElement layoutElement = objectInstance.AddComponent<LayoutElement>();
                layoutElement.minWidth = 34f;
                layoutElement.preferredWidth = 34f;
                layoutElement.flexibleWidth = 0f;
                layoutElement.minHeight = 34f;
                layoutElement.preferredHeight = 34f;
                layoutElement.flexibleHeight = 0f;
                _throwableIcons.Add(icon);
            }
            icon.sprite = sprite;
            icon.enabled = sprite;
            icon.gameObject.SetActive(sprite);
        }
    }

    private static bool SameIds(List<string> left, List<string> right)
    {
        if (left.Count != right.Count) return false;
        for (int index = 0; index < left.Count; index++)
            if (!string.Equals(left[index], right[index], StringComparison.Ordinal)) return false;
        return true;
    }

    private void HandleDied()
    {
        ClearDamageScreen();
        SetAlive(false);
    }

    private void HandleRespawned()
    {
        ClearDamageScreen();
        HandleHealthChanged(_health ? _health.CurrentHealth : 0f, _health ? _health.MaxHealth : 1f);
        HandleAmmoChanged(
            _weaponCombat ? _weaponCombat.MagazineAmmo : 0,
            _weaponCombat ? _weaponCombat.ReserveAmmo : 0);
        SetAlive(true);
    }

    private async void HandleWeaponChanged(WeaponDefinitionSO weapon)
    {
        int version = ++_silhouetteLoadVersion;
        ReleaseSilhouette();
        if (_weaponSilhouette)
        {
            _weaponSilhouette.sprite = null;
            _weaponSilhouette.enabled = false;
        }
        if (!weapon || string.IsNullOrWhiteSpace(weapon.Basic.SilhouetteResourceId))
        {
            return;
        }

        string resourceId = weapon.Basic.SilhouetteResourceId;
        try
        {
            _resources = ResourceMgr.instance;
            Sprite sprite = await _resources.LoadAsync<Sprite>(resourceId);
            if (!this || version != _silhouetteLoadVersion)
            {
                _resources.Release<Sprite>(resourceId);
                return;
            }
            if (!sprite)
            {
                _resources.Release<Sprite>(resourceId);
                return;
            }

            _loadedSilhouetteId = resourceId;
            _weaponSilhouette.sprite = sprite;
            _weaponSilhouette.enabled = true;
        }
        catch (Exception exception)
        {
            if (this && isActiveAndEnabled && version == _silhouetteLoadVersion)
            {
                Debug.LogWarning($"武器剪影加载失败：{exception.Message}", this);
            }
        }
    }

    private void ReleaseSilhouette()
    {
        if (_resources && !string.IsNullOrWhiteSpace(_loadedSilhouetteId))
        {
            _resources.Release<Sprite>(_loadedSilhouetteId);
        }
        _loadedSilhouetteId = string.Empty;
    }

    private void HandleAmmoChanged(int magazine, int reserve)
    {
        if (_magazineText)
        {
            _magazineText.text = Mathf.Max(0, magazine).ToString("00") + "/" +
                Mathf.Max(0, reserve).ToString("000");
        }
        if (_reserveText)
        {
            _reserveText.text = Mathf.Max(0, reserve).ToString("000");
        }
    }

    private void SetAlive(bool isAlive)
    {
        if (!_hudGroup)
        {
            return;
        }
        _hudGroup.alpha = _postMatchHidden ? 0f : isAlive ? 1f : 0f;
        _hudGroup.interactable = false;
        _hudGroup.blocksRaycasts = false;
        if (_equipmentStatusRoot) _equipmentStatusRoot.gameObject.SetActive(isAlive);
        if (isAlive) RefreshProtectionVisuals();
    }

    private void UpdateDamageOverlays()
    {
        if (!_bloodOverlay || !_redGlow || !_grayOverlay)
        {
            return;
        }

        float severity = IsHudVisible ? _displayedDamageSeverity : 0f;
        float pulse = _healthNormalized > 0f && _healthNormalized < 0.2f
            ? 1f - _breathingAmplitude + _breathingAmplitude *
                Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f * _breathingFrequency)
            : 1f;
        float graySeverity = IsHudVisible && _healthNormalized > 0f
            ? Mathf.InverseLerp(0.5f, 0f, _healthNormalized)
            : 0f;
        SetImageAlpha(_grayOverlay, graySeverity * _maximumGrayAlpha);
        SetImageAlpha(_bloodOverlay, severity * _maximumBloodAlpha * pulse);
        SetImageAlpha(_redGlow, severity * _maximumGlowAlpha * pulse);
        _grayOverlay.enabled = graySeverity > 0.001f;
        _bloodOverlay.enabled = severity > 0.001f;
        _redGlow.enabled = severity > 0.001f;
    }

    private void ClearDamageScreen()
    {
        _healthNormalized = 1f;
        _targetDamageSeverity = 0f;
        _displayedDamageSeverity = 0f;
        UpdateDamageOverlays();
    }

    private void BuildInterface()
    {
        GameObject root = CreateUiObject("战斗状态HUD", transform);
        Stretch(root.GetComponent<RectTransform>());
        GameObject warningRoot = CreateUiObject("屏幕边缘投掷物警示层", root.transform);
        _offscreenWarningRoot = warningRoot.GetComponent<RectTransform>();
        Stretch(_offscreenWarningRoot);
        Canvas warningCanvas = warningRoot.AddComponent<Canvas>();
        warningCanvas.overrideSorting = true;
        warningCanvas.sortingOrder = short.MaxValue - 1;
        _hudGroup = root.AddComponent<CanvasGroup>();

        _grayOverlay = CreateImage("半血以下灰幕", root.transform,
            new Color(0.18f, 0.19f, 0.21f, 0f));
        Stretch(_grayOverlay.rectTransform);
        _grayOverlay.raycastTarget = false;

        _bloodOverlay = CreateImage("受伤血污", root.transform, Color.white);
        Stretch(_bloodOverlay.rectTransform);
        _bloodOverlay.raycastTarget = false;

        _redGlow = CreateImage("濒死红色辉光", root.transform, new Color(0.75f, 0.015f, 0.01f, 0f));
        Stretch(_redGlow.rectTransform);
        _redGlow.raycastTarget = false;

        BuildHealth(root.transform);
        BuildAmmo(root.transform);
    }

    private void RefreshOffscreenThrowableWarnings()
    {
        Camera camera = PlayerViewEndpoint.ActiveViewCamera;
        PlayerMoveCtrl move = _boundPlayer ? _boundPlayer.GetComponent<PlayerMoveCtrl>() : null;
        PlayerDataSO data = move ? move.PlayerData : null;
        if (!_isBound || !camera || !data || data.ThrowableWarningUiDistance <= 0f)
        {
            SetOffscreenWarningsVisible(0);
            return;
        }

        RectTransform root = _offscreenWarningRoot;
        if (!root) return;
        IReadOnlyList<ThrowableEffectBase> warnings = ThrowableEffectBase.ActiveWarnings;
        int shown = 0;
        for (int index = 0; index < warnings.Count; index++)
        {
            ThrowableEffectBase effect = warnings[index];
            if (!effect || !GameplaySimulation.SameWorld(_boundPlayer.transform, effect) ||
                Vector3.Distance(_boundPlayer.transform.position, effect.transform.position) >
                    data.ThrowableWarningUiDistance || !effect.IsWarningVisibleFrom(camera)) continue;

            Vector3 viewport = camera.WorldToViewportPoint(effect.WarningIconPosition);
            if (viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f &&
                viewport.y >= 0f && viewport.y <= 1f) continue;

            Image warning = GetOffscreenWarning(shown++);
            warning.sprite = effect.WarningIconSprite;
            warning.enabled = warning.sprite;
            Vector2 direction = new Vector2(viewport.x - 0.5f, viewport.y - 0.5f);
            if (viewport.z <= 0f) direction = -direction;
            if (direction.sqrMagnitude < 0.0001f) direction = Vector2.up;
            direction.Normalize();
            float horizontalLimit = Mathf.Max(50f, root.rect.width * 0.5f - 65f);
            float verticalLimit = Mathf.Max(50f, root.rect.height * 0.5f - 65f);
            float edgeScale = Mathf.Min(
                horizontalLimit / Mathf.Max(0.0001f, Mathf.Abs(direction.x)),
                verticalLimit / Mathf.Max(0.0001f, Mathf.Abs(direction.y)));
            warning.rectTransform.anchoredPosition = direction * edgeScale;
            Image arrow = _offscreenThrowableArrows[shown - 1];
            arrow.sprite = effect.WarningArrowSprite;
            arrow.enabled = arrow.sprite;
            arrow.rectTransform.anchoredPosition = direction * edgeScale * 0.5f;
            arrow.rectTransform.localRotation = Quaternion.Euler(
                0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f);
        }
        SetOffscreenWarningsVisible(shown);
    }

    private Image GetOffscreenWarning(int index)
    {
        while (_offscreenThrowableWarnings.Count <= index)
        {
            GameObject item = CreateUiObject(
                "屏幕边缘投掷物警示_" + _offscreenThrowableWarnings.Count,
                _offscreenWarningRoot);
            Image image = item.AddComponent<Image>();
            image.preserveAspect = true;
            image.raycastTarget = false;
            image.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            image.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            image.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            image.rectTransform.sizeDelta = new Vector2(84f, 84f);
            _offscreenThrowableWarnings.Add(image);
            GameObject arrowObject = CreateUiObject("投掷物方向箭头", item.transform);
            Image arrow = arrowObject.AddComponent<Image>();
            arrow.preserveAspect = true;
            arrow.raycastTarget = false;
            arrow.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            arrow.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            arrow.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            arrow.rectTransform.sizeDelta = new Vector2(36f, 84f);
            arrow.sprite = null;
            arrow.enabled = arrow.sprite;
            _offscreenThrowableArrows.Add(arrow);
        }
        Image result = _offscreenThrowableWarnings[index];
        result.gameObject.SetActive(true);
        return result;
    }


    private void SetOffscreenWarningsVisible(int visibleCount)
    {
        for (int index = 0; index < _offscreenThrowableWarnings.Count; index++)
            if (_offscreenThrowableWarnings[index])
                _offscreenThrowableWarnings[index].gameObject.SetActive(index < visibleCount);
    }

    private void BuildHealth(Transform root)
    {
        GameObject healthRoot = CreateUiObject("左下角生命", root);
        RectTransform rect = healthRoot.GetComponent<RectTransform>();
        Anchor(rect, new Vector2(0f, 0f), new Vector2(0f, 0f),
            new Vector2(520f, 34f), new Vector2(42f, 42f), new Vector2(0f, 0f));

        _healthSlider = healthRoot.AddComponent<Slider>();
        _healthSlider.minValue = 0f;
        _healthSlider.maxValue = 1f;
        _healthSlider.value = 1f;
        _healthSlider.direction = Slider.Direction.LeftToRight;
        _healthSlider.transition = Selectable.Transition.None;
        _healthSlider.interactable = false;

        _healthBackground = CreateImage("生命背景", healthRoot.transform,
            Color.black);
        Stretch(_healthBackground.rectTransform);

        GameObject fillArea = CreateUiObject("生命填充区域", healthRoot.transform);
        RectTransform fillAreaRect = fillArea.GetComponent<RectTransform>();
        Stretch(fillAreaRect, new Vector2(4f, 4f), new Vector2(-4f, -4f));
        _healthFill = CreateImage("生命填充", fillArea.transform,
            Color.white);
        Stretch(_healthFill.rectTransform);
        _healthFill.type = Image.Type.Simple;
        _healthSlider.fillRect = _healthFill.rectTransform;
        _healthSlider.targetGraphic = _healthFill;

        _healthFrame = CreateImage("生命异形框", healthRoot.transform,
            Color.clear);
        Stretch(_healthFrame.rectTransform);
        _healthFrame.raycastTarget = false;
    }

    private void BuildAmmo(Transform root)
    {
        GameObject ammoRoot = CreateUiObject("右下角枪械弹药", root);
        RectTransform rect = ammoRoot.GetComponent<RectTransform>();
        Anchor(rect, new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(360f, 128f), new Vector2(-54f, 58f), new Vector2(1f, 0f));

        _ammoPanel = CreateImage("弹药半透明底板", ammoRoot.transform,
            new Color(0.018f, 0.02f, 0.018f, 0.72f));
        Stretch(_ammoPanel.rectTransform);

        _weaponSilhouette = CreateImage("当前枪械剪影", ammoRoot.transform, Color.white);
        Anchor(_weaponSilhouette.rectTransform, new Vector2(0f, 0f), new Vector2(0.62f, 1f),
            new Vector2(-44f, -30f), new Vector2(8f, 1f), new Vector2(0f, 0.5f));
        _weaponSilhouette.preserveAspect = true;
        _weaponSilhouette.enabled = false;

        _magazineText = CreateText("弹药总览", ammoRoot.transform, 32f, FontStyles.Bold);
        Anchor(_magazineText.rectTransform, new Vector2(0.58f, 0f), new Vector2(1f, 1f),
            new Vector2(-28f, -34f), new Vector2(-18f, 0f), new Vector2(0f, 0.5f));
        _magazineText.alignment = TextAlignmentOptions.MidlineRight;
        _magazineText.text = "00/000";

        _reserveText = CreateText("备弹", ammoRoot.transform, 24f, FontStyles.Normal);
        Anchor(_reserveText.rectTransform, new Vector2(0.68f, 0f), new Vector2(1f, 0f),
            new Vector2(-14f, 48f), new Vector2(0f, 12f), new Vector2(0f, 0f));
        _reserveText.alignment = TextAlignmentOptions.BottomLeft;
        _reserveText.color = new Color(0.78f, 0.78f, 0.72f, 1f);
        _reserveText.text = "000";
        _reserveText.gameObject.SetActive(false);
    }

    private void ApplyConfiguredSprites()
    {
        ApplySprite(_ammoPanel, _ammoPanelSprite);
        if (_bloodOverlay)
        {
            if (!_fallbackBloodSprite)
            {
                _fallbackBloodSprite = CreateDamageFallbackSprite(true);
            }
            ApplySprite(_bloodOverlay, _bloodOverlaySprite
                ? _bloodOverlaySprite
                : _fallbackBloodSprite);
        }
        if (_redGlow)
        {
            if (!_fallbackGlowSprite)
            {
                _fallbackGlowSprite = CreateDamageFallbackSprite(false);
            }
            ApplySprite(_redGlow, _redGlowSprite
                ? _redGlowSprite
                : _fallbackGlowSprite);
        }
    }

    private static void ApplySprite(Image image, Sprite sprite)
    {
        if (!image || !sprite)
        {
            return;
        }
        image.sprite = sprite;
        image.type = Image.Type.Simple;
        image.preserveAspect = false;
    }

    private static GameObject CreateUiObject(string objectName, Transform parent)
    {
        GameObject instance = new GameObject(objectName, typeof(RectTransform));
        instance.transform.SetParent(parent, false);
        return instance;
    }

    private static Image CreateImage(string objectName, Transform parent, Color color)
    {
        GameObject instance = CreateUiObject(objectName, parent);
        Image image = instance.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static TextMeshProUGUI CreateText(
        string objectName, Transform parent, float size, FontStyles style)
    {
        GameObject instance = CreateUiObject(objectName, parent);
        TextMeshProUGUI text = instance.AddComponent<TextMeshProUGUI>();
        text.fontSize = size;
        text.fontStyle = style;
        text.color = new Color(0.94f, 0.93f, 0.86f, 1f);
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        return text;
    }

    private static void Stretch(
        RectTransform rect, Vector2 offsetMin = default, Vector2 offsetMax = default)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    private static void Anchor(
        RectTransform rect,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 sizeDelta,
        Vector2 position,
        Vector2 pivot)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.sizeDelta = sizeDelta;
        rect.anchoredPosition = position;
    }

    private static void SetImageAlpha(Image image, float alpha)
    {
        Color color = image.color;
        color.a = Mathf.Clamp01(alpha);
        image.color = color;
    }

    private static Sprite CreateDamageFallbackSprite(bool blood)
    {
        const int width = 512;
        const int height = 288;
        Texture2D texture = new Texture2D(
            width, height, TextureFormat.RGBA32, false, true)
        {
            name = blood ? "运行时血污兜底遮罩" : "运行时红光兜底遮罩",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        Color[] pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            float v = (y + 0.5f) / height;
            for (int x = 0; x < width; x++)
            {
                float u = (x + 0.5f) / width;
                float edgeDistance = Mathf.Min(
                    Mathf.Min(u, 1f - u),
                    Mathf.Min(v, 1f - v));
                float edgeRange = blood ? 0.22f : 0.3f;
                float edge = 1f - Mathf.SmoothStep(
                    0f,
                    1f,
                    Mathf.InverseLerp(0f, edgeRange, edgeDistance));
                float alpha;
                Color color;
                if (blood)
                {
                    float coarse = Mathf.PerlinNoise(x * 0.027f + 13.7f, y * 0.031f + 4.1f);
                    float fine = Mathf.PerlinNoise(x * 0.083f + 31.2f, y * 0.071f + 8.6f);
                    float breakup = Mathf.SmoothStep(
                        0f,
                        1f,
                        Mathf.InverseLerp(
                            0.38f,
                            0.78f,
                            coarse * 0.72f + fine * 0.28f));
                    alpha = edge * breakup;
                    color = new Color(0.3f, 0.006f, 0.003f, alpha);
                }
                else
                {
                    alpha = edge * edge;
                    color = new Color(1f, 1f, 1f, alpha);
                }
                pixels[y * width + x] = color;
            }
        }
        texture.SetPixels(pixels);
        texture.Apply(false, false);
        Sprite sprite = Sprite.Create(
            texture,
            new Rect(0f, 0f, width, height),
            new Vector2(0.5f, 0.5f),
            100f,
            0u,
            SpriteMeshType.FullRect);
        sprite.name = blood ? "运行时血污兜底精灵" : "运行时红光兜底精灵";
        return sprite;
    }

    private static void DestroyRuntimeSprite(Sprite sprite)
    {
        if (!sprite)
        {
            return;
        }
        Texture texture = sprite.texture;
        Destroy(sprite);
        if (texture)
        {
            Destroy(texture);
        }
    }
}
