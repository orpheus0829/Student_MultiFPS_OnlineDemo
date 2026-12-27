using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

public sealed class RangeTargetManagerPanel : MonoBehaviour, IPointerClickHandler
{
    private const float OpenDuration = 0.42f;
    private const float LoadingDuration = 0.475f;
    private const float LoadingLoops = 1.2f;

    [Header("平板动画")]
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private RectTransform _motionRoot;
    [SerializeField] private Vector2 _hiddenOffset = new Vector2(0f, -1180f);
    [Header("页面")]
    [SerializeField] private GameObject _loadingPage;
    [SerializeField] private Image _loadingImage;
    [SerializeField] private Sprite[] _loadingFrames;
    [SerializeField] private GameObject _listPage;
    [SerializeField] private GameObject _editPage;
    [Header("列表")]
    [SerializeField] private RectTransform _gridRoot;
    [SerializeField] private RangeTargetManagerItem _itemPrefab;
    [SerializeField] private Sprite _targetSilhouette;
    [SerializeField] private Button _addButton;
    [SerializeField] private Button _closeButton;
    [Header("右键菜单")]
    [SerializeField] private RectTransform _contextMenu;
    [SerializeField] private Button _contextEditButton;
    [SerializeField] private Button _contextDeleteButton;
    [Header("编辑：基础")]
    [SerializeField] private TMP_InputField _nameInput;
    [SerializeField] private TMP_InputField _healthInput;
    [SerializeField] private Slider _placementSlider;
    [SerializeField] private TMP_Text _placementValueText;
    [Header("编辑：移动")]
    [SerializeField] private TMP_Dropdown _moveModeDropdown;
    [SerializeField] private GameObject _movementFields;
    [SerializeField] private Toggle _autoWanderToggle;
    [SerializeField] private Toggle _reverseOnObstacleToggle;
    [SerializeField] private Slider _moveDistanceSlider;
    [SerializeField] private TMP_Text _moveDistanceValueText;
    [SerializeField] private TMP_InputField _moveSpeedInput;
    [Header("编辑：倒下与复位")]
    [SerializeField] private TMP_InputField _fallAngleInput;
    [SerializeField] private TMP_InputField _fallDurationInput;
    [SerializeField] private TMP_InputField _deathDurationInput;
    [SerializeField] private TMP_InputField _standUpDurationInput;
    [SerializeField] private Button _saveButton;
    [SerializeField] private Button _cancelButton;

    private readonly List<RangeTargetManagerItem> _items = new List<RangeTargetManagerItem>();
    private RangeTargetManagerInteraction _manager;
    private RangeTargetCtrl _editingTarget;
    private RangeTargetCtrl _contextTarget;
    private Vector2 _shownPosition;
    private Coroutine _motionRoutine;
    private Canvas _contextCanvas;
    private int _contextMenuShownFrame = -1;

    private void Awake()
    {
        EnsureEventSystem();
        if (_contextMenu)
        {
            _contextCanvas = _contextMenu.GetComponentInParent<Canvas>();
        }
        if (_motionRoot) _shownPosition = _motionRoot.anchoredPosition;
        _addButton?.onClick.AddListener(BeginCreate);
        _closeButton?.onClick.AddListener(Close);
        _contextEditButton?.onClick.AddListener(EditContextTarget);
        _contextDeleteButton?.onClick.AddListener(DeleteContextTarget);
        _saveButton?.onClick.AddListener(SaveEdit);
        _cancelButton?.onClick.AddListener(ShowList);
        _moveModeDropdown?.onValueChanged.AddListener(RefreshMovementVisibility);
        _placementSlider?.onValueChanged.AddListener(RefreshPlacementPercentage);
        _moveDistanceSlider?.onValueChanged.AddListener(RefreshMoveDistancePercentage);
        if (_contextMenu) _contextMenu.gameObject.SetActive(false);
        SetVisibleState(false);
    }

