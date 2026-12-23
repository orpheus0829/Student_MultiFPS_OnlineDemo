using System;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerGloveSkinCtrl : MonoBehaviour
{
    [SerializeField] private PlayerCharacterModelCtrl _model;
    [SerializeField] private SkinnedMeshRenderer _renderer;
    [SerializeField] private Material _defaultMaterial;
    [SerializeField, Min(0)] private int _materialIndex;
    [SerializeField, InspectorName("归属于本地账户")] private bool _useLocalAccount = true;

    private AccountDataService _ownerAccount;
    private ResourceScope _resources;
    private Material _material;
    private string _requestedId;
    private string _snapshotId;
    private bool _manual;
    private bool _ownerAssigned;
    private int _version;

    public string SkinResourceId
    {
        get { return GloveSkinDefinitionSO.NormalizeResourceId(_requestedId); }
    }

    public event Action SkinApplied;

    public Task PreparationTask { get; private set; } = Task.CompletedTask;

    public string OwnerAccountId
    {
        get { return _ownerAccount == null ? string.Empty : _ownerAccount.AccountId; }
    }

    private void Awake()
    {
        if (!_model) TryGetComponent(out _model);
        if (!_renderer && _model) _renderer = _model.GetCurrentArmsRenderer();
        _material = _defaultMaterial;
        if (!_ownerAssigned && !_manual && _useLocalAccount && !GameplaySimulation.IsReplay(this))
        {
            _ownerAccount = AccountDataService.Current;
        }
    }

    private void OnEnable()
    {
        if (_model) _model.ArmsChanged += ApplyMaterial;
        RefreshSkin();
    }

    private void LateUpdate()
    {
        RefreshSkin();
    }

    private void OnDisable()
    {
        if (_model) _model.ArmsChanged -= ApplyMaterial;
        _version++;
        _requestedId = null;
        _material = _defaultMaterial;
        ApplyMaterial();
        _resources?.Dispose();
        _resources = null;
    }

    public void ApplySkinSnapshot(string resourceId)
    {
        _manual = true;
        _snapshotId = GloveSkinDefinitionSO.NormalizeResourceId(resourceId);
        if (isActiveAndEnabled) RefreshSkin();
    }

    public void BindOwnerAccount(string accountId)
    {
        _ownerAssigned = true;
        _manual = false;
        _ownerAccount = string.IsNullOrWhiteSpace(accountId) ? null : AccountDataService.ForAccount(accountId);
        if (isActiveAndEnabled) RefreshSkin();
    }

    private void RefreshSkin()
    {
        string resourceId = GloveSkinDefinitionSO.DefaultResourceId;
        if (_manual)
        {
            resourceId = _snapshotId;
        }
        else if (!GameplaySimulation.IsReplay(this) && _ownerAccount != null)
        {
            resourceId = _ownerAccount.GloveSkinResourceId;
        }
        if (resourceId == _requestedId) return;
        _requestedId = resourceId;
        if (!GameplaySimulation.IsReplay(this))
        {
            GameplaySimulation.RecordOperation(this, new GameplayOperation
            {
                Kind = GameplayOperationKind.GloveSkin,
                StringValue = resourceId
            });
        }
        PreparationTask = LoadSkinAsync(resourceId, ++_version);
    }

    private async Task LoadSkinAsync(string resourceId, int version)
    {
        ResourceScope next = null;
        try
        {
            Material material = _defaultMaterial;
            if (resourceId != GloveSkinDefinitionSO.DefaultResourceId)
            {
                next = new ResourceScope(ResourceMgr.instance);
                GloveSkinDefinitionSO definition = await next.LoadAsync<GloveSkinDefinitionSO>(resourceId);
                if (!this || version != _version) return;
                if (!definition) throw new InvalidOperationException("手套数据不存在。");
                material = await next.LoadAsync<Material>(definition.MaterialResourceId);
            }
            if (!this || version != _version) return;
            if (!material) throw new InvalidOperationException("手套材质不存在。");
            _material = material;
            ApplyMaterial();
            _resources?.Dispose();
            _resources = next;
            next = null;
        }
        catch (Exception exception)
        {
            if (this && version == _version) Debug.LogError("手套皮肤加载失败：" + resourceId + "\n" + exception, this);
        }
        finally
        {
            next?.Dispose();
        }
    }

    private void ApplyMaterial()
    {
        if (!_material) return;
        if (_renderer)
        {
            Material[] materials = _renderer.sharedMaterials;
            if (_materialIndex < materials.Length)
            {
                materials[_materialIndex] = _material;
                _renderer.sharedMaterials = materials;
                SkinApplied?.Invoke();
            }
        }
    }
}

