using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Chunks.Streaming;
using VoxelEngine.Lod.Cells;
using VoxelEngine.Lod.Distant;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Geometry;

namespace VoxelEngine.Lod;

/// <summary>
/// Manages far-LOD regions across all LOD levels: a pool of
/// <see cref="StreamingConfig.MaxConcurrentLodGenerations"/> BelowNormal LodGen threads
/// builds region meshes from the real-block cells the scanner records (<see cref="Cells"/>, CPU only), the main
/// thread uploads them into
/// the render manager's shared LOD <see cref="ChunkGeometryPool"/> with a per-frame cap and
/// unloads regions that fall out of range. That constant ships at 1 — C5 measured a wider pool
/// and declined it (the reasoning is on the constant) — but everything here is written for N
/// workers and is correct at any N.
/// Regions are built nearest-first across every level, the finer level first at equal distance, so detail
/// appears near the player before the horizon and a coarse shell under the player (after a long teleport) is
/// replaced by its finer children within the first few builds.
/// Each worker claims a region through <see cref="ClaimNextRegion"/>, which registers the key in
/// <c>LodRegionClaims._building</c>; the claim protocol, not the concurrent collections, is what keeps two
/// workers off one region (item C5).
/// </summary>
public class LodManager
{
    /// <summary>
    /// The shared pool every resident region's terrain shell and sea sheet is uploaded into, or
    /// null headless (the tests and a headless World), where a non-empty build is dropped by
    /// <see cref="ApplyCompletedMeshes"/> instead of uploaded. One pool covers both meshes
    /// because a region's pair is born from one <see cref="LodMeshData"/> and freed together.
    /// Render thread only, like the two chunk pools.
    /// </summary>
    private readonly ChunkGeometryPool? _lodGeometry;

    /// <summary>
    /// Finished region builds <see cref="ApplyCompletedMeshes"/> uploads per frame. Defaults to
    /// <see cref="StreamingConfig.MaxLodUploadsPerFrame"/>; World raises it while a world is
    /// loading and restores it when the world starts playing. Main thread only.
    /// </summary>
    public int UploadBudget { get; set; } = StreamingConfig.MaxLodUploadsPerFrame;

    /// <summary>
    /// Where the far LOD reads its biome tint: worldgen by default (<see cref="GeneratedWorldSource"/>),
    /// the world's own <see cref="ChunkManager.WorldSource"/> otherwise (World copies it). Set
    /// before <see cref="Start"/> (the LodGen <c>Thread.Start</c> publishes it) and never changed
    /// afterwards; read on the LodGen workers.
    /// </summary>
    public IWorldSource WorldSource { get; set; } = GeneratedWorldSource.Instance;

    public readonly ConcurrentDictionary<(int Level, int X, int Z), LodRegion> Regions = new();

    /// <summary>
    /// The same regions as <see cref="Regions"/>, flat, so the main thread can walk them
    /// without the locked full-table copy <c>Regions.Values</c> makes every frame. Order is
    /// irrelevant (the render passes sort what they draw), so entries are swap-removed.
    /// Main thread only — <see cref="Update"/> maintains it and the render passes read it.
    /// <see cref="Regions"/> stays concurrent because the background builder probes it by key.
    /// </summary>
    public readonly List<LodRegion> RegionList = new(512);