    private void Update()
    {
        if (!_contextMenu || !_contextMenu.gameObject.activeSelf || Mouse.current == null ||
            Time.frameCount <= _contextMenuShownFrame) return;
        if (!Mouse.current.leftButton.wasPressedThisFrame &&
            !Mouse.current.rightButton.wasPressedThisFrame) return;

        Canvas canvas = _contextCanvas;
        Camera eventCamera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera : null;
        Vector2 pointerPosition = Mouse.current.position.ReadValue();
        if (!IsPointerInsideContextMenu(pointerPosition, eventCamera))
            HideContextMenu();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!_contextMenu || !_contextMenu.gameObject.activeSelf ||
            Time.frameCount <= _contextMenuShownFrame) return;
        Canvas canvas = _contextCanvas;
        Camera eventCamera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera : null;
        if (!IsPointerInsideContextMenu(eventData.position, eventCamera))
            HideContextMenu();
    }

    private bool IsPointerInsideContextMenu(Vector2 position, Camera eventCamera)
    {
        if (!_contextMenu) return false;
        if (RectTransformUtility.RectangleContainsScreenPoint(
            _contextMenu, position, eventCamera)) return true;
        if (_contextEditButton && _contextEditButton.gameObject.activeInHierarchy &&
            _contextEditButton.transform is RectTransform editRect &&
            RectTransformUtility.RectangleContainsScreenPoint(editRect, position, eventCamera))
            return true;
        if (_contextDeleteButton && _contextDeleteButton.gameObject.activeInHierarchy &&
            _contextDeleteButton.transform is RectTransform deleteRect &&
            RectTransformUtility.RectangleContainsScreenPoint(deleteRect, position, eventCamera))
            return true;
        return false;
    }

    public void DismissContextMenu()
    {
        HideContextMenu();
    }

    private void OnDestroy()
    {
        _manager?.NotifyPanelDestroyed(this);
    }

    private static void EnsureEventSystem()
    {
        GameplayEventSystemUtility.Ensure();
    }

    public void Open(RangeTargetManagerInteraction manager)
    {
        _manager = manager;
        gameObject.SetActive(true);
        if (_motionRoutine != null) StopCoroutine(_motionRoutine);
        _motionRoutine = StartCoroutine(AnimateVisibility());
        StartCoroutine(OpenRoutine());
    }

    private IEnumerator OpenRoutine()
    {
        if (_listPage) _listPage.SetActive(false);
        if (_editPage) _editPage.SetActive(false);
        if (_loadingPage) _loadingPage.SetActive(true);
        float elapsed = 0f;
        while (elapsed < LoadingDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            if (_loadingImage && _loadingFrames != null && _loadingFrames.Length > 0)
            {
                float normalized = elapsed / LoadingDuration;
                int index = Mathf.FloorToInt(
                    normalized * _loadingFrames.Length * LoadingLoops) %
                    _loadingFrames.Length;
                _loadingImage.sprite = _loadingFrames[index];
            }
            yield return null;
        }
        if (_loadingPage) _loadingPage.SetActive(false);
        ShowList();
    }

    private IEnumerator AnimateVisibility()
    {
        if (_canvasGroup)
        {
            _canvasGroup.blocksRaycasts = true;
            _canvasGroup.interactable = true;
        }
        Vector2 startPosition = _motionRoot
            ? _motionRoot.anchoredPosition
            : Vector2.zero;
        float startAlpha = _canvasGroup ? _canvasGroup.alpha : 1f;
        float elapsed = 0f;
        while (elapsed < OpenDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / OpenDuration);
            t = 1f - Mathf.Pow(1f - t, 3f);
            if (_motionRoot)
                _motionRoot.anchoredPosition = Vector2.LerpUnclamped(
                    startPosition, _shownPosition, t);
            if (_canvasGroup) _canvasGroup.alpha = Mathf.Lerp(startAlpha, 1f, t);
            yield return null;
        }
        if (_motionRoot) _motionRoot.anchoredPosition = _shownPosition;
        if (_canvasGroup) _canvasGroup.alpha = 1f;
        _motionRoutine = null;
    }

    private void SetVisibleState(bool visible)
    {
        if (_motionRoot)
            _motionRoot.anchoredPosition = visible
                ? _shownPosition
                : _shownPosition + _hiddenOffset;
        if (_canvasGroup)
        {
            _canvasGroup.alpha = visible ? 1f : 0f;
            _canvasGroup.blocksRaycasts = visible;
            _canvasGroup.interactable = visible;
        }
    }

    private void ShowList()
    {
        if (_editPage) _editPage.SetActive(false);
        if (_listPage) _listPage.SetActive(true);
        HideContextMenu();
        RefreshItems();
    }

    private void RefreshItems()
    {
        for (int i = 0; i < _items.Count; i++)
            if (_items[i]) Destroy(_items[i].gameObject);
        _items.Clear();
        if (!_manager || !_gridRoot || !_itemPrefab) return;
        IReadOnlyList<RangeTargetCtrl> targets = _manager.GetTargets();
        for (int i = 0; i < targets.Count; i++)
        {
            RangeTargetManagerItem item = Instantiate(_itemPrefab, _gridRoot);
            item.gameObject.SetActive(true);
            item.Bind(targets[i], _targetSilhouette);
            item.ContextRequested += ShowContextMenu;
            _items.Add(item);
        }
    }

    private void ShowContextMenu(RangeTargetManagerItem item, Vector2 screenPosition)
    {
        _contextTarget = item.Target;
        if (!_contextMenu) return;
        _contextMenu.gameObject.SetActive(true);
        _contextMenuShownFrame = Time.frameCount;
        RectTransform parentRect = _contextMenu.parent as RectTransform;
        Camera eventCamera = null;
        Canvas canvas = _contextMenu.GetComponentInParent<Canvas>();
        if (canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay) eventCamera = canvas.worldCamera;
        if (parentRect && RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentRect, screenPosition, eventCamera, out Vector2 local))
        {
            Rect bounds = parentRect.rect;
            Vector2 size = _contextMenu.rect.size;
            local.x = Mathf.Clamp(local.x,
                bounds.xMin + size.x * _contextMenu.pivot.x,
                bounds.xMax - size.x * (1f - _contextMenu.pivot.x));
            local.y = Mathf.Clamp(local.y,
                bounds.yMin + size.y * _contextMenu.pivot.y,
                bounds.yMax - size.y * (1f - _contextMenu.pivot.y));
            _contextMenu.anchoredPosition = local;
        }
    }

    private void HideContextMenu()
    {
        _contextTarget = null;
        if (_contextMenu) _contextMenu.gameObject.SetActive(false);
    }

    private void EditContextTarget()
    {
        RangeTargetCtrl target = _contextTarget;
        HideContextMenu();
        if (target) BeginEdit(target);
    }

    private void DeleteContextTarget()
    {
        RangeTargetCtrl target = _contextTarget;
        HideContextMenu();
        if (_manager && target) _manager.DeleteTarget(target);
        StartCoroutine(RefreshItemsAfterDestroy());
    }

    private IEnumerator RefreshItemsAfterDestroy()
    {
        yield return null;
        RefreshItems();
    }

    private void BeginCreate()
    {
        _editingTarget = null;
        RangeTargetEditData data = DefaultData();
        data.Name = _manager ? _manager.NextDefaultName() : "训练标靶1";
        FillForm(data);
        ShowEditor();
    }

    private void BeginEdit(RangeTargetCtrl target)
    {
        _editingTarget = target;
        RangeTargetEditData data = new RangeTargetEditData
        {
            Name = target.DisplayName,
            Health = target.MaximumHealth,
            MoveAxis = target.MoveAxis,
            MoveDistance = target.MoveDistance,
            MoveSpeed = target.MoveSpeed,
            AutoWander = target.AutoWander,
            ReverseOnObstacle = target.ReverseOnObstacle,
            PlacementDistance = _manager.GetPlacementDistance(target),
            FallAngle = target.FallAngle,
            FallDuration = target.FallDuration,
            DeathDuration = target.DeathDuration,
            StandUpDuration = target.StandUpDuration
        };
        FillForm(data);
        ShowEditor();
    }

    private void ShowEditor()
    {
        if (_listPage) _listPage.SetActive(false);
        if (_editPage) _editPage.SetActive(true);
        RefreshMovementVisibility(_moveModeDropdown ? _moveModeDropdown.value : 0);
    }

    private void FillForm(RangeTargetEditData data)
    {
        SetText(_nameInput, data.Name);
        SetText(_healthInput, data.Health);
        if (_placementSlider)
        {
            float minimum = _manager ? _manager.MinimumPlacementDistance : 0f;
            float maximum = _manager ? _manager.MaximumPlacementDistance : 1f;
            _placementSlider.SetValueWithoutNotify(
                Mathf.InverseLerp(minimum, maximum, data.PlacementDistance) * 100f);
            RefreshPlacementPercentage(_placementSlider.value);
        }
        if (_moveModeDropdown) _moveModeDropdown.value = (int)data.MoveAxis;
        if (_autoWanderToggle) _autoWanderToggle.isOn = data.AutoWander;
        if (_reverseOnObstacleToggle) _reverseOnObstacleToggle.isOn = data.ReverseOnObstacle;
        if (_moveDistanceSlider)
        {
            float maximumMoveDistance = GetMaximumMoveDistance();
            _moveDistanceSlider.SetValueWithoutNotify(maximumMoveDistance > 0f
                ? Mathf.Clamp01(data.MoveDistance / maximumMoveDistance) * 100f
                : 0f);
            RefreshMoveDistancePercentage(_moveDistanceSlider.value);
        }
        SetText(_moveSpeedInput, data.MoveSpeed);
        SetText(_fallAngleInput, data.FallAngle);
        SetText(_fallDurationInput, data.FallDuration);
        SetText(_deathDurationInput, data.DeathDuration);
        SetText(_standUpDurationInput, data.StandUpDuration);
    }

    private void SaveEdit()
    {
        if (!_manager) return;
        RangeTargetEditData data = ReadForm();
        if (_editingTarget) _manager.ApplyTarget(_editingTarget, data);
        else _manager.CreateTarget(data);
        ShowList();
    }

    private RangeTargetEditData ReadForm()
    {
        RangeTargetEditData defaults = DefaultData();
        return new RangeTargetEditData
        {
            Name = string.IsNullOrWhiteSpace(_nameInput?.text) ? defaults.Name : _nameInput.text.Trim(),
            Health = Parse(_healthInput, defaults.Health, 1f, 100000f),
            PlacementDistance = GetPlacementDistanceFromSlider(),
            MoveAxis = (RangeTargetMoveAxis)(_moveModeDropdown ? _moveModeDropdown.value : 0),
            AutoWander = _autoWanderToggle && _autoWanderToggle.isOn,
            ReverseOnObstacle = !_reverseOnObstacleToggle || _reverseOnObstacleToggle.isOn,
            MoveDistance = GetMoveDistanceFromSlider(),
            MoveSpeed = Parse(_moveSpeedInput, defaults.MoveSpeed, 0f, 1000f),
            FallAngle = Parse(_fallAngleInput, defaults.FallAngle, 1f, 180f),
            FallDuration = Parse(_fallDurationInput, defaults.FallDuration, 0.01f, 60f),
            DeathDuration = Parse(_deathDurationInput, defaults.DeathDuration, 0f, 3600f),
            StandUpDuration = Parse(_standUpDurationInput, defaults.StandUpDuration, 0.01f, 60f)
        };
    }

    private void RefreshMovementVisibility(int mode)
    {
        if (_movementFields) _movementFields.SetActive(mode != (int)RangeTargetMoveAxis.Stationary);
        RefreshMoveDistancePercentage(_moveDistanceSlider ? _moveDistanceSlider.value : 0f);
    }

    private void RefreshPlacementPercentage(float value)
    {
        if (_placementValueText)
            _placementValueText.text = Mathf.RoundToInt(value) + "%";
    }

    private float GetPlacementDistanceFromSlider()
    {
        if (!_manager) return 0f;
        float percentage = _placementSlider ? _placementSlider.value / 100f : 0f;
        return Mathf.Lerp(_manager.MinimumPlacementDistance,
            _manager.MaximumPlacementDistance, percentage);
    }

    private void RefreshMoveDistancePercentage(float value)
    {
        if (_moveDistanceValueText)
            _moveDistanceValueText.text = Mathf.RoundToInt(value) + "%";
    }

    private float GetMoveDistanceFromSlider()
    {
        float percentage = _moveDistanceSlider ? _moveDistanceSlider.value / 100f : 0f;
        return GetMaximumMoveDistance() * percentage;
    }

    private float GetMaximumMoveDistance()
    {
        if (!_manager) return 0f;
        RangeTargetMoveAxis axis = (RangeTargetMoveAxis)
            (_moveModeDropdown ? _moveModeDropdown.value : 0);
        return _manager.GetMaximumMoveDistance(axis, GetPlacementDistanceFromSlider());
    }

    private void Close()
    {
        _manager?.Close(this);
    }

    private static RangeTargetEditData DefaultData()
    {
        return new RangeTargetEditData
        {
            Name = "训练标靶1", Health = 100f,
            MoveAxis = RangeTargetMoveAxis.Stationary,
            AutoWander = true, ReverseOnObstacle = true,
            MoveDistance = 2f, MoveSpeed = 1.5f,
            PlacementDistance = 5f, FallAngle = 90f,
            FallDuration = 0.35f, DeathDuration = 2f, StandUpDuration = 0.8f
        };
    }

    private static float Parse(TMP_InputField input, float fallback, float min, float max)
    {
        return input && float.TryParse(input.text, out float value)
            ? Mathf.Clamp(value, min, max) : fallback;
    }

    private static void SetText(TMP_InputField input, string value)
    {
        if (input) input.SetTextWithoutNotify(value ?? string.Empty);
    }

    private static void SetText(TMP_InputField input, float value)
    {
        if (input) input.SetTextWithoutNotify(value.ToString("0.##"));
    }
}
