using System.Numerics;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>One pillar of a <see cref="GardenArena"/> on the ground plane (x, z): the rectangle its blocks fill, from the
/// low edge of its first cell to the high edge of its last.</summary>
public readonly record struct GardenPillar(Vector2 Min, Vector2 Max)
{
    /// <summary>Whether <paramref name="point"/> is nearer than <paramref name="clearance"/> to it along both axes.</summary>
    public bool Holds(Vector2 point, float clearance) =>
        point.X > Min.X - clearance && point.X < Max.X + clearance
        && point.Y > Min.Y - clearance && point.Y < Max.Y + clearance;
}