    /// <summary>
    /// LOD-sized twin of <see cref="ChunkManager.MeshBuffers"/>. The LodGen worker rents a region
    /// build's four output lists here and the main thread hands them back in
    /// <see cref="ApplyCompletedMeshes"/>, after the upload or on the out-of-range drop — a queued
    /// LodMeshData can wait frames, so returning on the worker would hand out a live list.
    /// Water lists come back even when empty (retainEmptyTranslucent): unlike a chunk mesher, a
    /// region build rents them every time, so dropping the empty ones would drain the pool inland.
    /// <para>
    /// The retention ceilings are DERIVED from the in-flight bound, not chosen. Outstanding rents
    /// are capped at <see cref="StreamingConfig.MaxLodBuildsInFlight"/> = 8 (finished builds
    /// waiting in <c>_completedMeshes</c>, each pinning its four lists) plus
    /// <see cref="StreamingConfig.MaxConcurrentLodGenerations"/> (builds in progress), so
    /// the bound is 8 + N. The ceiling is sized for the largest pool C5 measured (N = 3, bound 11)
    /// rather than for the N = 1 the measurement told it to ship, so that raising the constant
    /// stays a one-token experiment: 16 keeps the whole in-flight set recyclable with headroom for
    /// the frame's returns at any N up to 8 (16 at the rent capacity; a list that grew keeps its larger size class,
    /// which holds half as many per doubling, up to four times the rent). Below the bound a steady fraction of returns would be
    /// dropped and re-rented as fresh LOH allocations, inverting the win C8 landed.
    /// The arithmetic, so the next round need not redo it: Vertex is 32 bytes, so one build's
    /// four lists are 24576*32 + 36864*2 + 4096*32 + 6144*2 ~= 1.00 MB; 11 in flight ~= 11 MB,
    /// 16 retained ~= 15.7 MB, never trimmed once the burst has filled the pool. If that idle
    /// retention ever matters the lever is MaxLodBuildsInFlight, not the ceiling.
    /// The return end is still MAIN THREAD ONLY and unchanged by C5 — only the rent end became
    /// MaxConcurrentLodGenerations-wide, and the pool is safe for any mix of threads (ListShelf), so the contract holds at
    /// any N even though the shipped N is 1.
    /// </para>
    /// </summary>
    public MeshBufferPool MeshBuffers { get; } = new(
        vertexCapacity: LodRegion.MeshVertexCapacity,
        indexCapacity: LodRegion.MeshIndexCapacity,
        translucentVertexCapacity: LodRegion.WaterVertexCapacity,
        translucentIndexCapacity: LodRegion.WaterIndexCapacity,
        maxPooled: 16,
        maxPooledTranslucent: 16,
        retainEmptyTranslucent: true,
        sizeClasses: 3);
    private Camera? _camera;
    private readonly LodRegionSet _regionSet;
    private readonly LodCoverPass _coverPass;
    private readonly LodRegionClaims _claims;
    private readonly LodWorkerPool _workers;

    /// <summary>Builds the manager's components. <paramref name="lodGeometry"/> is the shared LOD pool, or null headless (see <c>_lodGeometry</c>).</summary>
    public LodManager(ChunkGeometryPool? lodGeometry = null)
    {
        _lodGeometry = lodGeometry;
        _regionSet = new LodRegionSet(Regions, RegionList);
        _coverPass = new LodCoverPass(_regionSet);
        _claims = new LodRegionClaims(this);
        _workers = new LodWorkerPool(this, _claims);
    }

    /// <summary>Binds the camera the region scan measures distance from. Split out of
    /// <see cref="Start"/> so tests can reach <see cref="FindClosestNeededRegion"/> — which
    /// dereferences the camera through <c>CameraRegion</c> — without spawning the LodGen threads.
    /// </summary>
    internal void AttachCamera(Camera camera) => _camera = camera;

    /// <inheritdoc cref="LodWorkerPool.AnyThreadAlive"/>
    internal bool AnyThreadAlive => _workers.AnyThreadAlive;

    /// <inheritdoc cref="LodWorkerPool.Start"/>
    public void Start(Camera camera) => _workers.Start(camera);

    /// <summary>The far-LOD cells every region build reads (plans/LOD.md); in memory until
    /// <see cref="StartScanning"/> opens the world's folder.</summary>
    internal LodCellStore Cells { get; private set; } = new();

    private LodFarScanner? _scanner;

    /// <summary>The outermost ring's cells (<see cref="LodRegion.DistantLevel"/>), in memory until
    /// <see cref="StartScanning"/> opens the world's folder.</summary>
    internal DistantTileStore Tiles { get; private set; } = new();

