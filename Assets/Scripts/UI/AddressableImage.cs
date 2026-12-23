using System;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public sealed class AddressableImage : MonoBehaviour
{
    [Header("图片资源")]
    [SerializeField, ResourceId(typeof(Sprite)), InspectorName("图片资源 ID")]
    private string _spriteResourceId;

    private Image _image;
    private ResourceScope _resourceScope;
    private int _loadVersion;

    private void Awake()
    {
        _image = GetComponent<Image>();
    }

    private void OnEnable()
    {
        _ = RefreshSpriteAsync();
    }

    private async System.Threading.Tasks.Task RefreshSpriteAsync()
    {
        ReleaseLoadedSprite();
        int version = ++_loadVersion;
        string resourceId = _spriteResourceId;
        if (!_image || string.IsNullOrWhiteSpace(_spriteResourceId))
        {
            return;
        }

        ResourceScope scope = new ResourceScope(ResourceMgr.instance);
        _resourceScope = scope;
        try
        {
            Sprite sprite = await scope.LoadAsync<Sprite>(resourceId);
            if (version != _loadVersion || !this || !isActiveAndEnabled)
            {
                scope.Dispose();
                return;
            }

            _image.sprite = sprite;
        }
        catch (Exception exception)
        {
            scope.Dispose();
            if (this)
            {
                Debug.LogWarning($"地址图片加载失败：{resourceId}，{exception.Message}", this);
            }
        }
    }

    private void OnDisable()
    {
        _loadVersion++;
        ReleaseLoadedSprite();
    }

    public void SetResourceId(string resourceId)
    {
        if (string.Equals(_spriteResourceId, resourceId, StringComparison.Ordinal))
        {
            return;
        }
        _spriteResourceId = resourceId;
        if (isActiveAndEnabled)
        {
            _ = RefreshSpriteAsync();
        }
    }

    private void ReleaseLoadedSprite()
    {
        _resourceScope?.Dispose();
        _resourceScope = null;
        if (_image)
        {
            _image.sprite = null;
        }
    }
}
