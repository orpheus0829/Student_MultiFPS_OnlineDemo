using System;
using UnityEngine;

[CreateAssetMenu(fileName = "Accessory", menuName = "Gun Demo/装扮/挂件数据")]
public sealed class AccessoryDefinitionSO : ScriptableObject
{
    [Header("基本信息")]
    [SerializeField, InspectorName("固定 ID")] private string _accessoryId;
    [SerializeField, InspectorName("名称")] private string _displayName;
    [SerializeField, TextArea, InspectorName("简介")] private string _description;
    [SerializeField, ResourceId(typeof(GameObject)), InspectorName("模型资源 ID")] private string _prefabResourceId;
    [SerializeField, ResourceId(typeof(Sprite)), InspectorName("剪影资源 ID")] private string _silhouetteResourceId;

    [Header("模型静止位姿")]
    [SerializeField, InspectorName("位置（米）")] private Vector3 _modelPosition = new Vector3(0f, -0.07f, 0f);
    [SerializeField, InspectorName("旋转")] private Vector3 _modelEulerAngles;
    [SerializeField, InspectorName("缩放")] private Vector3 _modelScale = Vector3.one;
    [SerializeField, InspectorName("穿绳点（模型容器坐标）")] private Vector3 _cordPoint;
    [SerializeField, InspectorName("绳子静止方向")] private Vector3 _restDirection = Vector3.down;

    [Header("弹性绳")]
    [SerializeField, InspectorName("绳子参数")] private ElasticTetherSettings _cord = new ElasticTetherSettings();
    [SerializeField, Min(0.0001f), InspectorName("绳子直径（米）")] private float _cordWidth = 0.0012f;
    [SerializeField, ColorUsage(false), InspectorName("绳子颜色")] private Color _cordColor = new Color(0.18f, 0.16f, 0.13f, 1f);
    [SerializeField, ResourceId(typeof(Material)), InspectorName("绳子材质 ID")] private string _cordMaterialResourceId = "character.accessory.cord.material";

    [Header("金属半球底座")]
    [SerializeField, ResourceId(typeof(GameObject)), InspectorName("绳座资源 ID")] private string _socketPrefabResourceId = "character.accessory.socket.prefab";
    [SerializeField, Min(0.0001f), InspectorName("底座基准直径（米）")] private float _socketDiameter = 0.006f;
    [SerializeField, Min(0f), InspectorName("固定出绳长度（米）")] private float _cordExitLength = 0.012f;

    public string AccessoryId { get { return _accessoryId; } }
    public string DisplayName { get { return _displayName; } }
    public string Description { get { return _description; } }
    public string PrefabResourceId { get { return _prefabResourceId; } }
    public string SilhouetteResourceId { get { return _silhouetteResourceId; } }
    public Vector3 ModelPosition { get { return _modelPosition; } }
    public Vector3 ModelEulerAngles { get { return _modelEulerAngles; } }
    public Vector3 ModelScale { get { return _modelScale; } }
    public Vector3 CordPoint { get { return _cordPoint; } }
    public Vector3 RestDirection { get { return _restDirection; } }
    public ElasticTetherSettings Cord { get { return _cord; } }
    public float CordWidth { get { return _cordWidth; } }
    public Color CordColor { get { return _cordColor; } }
    public string CordMaterialResourceId { get { return _cordMaterialResourceId; } }
    public string SocketPrefabResourceId { get { return _socketPrefabResourceId; } }
    public float SocketDiameter { get { return float.IsFinite(_socketDiameter) ? Mathf.Clamp(_socketDiameter, 0.0001f, 1f) : 0.006f; } }
    public float CordExitLength { get { return float.IsFinite(_cordExitLength) ? Mathf.Clamp(_cordExitLength, 0f, 10f) : 0.012f; } }
    public float EffectiveCordExitLength { get { return Mathf.Min(CordExitLength, Cord.Length * 0.35f); } }

    public Vector3 GetSocketSize(Vector3 scale)
    {
        return GetSocketSizeForLength(scale, Cord.Length);
    }

    public Vector3 GetSocketSizeForLength(Vector3 scale, float length)
    {
        if (!IsFinite(scale) || scale.x <= 0f || scale.y <= 0f || scale.z <= 0f)
        {
            scale = Vector3.one;
        }
        Vector3 size = scale * SocketDiameter;
        float maximum = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
        float budget = length * 0.35f;
        return maximum > budget ? size * (budget / maximum) : size;
    }

    public float GetCordExitLength(Vector3 scale, Vector3 exitEulerAngles)
    {
        return GetCordExitLengthForLength(scale, exitEulerAngles, Cord.Length);
    }

    public float GetCordExitLengthForLength(Vector3 scale, Vector3 exitEulerAngles, float length)
    {
        if (!IsFinite(exitEulerAngles))
        {
            exitEulerAngles = Vector3.zero;
        }
        Vector3 direction = Quaternion.Euler(exitEulerAngles) * Vector3.forward;
        Vector3 radii = GetSocketSizeForLength(scale, length) * 0.5f;
        Vector3 normalized = new Vector3(direction.x / radii.x, direction.y / radii.y, direction.z / radii.z);
        float surfaceDistance = direction.z >= 0f ? 1f / normalized.magnitude : 0f;
        float budget = length * 0.35f;
        return Mathf.Min(Mathf.Max(Mathf.Min(CordExitLength, budget), surfaceDistance + budget * 0.1f), budget);
    }

    public void SetPlacement(Vector3 position, Vector3 eulerAngles, Vector3 scale, Vector3 cordPoint)
    {
        if (!IsFinite(position) || !IsFinite(eulerAngles) || !IsFinite(scale) || !IsFinite(cordPoint) ||
            scale.x <= 0f || scale.y <= 0f || scale.z <= 0f)
        {
            throw new ArgumentException("挂件位姿必须是有效坐标，缩放的三个分量必须大于零。");
        }
        Vector3 end = position + Quaternion.Euler(eulerAngles) * Vector3.Scale(scale, cordPoint);
        if (end.magnitude < 0.005f || end.magnitude > 10f)
        {
            throw new ArgumentException("绳子连接两端的距离必须在 0.005 至 10 米之间。");
        }
        _modelPosition = position;
        _modelEulerAngles = eulerAngles;
        _modelScale = scale;
        _cordPoint = cordPoint;
        if (end.sqrMagnitude > 0.000001f)
        {
            _restDirection = end.normalized;
            if (_cord == null)
            {
                _cord = new ElasticTetherSettings();
            }
            _cord.Length = end.magnitude;
        }
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}
