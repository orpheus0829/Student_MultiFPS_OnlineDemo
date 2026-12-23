using System;
using UnityEngine;

[Serializable]
public sealed class MatchReplayPortraitEntry
{
    [SerializeField, InspectorName("角色模型 ID")] private string _modelId;
    [SerializeField, ResourceId(typeof(Sprite)), InspectorName("表情头像资源 ID")]
    private string _portraitResourceId;

    public string ModelId { get { return _modelId; } }
    public string PortraitResourceId { get { return _portraitResourceId; } }
}

[CreateAssetMenu(
    fileName = "MatchReplayPortraitCatalog",
    menuName = "GunDemo/对局/回放头像目录")]
public sealed class MatchReplayPortraitCatalogSO : ScriptableObject
{
    [SerializeField, InspectorName("回放头像映射")]
    private MatchReplayPortraitEntry[] _entries =
        Array.Empty<MatchReplayPortraitEntry>();

    public string FindResourceId(string modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return string.Empty;
        }
        for (int i = 0; i < _entries.Length; i++)
        {
            MatchReplayPortraitEntry entry = _entries[i];
            if (entry != null && string.Equals(
                entry.ModelId, modelId, StringComparison.Ordinal))
            {
                return entry.PortraitResourceId;
            }
        }
        return string.Empty;
    }
}
