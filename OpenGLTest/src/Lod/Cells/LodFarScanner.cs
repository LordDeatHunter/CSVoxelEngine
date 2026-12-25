using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Streaming;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.Lod.Cells;

/// <summary>
/// Passively scans the world out to the far LOD's outer ring (plans/LOD.md): one lowest-priority thread walks chunk
/// columns nearest-first around every focus and records each one's cells in the <see cref="LodCellStore"/>. A chunk
/// is read live when it is loaded, else from the save, else filled by the world source (worldgen, an imported map, a
/// test world), so the record is always the world's real, final blocks; nothing is ever registered with the
/// <see cref="ChunkManager"/>. Columns inside the near ring wait until its chunk workers have loaded it, so the scanner
/// reads those instead of generating them twice. Chunks edited after their column was scanned are re-read first
/// (<see cref="CellWriteHook.LodStale"/>). Must be stopped and joined before <see cref="WorldSeed"/> changes.
/// </summary>
internal sealed class LodFarScanner
{
    /// <summary>The outer ring's reach in chunk columns: every column a far-LOD region can draw.</summary>
    internal static readonly int RadiusColumns =
        LodRegion.Levels[^1].RegionBlocks * (LodRegion.Levels[^1].RegionRadius + 1) / Chunk.Size;

    // Column offsets within RadiusColumns, nearest first
    private static readonly (int dx, int dz)[] SortedOffsets = BuildSortedOffsets();

    private readonly LodCellStore _store;
    private readonly ChunkManager _chunks;
    private readonly StreamingFocus _focus;
    private readonly Func<bool> _nearRingComplete;
    private readonly System.Collections.Concurrent.ConcurrentQueue<Chunk> _stale = new();
    private readonly ManualResetEventSlim _wake = new(false);
    private Thread? _thread;
    private volatile bool _running;
    // Set by Stop: a column part-way through its band drops out between two chunk reads instead of finishing, so a
    // lowest-priority scan on a busy machine still joins in time
    private volatile bool _stopRequested;

    // Per focus: the first offset that may still be unscanned, reset when the focus set changes
    private Vector3[] _cursorFoci = [];
    private int[] _cursors = [];
    private int _nextFocus;

    internal LodFarScanner(LodCellStore store, ChunkManager chunks, StreamingFocus focus, Func<bool> nearRingComplete)
    {
        _store = store;
        _chunks = chunks;
        _focus = focus;
        _nearRingComplete = nearRingComplete;
    }

    /// <summary>Hands this scanner every chunk a write makes stale (<see cref="CellWriteHook.LodStale"/>).</summary>
    internal void Enqueue(Chunk chunk)
    {
        _stale.Enqueue(chunk);
        _wake.Set();
    }

    internal void Start()
    {
        if (_thread != null) return;
        _running = true;
        _stopRequested = false;
        _thread = new Thread(Loop) { IsBackground = true, Name = "LodScan" };
        _thread.Start();
    }

    /// <summary>Stops the thread, joins it and writes what changed; false when it did not stop in time.</summary>
    internal bool Stop()
    {
        if (_thread == null) return true;
        _running = false;
        _stopRequested = true;
        _wake.Set();
        if (!_thread.Join(SaveConfig.WorkerStopJoinTimeoutMs)) return false;
        _thread = null;
        _store.SaveDirty();
        return true;
    }

    private void Loop()
    {
        WorkerPriority.Lower(ThreadPriority.Lowest);
        var sinceSave = Stopwatch.StartNew();
        while (_running)
        {
            try
            {
                bool worked;
                using (TraceRecorder.Zone("lodScan"))
                {
                    worked = RefreshStale();
                    worked |= ScanNext();
                }

                if (sinceSave.Elapsed.TotalSeconds >= LodConfig.ScannerSaveIntervalSeconds)
                {
                    _store.SaveDirty();
                    _store.EvictBeyond(_focus.Chunks, RadiusColumns);
                    sinceSave.Restart();
                }

                if (worked) continue;
                _wake.Wait(LodConfig.ScannerIdleMs);
                _wake.Reset();
            }
            catch (Exception e)
            {
                Log.WriteLine($"[lod] scan failed: {e}");
                _wake.Wait(1000);
                _wake.Reset();
            }
        }
    }