    private DistantScanner? _distant;
    private volatile int _distantRadius;

    /// <summary>The outermost ring's radius in regions, 0 for none: the player's Far Distance option. A server leaves it at
    /// 0, since it draws nothing, and still builds that ring's regions for the clients that ask.</summary>
    internal int DistantRadius
    {
        get => _distantRadius;
        set
        {
            _distantRadius = value;
            if (_distant != null && value > 0) _distant.Radius = value + 1;
        }
    }

    /// <summary>The radius of <paramref name="level"/>'s ring in its regions, 0 when it is off.</summary>
    internal int RadiusOf(int level) => level == LodRegion.DistantLevel ? _distantRadius : LodRegion.Levels[level].RegionRadius;

    /// <summary>Whether a region <paramref name="offset"/> from the camera's lies in <paramref name="level"/>'s ring,
    /// widened by <paramref name="margin"/> regions.</summary>
    internal bool InRadius(int level, (int X, int Z) offset, int margin = 0)
    {
        var radius = RadiusOf(level);
        if (radius == 0) return false;
        radius += margin;
        var distSq = offset.X * offset.X + offset.Z * offset.Z;
        if (distSq > radius * radius) return false;
        // Short of GPU memory: the far land ends sooner
        var reach = _reach.Blocks;
        if (float.IsPositiveInfinity(reach)) return true;
        var regions = reach / LodRegion.Levels[level].RegionBlocks + margin;
        return reach > 0 && distSq <= regions * regions;
    }

    private readonly LodReach _reach = new();

    /// <summary>Geometry found no GPU memory: drops the farthest regions from the next <see cref="Update"/> on, a step
    /// at a time while it stays that way (<see cref="LodReach"/>). Main thread only.</summary>
    internal void ShedFarthest()
    {
        var farthest = 0f;
        foreach (var region in RegionList)
        {
            var size = LodRegion.Levels[region.Level].RegionBlocks;
            var (x, z) = CameraRegion(region.Level);
            farthest = MathF.Max(farthest, new Vector2(region.X - x, region.Z - z).Length() * size);
        }
        _reach.Shorten(farthest);
    }

    // Builds that found no room in the pool, applied before any newer one; Rented ones hand their lists back
    private readonly Queue<(LodMeshData Data, bool Rented)> _blocked = new();

    /// <summary>The mesh of a region, or null while cells it covers are still to be read, which a tile of the outermost
    /// ring is asked for here, <paramref name="forClient"/> or for this player. Any thread.</summary>
    internal LodMeshData? BuildRegion(int level, int x, int z, MeshBufferPool? buffers = null, bool forClient = false)
    {
        if (level != LodRegion.DistantLevel) return LodRegion.BuildMeshData(level, x, z, Cells, WorldSource, buffers);
        if (Tiles.TryGet(x, z, out var tile)) return LodVoxelMesher.Build(tile, WorldSource, buffers);
        _distant?.Request(x, z, forClient);
        return null;
    }

    /// <summary>
    /// Starts the background scanner that records the world's real blocks out to the outer ring around every focus
    /// of <paramref name="focus"/> (<see cref="LodFarScanner"/>), persisting under <paramref name="worldFolder"/> when
    /// there is one, and has every chunk write of <paramref name="chunks"/> re-read. Singleplayer and a server; never
    /// a client, whose far LOD comes from its server.
    /// </summary>
    internal void StartScanning(ChunkManager chunks, StreamingFocus focus, Func<bool> nearRingComplete,
        string? worldFolder)
    {
        if (_scanner != null) return;
        Cells = worldFolder == null ? new LodCellStore() : new LodCellStore(worldFolder);
        _scanner = new LodFarScanner(Cells, chunks, focus, nearRingComplete);
        chunks.CellWrites.LodStale = _scanner.Enqueue;
        _scanner.Start();
        Tiles = new DistantTileStore(worldFolder);
        _distant = new DistantScanner(Tiles, Cells, new LodColumnReader(chunks), focus, nearRingComplete, _scanner);
        DistantRadius = _distantRadius;
        _distant.Start();
    }

