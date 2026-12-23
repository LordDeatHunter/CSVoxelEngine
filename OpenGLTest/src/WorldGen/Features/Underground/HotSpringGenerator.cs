using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Ocean;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// Hot springs: a sulfur-floored bowl of water in a cold biome. Decided per
/// 2^<see cref="WorldFeatureConfig.SpringCellShift"/>-block cell from a pure hash of (cell, seed) and
/// <see cref="TerrainGenerator.ColdWeight"/> at the site's center, and cached per cell, so the carve, the freeze
/// exemption, the far LOD's water and every exclusion (<see cref="Meets"/>) read the same <see cref="HotSpringSite"/>.
/// The site's level is one under the lowest ground of the columns just outside its water, so the water never stands over
/// the ground beside it; a site whose footprint meets the sea, a lake, a river, a wetland or a tarn, or holds ground
/// higher over the water than its bank is wide (a slope) is tried again smaller and refused when even the smallest
/// does not fit. The floor of every
/// water column is <c>sulfur_block</c> (<see cref="StampFloor"/>), and it is the sulfur, not the site, that heats the
/// water once the world is running (<see cref="BlockType.HeatReach"/>).
/// </summary>
public static class HotSpringGenerator
{
    private const int Salt = 0x5F1D;

    /// <summary>The block a spring's floor is made of.</summary>
    public static readonly ushort SulfurBlock = ContentRegistry.RequireBlock("sulfur_block").Id;

    // The farthest a footprint reaches from its center (a twin's bowl reaches under twice the main radius past it)
    private static readonly int MaxReach = (int)MathF.Ceiling(
        WorldFeatureConfig.SpringMaxRadius * (1f + WorldFeatureConfig.SpringLobing) * 2f + WorldFeatureConfig.SpringRimJitter
        + WorldFeatureConfig.SpringBankWidth + WorldFeatureConfig.SpringMaxRadius * WorldFeatureConfig.SpringBankPerRadius) + 1;

