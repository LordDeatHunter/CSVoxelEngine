using System;

namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>One round piece of a desert hollow: a pillar of a fin or a tower (<paramref name="Rows"/> its top's depth under the
/// datum), a fallen slab (its height) or a cleft's room (unused).</summary>
internal readonly record struct HollowSpot(float X, float Z, float Radius, float Rows)
{
    /// <summary>Blocks from the spot's edge to (x, z), negative inside.</summary>
    internal float DistanceTo(float x, float z)
    {
        var (dx, dz) = (x - X, z - Z);
        return MathF.Sqrt(dx * dx + dz * dz) - Radius;
    }
}
