using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

[DisallowMultipleComponent]
public sealed class MatchSetupInteraction : MonoBehaviour, IWorldInteraction
{
    [Header("房间")]
    [SerializeField] private RoomSessionCtrl _roomSession;

    [Header("模式与地图数据")]
    [SerializeField] private MapCatalogSO _mapCatalog;
    [SerializeField] private List<ModeDefinitionSO> _modes = new List<ModeDefinitionSO>();

    [Header("界面与准备区")]
    [SerializeField] private MatchSetupTabletView _panelPrefab;
    [SerializeField] private MatchPreparationCtrl _preparationZone;

    private readonly Dictionary<GameObject, Session> _sessions =
        new Dictionary<GameObject, Session>();
    private readonly List<GameObject> _sessionKeys = new List<GameObject>();

    public string LocalParticipantId
    {
        get { return _roomSession ? _roomSession.LocalParticipantId : string.Empty; }
    }

    public bool CanInteract(GameObject interactor)
    {
        return interactor && !_sessions.ContainsKey(interactor) && _roomSession &&
            _mapCatalog && _panelPrefab && _preparationZone && !_preparationZone.IsPreparing;
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor))
        {
            return;
        }
        _roomSession.RefreshOfflineRoster();
        if (!_roomSession.IsLocalHost)
        {
            WordNote.Show("只有房主可选择模式", 2.2f);
            return;
        }

        EnsureEventSystem();
        MatchSetupTabletView panel = Instantiate(_panelPrefab);
#if UNITY_EDITOR
        panel.gameObject.hideFlags = HideFlags.DontSaveInEditor;
#endif
        Session session = new Session(this, interactor, panel,
            new MatchSetupService(_roomSession));
        _sessions.Add(interactor, session);
        session.Open(_mapCatalog, _modes);
    }

    private void OnDisable()
    {
        CloseAll();
    }

    public bool TryResolveMode(string modeId, out ModeDefinitionSO mode)
    {
        mode = null;
        if (string.IsNullOrWhiteSpace(modeId))
        {
            return false;
        }
        for (int i = 0; i < _modes.Count; i++)
        {
            if (_modes[i] && string.Equals(_modes[i].ModeId, modeId, StringComparison.Ordinal))
            {
                mode = _modes[i];
                return true;
            }
        }
        return false;
    }

    public bool TryResolveMap(string mapId, out MapDefinitionSO map)
    {
        map = null;
        if (!_mapCatalog || string.IsNullOrWhiteSpace(mapId))
        {
            return false;
        }
        IReadOnlyList<MapDefinitionSO> maps = _mapCatalog.Maps;
        for (int i = 0; i < maps.Count; i++)
        {
            if (maps[i] && string.Equals(maps[i].MapId, mapId, StringComparison.Ordinal))
            {
                map = maps[i];
                return true;
            }
        }
        return false;
    }

    public bool BeginPreparation(MatchConfig config)
    {
        return _preparationZone && _roomSession &&
            _preparationZone.Begin(config, _roomSession);
    }

    public void NotifyPanelClosed(MatchSetupTabletView panel)
    {
        Session session = FindSession(panel);
        if (session != null) FinishSession(session, true);
    }

    private Session FindSession(MatchSetupTabletView panel)
    {
        if (!panel) return null;
        foreach (KeyValuePair<GameObject, Session> entry in _sessions)
            if (entry.Value.Panel == panel) return entry.Value;
        return null;
    }

    private void FinishSession(Session session, bool destroyPanel)
    {
        if (session == null) return;
        if (session.Interactor) _sessions.Remove(session.Interactor);
        session.Dispose(destroyPanel);
    }

    private void CloseAll()
    {
        _sessionKeys.Clear();
        foreach (KeyValuePair<GameObject, Session> entry in _sessions)
            _sessionKeys.Add(entry.Key);
        for (int i = 0; i < _sessionKeys.Count; i++)
            if (_sessions.TryGetValue(_sessionKeys[i], out Session session))
                FinishSession(session, true);
        _sessions.Clear();
    }

    private static bool IsLocallyControlled(GameObject interactor)
    {
        if (!interactor) return false;
        PlayerControlAuthorityCtrl authority =
            interactor.GetComponent<PlayerControlAuthorityCtrl>();
        return !authority || authority.IsLocallyControlled;
    }

    private static void EnsureEventSystem()
    {
        GameplayEventSystemUtility.Ensure();
    }

    private sealed class Session
    {
        private readonly MatchSetupInteraction _owner;
        private readonly MatchSetupService _service;
        private readonly GameplayModalSession _modal;
        private bool _disposed;

        public GameObject Interactor { get; }
        public MatchSetupTabletView Panel { get; private set; }

        public Session(MatchSetupInteraction owner, GameObject interactor,
            MatchSetupTabletView panel, MatchSetupService service)
        {
            _owner = owner;
            _service = service;
            Interactor = interactor;
            Panel = panel;
            _modal = new GameplayModalSession(this, interactor);
        }

        public void Open(MapCatalogSO mapCatalog, IEnumerable<ModeDefinitionSO> modes)
        {
            Panel.Configure(_owner, _service, mapCatalog, modes,
                IsLocallyControlled(Interactor));
            _modal.Acquire();
            Panel.Open();
        }

        public void Dispose(bool destroyPanel)
        {
            if (_disposed) return;
            _disposed = true;
            _modal.Release();
            _service?.Dispose();
            MatchSetupTabletView panel = Panel;
            Panel = null;
            if (destroyPanel && panel) UnityEngine.Object.Destroy(panel.gameObject);
        }
    }
}
