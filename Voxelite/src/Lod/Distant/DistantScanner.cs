using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Streaming;
using VoxelEngine.Lod.Cells;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Lod.Distant;

/// <summary>
/// Makes the outermost ring's tiles (<see cref="DistantTileStore"/>) on a few lowest-priority threads: only tiles a
/// region build or a client asked for (<see cref="Request"/>), nearest to a player first. A column the near scanner has
/// recorded is read from its record; any other from its loaded or saved chunks and, where there are none, the source's
/// distant fill (<see cref="LodColumnReader"/>), many times cheaper than the real one. A column recorded again
/// (<see cref="NoteRecorded"/>) is read into its tile every <see cref="LodConfig.DistantRefreshSeconds"/>, so what was
/// built or dug shows from afar too. Near comes first: the threads record the finer rings' columns (<see cref="LodFarScanner.Help"/>)
/// out to where a tile may stand in for them before they make any tile, and the rest once every tile is made. Must be stopped and joined before <see cref="WorldSeed"/> changes.
/// </summary>
internal sealed class DistantScanner(DistantTileStore tiles, LodCellStore cells, LodColumnReader reader, StreamingFocus focus,
    Func<bool> nearRingComplete, LodFarScanner near)
{
    // Tiles nobody can see while standing still, since finer rings cover them, come after the ones that show
    private const float HiddenTiles = LodConfig.DistantNearBlocks / (float)(DistantTile.Columns * Chunk.Size);

    private const int LogFrom = 50;

    private static readonly int MostRadius = LodRegion.Levels[LodRegion.DistantLevel].RegionRadius;

    private readonly object _gate = new();
    private int _made;
    private long _fillStart;
    // Each with whether a client asked for it, whose ring may reach farther than this player's own
    private readonly Dictionary<(int X, int Z), bool> _requested = [];
    private readonly HashSet<(int X, int Z)> _making = [];
    private readonly ConcurrentQueue<(int X, int Z)> _dropped = new();
    private readonly ConcurrentDictionary<(int X, int Z), ConcurrentDictionary<int, byte>> _recorded = new();
    private readonly ManualResetEventSlim _wake = new(false);
    private Thread[]? _threads;
    private volatile bool _running;
    private volatile int _radius = MostRadius;

    /// <summary>How many threads make tiles: a quarter of the machine's, at most four.</summary>
    internal static int ThreadCount => Math.Clamp(Environment.ProcessorCount / 4, 1, LodConfig.DistantThreads);

    /// <summary>This player's ring's radius in tiles: a request of theirs farther out is dropped (<see cref="TryDequeueDropped"/>).</summary>
    internal int Radius
    {
        get => _radius;
        set => _radius = value;
    }

    /// <summary>Asks for a tile; once made it comes out of <see cref="DistantTileStore.TryDequeueChanged"/>. One asked
    /// <paramref name="forClient"/> may lie as far out as the ring ever goes, since how far a client sees is its own option.
    /// Any thread.</summary>
    internal void Request(int x, int z, bool forClient = false)
    {
        lock (_gate)
            if (!_making.Contains((x, z)))
                _requested[(x, z)] = forClient || _requested.GetValueOrDefault((x, z));
        _wake.Set();
    }

    /// <summary>A requested tile that went out of range before it was made; whoever wants it asks again.</summary>
    internal bool TryDequeueDropped(out (int X, int Z) tile) => _dropped.TryDequeue(out tile);

    /// <summary>Column (<paramref name="cx"/>, <paramref name="cz"/>) has a new record: its tile takes it over soon.</summary>
    internal void NoteRecorded(int cx, int cz)
    {
        var (x, z) = (MathUtils.FloorDiv(cx, DistantTile.Columns), MathUtils.FloorDiv(cz, DistantTile.Columns));
        var index = (cx - x * DistantTile.Columns) * DistantTile.Columns + cz - z * DistantTile.Columns;
        _recorded.GetOrAdd((x, z), static _ => new ConcurrentDictionary<int, byte>())[index] = 0;
    }

    internal void Start()
    {
        if (_threads != null) return;
        _running = true;
        _threads = new Thread[ThreadCount];
        for (var i = 0; i < _threads.Length; i++)
        {
            var index = i;
            _threads[i] = new Thread(() => Loop(index)) { IsBackground = true, Name = $"LodFar-{i}" };
        }

        foreach (var thread in _threads) thread.Start();
    }

    /// <summary>Tells the threads to stop without waiting for them, at normal priority from here on
    /// (<see cref="WorkerPriority.RestoreForJoin"/>).</summary>
    internal void BeginStop()
    {
        if (_threads == null) return;
        _running = false;
        _wake.Set();
        WorkerPriority.RestoreForJoin(_threads);
    }

    /// <summary>Stops and joins the threads and writes the columns still waiting for their tile; false when a thread did
    /// not stop in time.</summary>
    internal bool Stop()
    {
        if (_threads == null) return true;
        BeginStop();
        var joined = true;
        foreach (var thread in _threads) joined &= thread.Join(SaveConfig.WorkerStopJoinTimeoutMs);
        if (!joined) return false;
        _threads = null;
        RefreshRecorded();
        return true;
    }

    private void Loop(int index)
    {
        WorkerPriority.Lower(ThreadPriority.Lowest);
        SharedCacheBuilds.JoinOnThisThread();
        ColumnCache.UseDistantCacheOnThisThread();
        var sinceRefresh = Stopwatch.StartNew();
        while (_running)
        {
            try
            {
                if (index == 0 && sinceRefresh.Elapsed.TotalSeconds >= LodConfig.DistantRefreshSeconds)
                {
                    RefreshRecorded();
                    tiles.EvictBeyond(focus.Chunks, Radius + 2);
                    sinceRefresh.Restart();
                }

                // One thread alone while the chunks around the player still load
                if ((index == 0 || nearRingComplete()) && (near.Help(LodFarScanner.NearColumns, IsStopping) || MakeNext()
                    || near.Help(LodFarScanner.RadiusColumns, IsStopping))) continue;
                _wake.Wait(LodConfig.ScannerIdleMs);
                _wake.Reset();
            }
            catch (Exception e)
            {
                Log.WriteLine($"[lod] far tile failed: {e}");
                _wake.Wait(1000);
                _wake.Reset();
            }
        }
    }

    private bool IsStopping() => _threads != null && !_running;

    /// <summary>Makes the nearest requested tile. Returns whether there was one.</summary>
    internal bool MakeNext()
    {
        if (TakeNearest() is not { } key) return false;
        try
        {
            using var _ = TraceRecorder.Zone("lodFarTile");
            if (Make(key.X, key.Z) is { } tile) tiles.Put(tile);
        }
        finally
        {
            lock (_gate)
            {
                _making.Remove(key);
                if (_made++ == 0) _fillStart = Stopwatch.GetTimestamp();
                if (_requested.Count == 0 && _making.Count == 0) NoteFilled();
            }
        }

        return true;
    }

    // Everything asked for is there: says how long a new ring took, not the few tiles of a walk
    private void NoteFilled()
    {
        if (_made >= LogFrom)
            Log.WriteLine($"[lod] {_made} far tiles in {Stopwatch.GetElapsedTime(_fillStart).TotalSeconds:F0} s on {ThreadCount} threads");
        _made = 0;
    }

    private (int X, int Z)? TakeNearest()
    {
        var foci = focus.Chunks;
        if (foci.Length == 0) return null;
        lock (_gate)
        {
            (int X, int Z)? best = null;
            var bestDistance = float.MaxValue;
            foreach (var (key, forClient) in _requested)
            {
                var distance = DistantTileStore.DistanceTiles(key, foci);
                if (distance > (forClient ? MostRadius : Radius) + 1)
                {
                    _requested.Remove(key);
                    _dropped.Enqueue(key);
                    continue;
                }

                if (distance < HiddenTiles) distance += LodRegion.Levels[LodRegion.DistantLevel].RegionRadius;
                if (distance >= bestDistance) continue;
                (best, bestDistance) = (key, distance);
            }

            if (best is not { } taken) return null;
            _requested.Remove(taken);
            _making.Add(taken);
            return taken;
        }
    }

    // The tile from the world as it stands, or null when the threads are stopping
    private DistantTile? Make(int x, int z)
    {
        var records = cells.PeekGroup(x, z);
        var builder = new DistantTile.Builder(x, z);
        for (var i = 0; i < records.Length; i++)
        {
            var record = records[i] ?? reader.Read(x * DistantTile.Columns + i / DistantTile.Columns,
                z * DistantTile.Columns + i % DistantTile.Columns, distant: true, IsStopping);
            if (record == null) return null;
            builder.Add(record);
        }

        return builder.Build();
    }

    // Reads every column recorded since the last call into its tile; one not made yet will read the records itself
    private void RefreshRecorded()
    {
        foreach (var key in _recorded.Keys)
        {
            // A tile in the making may have looked for the record a moment too early
            lock (_gate)
                if (_making.Contains(key))
                    continue;
            if (!_recorded.TryRemove(key, out var columns) || !tiles.TryGet(key.X, key.Z, out var tile)) continue;
            var records = new Dictionary<int, LodColumnRecord>();
            foreach (var index in columns.Keys)
                if (cells.TryPeek(key.X * DistantTile.Columns + index / DistantTile.Columns,
                        key.Z * DistantTile.Columns + index % DistantTile.Columns, out var record))
                    records[index] = record;
            var refreshed = tile.With(records);
            if (!ReferenceEquals(refreshed, tile)) tiles.Put(refreshed);
        }
    }
}
