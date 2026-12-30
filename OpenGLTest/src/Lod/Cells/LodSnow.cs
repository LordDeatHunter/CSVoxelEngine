using System;
using VoxelEngine.Chunks;
using VoxelEngine.Map;

namespace VoxelEngine.Lod.Cells;

/// <summary>
/// Snow as far cells show it: a layer of it is far thinner than a cell, so the block it lies on turns to snow and the layer
/// itself to air. The land keeps its height and goes white (<see cref="LodCellRules"/> takes what is left as solid). Any
/// block the map calls a cover (<see cref="MapCellKind.Cover"/>) counts, so a wheat field colors its ground the same way. GL-free and thread-safe.
/// </summary>
internal static class LodSnow
{
    /// <summary>Whether a chunk holding <paramref name="blocks"/> has any cover in it.</summary>
    internal static bool IsIn(ChunkBlocks blocks)
    {
        foreach (var id in blocks.IdSpan)
            if (IsCover(id)) return true;
        return false;
    }

    /// <summary>
    /// Settles the snow of the chunk <paramref name="dense"/> (<see cref="Chunk.Idx"/> order) into the ground under it.
    /// In a pile of several cells only the top one is thin, the ones below it stay as solid snow. The ground in the top row takes
    /// what lies in the bottom row of <paramref name="above"/>, the chunk over it (null when there is none), as that chunk
    /// drops its own bottom layer.
    /// </summary>
    internal static void Settle(Span<ushort> dense, ChunkBlocks? above)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            for (var y = 0; y < Chunk.Size; y++)
            {
                var i = Chunk.Idx(x, y, z);
                var id = dense[i];
                if (!IsCover(id) || IsCover(Over(dense, above, x, y, z))) continue;
                dense[i] = BlockType.Air;
                if (y > 0 && IsGround(dense[i - Chunk.Size])) dense[i - Chunk.Size] = id;
            }

            var top = Chunk.Idx(x, Chunk.SizeMask, z);
            if (above != null && IsGround(dense[top]) && above.Get(Chunk.Idx(x, 0, z)) is var lying && IsCover(lying))
                dense[top] = lying;
        }
    }

    private static ushort Over(ReadOnlySpan<ushort> dense, ChunkBlocks? above, int x, int y, int z) =>
        y < Chunk.SizeMask ? dense[Chunk.Idx(x, y + 1, z)] : above?.Get(Chunk.Idx(x, 0, z)) ?? BlockType.Air;

    private static bool IsCover(ushort id) => MapColors.KindOf(id) == MapCellKind.Cover;

    private static bool IsGround(ushort id) => MapColors.KindOf(id) == MapCellKind.Solid;
}
