using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Sky.Wonders.Platforms.Terrace;
using VoxelEngine.WorldGen.Trees.Shape;
using static VoxelEngine.WorldGen.Sky.Wonders.Platforms.PlatformBlocks;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms;

/// <summary>
/// The platforms the sky people hung under an island (<see cref="SkyIslandFeature.Platform"/>, and the one
/// <see cref="SkyIslandFeature.Terrace"/> of a large one), built from its finished land at
/// the places <see cref="HangingSiteSearch"/> found: the way down, the floor in one of the designs of
/// <see cref="HangingStyle"/>, the strands that hold it, and what was left on it. Pure.
/// </summary>
internal static class HangingPlatforms
{
    internal static SkyGrowth Grow(SkyIslandPlan plan)
    {
        if (plan.Body.Platforms is not { Length: > 0 } sites) return SkyGrowth.None;
        (int X, int Y, int Z)? landing = null;
        var cells = new List<TreeCell>();
        foreach (var site in sites)
        {
            var kit = new PlatformKit(plan, site, StrandOf(site));
            Build(kit);
            kit.TrimVines();
            cells.AddRange(kit.Cells);
            landing ??= LandingOn(kit);
        }

        return new SkyGrowth(cells, landing);
    }

    /// <summary>Whether a platform of <paramref name="island"/> keeps trees out of the cell.</summary>
    internal static bool KeepsClear(in SkyIsland island, int x, int y, int z)
    {
        if (island.Plan is not { } plan || !SkyIslandFeatures.HangsDecks(plan.Rolled) || plan.Body.Platforms is not { } sites) return false;
        foreach (var site in sites)
            if (site.KeepsClear(x, y, z)) return true;
        return false;
    }

    /// <summary>Whether any platform of the generated world comes within <paramref name="radius"/> of <paramref name="at"/> on
    /// every axis. Reads finished ones only.</summary>
    internal static bool IsNear(Vector3 at, float radius)
    {
        if (!SkyBiomes.OnSkyGround) return false;
        var (minX, minY, minZ) = (at - new Vector3(radius)).BlockCell();
        var (maxX, maxY, maxZ) = (at + new Vector3(radius)).BlockCell();
        var islands = new List<SkyIsland>();
        SkyIslands.CollectIslands(minX, minZ, maxX, maxZ, islands, minY, maxY);
        foreach (var island in islands)
            if (island.Plan is { } plan && SkyIslandFeatures.HangsDecks(plan.Rolled) && SkyGrowths.Built(plan).Meets(minX, minY, minZ, maxX, maxY, maxZ)) return true;
        return false;
    }

    /// <summary>Whether the cell lies in the room of a waystone terrace, where nothing hostile spawns.</summary>
    internal static bool IsOnTerrace(int x, int y, int z)
    {
        if (!SkyBiomes.OnSkyGround) return false;
        var buffer = new SkyIslandBuffer();
        Span<SkyIsland> islands = buffer;
        var count = SkyIslands.CollectIslands(x, z, x, z, islands, y, y);
        foreach (ref readonly var island in islands[..count])
            if (island.Plan?.Rolled == SkyIslandFeature.Terrace && KeepsClear(island, x, y, z)) return true;
        return false;
    }

    // Stone hangs on chains, wood on ropes and now and then on chains
    private static ushort StrandOf(HangingSite site) => site.Style is HangingStyle.Terrace or HangingStyle.Dais ? Chain
        : site.Style is not HangingStyle.Broken && SplitMix64.Unit(site.Hash, 19) < 0.22f ? Chain : Rope;

    private static void Build(PlatformKit kit)
    {
        KeepWay(kit);
        switch (kit.Site.Style)
        {
            case HangingStyle.PlankDeck: WoodenPlatforms.PlankDeck(kit); break;
            case HangingStyle.Mooring: WoodenPlatforms.Mooring(kit); break;
            case HangingStyle.Tiers: WoodenPlatforms.Tiers(kit); break;
            case HangingStyle.Broken: BrokenPlatform.Build(kit); break;
            case HangingStyle.Terrace: StonePlatforms.Terrace(kit); break;
            case HangingStyle.Dais: StonePlatforms.Dais(kit); break;
            case HangingStyle.TeaPavilion: RoofedPlatforms.TeaPavilion(kit); break;
            case HangingStyle.Hut: RoofedPlatforms.Hut(kit); break;
            case HangingStyle.WaystoneTerrace: TerraceDeck.Build(kit); break;
            default: WoodenPlatforms.Lookout(kit); break;
        }

        PlatformWay.Build(kit);
    }

    // The lane from the rope over the floor to its middle
    private static void KeepWay(PlatformKit kit)
    {
        var site = kit.Site;
        kit.KeepLane(site.WayU, site.WayV, InnerU(site), site.WayV);
        kit.KeepLane(InnerU(site), site.WayV, InnerU(site), 0);
        kit.KeepLane(InnerU(site), 0, site.Style is HangingStyle.Dais or HangingStyle.Terrace ? InnerU(site) : 0, 0);
    }

    // The column of the lane the visitor of /locate is put down on, two in from the floor's edge
    private static int InnerU(HangingSite site) => Math.Max(0, site.HalfU - 2);

    private static (int X, int Y, int Z)? LandingOn(PlatformKit kit)
    {
        var site = kit.Site;
        if (site.Style == HangingStyle.WaystoneTerrace) return TerraceShrine.LandingOf(site);
        var u = InnerU(site);
        for (var row = 1; row > -HangingSite.Under; row--)
        {
            if (!BlockType.IsSolid(kit.At(u, row - 1, site.WayV))) continue;
            var (x, z) = site.Column(u, site.WayV);
            return (x, site.Y + row, z);
        }

        return null;
    }
}
