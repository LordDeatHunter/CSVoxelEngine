using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Structures.Citadels;

namespace VoxelEngine.WorldGen.Sky.Homes;

/// <summary>What the searches for a lone home and for a hamlet share: the islands of a cell, which of them may be built on,
/// what a finished site keeps clear of, and the gate before a bell pavilion.</summary>
internal static class SkyHomeSearch
{
    /// <summary>Every island of every height that reaches into the cell.</summary>
    internal static List<SkyIsland> IslandsIn(int x0, int z0, int size)
    {
        var islands = new List<SkyIsland>();
        SkyIslands.CollectIslands(x0, z0, x0 + size - 1, z0 + size - 1, islands);
        return islands;
    }

    /// <summary>A landmass, or an organic island of the size without a lake or an orchard.</summary>
    internal static bool IsUsable(in SkyIsland island, float minSize) =>
        island.IsLandmass || (island.Plan is { } plan && plan.Size >= minSize && plan.Rolled == SkyIslandFeature.None);

    /// <summary>A roll of the island's own.</summary>
    internal static ulong RollOf(in SkyIsland island) =>
        island.Plan?.Hash ?? SplitMix64.Hash((int)MathF.Floor(island.CenterX), (int)MathF.Floor(island.CenterZ), island.BaseY);

    /// <summary>Whether a finished site stays in its cell and clear of every ruin, waystone, citadel and Lost Garden.</summary>
    internal static bool IsFree(SkyHomeSite site, List<SkyIsland> islands, int x0, int z0, int size)
    {
        if (site.MinX < x0 || site.MinZ < z0 || site.MaxX >= x0 + size || site.MaxZ >= z0 + size) return false;
        const int gap = SkyHomeConfig.Clearance;
        int minX = site.MinX - gap, minY = site.MinY - gap, minZ = site.MinZ - gap;
        int maxX = site.MaxX + gap, maxY = site.MaxY + gap, maxZ = site.MaxZ + gap;
        if (GardenPlacement.Meets(minX, minY, minZ, maxX, maxY, maxZ) || SkyCitadels.Meets(minX, minY, minZ, maxX, maxY, maxZ)) return false;
        foreach (var island in islands)
        {
            if (island.CenterX + island.Radius < minX || island.CenterX - island.Radius > maxX
                                                      || island.CenterZ + island.Radius < minZ || island.CenterZ - island.Radius > maxZ)
                continue;
            if (RuinPlacement.TryFindSkySite(island, out var template, out var turns, out var x, out var z, out var top)
                && Meets(new PlacedStructure(template, turns, x, top + 1 - template.GroundLayer, z)))
                return false;
            if (WaystonePlacement.TryFindSky(island, out _, out var waystone) && Meets(waystone)) return false;
        }

        return true;

        bool Meets(in PlacedStructure b) => b.MinX <= maxX && b.MaxX >= minX && b.MinZ <= maxZ && b.MaxZ >= minZ
                                            && b.OriginY <= maxY && b.OriginY + b.Template.Height >= minY;
    }

    /// <summary>Stands a gate some way out from the pavilion's steps and lays the path between the two.</summary>
    internal static bool TryGateBefore(SkyHomeBuilder site, in PlacedStructure pavilion, ulong roll)
    {
        var gate = SkyHomeTemplates.Gate;
        var (dx, dz) = SkyHomeBuilder.OutOf(pavilion.Turns);
        for (var i = 0; i < 8; i++)
        {
            var ahead = pavilion.Template.Half + gate.Half + 6 + (int)(SplitMix64.Unit(roll, 20 + 2 * i) * 9f);
            var aside = (int)(SplitMix64.Unit(roll, 21 + 2 * i) * 11f) - 5;
            if (!site.TryStand(gate, pavilion.Turns, pavilion.X + dx * ahead + dz * aside, pavilion.Z + dz * ahead + dx * aside)) continue;
            if (TryJoin(site, pavilion, site.Buildings[^1], roll)) return true;
            site.RemoveLast();
        }

        return false;
    }

    /// <summary>Lays the path from a building's way in to the back of the gate before it.</summary>
    internal static bool TryJoin(SkyHomeBuilder site, in PlacedStructure from, in PlacedStructure gate, ulong roll) =>
        site.TryWalkBetween(SkyHomeBuilder.EntranceOf(from), SkyHomeBuilder.OutOf(from.Turns), from.GroundY - 1,
            SkyHomeBuilder.EntranceOf(gate, back: true), gate.GroundY - 1, 2 + (int)(SplitMix64.Unit(roll, 40) * 6f));
}
