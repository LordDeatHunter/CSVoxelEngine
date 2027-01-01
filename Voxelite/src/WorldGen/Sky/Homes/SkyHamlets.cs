using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Sky.Homes;

/// <summary>
/// The one hamlet of a cell of the sky (<see cref="SkyHomeConfig.HamletCellBlocks"/>): a paved yard round an open fire, a gate
/// on one side with a bell pavilion beyond it, and homes on the others, every one facing the yard from the height its
/// own land gives it, growing beds and lanterns between them. A pure function of the cell and the seed.
/// </summary>
internal static class SkyHamlets
{
    private const int Salt = 0x48414D4C;

    /// <summary>The columns from the cell's edge a yard's middle keeps, and the farthest a building stands from it.</summary>
    private const int Margin = 74;

    internal static SkyHomeSite? Build(int cellX, int cellZ)
    {
        const int size = SkyHomeConfig.HamletCellBlocks;
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        int x0 = cellX * size, z0 = cellZ * size;
        var islands = SkyHomeSearch.IslandsIn(x0, z0, size);
        var order = islands.Where(i => SkyHomeSearch.IsUsable(i, SkyHomeConfig.MinHamletIslandSize))
            .OrderBy(i => SplitMix64.Unit(SplitMix64.Mix(SkyHomeSearch.RollOf(i) ^ hash), 0) * (i.IsLandmass ? 0.3f : 1f));
        var yards = 0;
        foreach (var island in order)
        {
            var land = new SkyHomeLand(island, islands);
            var reach = (int)island.Radius;
            int minX = Math.Max(x0 + Margin, (int)island.CenterX - reach), maxX = Math.Min(x0 + size - Margin, (int)island.CenterX + reach);
            int minZ = Math.Max(z0 + Margin, (int)island.CenterZ - reach), maxZ = Math.Min(z0 + size - Margin, (int)island.CenterZ + reach);
            if (minX > maxX || minZ > maxZ) continue;
            var spots = island.IsLandmass ? 4 * SkyHomeConfig.SpotTries : SkyHomeConfig.SpotTries;
            for (var spot = 0; spot < spots; spot++)
            {
                var roll = SplitMix64.Mix(SkyHomeSearch.RollOf(island) + hash + (ulong)spot * 0x9E37UL);
                var x = minX + (int)(SplitMix64.Unit(roll, 0) * (maxX - minX + 1));
                var z = minZ + (int)(SplitMix64.Unit(roll, 1) * (maxZ - minZ + 1));
                var site = new SkyHomeBuilder(land);
                if (!TryYard(site, x, z, roll, out var radius)) continue;
                if (TrySettle(site, x, z, radius, roll) is { } hamlet && SkyHomeSearch.IsFree(hamlet, islands, x0, z0, size)) return hamlet;
                if (++yards >= SkyHomeConfig.HamletTries) return null;
            }
        }

        return null;
    }

    private static bool TryYard(SkyHomeBuilder site, int x, int z, ulong roll, out int radius)
    {
        const int spread = SkyHomeConfig.YardMaxRadius - SkyHomeConfig.YardMinRadius + 1;
        radius = SkyHomeConfig.YardMinRadius + (int)(SplitMix64.Unit(roll, 2) * spread);
        return site.Land.TryTop(x, z, out _) && site.TryStand(SkyHomeTemplates.Yard, 0, x, z)
                                             && site.TryPaveYard(x, site.Buildings[0].GroundY - 1, z, radius, roll);
    }

    private static SkyHomeSite? TrySettle(SkyHomeBuilder site, int x, int z, int radius, ulong roll)
    {
        var gateSide = -1;
        for (var i = 0; i < 4 && gateSide < 0; i++)
        {
            var side = (int)(roll >> 8 & 3) + i & 3;
            if (TryPlace(site, SkyHomeTemplates.Gate, side, x, z, radius, 5, 6, 0, roll)) gateSide = side;
        }

        if (gateSide < 0) return null;
        TryPavilion(site, site.Buildings[^1], roll);

        var homes = 0;
        foreach (var template in HomesOf(roll))
        {
            for (var i = 0; i < 4 && homes < SkyHomeConfig.HamletMaxHomes; i++)
            {
                var side = gateSide + 2 + (homes & 1) + i & 3;
                if (!TryPlace(site, template, side, x, z, radius, 3, 12, radius + 14, SplitMix64.Mix(roll + (ulong)(homes * 5 + i + 1)))) continue;
                homes++;
                break;
            }
        }

        if (homes < SkyHomeConfig.HamletMinHomes) return null;
        for (var i = 0; i < 2; i++)
            TryPlace(site, SkyHomeTemplates.Garden, (int)(SplitMix64.Unit(roll, 50 + i) * 4f), x, z, radius, 2, 16, radius + 16,
                SplitMix64.Mix(roll + 90UL + (ulong)i));
        Light(site, roll);
        return site.Finish(SkyHomeSiteKind.Hamlet, x + 3, site.Buildings[0].GroundY - 1, z + 3);
    }

