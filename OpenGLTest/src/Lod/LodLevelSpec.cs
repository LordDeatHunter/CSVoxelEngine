namespace VoxelEngine.Lod;

/// <summary>
/// One far-LOD ring: its cell size in blocks (one of <see cref="Cells.LodChunkCells"/>' levels), its region side in
/// blocks (a power-of-two multiple of a chunk, twice the finer ring's) and its radius in regions.
/// </summary>
public readonly record struct LodLevelSpec(int CellSize, int RegionBlocks, int RegionRadius);
