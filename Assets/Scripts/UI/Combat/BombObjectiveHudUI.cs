using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class BombObjectiveHudUI : MonoBehaviour
{
    [Header("落地炸弹提示")]
    [SerializeField] private RectTransform _droppedMarker;
    [SerializeField, Min(0f)] private float _markerHeight = 1.3f;
    [SerializeField, Min(0.1f)] private float _referenceDistance = 12f;
    [SerializeField, Min(0.01f)] private float _minimumScale = 0.45f;
    [SerializeField, Min(0.01f)] private float _maximumScale = 1.35f;

    [Header("安放与拆除进度")]
    [SerializeField] private RectTransform _progressRoot;
    [SerializeField] private Slider _progressSlider;
    [SerializeField] private TMP_Text _progressLabel;

    private RectTransform _canvasRect;
    private Canvas _canvas;
    private MatchManager _match;
    private BombInteractCtrl _localInteraction;
    private PlayerInfo _localActor;

    private void Awake()
    {
        _canvas = GetComponentInParent<Canvas>();
        _canvasRect = _canvas ? _canvas.GetComponent<RectTransform>() : null;
        SetMarkerVisible(false);
        SetProgressVisible(false);
    }

    private void Update()
    {
        MatchManager match = MatchManager.Current;
        if (_match != match)
        {
            _match = match;
            _localActor = null;
            _localInteraction = null;
        }

        if (_match && _match.IsNetworkMirror)
        {
            RefreshNetworkMarker();
        }
        else
        {
            RefreshMarker();
        }
        RefreshProgress();
    }

    private void OnDisable()
    {
        SetMarkerVisible(false);
        SetProgressVisible(false);
    }

    private void RefreshMarker()
    {
        BombRules rules = _match ? _match.BombRuntime : null;
        BombEntity bomb = rules ? rules.Bomb : null;
        Camera camera = PlayerViewEndpoint.ActiveViewCamera;
        if (!rules || !rules.IsRoundActive || !bomb ||
            bomb.State != BombEntityState.OnGround ||
            _match.LocalParticipant == null ||
            _match.LocalParticipant.Team != rules.AttackerTeam ||
            !camera || !_canvasRect || !_droppedMarker)
        {
            SetMarkerVisible(false);
            return;
        }

        ShowMarker(bomb.transform.position + Vector3.up * _markerHeight, camera);
    }

    private void RefreshNetworkMarker()
    {
        NetBombStateMessage view = NetworkBombView.Current;
        Camera camera = PlayerViewEndpoint.ActiveViewCamera;
        if (view == null || view.State != (byte)BombEntityState.OnGround ||
            _match == null || _match.LocalParticipant == null ||
            _match.LocalParticipant.Team != view.AttackerTeam ||
            !camera || !_canvasRect || !_droppedMarker)
        {
            SetMarkerVisible(false);
            return;
        }
        ShowMarker(view.Position + Vector3.up * _markerHeight, camera);
    }

    private void ShowMarker(Vector3 target, Camera camera)
    {
        if (!camera || !_canvasRect || !_droppedMarker)
        {
            SetMarkerVisible(false);
            return;
        }
        Vector3 screen = camera.WorldToScreenPoint(target);
        if (screen.z <= 0f)
        {
            SetMarkerVisible(false);
            return;
        }

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
            _canvasRect, screen, _canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null : camera, out Vector2 localPoint))
        {
            SetMarkerVisible(false);
            return;
        }

        _droppedMarker.anchoredPosition = localPoint;
        float distance = Vector3.Distance(camera.transform.position, target);
        float scale = Mathf.Clamp(
            _referenceDistance / Mathf.Max(0.1f, distance),
            _minimumScale,
            _maximumScale);
        _droppedMarker.localScale = Vector3.one * scale;
        SetMarkerVisible(true);
    }

    private void RefreshNetworkProgress()
    {
        NetBombStateMessage view = NetworkBombView.Current;
        MatchParticipant local = _match ? _match.LocallyControlledParticipant : null;
        if (view == null || view.Interaction == 0 || local == null ||
            view.InteractionSlot != local.Slot ||
            !_progressRoot || !_progressSlider || !_progressLabel)
        {
            SetProgressVisible(false);
            return;
        }
        _progressLabel.text = view.Interaction == (byte)BombInteractionType.Plant
            ? "安装炸弹中" : "拆除炸弹中";
        _progressSlider.SetValueWithoutNotify(view.InteractionProgress);
        SetProgressVisible(true);
    }

    private void RefreshProgress()
    {
        if (_match && _match.IsNetworkMirror)
        {
            RefreshNetworkProgress();
            return;
        }
        MatchParticipant participant = _match ? _match.LocallyControlledParticipant : null;
        PlayerInfo actor = participant != null ? participant.Info : null;
        if (_localActor != actor)
        {
            _localActor = actor;
            _localInteraction = actor ? actor.GetComponent<BombInteractCtrl>() : null;
        }
        else if (actor && !_localInteraction)
        {
            _localInteraction = actor.GetComponent<BombInteractCtrl>();
        }

        if (!_localInteraction || !_localInteraction.IsInteracting ||
            !_progressRoot || !_progressSlider || !_progressLabel)
        {
            SetProgressVisible(false);
            return;
        }

        _progressLabel.text = _localInteraction.Interaction == BombInteractionType.Plant
            ? "安装炸弹中"
            : "拆除炸弹中";
        _progressSlider.SetValueWithoutNotify(_localInteraction.Progress);
        SetProgressVisible(true);
    }

    private void SetMarkerVisible(bool visible)
    {
        if (_droppedMarker && _droppedMarker.gameObject.activeSelf != visible)
        {
            _droppedMarker.gameObject.SetActive(visible);
        }
    }

    private void SetProgressVisible(bool visible)
    {
        if (_progressRoot && _progressRoot.gameObject.activeSelf != visible)
        {
            _progressRoot.gameObject.SetActive(visible);
        }
    }
}
