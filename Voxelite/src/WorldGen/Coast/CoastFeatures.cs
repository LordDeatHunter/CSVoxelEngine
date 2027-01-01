using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Ocean;

namespace VoxelEngine.WorldGen.Coast;

/// <summary>
/// Small features standing in the shallow water just off a Dynamic coast: skerries, sea stacks under a
/// soil cap with hanging stone drips, arches a boat passes under, and low islets. One site per
/// 2^<see cref="CoastConfig.FeatureCellShift"/>-block cell at most, kept by a hash against a regional
/// noise (whole stretches of coast have none), and only where the site's column is sea-level water
/// <see cref="CoastConfig.FeatureMinDepth"/>..<see cref="CoastConfig.FeatureMaxDepth"/> deep with a folded
/// ocean weight under <see cref="CoastConfig.FeatureMaxOceanWeight"/>: the shallow band beside land, never
/// the open sea. The coast's land biome picks the kind and the materials (frost stone and ice caps in the
/// cold, sandstone and sand islets by the desert, mud-rimmed islets by the jungle). A shape keeps
/// <see cref="CoastConfig.FeatureMargin"/> inside its cell, and a chunk lies inside one cell, so a chunk reads
/// a single site. The stamp writes only this chunk's air and source water above each column's floor.
/// </summary>
internal static class CoastFeatures
{
    private const int Shift = CoastConfig.FeatureCellShift;

    private static FastNoiseLite RegionNoise;

    private static readonly GenerationalCache<(int X, int Z, int Seed, WorldGenProfile Profile), CoastFeatureSite?> Sites =
        new(CoastConfig.FeatureCacheCapacity, CoastConfig.FeatureCacheGenerations);

    private static readonly Func<(int X, int Z, int Seed, WorldGenProfile Profile), CoastFeatureSite?> BuildFor = Build;

    private static readonly ushort TuftBlock = ContentRegistry.RequireBlock("tall_grass").Id;
    private static readonly ushort GrassBlock = ContentRegistry.RequireBlock("grass").Id;
    private static readonly ushort DirtBlock = ContentRegistry.RequireBlock("dirt").Id;

    static CoastFeatures() => Reseed();

    /// <summary>Builds the region noise from the current seed: once statically, and again by <see cref="WorldSeed.Apply"/>.</summary>
    internal static void Reseed() => RegionNoise = TerrainNoise.MakeNoise(274, CoastConfig.FeatureRegionFrequency);

    /// <summary>Every world y the stamp can write: from just above the deepest admitted floor to a snow cell over the tallest top.</summary>
    internal static StampBand WriteBand() => new(LowestFloor + 1, WorldGenerationConfig.SeaLevel + CoastConfig.FeatureMaxReach);

    // A column whose floor lies deeper than this (the sea dropping off beside a site) takes no cell, so no leg
    // reaches far down a slope and the write band stays shallow
    private const int LowestFloor = WorldGenerationConfig.SeaLevel - 2 * CoastConfig.FeatureMaxDepth;

    /// <summary>The site of cell (cellX, cellZ), or null for the many cells without one. Cached, pure.</summary>
    internal static CoastFeatureSite? SiteIn(int cellX, int cellZ) =>
        Sites.GetOrAdd((cellX, cellZ, WorldGenerationConfig.Seed, WorldSeed.Profile), BuildFor);

