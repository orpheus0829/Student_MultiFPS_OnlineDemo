using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public sealed class MatchPreparationCtrl : MonoBehaviour
{
    [Header("准备规则")]
    [SerializeField, Min(1f), InspectorName("常规倒计时")]
    private float _waitingCountdown = 15f;
    [SerializeField, Min(1f), InspectorName("过半后倒计时")]
    private float _majorityCountdown = 5f;

    [Header("表现")]
    [SerializeField] private TriggerVeilVisual _veilVisual;
    [SerializeField] private MatchPreparationHud _hudPrefab;
    [SerializeField, InspectorName("场景常驻准备界面")]
    private MatchPreparationHud _sceneHud;

    private readonly Dictionary<RoomPlayerIdentity, HashSet<Collider>> _inside =
        new Dictionary<RoomPlayerIdentity, HashSet<Collider>>();
    private readonly HashSet<string> _confirmedHumans = new HashSet<string>();
    private RoomSessionCtrl _session;
    private MatchConfig _config;
    private MatchPreparationHud _hud;
    private float _remaining;
    private bool _majority;
    private bool _active;
    private bool _ownsRuntimeHud;
    private bool _launchOnComplete = true;
    private string _destination = string.Empty;

    public bool IsPreparing { get { return _active; } }
    public float RemainingSeconds { get { return _remaining; } }
    public int InsideCount { get { return CountValidInside(); } }
    public int RequiredHumanCount { get { return _confirmedHumans.Count; } }
    public bool HasMajority { get { return _majority; } }
    public string DestinationName { get { return _destination; } }

    public bool LaunchOnComplete
    {
        get { return _launchOnComplete; }
        set { _launchOnComplete = value; }
    }

    public event Action Completed;
    public event Action Canceled;
    public event Action<MatchConfig> NetworkLaunchRequested;

    public static bool IsMajorityReached(int inside, int total)
    {
        return total > 0 && inside * 2 >= total;
    }

    private void Awake()
    {
        BoxCollider trigger = GetComponent<BoxCollider>();
        trigger.isTrigger = true;
        SetVeilVisible(false);
        SetHudVisible(false);
    }

    private void Update()
    {
        if (!_active)
        {
            return;
        }
        if (!HasSameHumanRoster())
        {
            CancelPreparation();
            return;
        }

        int inside = CountValidInside();
        int total = _confirmedHumans.Count;
        bool hasMajority = IsMajorityReached(inside, total);
        if (hasMajority && !_majority)
        {
            _remaining = Mathf.Min(_remaining, _majorityCountdown);
        }
        else if (!hasMajority && _majority)
        {
            _remaining = _waitingCountdown;
        }
        _majority = hasMajority;
        _remaining -= Time.unscaledDeltaTime;
        if (_hud)
        {
            _hud.SetOccupancy(inside, total);
            _hud.SetCountdown(_remaining, _majority);
        }
        if (_remaining > 0f)
        {
            return;
        }
        if (_majority)
        {
            CompletePreparation();
        }
        else
        {
            CancelPreparation();
        }
    }

    private void OnDisable()
    {
        if (_active)
        {
            CancelPreparation();
        }
    }

    private void OnDestroy()
    {
        if (_ownsRuntimeHud && _hud)
        {
            Destroy(_hud.gameObject);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!_active)
        {
            return;
        }
        AddInsideCollider(other);
    }

    private void AddInsideCollider(Collider other)
    {
        if (!other)
        {
            return;
        }
        RoomPlayerIdentity identity = other.GetComponentInParent<RoomPlayerIdentity>();
        if (!identity)
        {
            return;
        }
        RoomParticipantState participant = _session
            ? _session.FindParticipant(identity.ParticipantId)
            : null;
        if (participant == null ||
            !_confirmedHumans.Contains(participant.ParticipantId))
        {
            return;
        }
        if (!_inside.TryGetValue(identity, out HashSet<Collider> colliders))
        {
            colliders = new HashSet<Collider>();
            _inside.Add(identity, colliders);
        }
        colliders.Add(other);
    }

    private void OnTriggerExit(Collider other)
    {
        if (!other)
        {
            return;
        }
        RoomPlayerIdentity identity = other.GetComponentInParent<RoomPlayerIdentity>();
        if (!identity || !_inside.TryGetValue(identity, out HashSet<Collider> colliders))
        {
            return;
        }
        colliders.Remove(other);
        if (colliders.Count == 0)
        {
            _inside.Remove(identity);
        }
    }

    public bool Begin(MatchConfig config, RoomSessionCtrl session)
    {
        if (config == null || !config.Mode || !config.Map || !session ||
            session.Participants.Count == 0)
        {
            return false;
        }
        CleanupState();
        _config = config;
        _session = session;
        _destination = config.Map ? config.Map.DisplayName : string.Empty;
        for (int i = 0; i < session.Participants.Count; i++)
        {
            _confirmedHumans.Add(session.Participants[i].ParticipantId);
        }
        _remaining = _waitingCountdown;
        _majority = false;
        _active = true;
        CaptureAlreadyInside();
        SetVeilVisible(true);
        MatchPreparationHud hud = GetHud();
        if (hud)
        {
            SetHudVisible(true);
            hud.SetDestination(config.Map.DisplayName);
            hud.SetOccupancy(CountValidInside(), _confirmedHumans.Count);
            hud.SetCountdown(_remaining, false);
        }
        return true;
    }

    private void CaptureAlreadyInside()
    {
        BoxCollider area = GetComponent<BoxCollider>();
        Physics.SyncTransforms();
        Vector3 scale = transform.lossyScale;
        Vector3 halfSize = Vector3.Scale(area.size * 0.5f,
            new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        Collider[] overlaps = Physics.OverlapBox(
            transform.TransformPoint(area.center), halfSize, transform.rotation,
            ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < overlaps.Length; i++)
        {
            AddInsideCollider(overlaps[i]);
        }
    }

    public void CancelPreparation()
    {
        if (!_active)
        {
            return;
        }
        CleanupState();
        Canceled?.Invoke();
    }

    public void ApplyNetworkVeil(bool visible)
    {
        if (_active)
        {
            return;
        }
        SetVeilVisible(visible);
    }

    private void CompletePreparation()
    {
        MatchConfig config = _config;
        CleanupState();
        Completed?.Invoke();
        if (!_launchOnComplete)
        {
            NetworkLaunchRequested?.Invoke(config);
            return;
        }
        if (!TestMatchLauncher.Launch(config))
        {
            Debug.LogError("准备区倒计时结束，但对局加载失败。", this);
        }
    }

    private void CleanupState()
    {
        _active = false;
        _inside.Clear();
        _confirmedHumans.Clear();
        _config = null;
        _session = null;
        _destination = string.Empty;
        _remaining = 0f;
        _majority = false;
        SetVeilVisible(false);
        SetHudVisible(false);
    }

    private int CountValidInside()
    {
        int count = 0;
        List<RoomPlayerIdentity> stale = null;
        foreach (KeyValuePair<RoomPlayerIdentity, HashSet<Collider>> pair in _inside)
        {
            if (!pair.Key || pair.Value == null || pair.Value.Count == 0)
            {
                stale ??= new List<RoomPlayerIdentity>();
                stale.Add(pair.Key);
                continue;
            }
            count++;
        }
        if (stale != null)
        {
            for (int i = 0; i < stale.Count; i++)
            {
                _inside.Remove(stale[i]);
            }
        }
        return count;
    }

    private bool HasSameHumanRoster()
    {
        if (!_session || _session.Participants.Count != _confirmedHumans.Count)
        {
            return false;
        }
        for (int i = 0; i < _session.Participants.Count; i++)
        {
            if (!_confirmedHumans.Contains(_session.Participants[i].ParticipantId))
            {
                return false;
            }
        }
        return true;
    }

    private void SetVeilVisible(bool visible)
    {
        if (!_veilVisual)
        {
            _veilVisual = GetComponent<TriggerVeilVisual>();
        }
        _veilVisual?.SetVisible(visible);
    }

    private MatchPreparationHud GetHud()
    {
        if (_hud)
        {
            return _hud;
        }
        if (_sceneHud)
        {
            _hud = _sceneHud;
            return _hud;
        }
        if (!_hudPrefab)
        {
            return null;
        }

        _hud = Instantiate(_hudPrefab);
        _hud.name = "MatchPreparationHud_Global";
        _ownsRuntimeHud = true;
        return _hud;
    }

    private void SetHudVisible(bool visible)
    {
        MatchPreparationHud hud = visible ? GetHud() : (_hud ? _hud : _sceneHud);
        if (hud)
        {
            hud.gameObject.SetActive(visible);
        }
    }
}