    /// <summary>Tells every thread of the far LOD to stop without waiting for them.</summary>
    internal void BeginStop()
    {
        _distant?.BeginStop();
        _scanner?.BeginStop();
        _workers.BeginStop();
    }

    /// <summary>Stops the LodGen workers and the scanner (writing what it recorded); false when a thread did not
    /// stop in time (see <see cref="LodWorkerPool.Stop"/>).</summary>
    public bool Stop()
    {
        BeginStop();
        // First the threads that help the scanner, so what they recorded is written with the rest
        var distantStopped = _distant?.Stop() ?? true;
        if (distantStopped) _distant = null;
        var scannerStopped = _scanner?.Stop() ?? true;
        if (scannerStopped) _scanner = null;
        return _workers.Stop() & scannerStopped & distantStopped;
    }

    /// <summary>
    /// Unloads every region at once and empties every table this manager keeps, handing each
    /// region's slices back to the shared LOD pool (which stays alive for the next world) and
    /// every waiting build's lists back to <see cref="MeshBuffers"/>. Main thread only (it frees
    /// GL slices).
    /// <para>
    /// PRECONDITION: <see cref="Stop"/> returned true, so no LodGen thread can claim a key or
    /// enqueue a build while this runs. Calling it twice is a no-op the second time.
    /// </para>
    /// </summary>
    public void ReleaseAll()
    {
        _regionSet.ReleaseRegions();

        while (_blocked.TryDequeue(out var blocked)) Recycle(blocked.Data, blocked.Rented);
        _claims.ReleaseClaims();
        _reach.Reset();

        _coverPass.ResetCover();
    }

    /// <inheritdoc cref="LodRegionClaims.CompletedBuildCount"/>
    public long CompletedBuildCount => _claims.CompletedBuildCount;
    /// <inheritdoc cref="LodRegionClaims.EnqueueCompletedMesh"/>
    internal void EnqueueCompletedMesh(LodMeshData data) => _claims.EnqueueCompletedMesh(data);
    /// <summary>Raised on the main thread for every chunk column whose record changed, with the levels it changed on
    /// (bit <c>l</c> for level <c>l</c>), after its regions were marked for a rebuild: a server re-sends the far LOD
    /// of that column to its clients.</summary>
    public event Action<int, int, int>? ColumnRecordChanged;
    /// <inheritdoc cref="LodRegionClaims.TakeDirtyRegion"/>
    internal (int Level, int X, int Z)? TakeDirtyRegion() => _claims.TakeDirtyRegion();
    /// <inheritdoc cref="LodRegionClaims.FindClosestNeededRegion"/>
    internal (int Level, int X, int Z)? FindClosestNeededRegion() => _claims.FindClosestNeededRegion();
    /// <inheritdoc cref="LodRegionClaims.ClaimNextRegion"/>
    internal (int Level, int X, int Z)? ClaimNextRegion() => _claims.ClaimNextRegion();
    /// <inheritdoc cref="LodRegionClaims.ReleaseRegion"/>
    internal void ReleaseRegion((int Level, int X, int Z) key) => _claims.ReleaseRegion(key);
    /// <inheritdoc cref="LodRegionClaims.TryTakeCompletedMesh"/>
    internal bool TryTakeCompletedMesh(out LodMeshData data) => _claims.TryTakeCompletedMesh(out data);
    /// <inheritdoc cref="LodRegionClaims.QueuedClaimCount"/>
    internal int QueuedClaimCount => _claims.QueuedClaimCount;
    /// <inheritdoc cref="LodRegionClaims.BuildingClaimCount"/>
    internal int BuildingClaimCount => _claims.BuildingClaimCount;
    /// <inheritdoc cref="LodRegionClaims.TryBuildOneRegion"/>
    internal LodBuildOutcome TryBuildOneRegion() => _claims.TryBuildOneRegion();


