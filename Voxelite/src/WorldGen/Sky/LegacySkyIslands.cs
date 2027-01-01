using System;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The ordinary islands of a Legacy world, frozen: a world made with them keeps every one where and what it was. One
/// hashed candidate per <see cref="SkyIslandConfig.IslandCellBlocks"/> cell and layer anywhere in the first band, accepted
/// where max(<see cref="SkyIslandConfig.IslandOpenSkyWeight"/>, its center's zone weight) beats a roll; in the open sky a
/// large island of one of several shapes (<see cref="SkyIslandShapes"/>), over and around a landmass a small crumb
/// (<see cref="RadiusOf"/>), of which <see cref="SkyIslandConfig.IslandCrumbLayers"/> more layers roll only round a landmass.
/// Each keeps <see cref="SkyIslandConfig.IslandGapBlocks"/> clear of its lower-hash neighbors unless one hangs clear over the
/// other, and hangs clear over or under every landmass plate beneath it (<see cref="SkyLandmasses.TryFindPlates"/>). Pure. A
/// Dynamic world's islands are the organic ones (<see cref="Islands.SkyIslandSites"/>).
/// </summary>
internal static class LegacySkyIslands
{
    /// <summary>Every island layer of a cell: the ordinary ones, then the crumb layers.</summary>
    internal const int Layers = SkyIslandConfig.IslandLayers + SkyIslandConfig.IslandCrumbLayers;

    private const int IslandSalt = 0x534B5949; // "SKYI"; each layer adds its index

    /// <summary>
    /// The island of cell (<paramref name="gx"/>, <paramref name="gz"/>) in one of the <see cref="Layers"/>, each an
    /// independent roll: false when it has no candidate (<see cref="TryGetCandidate"/>) or its candidate gives way to a
    /// crowding neighbor's (<see cref="YieldsToNeighbor"/>).
    /// </summary>
    internal static bool TryGetIsland(int gx, int gz, out SkyIsland island, int layer = 0) =>
        TryGetCandidate(gx, gz, layer, out var hash, out island) && !YieldsToNeighbor(gx, gz, layer, hash, island);

    /// <summary>
    /// The island a cell would hold with no neighbor to crowd it: false when the cell rolls none, the greater of the
    /// open-sky floor and its center's zone weight loses the roll, or it stands over a landmass's plates with no room left
    /// above or below them. Its base height is rolled so its whole body (top, top detail, underside, stalactites, vines and
    /// flora headroom) stays inside the band, and over a landmass's plates only from the heights that hang clear over their
    /// ceiling or under their floor.
    /// </summary>
    private static bool TryGetCandidate(int gx, int gz, int layer, out ulong hash, out SkyIsland island)
    {
        island = default;
        if (!TerrainSites.TryRoll(gx, gz, SkyIslandConfig.IslandCellBlocks, IslandSalt + layer, SkyIslandConfig.IslandChance,
                SkyIslandConfig.IslandSizeSkew, out hash, out var centerX, out var centerZ, out var size))
            return false;

        // Accepted when max(open-sky floor, zone weight) beats the roll; the zone is only asked above the floor. A
        // crumb layer's candidate stands only where a landmass's weight beats the roll
        var roll = SplitMix64.Unit(hash, 4);
        if (IsCrumbLayer(layer))
        {
            if (!SkyLandmasses.TryFindInfluence(centerX, centerZ, out _, out var landWeight) || landWeight <= roll) return false;
        }
        else if (roll >= SkyIslandConfig.IslandOpenSkyWeight
                 && SkyIslands.ZoneAt(centerX, centerZ).Weight * SkyIslandConfig.IslandZoneWeightShare <= roll) return false;

        var radius = RadiusOf(hash, centerX, centerZ, size, layer);
        var shape = SkyIslandShapes.Pick(radius, SplitMix64.Unit(hash, 7));
        SkyIslandShapes.Size(shape, radius, SplitMix64.Unit(hash, 9), SplitMix64.Unit(hash, 5), out var dome, out var depth);
        island = new SkyIsland(centerX, centerZ, radius, 0, dome, depth, Shape: shape, Variant: SplitMix64.Unit(hash, 8));

        // The base heights that keep the body in the band: with the base at 0, Floor and Ceiling are its reach
        var baseMin = SkyStoreys.Bottom(0) - island.Floor;
        var baseMax = SkyStoreys.Top(0) - island.Ceiling;
        var heightRoll = SplitMix64.Unit(hash, 6);
        if (!SkyLandmasses.TryFindPlates(centerX, centerZ, radius + SkyIslandConfig.IslandPlateGapBlocks, out var floor, out var ceiling))
        {
            island = island with { BaseY = baseMin + (int)(heightRoll * (baseMax - baseMin + 1)) };
            return true;
        }

        // Over a landmass: a height from the room under its plates' floor, then from the room over their ceiling
        var underMax = Math.Min(baseMax, floor - 1 - island.Ceiling);
        var overMin = Math.Max(baseMin, ceiling + 1 - island.Floor);
        var under = Math.Max(0, underMax - baseMin + 1);
        var over = Math.Max(0, baseMax - overMin + 1);
        if (under + over == 0) return false;

        var pick = (int)(heightRoll * (under + over));
        island = island with { BaseY = pick < under ? baseMin + pick : overMin + pick - under };
        return true;
    }

