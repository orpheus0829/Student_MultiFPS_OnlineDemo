using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DefaultExecutionOrder(200)]
[DisallowMultipleComponent]
public sealed class PlayerInteractionCtrl : MonoBehaviour
{
    private const string KeySquareResourceId = "ui.interaction.key.square";

    [Header("准心检测")]
    [SerializeField, Min(1f), InspectorName("最大检测距离")] private float _maximumDistance = 8f;
    [SerializeField, InspectorName("遮挡层")] private LayerMask _raycastLayers = ~0;

    private readonly RaycastHit[] _hits = new RaycastHit[32];

    private PlayerActionCtrl _actionCtrl;
    private LobbyPlayerInputCtrl _lobbyInput;
    private FirstPersonCameraCtrl _cameraCtrl;
    private ResourceMgr _resources;
    private Camera _camera;
    private WorldInteractable _promptTarget;
    private Canvas _promptCanvas;
    private RectTransform _promptRoot;
    private CanvasGroup _promptGroup;
    private Image _keyImage;
    private TMP_Text _keyText;
    private TMP_Text _actionText;
    private Sprite _keySprite;
    private string _lastBindingText;
    private bool _promptCreated;
    private PlayerControlAuthorityCtrl _controlAuthority;
    private WorldInteractable _commandTarget;
    private CharacterHealth _health;
    private PlayerLifeCtrl _life;

    public bool HasCommandTarget
    {
        get
        {
            return _commandTarget;
        }
    }

    public bool HasInteractable
    {
        get
        {
            return _promptTarget || _commandTarget;
        }
    }

    private void Awake()
    {
        TryGetComponent(out _actionCtrl);
        TryGetComponent(out _lobbyInput);
        _cameraCtrl = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        _camera = _cameraCtrl ? _cameraCtrl.ViewCamera : GetComponentInChildren<Camera>(true);
        _resources = ResourceMgr.instance;
        TryGetComponent(out _controlAuthority);
        TryGetComponent(out _health);
        TryGetComponent(out _life);
        if ((!_actionCtrl && !_lobbyInput) || !_camera)
        {
            enabled = false;
            return;
        }
    }

    private void OnEnable()
    {
        if (_actionCtrl)
        {
            _actionCtrl.CommandReceived += HandleCommand;
        }
        if (_lobbyInput)
        {
            _lobbyInput.CommandIssued += HandleLobbyCommand;
        }
    }

