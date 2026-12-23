using UnityEngine;

[DisallowMultipleComponent]
public sealed class CharacterSelectionOption : MonoBehaviour
{
    [SerializeField, InspectorName("角色模型 ID")] private string _modelId;
    [SerializeField, InspectorName("角色名称")] private string _displayName;
    [SerializeField, InspectorName("展示相机")] private Camera _previewCamera;
    [SerializeField, InspectorName("展示相机机位根物体")] private GameObject _previewCameraRig;

    public string ModelId => _modelId;
    public string DisplayName => string.IsNullOrWhiteSpace(_displayName) ? name : _displayName;
    public Camera PreviewCamera => _previewCamera;

    public void Configure(string modelId, string displayName, Camera previewCamera)
    {
        _modelId = modelId;
        _displayName = displayName;
        _previewCamera = previewCamera;
        _previewCameraRig = previewCamera && previewCamera.transform.parent
            ? previewCamera.transform.parent.gameObject
            : previewCamera ? previewCamera.gameObject : null;
    }

    public void SetPreviewActive(bool active)
    {
        if (_previewCameraRig) _previewCameraRig.SetActive(active);
        if (_previewCamera)
        {
            _previewCamera.gameObject.SetActive(active);
            _previewCamera.enabled = active;
        }
    }
}
