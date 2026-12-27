using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Streaming;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Lod.Cells;

/// <summary>
/// Passively scans the world out to the last ring built from its real blocks (plans/LOD.md): one lowest-priority thread
/// walks chunk columns nearest-first around every focus and records each one's cells in the <see cref="LodCellStore"/>
/// (<see cref="LodColumnReader"/>), so the record is always the world's real, final blocks. Columns inside the near ring wait until its chunk workers have loaded it, so the scanner
/// reads those instead of generating them twice. Chunks edited after their column was scanned are re-read first
/// (<see cref="CellWriteHook.LodStale"/>). Must be stopped and joined before <see cref="WorldSeed"/> changes.
/// </summary>
internal sealed class LodFarScanner
{
    /// <summary>The reach in chunk columns of the outermost ring built from records: every column its regions can
    /// draw.</summary>
    internal static readonly int RadiusColumns =
        LodRegion.Levels[LodRegion.DistantLevel - 1].Columns * (LodRegion.Levels[LodRegion.DistantLevel - 1].RegionRadius + 1);

    // Column offsets within RadiusColumns, nearest first
    private static readonly (int dx, int dz)[] SortedOffsets = BuildSortedOffsets();

    private readonly LodCellStore _store;
    private readonly LodColumnReader _reader;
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
        _reader = new LodColumnReader(chunks);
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
            if (!nearReady && dx * dx + dz * dz <= StreamingConfig.ChunkRadiusSq && !_reader.BandLoaded(fx + dx, fz + dz))
                continue;
            ScanColumn(fx + dx, fz + dz);
            if (i == cursor) cursor++;
            return true;
        }

        return false;
    }

    /// <summary>Records column (<paramref name="cx"/>, <paramref name="cz"/>) as <see cref="LodColumnReader.Read"/> finds
    /// it.</summary>
    internal void ScanColumn(int cx, int cz)
    {
        if (_reader.Read(cx, cz, distant: false, () => _stopRequested) is { } record) _store.Put(record);
    }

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
