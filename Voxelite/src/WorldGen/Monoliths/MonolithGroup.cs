using System;

namespace VoxelEngine.WorldGen.Monoliths;

/// <summary>
/// One accepted group of rock monoliths (<see cref="MonolithSites"/>): its main monolith and up to two lesser ones
/// beside it (<see cref="Forms"/>, the main one first) and their joint inclusive world box. Immutable once built.
/// </summary>
internal sealed class MonolithGroup
{
    internal readonly float CenterX, CenterZ;
    internal readonly Monolith[] Forms;
    internal readonly int MinX, MinZ, MaxX, MaxZ;

    internal MonolithGroup(float centerX, float centerZ, Monolith[] forms)
    {
        CenterX = centerX;
        CenterZ = centerZ;
        Forms = forms;
        MinX = MinZ = int.MaxValue;
        MaxX = MaxZ = int.MinValue;
        foreach (var form in forms)
        {
            var (a, b, c, d) = form.Box;
            MinX = Math.Min(MinX, a);
            MinZ = Math.Min(MinZ, b);
            MaxX = Math.Max(MaxX, c);
            MaxZ = Math.Max(MaxZ, d);
        }
    }

    /// <summary>The group's inclusive world box.</summary>
    internal (int MinX, int MinZ, int MaxX, int MaxZ) Box => (MinX, MinZ, MaxX, MaxZ);

    /// <summary>Whether the group's box meets the inclusive world box.</summary>
    internal bool Meets(int minX, int minZ, int maxX, int maxZ) =>
        MaxX >= minX && MinX <= maxX && MaxZ >= minZ && MinZ <= maxZ;

    /// <summary>The solid cells of every monolith of the group in column (x, z), as a band mask over
    /// <paramref name="bandBase"/>.</summary>
    internal UInt128 Bits(int x, int z, int bandBase)
    {
        var bits = UInt128.Zero;
        foreach (var form in Forms) bits |= form.Bits(x, z, bandBase);
        return bits;
    }
}
