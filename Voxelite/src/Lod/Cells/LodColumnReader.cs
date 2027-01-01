using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.Lod.Cells;

/// <summary>
/// Reads one chunk column of the world into far-LOD cells (<see cref="LodColumnRecord"/>). A chunk is read live when it is
/// loaded, else from the save, else filled by the world source (worldgen, an imported map, a test world), really or as it
/// looks from afar (<see cref="IWorldSource.FillDistant"/>); nothing is ever registered with the
/// <see cref="ChunkManager"/>. Thread-safe.
/// </summary>
internal sealed class LodColumnReader(ChunkManager chunks)
{
    /// <summary>
    /// The cells of column (<paramref name="cx"/>, <paramref name="cz"/>), or null when <paramref name="stopped"/> says to
    /// give up part-way. Its band runs from <see cref="LodConfig.BandDepthBlocks"/> under the lowest surface of its 3x3
    /// neighborhood up to the first all-air chunk past its highest surface plus <see cref="LodConfig.BandHeadroomBlocks"/>,
    /// then the sky islands' layer when it holds anything there: the first band's every chunk, and over it only the chunks
    /// an island of the column can write in (<see cref="UpperSkyRows"/>), or a loaded one, so the tall sky over an empty
    /// column costs nothing. <paramref name="distant"/> takes the source's distant fill where no real chunk exists.
    /// </summary>
    internal LodColumnRecord? Read(int cx, int cz, bool distant, Func<bool> stopped)
    {
        var (cyMin, ceiling) = Band(cx, cz);
        var band = new List<LodChunkCells?>();
        var filled = true;
        ChunkBlocks? blocks = null;
        for (var cy = cyMin; filled || cy * Chunk.Size <= ceiling; cy++)
        {
            if (stopped()) return null;
            blocks ??= ReadChunk(cx, cy, cz, distant);
            // Snow on a chunk's top row lies in the chunk over it, which a filled chunk's band goes on to anyway
            var above = blocks.IdSpan is [BlockType.Air] ? null : ReadChunk(cx, cy + 1, cz, distant);
            var cells = LodChunkCells.FromBlocks(blocks, above);
            band.Add(cells);
            filled = cells != null;
            blocks = above;
        }

        var skyLo = FloorDiv(WorldGenerationConfig.SkyIslandBottomY);
        var skyHi = FloorDiv(WorldGenerationConfig.SkyIslandTopY);
        var firstHi = FloorDiv(SkyIslandConfig.FirstStoreyTopY);
        var upperRows = UpperSkyRows(cx, cz, firstHi);
        var sky = new LodChunkCells?[skyHi - skyLo + 1];
        var anySky = false;
        ChunkBlocks? over = null;
        for (var cy = skyHi; cy >= Math.Max(skyLo, cyMin + band.Count); cy--)
        {
            if (stopped()) return null;
            if (cy > firstHi && (upperRows & (1UL << (cy - firstHi - 1))) == 0 && !IsLoaded(cx, cy, cz))
            {
                over = null;
                continue;
            }

            var row = ReadChunk(cx, cy, cz, distant);
            anySky |= (sky[cy - skyLo] = LodChunkCells.FromBlocks(row, over)) != null;
            over = row;
        }

        if (anySky)
        {
            while (band.Count < skyLo - cyMin) band.Add(null);
            for (var cy = Math.Max(skyLo, cyMin + band.Count); cy <= skyHi; cy++) band.Add(sky[cy - skyLo]);
        }

        while (band.Count > 0 && band[^1] == null) band.RemoveAt(band.Count - 1);
        return new LodColumnRecord(cx, cz, cyMin, band.ToArray());
    }

    // The column's band: its lowest chunk, and the height its first all-air chunk must clear
    private (int CyMin, int Ceiling) Band(int cx, int cz)
    {
        var source = chunks.WorldSource;
        var column = source.GetColumn(cx, cz);
        // The lowest surface, a funky hollow under a column's top included (ColumnData.LowestSurfaceY)
        var lowest = column.LowestSurfaceY;
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
            if (dx != 0 || dz != 0)
                lowest = Math.Min(lowest, source.GetColumn(cx + dx, cz + dz).LowestSurfaceY);

        return (FloorDiv(lowest - LodConfig.BandDepthBlocks),
            Math.Max(column.MaxHeight, column.MaxWaterLevel) + LodConfig.BandHeadroomBlocks);
    }

