using UnityEngine;

[CreateAssetMenu(
    fileName = "TabletPresentationProfile",
    menuName = "GunDemo/UI/平板动效配置")]
public sealed class TabletPresentationProfileSO : ScriptableObject
{
    [SerializeField, Min(0.01f), InspectorName("进入时长")] private float _openDuration = 0.42f;
    [SerializeField, Min(0.01f), InspectorName("退出时长")] private float _closeDuration = 0.24f;
    [SerializeField, Min(0.01f), InspectorName("加载播放时长")] private float _loadingDuration = 0.475f;
    [SerializeField, Min(0.1f), InspectorName("加载循环次数")] private float _loadingLoops = 1.2f;
    [SerializeField, InspectorName("隐藏偏移")] private Vector2 _hiddenOffset = new Vector2(0f, -1180f);

    public float OpenDuration { get { return _openDuration; } }
    public float CloseDuration { get { return _closeDuration; } }
    public float LoadingDuration { get { return _loadingDuration; } }
    public float LoadingLoops { get { return _loadingLoops; } }
    public Vector2 HiddenOffset { get { return _hiddenOffset; } }
}
