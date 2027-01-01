using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Spires;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Occasional ice spikes standing on the barren frozen plains: a leaning cone of ice, wide at the foot and narrowing to
/// a point, with up to <see cref="WorldGenerationConfig.IceSpikeMaxSatellites"/> shorter spikes crowded round it. Each
/// is a <see cref="SweptForm"/>, the shape the scorchlands' obsidian shards use, only thinner and smaller. Placement
/// follows the tree rule — a rare density roll thinned by lowest-hash spacing — and only the frozen biome qualifies, so
/// a spike never grows in the taiga or on a frozen sea. A pure function of (x, z) like the other generators.
/// </summary>
public static class IceSpikeGenerator
{
    private const int PlacementSalt = 0x1CE5B1;
    private const int ShapeSalt = 0x1CE5B2;

    /// <summary>The forms of one spike cluster rooted at a column, and the ground it stands on.</summary>
    internal readonly record struct Cluster(int Ground, SweptForm[] Forms);

    /// <summary>
    /// Stamps every ice spike whose cluster can intersect this chunk. Runs on a generation worker thread after the sea
    /// and before the snow, so a spike keeps its own cells and the snow pass fills only the air around it. A form
    /// writes only air above this chunk's own ground (the foot of a spike on a slope fills down to the lower
    /// neighbor), so it never replaces terrain.
    /// </summary>
    internal static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        // The caller gates this on SnowAndIceEnabled, so the body has no toggle of its own.
        const int R = WorldGenerationConfig.IceSpikeReachBlocks;

