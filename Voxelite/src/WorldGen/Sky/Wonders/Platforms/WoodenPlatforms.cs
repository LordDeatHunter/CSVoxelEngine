using System;
using static VoxelEngine.WorldGen.Sky.Wonders.Platforms.PlatformBlocks;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms;

/// <summary>The platforms of boards and beams: the railed deck, the mooring stage, the decks at different heights and the small
/// lookout. The broken one is <see cref="BrokenPlatform"/>.</summary>
internal static class WoodenPlatforms
{
    /// <summary>A railed deck slung at its corners, longer ones at the middle of their sides too, a lantern under its keel beam.</summary>
    internal static void PlankDeck(PlatformKit kit)
    {
        int u1 = kit.Site.HalfU, v1 = kit.Site.HalfV;
        Boards(kit, -u1, u1, -v1, v1);
        Joists(kit, -u1, u1, -v1, v1);
        kit.Put(0, -2, 0, Lantern);
        Corners(kit, -u1, u1, -v1, v1);
        if (v1 >= 4) kit.HangCorner(-u1, 0, Beam);
        PlatformGoods.Rail(kit, -u1, u1, -v1, v1, Fence);
        if (u1 * v1 >= 6) PlatformGoods.Chest(kit, HomeChest);
        if (kit.Roll(2) < 0.6f) PlatformGoods.Bench(kit, PlankStairs);
        if (kit.Roll(3) < 0.4f && u1 >= 3 && v1 >= 3)
        {
            // A box of earth in one corner
            var side = kit.Roll(4) < 0.5f ? -1 : 1;
            PlatformGoods.FlowerBed(kit, -u1 + 1, side * (v1 - 1), Planks);
            PlatformGoods.FlowerBed(kit, -u1 + 2, side * (v1 - 1), Planks);
        }

        PlatformGoods.Stow(kit, 1 + (int)(kit.Roll(5) * u1 * v1 * 0.4f));
    }

    /// <summary>A long stage along the rim, its outer side open between bollards, with a crane that still holds its load.</summary>
    internal static void Mooring(PlatformKit kit)
    {
        int u1 = kit.Site.HalfU, v1 = kit.Site.HalfV;
        Boards(kit, -u1, u1, -v1, v1);
        for (var v = -v1; v <= v1; v += v1 % 2 == 0 ? 2 : v1)
        for (var u = -u1 - 1; u <= u1 + 1; u++)
            kit.Put(u, -1, v, Beam, kit.AlongU);
        for (var v = -v1; v <= v1; v++) kit.Put(0, -1, v, Beam, kit.AlongV);
        Corners(kit, -u1, u1, -v1, v1);
        kit.HangCorner(-u1, 0, Beam);

        // The crane at the end away from the way in, its arm over the open side
        var end = kit.Site.WayV > 0 ? -1 : 1;
        var crane = end * (v1 - 1);
        if (!kit.IsLane(u1, crane))
        {
            for (var row = 1; row <= 3; row++) kit.Put(u1, row, crane, Beam);
            for (var u = u1 - 1; u <= u1 + 3; u++) kit.Put(u, 4, crane, Beam, kit.AlongU);
            var down = 2 + (int)(kit.Roll(6) * 5f);
            if (kit.At(u1 + 3, 4, crane) == Beam && kit.IsOpen(u1 + 3, 3 - down, crane) && kit.Hang(u1 + 3, crane, 3, 4 - down, Rope))
                PlatformGoods.PutStore(kit, u1 + 3, 3 - down, crane, kit.Roll(7) < 0.5f ? Crate : Provisions);
            kit.Put(u1 + 1, 3, crane, Lantern);
        }

        for (var v = -v1 + 2; v < v1; v += 3)
            if (!kit.IsLane(u1, v)) kit.Put(u1, 1, v, Beam);
        for (var v = -v1 + 1; v < v1; v++)
            if (kit.RollAt(-u1, 1, v) >= HangingPlatformConfig.RailGapShare) kit.Put(-u1, 1, v, Fence);
        PlatformGoods.Chest(kit, HomeChest);
        PlatformGoods.Stow(kit, 4 + (int)(kit.Roll(5) * 4f));
    }

