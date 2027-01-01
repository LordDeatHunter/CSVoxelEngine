using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Sky.Homes;

/// <summary>
/// The one home, or bell pavilion with its gate, of a cell of the sky (<see cref="SkyHomeConfig.HomeCellBlocks"/>), on
/// whichever island at whichever height has the room for it. A pure function of the cell and the seed.
/// </summary>
internal static class SkyLoneHomes
{
    private const int Salt = 0x484F4D45;

    /// <summary>The columns from the cell's edge a home's middle keeps.</summary>
    private const int Margin = 34;

    internal static SkyHomeSite? Build(int cellX, int cellZ)
    {
        const int size = SkyHomeConfig.HomeCellBlocks;
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        int x0 = cellX * size, z0 = cellZ * size;
        var islands = SkyHomeSearch.IslandsIn(x0, z0, size);
        return (FirstOf(SplitMix64.Unit(hash, 0)) is { } first ? Search(islands, hash, x0, z0, first) : null)
               ?? Search(islands, hash, x0, z0, TrySmallHome);
    }

    private delegate SkyHomeSite? Try(SkyHomeLand land, ulong roll, int x, int z);

    // What the cell looks for before it settles for a small home, or null
    private static Try? FirstOf(float roll)
    {
        if ((roll -= SkyHomeConfig.ShrineShare) < 0f) return TryShrine;
        if ((roll -= SkyHomeConfig.CliffShare) < 0f) return TryCliff;
        if ((roll -= SkyHomeConfig.HallShare) < 0f) return static (land, at, x, z) => TryHome(land, at, x, z, SkyHomeTemplates.Hall);
        return roll < SkyHomeConfig.LodgeShare ? static (land, at, x, z) => TryHome(land, at, x, z, SkyHomeTemplates.Lodge) : null;
    }

    // Asks the islands in a rolled order, each at a number of rolled spots, for the first site that stands
    private static SkyHomeSite? Search(List<SkyIsland> islands, ulong hash, int x0, int z0, Try attempt)
    {
        const int size = SkyHomeConfig.HomeCellBlocks;
        var order = islands.Where(i => SkyHomeSearch.IsUsable(i, SkyHomeConfig.MinIslandSize))
            .OrderBy(i => SplitMix64.Mix(SkyHomeSearch.RollOf(i) ^ hash)).Take(SkyHomeConfig.HomeIslandTries);
        foreach (var island in order)
        {
            var roll = SplitMix64.Mix(SkyHomeSearch.RollOf(island) + hash);
            var land = new SkyHomeLand(island, islands);
            var reach = (int)island.Radius;
            int minX = Math.Max(x0 + Margin, (int)island.CenterX - reach), maxX = Math.Min(x0 + size - Margin, (int)island.CenterX + reach);
            int minZ = Math.Max(z0 + Margin, (int)island.CenterZ - reach), maxZ = Math.Min(z0 + size - Margin, (int)island.CenterZ + reach);
            if (minX > maxX || minZ > maxZ) continue;
            for (var spot = 0; spot < SkyHomeConfig.SpotTries; spot++)
            {
                var at = SplitMix64.Mix(roll + (ulong)spot * 0x9E37UL);
                var x = minX + (int)(SplitMix64.Unit(at, 0) * (maxX - minX + 1));
                var z = minZ + (int)(SplitMix64.Unit(at, 1) * (maxZ - minZ + 1));
                if (attempt(land, at, x, z) is { } site && SkyHomeSearch.IsFree(site, islands, x0, z0, size)
                                                              && !SkyHomes.HamletMeets(site)) return site;
            }
        }

        return null;
    }

    private static SkyHomeSite? TrySmallHome(SkyHomeLand land, ulong roll, int x, int z)
    {
        var small = SkyHomeTemplates.SmallHomes;
        return TryHome(land, roll, x, z, small[(int)(SplitMix64.Unit(roll, 2) * small.Length)]);
    }

    private static SkyHomeSite? TryHome(SkyHomeLand land, ulong roll, int x, int z, StructureTemplate template)
    {
        if (!land.TryTop(x, z, out _)) return null;
        for (var i = 0; i < 4; i++)
        {
            var turns = (int)(roll >> 8 & 3) + i & 3;
            var site = new SkyHomeBuilder(land);
            if (!site.TryStand(template, turns, x, z)) continue;
            var home = site.Buildings[0];
            if (!site.TryWalkOut(SkyHomeBuilder.EntranceOf(home), SkyHomeBuilder.OutOf(turns), home.GroundY - 1,
                    5 + (int)(SplitMix64.Unit(roll, 3) * 4f), out var end)) continue;
            LightPathEnd(site, turns, end);
            // A bed of their own beside the bigger ones
            if (template == SkyHomeTemplates.Hall || template == SkyHomeTemplates.Lodge) TryBed(site, home, turns, roll);
            return site.Finish(SkyHomeSiteKind.Home, end.X, end.Y, end.Z);
        }

        return null;
    }

    private static SkyHomeSite? TryCliff(SkyHomeLand land, ulong roll, int x, int z)
    {
        for (var i = 0; i < 4; i++)
        {
            var turns = (int)(roll >> 8 & 3) + i & 3;
            var site = new SkyHomeBuilder(land);
            if (!SkyCliffHouses.TryHang(site, turns, x, z, 2 * (int)Math.Min(land.Island.Radius, 100f))) continue;
            var house = site.Buildings[0];
            var (outX, outZ) = SkyHomeBuilder.OutOf(turns);
            // Arrived at on the landing's inland side
            return site.Finish(SkyHomeSiteKind.Home, house.X - outX * (house.Template.Half - 1), house.GroundY - 1,
                house.Z - outZ * (house.Template.Half - 1));
        }

        return null;
    }

    private static SkyHomeSite? TryShrine(SkyHomeLand land, ulong roll, int x, int z)
    {
        if (!land.TryTop(x, z, out _)) return null;
        for (var i = 0; i < 4; i++)
        {
            var turns = (int)(roll >> 8 & 3) + i & 3;
            var site = new SkyHomeBuilder(land);
            if (!site.TryStand(SkyHomeTemplates.Pavilion, turns, x, z)) continue;
            if (!SkyHomeSearch.TryGateBefore(site, site.Buildings[0], roll)) continue;
            var gate = site.Buildings[^1];
            if (!site.TryWalkOut(SkyHomeBuilder.EntranceOf(gate), SkyHomeBuilder.OutOf(turns), gate.GroundY - 1, 4, out var end)) continue;
            LightPathEnd(site, turns, end);
            return site.Finish(SkyHomeSiteKind.Shrine, end.X, end.Y, end.Z);
        }

        return null;
    }

    private static void LightPathEnd(SkyHomeBuilder site, int turns, (int X, int Y, int Z) end)
    {
        var (dx, dz) = SkyHomeBuilder.OutOf(turns);
        site.TryLantern(end.X + dz * 2, end.Z + dx * 2);
        site.TryLantern(end.X - dz * 2, end.Z - dx * 2);
    }

    private static void TryBed(SkyHomeBuilder site, in PlacedStructure home, int turns, ulong roll)
    {
        var bed = SkyHomeTemplates.Garden;
        var (dx, dz) = SkyHomeBuilder.OutOf(turns);
        var aside = home.Template.Half + bed.Half + 2;
        for (var i = 0; i < 8; i++)
        {
            var side = (i & 1) == 0 ? aside : -aside;
            var along = (int)(SplitMix64.Unit(roll, 8 + i) * home.Template.Half);
            if (site.TryStand(bed, turns, home.X + dz * side + dx * along, home.Z + dx * side + dz * along)) return;
        }
    }
}
