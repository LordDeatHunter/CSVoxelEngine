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
/// (<see cref="CellWriteHook.LodStale"/>). The outermost ring's threads help with the columns past the loaded chunks
/// (<see cref="Help"/>). Must be stopped and joined before <see cref="WorldSeed"/> changes.
/// </summary>
internal sealed class LodFarScanner
{
    /// <summary>The reach in chunk columns of the outermost ring built from records: every column its regions can
    /// draw.</summary>
    internal static readonly int RadiusColumns =
        LodRegion.Levels[LodRegion.DistantLevel - 1].Columns * (LodRegion.Levels[LodRegion.DistantLevel - 1].RegionRadius + 1);

    /// <summary>The reach in chunk columns of the ring before the last one: up to here a chunk-sized block may not stand in
    /// (<see cref="LodConfig.DistantNearBlocks"/>), so nothing shows until its columns are recorded.</summary>
    internal static readonly int NearColumns =
        LodRegion.Levels[LodRegion.DistantLevel - 2].Columns * (LodRegion.Levels[LodRegion.DistantLevel - 2].RegionRadius + 1);

    // How near a focus only this scanner's own thread reads: chunks may be loaded there, or load while a column is read,
    // and an edit made meanwhile is only caught by the thread that also re-reads the edited chunks
    private const int OwnColumns = StreamingConfig.ChunkRadius + 2;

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

    // Guards the cursors and the claims: the columns some thread is reading now
    private readonly object _gate = new();
    private readonly HashSet<(int Cx, int Cz)> _scanning = [];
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

    /// <summary>Tells the thread to stop without waiting for it, at normal priority from here on
    /// (<see cref="WorkerPriority.RestoreForJoin"/>).</summary>
    internal void BeginStop()
    {
        if (_thread == null) return;
        _running = false;
        _stopRequested = true;
        _wake.Set();
        WorkerPriority.RestoreForJoin(_thread);
    }

    /// <summary>Stops the thread, joins it and writes what changed; false when it did not stop in time.</summary>
    internal bool Stop()
    {
        if (_thread == null) return true;
        BeginStop();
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
                    worked |= ScanNext(RadiusColumns, helping: false, () => _stopRequested);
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
            var (cx, cy, cz) = ((int)chunk.Position.X, (int)chunk.Position.Y, (int)chunk.Position.Z);
            // The snow on the top row of the chunk below lies in this one
            for (var row = cy - 1; row <= cy; row++)
                if (_reader.TryReadLoaded(cx, row, cz, out var cells)) _store.ReplaceChunk(cx, row, cz, cells);
        }

        return any;
    }

    /// <summary>Scans one more column for this scanner, on a thread of the caller's: the nearest unscanned one past the
    /// loaded chunks, at most <paramref name="withinColumns"/> from a focus. Returns whether there was one.
    /// <paramref name="stopped"/> gives up part-way.</summary>
    internal bool Help(int withinColumns, Func<bool> stopped) => ScanNext(withinColumns, helping: true, stopped);

    private bool ScanNext(int withinColumns, bool helping, Func<bool> stopped)
    {
        (int Cx, int Cz) column;
        lock (_gate)
        {
            if (TakeNext(withinColumns, helping) is not { } next) return false;
            column = next;
            _scanning.Add(column);
        }

        try
        {
            ScanColumn(column.Cx, column.Cz, stopped);
        }
        finally
        {
            lock (_gate) _scanning.Remove(column);
        }

        return true;
    }

    // The nearest unscanned column of the next focus in turn
    private (int Cx, int Cz)? TakeNext(int withinColumns, bool helping)
    {
        var foci = _focus.Chunks;
        if (foci.Length == 0) return null;
        if (!ReferenceEquals(foci, _cursorFoci))
        {
            _cursorFoci = foci;
            _cursors = new int[foci.Length];
            _nextFocus = 0;
        }

        for (var tried = 0; tried < foci.Length; tried++)
        {
            var f = (_nextFocus + tried) % foci.Length;
            if (NextAround((int)foci[f].X, (int)foci[f].Z, ref _cursors[f], withinColumns, helping ? foci : []) is not { } next)
                continue;
            _nextFocus = (f + 1) % foci.Length;
            return next;
        }

        return null;
    }

    // The nearest unscanned column around one focus, none a helper must leave alone for being near one of apartFrom
    private (int Cx, int Cz)? NextAround(int fx, int fz, ref int cursor, int withinColumns, ReadOnlySpan<Vector3> apartFrom)
    {
        var nearReady = _nearRingComplete();
        for (var i = cursor; i < SortedOffsets.Length; i++)
        {
            var (dx, dz) = SortedOffsets[i];
            if (dx * dx + dz * dz > withinColumns * withinColumns) return null;
            if (_store.TryGet(fx + dx, fz + dz, out _))
            {
                if (i == cursor) cursor++;
                continue;
            }

            if (_scanning.Contains((fx + dx, fz + dz)) || IsNearAny(fx + dx, fz + dz, apartFrom)) continue;

            // Inside the near ring the chunk workers come first: a column waits until they have loaded its band, which
            // it then reads live, so the scanner keeps pace with them and never generates their chunks itself
            if (!nearReady && dx * dx + dz * dz <= StreamingConfig.ChunkRadiusSq && !_reader.BandLoaded(fx + dx, fz + dz))
                continue;
            return (fx + dx, fz + dz);
        }

        return null;
    }

    private static bool IsNearAny(int cx, int cz, ReadOnlySpan<Vector3> foci)
    {
        foreach (var focus in foci)
        {
            var (dx, dz) = (cx - (int)focus.X, cz - (int)focus.Z);
            if (dx * dx + dz * dz <= OwnColumns * OwnColumns) return true;
        }

        return false;
    }

    /// <summary>Records column (<paramref name="cx"/>, <paramref name="cz"/>) as <see cref="LodColumnReader.Read"/> finds
    /// it.</summary>
    internal void ScanColumn(int cx, int cz, Func<bool> stopped)
    {
        if (_reader.Read(cx, cz, distant: false, stopped) is { } record) _store.Put(record);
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
