using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Outposts;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Dens;

/// <summary>
/// Where the spider dens are and what shape each takes, GL-free and a pure function of (cell, seed): a
/// 2^<see cref="SpiderDenConfig.CellShift"/>-block cell rolls <see cref="SpiderDenConfig.Chance"/> for one den, its
/// center jittered inside the cell's margin at a hashed depth between the barrier and
/// <see cref="SpiderDenConfig.Cover"/> under the ground at its center; a column too shallow or a volcano's ground refuses
/// it. A Dynamic world has more of them (<see cref="IsExtra"/>). The cavern is an oval shell warped by a lumpy value noise
/// with a flat floor, and a few cracks (narrow worm tunnels) wander out of it so it opens into the caves
/// around and its spiders are never shut in. The stamp (<see cref="SpiderDenStamp"/>), the spawner (which asks <see cref="TryFindAt"/>) and <c>/locate den</c>
/// (<see cref="TryFindNearest"/>) all read the same sites, cached per cell.
/// </summary>
public static class SpiderDenSites
{
    private const int Salt = 0x5D1D;
    private const int WarpSalt = 0x5D1E;
    private const ulong CrackSalt = 0xC4AC4AC4UL;

    private static readonly GenerationalCache<(int X, int Z), DenSite?> Cache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), DenSite?> BuildFor = static key => Build(key.X, key.Z);

    /// <summary>Drops every cached site; only <see cref="ExtraDens.Withhold"/> calls it.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The den cell <paramref name="cellX"/>, <paramref name="cellZ"/> holds, or false for a cell without one.</summary>
    public static bool TryGetSite(int cellX, int cellZ, out DenSite site)
    {
        site = Cache.GetOrAdd((cellX, cellZ), BuildFor)!;
        return site != null;
    }

    /// <summary>The den of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>) whose center lies less than
    /// <paramref name="within"/> from column (<paramref name="x"/>, <paramref name="z"/>) along either axis, or false. From the
    /// cell's hash first, so only a den that near has its ground judged.</summary>
    internal static bool TryGetNear(int cellX, int cellZ, int x, int z, int within, out DenSite site)
    {
        site = null!;
        return TryPlace(cellX, cellZ, out var spot) && Math.Abs(spot.X - x) < within && Math.Abs(spot.Z - z) < within
               && TryGetSite(cellX, cellZ, out site);
    }

    /// <summary>The den whose cavern encloses <paramref name="point"/> (<see cref="DenSite.Encloses"/>), or false.</summary>
    public static bool TryFindAt(Vector3 point, out DenSite site)
    {
        var cellX = (int)MathF.Floor(point.X) >> SpiderDenConfig.CellShift;
        var cellZ = (int)MathF.Floor(point.Z) >> SpiderDenConfig.CellShift;
        for (var cx = cellX - 1; cx <= cellX + 1; cx++)
        for (var cz = cellZ - 1; cz <= cellZ + 1; cz++)
        {
            // From the cell's hash first: judging a site no point here can lie in would plan it for nothing
            if (!TryPlace(cx, cz, out var spot)) continue;
            var reach = Math.Max(spot.RadiusX, spot.RadiusZ) * DenSite.EnclosingSlack + 1f;
            if (Math.Abs(point.X - spot.X) > reach || Math.Abs(point.Z - spot.Z) > reach) continue;
            if (TryGetSite(cx, cz, out site) && site.Encloses(point)) return true;
        }
        site = null!;
        return false;
    }

    /// <summary>The den whose center lies horizontally nearest (<paramref name="x"/>, <paramref name="z"/>) among the
    /// cells within <paramref name="rings"/> of its own, passing over any <paramref name="skip"/> refuses (one under an
    /// imported map), or false when none of them holds one.</summary>
    public static bool TryFindNearest(int x, int z, int rings, out DenSite site, Func<DenSite, bool>? skip = null)
    {
        var cellX = x >> SpiderDenConfig.CellShift;
        var cellZ = z >> SpiderDenConfig.CellShift;
        var rolled = new List<(double Distance, int CellX, int CellZ)>();
        for (var cx = cellX - rings; cx <= cellX + rings; cx++)
        for (var cz = cellZ - rings; cz <= cellZ + rings; cz++)
        {
            if (!TryPlace(cx, cz, out var spot)) continue;
            var dx = (double)spot.X - x;
            var dz = (double)spot.Z - z;
            rolled.Add((dx * dx + dz * dz, cx, cz));
        }
        // Nearest first, so only the cells nearer than the answer pay for judging their ground
        rolled.Sort();
        foreach (var (_, cx, cz) in rolled)
            if (TryGetSite(cx, cz, out site) && skip?.Invoke(site) != true) return true;
        site = null!;
        return false;
    }

    /// <summary>Whether cell (<paramref name="cellX"/>, <paramref name="cellZ"/>) rolls one of the dens a Dynamic world has over
    /// the first ones (<see cref="SpiderDenConfig.ExtraChance"/>). Such a den gives way to an outpost, where a first one
    /// refuses the outpost, so the outposts and the railways between them stand where they always did.</summary>
    internal static bool IsExtra(int cellX, int cellZ) => IsExtraRoll(RollOf(HashOf(cellX, cellZ)));

    private static ulong HashOf(int cellX, int cellZ) =>
        SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);

    private static float RollOf(ulong hash) => SplitMix64.Unit(hash, 0);

    private static bool IsExtraRoll(float roll) =>
        roll >= SpiderDenConfig.Chance && roll < SpiderDenConfig.Chance + SpiderDenConfig.ExtraChance
        && WorldSeed.Profile == WorldGenProfile.Dynamic;


    /// <summary>The den cells whose hash puts a site within <see cref="SpiderDenConfig.Reach"/> of the chunk at
    /// (<paramref name="worldX0"/>, <paramref name="worldZ0"/>): the only ones that can write into it.</summary>
    internal static IEnumerable<(int CellX, int CellZ)> CellsReaching(int worldX0, int worldZ0)
    {
        const int reach = SpiderDenConfig.Reach;
        const int shift = SpiderDenConfig.CellShift;
        for (var cx = (worldX0 - reach) >> shift; cx <= (worldX0 + Chunk.Size - 1 + reach) >> shift; cx++)
        for (var cz = (worldZ0 - reach) >> shift; cz <= (worldZ0 + Chunk.Size - 1 + reach) >> shift; cz++)
            if (TryPlace(cx, cz, out var spot)
                && spot.X >= worldX0 - reach && spot.X <= worldX0 + Chunk.Size - 1 + reach
                && spot.Z >= worldZ0 - reach && spot.Z <= worldZ0 + Chunk.Size - 1 + reach)
                yield return (cx, cz);
    }

    /// <summary>
    /// How far world cell (x, y, z) lies through the den's shell: 0 at its center, 1 on its warped wall, more outside.
    /// The oval's radii are the site's, and a value noise lattice of <see cref="SpiderDenConfig.WarpSpacing"/> pushes the
    /// wall in and out by up to <see cref="SpiderDenConfig.WarpAmplitude"/>, so no two dens are smooth bowls.
    /// </summary>
    public static float ShellDistance(DenSite site, int x, int y, int z) =>
        WarpedOval.Distance(site.Center, site.RadiusX, site.RadiusUp, site.RadiusZ, x, y, z, SpiderDenConfig.WarpSpacing,
            SpiderDenConfig.WarpAmplitude, WarpSalt);

    /// <summary>Where a cell's hash puts its den and how wide, before the ground there is asked whether it takes one.</summary>
    private readonly record struct Spot(ulong Hash, int X, int Z, float RadiusX, float RadiusZ);

    private static bool TryPlace(int cellX, int cellZ, out Spot spot)
    {
        var hash = HashOf(cellX, cellZ);
        spot = default;
        var roll = RollOf(hash);
        var extra = IsExtraRoll(roll);
        if (roll >= SpiderDenConfig.Chance && !extra || extra && ExtraDens.IsWithheld(cellX, cellZ)) return false;

        const int margin = SpiderDenConfig.CellMargin;
        var inner = (ulong)((1 << SpiderDenConfig.CellShift) - 2 * margin);
        var x = (cellX << SpiderDenConfig.CellShift) + margin + (int)(SplitMix64.Mix(hash + 1) % inner);
        var z = (cellZ << SpiderDenConfig.CellShift) + margin + (int)(SplitMix64.Mix(hash + 2) % inner);
        var radiusX = MathUtils.Lerp(SpiderDenConfig.MinRadius, SpiderDenConfig.MaxRadius, SplitMix64.Unit(hash, 3));
        var radiusZ = radiusX * MathUtils.Lerp(SpiderDenConfig.MinAspect, SpiderDenConfig.MaxAspect, SplitMix64.Unit(hash, 4));
        spot = new Spot(hash, x, z, radiusX, radiusZ);
        return true;
    }

    private static DenSite? Build(int cellX, int cellZ)
    {
        if (!TryPlace(cellX, cellZ, out var spot)) return null;
        var (hash, x, z, radiusX, radiusZ) = spot;
        var radiusUp = radiusX * SpiderDenConfig.HeightShare;
        var below = (int)MathF.Round(radiusUp * SpiderDenConfig.FloorShare);

        var top = Passages.MountainPassages.CoverTop(x, z, GroundPoints.HeightAt(x, z)) - SpiderDenConfig.Cover - (int)MathF.Ceiling(radiusUp);
        var bottom = WorldGenerationConfig.BarrierTopY + SpiderDenConfig.BarrierMargin + below;
        if (top < bottom) return null;
        var reachX = (int)MathF.Ceiling(Math.Max(radiusX, radiusZ));
        // Never under a desert pyramid, whose rooms its cave would cut into
        if (PyramidPlacement.Meets(x - reachX, z - reachX, x + reachX, z + reachX)) return null;

        // A depth whose cavern would meet a chamber gives way to the next one the hash picks: its floor would hang over the
        // chamber's air. Its cracks still wander into whatever caves lie round it, a chamber's included
        var warped = (int)MathF.Ceiling(Math.Max(radiusX, radiusZ) * (1f + SpiderDenConfig.WarpAmplitude)) + 1;
        var up = (int)MathF.Ceiling(radiusUp * (1f + SpiderDenConfig.WarpAmplitude)) + 1;
        var y = int.MinValue;
        for (var attempt = 0; attempt < ChamberClearance.Tries && y == int.MinValue; attempt++)
        {
            var tryY = bottom + (int)(ChamberClearance.Depth(hash, attempt, SplitMix64.Unit(hash, 5)) * (top - bottom + 1));
            if (VolcanoSites.IntersectsOwnedBox(x - reachX, tryY - below, z - reachX, x + reachX,
                    tryY + (int)MathF.Ceiling(radiusUp), z + reachX))
                return null;
            if (!ChamberClearance.Meets(x - warped, tryY - below - 1, z - warped, x + warped, tryY + up, z + warped)) y = tryY;
        }
        if (y == int.MinValue || IsExtra(cellX, cellZ) && OutpostSites.NearOutpost(x, y, z)) return null;

        var floorY = y - below;
        return new DenSite(cellX, cellZ, x, y, z, radiusX, radiusZ, radiusUp, floorY, hash,
            WallCracks.Build(hash ^ CrackSalt, new Vector3(x + 0.5f, floorY + 1.5f, z + 0.5f), radiusX, radiusZ, Cracks));
    }

    // The cracks leave the cavern low on its wall, spread round it, and wander out, kept clear of the barrier
    private static readonly CrackShape Cracks = new(SpiderDenConfig.MinCracks, SpiderDenConfig.MaxCracks,
        SpiderDenConfig.MinCrackLength, SpiderDenConfig.MaxCrackLength, SpiderDenConfig.MinCrackRadius,
        SpiderDenConfig.MaxCrackRadius, 0.4f, SpiderDenConfig.CrackYawWander, SpiderDenConfig.CrackMaxPitch,
        WorldGenerationConfig.BarrierTopY + SpiderDenConfig.BarrierMargin);
}
