using System;
using static VoxelEngine.WorldGen.Sky.Wonders.Platforms.PlatformBlocks;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms;

/// <summary>The platforms of brick and tile, on chains: the walled terrace with its flower beds and the round dais with a fire.</summary>
internal static class StonePlatforms
{
    /// <summary>A tiled floor in a border of bricks over a stepped keel, a low wall with piers and lanterns round it, and in the
    /// middle a low table with mats or a stone lantern.</summary>
    internal static void Terrace(PlatformKit kit)
    {
        int u1 = kit.Site.HalfU, v1 = kit.Site.HalfV;
        for (var u = -u1; u <= u1; u++)
        for (var v = -v1; v <= v1; v++)
        {
            int toEdge = Math.Min(u1 - Math.Abs(u), v1 - Math.Abs(v));
            kit.Put(u, 0, v, Paving(kit, u, v, toEdge == 0));
            if (toEdge >= 1) kit.Put(u, -1, v, kit.RollAt(u, -1, v) < 0.2f ? Weathered : Bricks);
            if (toEdge >= 2) kit.Put(u, -2, v, Rough);
        }

        kit.Put(0, -3, 0, Lantern);
        foreach (var u in (int[])[-u1, u1])
        foreach (var v in (int[])[-v1, v1])
            kit.HangCorner(u, v, CarvedStone);

        // Piers in the middle of the sides: a chain on the longer ones, a lantern on the others
        foreach (var (u, v) in ((int, int)[])[(-u1, 0), (0, -v1), (0, v1)])
        {
            if (kit.IsLane(u, v)) continue;
            kit.Put(u, 1, v, Bricks);
            if (Math.Max(u1, v1) < 4 || u != 0 || !kit.HangFromRock(u, v, 2)) kit.Put(u, 2, v, Lantern, Standing);
        }

        PlatformGoods.Rail(kit, -u1, u1, -v1, v1, BrickWall);

        foreach (var side in (int[])[-1, 1])
        {
            PlatformGoods.FlowerBed(kit, -u1 + 1, side * (v1 - 1), Bricks);
            PlatformGoods.FlowerBed(kit, -u1 + 1, side * (v1 - 2), Bricks);
            if (u1 > 3) PlatformGoods.FlowerBed(kit, -u1 + 2, side * (v1 - 1), Bricks);
        }

        if (kit.Roll(2) < 0.5f) Table(kit, 0, 0, kit.Roll(3) < 0.5f ? TeaTable : LowTable);
        else
        {
            kit.Put(0, 1, 0, BrickWall);
            kit.Put(0, 2, 0, CarvedStone);
            kit.Put(0, 3, 0, Lantern, Standing);
        }

        PlatformGoods.Chest(kit, HomeChest);
        if (kit.Roll(4) < 0.6f) PlatformGoods.Bench(kit, BrickStairs);
        PlatformGoods.Stow(kit, 1 + (int)(kit.Roll(5) * 3f));
    }

    /// <summary>A round floor drawn in to a point under its middle like a hanging lamp, a fire on a carved stone over it and
    /// seats turned to it.</summary>
    internal static void Dais(PlatformKit kit)
    {
        var half = kit.Site.HalfU;
        var radius = half + 0.4f;
        for (var u = -half; u <= half; u++)
        for (var v = -half; v <= half; v++)
        {
            var away = MathF.Sqrt(u * u + v * v);
            if (away > radius) continue;
            kit.Put(u, 0, v, away > radius - 1f ? Paving(kit, u, v, true) : (int)MathF.Round(away) == half - 2 ? CarvedStone : Paving(kit, u, v, false));
            if (away <= radius - 1.2f) kit.Put(u, -1, v, Bricks);
            if (away <= radius - 2.4f) kit.Put(u, -2, v, Rough);
        }

        kit.Put(0, -3, 0, CarvedStone);
        kit.Put(0, -4, 0, Lantern);
        kit.Put(0, 1, 0, Brazier);

        // Chains at the diagonals and the sides, on piers
        var diagonal = (int)(radius * 0.72f);
        foreach (var (u, v) in ((int, int)[])[(diagonal, diagonal), (diagonal, -diagonal), (-diagonal, diagonal), (-diagonal, -diagonal)])
            kit.HangCorner(u, v, CarvedStone);
        if (half >= 4) kit.HangCorner(-half, 0, CarvedStone);

        for (var u = -half; u <= half; u++)
        for (var v = -half; v <= half; v++)
        {
            var away = MathF.Sqrt(u * u + v * v);
            if (away > radius || away <= radius - 1f || kit.IsLane(u, v)) continue;
            if (kit.RollAt(u, 1, v) >= HangingPlatformConfig.RailGapShare) kit.Put(u, 1, v, BrickWall);
        }

        // Seats round the fire, but on the side the way comes in
        if (half >= 4)
        {
            kit.PutFacing(-2, 1, 0, BrickStairs, -1, 0);
            kit.PutFacing(0, 1, 2, BrickStairs, 0, 1);
            kit.PutFacing(0, 1, -2, BrickStairs, 0, -1);
        }

        // Room to walk round the fire
        kit.KeepLane(-1, -1, 1, 1);
        kit.KeepLane(1, 1, -1, -1);
        PlatformGoods.Chest(kit, HomeChest);
        PlatformGoods.Stow(kit, 1 + (int)(kit.Roll(5) * 3f));
    }

    /// <summary>A low table with a mat on each side of it that is free.</summary>
    internal static void Table(PlatformKit kit, int u, int v, ushort table)
    {
        if (kit.IsLane(u, v) || !kit.Put(u, 1, v, table)) return;
        foreach (var (du, dv) in ((int, int)[])[(-1, 0), (0, 1), (0, -1)])
            if (!kit.IsLane(u + du, v + dv)) kit.PutFacing(u + du, 1, v + dv, Mat, du, dv);
    }

    private static ushort Paving(PlatformKit kit, int u, int v, bool border)
    {
        var roll = kit.RollAt(u, 0, v, 1);
        if (roll < HangingPlatformConfig.WornShare) return Weathered;
        return border ? Bricks : Tiles;
    }
}