    /// <summary>Re-reads every chunk written since its column was scanned. Returns whether there was any.</summary>
    internal bool RefreshStale()
    {
        var any = false;
        while (_stale.TryDequeue(out var chunk))
        {
            any = true;
            chunk.TakeLodStale();
            var p = chunk.Position;
            _store.ReplaceChunk((int)p.X, (int)p.Y, (int)p.Z, LodChunkCells.FromBlocks(chunk.Storage));
        }

        return any;
    }

    // Scans the nearest unscanned column of the next focus in turn. Returns whether it scanned one.
    private bool ScanNext()
    {
        var foci = _focus.Chunks;
        if (foci.Length == 0) return false;
        if (!ReferenceEquals(foci, _cursorFoci))
        {
            _cursorFoci = foci;
            _cursors = new int[foci.Length];
            _nextFocus = 0;
        }

        for (var tried = 0; tried < foci.Length; tried++)
        {
            var f = (_nextFocus + tried) % foci.Length;
            if (!ScanNextAround((int)foci[f].X, (int)foci[f].Z, ref _cursors[f])) continue;
            _nextFocus = (f + 1) % foci.Length;
            return true;
        }

        return false;
    }

    private bool ScanNextAround(int fx, int fz, ref int cursor)
    {
        var nearReady = _nearRingComplete();
        for (var i = cursor; i < SortedOffsets.Length; i++)
        {
            var (dx, dz) = SortedOffsets[i];
            if (_store.TryGet(fx + dx, fz + dz, out _))
            {
                if (i == cursor) cursor++;
                continue;
            }

            // Inside the near ring the chunk workers come first: a column waits until they have loaded its band, which
            // it then reads live, so the scanner keeps pace with them and never generates their chunks itself
            if (!nearReady && dx * dx + dz * dz <= StreamingConfig.ChunkRadiusSq && !BandLoaded(fx + dx, fz + dz))
                continue;
            ScanColumn(fx + dx, fz + dz);
            if (i == cursor) cursor++;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Records column (<paramref name="cx"/>, <paramref name="cz"/>): its band runs from
    /// <see cref="LodConfig.BandDepthBlocks"/> under the lowest surface of its 3x3 neighborhood up to the first all-air
    /// chunk past its highest surface plus <see cref="LodConfig.BandHeadroomBlocks"/>, then the sky islands' layer when
    /// it holds anything there: the first band's every chunk, and over it only the chunks an island of the column can
    /// write in (<see cref="UpperSkyRows"/>), or a loaded one, so the tall sky over an empty column costs nothing.
    /// </summary>
    internal void ScanColumn(int cx, int cz)
    {
        var (cyMin, ceiling) = Band(cx, cz);
        var chunks = new List<LodChunkCells?>();
        var filled = true;
        for (var cy = cyMin; filled || cy * Chunk.Size <= ceiling; cy++)
        {
            if (_stopRequested) return;
            var cells = Read(cx, cy, cz);
            chunks.Add(cells);
            filled = cells != null;
        }

        var skyLo = FloorDiv(WorldGenerationConfig.SkyIslandBottomY);
        var skyHi = FloorDiv(WorldGenerationConfig.SkyIslandTopY);
        var firstHi = FloorDiv(SkyIslandConfig.FirstStoreyTopY);
        var upperRows = UpperSkyRows(cx, cz, firstHi);
        var sky = new LodChunkCells?[skyHi - skyLo + 1];
        var anySky = false;
        for (var cy = Math.Max(skyLo, cyMin + chunks.Count); cy <= skyHi; cy++)
        {
            if (_stopRequested) return;
            if (cy > firstHi && (upperRows & (1UL << (cy - firstHi - 1))) == 0 && !IsLoaded(cx, cy, cz)) continue;
            anySky |= (sky[cy - skyLo] = Read(cx, cy, cz)) != null;
        }

        if (anySky)
        {
            while (chunks.Count < skyLo - cyMin) chunks.Add(null);
            for (var cy = Math.Max(skyLo, cyMin + chunks.Count); cy <= skyHi; cy++) chunks.Add(sky[cy - skyLo]);
        }

        while (chunks.Count > 0 && chunks[^1] == null) chunks.RemoveAt(chunks.Count - 1);
        _store.Put(new LodColumnRecord(cx, cz, cyMin, chunks.ToArray()));
    }

    // The column's band: its lowest chunk, and the height its first all-air chunk must clear
    private (int CyMin, int Ceiling) Band(int cx, int cz)
    {
        var source = _chunks.WorldSource;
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
    /// The chunk rows over the first band (bit 0 the row just over <paramref name="firstHi"/>) that an island of the
    /// storeys over it reaching column (<paramref name="cx"/>, <paramref name="cz"/>) can write in, its trees, ruins and
    /// flora included (<see cref="SkyIslands.Reach"/>, with a structure's height of room over it), and the rows a cloud
    /// batch over the first band fills (<see cref="SkyCloudBatches"/>).
    /// </summary>
    internal static ulong UpperSkyRows(int cx, int cz, int firstHi)
    {
        Span<SkyIsland> islands = stackalloc SkyIsland[SkyIslands.MaxIslandsPerBox];
        var x0 = cx * Chunk.Size;
        var z0 = cz * Chunk.Size;
        var count = SkyIslands.CollectIslands(x0, z0, x0 + Chunk.Size - 1, z0 + Chunk.Size - 1, islands);
        var rows = 0UL;
        for (var k = 0; k < count; k++)
        {
            if (islands[k].Storey == 0) continue;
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
        _chunks.Chunks.TryGetValue(cx, cy, cz, out var chunk) && chunk.IsBlockDataReady;

    // Whether every chunk of the column's band up to its ceiling is loaded, so a scan reads it all live
    private bool BandLoaded(int cx, int cz)
    {
        var (cyMin, ceiling) = Band(cx, cz);
        for (var cy = cyMin; cy * Chunk.Size <= ceiling; cy++)
            if (!_chunks.Chunks.TryGetValue(cx, cy, cz, out var chunk) || !chunk.IsBlockDataReady)
                return false;
        return true;
    }

    // One chunk's cells: live when loaded (any later write re-reports it), else saved, else filled by the source
    private LodChunkCells? Read(int cx, int cy, int cz)
    {
        if (_chunks.Chunks.TryGetValue(cx, cy, cz, out var live) && live.IsBlockDataReady)
        {
            live.TakeLodStale();
            return LodChunkCells.FromBlocks(live.Storage);
        }

        if (_chunks.SaveStore?.TryLoad(ChunkKey.Pack(cx, cy, cz), out var saved) == true)
            return LodChunkCells.FromBlocks(saved.Storage);

        var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
        _chunks.WorldSource.Fill(chunk);
        return LodChunkCells.FromBlocks(chunk.Storage);
    }

    private static int FloorDiv(int y) => y >= 0 ? y / Chunk.Size : (y - Chunk.Size + 1) / Chunk.Size;

    private static (int, int)[] BuildSortedOffsets()
    {
        var r = RadiusColumns;
        var offsets = new List<(int dx, int dz)>();
        for (var dx = -r; dx <= r; dx++)
        for (var dz = -r; dz <= r; dz++)
            if (dx * dx + dz * dz <= r * r)
                offsets.Add((dx, dz));
        offsets.Sort((a, b) => (a.dx * a.dx + a.dz * a.dz).CompareTo(b.dx * b.dx + b.dz * b.dz));
        return offsets.ToArray();
    }
}
