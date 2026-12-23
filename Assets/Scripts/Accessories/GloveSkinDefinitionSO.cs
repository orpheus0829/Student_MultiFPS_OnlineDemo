using UnityEngine;

[CreateAssetMenu(fileName = "GloveSkin", menuName = "Gun Demo/装扮/手套皮肤")]
public sealed class GloveSkinDefinitionSO : ScriptableObject
{
    public const string DefaultResourceId = "character.glove.default.data";

    [SerializeField, InspectorName("名称")] private string _displayName;
    [SerializeField, TextArea, InspectorName("简介")] private string _description;
    [SerializeField, ResourceId(typeof(Material)), InspectorName("手套材质 ID")] private string _materialResourceId;
    [Header("配色标识")]
    [SerializeField, ResourceId(typeof(Sprite)), InspectorName("配色缩略图 / Logo ID")] private string _thumbnailResourceId;

    public string DisplayName { get { return _displayName; } }
    public string Description { get { return _description; } }
    public string MaterialResourceId { get { return _materialResourceId; } }
    public string ThumbnailResourceId { get { return _thumbnailResourceId; } }

    public static string NormalizeResourceId(string resourceId)
    {
        return string.IsNullOrWhiteSpace(resourceId) ? DefaultResourceId : resourceId.Trim();
    }
}
