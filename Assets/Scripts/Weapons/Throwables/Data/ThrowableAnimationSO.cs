using UnityEngine;

[CreateAssetMenu(fileName = "ThrowableAnimation", menuName = "Gun Demo/武器/投掷动作配置")]
public sealed class ThrowableAnimationSO : ScriptableObject
{
    [Header("动作资源")]
    [SerializeField, ResourceId(typeof(GameObject))] private string _firstPersonRigResourceId;
    [SerializeField, ResourceId(typeof(AnimationClip))] private string _firstPersonClipResourceId;
    [Header("动作时序")]
    [SerializeField, Min(0.01f)] private float _holsterDuration = 0.08f;
    [SerializeField, Min(0.01f)] private float _duration = 0.8938854f;
    [SerializeField, Min(0f)] private float _releaseTime = 0.417f;
    [Header("第一人称镜头相对位置")]
    [SerializeField] private Vector3 _armsPosition;
    [SerializeField] private Vector3 _armsRotation;
    [Header("平抛")]
    [SerializeField, Min(0f)] private float _throwSpeed = 6f;
    [SerializeField] private float _throwPitch;

    public string FirstPersonRigResourceId { get { return _firstPersonRigResourceId; } }
    public string FirstPersonClipResourceId { get { return _firstPersonClipResourceId; } }
    public float HolsterDuration { get { return _holsterDuration; } }
    public float Duration { get { return _duration; } }
    public float ReleaseTime { get { return Mathf.Clamp(_releaseTime, 0f, _duration); } }
    public Vector3 ArmsPosition { get { return _armsPosition; } }
    public Vector3 ArmsRotation { get { return _armsRotation; } }
    public float ThrowSpeed { get { return _throwSpeed; } }
    public float ThrowPitch { get { return _throwPitch; } }
}

