using System;
using System.Collections.Generic;
using static VoxelEngine.WorldGen.Sky.Wonders.Platforms.PlatformBlocks;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms.Terrace;

/// <summary>
/// The main deck of a waystone terrace (<see cref="HangingStyle.WaystoneTerrace"/>): boards in a frame of timbers, its corners cut, on
/// two layers of beams that run from post to post, each post hung from the rock by a strand of its own. A gate of two posts and a
/// lintel opens on a balcony over the open sky, the shrine (<see cref="TerraceShrine"/>) stands behind it, and stairs and bridges lead
/// off to the smaller decks (<see cref="TerraceWings"/>).
/// </summary>
internal static class TerraceDeck
{
    /// <summary>How far the balcony stands out past the deck.</summary>
    internal const int Balcony = 2;

    /// <summary>The rows of air it wants over its floor away from the shrine: the gate and the cap on it.</summary>
    internal const int Rows = 7;

    // The posts beside the balcony, the back and the links stand this far from the middle of their side
    private const int PostAside = 3;
    private const int BalconyHalf = PostAside - 1;
    private const int LintelRow = 5;

    /// <summary>The cells a post stands in: the four cut corners and two on every side.</summary>
    internal static IEnumerable<(int U, int V)> Posts(HangingSite site)
    {
        foreach (var su in (int[])[-1, 1])
        foreach (var sv in (int[])[-1, 1])
        {
            yield return (su * (site.HalfU - 1), sv * (site.HalfV - 1));
            yield return (su * site.HalfU, sv * PostAside);
            yield return (su * PostAside, sv * site.HalfV);
        }
    }

    internal static void Build(PlatformKit kit)
    {
        KeepLanes(kit);
        TerraceShrine.Build(kit);
        Gate(kit);
        foreach (var (u, v) in Posts(kit.Site)) Post(kit, u, v);
        Furnish(kit);
        Floor(kit);
        Beams(kit);
        BuildBalcony(kit);
        TerraceWings.Build(kit);
    }

    // The way in, the balcony and every link are walked onto three abreast or more
    private static void KeepLanes(PlatformKit kit)
    {
        var site = kit.Site;
        // Down a shaft the way ends on the deck, and the rail behind it stays shut
        var way = site.ByRim ? site.HalfU : site.HalfU - 1;
        for (var side = -1; side <= 1; side++) kit.KeepLane(site.HalfU - 2, site.WayV + side, way, site.WayV + side);
        for (var v = -BalconyHalf; v <= BalconyHalf; v++) kit.KeepLane(site.HalfU - 2, v, site.HalfU, v);
        foreach (var wing in site.Wings)
            for (var b = -TerraceWing.LaneHalf; b <= TerraceWing.LaneHalf; b++)
            {
                var (u0, v0) = wing.At(-1, b);
                var (u1, v1) = wing.At(0, b);
                kit.KeepLane(u0, v0, u1, v1);
            }
    }

    private static bool IsDeck(HangingSite site, int u, int v)
    {
        int inU = site.HalfU - Math.Abs(u), inV = site.HalfV - Math.Abs(v);
        return inU >= 0 && inV >= 0 && inU + inV >= 2;
    }

    // Two posts and a lintel under a cap of slates, lanterns in it
    private static void Gate(PlatformKit kit)
    {
        var u = kit.Site.HalfU;
        foreach (var side in (int[])[-PostAside, PostAside])
        {
            kit.Put(u, LintelRow - 1, side, Beam);
            kit.HangFromRock(u, side, LintelRow + 1);
        }

        for (var v = -PostAside - 1; v <= PostAside + 1; v++)
        {
            kit.Put(u, LintelRow, v, Beam, kit.AlongV);
            kit.Put(u, LintelRow + 1, v, RoofSlab);
        }

        kit.Put(u, LintelRow - 1, -1, Lantern);
        kit.Put(u, LintelRow - 1, 1, Lantern);
    }

