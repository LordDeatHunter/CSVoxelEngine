using System;
using VoxelEngine.WorldGen.Caves;
using Stage = VoxelEngine.WorldGen.WorldgenStageTimer.Stage;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// The overworld's ore veins, stamped back to back over the carved stone by <see cref="ChunkTerrainFill"/>:
/// malachite, coal, hematite, tin, the <see cref="LayeredOres"/> and the frostburn, in that order, each over the stone the ones
/// before it left. They share one <see cref="OreHostScan"/> of the chunk (PERF G14) instead of each scanning all
/// its cells for hosts; the output is bit for bit what each deposit's own <c>Stamp</c> writes in the same order.
/// </summary>
internal static class OreVeins
{
    /// <summary>
    /// Stamps every enabled vein ore into the chunk at world origin (<paramref name="worldX0"/>,
    /// <paramref name="lowerBoundY"/>, <paramref name="worldZ0"/>). Each ore's richness follows
    /// <paramref name="caves"/>, the chunk's cave biome map (a per-cell threshold shift; null keeps the plain field);
    /// the frostburn follows the surface biomes of <paramref name="column"/>. <paramref name="timer"/> charges the scan
    /// and each ore to its stage.
    /// </summary>
    public static void Stamp(ushort[] blocks, int worldX0, int lowerBoundY, int worldZ0, CaveBiomeMap? caves,
        ColumnData column, WorldgenStageTimer? timer)
    {
        Span<uint> rows = stackalloc uint[OreHostScan.RowCount];
        var hosts = new OreHostScan(blocks, rows);
        timer?.Mark(Stage.OreHosts);

        if (WorldGenerationConfig.MalachiteEnabled)
            MalachiteGenerator.Stamp(blocks, worldX0, lowerBoundY, worldZ0, caves, hosts);
        timer?.Mark(Stage.Malachite);

        // Coal's two host rocks let it also fill desert sandstone
        if (WorldGenerationConfig.CoalEnabled)
            CoalGenerator.Stamp(blocks, worldX0, lowerBoundY, worldZ0, caves, hosts);
        timer?.Mark(Stage.Coal);

        // Deep stone only: a chunk whose floor is above the ceiling holds no host, so skipping the call is
        // bit-identical and saves building its mask on every shallower chunk
        if (WorldGenerationConfig.HematiteEnabled && lowerBoundY <= WorldGenerationConfig.HematiteMaxY)
            HematiteGenerator.Stamp(blocks, worldX0, lowerBoundY, worldZ0, caves, hosts);
        timer?.Mark(Stage.Hematite);

        if (WorldGenerationConfig.TinEnabled && lowerBoundY <= WorldGenerationConfig.TinMaxY)
            TinGenerator.Stamp(blocks, worldX0, lowerBoundY, worldZ0, caves, hosts);
        timer?.Mark(Stage.Tin);

        // The progression deposits (fireclay, lead, silver, gold), each in its own Y band over the stone the ores
        // above left. Dynamic worlds only: a Legacy world keeps generating exactly what it did when it was saved
        if (WorldSeed.Profile == WorldGenProfile.Dynamic)
            LayeredOres.Stamp(blocks, worldX0, lowerBoundY, worldZ0, caves, hosts);
        timer?.Mark(Stage.LayeredOres);

        // The cooling metal under the cold lands, the same Dynamic-only gate
        if (WorldSeed.Profile == WorldGenProfile.Dynamic && FrostburnGenerator.Overlaps(lowerBoundY))
            FrostburnGenerator.Stamp(blocks, worldX0, lowerBoundY, worldZ0, column.Biomes, hosts);
        timer?.Mark(Stage.Frostburn);
    }
}
