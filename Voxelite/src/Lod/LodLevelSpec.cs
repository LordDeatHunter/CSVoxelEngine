using VoxelEngine.Chunks;

namespace VoxelEngine.Lod;

/// <summary>
/// One far-LOD ring: its cell size in blocks, its region side in blocks (a power-of-two multiple of a group, twice the
/// finer ring's), its radius in regions (the outermost ring's is its most, see <see cref="LodManager.RadiusOf"/>) and
/// the side of one mesh group (<see cref="LodGroup"/>) in blocks: a chunk, or a few where a chunk is one cell.
/// </summary>
public readonly record struct LodLevelSpec(int CellSize, int RegionBlocks, int RegionRadius, int GroupBlocks = Chunk.Size)
{
    /// <summary>Groups along a region's side.</summary>
    public int Groups => RegionBlocks / GroupBlocks;

    /// <summary>Chunk columns along a region's side.</summary>
    public int Columns => RegionBlocks / Chunk.Size;

    /// <summary>Cells along a group's side.</summary>
    public int GroupCells => GroupBlocks / CellSize;
}
