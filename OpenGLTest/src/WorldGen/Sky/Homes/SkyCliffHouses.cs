using System;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Sky.Homes;

/// <summary>
/// Where a cliff house can hang: a rim whose top holds the landing, rock behind the whole back wall and down the shaft, and
/// nothing but air under and in front of the room. The template's north rows lie on the island, the rest over the drop.
/// </summary>
internal static class SkyCliffHouses
{
    // Rows and columns of the template the land is asked about
    private const int LandingFirstX = 4, LandingLastX = 12, LandingRows = 4;
    private const int RoomFirstX = 3, RoomLastX = 13, BackRow = 4, DropRow = 7;
    private const int RoomFloorLayer = 8;

    /// <summary>Hangs a cliff house on the rim met by walking from (<paramref name="x"/>, <paramref name="z"/>) the way
    /// <paramref name="turns"/> turns the template's south.</summary>
    internal static bool TryHang(SkyHomeBuilder site, int turns, int x, int z, int most)
    {
        var land = site.Land;
        var (dx, dz) = SkyHomeBuilder.OutOf(turns);
        if (!land.TryTop(x, z, out var top)) return false;
        for (var i = 0; i < most; i++)
        {
            if (!land.TryTop(x + dx, z + dz, out var next) || next < top - 6) return TryAt(site, turns, x, z);
            (x, z, top) = (x + dx, z + dz, next);
        }

        return false;
    }

    // The rim column is the template's back row
    private static bool TryAt(SkyHomeBuilder site, int turns, int rimX, int rimZ)
    {
        var template = SkyHomeTemplates.CliffHouse;
        var land = site.Land;
        var (dx, dz) = SkyHomeBuilder.OutOf(turns);
        var half = template.Half;
        int x = rimX + dx * (half - BackRow), z = rimZ + dz * (half - BackRow);
        // Template column (lx, lz) in the world: across the way out and along it
        (int X, int Z) At(int lx, int lz) => (x + dz * (lx - half) + dx * (lz - half), z - dx * (lx - half) + dz * (lz - half));

        int low = int.MaxValue, high = int.MinValue;
        for (var lx = LandingFirstX; lx <= LandingLastX; lx++)
        for (var lz = 0; lz < LandingRows; lz++)
        {
            var (cx, cz) = At(lx, lz);
            if (!land.TryTop(cx, cz, out var top)) return false;
            (low, high) = (Math.Min(low, top), Math.Max(high, top));
        }

        if (high - low > SkyHomeConfig.MaxPathCut) return false;
        var originY = high + 1 - template.GroundLayer;

        // Rock behind the back wall, nearly all of it
        int held = 0, asked = 0;
        for (var lx = RoomFirstX; lx <= RoomLastX; lx++)
        for (var ly = RoomFloorLayer; ly < template.GroundLayer - 2; ly++)
        {
            var (cx, cz) = At(lx, BackRow - 1);
            asked++;
            if (land.IsLand(cx, originY + ly, cz)) held++;
        }

        if (held < asked * SkyHomeConfig.CliffBackShare) return false;

        // Air from the drop row on, below, in and over the room
        for (var lx = 0; lx < template.Size; lx++)
        for (var lz = DropRow; lz < template.Size + 2; lz++)
        {
            var (cx, cz) = At(lx, lz);
            for (var ly = 0; ly <= template.Height; ly++)
                if (land.IsLand(cx, originY + ly, cz)) return false;
        }

        return site.TryAdd(new PlacedStructure(template, turns & 3, x, originY, z), originY, 1);
    }
}
