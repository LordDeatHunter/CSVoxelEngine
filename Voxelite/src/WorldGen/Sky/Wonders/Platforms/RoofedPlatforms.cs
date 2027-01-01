using System;
using static VoxelEngine.WorldGen.Sky.Wonders.Platforms.PlatformBlocks;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms;

/// <summary>The two platforms with a house on them: a deck with a five by five room under a hipped slate roof, open for tea or
/// walled to sleep in.</summary>
internal static class RoofedPlatforms
{
    // The house stands back from the way in; its posts lie this far from its middle
    private const int MiddleU = -1, Half = 2;

    /// <summary>Open on the side of the way in, a paper screen at its back, the table laid.</summary>
    internal static void TeaPavilion(PlatformKit kit)
    {
        Deck(kit);
        Frame(kit);
        for (var v = -Half + 1; v < Half; v++)
        for (var row = 1; row <= 3; row++)
            kit.Put(MiddleU - Half, row, v, row == 1 ? CarvedWood : Screen);
        for (var u = MiddleU - Half + 1; u < MiddleU + Half; u++)
            foreach (var side in (int[])[-Half, Half])
                kit.Put(u, 1, side, Fence);
        kit.Put(MiddleU, 5, 0, kit.Roll(2) < 0.3f ? Bell : Lantern);
        if (kit.Roll(8) < HangingPlatformConfig.ChestChance)
        {
            // No mat in front of it
            var side = kit.Roll(3) < 0.5f ? -1 : 1;
            kit.PutFacing(MiddleU - 1, 1, side, PlatformGoods.Better(kit, TeaChest), 1, 0);
            kit.KeepLane(MiddleU, side, MiddleU, side);
        }

        StonePlatforms.Table(kit, MiddleU, 0, TeaTable);
        Outside(kit);
    }

    /// <summary>Plaster and paper on three sides, a doorway to the way in, a bed on the floor.</summary>
    internal static void Hut(PlatformKit kit)
    {
        Deck(kit);
        Frame(kit);
        var side = kit.Roll(3) < 0.5f ? -1 : 1;
        for (var i = -Half + 1; i < Half; i++)
        for (var row = 1; row <= 3; row++)
        {
            var wall = row == 3 ? Plaster : i == 0 ? row == 2 ? Screen : PlasterPost : row == 1 ? PlasterCrossed : Plaster;
            kit.Put(MiddleU - Half, row, i, wall);
            kit.Put(MiddleU + i, row, -Half, wall);
            kit.Put(MiddleU + i, row, Half, wall);
            // The doorway is two high under a carved lintel
            if (i != 0) kit.Put(MiddleU + Half, row, i, row == 1 ? CarvedWood : row == 2 ? Screen : Plaster);
            else if (row == 3) kit.Put(MiddleU + Half, row, 0, CarvedWood);
        }

        kit.Put(MiddleU, 5, 0, Lantern);
        kit.PutFacing(MiddleU - 1, 1, -side, Pillow, 0, -side);
        kit.PutFacing(MiddleU - 1, 1, 0, Quilt, 0, -side);
        if (kit.Roll(8) < HangingPlatformConfig.ChestChance) kit.PutFacing(MiddleU - 1, 1, side, PlatformGoods.Better(kit, HomeChest), 1, 0);
        else
        {
            kit.Put(MiddleU - 1, 1, side, Urn);
            kit.Put(MiddleU, 1, side, kit.Roll(4) < 0.5f ? LowTable : Pot);
        }

        Outside(kit);
    }

    // Boards on a brick footing under the house, ropes at the corners and the middle of the back
    private static void Deck(PlatformKit kit)
    {
        int u1 = kit.Site.HalfU, v1 = kit.Site.HalfV;
        WoodenPlatforms.Boards(kit, -u1, u1, -v1, v1);
        for (var u = -Half; u <= Half; u++)
        for (var v = -Half; v <= Half; v++)
            kit.Put(MiddleU + u, -1, v, Math.Abs(u) == Half || Math.Abs(v) == Half ? Bricks : Rough);
        for (var u = -u1 - 1; u <= u1 + 1; u++)
            foreach (var v in (int[])[-v1, 0, v1])
                kit.Put(u, -1, v, Beam, kit.AlongU);
        foreach (var u in (int[])[-u1, u1])
            for (var v = -v1; v <= v1; v++)
                kit.Put(u, -1, v, Beam, kit.AlongV);
        kit.Put(MiddleU, -2, 0, Lantern);
        WoodenPlatforms.Corners(kit, -u1, u1, -v1, v1);
        kit.HangCorner(-u1, 0, Beam);
        PlatformGoods.Rail(kit, -u1, u1, -v1, v1, Fence);
        // The floor in front of the room and the way through its middle
        kit.KeepLane(MiddleU + Half + 1, 0, MiddleU + 1, 0);
    }

    // Posts, the plate on them and the roof
    private static void Frame(PlatformKit kit)
    {
        foreach (var u in (int[])[-Half, Half])
        foreach (var v in (int[])[-Half, Half])
            for (var row = 1; row <= 3; row++) kit.Put(MiddleU + u, row, v, Beam);
        for (var i = -Half; i <= Half; i++)
            foreach (var side in (int[])[-Half, Half])
            {
                kit.Put(MiddleU + side, 4, i, Beam, kit.AlongV);
                kit.Put(MiddleU + i, 4, side, Beam, kit.AlongU);
            }

        PlatformRoof.Hip(kit, MiddleU, 0, Half, Half, 5);
    }

    private static void Outside(PlatformKit kit)
    {
        if (kit.Roll(6) < 0.5f) PlatformGoods.Bench(kit, PlankStairs);
        PlatformGoods.Stow(kit, 2 + (int)(kit.Roll(5) * 4f));
    }
}
