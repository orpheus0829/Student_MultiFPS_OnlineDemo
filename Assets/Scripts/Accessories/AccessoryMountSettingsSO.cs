using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class AccessoryMountPoint
{
    [SerializeField, InspectorName("标准化位置")] private Vector3 _position;
    [SerializeField, InspectorName("旋转")] private Vector3 _eulerAngles;
    [SerializeField, InspectorName("底座缩放")] private Vector3 _socketScale = Vector3.one;
    [SerializeField, InspectorName("出绳方向旋转")] private Vector3 _cordExitEulerAngles;
    [SerializeField, Min(0f), InspectorName("绳长（米，零沿用挂件）")] private float _cordLength;
    [SerializeField, Min(0f), InspectorName("绳子直径（米，零沿用挂件）")] private float _cordWidth;
    [SerializeField, Range(0.01f, 100f), InspectorName("挂件大小倍数")] private float _accessoryScale = 1f;

    public Vector3 Position { get { return _position; } }
    public Vector3 EulerAngles { get { return _eulerAngles; } }
    public Vector3 SocketScale
    {
        get
        {
            if (!IsFinite(_socketScale))
            {
                return Vector3.one;
            }
            return new Vector3(Mathf.Clamp(_socketScale.x, 0.01f, 1000f),
                Mathf.Clamp(_socketScale.y, 0.01f, 1000f), Mathf.Clamp(_socketScale.z, 0.01f, 1000f));
        }
    }
    public Vector3 CordExitEulerAngles { get { return IsFinite(_cordExitEulerAngles) ? _cordExitEulerAngles : Vector3.zero; } }
    public float CordLength { get { return _cordLength; } }
    public float CordWidth { get { return _cordWidth; } }
    public float AccessoryScale { get { return _accessoryScale; } }
    public bool IsValid
    {
        get
        {
            return
                IsFinite(_position) && IsFinite(_eulerAngles) && IsFinite(_socketScale) &&
                IsFinite(_cordExitEulerAngles) && float.IsFinite(_cordLength) && float.IsFinite(_cordWidth) &&
                _cordLength >= 0f && _cordLength <= 10f && _cordWidth >= 0f && _cordWidth <= 0.1f &&
                float.IsFinite(_accessoryScale) && _accessoryScale >= 0.01f && _accessoryScale <= 100f &&
                _socketScale.x > 0f && _socketScale.y > 0f && _socketScale.z > 0f;
        }
    }

    public AccessoryMountPoint Clone()
    {
        return new AccessoryMountPoint
        {
            _position = _position,
            _eulerAngles = _eulerAngles,
            _socketScale = _socketScale,
            _cordExitEulerAngles = _cordExitEulerAngles,
            _cordLength = _cordLength,
            _cordWidth = _cordWidth,
            _accessoryScale = _accessoryScale
        };
    }

    public void SetPose(Vector3 position, Vector3 eulerAngles)
    {
        _position = position;
        _eulerAngles = eulerAngles;
    }

    public void SetSocketPose(Vector3 scale, Vector3 exitEulerAngles)
    {
        if (!IsFinite(scale) || !IsFinite(exitEulerAngles) || scale.x <= 0f || scale.y <= 0f || scale.z <= 0f)
        {
            throw new ArgumentException("底座缩放必须大于零，出绳方向必须是有效旋转。");
        }
        _socketScale = scale;
        _cordExitEulerAngles = exitEulerAngles;
    }

    public void SetAccessoryScale(float scale)
    {
        if (!float.IsFinite(scale) || scale < 0.01f || scale > 100f)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "挂件大小倍数须在0.01至100之间。");
        }
        _accessoryScale = scale;
    }

    public void SetCordDimensions(float length, float width)
    {
        if (!float.IsFinite(length) || !float.IsFinite(width) || length < 0f || length > 10f ||
            width < 0f || width > 0.1f)
        {
            throw new ArgumentOutOfRangeException(nameof(length), "绳长须在0至10米之间，直径须在0至0.1米之间。");
        }
        _cordLength = length;
        _cordWidth = width;
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}

[Serializable]
public sealed class AccessoryMountSlot
{
    [SerializeField, InspectorName("固定 ID")] private string _id;
    [SerializeField, InspectorName("名称")] private string _displayName;
    [SerializeField, InspectorName("安装点")] private AccessoryMountPoint _point;

    public string Id { get { return _id; } }
    public string DisplayName { get { return _displayName; } }
    public AccessoryMountPoint Point { get { return _point; } }

    public AccessoryMountSlot(string id, string displayName, AccessoryMountPoint point)
    {
        _id = id;
        _displayName = displayName;
        _point = point;
    }

    public void SetDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("安装点名称不能为空。", nameof(displayName));
        }
        _displayName = displayName.Trim();
    }

    public AccessoryMountSlot Clone()
    {
        return new AccessoryMountSlot(_id, _displayName, _point == null ? new AccessoryMountPoint() : _point.Clone());
    }

    public void SetPoint(AccessoryMountPoint point)
    {
        if (point == null || !point.IsValid)
        {
            throw new ArgumentException("安装点数据无效。", nameof(point));
        }
        _point = point.Clone();
    }
}

