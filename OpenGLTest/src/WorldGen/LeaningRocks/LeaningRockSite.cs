using System;

namespace VoxelEngine.WorldGen.LeaningRocks;

/// <summary>
/// One accepted site of the giant leaning rocks (<see cref="LeaningRockSites"/>): the large rock and, on most, a smaller one
/// beside it (<see cref="Rocks"/>, the large one first) with their joint inclusive world box. Immutable once built.
/// </summary>
internal sealed class LeaningRockSite
{
    internal readonly LeaningRock[] Rocks;
    internal readonly int MinX, MinZ, MaxX, MaxZ;

    internal LeaningRockSite(LeaningRock[] rocks)
    {
        Rocks = rocks;
        MinX = MinZ = int.MaxValue;
        MaxX = MaxZ = int.MinValue;
        foreach (var rock in rocks)
        {
            var (a, b, c, d) = rock.Box;
            MinX = Math.Min(MinX, a);
            MinZ = Math.Min(MinZ, b);
            MaxX = Math.Max(MaxX, c);
            MaxZ = Math.Max(MaxZ, d);
        }
    }

    /// <summary>Whether the site's box meets the inclusive world box.</summary>
    internal bool Meets(int minX, int minZ, int maxX, int maxZ) =>
        MaxX >= minX && MinX <= maxX && MaxZ >= minZ && MinZ <= maxZ;

    /// <summary>Whether column (x, z) lies within <paramref name="margin"/> blocks of a rock's plan.</summary>
    internal bool IsNear(int x, int z, float margin)
    {
        foreach (var rock in Rocks)
            if (rock.IsNear(x + 0.5f, z + 0.5f, margin)) return true;
        return false;
    }

    /// <summary>The solid cells of the site's rocks in column (x, z), as a band mask over <paramref name="bandBase"/>.</summary>
    internal UInt128 Bits(int x, int z, int bandBase)
    {
        var bits = UInt128.Zero;
        foreach (var rock in Rocks) bits |= rock.Bits(x, z, bandBase);
        return bits;
    }
}
