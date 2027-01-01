using System;

namespace VoxelEngine.WorldGen.Shrines;

/// <summary>An inclusive box of cells.</summary>
public readonly record struct ShrineBox(int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ)
{
    /// <summary>The box between two cells, whichever way round they are given.</summary>
    internal static ShrineBox Between((int X, int Y, int Z) a, (int X, int Y, int Z) b) => new(
        Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));

    public bool Holds(int x, int y, int z) =>
        x >= MinX && x <= MaxX && y >= MinY && y <= MaxY && z >= MinZ && z <= MaxZ;

    internal bool Meets(in ShrineBox other) =>
        MinX <= other.MaxX && MaxX >= other.MinX && MinY <= other.MaxY && MaxY >= other.MinY
        && MinZ <= other.MaxZ && MaxZ >= other.MinZ;

    internal bool MeetsColumns(int minX, int minZ, int maxX, int maxZ) =>
        MinX <= maxX && MaxX >= minX && MinZ <= maxZ && MaxZ >= minZ;

    internal ShrineBox Union(in ShrineBox other) => new(
        Math.Min(MinX, other.MinX), Math.Min(MinY, other.MinY), Math.Min(MinZ, other.MinZ),
        Math.Max(MaxX, other.MaxX), Math.Max(MaxY, other.MaxY), Math.Max(MaxZ, other.MaxZ));
}
