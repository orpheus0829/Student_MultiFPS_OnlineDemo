using UnityEngine;

[CreateAssetMenu(
    fileName = "MatchHistorySettings",
    menuName = "GunDemo/对局/战绩历史设置")]
public sealed class MatchHistorySettingsSO : ScriptableObject
{
    [SerializeField, Min(1), InspectorName("每个账户最多保留场次")]
    private int _maximumMatchCount = 20;

    public int MaximumMatchCount
    {
        get { return Mathf.Max(1, _maximumMatchCount); }
    }
}
