using UnityEngine;

public readonly struct AccessoryMountFrame
{
    public Vector3 Position { get; }
    public Quaternion Rotation { get; }
    public Vector3 Scale { get; }

    public AccessoryMountFrame(Vector3 position, Quaternion rotation, Vector3 scale)
    {
        Position = position;
        Rotation = rotation;
        Scale = scale;
    }

    public Vector3 TransformPoint(Vector3 point)
    {
        return Position + Rotation * Vector3.Scale(Scale, point);
    }

    public Vector3 InverseTransformPoint(Vector3 point)
    {
        Vector3 local = Quaternion.Inverse(Rotation) * (point - Position);
        return new Vector3(local.x / Mathf.Max(0.0001f, Scale.x),
            local.y / Mathf.Max(0.0001f, Scale.y), local.z / Mathf.Max(0.0001f, Scale.z));
    }
}