    /// <summary>
    /// The chunk rows over the first band (bit 0 the row just over <paramref name="firstHi"/>) that an island reaching
    /// column (<paramref name="cx"/>, <paramref name="cz"/>) can write in, its trees, ruins and flora included
    /// (<see cref="SkyIslands.Reach"/>, with a structure's height of room over it), and the rows a cloud batch over the
    /// first band fills (<see cref="SkyCloudBatches"/>).
    /// </summary>
    internal static ulong UpperSkyRows(int cx, int cz, int firstHi)
    {
        var buffer = new SkyIslandBuffer();
        Span<SkyIsland> islands = buffer;
        var x0 = cx * Chunk.Size;
        var z0 = cz * Chunk.Size;
        var count = SkyIslands.CollectIslands(x0, z0, x0 + Chunk.Size - 1, z0 + Chunk.Size - 1, islands);
        var rows = 0UL;
        for (var k = 0; k < count; k++)
        {
            SkyIslands.Reach(islands[k], out var low, out var high);
            var from = Math.Max(firstHi + 1, FloorDiv(low));
            var to = Math.Min(firstHi + 64, FloorDiv(high + StructureRegistry.MaxSize));
            for (var cy = from; cy <= to; cy++) rows |= 1UL << (cy - firstHi - 1);
        }

        // The cloud batches over the first band: a column lies in one batch cell, each slot holding at most one
        var cellX = SkyCloudBatches.CellOf(x0);
        var cellZ = SkyCloudBatches.CellOf(z0);
        for (var slot = 0; slot < SkyCloudBatches.Slots; slot++)
        {
            if (SkyCloudBatches.BatchAt(cellX, cellZ, slot) is not { } batch) continue;
            var (minX, minY, minZ, maxX, maxY, maxZ) = batch.Bounds;
            if (maxX < x0 || minX > x0 + Chunk.Size - 1 || maxZ < z0 || minZ > z0 + Chunk.Size - 1) continue;
            var from = Math.Max(firstHi + 1, FloorDiv(minY));
            var to = Math.Min(firstHi + 64, FloorDiv(maxY));
            for (var cy = from; cy <= to; cy++) rows |= 1UL << (cy - firstHi - 1);
        }
        return rows;
    }

    // Whether the chunk is loaded with its blocks, so a player's build up in the empty sky still reaches the far view
    private bool IsLoaded(int cx, int cy, int cz) =>
        chunks.Chunks.TryGetValue(cx, cy, cz, out var chunk) && chunk.IsBlockDataReady;

    /// <summary>Whether every chunk of the column's band up to its ceiling is loaded, so a scan reads it all live.</summary>
    internal bool BandLoaded(int cx, int cz)
    {
        var (cyMin, ceiling) = Band(cx, cz);
        for (var cy = cyMin; cy * Chunk.Size <= ceiling; cy++)
            if (!chunks.Chunks.TryGetValue(cx, cy, cz, out var chunk) || !chunk.IsBlockDataReady)
                return false;
        return true;
    }

    /// <summary>The cells of one loaded chunk as it stands, or false when it is not loaded.</summary>
    internal bool TryReadLoaded(int cx, int cy, int cz, out LodChunkCells? cells)
    {
        cells = null;
        if (!IsLoaded(cx, cy, cz)) return false;
        cells = LodChunkCells.FromBlocks(ReadChunk(cx, cy, cz, distant: false), ReadChunk(cx, cy + 1, cz, distant: false));
        return true;
    }

    // One chunk's blocks: live when loaded (any later write re-reports it), else saved, else filled by the source
    private ChunkBlocks ReadChunk(int cx, int cy, int cz, bool distant)
    {
        if (chunks.Chunks.TryGetValue(cx, cy, cz, out var live) && live.IsBlockDataReady)
        {
            live.TakeLodStale();
            return live.Storage;
        }

        if (chunks.SaveStore?.TryLoad(ChunkKey.Pack(cx, cy, cz), out var saved) == true)
            return saved.Storage;

        var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
        if (distant) chunks.WorldSource.FillDistant(chunk);
        else chunks.WorldSource.Fill(chunk);
        return chunk.Storage;
    }

    private static int FloorDiv(int y) => y >= 0 ? y / Chunk.Size : (y - Chunk.Size + 1) / Chunk.Size;
}