[Serializable]
public sealed class AccessoryMountHost
{
    public string HostId;
    public List<AccessoryMountSlot> Slots = new List<AccessoryMountSlot>();
}

[CreateAssetMenu(fileName = "SharedMountSettings", menuName = "Gun Demo/装扮/武器挂件安装位置")]
public sealed class AccessoryMountSettingsSO : ScriptableObject
{
    public const string DefaultResourceId = "character.accessory.mount_settings";
    public const string DefaultWeaponHostId = "ak";

    [SerializeField, InspectorName("默认挂点模板")] private List<AccessoryMountSlot> _slots = new List<AccessoryMountSlot>();
    [SerializeField, InspectorName("各武器独立挂点")] private List<AccessoryMountHost> _hosts = new List<AccessoryMountHost>();

    public IReadOnlyList<AccessoryMountSlot> Slots { get { return _slots.AsReadOnly(); } }
    public IReadOnlyList<AccessoryMountHost> Hosts { get { return _hosts.AsReadOnly(); } }

    public IReadOnlyList<AccessoryMountSlot> GetHostSlots(string hostId)
    {
        AccessoryMountHost host = FindHost(hostId);
        return host == null ? Slots : host.Slots.AsReadOnly();
    }

    public bool HasHostSettings(string hostId)
    {
        return FindHost(hostId) != null;
    }

    public AccessoryMountSlot FindHostSlot(string hostId, string slotId)
    {
        foreach (AccessoryMountSlot slot in GetHostSlots(hostId))
        {
            if (slot != null && string.Equals(slot.Id, slotId, StringComparison.Ordinal))
            {
                return slot;
            }
        }
        return null;
    }

    public AccessoryMountSlot GetEditableHostSlot(string hostId, string slotId)
    {
        foreach (AccessoryMountSlot slot in EnsureHost(hostId).Slots)
        {
            if (slot != null && string.Equals(slot.Id, slotId, StringComparison.Ordinal))
            {
                return slot;
            }
        }
        return null;
    }

    public bool SaveHostPoint(string hostId, string slotId, AccessoryMountPoint point)
    {
        if (point == null || !point.IsValid || FindHostSlot(hostId, slotId) == null)
        {
            return false;
        }
        GetEditableHostSlot(hostId, slotId).SetPoint(point);
        return true;
    }

    public AccessoryMountSlot AddHostSlot(string hostId, string displayName)
    {
        AccessoryMountSlot slot = CreateSlot(displayName);
        EnsureHost(hostId).Slots.Add(slot);
        return slot;
    }

    public bool RemoveHostSlot(string hostId, string slotId)
    {
        if (FindHostSlot(hostId, slotId) == null)
        {
            return false;
        }
        return EnsureHost(hostId).Slots.RemoveAll(slot => slot != null && slot.Id == slotId) > 0;
    }

    private AccessoryMountHost FindHost(string hostId)
    {
        if (string.IsNullOrWhiteSpace(hostId))
        {
            return null;
        }
        foreach (AccessoryMountHost host in _hosts)
        {
            if (host != null && string.Equals(host.HostId, hostId.Trim(), StringComparison.Ordinal))
            {
                return host;
            }
        }
        return null;
    }

    private AccessoryMountHost EnsureHost(string hostId)
    {
        if (!AccountAccessoryData.IsWeaponId(hostId))
        {
            throw new ArgumentException("请选择武器。", nameof(hostId));
        }
        AccessoryMountHost host = FindHost(hostId);
        if (host == null)
        {
            host = new AccessoryMountHost { HostId = hostId.Trim() };
            foreach (AccessoryMountSlot slot in _slots)
            {
                host.Slots.Add(slot.Clone());
            }
            _hosts.Add(host);
        }
        return host;
    }

    public AccessoryMountSlot FindSlot(string id)
    {
        foreach (AccessoryMountSlot slot in _slots)
        {
            if (slot != null && string.Equals(slot.Id, id, StringComparison.Ordinal))
            {
                return slot;
            }
        }
        return null;
    }

    public AccessoryMountSlot AddSlot(string displayName)
    {
        AccessoryMountSlot slot = CreateSlot(displayName);
        _slots.Add(slot);
        return slot;
    }

    public bool RemoveSlot(string id)
    {
        AccessoryMountSlot slot = FindSlot(id);
        return slot != null && _slots.Remove(slot);
    }

    public AccessoryMountPoint GetPoint()
    {
        return _slots.Count == 0 ? null : _slots[0].Point;
    }

    private static AccessoryMountSlot CreateSlot(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("安装点名称不能为空。", nameof(displayName));
        }
        return new AccessoryMountSlot(Guid.NewGuid().ToString("N"), displayName.Trim(), new AccessoryMountPoint());
    }
}
