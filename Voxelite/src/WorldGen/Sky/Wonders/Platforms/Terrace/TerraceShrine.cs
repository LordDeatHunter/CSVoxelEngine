using System;
using static VoxelEngine.WorldGen.Sky.Wonders.Platforms.PlatformBlocks;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms.Terrace;

/// <summary>
/// The shrine of a waystone terrace: an open timber frame on a stone base with a stair on every side, slate roofs with
/// upturned eaves over it and the waystone in its middle. It is either tall, a plaster and paper lantern room rising out of a skirt of
/// slates to a second roof, or broad, plaster wings at its corner posts under one wide roof. Nothing stands in the cells round the
/// waystone, so whoever travels there lands on the base.
/// </summary>
internal static class TerraceShrine
{
    /// <summary>The rows of air it wants over the main deck.</summary>
    internal const int Rows = 12;

    /// <summary>The row of the waystone's lower half, on the base.</summary>
    internal const int StoneRow = 2;

    // It stands a step back from the middle, so the floor before it is the wider one
    private const int MiddleU = -1;

    // The farthest its eaves reach from its middle
    private const int Reach = 4;

    private static readonly (int U, int V)[] Sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>Whether the terrace rolled from <paramref name="hash"/> has the broad one.</summary>
    internal static bool IsBroad(ulong hash) => SplitMix64.Unit(hash, 40) < 0.45f;

    /// <summary>Whether its roof reaches over the cell.</summary>
    internal static bool IsUnderRoof(int u, int v) => Math.Abs(u - MiddleU) <= Reach && Math.Abs(v) <= Reach;

    /// <summary>The world cell of the waystone's lower half.</summary>
    internal static (int X, int Y, int Z) StoneOf(HangingSite site) => CellOf(site, MiddleU);

    /// <summary>The cell of a visitor's feet, on the base before the waystone.</summary>
    internal static (int X, int Y, int Z) LandingOf(HangingSite site) => CellOf(site, MiddleU + 1);

    private static (int X, int Y, int Z) CellOf(HangingSite site, int u)
    {
        var (x, z) = site.Column(u, 0);
        return (x, site.Y + StoneRow, z);
    }

    internal static void Build(PlatformKit kit)
    {
        var broad = IsBroad(kit.Site.Hash);
        var half = broad ? 3 : 2;
        kit.Put(MiddleU, StoneRow, 0, Waystone);
        kit.Put(MiddleU, StoneRow + 1, 0, WaystoneUpper);
        Base(kit, half + 1);
        foreach (var u in (int[])[-half, half])
        foreach (var v in (int[])[-half, half])
            for (var row = 2; row <= 4; row++) kit.Put(MiddleU + u, row, v, Beam);
        Ring(kit, half, 5);
        if (broad) Broad(kit, half);
        else Tall(kit, half);
        foreach (var (u, v) in Sides) kit.Put(MiddleU + 2 * u, 4, 2 * v, Lantern);
    }

    // One step up from the deck, tiled inside the posts
    private static void Base(PlatformKit kit, int half)
    {
        for (var u = -half; u <= half; u++)
        for (var v = -half; v <= half; v++)
        {
            int au = Math.Abs(u), av = Math.Abs(v);
            if (Math.Max(au, av) < half) kit.Put(MiddleU + u, 1, v, (u, v) == (0, 0) ? CarvedStone : Tiles);
            else if (Math.Min(au, av) > 1) kit.Put(MiddleU + u, 1, v, au == av ? CarvedStone : Bricks);
            else kit.PutFacing(MiddleU + u, 1, v, BrickStairs, au == half ? -Math.Sign(u) : 0, av == half ? -Math.Sign(v) : 0);
        }
    }

    // A square of timbers lying round the middle
    private static void Ring(PlatformKit kit, int half, int row)
    {
        for (var i = -half; i <= half; i++)
            foreach (var side in (int[])[-half, half])
            {
                kit.Put(MiddleU + side, row, i, Beam, kit.AlongV);
                kit.Put(MiddleU + i, row, side, Beam, kit.AlongU);
            }
    }

    private static void Tall(PlatformKit kit, int half)
    {
        const int foot = 7;
        PlatformRoof.Skirt(kit, MiddleU, 0, half, 6);
        Ring(kit, 1, 6);
        // The lantern room, two rows high or three, lit from inside under its own roof
        var top = foot + (kit.Roll(31) < 0.5f ? 1 : 2);
        for (var row = foot; row <= top; row++)
        {
            foreach (var u in (int[])[-1, 1])
            foreach (var v in (int[])[-1, 1])
                kit.Put(MiddleU + u, row, v, PlasterPost);
            foreach (var (u, v) in Sides) kit.Put(MiddleU + u, row, v, row == top ? Plaster : Screen);
        }

        PlatformRoof.Hip(kit, MiddleU, 0, 1, 1, top + 1);
        kit.Put(MiddleU, top, 0, Lantern);
    }

    private static void Broad(PlatformKit kit, int half)
    {
        // Ties over the middle for the lanterns to hang from
        for (var i = -half + 1; i < half; i++)
        {
            kit.Put(MiddleU + i, 5, 0, Beam, kit.AlongU);
            kit.Put(MiddleU, 5, i, Beam, kit.AlongV);
        }

        foreach (var side in (int[])[-half, half])
        foreach (var along in (int[])[-half + 1, half - 1])
            for (var row = 2; row <= 4; row++)
            {
                var wall = row == 2 ? PlasterCrossed : row == 3 ? Screen : Plaster;
                kit.Put(MiddleU + side, row, along, wall);
                kit.Put(MiddleU + along, row, side, wall);
            }

        PlatformRoof.Hip(kit, MiddleU, 0, half, half, 6);
    }
}