    private void LateUpdate()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(LateUpdate)))
        {
            return;
        }
        if ((_controlAuthority && !_controlAuthority.IsLocallyControlled) ||
            IsPlayerDead() || !_camera || !_camera.gameObject.activeInHierarchy)
        {
            SetPromptVisible(false);
            _promptTarget = null;
            _commandTarget = null;
            return;
        }

        EnsurePromptCreated();
        RefreshTarget();
        RefreshPrompt();
    }

    private void OnDisable()
    {
        if (_actionCtrl)
        {
            _actionCtrl.CommandReceived -= HandleCommand;
        }
        if (_lobbyInput)
        {
            _lobbyInput.CommandIssued -= HandleLobbyCommand;
        }

        SetPromptVisible(false);
        _commandTarget = null;
    }

    private void OnDestroy()
    {
        if (_keySprite && _resources)
        {
            _resources.Release<Sprite>(KeySquareResourceId);
        }
    }

    private void HandleCommand(PlayerInputCommand command)
    {
        if (command.Phase != PlayerInputPhase.Started || IsPlayerDead())
        {
            return;
        }
        if (_controlAuthority && !_controlAuthority.IsLocallyControlled &&
            !GameplaySimulation.IsReplay(this) && !_commandTarget)
        {
            return;
        }

        WorldInteractable target = _commandTarget;
        if (!target && !GameplaySimulation.IsReplay(this) && _camera && _camera.gameObject.activeInHierarchy)
        {
            target = FindPromptTarget();
        }

        if (!target || command.Action != target.InputAction)
        {
            return;
        }

        if (!IsStillValid(target))
        {
            return;
        }

        target.Execute(gameObject);
    }

    private void HandleLobbyCommand(PlayerInputCommand command)
    {
        HandleCommand(command);
    }

    public void SetCommandTarget(WorldInteractable target)
    {
        _commandTarget = target;
    }

    public WorldInteractable ResolveOperationTarget(GJInputAction action)
    {
        WorldInteractable target = _commandTarget;
        if (!target && _camera && _camera.gameObject.activeInHierarchy)
        {
            target = FindPromptTarget();
        }
        return target && target.InputAction == action && IsStillValid(target) ? target : null;
    }

    public void ClearCommandTarget(WorldInteractable target = null)
    {
        if (!target || _commandTarget == target)
        {
            _commandTarget = null;
        }
    }

    private void RefreshTarget()
    {
        _promptTarget = FindPromptTarget();
    }

    private WorldInteractable FindPromptTarget()
    {
        IReadOnlyList<WorldInteractable> items = WorldInteractable.Items;
        WorldInteractable closestToCrosshair = null;
        float closestScreenDistance = float.PositiveInfinity;
        float closestWorldDistance = float.PositiveInfinity;
        for (int i = 0; i < items.Count; i++)
        {
            WorldInteractable item = items[i];
            if (!IsPromptCandidate(item))
            {
                continue;
            }

            Vector3 promptPosition = item.GetPromptPosition(_camera.transform.position);
            Vector3 viewport = _camera.WorldToViewportPoint(promptPosition);
            if (viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f ||
                viewport.y < 0f || viewport.y > 1f)
            {
                continue;
            }

            float screenDistance = (viewport.x - 0.5f) * (viewport.x - 0.5f) +
                (viewport.y - 0.5f) * (viewport.y - 0.5f);
            float worldDistance = item.GetDistance(transform.position);
            if (screenDistance > closestScreenDistance + 0.0001f ||
                Mathf.Abs(screenDistance - closestScreenDistance) <= 0.0001f &&
                worldDistance >= closestWorldDistance)
            {
                continue;
            }

            closestToCrosshair = item;
            closestScreenDistance = screenDistance;
            closestWorldDistance = worldDistance;
        }

        return closestToCrosshair;
    }

    private bool IsPromptCandidate(WorldInteractable interactable)
    {
        if (!interactable || !interactable.isActiveAndEnabled ||
            interactable.GetDistance(transform.position) >
                Mathf.Min(interactable.InteractionRadius, _maximumDistance))
        {
            return false;
        }
        if (interactable.TryGetInteraction(out BombDefuseInteraction defuse) &&
            !defuse.CanInteract(gameObject))
        {
            return false;
        }

        return !_camera || HasLineOfSight(interactable);
    }

    private bool IsStillValid(WorldInteractable interactable)
    {
        return IsPromptCandidate(interactable) && interactable.CanInteract(gameObject);
    }

    private bool HasLineOfSight(WorldInteractable interactable)
    {
        Vector3 targetPosition = interactable.GetPromptPosition(_camera.transform.position);
        Vector3 offset = targetPosition - _camera.transform.position;
        float distance = offset.magnitude;
        if (distance <= 0.001f)
        {
            return true;
        }

        int hitCount = GameplaySimulationPhysics.RaycastNonAlloc(this,
            _camera.transform.position,
            offset / distance,
            _hits,
            distance + 0.05f,
            _raycastLayers,
            QueryTriggerInteraction.Collide);
        if (hitCount <= 0)
        {
            return true;
        }

        SortHits(hitCount);
        for (int i = 0; i < hitCount; i++)
        {
            Collider collider = _hits[i].collider;
            if (!collider || collider.transform.IsChildOf(transform))
            {
                continue;
            }
            if (collider.isTrigger && !interactable.OwnsCollider(collider))
            {
                continue;
            }
            if (interactable.OwnsCollider(collider))
            {
                return true;
            }
            if (_hits[i].distance >= distance - 0.001f)
            {
                continue;
            }
            return false;
        }

        return true;
    }

    private void SortHits(int hitCount)
    {
        for (int i = 1; i < hitCount; i++)
        {
            RaycastHit value = _hits[i];
            int index = i - 1;
            while (index >= 0 && _hits[index].distance > value.distance)
            {
                _hits[index + 1] = _hits[index];
                index--;
            }
            _hits[index + 1] = value;
        }
    }

    private void RefreshPrompt()
    {
        if (!_promptTarget)
        {
            SetPromptVisible(false);
            return;
        }

        SetPromptVisible(true);
        _promptGroup.alpha = _promptTarget.CanInteract(gameObject) ? 1f : 0.42f;
        Vector3 worldPosition = _promptTarget.GetPromptPosition(_camera.transform.position);
        Vector3 viewportPosition = _camera.WorldToViewportPoint(worldPosition);
        RectTransform canvasRect = (RectTransform)_promptCanvas.transform;
        _promptRoot.anchoredPosition = new Vector2(
            (viewportPosition.x - 0.5f) * canvasRect.rect.width,
            (viewportPosition.y - 0.5f) * canvasRect.rect.height);
        _actionText.text = "[" + _promptTarget.InteractionName + "]";
        bool touchUi = MobileControlSystem.UsesTouchUi;
        if (_keyImage && _keyImage.gameObject.activeSelf == touchUi)
        {
            _keyImage.gameObject.SetActive(!touchUi);
            RectTransform actionRect = (RectTransform)_actionText.transform;
            actionRect.anchoredPosition = touchUi ? Vector2.zero : new Vector2(88f, 0f);
            actionRect.sizeDelta = new Vector2(touchUi ? 360f : 270f, 78f);
        }

        string bindingText = GetBindingText(_promptTarget.InputAction);
        if (_lastBindingText != bindingText)
        {
            _lastBindingText = bindingText;
            _keyText.text = bindingText;
        }
    }

    private string GetBindingText(GJInputAction actionId)
    {
        InputAction action = InputMgr.instance.GetAction(actionId);
        if (action == null)
        {
            return actionId.ToString();
        }

        for (int i = 0; i < action.bindings.Count; i++)
        {
            if (action.bindings[i].isComposite || action.bindings[i].isPartOfComposite)
            {
                continue;
            }

            string display = action.GetBindingDisplayString(i);
            if (!string.IsNullOrWhiteSpace(display))
            {
                return display.ToUpperInvariant();
            }
        }

        return actionId.ToString();
    }

    private void CreatePrompt()
    {
        GameObject canvasObject = new GameObject("Interaction Prompt", typeof(RectTransform));
        canvasObject.transform.SetParent(transform, false);
        _promptCanvas = canvasObject.AddComponent<Canvas>();
        _promptCanvas.renderMode = RenderMode.ScreenSpaceCamera;
        _promptCanvas.worldCamera = _camera;
        _promptCanvas.planeDistance = Mathf.Max(_camera.nearClipPlane + 0.05f, 0.1f);
        _promptCanvas.overrideSorting = true;
        _promptCanvas.sortingOrder = -100;
        _promptGroup = canvasObject.AddComponent<CanvasGroup>();
        RectTransform canvasRect = (RectTransform)canvasObject.transform;
        canvasRect.anchorMin = Vector2.zero;
        canvasRect.anchorMax = Vector2.one;
        canvasRect.offsetMin = Vector2.zero;
        canvasRect.offsetMax = Vector2.zero;

        GameObject promptObject = new GameObject("Prompt Content", typeof(RectTransform));
        promptObject.transform.SetParent(canvasObject.transform, false);
        _promptRoot = (RectTransform)promptObject.transform;
        _promptRoot.anchorMin = new Vector2(0.5f, 0.5f);
        _promptRoot.anchorMax = new Vector2(0.5f, 0.5f);
        _promptRoot.pivot = new Vector2(0.5f, 0.5f);
        _promptRoot.sizeDelta = new Vector2(360f, 88f);

        GameObject keyObject = new GameObject("Key", typeof(RectTransform));
        keyObject.transform.SetParent(_promptRoot, false);
        _keyImage = keyObject.AddComponent<Image>();
        _keyImage.color = new Color(0.92f, 0.94f, 0.98f, 0.96f);
        RectTransform keyRect = (RectTransform)keyObject.transform;
        keyRect.anchorMin = new Vector2(0f, 0.5f);
        keyRect.anchorMax = new Vector2(0f, 0.5f);
        keyRect.pivot = new Vector2(0f, 0.5f);
        keyRect.anchoredPosition = Vector2.zero;
        keyRect.sizeDelta = new Vector2(76f, 76f);

        _keyText = CreateText(keyObject.transform, "Key Label", 30f, TextAlignmentOptions.Center);
        RectTransform keyTextRect = (RectTransform)_keyText.transform;
        keyTextRect.anchorMin = Vector2.zero;
        keyTextRect.anchorMax = Vector2.one;
        keyTextRect.offsetMin = Vector2.zero;
        keyTextRect.offsetMax = Vector2.zero;
        _keyText.color = new Color(0.05f, 0.06f, 0.08f, 1f);
        _keyText.fontStyle = FontStyles.Bold;

        _actionText = CreateText(_promptRoot, "Action", 32f, TextAlignmentOptions.Left);
        RectTransform actionRect = (RectTransform)_actionText.transform;
        actionRect.anchorMin = new Vector2(0f, 0.5f);
        actionRect.anchorMax = new Vector2(0f, 0.5f);
        actionRect.pivot = new Vector2(0f, 0.5f);
        actionRect.anchoredPosition = new Vector2(88f, 0f);
        actionRect.sizeDelta = new Vector2(270f, 78f);
        _actionText.color = Color.white;
        _actionText.fontStyle = FontStyles.Bold;
        _actionText.outlineColor = new Color32(0, 0, 0, 220);
        _actionText.outlineWidth = 0.18f;

        SetPromptVisible(false);
        _promptCreated = true;
        _ = LoadKeySpriteAsync();
    }

    private void EnsurePromptCreated()
    {
        if (_promptCreated)
        {
            return;
        }

        CreatePrompt();
    }

    private static TMP_Text CreateText(
        Transform parent,
        string objectName,
        float fontSize,
        TextAlignmentOptions alignment)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform));
        textObject.transform.SetParent(parent, false);
        TextMeshProUGUI text = textObject.AddComponent<TextMeshProUGUI>();
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.raycastTarget = false;
        return text;
    }

    private async Task LoadKeySpriteAsync()
    {
        try
        {
            Sprite sprite = await _resources.LoadAsync<Sprite>(KeySquareResourceId);
            if (!this || !sprite)
            {
                if (sprite)
                {
                    _resources.Release<Sprite>(KeySquareResourceId);
                }
                return;
            }

            _keySprite = sprite;
            _keyImage.sprite = sprite;
            _keyImage.preserveAspect = true;
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning("读取交互按键图失败：" + exception.Message, this);
        }
    }

    private void SetPromptVisible(bool visible)
    {
        if (!_promptGroup)
        {
            return;
        }

        _promptGroup.alpha = visible ? 1f : 0f;
        _promptGroup.interactable = false;
        _promptGroup.blocksRaycasts = false;
    }

    private bool IsPlayerDead()
    {
        return (_health && _health.IsDead) || (_life && _life.IsDead);
    }
}
