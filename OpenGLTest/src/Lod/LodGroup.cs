namespace VoxelEngine.Lod;

/// <summary>
/// One chunk-sized piece of a far-LOD region mesh: chunk column (<paramref name="Ci"/>, <paramref name="Cj"/>) of
/// the region, chunk <paramref name="Cy"/>, and the index ranges its faces occupy in the region's opaque and water
/// index lists (relative to each list's start). A region's groups follow its columns in Z order with the chunks
/// bottom up inside each column, so any square block of columns is one contiguous range and the visible pieces of a
/// region merge into few draws (<see cref="LodDrawRuns"/>).
/// </summary>
public readonly record struct LodGroup(byte Ci, byte Cj, short Cy, int OpaqueFirst, int OpaqueCount, int WaterFirst,
    int WaterCount);
