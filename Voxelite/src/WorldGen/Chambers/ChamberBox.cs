using System;

namespace VoxelEngine.WorldGen.Chambers;

/// <summary>An inclusive box of world cells: the cells a chamber part can touch.</summary>
internal readonly record struct ChamberBox(int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ)
{
    /// <summary>The box round a point grown by a reach each way across and up.</summary>
    public static ChamberBox Around(float x, float y, float z, float across, float down, float up) => new(
        (int)MathF.Floor(x - across), (int)MathF.Floor(y - down), (int)MathF.Floor(z - across),
        (int)MathF.Ceiling(x + across), (int)MathF.Ceiling(y + up), (int)MathF.Ceiling(z + across));

    /// <summary>The smallest box holding both.</summary>
    public ChamberBox Union(in ChamberBox o) => new(Math.Min(MinX, o.MinX), Math.Min(MinY, o.MinY), Math.Min(MinZ, o.MinZ),
        Math.Max(MaxX, o.MaxX), Math.Max(MaxY, o.MaxY), Math.Max(MaxZ, o.MaxZ));

    /// <summary>The box grown by <paramref name="n"/> every way.</summary>
    public ChamberBox Grow(int n) => new(MinX - n, MinY - n, MinZ - n, MaxX + n, MaxY + n, MaxZ + n);

    /// <summary>Whether the two boxes share a cell.</summary>
    public bool Intersects(in ChamberBox o) =>
        MinX <= o.MaxX && MaxX >= o.MinX && MinY <= o.MaxY && MaxY >= o.MinY && MinZ <= o.MaxZ && MaxZ >= o.MinZ;

    /// <summary>Whether the cell lies in the box.</summary>
    public bool Contains(int x, int y, int z) =>
        x >= MinX && x <= MaxX && y >= MinY && y <= MaxY && z >= MinZ && z <= MaxZ;
}
