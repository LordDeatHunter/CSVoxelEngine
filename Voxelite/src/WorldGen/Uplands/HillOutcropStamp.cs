using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// The block pass of the hill outcrops (<see cref="HillOutcrops"/>): every site that reaches the chunk writes its own
/// cells, clipped at the chunk's border. A cell above its column's ground goes into air only (a crown's leaves keep
/// theirs); a cell at or under the ground replaces the soil or rock there but never a cave's air or a fluid. Each write
/// zeroes the cell's state byte. Runs after the deep features, the cave palettes and the strata (which would otherwise
/// recolor the rock) and before the snow and the surface scatter, whose plants then stand only on the grass beside the
/// rock or on nothing at all. A pure function of position and seed.
/// </summary>
internal static class HillOutcropStamp
{
    /// <summary>
    /// The world-y band the stamp can write in a chunk column: no lower than <see cref="UplandsConfig.HillOutcropBurial"/>
    /// under the column's lowest ground (a cell deeper under its own column's ground is dropped), no higher than
    /// <see cref="OutcropShape.MaxRise"/> over the tallest ground within the neighborhood, which holds the center column
    /// of every site that reaches the chunk.
    /// </summary>
    internal static StampBand WriteBand(ColumnData column, int neighborhoodMaxHeight) =>
        new(column.MinHeight - UplandsConfig.HillOutcropBurial, neighborhoodMaxHeight + OutcropShape.MaxRise);

    /// <summary>Stamps every outcrop reaching the chunk at (<paramref name="worldX0"/>, <paramref name="worldY0"/>,
    /// <paramref name="worldZ0"/>).</summary>
    public static void Stamp(ushort[] blocks, byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        var reach = HillOutcrops.Reach;
        int maxX = worldX0 + Chunk.Size - 1, maxY = worldY0 + Chunk.Size - 1, maxZ = worldZ0 + Chunk.Size - 1;
        if (!HillOutcrops.MayReach(worldX0 - reach, worldZ0 - reach, maxX + reach, maxZ + reach)) return;

        const int cell = UplandsConfig.HillOutcropCellBlocks;
        TerrainSites.CellRange(worldX0 + Chunk.Size * 0.5f, cell, Chunk.Size * 0.5f + reach, out var minGx, out var maxGx);
        TerrainSites.CellRange(worldZ0 + Chunk.Size * 0.5f, cell, Chunk.Size * 0.5f + reach, out var minGz, out var maxGz);
        for (var gx = minGx; gx <= maxGx; gx++)
        for (var gz = minGz; gz <= maxGz; gz++)
        {
            var site = HillOutcrops.SiteAt(gx, gz);
            if (!site.Exists || site.MaxX < worldX0 || site.MinX > maxX || site.MaxZ < worldZ0 || site.MinZ > maxZ
                || site.MaxY < worldY0 || site.MinY > maxY)
                continue;
            for (var i = 0; i < site.Count; i++)
            {
                int lx = site.X[i] - worldX0, ly = site.Y[i] - worldY0, lz = site.Z[i] - worldZ0;
                if ((uint)lx >= Chunk.Size || (uint)ly >= Chunk.Size || (uint)lz >= Chunk.Size) continue;
                var index = Chunk.Idx(lx, ly, lz);
                var current = blocks[index];
                if (site.AboveGround[i] ? current != BlockType.Air : current == BlockType.Air || BlockType.IsFluid(current))
                    continue;
                blocks[index] = site.Block[i];
                if (state is not null) state[index] = 0;
            }
        }
    }
}
