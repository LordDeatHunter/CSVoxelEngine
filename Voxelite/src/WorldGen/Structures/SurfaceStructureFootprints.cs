using System;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Structures.Dungeons;

namespace VoxelEngine.WorldGen.Structures;

/// <summary>
/// The footprints of the surface structures stamped after the trees, whose cells overwrite whatever stands there: the
/// surface ruins (<see cref="RuinPlacement.StampSurface"/>), the battle towers (<see cref="TowerPlacement"/>), and the
/// waystones beside a ruin, beside a tower and at the spawn (<see cref="WaystonePlacement.StampSurface"/>), and the buried
/// dungeons' ways in (<see cref="DungeonPlacement"/>: a shaft's entrance, an adit's tunnel) and the
/// headframes of the shafts into outposts (<see cref="OutpostShafts"/>). A tree a
/// footprint meets would be cut, its crown or trunk top left hanging, so a Dynamic tree roots nowhere near one
/// (<see cref="Trees.TreeFooting"/>). Every placement it reads is a pure function of (cell, seed) and none reads a tree,
/// so asking from the tree placement cannot recurse.
/// </summary>
internal static class SurfaceStructureFootprints
{
    /// <summary>Whether any of those footprints, an igloo's (<see cref="Igloos.IglooSites"/>) or a shipwreck's
    /// (<see cref="Coast.Wrecks.ShipwreckSites"/>) overlaps the box
    /// [minX, maxX] x [minZ, maxZ].</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ) =>
        MeetsOthers(minX, minZ, maxX, maxZ) || Igloos.IglooSites.Meets(minX, minZ, maxX, maxZ)
        || Coast.Wrecks.ShipwreckSites.Meets(minX, minZ, maxX, maxZ);

    /// <summary><see cref="Meets"/> without the igloos and the shipwrecks, which ask it for their own sites: each stands clear of
    /// every other surface structure, and none of those reads one (an igloo and a wreck never share a biome).</summary>
    internal static bool MeetsOthers(int minX, int minZ, int maxX, int maxZ) =>
        WaystonePlacement.SpawnIntersects(minX, minZ, maxX, maxZ)
        || WorldGenerationConfig.TowersEnabled && TowerPlacement.Meets(minX, minZ, maxX, maxZ)
        || RuinsMeet(minX, minZ, maxX, maxZ)
        || WaystonesEnabled && TowerWaystonesMeet(minX, minZ, maxX, maxZ)
        || WorldFeatureConfig.DungeonsEnabled && DungeonWaysInMeet(minX, minZ, maxX, maxZ)
        || WorldFeatureConfig.DungeonsEnabled && OutpostShafts.EntranceMeets(minX, minZ, maxX, maxZ);

    // The ruin cells whose ruin or satellite waystone can reach the box: a satellite stands farther from its ruin's cell than
    // the ruin itself, so the wider waystone reach bounds both
    private static bool RuinsMeet(int minX, int minZ, int maxX, int maxZ)
    {
        if (!WorldFeatureConfig.RuinsEnabled || StructureRegistry.Of(StructureKind.Surface).Count == 0) return false;
        var reach = WaystonePlacement.CellReach;
        var shift = WorldFeatureConfig.RuinCellShift;
        for (var cellX = (minX - reach) >> shift; cellX <= (maxX + reach) >> shift; cellX++)
        for (var cellZ = (minZ - reach) >> shift; cellZ <= (maxZ + reach) >> shift; cellZ++)
        {
            if (!RuinPlacement.TryRollRuin(StructureKind.Surface, cellX, cellZ, 0, out var hash, out var x, out var z)) continue;
            if (Near(x, z, RuinPlacement.Reach, minX, minZ, maxX, maxZ)
                && RuinPlacement.TryFindSurfaceSite(x, z, hash, out var template, out var ground)
                && Overlaps(new PlacedStructure(template, RuinPlacement.TurnsOf(hash), x, ground + 1 - template.GroundLayer, z),
                    minX, minZ, maxX, maxZ))
                return true;
            if (WaystonesEnabled && Near(x, z, reach, minX, minZ, maxX, maxZ)
                && WaystonePlacement.TryFindSurface(cellX, cellZ, out _, out var waystone)
                && Overlaps(waystone, minX, minZ, maxX, maxZ))
                return true;
        }
        return false;
    }

    // TryFindTower finds none while towers are switched off
    private static bool TowerWaystonesMeet(int minX, int minZ, int maxX, int maxZ)
    {
        var reach = WaystonePlacement.TowerCellReach;
        for (var cellX = TowerPlacement.CellOf(minX - reach); cellX <= TowerPlacement.CellOf(maxX + reach); cellX++)
        for (var cellZ = TowerPlacement.CellOf(minZ - reach); cellZ <= TowerPlacement.CellOf(maxZ + reach); cellZ++)
            if (WaystonePlacement.TryFindTower(cellX, cellZ, out _, out var waystone) && Overlaps(waystone, minX, minZ, maxX, maxZ))
                return true;
        return false;
    }

    // A buried dungeon reaches the surface only through its way in: a shaft's entrance template, or an adit's tunnel out to
    // the open ground of a slope
    private static bool DungeonWaysInMeet(int minX, int minZ, int maxX, int maxZ)
    {
        var margin = Math.Max(maxX - minX, maxZ - minZ) / 2 + 1;
        foreach (var site in DungeonPlacement.SitesNear((minX + maxX) / 2, (minZ + maxZ) / 2, margin))
        {
            if (site.Shaft is { } shaft)
            {
                var half = shaft.Access.Entrance.Half;
                if (shaft.X + half >= minX && shaft.X - half <= maxX && shaft.Z + half >= minZ && shaft.Z - half <= maxZ)
                    return true;
            }
            if (site.Tunnel is { } t && t.MinX <= maxX && t.MaxX >= minX && t.MinZ <= maxZ && t.MaxZ >= minZ)
                return true;
        }
        return false;
    }

    private static readonly bool WaystonesEnabled = WorldFeatureConfig.RuinsEnabled && WorldFeatureConfig.WaystonesEnabled;

    private static bool Near(int x, int z, int reach, int minX, int minZ, int maxX, int maxZ) =>
        x + reach >= minX && x - reach <= maxX && z + reach >= minZ && z - reach <= maxZ;

    private static bool Overlaps(PlacedStructure s, int minX, int minZ, int maxX, int maxZ) =>
        s.MinX <= maxX && s.MaxX >= minX && s.MinZ <= maxZ && s.MaxZ >= minZ;
}