    internal (int X, int Z) CameraRegion(int level)
    {
        var pos = _camera!.Position;
        var size = LodRegion.Levels[level].RegionBlocks;
        return (MathUtils.FloorToInt(pos.X / size), MathUtils.FloorToInt(pos.Z / size));
    }

    /// <summary>The camera's horizontal position in blocks (x, z), which the claim scan measures region distance from.</summary>
    internal Vector2 CameraXZ => new(_camera!.Position.X, _camera.Position.Z);

    public void Update(ChunkManager chunkManager, double deltaTime = 0)
    {
        if (_camera != null)
            _claims.AdvanceHolds((MathUtils.FloorToInt(_camera.Position.X / Chunk.Size),
                MathUtils.FloorToInt(_camera.Position.Z / Chunk.Size)), deltaTime);

        // Every column the scanner recorded or an edit re-read since the last frame rebuilds its regions; drained
        // without a camera too, so a server (which builds regions on request) still hears of every change
        while (Cells.TryDequeueChanged(out var cx, out var cz, out var levels))
        {
            _claims.MarkColumnChanged(cx, cz, levels);
            _distant?.NoteRecorded(cx, cz);
            ColumnRecordChanged?.Invoke(cx, cz, levels);
        }

        while (Tiles.TryDequeueChanged(out var tile))
        {
            var (cx, cz) = (tile.X * DistantTile.Columns, tile.Z * DistantTile.Columns);
            _claims.MarkColumnChanged(cx, cz, 1 << LodRegion.DistantLevel);
            ColumnRecordChanged?.Invoke(cx, cz, 1 << LodRegion.DistantLevel);
        }

        while (_distant?.TryDequeueDropped(out var tile) == true)
            _claims.Unqueue((LodRegion.DistantLevel, tile.X, tile.Z));

        _reach.Advance(deltaTime);
        if (_camera == null) return;

        var camChunk = (_camera.Position / Chunk.Size).Floor();
        Span<(int camX, int camZ)> camRegions = stackalloc (int, int)[LodRegion.Levels.Length];
        for (var level = 0; level < LodRegion.Levels.Length; level++)
            camRegions[level] = CameraRegion(level);

        // Backwards by index because this loop removes as it goes: a swap-remove drops the
        // last entry into the hole, and a descending walk has already visited that entry.
        for (var i = RegionList.Count - 1; i >= 0; i--)
        {
            var region = RegionList[i];
            var offset = (region.X - camRegions[region.Level].camX, region.Z - camRegions[region.Level].camZ);
            // Out of its own ring, or deep enough inside the finer one that its children replace it
            if (InRadius(region.Level, offset, margin: 1)
                && !(region.Level > 0 && LodRegion.IsSupersededByFinerRing(region.Level, region.X, region.Z,
                    camRegions[region.Level - 1], StreamingConfig.LodSupersededDropMarginRegions)))
                continue;

            var key = (region.Level, region.X, region.Z);
            if (!Regions.TryRemove(key, out var removed)) continue;
            RemoveRegion(removed);
            removed.Dispose();
            _claims.Unqueue(key);
        }

        ApplyCompletedMeshes(camRegions);

        _regionSet.AdvanceFades(Math.Clamp(deltaTime, 0, LodRegion.MAX_LIFETIME));

        // A region added above draws nothing until this pass gives it its runs, in the very frame it appears
        using (TraceRecorder.Zone("lod.cover"))
            _coverPass.UpdateCoverFlags(chunkManager, camChunk);
        _claims.ReleaseHeld();
    }