    /// <summary>
    /// The radius of the candidate rolled at (<paramref name="centerX"/>, <paramref name="centerZ"/>) with size
    /// <paramref name="size"/> (0..1): a large island in the open sky, and a crumb where a landmass's weight there beats a
    /// roll, so the crumbs gather over a landmass and thin out across its fringe; a crumb layer's candidate is always a
    /// crumb.
    /// </summary>
    private static float RadiusOf(ulong hash, float centerX, float centerZ, float size, int layer)
    {
        var crumb = IsCrumbLayer(layer)
                    || (SkyLandmasses.TryFindInfluence(centerX, centerZ, out _, out var weight)
                        && SplitMix64.Unit(hash, 10) < weight);
        return crumb
            ? MathUtils.Lerp(SkyIslandConfig.IslandMinRadius, SkyIslandConfig.IslandShapeMinRadius, size)
            : MathUtils.Lerp(SkyIslandConfig.IslandShapeMinRadius, SkyIslandConfig.IslandMaxRadius, size);
    }

    private static bool IsCrumbLayer(int layer) => layer >= SkyIslandConfig.IslandLayers;

    /// <summary>
    /// Whether the candidate <paramref name="island"/> gives way: true when another cell's candidate has a lower hash, a
    /// nominal disc closer than <see cref="SkyIslandConfig.IslandGapBlocks"/> and a reach in height
    /// (<see cref="SkyIsland.Floor"/>..<see cref="SkyIsland.Ceiling"/>) that meets this one's. Symmetric, so of two crowding
    /// candidates exactly one survives, and two survivors either keep the gap or hang clear of one another, flora headroom
    /// and vines included. The raw roll is asked first; the neighbor's own candidate only when its disc crowds.
    /// </summary>
    private static bool YieldsToNeighbor(int gx, int gz, int layer, ulong hash, in SkyIsland island)
    {
        var reach = island.Radius + SkyIslandConfig.IslandMaxRadius + SkyIslandConfig.IslandGapBlocks;
        TerrainSites.CellRange(island.CenterX, SkyIslandConfig.IslandCellBlocks, reach, out var minX, out var maxX);
        TerrainSites.CellRange(island.CenterZ, SkyIslandConfig.IslandCellBlocks, reach, out var minZ, out var maxZ);
        for (var ox = minX; ox <= maxX; ox++)
        for (var oz = minZ; oz <= maxZ; oz++)
        for (var otherLayer = 0; otherLayer < Layers; otherLayer++)
        {
            if (ox == gx && oz == gz && otherLayer == layer) continue;
            if (!TerrainSites.TryRoll(ox, oz, SkyIslandConfig.IslandCellBlocks, IslandSalt + otherLayer,
                    SkyIslandConfig.IslandChance, SkyIslandConfig.IslandSizeSkew, out var otherHash, out var otherX, out var otherZ,
                    out var otherSize))
                continue;
            if (otherHash >= hash) continue;

            // The widest the neighbor can be first: its real radius asks for the landmasses round it
            var dx = otherX - island.CenterX;
            var dz = otherZ - island.CenterZ;
            var d2 = dx * dx + dz * dz;
            if (d2 >= reach * reach) continue;

            var spacing = island.Radius + SkyIslandConfig.IslandGapBlocks + RadiusOf(otherHash, otherX, otherZ, otherSize, otherLayer);
            if (d2 >= spacing * spacing) continue;
            if (!TryGetCandidate(ox, oz, otherLayer, out _, out var other)) continue;
            if (other.Floor <= island.Ceiling && island.Floor <= other.Ceiling) return true;
        }

        return false;
    }

    /// <summary>Hands every island whose disc can reach the box to the sink, in cell order.</summary>
    internal static void Visit<TSink>(int minX, int minZ, int maxX, int maxZ, ref TSink sink)
        where TSink : ISkyIslandSink, allows ref struct
    {
        var reach = SkyIslandConfig.IslandMaxRadius;
        TerrainSites.CellRange(minX, SkyIslandConfig.IslandCellBlocks, reach, out var cellMinX, out _);
        TerrainSites.CellRange(maxX, SkyIslandConfig.IslandCellBlocks, reach, out _, out var cellMaxX);
        TerrainSites.CellRange(minZ, SkyIslandConfig.IslandCellBlocks, reach, out var cellMinZ, out _);
        TerrainSites.CellRange(maxZ, SkyIslandConfig.IslandCellBlocks, reach, out _, out var cellMaxZ);

        for (var gx = cellMinX; gx <= cellMaxX; gx++)
        for (var gz = cellMinZ; gz <= cellMaxZ; gz++)
        for (var layer = 0; layer < Layers; layer++)
        {
            if (!TryGetIsland(gx, gz, out var island, layer)) continue;
            if (island.CenterX + island.Radius < minX || island.CenterX - island.Radius > maxX + 1
                || island.CenterZ + island.Radius < minZ || island.CenterZ - island.Radius > maxZ + 1)
                continue;
            sink.Add(island);
        }
    }
}
