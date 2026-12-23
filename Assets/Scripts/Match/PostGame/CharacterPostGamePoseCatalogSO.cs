using System;
using UnityEngine;
using UnityEngine.Playables;

[Serializable]
public sealed class CharacterPostGamePoseEntry
{
    [SerializeField, InspectorName("角色模型 ID")] private string _modelId;
    [SerializeField, InspectorName("个人 Pose Timeline")] private PlayableAsset _timeline;

    public string ModelId { get { return _modelId; } }
    public PlayableAsset Timeline { get { return _timeline; } }
}

[CreateAssetMenu(
    fileName = "CharacterPostGamePoseCatalog",
    menuName = "GunDemo/对局/角色赛后个人 Pose 目录")]
public sealed class CharacterPostGamePoseCatalogSO : ScriptableObject
{
    [SerializeField, InspectorName("角色个人 Pose")] private CharacterPostGamePoseEntry[] _entries =
        Array.Empty<CharacterPostGamePoseEntry>();

    public PlayableAsset Find(string modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId)) return null;
        for (int i = 0; i < _entries.Length; i++)
        {
            CharacterPostGamePoseEntry entry = _entries[i];
            if (entry != null && string.Equals(
                entry.ModelId,
                modelId,
                StringComparison.Ordinal))
            {
                return entry.Timeline;
            }
        }
        return null;
    }
}
