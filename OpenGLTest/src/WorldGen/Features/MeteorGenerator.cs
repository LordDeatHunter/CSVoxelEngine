using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Ocean;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Meteor craters: a rare bowl cut into the land, its floor lined with obsidian — the scar of an
/// old impact; several times more common in Charred land (<see cref="WorldFeatureConfig.MeteorCharredChanceFactor"/>). Decided per 2^<see cref="WorldFeatureConfig.MeteorCellShift"/>-block cell from a
/// pure hash of (cell, seed) (the center column and a radius), so every chunk the bowl crosses
/// stamps the same cells; each column is cut from its own ground down the bowl profile, so a
/// crater on a slope stays a bowl. Only the surface is cut (never fluids), and the far LOD shows
/// the pre-crater height until a column's edits lower it.
/// </summary>
public static class MeteorGenerator
{
    /// <summary>Block this generator stamps; resolved once in the static constructor.</summary>
    public static readonly ushort ObsidianBlock;

    static MeteorGenerator() => ObsidianBlock = ContentRegistry.RequireBlock("obsidian").Id;

    // Whether a rolled crater's disc, or a column beside its edge, is sea (SeaReach), cached: Stamp asks every chunk of
    // the column
    private static readonly GenerationalCache<(int X, int Z, int Radius), bool> SeaCache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z, int Radius), bool> SeaFor =
        static key => SeaReach.Meets(key.X, key.Z, key.Radius + 1);

    /// <summary>Drops every cached sea verdict (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache() => SeaCache.Clear();

    /// <summary>
    /// The crater a cell holds: its center column (jittered inside the cell) and radius, or false
    /// for the many cells without one. A pure function of the cell and the seed.
    /// </summary>
    public static bool TryGetCrater(int cellX, int cellZ, out int x, out int z, out int radius)
    {
        x = 0;
        z = 0;
        radius = 0;
        var h = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ 0x3E7E);
        var roll = (SplitMix64.Mix(h) >> 40) * (1f / (1 << 24));
        if (roll >= WorldFeatureConfig.MeteorChance * WorldFeatureConfig.MeteorCharredChanceFactor) return false;

        var span = (ulong)(1 << WorldFeatureConfig.MeteorCellShift);
        x = (cellX << WorldFeatureConfig.MeteorCellShift) + (int)(SplitMix64.Mix(h + 1) % span);
        z = (cellZ << WorldFeatureConfig.MeteorCellShift) + (int)(SplitMix64.Mix(h + 2) % span);
        // Charred land keeps the raised roll; everywhere else the roll is the plain chance, so a crater outside the
        // province is exactly the one it always was (the Charred test runs only for the rolls that need it)
        var chance = WorldFeatureConfig.MeteorChance;
        if (roll >= chance && BiomeClassifier.BiomeWeights(x, z, out _, out _) == Biome.Charred)
            chance *= WorldFeatureConfig.MeteorCharredChanceFactor;
        if (roll >= chance * TerrainErg.Retention(x, z)) return false;
        var radii = WorldFeatureConfig.MeteorMaxRadius - WorldFeatureConfig.MeteorMinRadius + 1;
        radius = WorldFeatureConfig.MeteorMinRadius + (int)(SplitMix64.Mix(h + 3) % (ulong)radii);
        if (FeatureExclusion.IntersectsDisc(x, z, radius)) return false;
        // Never on the coast (Dynamic; a Legacy world keeps its craters): the bowl is cut dry, so one meeting the sea
        // would stand as a dry pit beside its water, or an air pocket under it
        return WorldSeed.Profile != WorldGenProfile.Dynamic || !SeaCache.GetOrAdd((x, z, radius), SeaFor);
    }

    /// <summary>
    /// Cuts every crater that reaches this chunk: each column within the radius is cleared from
    /// its ground down the bowl profile, and the cell at the bowl's floor becomes obsidian. Air
    /// and fluids are never cut, and the chunk's border clips the bowl. Runs on a generation
    /// worker thread after the trees.
    /// </summary>
    public static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        var reach = WorldFeatureConfig.MeteorMaxRadius;
        var shift = WorldFeatureConfig.MeteorCellShift;
        var minCellX = (worldX0 - reach) >> shift;
        var maxCellX = (worldX0 + Chunk.Size - 1 + reach) >> shift;
        var minCellZ = (worldZ0 - reach) >> shift;
        var maxCellZ = (worldZ0 + Chunk.Size - 1 + reach) >> shift;
        for (var cellX = minCellX; cellX <= maxCellX; cellX++)
        for (var cellZ = minCellZ; cellZ <= maxCellZ; cellZ++)
        {
            if (!TryGetCrater(cellX, cellZ, out var x, out var z, out var radius)) continue;

            for (var dx = -radius; dx <= radius; dx++)
            for (var dz = -radius; dz <= radius; dz++)
            {
                var distance = MathF.Sqrt(dx * dx + dz * dz);
                if (distance > radius) continue;
                var lx = x + dx - worldX0;
                var lz = z + dz - worldZ0;
                if ((uint)lx >= Chunk.Size || (uint)lz >= Chunk.Size) continue;

                var ground = column.Heights[(lx << Chunk.SizeShift) | lz];
                var depth = (int)((radius - distance) * WorldFeatureConfig.MeteorBowlSlope);
                for (var d = 0; d < depth; d++)
                {
                    var ly = ground - d - worldY0;
                    if ((uint)ly >= Chunk.Size) continue;
                    var index = Chunk.Idx(lx, ly, lz);
                    if (blocks[index] == BlockType.Air || BlockType.IsFluid(blocks[index])) continue;
                    // The bowl's floor is the last cell the profile cuts
                    blocks[index] = d == depth - 1 ? ObsidianBlock : BlockType.Air;
                }
            }
        }
    }

    /// <summary>
    /// The world-y band <see cref="Stamp"/> can write in a chunk whose own column is
    /// <paramref name="column"/>: only columns inside the chunk are cut, each from its own ground
    /// (<c>column.Heights</c>) down to <c>ground - (depth - 1)</c>, where
    /// <c>depth = (int)((radius - distance) * MeteorBowlSlope)</c> never exceeds
    /// <c>MeteorMaxRadius * MeteorBowlSlope</c>. The ceiling and the dropped +1 keep the floor a
    /// superset whatever the float rounding.
    /// </summary>
    internal static StampBand WriteBand(ColumnData column) =>
        new(column.MinHeight
            - (int)MathF.Ceiling(WorldFeatureConfig.MeteorMaxRadius * WorldFeatureConfig.MeteorBowlSlope),
            column.MaxHeight);
}
