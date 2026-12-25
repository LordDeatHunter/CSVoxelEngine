using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>
/// Where the desert pyramids stand: one hashed candidate per <see cref="PyramidConfig.CellBlocks"/> cell, a pure function of
/// (cell, seed), in Dynamic worlds only. The hash rolls the chance, the center (kept far enough from the cell's edges that
/// two sites never meet), the half-width, the entrance face and the buried side; the site rules are judged once and cached
/// (<see cref="GenerationalCache{TKey, TValue}"/>): outside the spawn clear, every ground sample over the footprint and its
/// apron dry land (the footprint all desert, the apron mostly), the footprint's samples within
/// <see cref="PyramidConfig.MaxGroundSpread"/> of each other, the summit under the cloud slab, and clear of the ergs and the
/// volcano guards. The verdict reads only <see cref="TerrainGenerator.LandHeight"/> (never the column cache, which the
/// pyramid's own shape feeds). Every other surface writer, the battle towers included, keeps off a site through
/// <see cref="FeatureExclusion"/>, so the order is one way: a pyramid never asks them.
/// </summary>
public static class PyramidPlacement
{
    // The next structure salt after the sinkholes' and the citadels' 0x5E86 (0x5E87 is left free)
    private const int Salt = 0x5E88;
    private const int Cell = PyramidConfig.CellBlocks;

    /// <summary>The farthest any site shapes the ground from its center: the largest base plus the dunes and the approach.</summary>
    internal const int MaxReach = PyramidConfig.MaxHalfWidth + PyramidConfig.DuneLength + PyramidShape.PorchDepth
                                  + PyramidConfig.ApproachLength + 2;

    // The center keeps this far from its cell's edges
    private const int Margin = MaxReach + 16;

    private static readonly GenerationalCache<(int X, int Z), PyramidSite?> Cache =
        new(PyramidConfig.SiteCacheCapacity, PyramidConfig.SiteCacheGenerations);

    private static readonly Func<(int X, int Z), PyramidSite?> BuildFor = static key => Build(key.X, key.Z);

    /// <summary>Drops every cached site (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cell world column coordinate <paramref name="v"/> lies in.</summary>
    internal static int CellOf(int v) => (int)Math.Floor((double)v / Cell);

    /// <summary>The cell's roll: its hash and, when the chance passes, its center and half-width. The reach box follows from
    /// these alone, so a box reject needs no cache lookup.</summary>
    internal static bool TryRoll(int cellX, int cellZ, out ulong hash, out int centerX, out int centerZ, out int halfWidth)
    {
        hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        centerX = 0;
        centerZ = 0;
        halfWidth = 0;
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        if (SplitMix64.Unit(hash, 0) >= PyramidConfig.Chance) return false;
        var span = (ulong)(Cell - 2 * Margin);
        centerX = cellX * Cell + Margin + (int)(SplitMix64.Mix(hash + 1) % span);
        centerZ = cellZ * Cell + Margin + (int)(SplitMix64.Mix(hash + 2) % span);
        halfWidth = PyramidConfig.MinHalfWidth
                    + (int)(SplitMix64.Unit(hash, 3) * (PyramidConfig.MaxHalfWidth - PyramidConfig.MinHalfWidth + 1));
        halfWidth = Math.Clamp(halfWidth, PyramidConfig.MinHalfWidth, PyramidConfig.MaxHalfWidth);
        return true;
    }

    // Whether the rolled reach box overlaps minX..maxX, minZ..maxZ
    private static bool BoxMeets(int centerX, int centerZ, int halfWidth, int minX, int minZ, int maxX, int maxZ)
    {
        var reach = ReachOf(halfWidth);
        return centerX + reach >= minX && centerX - reach <= maxX && centerZ + reach >= minZ && centerZ - reach <= maxZ;
    }

    private static int ReachOf(int halfWidth) => MaxReach - PyramidConfig.MaxHalfWidth + halfWidth;

    private static PyramidSite? Build(int cellX, int cellZ)
    {
        if (!TryRoll(cellX, cellZ, out var hash, out var cx, out var cz, out var halfWidth)) return null;
        var reach = ReachOf(halfWidth);
        var clear = PyramidConfig.SpawnClearRadius + reach;
        if ((double)cx * cx + (double)cz * cz < (double)clear * clear) return null;
        if (TerrainErg.Intersects(cx - reach, cz - reach, cx + reach, cz + reach)
            || VolcanoSites.IntersectsGuard(cx - reach, cz - reach, cx + reach, cz + reach))
            return null;
        if (!TryGround(cx, cz, halfWidth, out var baseY)) return null;
        var entrance = (int)(SplitMix64.Mix(hash + 4) & 3);
        var sunk = (int)(SplitMix64.Mix(hash + 5) % 3);
        var site = new PyramidSite(cellX, cellZ, cx, cz, baseY, halfWidth, entrance, sunk, hash);
        return SurfaceClearance.Allows(baseY, site.WriteTopY - baseY) ? site : null;
    }