    // The hall or the lodge first, while there is room, then the small homes in a rolled order
    private static IEnumerable<StructureTemplate> HomesOf(ulong roll)
    {
        var hallFirst = SplitMix64.Unit(roll, 3) < 0.6f;
        yield return hallFirst ? SkyHomeTemplates.Hall : SkyHomeTemplates.Lodge;
        foreach (var home in SkyHomeTemplates.SmallHomes.OrderBy(t => SplitMix64.Unit(SplitMix64.Mix(roll + (ulong)Array.IndexOf(SkyHomeTemplates.SmallHomes, t)), 1)))
            yield return home;
        yield return SkyHomeTemplates.Lodge;
    }

    // Stands a building on one side of the yard with its way in toward it, `aside` columns off its middle at the most, and
    // lays the path that joins them
    private static bool TryPlace(SkyHomeBuilder site, StructureTemplate template, int side, int x, int z, int radius, int near,
        int spread, int aside, ulong roll)
    {
        // Facing the yard is looking back at it: out of the way in is toward the middle
        var (inX, inZ) = SkyHomeBuilder.OutOf(side);
        for (var i = 0; i < SkyHomeConfig.HamletPlaceTries; i++)
        {
            var away = radius + template.Half + near + (int)(SplitMix64.Unit(roll, 60 + 3 * i) * spread);
            var off = (int)((SplitMix64.Unit(roll, 61 + 3 * i) * 2f - 1f) * (aside + 2.99f));
            var bx = x - inX * away + inZ * off;
            var bz = z - inZ * away + inX * off;
            if (!site.TryStand(template, side, bx, bz, 2)) continue;
            var b = site.Buildings[^1];
            if (Math.Abs(b.GroundY - site.Buildings[0].GroundY) > SkyHomeConfig.HamletMaxRise)
            {
                site.RemoveLast();
                continue;
            }
            var from = SkyHomeBuilder.EntranceOf(b);
            // Straight ahead until the path is level with the yard, a little to one side or the other of its middle
            var turnAt = (x - from.X) * inX + (z - from.Z) * inZ + (int)(SplitMix64.Unit(roll, 62 + 3 * i) * 7f) - 3;
            if (site.TryWalkToPaving(from, (inX, inZ), b.GroundY - 1, turnAt, (x, z))) return true;
            site.RemoveLast();
        }

        return false;
    }

    private static void TryPavilion(SkyHomeBuilder site, in PlacedStructure gate, ulong roll)
    {
        var pavilion = SkyHomeTemplates.Pavilion;
        var (inX, inZ) = SkyHomeBuilder.OutOf(gate.Turns);
        for (var i = 0; i < SkyHomeConfig.HamletPlaceTries; i++)
        {
            var away = gate.Template.Half + pavilion.Half + 5 + (int)(SplitMix64.Unit(roll, 150 + 2 * i) * 14f);
            var off = (int)(SplitMix64.Unit(roll, 151 + 2 * i) * 17f) - 8;
            if (!site.TryStand(pavilion, gate.Turns, gate.X - inX * away + inZ * off, gate.Z - inZ * away + inX * off, 2)) continue;
            if (SkyHomeSearch.TryJoin(site, site.Buildings[^1], gate, roll)) return;
            site.RemoveLast();
        }

        // No room for a bell: the gate still opens onto a few columns of path
        site.TryWalkOut(SkyHomeBuilder.EntranceOf(gate, back: true), (-inX, -inZ), gate.GroundY - 1, 4, out _);
    }

    // Lantern posts beside the paving, no two near each other
    private static void Light(SkyHomeBuilder site, ulong roll)
    {
        const int apart = 9;
        var posts = new List<(int X, int Z)>();
        foreach (var (px, pz) in site.Paved.OrderBy(p => SplitMix64.Hash(p.X, p.Z, (int)roll)).ToArray())
        for (var d = 0; d < 4; d++)
        {
            var (dx, dz) = SkyHomeBuilder.OutOf(d);
            int x = px + dx, z = pz + dz;
            if (posts.Any(p => Math.Abs(p.X - x) + Math.Abs(p.Z - z) < apart) || !site.TryLantern(x, z)) continue;
            posts.Add((x, z));
            break;
        }
    }
}