    /// <summary>
    /// Uploads finished region builds to the GPU, capped per frame, and drops the ones that left
    /// the camera's range while they waited. Owns the returned end of the rent/return contract on
    /// <see cref="MeshBuffers"/>: every dequeued <see cref="LodMeshData"/> hands its four lists
    /// back exactly once here, on both exits, and nothing reads them afterwards. Main thread only
    /// (GL); internal so tests can drive both paths without a worker thread.
    /// </summary>
    internal void ApplyCompletedMeshes(ReadOnlySpan<(int camX, int camZ)> camRegions)
    {
        var uploaded = 0;
        while (uploaded < UploadBudget)
        {
            LodMeshData data;
            var rented = true;
            if (_blocked.TryPeek(out var first)) (data, rented) = first;
            else if (!_claims.TryTakeCompletedMesh(out data)) break;

            var key = (data.Level, data.X, data.Z);
            var offset = (data.X - camRegions[data.Level].camX, data.Z - camRegions[data.Level].camZ);

            // Moved out of range while queued; allow it to regenerate later
            if (!InRadius(data.Level, offset, margin: 1))
            {
                _claims.Unqueue(key);
                // Nothing was ever built from this data, so its lists recycle straight away.
                _blocked.TryDequeue(out _);
                Recycle(data, rented);
                continue;
            }

            // Headless (no pool): a real build has nowhere to go, so it is dropped as if uploaded.
            // The key stays in _queued so the builder does not spin on it. The LodRegion
            // constructor's throw for this case was unreachable in every headless test, and this
            // is what lets a headless World drive Update over real terrain.
            if (_lodGeometry == null && (data.Vertices.Count > 0 || data.WaterVertices.Count > 0))
            {
                MeshBuffers.Return(data.Vertices, data.Indices, data.WaterVertices, data.WaterIndices);
                uploaded++;
                continue;
            }

            // No GPU memory: it waits, with what it replaces still shown, while the farthest regions make room
            if (!LodRegion.TryMakeRoom(_lodGeometry, data))
            {
                if (_blocked.Count == 0) _blocked.Enqueue((data, rented));
                ShedFarthest();
                return;
            }

            _blocked.TryDequeue(out _);
            // Construct the complete replacement first. A failed upload leaves the old resident and visible, with
            // all newly allocated slices rolled back.
            try { Place(data); }
            finally { Recycle(data, rented); }
            uploaded++;
        }
    }

    // Uploads a region and puts it in the place of the one at its key
    private void Place(LodMeshData data)
    {
        var key = (data.Level, data.X, data.Z);
        var region = new LodRegion(_lodGeometry, data);
        if (Regions.TryRemove(key, out var replaced))
        {
            region.Lifetime = replaced.Lifetime;
            RemoveRegion(replaced);
            replaced.Dispose();
        }
        AddRegion(key, region);
    }

    private void Recycle(LodMeshData data, bool rented)
    {
        if (rented) MeshBuffers.Return(data.Vertices, data.Indices, data.WaterVertices, data.WaterIndices);
    }

    /// <summary>
    /// Binds the camera without starting any LodGen worker: a multiplayer client's regions arrive
    /// over the network (<see cref="AddStreamedRegion"/>), so it needs the removal/cover passes of
    /// <see cref="Update"/> but never builds anything itself.
    /// </summary>
    public void BindCamera(Camera camera) => _camera = camera;

    /// <summary>
    /// Adds a far-LOD region built by the server, uploading its mesh to this client's LOD pool and
    /// handing it to the same lifetime and cover machinery as a locally built one; it replaces a region already
    /// at its key. Without GPU memory for it, it waits for the farthest regions to make room (<see cref="ShedFarthest"/>).
    /// </summary>
    public void AddStreamedRegion(LodMeshData data)
    {
        if (_blocked.Count == 0 && LodRegion.TryMakeRoom(_lodGeometry, data)) Place(data);
        else _blocked.Enqueue((data, false));
    }

    /// <inheritdoc cref="LodRegionSet.AnyFading"/>
    internal bool AnyFading => _regionSet.AnyFading;

    /// <inheritdoc cref="LodRegionSet.AddRegion"/>
    internal void AddRegion((int Level, int X, int Z) key, LodRegion region) => _regionSet.AddRegion(key, region);

    /// <inheritdoc cref="LodRegionSet.RemoveRegion"/>
    internal void RemoveRegion(LodRegion region) => _regionSet.RemoveRegion(region);
}
