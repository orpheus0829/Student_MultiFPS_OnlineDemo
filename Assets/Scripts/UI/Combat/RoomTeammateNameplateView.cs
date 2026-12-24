using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class RoomTeammateNameplateView : MonoBehaviour
{
    [SerializeField, InspectorName("名牌内容根节点")] private RectTransform _contentRoot;
    [SerializeField, InspectorName("姓名文字")] private TMP_Text _nameText;
    [SerializeField, InspectorName("生命填充")] private Image _healthFill;
    [SerializeField, InspectorName("C4 携带图标")] private Image _bombCarrierIcon;
    [SerializeField, InspectorName("头顶偏移")] private Vector3 _headOffset = new Vector3(0f, 0.28f, 0f);
    [SerializeField, InspectorName("缩放距离范围")] private Vector2 _scaleDistanceRange = new Vector2(2f, 30f);
    [SerializeField, InspectorName("近处整体缩放")] private float _nearScale = 1.15f;
    [SerializeField, InspectorName("远处整体缩放")] private float _farScale = 0.55f;
    [SerializeField, InspectorName("建筑遮挡层")] private LayerMask _occlusionMask = ~0;
    [SerializeField, Min(0f), InspectorName("遮挡检测间隔")] private float _occlusionInterval = 0.05f;

    private PlayerInfo _playerInfo;
    private CharacterHealth _health;
    private GameObject _playerObject;
    private Camera _camera;
    private bool _friendly = true;
    private bool _occluded;
    private float _nextOcclusionCheck;

    public void SetSideColor(bool friendly)
    {
        _friendly = friendly;
        if (_nameText)
        {
            _nameText.color = friendly
                ? new Color32(146, 205, 255, 255)
                : new Color32(255, 132, 120, 255);
        }
    }

    public void Bind(PlayerInfo playerInfo, CharacterHealth health, Camera viewCamera)
    {
        _playerInfo = playerInfo;
        _health = health;
        _playerObject = playerInfo ? playerInfo.gameObject : null;
        _camera = viewCamera;
        gameObject.SetActive(_playerObject && viewCamera);
        RefreshVisuals();
    }

    public void SetBombCarrier(bool isCarrier)
    {
        if (!_bombCarrierIcon) return;
        _bombCarrierIcon.gameObject.SetActive(isCarrier);
        if (isCarrier && _nameText)
        {
            Vector2 preferred = _nameText.GetPreferredValues(_nameText.text);
            RectTransform iconRect = _bombCarrierIcon.rectTransform;
            iconRect.anchoredPosition = new Vector2(
                Mathf.Min(76f, preferred.x * 0.5f + 11f),
                iconRect.anchoredPosition.y);
        }
    }

    public void SetViewCamera(Camera viewCamera)
    {
        _camera = viewCamera;
        gameObject.SetActive(_playerObject && _camera);
    }

    private void LateUpdate()
    {
        if (!_playerObject || !_camera)
        {
            gameObject.SetActive(false);
            return;
        }

        Vector3 worldHead = ResolveHeadPosition(_playerObject) + _headOffset;
        Vector3 screenPosition = _camera.WorldToScreenPoint(worldHead);
        bool visible = (!_health || !_health.IsDead) &&
            screenPosition.z > 0f &&
            screenPosition.x > -100f && screenPosition.x < Screen.width + 100f &&
            screenPosition.y > -100f && screenPosition.y < Screen.height + 100f;
        if (visible && !_friendly)
        {
            if (Time.unscaledTime >= _nextOcclusionCheck)
            {
                _nextOcclusionCheck = Time.unscaledTime + _occlusionInterval;
                _occluded = IsOccluded(worldHead);
            }
            visible = !_occluded;
        }
        else
        {
            _occluded = false;
        }
        if (_contentRoot)
        {
            _contentRoot.gameObject.SetActive(visible);
            if (visible)
            {
                _contentRoot.position = new Vector3(screenPosition.x, screenPosition.y, 0f);
                _contentRoot.rotation = Quaternion.identity;
                float distance = Vector3.Distance(_camera.transform.position, _playerObject.transform.position);
                float t = Mathf.InverseLerp(
                    Mathf.Max(0f, _scaleDistanceRange.x),
                    Mathf.Max(_scaleDistanceRange.x + 0.01f, _scaleDistanceRange.y),
                    distance);
                float uniformScale = Mathf.Lerp(_nearScale, _farScale, t);
                _contentRoot.localScale = Vector3.one * Mathf.Max(0.01f, uniformScale);
            }
        }
        RefreshVisuals();
    }

    private void RefreshVisuals()
    {
        if (!_playerObject) return;
        if (_nameText)
        {
            _nameText.text = _playerInfo ? _playerInfo.PlayerName : "玩家";
            SetSideColor(_friendly);
        }
        if (_healthFill)
        {
            float normalized = _health
                ? _health.CurrentHealth / Mathf.Max(1f, _health.MaxHealth)
                : 1f;
            normalized = Mathf.Clamp01(normalized);
            _healthFill.fillAmount = normalized;
            RectTransform fillRect = _healthFill.rectTransform;
            fillRect.anchorMax = new Vector2(normalized, fillRect.anchorMax.y);
        }
    }

    private bool IsOccluded(Vector3 worldTarget)
    {
        Vector3 origin = _camera.transform.position;
        Vector3 delta = worldTarget - origin;
        float distance = delta.magnitude;
        if (distance <= 0.01f)
        {
            return false;
        }
        RaycastHit[] hits = Physics.RaycastAll(origin, delta / distance, distance,
            _occlusionMask, QueryTriggerInteraction.Ignore);
        int bodyLayer = LayerMask.NameToLayer("ThirdPersonBody");
        int armsLayer = LayerMask.NameToLayer("FirstPersonArms");
        int presentationLayer = LayerMask.NameToLayer("PostGamePresentation");
        for (int i = 0; i < hits.Length; i++)
        {
            Collider collider = hits[i].collider;
            if (!collider || collider.isTrigger)
            {
                continue;
            }
            int layer = collider.gameObject.layer;
            if (layer == bodyLayer || layer == armsLayer || layer == presentationLayer)
            {
                continue;
            }
            if (collider.transform.IsChildOf(_playerObject.transform) ||
                collider.GetComponentInParent<PlayerInfo>())
            {
                continue;
            }
            return true;
        }
        return false;
    }

    private static Vector3 ResolveHeadPosition(GameObject player)
    {
        Animator animator = player.GetComponentInChildren<Animator>(true);
        if (animator && animator.isHuman)
        {
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head) return head.position;
        }

        Renderer[] renderers = player.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
        }
        return player.transform.position + Vector3.up * 1.8f;
    }
}