    private static readonly GenerationalCache<(int X, int Z), HotSpringSite?> Cache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), HotSpringSite?> BuildFor = static cell => Build(cell.X, cell.Z);

    /// <summary>Drops every cached spring (<see cref="WorldSeed.Apply(int, WorldGenProfile)"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The spring whose footprint (water and bank) holds the column (x, z), if any. A pure function of (x, z)
    /// and the seed.</summary>
    public static bool TryGetSite(int x, int z, out HotSpringSite site)
    {
        var shift = WorldFeatureConfig.SpringCellShift;
        for (var cellX = (x - MaxReach) >> shift; cellX <= (x + MaxReach) >> shift; cellX++)
        for (var cellZ = (z - MaxReach) >> shift; cellZ <= (z + MaxReach) >> shift; cellZ++)
        {
            var spring = SpringOf(cellX, cellZ);
            if (spring is null || Math.Abs(x - spring.X) > spring.Reach || Math.Abs(z - spring.Z) > spring.Reach
                || !spring.InFootprint(x, z)) continue;
            site = spring;
            return true;
        }
        site = null!;
        return false;
    }

    /// <summary>Whether the column (x, z) lies in a spring's footprint (its water or its bank).</summary>
    public static bool IsSite(int x, int z) => TryGetSite(x, z, out _);

    /// <summary>Whether the column (x, z) holds a spring's water.</summary>
    public static bool IsPond(int x, int z) => TryGetSite(x, z, out var site) && site.IsWater(x, z);

    /// <summary>Whether any spring's footprint (water and bank) can meet the inclusive world box: the one call a
    /// feature that must keep off a spring asks (an anomaly, a desert rock, a frost crack, an igloo), and a chunk column
    /// it is false for asks none of its columns.</summary>
    public static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        var shift = WorldFeatureConfig.SpringCellShift;
        for (var cellX = (minX - MaxReach) >> shift; cellX <= (maxX + MaxReach) >> shift; cellX++)
        for (var cellZ = (minZ - MaxReach) >> shift; cellZ <= (maxZ + MaxReach) >> shift; cellZ++)
        {
            var spring = SpringOf(cellX, cellZ);
            if (spring is not null && spring.X + spring.Reach >= minX && spring.X - spring.Reach <= maxX
                && spring.Z + spring.Reach >= minZ && spring.Z - spring.Reach <= maxZ) return true;
        }
        return false;
    }

    /// <summary>
    /// Lays the sulfur floor: the top cell of every spring water column in this chunk becomes <see cref="SulfurBlock"/>,
    /// and the cell under it too where the water stands two or more deep, so a cut shows a crust. Writes only this
    /// chunk's own cells and reads only the column data and the pure site.
    /// </summary>
    internal static void StampFloor(ushort[] blocks, ColumnData column, int worldX0, int lowerBoundY, int worldZ0)
    {
        if (!Meets(worldX0, worldZ0, worldX0 + Chunk.SizeMask, worldZ0 + Chunk.SizeMask)) return;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = (x << Chunk.SizeShift) | z;
            var height = column.Heights[i];
            var level = column.WaterLevel[i];
            if (height >= level || height < lowerBoundY - 1 || height - 1 >= lowerBoundY + Chunk.Size) continue;
            if (!TryGetSite(worldX0 + x, worldZ0 + z, out var site) || site.Level != level
                || !site.IsWater(worldX0 + x, worldZ0 + z)) continue;
            var crust = level - height >= 2 ? 2 : 1;
            for (var d = 0; d < crust; d++)
            {
                var y = height - d - lowerBoundY;
                if (y is >= 0 and < Chunk.Size) blocks[Chunk.Idx(x, y, z)] = SulfurBlock;
            }
        }
    }

    /// <summary>The spring the 2^<see cref="WorldFeatureConfig.SpringCellShift"/>-block cell (cellX, cellZ) holds, or
    /// null. A pure function of the cell and the seed.</summary>
    public static HotSpringSite? SiteInCell(int cellX, int cellZ) =>
        WorldFeatureConfig.HotSpringsEnabled ? SpringOf(cellX, cellZ) : null;

    private static HotSpringSite? SpringOf(int cellX, int cellZ) => Cache.GetOrAdd((cellX, cellZ), BuildFor);

    // A cell's spring: its center jittered inside the cell, gated on the center's cold (WorldFeatureConfig.SpringMinCold),
    // its footprint kept off the big features, the volcanoes, the sea and all surface water, and its level measured off
    // the ground round the water
    private static HotSpringSite? Build(int cellX, int cellZ)
    {
        var h = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        if ((SplitMix64.Mix(h) >> 40) * (1f / (1 << 24)) >= WorldFeatureConfig.SpringChance) return null;

        var span = (ulong)(1 << WorldFeatureConfig.SpringCellShift);
        var x = (cellX << WorldFeatureConfig.SpringCellShift) + (int)(SplitMix64.Mix(h + 1) % span);
        var z = (cellZ << WorldFeatureConfig.SpringCellShift) + (int)(SplitMix64.Mix(h + 2) % span);
        if (TerrainGenerator.ColdWeight(x, z) < WorldFeatureConfig.SpringMinCold) return null;
        // A spring is a cold land feature: never in the scorchlands or the desert, whatever its altitude's cold
        if (TerrainGenerator.BiomeWeights(x, z, out _, out _) is Biome.Charred or Biome.Desert or Biome.Ocean) return null;

        // The rolled size first, then smaller ones until a bowl fits the ground or none is left
        var hash = SplitMix64.Mix(h + 3);
        for (var radius = HotSpringSite.RolledRadius(hash); ; radius *= WorldFeatureConfig.SpringShrinkStep)
        {
            radius = MathF.Max(radius, WorldFeatureConfig.SpringMinRadius);
            var site = new HotSpringSite(x, z, hash, radius);
            var fit = Fit(site);
            if (fit != Verdict.Steep)
                return fit == Verdict.Fits ? site : null;
            if (radius <= WorldFeatureConfig.SpringMinRadius) return null;
        }
    }

    private enum Verdict
    {
        Fits,
        Steep,
        Refused,
    }

    // Whether the site fits its ground, setting its level if so: its footprint clear of the big features, the volcanoes,
    // the sea and all surface water (Refused, whatever the size), and no ground in it standing over the water by more
    // than its bank can climb (Steep: a smaller bowl may still fit)
    private static Verdict Fit(HotSpringSite site)
    {
        var (x, z, reach) = (site.X, site.Z, site.Reach);
        if (FeatureExclusion.Intersects(x - reach, z - reach, x + reach, z + reach)
            || VolcanoSites.IntersectsConeDisc(x, z, reach)) return Verdict.Refused;
        if (WorldSeed.Profile == WorldGenProfile.Dynamic && SeaReach.Meets(x, z, reach + 1)) return Verdict.Refused;

        // The ground just outside the water (a column 4-adjacent to a water column) sets the level; every footprint
        // column must be dry land and none may stand too far over the water
        var lowRim = int.MaxValue;
        var high = int.MinValue;
        for (var cx = x - reach; cx <= x + reach; cx++)
        for (var cz = z - reach; cz <= z + reach; cz++)
        {
            if (!site.InFootprint(cx, cz)) continue;
            if (!IsDryLand(cx, cz)) return Verdict.Refused;
            var ground = (int)TerrainGenerator.LandHeight(cx, cz, out _, out _, out _, out _);
            high = Math.Max(high, ground);
            if (!site.IsWater(cx, cz) && (site.IsWater(cx - 1, cz) || site.IsWater(cx + 1, cz)
                                          || site.IsWater(cx, cz - 1) || site.IsWater(cx, cz + 1)))
                lowRim = Math.Min(lowRim, ground);
        }
        if (lowRim == int.MaxValue) return Verdict.Refused;
        // The water's top cell is level with the lowest rim's top cell, so the surface meets the shore there and stands
        // under it everywhere else (a rim never lower than the water, so nothing spills)
        var level = lowRim;
        if (high - level > site.BankWidth) return Verdict.Steep;
        site.SetLevel(level);
        return Verdict.Fits;
    }

    // Land no sea, lake, river, wetland pool or tarn reaches: the spring is carved after those and its level must be
    // the only water here
    private static bool IsDryLand(int x, int z)
    {
        if (WildMassifs.TarnAt(x, z, out _, out _)) return false;
        var oceanWeight = BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _);
        var biome = BiomeClassifier.WeightsForOcean(x, z, oceanWeight, out _, out _, out _, out var swamp, out var mangrove);
        if (biome == Biome.Ocean || swamp > 0f || mangrove > 0f) return false;
        if (!WaterBodies.CanHoldSurfaceWater(biome)) return true;
        WaterBodies.SampleSurfaceWater(x, z, oceanWeight, out var lakeWeight, out _, out _, out var riverWeight,
            out _, out _, out var ravineGuard, out _);
        return lakeWeight <= 0f && riverWeight <= 0f && ravineGuard <= 0f;
    }
}
