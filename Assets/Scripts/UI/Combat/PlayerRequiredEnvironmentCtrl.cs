using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerRequiredEnvironmentCtrl : MonoBehaviour
{
    private const float BindRetryInterval = 0.25f;

    [Header("玩家界面")]
    [SerializeField, InspectorName("战斗状态 HUD")] private PlayerCombatHudUI _combatHud;
    [SerializeField, InspectorName("伤害反馈控制器")] private CombatFeedbackCtrl _combatFeedback;

    [SerializeField, InspectorName("玩家准心")] private PlayerCrosshairUI _crosshair;

    private GameObject _boundPlayer;
    private GameObject _homePlayer;
    private GameObject _presentationOverride;
    private float _nextBindTime;

    private void Awake()
    {
        if (!_combatHud)
        {
            _combatHud = GetComponentInChildren<PlayerCombatHudUI>(true);
        }

        if (!_combatFeedback)
        {
            _combatFeedback = GetComponentInChildren<CombatFeedbackCtrl>(true);
        }

        if (!_crosshair)
        {
            _crosshair = GetComponentInChildren<PlayerCrosshairUI>(true);
        }
    }

    private void Start()
    {
        TryBindLocalPlayer();
    }

    private void Update()
    {
        if (_homePlayer && _homePlayer.activeInHierarchy)
        {
            return;
        }

        if (Time.unscaledTime < _nextBindTime)
        {
            return;
        }

        _nextBindTime = Time.unscaledTime + BindRetryInterval;
        TryBindLocalPlayer();
    }

    private void TryBindLocalPlayer()
    {
        GameObject player = GetMatchLocalPlayer();
        if (!player && !LocalPlayerLocator.TryGet(out player))
        {
            return;
        }
        if (!player ||
            !player.TryGetComponent(out PlayerInfo playerInfo))
        {
            return;
        }

        _homePlayer = player;
        ApplyBinding(_presentationOverride ? _presentationOverride : _homePlayer);
    }

    private static GameObject GetMatchLocalPlayer()
    {
        MatchManager match = MatchManager.Current;
        MatchParticipant participant = match && match.State != MatchState.Idle
            ? match.LocalParticipant
            : null;
        return participant != null && participant.Info
            ? participant.Info.gameObject
            : null;
    }

    public void SetPresentationOverride(GameObject player)
    {
        _presentationOverride = player;
        ApplyBinding(_presentationOverride ? _presentationOverride : _homePlayer);
    }

    public void ClearPresentationOverride()
    {
        _presentationOverride = null;
        ApplyBinding(_homePlayer);
    }

    private void ApplyBinding(GameObject player)
    {
        if (!player || !player.TryGetComponent(out PlayerInfo playerInfo))
        {
            return;
        }

        _boundPlayer = player;
        if (!player.TryGetComponent(out PlayerInteractionCtrl _))
        {
            player.AddComponent<PlayerInteractionCtrl>();
        }

        if (_combatHud)
        {
            _combatHud.Bind(player);
        }

        if (_combatFeedback)
        {
            _combatFeedback.SetLocalPlayer(playerInfo);
        }

        MatchFeedbackBinding feedbackBinding = GetComponentInChildren<MatchFeedbackBinding>(true);
        if (feedbackBinding)
        {
            feedbackBinding.SetFeedbackPlayer(playerInfo);
        }

        if (_crosshair)
        {
            _crosshair.Bind(player.GetComponent<PlayerAimCtrl>());
        }
    }
}
