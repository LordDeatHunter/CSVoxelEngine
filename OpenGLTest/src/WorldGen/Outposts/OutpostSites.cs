using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Dens;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.RailTunnels;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.UnderJungle;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Outposts;

/// <summary>
/// Where the abandoned outposts are and what each holds, GL-free and a pure function of (cell, seed): a
/// 2^<see cref="OutpostConfig.CellShift"/>-block cell rolls <see cref="OutpostConfig.Chance"/> for one, its center
/// jittered inside the cell's margin at a hashed depth under <see cref="OutpostConfig.Cover"/>; a column too shallow, a
/// volcano's ground or a spider den nearby refuses it. The hall is a warped oval with a flat floor holding
/// <see cref="OutpostConfig.MinHuts"/>..<see cref="OutpostConfig.MaxHuts"/> huts, and two to four straight galleries
/// leave it along the axes, with worm cracks off its wall between them into the caves round it. A site is cheap (hashes and one ground height); what its galleries meet in the terrain
/// is the costly <see cref="OutpostPlans"/>, asked for by the stamp alone. The stamp (<see cref="OutpostStamp"/>) and
/// <c>/locate outpost</c> read the same sites, cached per cell.
/// </summary>
public static class OutpostSites
{
    private const int Salt = 0x0B51;
    private const ulong LayoutSalt = 0x0B520B52UL;
    private const ulong CrackSalt = 0x0B5C0B5CUL;
    private const ulong LeadSalt = 0x0B5D0B5DUL;

    // The cracks leave the hall's wall on the diagonals, between the galleries (which run along the axes), and never
    // drift far enough round to meet one; kept clear of the barrier
    private static readonly CrackShape Cracks = new(OutpostConfig.MinCracks, OutpostConfig.MaxCracks,
        OutpostConfig.MinCrackLength, OutpostConfig.MaxCrackLength, OutpostConfig.MinCrackRadius,
        OutpostConfig.MaxCrackRadius, 0.15f, OutpostConfig.CrackYawWander, OutpostConfig.CrackMaxPitch,
        WorldGenerationConfig.BarrierTopY + OutpostConfig.BarrierMargin, MathF.PI / 4f, MathF.PI / 2f,
        OutpostConfig.CrackMaxDrift, OutpostConfig.CrackStartShare);