    // The base row: the lowest ground sample over the footprint, when every sample over the footprint and its apron is
    // dry land, every footprint sample desert clear of the sea's weight, most apron samples desert too, and the
    // footprint's samples climb no more than the spread allows. The dune's far tail is not sampled: it fades out
    private static bool TryGround(int cx, int cz, int halfWidth, out int baseY)
    {
        baseY = int.MaxValue;
        var high = int.MinValue;
        var step = PyramidConfig.SiteSampleStep;
        var footprint = halfWidth;
        var reach = halfWidth + PyramidConfig.ApronCheckBlocks;
        int apron = 0, apronDesert = 0;
        for (var dx = -reach; dx <= reach; dx += step)
        for (var dz = -reach; dz <= reach; dz += step)
        {
            var x = cx + dx;
            var z = cz + dz;
            var h = (int)MathF.Floor(TerrainGenerator.LandHeight(x, z, out var biome, out var ocean, out _, out _));
            if (TerrainGenerator.IsWaterColumn(x, z, h)) return false;
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) > footprint)
            {
                apron++;
                if (biome == Biome.Desert) apronDesert++;
                continue;
            }
            if (biome != Biome.Desert || ocean > 0f || h < PyramidConfig.MinGroundY) return false;
            baseY = Math.Min(baseY, h);
            high = Math.Max(high, h);
        }
        return high - baseY <= PyramidConfig.MaxGroundSpread && apronDesert >= apron * PyramidConfig.MinApronDesertShare;
    }

    /// <summary>The pyramid of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>), or false when the cell holds none.</summary>
    public static bool TryGetSite(int cellX, int cellZ, out PyramidSite site)
    {
        site = null!;
        if (!TryRoll(cellX, cellZ, out _, out _, out _, out _)) return false;
        var built = Cache.GetOrAdd((cellX, cellZ), BuildFor);
        if (built == null) return false;
        site = built;
        return true;
    }

    /// <summary>The pyramid whose reach box holds column (<paramref name="x"/>, <paramref name="z"/>), or false.</summary>
    public static bool TryFindAt(int x, int z, out PyramidSite site)
    {
        site = null!;
        for (var cellX = CellOf(x - MaxReach); cellX <= CellOf(x + MaxReach); cellX++)
        for (var cellZ = CellOf(z - MaxReach); cellZ <= CellOf(z + MaxReach); cellZ++)
        {
            if (!TryRoll(cellX, cellZ, out _, out var cx, out var cz, out var hw)) continue;
            if (!BoxMeets(cx, cz, hw, x, z, x, z)) continue;
            if (TryGetSite(cellX, cellZ, out site)) return true;
        }
        return false;
    }

    /// <summary>The pyramid whose own volume (<see cref="PyramidSite.Holds"/>) holds the cell (x, y, z), or false.</summary>
    public static bool TryFindHolding(int x, int y, int z, out PyramidSite site) =>
        TryFindAt(x, z, out site) && site.Holds(x, y, z);

    /// <summary>The pyramid whose own volume holds the cell of <paramref name="point"/>, or false.</summary>
    public static bool TryFindHolding(Vector3 point, out PyramidSite site)
    {
        var (x, y, z) = point.BlockCell();
        return TryFindHolding(x, y, z, out site);
    }

    /// <summary>Whether any pyramid's reach box overlaps the box <paramref name="minX"/>..<paramref name="maxX"/>,
    /// <paramref name="minZ"/>..<paramref name="maxZ"/>.</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        for (var cellX = CellOf(minX - MaxReach); cellX <= CellOf(maxX + MaxReach); cellX++)
        for (var cellZ = CellOf(minZ - MaxReach); cellZ <= CellOf(maxZ + MaxReach); cellZ++)
        {
            if (!TryRoll(cellX, cellZ, out _, out var cx, out var cz, out var hw)) continue;
            if (!BoxMeets(cx, cz, hw, minX, minZ, maxX, maxZ)) continue;
            if (TryGetSite(cellX, cellZ, out _)) return true;
        }
        return false;
    }

    /// <summary>Whether a pyramid may shape a column of chunk (<paramref name="chunkX"/>, <paramref name="chunkZ"/>).</summary>
    internal static bool MayReachChunk(int chunkX, int chunkZ)
    {
        var x0 = chunkX * Chunk.Size;
        var z0 = chunkZ * Chunk.Size;
        return Meets(x0, z0, x0 + Chunk.Size - 1, z0 + Chunk.Size - 1);
    }

    /// <summary>Raises or trims the column at (<paramref name="x"/>, <paramref name="z"/>) to the pyramid shape round it
    /// (<see cref="PyramidShape.ShapeColumn"/>), for the heightmap build. <paramref name="raisedBy"/> is the rows added.</summary>
    internal static bool Shape(int x, int z, ref int height, out int raisedBy)
    {
        raisedBy = 0;
        return TryFindAt(x, z, out var site) && PyramidShape.ShapeColumn(site, x, z, ref height, out raisedBy);
    }

    /// <summary>Stamps every pyramid reaching the chunk whose minimum corner is (<paramref name="worldX0"/>,
    /// <paramref name="worldY0"/>, <paramref name="worldZ0"/>).</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        var maxX = worldX0 + Chunk.Size - 1;
        var maxZ = worldZ0 + Chunk.Size - 1;
        for (var cellX = CellOf(worldX0 - MaxReach); cellX <= CellOf(maxX + MaxReach); cellX++)
        for (var cellZ = CellOf(worldZ0 - MaxReach); cellZ <= CellOf(maxZ + MaxReach); cellZ++)
        {
            if (!TryRoll(cellX, cellZ, out _, out var cx, out var cz, out var hw)) continue;
            if (!BoxMeets(cx, cz, hw, worldX0, worldZ0, maxX, maxZ)) continue;
            if (!TryGetSite(cellX, cellZ, out var site)) continue;
            if (site.WriteTopY < worldY0 || site.BottomY > worldY0 + Chunk.Size - 1) continue;
            PyramidCells.StampSite(blocks, ref state, worldX0, worldY0, worldZ0, site);
        }
    }

    /// <summary>Every pyramid whose center lies within <paramref name="radius"/> of (<paramref name="x"/>, <paramref name="z"/>):
    /// the map's marks and the simulation's site lookups.</summary>
    public static IEnumerable<PyramidSite> SitesNear(int x, int z, int radius)
    {
        for (var cellX = CellOf(x - radius); cellX <= CellOf(x + radius); cellX++)
        for (var cellZ = CellOf(z - radius); cellZ <= CellOf(z + radius); cellZ++)
        {
            if (!TryGetSite(cellX, cellZ, out var site)) continue;
            var dx = (double)site.CenterX - x;
            var dz = (double)site.CenterZ - z;
            if (dx * dx + dz * dz <= (double)radius * radius) yield return site;
        }
    }

    /// <summary>
    /// The pyramid nearest column (<paramref name="x"/>, <paramref name="z"/>) among the cells within
    /// <paramref name="maxRings"/> Chebyshev rings of that column's own, skipping any <paramref name="skip"/> reports, or
    /// false when none is left (always false outside the Dynamic profile): <c>/locate pyramid</c> and the pyramid map.
    /// Rolling a cell is only a hash; the rolled candidates are judged nearest first, so only those nearer than the answer
    /// pay their cached site verdict. A site's center is its roll's center, so the first accepted one is the nearest. Pure
    /// and thread-safe.
    /// </summary>
    public static bool TryFindNearest(int x, int z, int maxRings, out PyramidSite site, Func<PyramidSite, bool>? skip = null)
    {
        site = null!;
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || maxRings < 0) return false;
        var homeX = CellOf(x);
        var homeZ = CellOf(z);
        var candidates = new List<(double DistanceSquared, int CellX, int CellZ)>();
        for (var cellX = homeX - maxRings; cellX <= homeX + maxRings; cellX++)
        for (var cellZ = homeZ - maxRings; cellZ <= homeZ + maxRings; cellZ++)
        {
            if (!TryRoll(cellX, cellZ, out _, out var cx, out var cz, out _)) continue;
            var dx = (double)cx - x;
            var dz = (double)cz - z;
            candidates.Add((dx * dx + dz * dz, cellX, cellZ));
        }

        candidates.Sort();
        foreach (var (_, cellX, cellZ) in candidates)
        {
            if (!TryGetSite(cellX, cellZ, out var candidate) || skip?.Invoke(candidate) == true) continue;
            site = candidate;
            return true;
        }
        return false;
    }
}
