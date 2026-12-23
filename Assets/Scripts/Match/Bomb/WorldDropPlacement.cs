using UnityEngine;

public enum WorldDropMode
{
    Throw,
    Place
}

public readonly struct WorldDropPlacement
{
    public WorldDropMode Mode { get; }
    public Vector3 Position { get; }
    public Quaternion Rotation { get; }
    public Vector3 Velocity { get; }

    private WorldDropPlacement(
        WorldDropMode mode,
        Vector3 position,
        Quaternion rotation,
        Vector3 velocity)
    {
        Mode = mode;
        Position = position;
        Rotation = rotation;
        Velocity = mode == WorldDropMode.Throw ? velocity : Vector3.zero;
    }

    public static WorldDropPlacement Throw(
        Vector3 position,
        Quaternion facing,
        Vector3 localEuler,
        Vector3 velocity)
    {
        return new WorldDropPlacement(
            WorldDropMode.Throw, position,
            facing * Quaternion.Euler(localEuler), velocity);
    }

    public static WorldDropPlacement Place(
        Vector3 position,
        Quaternion facing,
        Vector3 localEuler)
    {
        return new WorldDropPlacement(
            WorldDropMode.Place, position,
            facing * Quaternion.Euler(localEuler), Vector3.zero);
    }
}
