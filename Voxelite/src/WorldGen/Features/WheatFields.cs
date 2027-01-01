using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.LeaningRocks;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Wild wheat fields (Dynamic only): broad, near-solid golden fields on the flat steppe and the forest's open grassland,
/// with patches of goldenrod and of tall grass, their edges fraying out into the plain grass. One candidate per
/// <see cref="WheatFieldConfig.CellBlocks"/> cell, kept at the first of its spots where most of the disc is dry,
/// level grassland (<see cref="BuildSite"/>); its outline is that disc pulled inward by a noise. Every column then asks its
/// own ground: grass with air above, no slope, no water, so a field ends at the foot of a hill and grows round whatever
/// stands in it. The field's wheat is <c>field_wheat</c>, which rarely drops any, unlike the small clumps'
/// (<see cref="WildCropGenerator"/>). A pure function of position and seed: a verdict reads the ground heights, the biome and
/// the water, never a tree, so the tree placement may ask <see cref="ClearsTree"/>.
/// </summary>
internal static class WheatFields
{
    private const int Salt = 0x57484554; // "WHET"

    private static readonly GenerationalCache<(int X, int Z), WheatFieldSite> Cache =
        new(WheatFieldConfig.CacheCapacity, WheatFieldConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), WheatFieldSite> BuildSiteFor = BuildSite;

    private static readonly ushort Wheat = ContentRegistry.RequireBlock("field_wheat").Id;
    private static readonly ushort Goldenrod = ContentRegistry.RequireBlock("goldenrod").Id;
    private static readonly ushort TallGrass = ContentRegistry.RequireBlock("tall_grass").Id;
    private static readonly ushort Grass = ContentRegistry.RequireBlock("grass").Id;

    private static FastNoiseLite _outline = null!;
    private static FastNoiseLite _goldenrod = null!;
    private static FastNoiseLite _grass = null!;

    static WheatFields() => Reseed();

    private static bool Enabled => WheatFieldConfig.Enabled && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Builds the outline and patch noises (seed offsets 811-813) from the current seed; called again by
    /// <see cref="WorldSeed.Apply(int, WorldGenProfile)"/>.</summary>
    internal static void Reseed()
    {
        _outline = TerrainGenerator.MakeNoise(811, WheatFieldConfig.OutlineFrequency);
        _goldenrod = TerrainGenerator.MakeNoise(812, WheatFieldConfig.GoldenrodFrequency);
        _grass = TerrainGenerator.MakeNoise(813, WheatFieldConfig.GrassFrequency);
    }

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply(int, WorldGenProfile)"/>, while no worldgen
    /// thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cached verdict of cell (gx, gz); <see cref="WheatFieldSite.None"/> without a field or in a Legacy
    /// world.</summary>
    internal static WheatFieldSite SiteAt(int gx, int gz) =>
        Enabled ? Cache.GetOrAdd((gx, gz), BuildSiteFor) : WheatFieldSite.None;

    /// <summary>The share of columns that grow a field's plants at (x, z), before the column's own ground is asked: 0
    /// outside every field, thinning over the last <see cref="WheatFieldConfig.FrayBlocks"/> inside an outline.</summary>
    internal static float ShareAt(int x, int z)
    {
        if (!Enabled) return 0f;
        const int cell = WheatFieldConfig.CellBlocks;
        TerrainSites.CellRange(x, cell, WheatFieldConfig.MaxRadius, out var minX, out var maxX);
        TerrainSites.CellRange(z, cell, WheatFieldConfig.MaxRadius, out var minZ, out var maxZ);
        var share = 0f;
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            var site = SiteAt(gx, gz);
            float dx = x - site.X, dz = z - site.Z;
            var d2 = dx * dx + dz * dz;
            if (d2 >= site.Radius * site.Radius) continue;
            var rim = TerrainSites.InwardWobble(site.Radius, WheatFieldConfig.OutlineWobble, _outline, x, z);
            share = Math.Max(share, MathUtils.Clamp01((rim - MathF.Sqrt(d2)) / WheatFieldConfig.FrayBlocks));
        }