    private static CoastFeatureSite? Build((int X, int Z, int Seed, WorldGenProfile Profile) key)
    {
        if (key.Profile != WorldGenProfile.Dynamic || !WorldGenerationConfig.WaterEnabled) return null;
        var h = SplitMix64.Hash(key.X, key.Z, key.Seed ^ 0xC0A5);
        const int span = 1 << Shift;
        const int room = span - 2 * CoastConfig.FeatureMargin;
        var x = (key.X << Shift) + CoastConfig.FeatureMargin + (int)(SplitMix64.Unit(h, 1) * room);
        var z = (key.Z << Shift) + CoastConfig.FeatureMargin + (int)(SplitMix64.Unit(h, 2) * room);

        var region = MathUtils.SmoothStep(CoastConfig.FeatureRegionStart, CoastConfig.FeatureRegionEnd,
            RegionNoise.GetNoise(x, z));
        if (SplitMix64.Unit(h, 0) >= CoastConfig.FeatureChance * region) return null;
        if (TerrainRelief.DynamicSpawnClear(x, z) < 1f) return null;

        // The shallow band beside land: sea-level water of the admitted depth, not far out to sea
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var ci = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        if (column.Biomes[ci] != Biome.Ocean || column.WaterLevel[ci] != WorldGenerationConfig.SeaLevel) return null;
        var depth = WorldGenerationConfig.SeaLevel - column.Heights[ci];
        if (depth < CoastConfig.FeatureMinDepth || depth > CoastConfig.FeatureMaxDepth) return null;
        if (BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _) > CoastConfig.FeatureMaxOceanWeight) return null;
        // The archipelago shelf is a wadeable chain of its own; keep it open like the sea stacks do
        if (ArchipelagoShelf.Weight(x, z) > 0f) return null;
        if (MeetsRiverMouth(x, z)) return null;
        var margin = CoastConfig.FeatureMargin;
        if (FeatureExclusion.Intersects(x - margin, z - margin, x + margin, z + margin)) return null;
        // A mega arch stands here already
        if (MegaArchSites.Meets(x - margin, z - margin, x + margin, z + margin)) return null;

