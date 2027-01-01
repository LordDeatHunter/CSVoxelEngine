using System;
using static VoxelEngine.WorldGen.Sky.Wonders.Platforms.PlatformBlocks;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms;

/// <summary>
/// The way down to a platform. Over the rim: a jetty with a gallows, a rope through a hole in its boards, and a landing at the
/// floor's edge slung from the jetty by two more. Through the rock: a well head over a shaft, its rope running down onto the
/// floor. The rope can be climbed both ways.
/// </summary>
internal static class PlatformWay
{
    internal static void Build(PlatformKit kit)
    {
        if (kit.Site.ByRim) OverRim(kit);
        else DownShaft(kit);
    }

    private static void OverRim(PlatformKit kit)
    {
        var site = kit.Site;
        int way = site.WayU, lane = site.WayV, top = site.WayTop - site.Y;

        // The jetty's boards, let into the rim, with the hole the rope goes through
        for (var u = way - 4; u <= way + 1; u++)
        for (var v = -1; v <= 1; v++)
        {
            if ((u, v) == (way, 0)) continue;
            kit.Put(u, top, lane + v, Planks);
            if (v != 0) kit.Put(u, top - 1, lane + v, Beam, kit.AlongU);
        }

        // The gallows on timbers or on thin posts, some under a cap of slates
        var post = kit.Roll(1) < 0.5f ? Beam : Fence;
        var capped = kit.Roll(2) < 0.45f;
        foreach (var side in (int[])[-1, 1])
        {
            kit.Put(way - 1, top + 1, lane + side, Fence);
            kit.Put(way + 1, top + 1, lane + side, Fence);
            for (var row = 1; row <= 3; row++) kit.Put(way, top + row, lane + side, post);
        }

        kit.Put(way + 1, top + 1, lane, Fence);
        for (var v = -2; v <= 2; v++)
        {
            kit.Put(way, top + 4, lane + v, Beam, kit.AlongV);
            if (!capped) continue;
            kit.Put(way, top + 5, lane + v, RoofSlab);
            foreach (var side in (int[])[-1, 1]) kit.PutFacing(way + side, top + 4, lane + v, Eave, -side, 0);
        }

        var lit = kit.Roll(0) < 0.5f ? -2 : 2;
        kit.Put(way, top + 3, lane + lit, Lantern);

        // The landing, run in under the floor's edge and built of what the floor is
        var stone = kit.Site.Style is HangingStyle.Terrace or HangingStyle.Dais;
        var rail = stone ? BrickWall : Fence;
        for (var u = site.HalfU - 1; u <= way + 1; u++)
        for (var v = -1; v <= 1; v++)
        {
            kit.Put(u, 0, lane + v, stone ? v == 0 ? Tiles : Bricks : Planks);
            // Stone is drawn in under its middle like the floor's own keel, boards lie on two beams
            if (stone ? v == 0 : v != 0) kit.Put(u, -1, lane + v, stone ? Rough : Beam, stone ? (byte)0 : kit.AlongU);
        }

        for (var u = site.HalfU + 1; u <= way; u++)
            foreach (var side in (int[])[-1, 1])
                if (kit.RollAt(u, 1, lane + side) >= 2f * HangingPlatformConfig.RailGapShare) kit.Put(u, 1, lane + side, rail);
        kit.Put(way + 1, 1, lane, rail);
        foreach (var side in (int[])[-1, 1])
        {
            kit.Put(way + 1, 1, lane + side, stone ? CarvedStone : Beam);
            kit.Hang(way + 1, lane + side, top - 2, 2, kit.StrandBlock);
        }

        kit.Hang(way, lane, top + 3, 1, kit.StrandBlock);
    }

    private static void DownShaft(PlatformKit kit)
    {
        var site = kit.Site;
        int way = site.WayU, lane = site.WayV, top = site.WayTop - site.Y;
        var roofed = kit.Roll(1) < 0.55f;
        var curb = kit.StrandBlock == Chain ? BrickSlab : PlankSlab;
        for (var u = -1; u <= 1; u++)
        for (var v = -1; v <= 1; v++)
        {
            if ((u, v) == (0, 0) || kit.GroundAt(way + u, lane + v) is not { } ground) continue;
            for (var row = ground + 1; row <= top; row++) kit.Put(way + u, row, lane + v, Rough);
            var post = roofed ? u != 0 && v != 0 : u == 0;
            if (!post)
            {
                kit.Put(way + u, top + 1, lane + v, curb);
                continue;
            }

            for (var row = 1; row <= 3; row++) kit.Put(way + u, top + row, lane + v, Beam);
        }

        if (roofed)
        {
            for (var u = -1; u <= 1; u++)
            for (var v = -1; v <= 1; v++)
                kit.Put(way + u, top + 4, lane + v, Beam, v == 0 || u == 0 && v != 0 ? kit.AlongU : kit.AlongV);
            PlatformRoof.Hip(kit, way, lane, 1, 1, top + 5);
            kit.Put(way + 1, top + 3, lane, Lantern);
        }
        else
        {
            for (var v = -2; v <= 2; v++) kit.Put(way, top + 4, lane + v, Beam, kit.AlongV);
            kit.Put(way, top + 3, lane + (kit.Roll(0) < 0.5f ? -2 : 2), Lantern);
        }

        kit.Hang(way, lane, top + 3, 1, kit.StrandBlock);
    }
}
