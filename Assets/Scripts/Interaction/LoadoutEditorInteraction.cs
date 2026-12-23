using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

[DisallowMultipleComponent]
public sealed class LoadoutEditorInteraction : MonoBehaviour, IWorldInteraction
{
    [Header("战备界面")]
    [SerializeField] private LoadoutEditorTabletView _panelPrefab;
    [SerializeField] private BombShopCatalogSO _weaponCatalog;

    private readonly Dictionary<GameObject, Session> _sessions =
        new Dictionary<GameObject, Session>();
    private readonly List<GameObject> _sessionKeys = new List<GameObject>();

    public bool CanInteract(GameObject interactor)
    {
        return enabled && interactor && _panelPrefab && _weaponCatalog &&
            !_sessions.ContainsKey(interactor);
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor))
        {
            return;
        }
        EnsureEventSystem();
        Session session = new Session(this, interactor, _panelPrefab, _weaponCatalog);
        _sessions.Add(interactor, session);
        session.Open();
    }

    private void Update()
    {
        if (_sessions.Count == 0 || !InputMgr.instance ||
            !InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings))
        {
            return;
        }

        _sessionKeys.Clear();
        foreach (KeyValuePair<GameObject, Session> entry in _sessions)
        {
            if (IsLocallyControlled(entry.Key))
            {
                _sessionKeys.Add(entry.Key);
            }
        }
        for (int i = 0; i < _sessionKeys.Count; i++)
        {
            if (_sessions.TryGetValue(_sessionKeys[i], out Session session))
            {
                session.RequestClose();
            }
        }
    }

    private void OnDisable()
    {
        CloseAllImmediately();
    }

    private void OnDestroy()
    {
        CloseAllImmediately();
    }

    private void NotifySessionFinished(Session session)
    {
        if (session == null)
        {
            return;
        }
        if (session.Interactor && _sessions.TryGetValue(session.Interactor, out Session current) &&
            ReferenceEquals(current, session))
        {
            _sessions.Remove(session.Interactor);
        }
        session.Dispose();
    }

    private void CloseAllImmediately()
    {
        if (_sessions.Count == 0)
        {
            return;
        }
        _sessionKeys.Clear();
        foreach (KeyValuePair<GameObject, Session> entry in _sessions)
        {
            _sessionKeys.Add(entry.Key);
        }
        for (int i = 0; i < _sessionKeys.Count; i++)
        {
            if (_sessions.TryGetValue(_sessionKeys[i], out Session session))
            {
                session.Dispose();
            }
        }
        _sessions.Clear();
    }

    private static void EnsureEventSystem()
    {
        GameplayEventSystemUtility.Ensure();
    }

    private static bool IsLocallyControlled(GameObject interactor)
    {
        if (!interactor)
        {
            return false;
        }
        PlayerControlAuthorityCtrl authority =
            interactor.GetComponent<PlayerControlAuthorityCtrl>();
        return !authority || authority.IsLocallyControlled;
    }

    private sealed class Session : IDisposable
    {
        private readonly LoadoutEditorInteraction _owner;
        private readonly LoadoutEditorTabletView _prefab;
        private readonly BombShopCatalogSO _catalog;
        private readonly GameplayModalSession _modal;
        private readonly Dictionary<string, Sprite> _sprites =
            new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _loadedSpriteIds =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private LoadoutEditorTabletView _panel;
        private bool _closing;
        private bool _disposed;
        private int _loadVersion;

        public GameObject Interactor { get; private set; }

        public Session(
            LoadoutEditorInteraction owner,
            GameObject interactor,
            LoadoutEditorTabletView prefab,
            BombShopCatalogSO catalog)
        {
            _owner = owner;
            Interactor = interactor;
            _prefab = prefab;
            _catalog = catalog;
            _modal = new GameplayModalSession(this, interactor);
        }

        public async void Open()
        {
            _modal.Acquire();
            _panel = Instantiate(_prefab);
#if UNITY_EDITOR
            _panel.gameObject.hideFlags = HideFlags.DontSaveInEditor;
#endif
            _panel.Configure(
                PlayerLoadoutProfileService.ForInteractor(Interactor),
                HandlePanelCloseRequested);
            _panel.BindCatalog(_catalog.Items, _sprites);
            _panel.Open();
            int version = ++_loadVersion;
            try
            {
                await LoadSilhouettesAsync(version);
            }
            catch (Exception exception)
            {
                if (!_disposed)
                {
                    Debug.LogWarning("战备界面剪影加载失败：" + exception.Message, _owner);
                }
            }
        }

        public void RequestClose()
        {
            if (_closing || _disposed)
            {
                return;
            }
            _closing = true;
            if (_panel)
            {
                _panel.Close();
            }
            else
            {
                _owner.NotifySessionFinished(this);
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _loadVersion++;
            _modal.Release();
            if (_panel)
            {
                Destroy(_panel.gameObject);
                _panel = null;
            }
            ResourceMgr resources = ResourceMgr.instance;
            if (resources)
            {
                foreach (KeyValuePair<string, string> entry in _loadedSpriteIds)
                {
                    resources.Release<Sprite>(entry.Value);
                }
            }
            _loadedSpriteIds.Clear();
            _sprites.Clear();
            Interactor = null;
        }

        private async Task LoadSilhouettesAsync(int version)
        {
            ResourceMgr resources = ResourceMgr.instance;
            if (!resources)
            {
                return;
            }
            IReadOnlyList<BombShopItemConfig> items = _catalog.Items;
            for (int i = 0; i < items.Count; i++)
            {
                BombShopItemConfig item = items[i];
                if (item == null || item.Kind == BombShopItemKind.Armor ||
                    item.Kind == BombShopItemKind.Helmet ||
                    string.IsNullOrWhiteSpace(item.ResourceId))
                {
                    continue;
                }
                string spriteId = await ResolveSilhouetteResourceIdAsync(
                    resources,
                    item);
                Sprite sprite = await resources.LoadAsync<Sprite>(spriteId);
                if (_disposed || version != _loadVersion)
                {
                    if (sprite)
                    {
                        resources.Release<Sprite>(spriteId);
                    }
                    return;
                }
                if (!sprite)
                {
                    continue;
                }
                _sprites[item.ResourceId] = sprite;
                _loadedSpriteIds[item.ResourceId] = spriteId;
                if (_panel)
                {
                    _panel.BindCatalog(items, _sprites);
                }
            }
        }

        private static async Task<string> ResolveSilhouetteResourceIdAsync(
            ResourceMgr resources,
            BombShopItemConfig item)
        {
            if (item.Kind != BombShopItemKind.TacticalThrowable &&
                item.Kind != BombShopItemKind.DamageThrowable)
            {
                return item.ResourceId.EndsWith(".data", StringComparison.Ordinal)
                    ? item.ResourceId.Substring(0, item.ResourceId.Length - 5) + ".silhouette"
                    : item.ResourceId + ".silhouette";
            }

            ThrowableWeaponDefinitionSO definition = null;
            try
            {
                definition = await resources.LoadAsync<ThrowableWeaponDefinitionSO>(
                    item.ResourceId);
                if (definition &&
                    !string.IsNullOrWhiteSpace(definition.Basic.SilhouetteResourceId))
                {
                    return definition.Basic.SilhouetteResourceId;
                }
            }
            finally
            {
                if (definition)
                {
                    resources.Release<ThrowableWeaponDefinitionSO>(item.ResourceId);
                }
            }
            return item.ResourceId.EndsWith(".data", StringComparison.Ordinal)
                ? item.ResourceId.Substring(0, item.ResourceId.Length - 5) + ".silhouette"
                : item.ResourceId + ".silhouette";
        }

        private void HandlePanelCloseRequested(LoadoutEditorTabletView panel)
        {
            if (_disposed || panel != _panel)
            {
                return;
            }
            if (!_closing)
            {
                RequestClose();
                return;
            }
            _owner.NotifySessionFinished(this);
        }
    }
}


