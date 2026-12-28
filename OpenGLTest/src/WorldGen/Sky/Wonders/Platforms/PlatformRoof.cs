using System;
using static VoxelEngine.WorldGen.Sky.Wonders.Platforms.PlatformBlocks;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms;

/// <summary>The hipped slate roof of the sky people's homes (as <c>tools/build-sky-homes.py</c> draws it), for a platform's hut or
/// a well head.</summary>
internal static class PlatformRoof
{
    /// <summary>A roof over the rectangle of half <paramref name="halfU"/> by <paramref name="halfV"/> round (u, v), its lowest
    /// stairs on <paramref name="row"/> and its upturned eaves one cell out and down, closed at the ridge by whole tiles.</summary>
    internal static void Hip(PlatformKit kit, int u, int v, int halfU, int halfV, int row)
    {
        Eaves(kit, u, v, halfU, halfV, row);
        while (halfU >= 1 && halfV >= 1)
        {
            Course(kit, u, v, halfU, halfV, row);
            (halfU, halfV, row) = (halfU - 1, halfV - 1, row + 1);
        }

        for (var du = -halfU; du <= halfU; du++)
        for (var dv = -halfV; dv <= halfV; dv++)
        {
            kit.Put(u + du, row - 1, v + dv, Roof);
            kit.Put(u + du, row, v + dv, RoofSlab);
        }
    }

    /// <summary>A skirt round something that goes on up through it: the eaves and the lowest course of <see cref="Hip"/>.</summary>
    internal static void Skirt(PlatformKit kit, int u, int v, int half, int row)
    {
        Eaves(kit, u, v, half, half, row);
        Course(kit, u, v, half, half, row);
    }

    private static void Eaves(PlatformKit kit, int u, int v, int halfU, int halfV, int row)
    {
        int outU = halfU + 1, outV = halfV + 1;
        Sides(kit, u, v, outU, outV, row - 1, Eave);
        // The corner piece's outer ends lie behind it and to its right as it faces
        foreach (var (su, sv) in ((int, int)[])[(1, 1), (1, -1), (-1, -1), (-1, 1)])
        {
            var (du, dv) = su == sv ? (0, -sv) : (-su, 0);
            kit.PutFacing(u + su * outU, row - 1, v + sv * outV, EaveCorner, du, dv);
        }
    }

    private static void Course(PlatformKit kit, int u, int v, int halfU, int halfV, int row)
    {
        Sides(kit, u, v, halfU, halfV, row, RoofStairs);
        foreach (var (su, sv) in ((int, int)[])[(1, 1), (1, -1), (-1, -1), (-1, 1)]) kit.Put(u + su * halfU, row, v + sv * halfV, RoofSlab);
    }

    // One ring of pieces rising inward, its corners left out
    private static void Sides(PlatformKit kit, int u, int v, int halfU, int halfV, int row, ushort piece)
    {
        foreach (var side in (int[])[-1, 1])
        {
            for (var dv = -halfV + 1; dv < halfV; dv++) kit.PutFacing(u + side * halfU, row, v + dv, piece, -side, 0);
            for (var du = -halfU + 1; du < halfU; du++) kit.PutFacing(u + du, row, v + side * halfV, piece, 0, -side);
        }
    }
}