        for (var tx = worldX0 - R; tx < worldX0 + Chunk.Size + R; tx++)
        for (var tz = worldZ0 - R; tz < worldZ0 + Chunk.Size + R; tz++)
        {
            if (!TryGetSpike(tx, tz, out var cluster)) continue;
            foreach (var form in cluster.Forms)
                StampForm(form, blocks, column, worldX0, worldY0, worldZ0);
        }
    }

    private static void StampForm(in SweptForm form, ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        if (form.Top < worldY0) return;
        var (minX, minZ, maxX, maxZ) = form.Box;
        var yTop = Math.Min(form.Top, worldY0 + Chunk.Size - 1);
        for (var x = Math.Max(minX, worldX0); x <= Math.Min(maxX, worldX0 + Chunk.Size - 1); x++)
        for (var z = Math.Max(minZ, worldZ0); z <= Math.Min(maxZ, worldZ0 + Chunk.Size - 1); z++)
        {
            var lx = x - worldX0;
            var lz = z - worldZ0;
            var ground = column.Heights[VoxelCoords.ColumnIndex(lx, lz)];
            for (var y = Math.Max(worldY0, ground + 1); y <= yTop; y++)
            {
                var i = Chunk.Idx(lx, y - worldY0, lz);
                if (blocks[i] == BlockType.Air && form.Contains(x, y, z)) blocks[i] = TerrainGenerator.IceBlock;
            }
        }
    }

    /// <summary>
    /// The world-y band <see cref="Stamp"/> can write in a chunk whose own column is <paramref name="column"/>: only air
    /// above that column's ground, up to the tallest cluster rooted on the neighborhood's highest ground.
    /// </summary>
    internal static StampBand WriteBand(ColumnData column, int neighborhoodMaxHeight) =>
        new(column.MinHeight + 1, neighborhoodMaxHeight + WorldGenerationConfig.IceSpikeMaxHeight);

    /// <summary>Whether any spike's form covers column (x, z), root or not.</summary>
    internal static bool Covers(int x, int z)
    {
        const int R = WorldGenerationConfig.IceSpikeReachBlocks;
        for (var tx = x - R; tx <= x + R; tx++)
        for (var tz = z - R; tz <= z + R; tz++)
        {
            if (!TryGetSpike(tx, tz, out var cluster)) continue;
            foreach (var form in cluster.Forms)
                if (form.MayCover(x, z)) return true;
        }

        return false;
    }

    /// <summary>
    /// Whether (x, z) roots a spike cluster, and its forms. Placement (density roll + lowest-hash spacing +
    /// frozen-biome ground rules) uses one hash stream; the shape uses another.
    /// </summary>
    internal static bool TryGetSpike(int x, int z, out Cluster cluster)
    {
        cluster = default;
        var own = PlacementHash(x, z);
        if (own >= WorldGenerationConfig.IceSpikeChance)
            return false;

        var s = WorldGenerationConfig.IceSpikeSpacingRadius;
        for (var dx = -s; dx <= s; dx++)
        for (var dz = -s; dz <= s; dz++)
        {
            if (dx == 0 && dz == 0) continue;
            if (PlacementHash(x + dx, z + dz) < own)
                return false;
        }

        // After the hashes: every column in reach of a chunk is asked, and nearly all fail the roll
        if (TerrainGenerator.BiomeAt(x, z) != Biome.Frozen || FeatureExclusion.Intersects(x, z, x, z))
            return false;

        var column = ColumnCache.Get(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z));
        var li = VoxelCoords.ColumnIndex(VoxelCoords.WorldToLocal(x), VoxelCoords.WorldToLocal(z));
        var ground = column.Heights[li];
        if (TerrainGenerator.IsWaterColumn(x, z, ground))
            return false;

        var hash = SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ ShapeSalt);
        var height = WorldGenerationConfig.IceSpikeMinHeight
                     + (int)(SplitMix64.Unit(hash, 0) * (WorldGenerationConfig.IceSpikeMaxHeight - WorldGenerationConfig.IceSpikeMinHeight + 1));
        if (!SurfaceClearance.Allows(ground, height)) return false;

        cluster = new Cluster(ground, FormsAt(x, z, ground, height, hash));
        return true;
    }

    // The main spike, then its satellites: each a cone leaning away from a hashed direction, the satellites shorter,
    // thinner and set a little way out from the main foot
    private static SweptForm[] FormsAt(int x, int z, int ground, int height, ulong hash)
    {
        var satellites = (int)(SplitMix64.Unit(hash, 1) * (WorldGenerationConfig.IceSpikeMaxSatellites + 1));
        var forms = new SweptForm[1 + satellites];
        var cx = x + 0.5f;
        var cz = z + 0.5f;
        forms[0] = Spike(cx, cz, ground, height, WorldGenerationConfig.IceSpikeMinRadius,
            WorldGenerationConfig.IceSpikeMaxRadius, hash, 2);
        for (var i = 0; i < satellites; i++)
        {
            var salt = 10 + i * 8;
            var (sin, cos) = MathF.SinCos(SplitMix64.Unit(hash, salt) * MathF.Tau);
            var offset = MathUtils.Lerp(WorldGenerationConfig.IceSpikeSatelliteMinOffset,
                WorldGenerationConfig.IceSpikeSatelliteMaxOffset, SplitMix64.Unit(hash, salt + 1));
            var share = MathUtils.Lerp(WorldGenerationConfig.IceSpikeSatelliteMinHeightShare,
                WorldGenerationConfig.IceSpikeSatelliteMaxHeightShare, SplitMix64.Unit(hash, salt + 2));
            forms[1 + i] = Spike(cx + cos * offset, cz + sin * offset, ground, Math.Max(2, (int)(height * share)),
                WorldGenerationConfig.IceSpikeSatelliteMinRadius, WorldGenerationConfig.IceSpikeSatelliteMaxRadius, hash,
                salt + 3);
        }

        return forms;
    }

    // One cone rising from just under the ground, leaning a hashed share of its height toward a hashed heading
    private static SweptForm Spike(float x, float z, int ground, int height, float minRadius, float maxRadius, ulong hash, int salt)
    {
        var radius = MathUtils.Lerp(minRadius, maxRadius, SplitMix64.Unit(hash, salt));
        var (sin, cos) = MathF.SinCos(SplitMix64.Unit(hash, salt + 1) * MathF.Tau);
        var lean = WorldGenerationConfig.IceSpikeMaxLeanShare * height * SplitMix64.Unit(hash, salt + 2);
        return new SweptForm(x, z, ground - 1, height, cos * lean, sin * lean, WorldGenerationConfig.IceSpikeCurve, radius,
            WorldGenerationConfig.IceSpikeTipRadius, WorldGenerationConfig.IceSpikeTaper, WorldGenerationConfig.IceSpikeSkirt,
            cos, sin, 1f, 1f, SplitMix64.Mix(hash + (ulong)salt));
    }

    private static float PlacementHash(int x, int z)
    {
        var h = SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ PlacementSalt);
        return (SplitMix64.Mix(h + 0x9E3779B97F4A7C15UL) >> 40) * (1f / (1 << 24));
    }
}
