using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// The block pass of the big boulders (<see cref="BigBoulders"/>): every cluster that reaches the chunk writes its own
/// cells, clipped at the chunk's border. A cell above its column's ground goes into air, a tree's leaves (a crown that
/// hangs over the rock is pushed aside by it) or a lake's or river's water, never into wood or another stamp's block; a
/// cell at or under the ground replaces the soil or rock there but never a cave's air or a fluid. Each write zeroes the
/// cell's state byte. Runs with the hill outcrops, after the deep features, the cave palettes and the strata (which
/// would otherwise recolor the rock) and before the snow and the surface scatter, whose plants then grow only beside
/// it. A pure function of position and seed.
/// </summary>
internal static class BigBoulderStamp
{
    /// <summary>
    /// The world-y band the stamp can write in a chunk column: no lower than <see cref="BoulderConfig.BigBoulderBurial"/>
    /// under the column's lowest ground (a cell deeper under its own column's ground is dropped), no higher than
    /// <see cref="BoulderShape.MaxRise"/> over the tallest ground within the neighborhood, which holds the center column
    /// of every rock that reaches the chunk.
    /// </summary>
    internal static StampBand WriteBand(ColumnData column, int neighborhoodMaxHeight) =>
        new(column.MinHeight - BoulderConfig.BigBoulderBurial, neighborhoodMaxHeight + BoulderShape.MaxRise);

    /// <summary>Stamps every cluster reaching the chunk at (<paramref name="worldX0"/>, <paramref name="worldY0"/>,
    /// <paramref name="worldZ0"/>).</summary>
    public static void Stamp(ushort[] blocks, byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        int maxX = worldX0 + Chunk.Size - 1, maxY = worldY0 + Chunk.Size - 1, maxZ = worldZ0 + Chunk.Size - 1;
        BigBoulders.CellsReaching(worldX0, worldZ0, maxX, maxZ, out var minGx, out var maxGx, out var minGz, out var maxGz);
        for (var gx = minGx; gx <= maxGx; gx++)
        for (var gz = minGz; gz <= maxGz; gz++)
        {
            var site = BigBoulders.SiteAt(gx, gz);
            if (!site.Exists || site.MaxX < worldX0 || site.MinX > maxX || site.MaxZ < worldZ0 || site.MinZ > maxZ
                || site.MaxY < worldY0 || site.MinY > maxY)
                continue;
            for (var i = 0; i < site.Count; i++)
            {
                int lx = site.X[i] - worldX0, ly = site.Y[i] - worldY0, lz = site.Z[i] - worldZ0;
                if ((uint)lx >= Chunk.Size || (uint)ly >= Chunk.Size || (uint)lz >= Chunk.Size) continue;
                var index = Chunk.Idx(lx, ly, lz);
                if (!Takes(blocks[index], site.AboveGround[i])) continue;
                blocks[index] = site.Block[i];
                if (state is not null) state[index] = 0;
            }
        }
    }

    // Whether a rock cell may replace what the cell holds now
    private static bool Takes(ushort current, bool aboveGround) =>
        aboveGround
            ? current == BlockType.Air || current == TerrainGenerator.SeaBlock || TreeGenerator.IsLeaf(current)
            : current != BlockType.Air && !BlockType.IsFluid(current);
}
