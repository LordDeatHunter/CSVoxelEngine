using System;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// The spiral stair down a garden's shaft, GL-free and pure: a two-wide ring of turf steps, one row each, winding down
/// round a root three blocks thick. It leaves a landing at the upper doorway and ends on one at the lower doorway, which
/// is on the same side: one turn for the short shaft, two for the deep one, so a step is never more than a row from its
/// neighbors.
/// </summary>
internal static class GardenStair
{
    // Half the landing's share of the circle, in degrees, on each side of the doorway
    private const float LandingHalf = 30f;
    // The deepest shaft one turn can climb a row at a time
    private const int OneTurnRows = 16;
    // The rows of open air over a shaft's upper landing
    private const int UpperRows = 8;

    /// <summary>The rows the stair goes down.</summary>
    internal static int DropOf(GardenSpace shaft) => shaft.Height - UpperRows;

    /// <summary>The cell at local (<paramref name="u"/>, <paramref name="y"/>, <paramref name="v"/>) inside the shaft whose
    /// doorways lie toward local (<paramref name="doorU"/>, 0): a step, the earth under it, the root, or open air.</summary>
    internal static int CellAt(GardenSite site, GardenSpace shaft, int doorU, int u, int y, int v)
    {
        var du = u - shaft.Box.CenterU;
        var dv = v - shaft.Box.CenterV;
        if (Math.Max(Math.Abs(du), Math.Abs(dv)) <= 1) return GardenPalette.UprightRoot;
        Span<int> surfaces = stackalloc int[4];
        var count = SurfacesAt(shaft, doorU, du, dv, surfaces);
        for (var i = 0; i < count; i++)
        {
            if (y == surfaces[i]) return GardenPalette.Turf;
            if (y == surfaces[i] - 1) return GardenWalls.At(site, u, y, v, leafy: false);
        }
        return y < surfaces[count - 1] ? GardenWalls.At(site, u, y, v, leafy: false) : StructureCell.Pack(BlockType.Air, 0);
    }

    /// <summary>The rows a body can stand on in the ring column (<paramref name="du"/>, <paramref name="dv"/>) off the
    /// shaft's middle, highest first, into <paramref name="into"/> (four at most); returns how many.</summary>
    internal static int SurfacesAt(GardenSpace shaft, int doorU, int du, int dv, Span<int> into)
    {
        var drop = DropOf(shaft);
        var top = shaft.FloorY + drop;
        var sweep = drop <= OneTurnRows ? 360f - 2f * LandingHalf : 720f - 2f * LandingHalf;
        // The angle from the far edge of the landing round, the doorway at 0
        var angle = MathF.Atan2(dv * doorU, du * doorU) * 180f / MathF.PI;
        var turned = (angle - LandingHalf + 720f) % 360f;
        var landing = turned >= 360f - 2f * LandingHalf;

        var count = 0;
        if (landing) into[count++] = top;
        for (var at = turned; at < sweep; at += 360f) into[count++] = top - 1 - (int)(at / sweep * drop);
        if (landing) into[count++] = shaft.FloorY;
        return count;
    }
}