    /// <summary>An upper deck, a lower one down a stair, and often a basket under that at the end of a rope.</summary>
    internal static void Tiers(PlatformKit kit)
    {
        const int drop = 3, basket = 8;
        var side = HangingMeasure.TiersSide(kit.Site.Hash);

        // The upper deck, where the way comes in: v runs from one before the stair's lane to three past it
        var (low, high) = Sorted(-side, 3 * side);
        Boards(kit, 2, 6, low, high);
        Joists(kit, 2, 6, low, high);
        Corners(kit, 2, 6, low, high);
        kit.KeepLane(2, 0, 4, 0);
        PlatformGoods.Rail(kit, 2, 6, low, high, Fence);
        kit.Put(4, -2, side, Lantern);

        // The stair on the lane both decks share
        for (var i = 0; i < drop; i++)
        {
            kit.PutFacing(1 - i, -i, 0, PlankStairs, 1, 0);
            kit.Put(1 - i, -i - 1, 0, Beam, kit.AlongU);
        }

        (low, high) = Sorted(side, -3 * side);
        Boards(kit, -6, -2, low, high, -drop);
        var hatch = kit.Roll(10) < 0.65f;
        var hatchV = -2 * side;
        if (hatch) kit.KeepLane(-5, hatchV, -5, hatchV);
        kit.KeepLane(-2, 0, -4, 0);
        Corners(kit, -6, -2, low, high, 1 - drop);
        PlatformGoods.Rail(kit, -6, -2, low, high, Fence, 1 - drop);
        if (hatch) Basket(kit, -5, hatchV, -drop, -basket);
        Joists(kit, -6, -2, low, high, -drop, hatch ? -5 : null, hatchV);
        PlatformGoods.Stow(kit, 1 + (int)(kit.Roll(5) * 3f), 1 - drop);
        PlatformGoods.Bench(kit, PlankStairs);
        PlatformGoods.Stow(kit, 2);
        if (!hatch) PlatformGoods.Chest(kit, HomeChest, row: 1 - drop);
    }

    // Three by three boards under a hole in the deck over them, on ropes from its beams, one more to climb down by from the rock
    private static void Basket(PlatformKit kit, int u, int v, int deck, int row)
    {
        if (!kit.HangFromRock(u, v, deck + 1)) return;
        kit.Put(u, deck, v, kit.StrandBlock, 0, over: true);
        kit.Hang(u, v, deck - 1, row + 1, kit.StrandBlock);
        for (var du = -1; du <= 1; du++)
        for (var dv = -1; dv <= 1; dv++)
        {
            kit.Put(u + du, row, v + dv, Planks);
            if (du == 0 || dv == 0) continue;
            kit.Put(u + du, deck - 1, v + dv, Beam);
            kit.Hang(u + du, v + dv, deck - 2, row + 1, kit.StrandBlock);
        }

        for (var du = -1; du <= 1; du++) kit.Put(u + du, row - 1, v, Beam, kit.AlongU);
        kit.Put(u, row - 2, v, Lantern);
        kit.PutFacing(u - 1, row + 1, v, PlatformGoods.Better(kit, HomeChest), 1, 0);
        kit.Put(u, row + 1, v + 1, kit.Roll(11) < 0.5f ? Pot : Urn);
    }

    /// <summary>The smallest: a basket with a rail, a lantern under it.</summary>
    internal static void Lookout(PlatformKit kit)
    {
        int u1 = kit.Site.HalfU, v1 = kit.Site.HalfV;
        Boards(kit, -u1, u1, -v1, v1);
        for (var v = -v1; v <= v1; v++) kit.Put(0, -1, v, Beam, kit.AlongV);
        kit.Put(0, -2, 0, Lantern);
        foreach (var u in (int[])[-u1, u1])
        foreach (var v in (int[])[-v1, v1])
            kit.HangFromRock(u, v, 1);
        PlatformGoods.Rail(kit, -u1, u1, -v1, v1, Fence);
        if (v1 > 1) PlatformGoods.Stow(kit, 1);
    }

    /// <summary>A floor of boards, a few of them sunk to half their height.</summary>
    internal static void Boards(PlatformKit kit, int u0, int u1, int v0, int v1, int row = 0)
    {
        for (var u = u0; u <= u1; u++)
        for (var v = v0; v <= v1; v++)
        {
            var edge = u == u0 || u == u1 || v == v0 || v == v1;
            var worn = !edge && !kit.IsLane(u, v) && kit.RollAt(u, row, v, 1) < HangingPlatformConfig.WornShare;
            kit.Put(u, row, v, worn ? PlankSlab : Planks);
        }
    }

    // Beams under the long sides and the middle, their ends out past the floor, and one across them; none under a hatch
    private static void Joists(PlatformKit kit, int u0, int u1, int v0, int v1, int row = 0, int? hatchU = null, int hatchV = 0)
    {
        var middle = (v0 + v1) / 2;
        for (var u = u0 - 1; u <= u1 + 1; u++)
            foreach (var v in (int[])[v0, middle, v1])
                if (u != hatchU || v != hatchV) kit.Put(u, row - 1, v, Beam, kit.AlongU);
        for (var v = v0; v <= v1; v++)
            if ((u0 + u1) / 2 != hatchU || v != hatchV) kit.Put((u0 + u1) / 2, row - 1, v, Beam, kit.AlongV);
    }

    /// <summary>A post at each corner with the strand it hangs by.</summary>
    internal static void Corners(PlatformKit kit, int u0, int u1, int v0, int v1, int row = 1)
    {
        foreach (var u in (int[])[u0, u1])
        foreach (var v in (int[])[v0, v1])
            kit.HangCorner(u, v, Beam, row);
    }

    private static (int Low, int High) Sorted(int a, int b) => (Math.Min(a, b), Math.Max(a, b));
}