        return share * WheatFieldConfig.CoreShare;
    }

    /// <summary>Whether a field at (x, z) keeps a tree from rooting there: all but the
    /// <see cref="WheatFieldConfig.TreeKeep"/> of the lowest <paramref name="relativeHash"/>.</summary>
    internal static bool ClearsTree(int x, int z, float relativeHash) =>
        relativeHash >= WheatFieldConfig.TreeKeep && ShareAt(x, z) > 0f;

    /// <summary>
    /// Stamps the fields one cell above the heightmap, into air over grass inside this chunk. Runs after the wild crops,
    /// whose clumps stay, and before the flowers and the foliage, which fill in what a field leaves open.
    /// </summary>
    internal static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        if (!Reaches(worldX0, worldZ0)) return;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var ci = (x << Chunk.SizeShift) | z;
            var height = column.Heights[ci];
            var ly = height + 1 - worldY0;
            // ly == 0 puts the ground in the chunk below, out of reach of a pure per-chunk stamp
            if (ly < 1 || ly >= Chunk.Size || TerrainGenerator.IsBeachHeight(height)) continue;
            var i = Chunk.Idx(x, ly, z);
            if (blocks[i] != BlockType.Air || blocks[Chunk.Idx(x, ly - 1, z)] != Grass) continue;
            if (column.DryTowers is { } towers && towers.Cells[ci] != DryTowers.DryTowerCell.None) continue;
            if (!IsGrassland(column.Biomes[ci]) || !SurfaceClearance.Allows(height, 1)) continue;

            var (wx, wz) = (worldX0 + x, worldZ0 + z);
            var share = ShareAt(wx, wz);
            if (share <= 0f) continue;
            var hash = SplitMix64.Hash(wx, wz, WorldGenerationConfig.Seed ^ Salt);
            var roll = SplitMix64.Unit(hash, 0);
            if (roll >= share || roll >= share * LevelShare(wx, wz, height)) continue;
            if (FeatureExclusion.Intersects(wx, wz, wx, wz) || TerrainGenerator.IsWaterColumn(wx, wz, height)) continue;
            blocks[i] = PlantAt(wx, wz, SplitMix64.Unit(hash, 1));
        }
    }

    /// <summary>Every world y <see cref="Stamp"/> can write: the one cell above a column height.</summary>
    internal static StampBand WriteBand(ColumnData column) => StampBand.AboveSurface(column);

    private static bool IsGrassland(Biome biome) => biome is Biome.Steppe or Biome.Forest;

    // Whether any field's disc meets the chunk column at (x0, z0)
    private static bool Reaches(int x0, int z0)
    {
        if (!Enabled) return false;
        const int cell = WheatFieldConfig.CellBlocks;
        const float half = Chunk.Size * 0.5f;
        TerrainSites.CellRange(x0 + half, cell, WheatFieldConfig.MaxRadius + half, out var minX, out var maxX);
        TerrainSites.CellRange(z0 + half, cell, WheatFieldConfig.MaxRadius + half, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            var site = SiteAt(gx, gz);
            float dx = site.X - Math.Clamp(site.X, x0, x0 + Chunk.SizeMask);
            float dz = site.Z - Math.Clamp(site.Z, z0, z0 + Chunk.SizeMask);
            if (dx * dx + dz * dz < site.Radius * site.Radius) return true;
        }

        return false;
    }

    // 1 on level ground, a half one block steeper, 0 on a slope
    private static float LevelShare(int x, int z, int height)
    {
        const int reach = WheatFieldConfig.SlopeReach;
        var step = Math.Max(
            Math.Max(Math.Abs(LeaningRockColumns.GroundAt(x + reach, z) - height), Math.Abs(LeaningRockColumns.GroundAt(x - reach, z) - height)),
            Math.Max(Math.Abs(LeaningRockColumns.GroundAt(x, z + reach) - height), Math.Abs(LeaningRockColumns.GroundAt(x, z - reach) - height)));
        return step <= WheatFieldConfig.MaxStep ? 1f : step == WheatFieldConfig.MaxStep + 1 ? 0.5f : 0f;
    }

    private static ushort PlantAt(int x, int z, float roll)
    {
        if (InPatch(_goldenrod.GetNoise(x, z), WheatFieldConfig.GoldenrodThreshold, roll)) return Goldenrod;
        return InPatch(_grass.GetNoise(x, z), WheatFieldConfig.GrassThreshold, roll) ? TallGrass : Wheat;
    }

    private static bool InPatch(float field, float threshold, float roll) =>
        roll < (field - threshold) / WheatFieldConfig.PatchBlend;

    /// <summary>
    /// The verdict of cell (gx, gz): the first of its rolled spots off the spawn clearing whose center is open grassland and
    /// where at least <see cref="WheatFieldConfig.MinOpenShare"/> of the points spread over the disc are dry grassland about
    /// as high.
    /// </summary>
    private static WheatFieldSite BuildSite((int X, int Z) cell)
    {
        const int size = WheatFieldConfig.CellBlocks;
        var hash = SplitMix64.Hash(cell.X, cell.Z, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= WheatFieldConfig.Chance) return WheatFieldSite.None;

        var radius = MathUtils.Lerp(WheatFieldConfig.MinRadius, WheatFieldConfig.MaxRadius,
            MathF.Pow(SplitMix64.Unit(hash, 1), WheatFieldConfig.SizeSkew));
        var clear = WheatFieldConfig.SpawnClearRadius + radius;
        for (var spot = 0; spot < WheatFieldConfig.SpotTries; spot++)
        {
            var x = cell.X * size + (int)(SplitMix64.Unit(hash, 2 + 2 * spot) * size);
            var z = cell.Z * size + (int)(SplitMix64.Unit(hash, 3 + 2 * spot) * size);
            if ((float)x * x + (float)z * z >= clear * clear && HoldsField(x, z, radius))
                return new WheatFieldSite(x, z, radius);
        }

        return WheatFieldSite.None;
    }

    // The climate of every point is asked before any ground height, which costs far more
    private static bool HoldsField(int x, int z, float radius)
    {
        const int points = WheatFieldConfig.SamplePoints;
        const int allowed = (int)(points * (1f - WheatFieldConfig.MinOpenShare));
        if (!IsOpenLand(x, z)) return false;
        Span<(int X, int Z)> open = stackalloc (int, int)[points];
        var count = 0;
        for (var k = 1; k <= points; k++)
        {
            // A sunflower spiral spreads the points evenly over the disc
            var (sin, cos) = MathF.SinCos(k * 2.3999632f);
            var r = radius * MathF.Sqrt(k / (float)points);
            var (px, pz) = (x + (int)(cos * r), z + (int)(sin * r));
            if (IsOpenLand(px, pz)) open[count++] = (px, pz);
            else if (k - count > allowed) return false;
        }

        // The land before its carvings and rock forms is near enough: every column asks its real ground again (Stamp)
        var ground = (int)TerrainGenerator.LandHeightAt(x, z);
        if (!IsDry(x, z, ground)) return false;
        var misses = points - count;
        foreach (var (px, pz) in open[..count])
        {
            var height = (int)TerrainGenerator.LandHeightAt(px, pz);
            if (Math.Abs(height - ground) <= WheatFieldConfig.MaxSampleRise && IsDry(px, pz, height)) continue;
            if (++misses > allowed) return false;
        }

        return true;
    }

    private static bool IsOpenLand(int x, int z) => TerrainGenerator.BiomeAt(x, z) switch
    {
        Biome.Steppe => true,
        Biome.Forest => TerrainGenerator.ForestOpenness(x, z) >= WheatFieldConfig.MinForestOpenness,
        _ => false,
    };

    private static bool IsDry(int x, int z, int height) =>
        !TerrainGenerator.IsBeachHeight(height) && !TerrainGenerator.IsWaterColumn(x, z, height);
}