    // From under both layers of beams up through the deck to its strand
    private static void Post(PlatformKit kit, int u, int v)
    {
        for (var row = -3; row <= 3; row++) kit.Put(u, row, v, Beam);
        kit.HangFromRock(u, v, 4);
        if (kit.RollAt(u, -4, v) < 0.5f) kit.Put(u, -4, v, Lantern);
    }

    // A laid table on the side the way does not take, beds or stores in the corners at the back
    private static void Furnish(PlatformKit kit)
    {
        var site = kit.Site;
        TerraceWings.Table(kit, site.HalfU - 3, 1, -site.WayV, kit.Roll(32) < 0.5f ? TeaTable : LowTable);
        var planted = kit.Roll(33) < 0.5f ? -1 : 1;
        int backU = -site.HalfU + 1, backV = site.HalfV - 2;
        PlatformGoods.FlowerBed(kit, backU, planted * backV, Planks);
        PlatformGoods.FlowerBed(kit, backU + 1, planted * backV, Planks);
        PlatformGoods.FlowerBed(kit, backU, planted * (backV - 1), Planks);
        if (kit.Roll(34) < 0.5f)
        {
            PlatformGoods.FlowerBed(kit, backU, -planted * backV, Planks);
            PlatformGoods.FlowerBed(kit, backU + 1, -planted * backV, Planks);
        }
        else
        {
            PlatformGoods.PutStore(kit, backU, 1, -planted * backV, Provisions);
            PlatformGoods.PutStore(kit, backU + 1, 1, -planted * backV, Urn);
        }
    }

    // Boards in a frame, a few worn to half their height where nothing stands on them; the rail on the frame
    private static void Floor(PlatformKit kit)
    {
        var site = kit.Site;
        for (var u = -site.HalfU; u <= site.HalfU; u++)
        for (var v = -site.HalfV; v <= site.HalfV; v++)
        {
            if (!IsDeck(site, u, v)) continue;
            var onU = !IsDeck(site, u + 1, v) || !IsDeck(site, u - 1, v);
            if (onU || !IsDeck(site, u, v + 1) || !IsDeck(site, u, v - 1))
            {
                kit.Put(u, 0, v, Beam, onU ? kit.AlongV : kit.AlongU);
                if (!kit.IsLane(u, v)) kit.Put(u, 1, v, Fence);
                continue;
            }

            var worn = kit.IsOpen(u, 1, v) && !kit.IsLane(u, v) && kit.RollAt(u, 0, v, 1) < HangingPlatformConfig.WornShare;
            kit.Put(u, 0, v, worn ? PlankSlab : Planks);
        }
    }

    // One layer from the back to the open side, one across under it, their ends out past the floor
    private static void Beams(PlatformKit kit)
    {
        var site = kit.Site;
        foreach (var v in (int[])[-site.HalfV + 1, -PostAside, 0, PostAside, site.HalfV - 1])
            for (var u = -site.HalfU - 1; u <= site.HalfU + 1; u++) kit.Put(u, -1, v, Beam, kit.AlongU);
        foreach (var u in (int[])[-site.HalfU + 1, -PostAside, PostAside, site.HalfU - 1])
            for (var v = -site.HalfV - 1; v <= site.HalfV + 1; v++) kit.Put(u, -2, v, Beam, kit.AlongV);
    }

    private static void BuildBalcony(PlatformKit kit)
    {
        int first = kit.Site.HalfU + 1, last = kit.Site.HalfU + Balcony;
        foreach (var side in (int[])[-BalconyHalf, BalconyHalf])
        {
            kit.Put(last, 1, side, Beam);
            kit.Put(last, 2, side, Lantern, Standing);
            for (var u = first - 3; u <= last; u++) kit.Put(u, -1, side, Beam, kit.AlongU);
        }

        for (var v = -BalconyHalf; v <= BalconyHalf; v++)
        for (var u = first; u <= last; u++)
        {
            var edge = u == last || Math.Abs(v) == BalconyHalf;
            kit.Put(u, 0, v, edge ? Beam : Planks, edge ? u == last ? kit.AlongV : kit.AlongU : (byte)0);
            if (edge) kit.Put(u, 1, v, Fence);
        }
    }
}
