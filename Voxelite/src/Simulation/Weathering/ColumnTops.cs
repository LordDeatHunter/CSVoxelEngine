using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.Simulation.Weathering;

/// <summary>
/// Finds the exposed top of a world column, the cell falling weather lands on, without a heightmap and without
/// scanning the air: from under the cloud slab (<see cref="WorldGenerationConfig.CloudSlabBottomY"/>, where weather
/// falls from) or the highest loaded chunk of the column if that is lower, down through whole chunks of air at one
/// palette read each, to the first non-air cell. A column it cannot judge (a chunk on the way not loaded, or a highest
/// loaded chunk that is not all air, so what stands over it is unknown) has no top, and neither has one that reaches into
/// the clouds (a great mountain range), where no weather falls. Main thread only.
/// </summary>
public static class ColumnTops
{
    private const int CloudChunkY = (WorldGenerationConfig.CloudSlabBottomY - 1) >> Chunk.SizeShift;

    /// <summary>
    /// The first non-air cell of column (x, z) from under the clouds down, its id and state, searched from the chunk
    /// height <paramref name="focusChunkY"/> (a player's) up to the clouds and down at most
    /// <paramref name="depthChunks"/> chunks under it. False when the column cannot be judged or holds only air.
    /// </summary>
    public static bool TryFind(ChunkManager chunks, int x, int z, int focusChunkY, int depthChunks,
        out int y, out ushort id, out byte state)
    {
        y = 0;
        id = 0;
        state = 0;
        var cx = x >> Chunk.SizeShift;
        var cz = z >> Chunk.SizeShift;
        var cy = Math.Min(focusChunkY, CloudChunkY);
        if (!TryChunk(chunks, cx, cy, cz, out var chunk)) return false;
        while (cy < CloudChunkY && TryChunk(chunks, cx, cy + 1, cz, out var up))
        {
            cy++;
            chunk = up;
        }
        // Under the cloud chunk the highest loaded chunk must be all air, or something unseen may stand over the column
        if (cy < CloudChunkY && !IsAir(chunk)) return false;

        var lx = x & Chunk.SizeMask;
        var lz = z & Chunk.SizeMask;
        if (cy == CloudChunkY && ReachesClouds(chunk, lx, lz)) return false;

        var startY = cy == CloudChunkY ? WorldGenerationConfig.CloudSlabBottomY - 1 : int.MaxValue;
        for (var floor = focusChunkY - depthChunks; cy >= floor; cy--)
        {
            if (!TryChunk(chunks, cx, cy, cz, out chunk)) return false;
            if (IsAir(chunk)) continue;
            var baseY = cy << Chunk.SizeShift;
            for (var wy = Math.Min(startY, baseY + Chunk.SizeMask); wy >= baseY; wy--)
            {
                var found = chunk.GetLocalBlock(lx, wy - baseY, lz);
                if (found == 0) continue;
                y = wy;
                id = found;
                state = chunk.GetLocalState(lx, wy - baseY, lz);
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether the chunk <see cref="TryFind"/> starts from is loaded in chunk column (cx, cz): without it no
    /// column there has a top.</summary>
    public static bool IsLoaded(ChunkManager chunks, int cx, int cz, int focusChunkY) =>
        TryChunk(chunks, cx, Math.Min(focusChunkY, CloudChunkY), cz, out _);

    // Whether anything but cloud stands in the clouds' rows, or right under them
    private static bool ReachesClouds(Chunk chunk, int lx, int lz)
    {
        const int baseY = CloudChunkY << Chunk.SizeShift;
        for (var ly = WorldGenerationConfig.CloudSlabBottomY - 1 - baseY; ly < Chunk.Size; ly++)
        {
            var id = chunk.GetLocalBlock(lx, ly, lz);
            if (id != BlockType.Air && id != CloudPatchGenerator.CloudBlock) return true;
        }
        return false;
    }

    private static bool TryChunk(ChunkManager chunks, int cx, int cy, int cz, out Chunk chunk) =>
        chunks.Chunks.TryGetValue(new Vector3(cx, cy, cz), out chunk!) && chunk.IsBlockDataReady;

    // Whether the chunk holds nothing but air: its palette (or uniform id) names no other block
    private static bool IsAir(Chunk chunk) => chunk.Storage.IdSpan.IndexOfAnyExcept((ushort)0) < 0;
}