    private static readonly (int X, int Z)[] Headings = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    private static readonly GenerationalCache<(int X, int Z), OutpostSite?> Cache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), OutpostSite?> BuildFor = static key => Build(key.X, key.Z);

    /// <summary>Drops every cached site; only <see cref="WorldSeed.Apply"/> calls it.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>Where a cell's hash puts its outpost, how wide its hall is and what it rolled to lead to, before the land
    /// there is asked whether it takes one.</summary>
    internal readonly record struct Spot(ulong Hash, int X, int Z, float RadiusX, float RadiusZ, OutpostLead Lead);

    /// <summary>The spot cell (<paramref name="cellX"/>, <paramref name="cellZ"/>) rolls, or false when it rolls no outpost.
    /// Hashes only: judging a site reads the ground over kilometers, so a caller that wants only one near a point or one
    /// with a certain lead asks this first.</summary>
    internal static bool TryPlace(int cellX, int cellZ, out Spot spot)
    {
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        spot = default;
        if (SplitMix64.Unit(hash, 0) >= OutpostConfig.Chance) return false;

        const int margin = OutpostConfig.CellMargin;
        var inner = (ulong)((1 << OutpostConfig.CellShift) - 2 * margin);
        var x = (cellX << OutpostConfig.CellShift) + margin + (int)(SplitMix64.Mix(hash + 1) % inner);
        var z = (cellZ << OutpostConfig.CellShift) + margin + (int)(SplitMix64.Mix(hash + 2) % inner);
        var radiusX = MathUtils.Lerp(OutpostConfig.MinRadius, OutpostConfig.MaxRadius, SplitMix64.Unit(hash, 3));
        var radiusZ = radiusX * MathUtils.Lerp(OutpostConfig.MinAspect, OutpostConfig.MaxAspect, SplitMix64.Unit(hash, 4));
        spot = new Spot(hash, x, z, radiusX, radiusZ, RollLead(hash));
        return true;
    }

    /// <summary>The outpost of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>) whose center lies less than
    /// <paramref name="within"/> from column (<paramref name="x"/>, <paramref name="z"/>) along either axis, or false.</summary>
    internal static bool TryGetNear(int cellX, int cellZ, int x, int z, int within, out OutpostSite site)
    {
        site = null!;
        return TryPlace(cellX, cellZ, out var spot) && Math.Abs(spot.X - x) < within && Math.Abs(spot.Z - z) < within
               && TryGetSite(cellX, cellZ, out site);
    }

    /// <summary>The outpost of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>) that rolled a station, or false.</summary>
    internal static bool TryGetStationSite(int cellX, int cellZ, out OutpostSite site)
    {
        site = null!;
        return TryPlace(cellX, cellZ, out var spot) && spot.Lead == OutpostLead.Station && TryGetSite(cellX, cellZ, out site);
    }

    /// <summary>The outpost of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>) that can write into the chunk at
    /// (<paramref name="worldX0"/>, <paramref name="worldZ0"/>), which lies within <see cref="OutpostConfig.Reach"/> of its
    /// center, or false.</summary>
    internal static bool TryGetReaching(int cellX, int cellZ, int worldX0, int worldZ0, out OutpostSite site)
    {
        const int reach = OutpostConfig.Reach;
        site = null!;
        return TryPlace(cellX, cellZ, out var spot)
               && spot.X >= worldX0 - reach && spot.X <= worldX0 + Chunk.Size - 1 + reach
               && spot.Z >= worldZ0 - reach && spot.Z <= worldZ0 + Chunk.Size - 1 + reach
               && TryGetSite(cellX, cellZ, out site);
    }

    /// <summary>The outpost cell <paramref name="cellX"/>, <paramref name="cellZ"/> holds, or false for a cell without one.</summary>
    public static bool TryGetSite(int cellX, int cellZ, out OutpostSite site)
    {
        site = Cache.GetOrAdd((cellX, cellZ), BuildFor)!;
        return site != null;
    }

    /// <summary>The outpost whose center lies horizontally nearest (<paramref name="x"/>, <paramref name="z"/>) among
    /// the cells within <paramref name="rings"/> of its own, passing over any <paramref name="skip"/> refuses, or false.</summary>
    public static bool TryFindNearest(int x, int z, int rings, out OutpostSite site, Func<OutpostSite, bool>? skip = null)
    {
        var cellX = x >> OutpostConfig.CellShift;
        var cellZ = z >> OutpostConfig.CellShift;
        site = null!;
        var best = double.MaxValue;
        for (var cx = cellX - rings; cx <= cellX + rings; cx++)
        for (var cz = cellZ - rings; cz <= cellZ + rings; cz++)
        {
            if (!TryGetSite(cx, cz, out var candidate) || skip?.Invoke(candidate) == true) continue;
            var dx = (double)candidate.CenterX - x;
            var dz = (double)candidate.CenterZ - z;
            var distance = dx * dx + dz * dz;
            if (distance >= best) continue;
            best = distance;
            site = candidate;
        }
        return site != null;
    }

    /// <summary>The outpost cells whose sites can reach the chunk at (<paramref name="worldX0"/>, <paramref name="worldZ0"/>).</summary>
    internal static IEnumerable<(int CellX, int CellZ)> CellsReaching(int worldX0, int worldZ0)
    {
        const int reach = OutpostConfig.Reach;
        const int shift = OutpostConfig.CellShift;
        for (var cx = (worldX0 - reach) >> shift; cx <= (worldX0 + Chunk.Size - 1 + reach) >> shift; cx++)
        for (var cz = (worldZ0 - reach) >> shift; cz <= (worldZ0 + Chunk.Size - 1 + reach) >> shift; cz++)
            yield return (cx, cz);
    }

    /// <summary>
    /// Builds the bridge plans of the sites whose galleries can reach the chunk at (<paramref name="worldX0"/>,
    /// <paramref name="worldY0"/>, <paramref name="worldZ0"/>) now. A plan generates terrain of its own, so the chunk
    /// fill asks for it before it starts on its own cells; a chunk outside a site's <see
    /// cref="OutpostPlans.GalleryBand"/> never reads its plan, so it never waits for one. <paramref
    /// name="stampGates"/> false (the ungated test path) builds every plan in reach, as the ungated stamp reads them.
    /// </summary>
    internal static void Prepare(int worldX0, int worldY0, int worldZ0, bool stampGates)
    {
        foreach (var (cellX, cellZ) in CellsReaching(worldX0, worldZ0))
            if (TryGetReaching(cellX, cellZ, worldX0, worldZ0, out var site)
                && (!stampGates || OutpostPlans.GalleryBand(site).Reaches(worldY0)))
                OutpostPlans.Of(site);
    }

    private static OutpostSite? Build(int cellX, int cellZ)
    {
        if (!TryPlace(cellX, cellZ, out var spot)) return null;
        var (hash, x, z, radiusX, radiusZ, lead) = spot;
        // Never under a desert pyramid, whose one waystone its shrine would double and whose rooms its galleries would cut
        const int reachAll = OutpostConfig.Reach;
        if (PyramidPlacement.Meets(x - reachAll, z - reachAll, x + reachAll, z + reachAll)) return null;
        var radiusUp = radiusX * OutpostConfig.HeightShare;
        var below = (int)MathF.Round(radiusUp * OutpostConfig.FloorShare);

        var top = Passages.MountainPassages.CoverTop(x, z, GroundPoints.HeightAt(x, z)) - OutpostConfig.Cover - (int)MathF.Ceiling(radiusUp);
        var bottom = Math.Max(WorldGenerationConfig.BarrierTopY + OutpostConfig.BarrierMargin + below,
            top - OutpostConfig.DepthRange);
        if (top < bottom) return null;
        // An outpost that leads to a railway sits at the lines' level when its cover allows, so its station's bed (one
        // under the hall's floor) can link the stations round it. A depth whose hall would meet a chamber gives way to the
        // next one the hash picks (its huts would stand over the chamber's air); its galleries still bridge any chamber
        // they cross
        var warped = (int)MathF.Ceiling(Math.Max(radiusX, radiusZ) * (1f + OutpostConfig.WarpAmplitude)) + 1;
        var up = (int)MathF.Ceiling(radiusUp * (1f + OutpostConfig.WarpAmplitude)) + 1;
        var y = int.MinValue;
        for (var attempt = 0; attempt < ChamberClearance.Tries && y == int.MinValue; attempt++)
        {
            var tryY = bottom + (int)(ChamberClearance.Depth(hash, attempt, SplitMix64.Unit(hash, 5)) * (top - bottom + 1));
            if (attempt == 0 && lead == OutpostLead.Station && RailLevel.BedAt(x, z) + 1 + below is var railY
                && railY >= bottom && railY <= top)
                tryY = railY;
            if (!ChamberClearance.Meets(x - warped, tryY - below - 1, z - warped, x + warped, tryY + up, z + warped)) y = tryY;
        }
        if (y == int.MinValue) return null;
        var floorY = y - below;

        var reach = (int)MathF.Ceiling(Math.Max(radiusX, radiusZ));
        if (VolcanoSites.IntersectsOwnedBox(x - reach, floorY, z - reach, x + reach, y + (int)MathF.Ceiling(radiusUp),
                z + reach))
            return null;
        if (NearDen(x, y, z) || NearUnderJungle(x, y, z, reach)) return null;

        var rng = new SplitMix64(hash ^ LayoutSalt);
        var huts = BuildHuts(rng, x, floorY, z, radiusX, radiusZ);
        var galleries = BuildGalleries(rng, radiusX, radiusZ);
        var cracks = WallCracks.Build(hash ^ CrackSalt, new Vector3(x + 0.5f, floorY + 1.5f, z + 0.5f), radiusX, radiusZ, Cracks);
        return new OutpostSite(cellX, cellZ, x, y, z, radiusX, radiusZ, radiusUp, floorY, hash, huts, galleries, cracks, lead);
    }

    // What the outpost rolled to lead to, from its own hash (a salt of its own, so nothing else it rolls moves)
    private static OutpostLead RollLead(ulong hash)
    {
        var roll = SplitMix64.Unit(hash ^ LeadSalt, 0);
        if (!RailTunnelConfig.Enabled) return roll < RailTunnelConfig.OutpostWaystoneShare ? OutpostLead.Waystone : OutpostLead.None;
        return roll < RailTunnelConfig.OutpostStationShare ? OutpostLead.Station
            : roll < RailTunnelConfig.OutpostStationShare + RailTunnelConfig.OutpostWaystoneShare ? OutpostLead.Waystone
            : OutpostLead.None;
    }

    /// <summary>Whether an outpost's center lies within <see cref="OutpostConfig.DenClearance"/> of (<paramref name="x"/>,
    /// <paramref name="y"/>, <paramref name="z"/>), where an extra den gives way to it.</summary>
    internal static bool NearOutpost(int x, int y, int z)
    {
        const int clearance = OutpostConfig.DenClearance;
        for (var cx = (x - clearance) >> OutpostConfig.CellShift; cx <= (x + clearance) >> OutpostConfig.CellShift; cx++)
        for (var cz = (z - clearance) >> OutpostConfig.CellShift; cz <= (z + clearance) >> OutpostConfig.CellShift; cz++)
        {
            if (TryGetNear(cx, cz, x, z, clearance, out var outpost) && Math.Abs(outpost.CenterY - y) < clearance)
                return true;
        }
        return false;
    }

    // Whether a spider den's center lies within the clearance of (x, y, z): the two caverns never share rock. An extra den
    // is not asked: it gives way to the outpost itself (NearOutpost)
    internal static bool NearDen(int x, int y, int z)
    {
        const int clearance = OutpostConfig.DenClearance;
        for (var cx = (x - clearance) >> SpiderDenConfig.CellShift; cx <= (x + clearance) >> SpiderDenConfig.CellShift; cx++)
        for (var cz = (z - clearance) >> SpiderDenConfig.CellShift; cz <= (z + clearance) >> SpiderDenConfig.CellShift; cz++)
        {
            if (!SpiderDenSites.IsExtra(cx, cz) && SpiderDenSites.TryGetNear(cx, cz, x, z, clearance, out var den)
                                                && Math.Abs(den.CenterY - y) < clearance)
                return true;
        }
        return false;
    }

    // Whether the underground jungle comes within the hall's reach of (x, y, z): the two never share rock
    internal static bool NearUnderJungle(int x, int y, int z, int reach) =>
        UnderJungleLand.MayTouch(x - reach, y - reach, z - reach, x + reach, y + reach, z + reach);

    // The huts stand round the center, off the gallery lanes (which leave along the axes), each a hashed template and turn
    private static OutpostHut[] BuildHuts(SplitMix64 rng, int centerX, int floorY, int centerZ, float radiusX, float radiusZ)
    {
        var count = rng.NextInt(OutpostConfig.MinHuts, OutpostConfig.MaxHuts + 1);
        var huts = new List<OutpostHut>(count);
        var first = MathF.PI / 4f + rng.NextFloat(-0.2f, 0.2f);
        for (var i = 0; i < count; i++)
        {
            var angle = first + i * MathF.Tau / count;
            var roll = rng.NextFloat();
            var turns = rng.NextInt(4);
            if (!StructureRegistry.TryPick(StructureKind.Outpost, null, roll, out var template)) continue;
            var hx = centerX + (int)MathF.Round(MathF.Cos(angle) * radiusX * 0.5f);
            var hz = centerZ + (int)MathF.Round(MathF.Sin(angle) * radiusZ * 0.5f);
            huts.Add(new OutpostHut(template, turns, StructureStamper.OriginOf(hx, template),
                floorY - template.GroundLayer, StructureStamper.OriginOf(hz, template)));
        }
        return huts.ToArray();
    }

    // Two to four galleries leave the hall along the axes, from inside its wall to a hashed length past it
    private static OutpostGallery[] BuildGalleries(SplitMix64 rng, float radiusX, float radiusZ)
    {
        var galleries = new List<OutpostGallery>(Headings.Length);
        var first = rng.NextInt(Headings.Length);
        for (var i = 0; i < Headings.Length; i++)
        {
            var kept = rng.NextFloat() < OutpostConfig.GalleryChance;
            var length = rng.NextInt(OutpostConfig.MinGalleryLength, OutpostConfig.MaxGalleryLength + 1);
            var roped = rng.NextFloat() < OutpostConfig.SideRopeChance;
            var side = rng.NextInt(2) == 0 ? -1 : 1;
            var chest = rng.NextFloat() < OutpostConfig.DeadEndChestChance;
            // Two galleries at least: the first two headings of the hashed turn always stand
            if (!kept && i >= 2) continue;

            var (dx, dz) = Headings[(first + i) % Headings.Length];
            var wall = dx != 0 ? radiusX : radiusZ;
            galleries.Add(new OutpostGallery(dx, dz, (int)(wall * 0.6f), (int)MathF.Ceiling(wall) + length,
                roped ? side : 0, chest));
        }
        return galleries.ToArray();
    }
}