        var land = CoastShores.LandBiomeAt(x, z);
        return new CoastFeatureSite(x, z, KindFor(land, SplitMix64.Unit(h, 3)), land, h);
    }

    // Whether a feature round (x, z) would stand in a river's mouth and dam it: its middle and its four sides, an islet's
    // radius out
    private static bool MeetsRiverMouth(int x, int z)
    {
        const float reach = CoastConfig.IsletMaxRadius;
        return WaterBodies.InRiverMouth(x, z)
               || WaterBodies.InRiverMouth(x + reach, z) || WaterBodies.InRiverMouth(x - reach, z)
               || WaterBodies.InRiverMouth(x, z + reach) || WaterBodies.InRiverMouth(x, z - reach);
    }

    /// <summary>The feature a coast of this land biome raises for a 0..1 roll: rock stacks and arches on the
    /// temperate and cold coasts, ice-capped skerries on the frozen ones, sand islets by the warm ones and
    /// mud-rimmed islets by the jungle.</summary>
    internal static CoastFeatureKind KindFor(Biome land, float roll) => land switch
    {
        Biome.Frozen => roll < 0.45f ? CoastFeatureKind.Skerries : roll < 0.8f ? CoastFeatureKind.Stack : CoastFeatureKind.Arch,
        Biome.Desert or Biome.Savanna => roll < 0.4f ? CoastFeatureKind.Islet : roll < 0.65f ? CoastFeatureKind.Skerries
            : roll < 0.85f ? CoastFeatureKind.Stack : CoastFeatureKind.Arch,
        Biome.Jungle => roll < 0.7f ? CoastFeatureKind.Islet : CoastFeatureKind.Skerries,
        Biome.Charred => roll < 0.6f ? CoastFeatureKind.Skerries : CoastFeatureKind.Stack,
        _ => roll < 0.3f ? CoastFeatureKind.Skerries : roll < 0.6f ? CoastFeatureKind.Stack
            : roll < 0.8f ? CoastFeatureKind.Arch : CoastFeatureKind.Islet,
    };

    /// <summary>Writes this chunk's share of the coastal feature of the cell it lies in.</summary>
    internal static void Stamp(ushort[] blocks, byte[]? state, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || !WorldGenerationConfig.WaterEnabled) return;
        if (SiteIn(worldX0 >> Shift, worldZ0 >> Shift) is not { } site) return;
        var shape = new CoastFeatureShape(site);
        if (worldY0 > shape.MaxTop + 1) return;

        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var wx = worldX0 + x;
            var wz = worldZ0 + z;
            if (Math.Abs(wx - site.X) > shape.Reach || Math.Abs(wz - site.Z) > shape.Reach) continue;
            var floor = column.Heights[(x << Chunk.SizeShift) | z];
            if (floor < LowestFloor) continue;
            var top = shape.TopAt(wx, wz, floor);
            if (top <= floor) continue;
            FillColumn(blocks, state, shape, x, z, wx, wz, worldY0, floor, top);
            Decorate(blocks, site, x, z, wx, wz, worldY0, top);
        }
    }

    private static void FillColumn(ushort[] blocks, byte[]? state, in CoastFeatureShape shape, int x, int z,
        int wx, int wz, int worldY0, int floor, int top)
    {
        var from = Math.Max(0, floor + 1 - worldY0);
        var to = Math.Min(Chunk.Size - 1, top - worldY0);
        for (var ly = from; ly <= to; ly++)
        {
            var y = worldY0 + ly;
            if (!shape.IsSolid(wx, y, wz)) continue;
            var index = Chunk.Idx(x, ly, z);
            var cell = blocks[index];
            if (cell != BlockType.Air && (cell != TerrainGenerator.SeaBlock || state is not null && state[index] != 0)) continue;
            blocks[index] = MaterialAt(shape.Site, wx, y, wz, top);
        }
    }

    /// <summary>
    /// The block of a feature cell at height <paramref name="y"/> in a column whose feature top is
    /// <paramref name="top"/>: an islet wears its land cover over soil above the water and a beach rim at
    /// it; a stack's or an arch's dry top wears a soil cap; everything else is the coast's rock, broken
    /// to cobble here and there, and a frozen coast's rock is capped with ice.
    /// </summary>
    internal static ushort MaterialAt(in CoastFeatureSite site, int x, int y, int z, int top)
    {
        var sea = WorldGenerationConfig.SeaLevel;
        var below = top - y;
        if (site.Kind == CoastFeatureKind.Islet)
        {
            if (top > sea && below <= 2) return IsletCover(site.Land, below == 0);
            if (top <= sea && below == 0) return IsletRim(site.Land);
        }
        else if (site.Kind != CoastFeatureKind.Skerries && top >= sea + 3 && below <= 1)
        {
            if (site.Land == Biome.Frozen) return below == 0 ? TerrainGenerator.IceBlock : CoastShores.RockFor(site.Land);
            CoastShores.LandCover(site.Land, out var cover, out var soil);
            if (site.Land == Biome.Desert) cover = TerrainGenerator.SandBlock;
            return below == 0 ? cover : soil;
        }
        else if (site.Land == Biome.Frozen && below == 0 && top >= sea)
        {
            return TerrainGenerator.IceBlock;
        }

        var roll = SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ 0xC0A7), y & 7);
        return roll < 0.22f ? CoastShores.CobbleFor(site.Land, y) : CoastShores.RockFor(site.Land);
    }

    private static ushort IsletCover(Biome land, bool top) => land switch
    {
        Biome.Desert or Biome.Savanna => TerrainGenerator.SandBlock,
        Biome.Frozen => TerrainGenerator.PermafrostBlock,
        _ => top ? GrassBlock : DirtBlock,
    };

    private static ushort IsletRim(Biome land) => land switch
    {
        Biome.Jungle => TerrainGenerator.MudBlock,
        Biome.Frozen or Biome.Taiga => TerrainGenerator.GravelBlock,
        _ => TerrainGenerator.SandBlock,
    };

    // The cell over a dry top: snow on a cold coast, a grass tuft now and then on a grass cap. Written by
    // whichever chunk holds that cell, from the same pure top
    private static void Decorate(ushort[] blocks, in CoastFeatureSite site, int x, int z, int wx, int wz, int worldY0, int top)
    {
        var ly = top + 1 - worldY0;
        if ((uint)ly >= Chunk.Size || top < WorldGenerationConfig.SeaLevel) return;
        var index = Chunk.Idx(x, ly, z);
        if (blocks[index] != BlockType.Air) return;
        if (site.Land is Biome.Frozen or Biome.Taiga)
        {
            if (WorldGenerationConfig.SnowAndIceEnabled && SnowGenerator.HasSnow(wx, wz, SnowGenerator.ColdWeightAt(wx, wz, top)))
                blocks[index] = TerrainGenerator.SnowBlock;
            return;
        }
        if (MaterialAt(site, wx, top, wz, top) != GrassBlock) return;
        if (SplitMix64.Unit(SplitMix64.Hash(wx, wz, WorldGenerationConfig.Seed ^ 0xC0A8), 0) < CoastConfig.IsletTuftChance)
            blocks[index] = TuftBlock;
    }
}
