using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Threading;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks.Culling;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Chunks.Streaming;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities.Hazards;
using VoxelEngine.Interaction;
using VoxelEngine.Networking.Client;
using VoxelEngine.Player;
using VoxelEngine.Rendering;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Saves;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Chunks;

/// <summary>
/// The chunk lifecycle: loads (generates or restores), streams in and unloads chunks around the streaming foci,
/// persists their edits, and composes the mesh pipeline (<see cref="ChunkMeshScheduler"/>), the drawn-chunk lists
/// (<see cref="ChunkRenderLists"/>) and the player-placed index (<see cref="PlayerPlacedIndex"/>), forwarding their
/// public members; the world cell queries live here and the fluid ones in <see cref="ChunkFluidQueries"/>.
/// </summary>
public class ChunkManager
{
    private readonly GL _gl;
    private readonly ChunkSaveStore? _saveStore;
    private readonly ChunkRenderLists _renderLists = new();
    private readonly PlayerPlacedIndex _placedIndex;
    private readonly ChunkMeshScheduler _meshScheduler;

    public readonly ChunkMap Chunks = new();

    /// <summary>The cave cull over <see cref="Chunks"/>: which chunks the camera's line of sight can reach.</summary>
    public ChunkVisibilityGraph CaveCull => _caveCull ??= new ChunkVisibilityGraph(Chunks);
    private ChunkVisibilityGraph? _caveCull;

    /// <summary>Re-walks the cave cull from <paramref name="eye"/> when the camera's chunk or the meshed chunks
    /// changed (<see cref="ChunkVisibilityGraph.Update"/>). Main thread only, before the chunk passes.</summary>
    public void UpdateCaveCull(Vector3 eye) =>
        CaveCull.Update(eye, _renderLists.MeshVersion, _renderLists.VisibilityVersion, ColumnSource);

    /// <summary>Builds an empty manager: nothing is loaded until a generation worker or a stream registers chunks.</summary>
    /// <param name="gl">The GL context new chunks are constructed with.</param>
    /// <param name="opaqueGeometry">The shared opaque chunk geometry pool finished meshes upload
    /// into, owned by <see cref="RenderManager"/>. Null in the headless tests, which only ever
    /// apply empty meshes.</param>
    /// <param name="translucentGeometry">The shared translucent (water and glass) pool; see
    /// <paramref name="opaqueGeometry"/>.</param>
    /// <param name="saveStore">Where edited chunks are persisted: a modified chunk is snapshotted
    /// into it when it unloads (and by <see cref="FlushModified"/>), and a chunk the store holds is
    /// restored from it instead of generated. Null means no persistence — the headless tests,
    /// TopplingTree's scratch manager and a storeless World — and unloaded edits are forgotten.</param>
    public ChunkManager(GL gl, ChunkGeometryPool? opaqueGeometry = null,
        ChunkGeometryPool? translucentGeometry = null, ChunkSaveStore? saveStore = null)
    {
        _gl = gl;
        _saveStore = saveStore;
        _placedIndex = new PlayerPlacedIndex(Chunks);
        _meshScheduler = new ChunkMeshScheduler(this, _renderLists, opaqueGeometry, translucentGeometry);
    }

    /// <summary>The save store this manager persists edited chunks into, or null.</summary>
    public ChunkSaveStore? SaveStore => _saveStore;

    /// <inheritdoc cref="ChunkRenderLists.Renderable"/>
    public List<Chunk> Renderable => _renderLists.Renderable;

    /// <inheritdoc cref="ChunkRenderLists.CullTable"/>
    internal ChunkCullTable CullTable => _renderLists.CullTable;

    /// <inheritdoc cref="ChunkRenderLists.AnyFading"/>
    internal bool AnyFading => _renderLists.AnyFading;

    /// <inheritdoc cref="ChunkRenderLists.AdvanceFades"/>
    internal void AdvanceFades(double seconds) => _renderLists.AdvanceFades(seconds);

    /// <inheritdoc cref="ChunkRenderLists.TranslucentRenderable"/>
    public List<Chunk> TranslucentRenderable => _renderLists.TranslucentRenderable;

    /// <inheritdoc cref="ChunkRenderLists.ChestChunks"/>
    public List<Chunk> ChestChunks => _renderLists.ChestChunks;

    /// <inheritdoc cref="ChunkRenderLists.PartChunks"/>
    public List<Chunk> PartChunks => _renderLists.PartChunks;

    /// <inheritdoc cref="ChunkRenderLists.EmitterChunks"/>
    public List<Chunk> EmitterChunks => _renderLists.EmitterChunks;

    /// <summary>Recycled opaque mesh buffers; see <see cref="MeshBufferPool"/>.</summary>
    public MeshBufferPool MeshBuffers { get; } = new();

    /// <summary>The permanent chop damage of natural trunk cells, which the mesher reads (see <see cref="WoodDamage"/>).</summary>
    public WoodDamage ChopDamage { get; } = new();

    /// <summary>What every other mined block has taken, kept for a while after the last hit (see <see cref="BlockWear"/>).</summary>
    public BlockWear Wear { get; } = new();

    /// <summary>The cells of the doors that are mid-swing, which the mesher and the body sweeps leave to the moving
    /// panel (see <see cref="Chunks.SwingingCells"/>).</summary>
    public SwingingCells SwingingCells { get; } = new();

    /// <summary>The cells of the doors that have arrived with somebody standing in them: drawn as ever, but passable until
    /// they have stepped out (<c>DoorSwings.Release</c>).</summary>
    public SwingingCells OccupiedDoors { get; } = new();

    /// <summary>Whether the openable block in the cell lets every body through right now: it is mid-swing, or somebody
    /// stands in it.</summary>
    public bool IsDoorPassable(int x, int y, int z) => SwingingCells.Contains(x, y, z) || OccupiedDoors.Contains(x, y, z);

    /// <inheritdoc cref="ChunkRenderLists.MeshVersion"/>
    public int MeshVersion => _renderLists.MeshVersion;

    private int _chunkRemovalVersion;

    /// <summary>
    /// Bumped once per unload pass that actually dropped a chunk. <see cref="NeedsChunk"/> can only
    /// go from false back to true for a position when that position has left BOTH <see cref="Chunks"/>
    /// and _queuedChunkPositions, and UnloadDistantChunks is the only place in the tree that removes
    /// from either. The bump is published AFTER the whole pass (which is spread
    /// over frames, so also whenever the foci change under it), so by the time a reader sees a new
    /// value every position dropped by that pass is genuinely needed again — a reader that saw this
    /// value unchanged across an interval knows no removal pass completed during it, which is what
    /// lets the generation workers' shared scan frontier trust a prefix it proved not-needed earlier
    /// (PERF_TODO C3, see ChunkScanFrontier).
    /// Do not move the increment up next to Chunks.TryRemove: a loaded chunk is in BOTH dictionaries
    /// (QueueChunk TryAdds to _queuedChunkPositions and never removes it), so the position only becomes
    /// needed at the _queuedChunkPositions.TryRemove below, and a bump published before that announces
    /// a transition that has not happened yet — which lets a frontier skip the position permanently.
    /// Distinct from <see cref="MeshVersion"/>, which also moves on meshing events and would reset the
    /// frontier constantly mid-stream.
    /// Written on the main thread, read by the generation workers; wraparound needs 2^31 removal passes
    /// inside one worker call and is not defended against.
    /// </summary>
    public int ChunkRemovalVersion => Volatile.Read(ref _chunkRemovalVersion);

    /// <summary>
    /// How many chunks are loaded. A maintained counter rather than <c>Chunks.Count</c>,
    /// which locks every segment of the dictionary to add the per-segment counts up.
    /// </summary>
    public int LoadedChunkCount => _loadedChunkCount;

    /// <summary>Dirty-set size, for tests asserting the scan cap paces the drain.</summary>
    internal int DirtyCount => _meshScheduler.DirtyCount;

    /// <inheritdoc cref="ChunkMeshScheduler.TakeOutOfMemory"/>
    internal bool TakeOutOfMemory() => _meshScheduler.TakeOutOfMemory();

    internal bool IsChunkDirty(long key) => _meshScheduler.IsDirty(key);

    /// <summary>Mesh-dispatcher state, for MeshSchedulingTests.</summary>
    internal int PendingMeshWorkCount => _meshScheduler.PendingMeshWorkCount;

    internal int ActiveMeshRunnerCount => _meshScheduler.ActiveMeshRunnerCount;

    internal int GeneratingMeshCount => _meshScheduler.GeneratingMeshCount;

    internal ChunkMeshScheduler MeshSchedulerForTests => _meshScheduler;

    /// <inheritdoc cref="ChunkMeshScheduler.MeshUploadBudget"/>
    public int MeshUploadBudget { get => _meshScheduler.MeshUploadBudget; set => _meshScheduler.MeshUploadBudget = value; }

    /// <summary>
    /// A world without geometry pools sets this (a server, a client in a test): finished meshes are marked and their
    /// light published, but any geometry is discarded (<see cref="Chunk.MarkMeshedHeadless"/>). False for the game,
    /// whose meshes upload to the shared pools.
    /// </summary>
    public bool Headless { get; set; }

    /// <summary>A server world sets this next to <see cref="Headless"/>: a mesh build stops at the light, all that a
    /// world nobody looks at needs of it. Set before any worker starts.</summary>
    public bool BuildsLightOnly { get; set; }

    /// <summary>
    /// The terrain a mesh build (a chunk's or a popping cell's), <see cref="GetFluidColumnTopGlobal"/> and the debris read per
    /// chunk column beyond the blocks (<see cref="ColumnTerrain"/>: heights, water levels, corner
    /// climate). Worldgen by default (<see cref="WorldgenColumnSource"/>, singleplayer and the
    /// server); a multiplayer client installs its <see cref="ClientChunkStreamer"/>, so streamed
    /// chunks (restored without worldgen, see <see cref="Chunk.RestoreFrom(ChunkSnapshot, bool)"/>)
    /// light, resolve their water surfaces and take their tint from server-supplied columns, and
    /// a chunk whose streamed columns have not arrived is not meshed yet (see
    /// <see cref="ChunkMeshScheduler.ProcessDirtyChunks"/>). Read by pool mesh builds
    /// (<see cref="ChunkLighting.FillColumns"/>), so an implementation must be thread-safe.
    /// </summary>
    public IColumnSource ColumnSource { get; set; } = WorldgenColumnSource.Instance;

    /// <summary>
    /// Called on the main thread each time a chunk takes a new mesh (its first, or a remesh after any block edit,
    /// fluid step or streamed change), after the mesh is in place. The map (<c>MapTracker</c>) listens to rescan the
    /// chunk's column; null when nothing listens (a server).
    /// </summary>
    public Action<Chunk>? ChunkMeshed { get; set; }

    /// <summary>
    /// Where this world's terrain comes from: the blocks of every chunk the save store does not
    /// hold (<see cref="CreateChunk"/>) and the <see cref="ColumnData"/> of every chunk column.
    /// Worldgen by default (<see cref="GeneratedWorldSource"/>); a server hosting a custom or
    /// imported map installs its own. Set before the generation workers start (their
    /// <c>Thread.Start</c> publishes it) and never changed afterwards; read on the generation
    /// workers (<see cref="CreateChunk"/>), the main thread (fluid wake, LOD edit hooks, spawn) and
    /// the LOD threads, so an implementation must be thread-safe.
    /// </summary>
    public IWorldSource WorldSource { get; set; } = GeneratedWorldSource.Instance;

    /// <summary>
    /// The man-made point lights (fueled lanterns, lit campfires, kilns, bloomeries) the mob spawn searches keep
    /// clear of beside the man-made block light; null (a client mirror, a bare test world) means none. Set by
    /// the authoritative world that owns those stations; read on the main thread only.
    /// </summary>
    public IManMadePointLights? ManMadePointLights { get; set; }

    /// <summary>The world's blocks on fire (<see cref="IBurningCells"/>), or null where there is no world (a bare
    /// manager in a test): what a mob keeps out of.</summary>
    public IBurningCells? Burning { get; set; }

    /// <summary>The world's lit campfires, the same way: a pile is no block fire, but a mob in one burns as well.</summary>
    public IBurningCells? Campfires { get; set; }

    /// <summary>The searches for a way round harm the world's mobs share in a tick; null (a bare manager in a test) is
    /// as many as they ask for.</summary>
    public HazardBudget? HazardSearches { get; set; }

    /// <inheritdoc cref="ChunkMeshScheduler.DirtyStartBudget"/>
    public int DirtyStartBudget { get => _meshScheduler.DirtyStartBudget; set => _meshScheduler.DirtyStartBudget = value; }

    private int _loadedChunkCount;

    // The focus array the last unload scan ran for, and how many frames ago that was. See
    // Update: chunks only leave the load sphere when a focus crosses a chunk border, and
    // StreamingFocus publishes a new array exactly then, so the reference is the whole test.
    private Vector3[]? _lastUnloadFoci;
    private int _framesSinceUnloadScan;

    // Frames after which the unload scan runs even though no focus has changed chunk.
    // Covers a chunk a generation worker registered just after a focus moved, which the
    // scan for that move could have missed.
    private const int UnloadScanFallbackFrames = 120;

    // The single camera focus the Update(Camera) overload streams around: it republishes only on
    // a chunk crossing, which keeps the reference-keyed unload gate quiet while the camera is still.
    private readonly StreamingFocus _cameraFocus = new();

    // Packed keys, like ChunkMeshScheduler's dirty set (PERF_TODO D1).
    private readonly ConcurrentDictionary<long, byte> _queuedChunkPositions = new();

    // Chunks whose block data was just generated, handed to the main thread so the fluid tick
    // can wake the water they brought in (FluidManager.WakeLoadedChunks). Filled by the
    // generation workers, drained on the main thread. Packed positions, not chunks: an entry can
    // outlive an unload, and a queue that falls behind a fast flight must not keep every chunk it
    // flew past alive.
    private readonly ConcurrentQueue<long> _loadedChunks = new();

    /// <inheritdoc cref="PlayerPlacedIndex.IsPlayerPlaced"/>
    public bool IsPlayerPlaced(int x, int y, int z) => _placedIndex.IsPlayerPlaced(x, y, z);

    /// <inheritdoc cref="PlayerPlacedIndex.MarkPlayerPlaced"/>
    public void MarkPlayerPlaced(int x, int y, int z) => _placedIndex.MarkPlayerPlaced(x, y, z);

    /// <inheritdoc cref="PlayerPlacedIndex.UnmarkPlayerPlaced"/>
    public void UnmarkPlayerPlaced(int x, int y, int z) => _placedIndex.UnmarkPlayerPlaced(x, y, z);

    /// <inheritdoc cref="PlayerPlacedIndex.PlayerPlacedChunkCount"/>
    internal int PlayerPlacedChunkCount => _placedIndex.PlayerPlacedChunkCount;

    /// <summary>
    /// One frame streaming around <paramref name="camera"/> alone: the single-focus form of
    /// <see cref="Update(Vector3[])"/>, for callers with one camera and no
    /// <see cref="StreamingFocus"/> of their own. A null camera does nothing.
    /// </summary>
    public void Update(Camera camera)
    {
        if (camera == null) return;

        _cameraFocus.SetEye(camera.Position);
        Update(_cameraFocus.Chunks);
    }

    /// <summary>
    /// One frame of chunk lifecycle around every focus in <paramref name="foci"/> (chunk positions,
    /// a <see cref="StreamingFocus.Chunks"/> snapshot): chunks outside the load radius of all of
    /// them unload, and finished meshes and dirty chunks are taken nearest-focus first. Pass the
    /// same array reference for as long as the foci are unchanged - a new reference is what runs the
    /// unload scan. An empty array streams nothing: no unload, no upload, no new build, and every
    /// queue is kept for the frame a focus comes back. Main thread only.
    /// </summary>
    public void Update(Vector3[] foci)
    {
        // Before the unload scan, so a chunk restored and then unloaded again is snapshotted
        // with its placements already in the index (PlacedIndicesOf also merges any still held
        // on the chunk, so neither order loses them)
        _placedIndex.AdoptRestoredPlacements();

        // Every frame, so marks posted while no focus streams (a server with nobody on it) do not pile up
        _meshScheduler.DrainDirtyInbox();

        if (foci.Length == 0) return;

        // A loaded chunk can only fall out of range when a focus crosses a chunk border (or one
        // leaves), which is exactly when a new focus array is published, so scanning every loaded
        // chunk on the frames in between finds nothing. The periodic fallback covers a chunk
        // registered by a generation worker just after a move.
        FrameProfiler.Begin(ProfileSection.ChunkUnload);
        if (!ReferenceEquals(foci, _lastUnloadFoci) || ++_framesSinceUnloadScan >= UnloadScanFallbackFrames)
        {
            _lastUnloadFoci = foci;
            _framesSinceUnloadScan = 0;
            _unloadScanDue = true;
            // A focus that moves back may want what a scan still under way has dropped
            AnnounceRemovals();
        }
        UnloadDistantChunks(foci);
        FrameProfiler.End(ProfileSection.ChunkUnload);

        FrameProfiler.Begin(ProfileSection.ChunkApply);
        _meshScheduler.ApplyCompletedMeshes(foci);
        FrameProfiler.End(ProfileSection.ChunkApply);

        FrameProfiler.Begin(ProfileSection.ChunkDirty);
        _meshScheduler.ProcessDirtyChunks(foci);
        FrameProfiler.End(ProfileSection.ChunkDirty);
    }

    // The unload scan under way over every loaded chunk (null between scans), whether another must follow it because the
    // foci moved meanwhile, and whether a chunk left since the last bump of the removal version. Main thread only.
    private IEnumerator<KeyValuePair<long, Chunk>>? _unloadScan;
    private bool _unloadScanDue;
    private bool _removalsUnannounced;

    /// <summary>Whether an unload scan is under way or due (tests).</summary>
    internal bool IsUnloading => _unloadScanDue || _unloadScan != null;

    /// <summary>
    /// Drops the loaded chunks that lie outside the load radius of every focus: a chunk stays
    /// while ANY focus keeps it, so two players far apart each keep their own sphere. The scan over the ~17,000 loaded
    /// chunks is spread, <see cref="StreamingConfig.ChunkUnloadScanPerFrame"/> looked at and at most
    /// <see cref="StreamingConfig.ChunkUnloadsPerFrame"/> dropped a frame: a border crossing took 1-3 ms in one frame.
    /// A scan under way always runs to its end before the next starts, so fast flight never starves its tail.
    /// </summary>
    private void UnloadDistantChunks(Vector3[] foci)
    {
        if (_unloadScan == null)
        {
            if (!_unloadScanDue) return;
            _unloadScanDue = false;
            // The ConcurrentDictionary enumerator is lock-free and copies nothing (unlike Keys), and entries may come
            // and go while it is held: one it misses is found by a later scan. Enumerating the PACKED table hands the
            // key straight to the four dictionary removals below instead of packing the position back up.
            _unloadScan = Chunks.Packed.GetEnumerator();
        }

        var unloads = StreamingConfig.ChunkUnloadsPerFrame;
        for (var looks = StreamingConfig.ChunkUnloadScanPerFrame; looks > 0 && unloads > 0; looks--)
        {
            if (!_unloadScan.MoveNext())
            {
                _unloadScan.Dispose();
                _unloadScan = null;
                // After the whole scan, not once per frame of it: every bump restarts the generation workers' scans
                AnnounceRemovals();
                return;
            }

            var key = _unloadScan.Current.Key;
            if (StreamingFocus.WithinRadius(foci, ChunkKey.ToVector3(key), StreamingConfig.ChunkRadiusSq)) continue;
            if (!Chunks.TryRemovePacked(key, out var chunk)) continue;

            unloads--;
            _removalsUnannounced = true;

            // Persist the edits before anything forgets them: Enqueue publishes the pending
            // snapshot, and only after that may the position leave _queuedChunkPositions (which
            // is what lets a generation worker queue it again and look it up in the store) and
            // the placement bucket be dropped. No profiler span of its own: this already runs
            // inside ChunkUnload, and sections cannot nest.
            if (_saveStore != null && chunk.ModifiedSinceSave)
                _saveStore.Enqueue(key, chunk.TakeSnapshot(_placedIndex.PlacedIndicesOf(chunk, key)));

            // Dispose nulls both slices, so the Renderable bookkeeping has to happen first
            _renderLists.RemoveRenderable(chunk);
            // A chunk leaving the world opens the cave cull's walk even when it had nothing to draw.
            _renderLists.MeshVersion++;
            chunk.Dispose();
            Interlocked.Decrement(ref _loadedChunkCount);
            _queuedChunkPositions.TryRemove(key, out _);
            _meshScheduler.ForgetChunk(key);

            // The placements leave with the chunk: into its snapshot above when a store is
            // attached (a restored chunk brings them back), forgotten with the regenerated
            // chunk otherwise. The bucket IS the chunk, so that is one dictionary removal
            // instead of a scan of every placement.
            _placedIndex.ForgetChunk(key);
        }
    }

    // Bumps the removal version if a chunk left since the last bump. Never inside the unload loop: the position only
    // becomes needed once it has left _queuedChunkPositions too, and the gate keeps a settled world (the 120-frame
    // fallback scan at Update, which finds nothing) from bumping at all and restarting four scans twice a second.
    private void AnnounceRemovals()
    {
        if (!_removalsUnannounced) return;
        _removalsUnannounced = false;
        Interlocked.Increment(ref _chunkRemovalVersion);
    }

    /// <summary>
    /// Snapshots up to <paramref name="maxSnapshots"/> loaded chunks holding unsaved edits into
    /// the save store without unloading them, and returns how many it wrote (0 with no store).
    /// The autosave calls it with a per-call cap and continues next frame while the cap is hit;
    /// a final save passes <see cref="int.MaxValue"/>. Main thread only; not profiler-bracketed,
    /// since the caller already runs inside its own section.
    /// </summary>
    public int FlushModified(int maxSnapshots)
    {
        if (_saveStore == null || maxSnapshots <= 0) return 0;

        var written = 0;
        foreach (var kvp in Chunks.Packed)
        {
            var chunk = kvp.Value;
            if (!chunk.IsBlockDataReady || !chunk.ModifiedSinceSave) continue;

            _saveStore.Enqueue(kvp.Key, chunk.TakeSnapshot(_placedIndex.PlacedIndicesOf(chunk, kvp.Key)));
            if (++written >= maxSnapshots) break;
        }

        return written;
    }

    /// <summary>
    /// Unloads every chunk at once and empties every table this manager and its components keep, handing each
    /// chunk's geometry-pool slices back to the shared pools (which stay alive for the next
    /// world). Takes no snapshots: the caller has already flushed the modified chunks. Main
    /// thread only (it frees GL slices).
    /// <para>
    /// PRECONDITION: the generation worker is stopped and joined
    /// (<see cref="ChunkGenerationWorker.Stop"/> returned true) and <see cref="DrainMeshWork"/>
    /// returned true, so no thread can add to <see cref="Chunks"/>, the completed-mesh queue or
    /// the pending mesh work while this runs. Never call it while the workers run: a straggler
    /// could register a chunk after the sweep, or write into a chunk that was just freed.
    /// Calling it twice is a no-op the second time.
    /// </para>
    /// </summary>
    public void ReleaseAll()
    {
        foreach (var kvp in Chunks.Packed)
        {
            if (!Chunks.TryRemovePacked(kvp.Key, out var chunk)) continue;

            // Dispose nulls both slices, so the Renderable bookkeeping has to happen first,
            // exactly as UnloadDistantChunks orders it
            _renderLists.RemoveRenderable(chunk);
            chunk.Dispose();
        }

        // Belt and braces: every renderable chunk was in Chunks, so both lists are empty already
        Renderable.Clear();
        TranslucentRenderable.Clear();
        ChestChunks.Clear();
        PartChunks.Clear();
        EmitterChunks.Clear();

        _unloadScan = null;
        _unloadScanDue = false;
        _meshScheduler.Release();
        _placedIndex.Release();
        while (_loadedChunks.TryDequeue(out _)) { }

        _queuedChunkPositions.Clear();

        Interlocked.Exchange(ref _loadedChunkCount, 0);
        _renderLists.MeshVersion++;
        Interlocked.Increment(ref _chunkRemovalVersion);
        _lastUnloadFoci = null;
    }

    /// <summary>
    /// Creates a chunk and generates (or restores, see <see cref="CreateChunk"/>) its block
    /// data synchronously.
    /// Called from the generation worker thread which already iterates by distance.
    /// </summary>
    public void QueueChunk(Vector3 pos)
    {
        var key = ChunkKey.Pack(pos);
        if (Chunks.ContainsPacked(key) || !_queuedChunkPositions.TryAdd(key, 0))
            return;

        // Create chunk AND generate block data right here.
        // This is called from the generation worker's background thread,
        // which already processes closest chunks first.
        var chunk = CreateChunk(pos, key);
        Chunks.SetPacked(key, chunk);
        Interlocked.Increment(ref _loadedChunkCount);
        _loadedChunks.Enqueue(key);
        // Only once published: AdoptRestoredPlacements skips a chunk that is not the live one at
        // its position, so a restored chunk queued before SetPacked could be dequeued early, read
        // as stale and lose its player-placed cells for the session.
        if (chunk.IsRestored)
            _placedIndex.EnqueueRestored(chunk);

        // Mark this chunk and neighbors dirty for meshing
        _meshScheduler.MarkDirtyKey(key);
        MarkNeighborsDirtyOnArrival(chunk);
    }

    /// <summary>
    /// Re-dirties the neighbors a newly published chunk changes: all six face neighbors (it may
    /// complete their neighborhood and it borders their faces), and every edge or corner neighbor
    /// whose last build lit it while a chunk of its neighborhood was missing
    /// (<see cref="Chunk.LitWithMissingNeighbor"/>), since that build read this chunk as air and
    /// a roof here let the sky into it. An all-air arrival reads exactly as the air it replaced,
    /// so it wakes no edge or corner neighbor.
    /// </summary>
    private void MarkNeighborsDirtyOnArrival(Chunk chunk)
    {
        var px = MathUtils.FloorToInt(chunk.Position.X);
        var py = MathUtils.FloorToInt(chunk.Position.Y);
        var pz = MathUtils.FloorToInt(chunk.Position.Z);
        var wakeDiagonals = chunk.SolidCount > 0;
        // Pairs with the build's flag write before its neighbor probe: either that probe sees
        // this chunk, or the flag read below sees the build's pessimistic true
        if (wakeDiagonals) Interlocked.MemoryBarrier();
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        for (var dz = -1; dz <= 1; dz++)
        {
            var offAxes = (dx != 0 ? 1 : 0) + (dy != 0 ? 1 : 0) + (dz != 0 ? 1 : 0);
            if (offAxes == 0 || (offAxes > 1 && !wakeDiagonals)) continue;
            if (!Chunks.TryGetValue(px + dx, py + dy, pz + dz, out var neighbor)) continue;
            if (offAxes > 1 && !neighbor.LitWithMissingNeighbor) continue;
            _meshScheduler.MarkDirtyKey(ChunkKey.Pack(px + dx, py + dy, pz + dz));
        }
    }

    /// <summary>
    /// The world's site lock: whether the cell (x, y, z) lies inside a structure that still stands unconquered (a desert
    /// pyramid or a Lost Garden before its boss falls), so a <see cref="BlockType.IsSiteLocked"/> block there is unbreakable. Null in a
    /// world without one (every site-locked block is then an ordinary block). Read on the main thread.
    /// </summary>
    public Func<int, int, int, bool>? SiteLock { get; set; }

    /// <summary>
    /// The world's chest lock: whether the structure a loot chest (id, state, x, y, z) was built into has not been opened up
    /// as far as the chest yet. Asked only of a sealed chest, through <see cref="IsChestBarred"/>. Null in a world without
    /// one (no chest is then barred). Read on the main thread.
    /// </summary>
    public Func<ushort, byte, int, int, int, bool>? ChestLock { get; set; }

    /// <summary>Whether (x, y, z) is a chest nobody is meant to reach yet: a loaded chest that generation made
    /// (<see cref="ChestProfile.IsSealed"/>) where the <see cref="ChestLock"/> holds. It neither opens nor breaks
    /// (<see cref="IsUnbreakableAt"/>), for a creative player too.</summary>
    public bool IsChestBarred(int x, int y, int z) =>
        ChestLock is { } barred && TryGetCell(x, y, z, out var id, out var state)
        && BlockType.ById[id]?.Chest != null && ChestProfile.IsSealed(state) && barred(id, state, x, y, z);

    /// <summary>Whether no gameplay path may remove block <paramref name="id"/> at (x, y, z): an unbreakable block
    /// anywhere, a chest that is barred (<see cref="IsChestBarred"/>), a site-locked one where the <see cref="SiteLock"/> holds its cell or, for a half of a two-cell block
    /// (<see cref="TallBlock"/>), the cell of the other half standing beside it: the pair is locked as one. The lock is on
    /// what the site was built of, so it never holds a cell a player placed (<see cref="IsPlayerPlaced"/>).</summary>
    public bool IsUnbreakableAt(ushort id, int x, int y, int z)
    {
        if (BlockType.IsUnbreakable(id)) return true;
        if (BlockType.ById[id]?.Chest != null && IsChestBarred(x, y, z)) return true;
        if (!BlockType.IsSiteLocked(id) || SiteLock == null) return false;
        if (IsBuiltInLockedSite(x, y, z)) return true;
        if (!TallBlock.TryGetPartner(id, GetStateGlobal(x, y, z), new Vector3(x, y, z), out var partner, out var partnerId))
            return false;
        int px = (int)partner.X, py = (int)partner.Y, pz = (int)partner.Z;
        return IsBuiltInLockedSite(px, py, pz) && TryGetCell(px, py, pz, out var there, out _) && there == partnerId;
    }

    private bool IsBuiltInLockedSite(int x, int y, int z) => SiteLock!(x, y, z) && !IsPlayerPlaced(x, y, z);

    /// <summary>Whether a client has to be told that a player placed the block <paramref name="id"/> at (x, y, z): only a
    /// site-locked one, whose lock asks (<see cref="IsUnbreakableAt"/>).</summary>
    public bool IsPlacedSiteLocked(ushort id, int x, int y, int z) =>
        BlockType.IsSiteLocked(id) && IsPlayerPlaced(x, y, z);

    /// <summary>This world's raw cell writes, shared by every chunk made here (<see cref="Chunk.WriteHook"/>); a
    /// server observes it to journal them for its clients.</summary>
    public CellWriteHook CellWrites { get; } = new();

    /// <summary>
    /// Builds the chunk at <paramref name="pos"/> with its block data ready; the single seam for
    /// where a chunk's blocks come from. The save store wins: a chunk it holds for
    /// <paramref name="key"/> (a pending snapshot the writer has not landed yet counts, which is
    /// what makes an immediate fly-back safe) is restored against the world source's column.
    /// Otherwise <see cref="WorldSource"/> fills it, which for the default source is worldgen
    /// (<see cref="Chunk.IsRestored"/> tells a generated chunk from a restored or supplied one).
    /// Runs on a generation worker; registering the chunk is the caller's, and so is queueing a
    /// restored one for the main thread to adopt its player-placed cells, which must happen after
    /// the chunk is published (see <see cref="QueueChunk"/>).
    /// </summary>
    internal Chunk CreateChunk(Vector3 pos, long key)
    {
        var cx = MathUtils.FloorToInt(pos.X);
        var cz = MathUtils.FloorToInt(pos.Z);
        using var _ = TraceRecorder.Zone("chunkGen");
        if (_saveStore != null && _saveStore.TryLoad(key, out var snapshot))
        {
            var restored = new Chunk(_gl, pos, generateBlockData: false) { WriteHook = CellWrites };
            restored.RestoreFrom(snapshot, WorldSource.GetColumn(cx, cz));
            return restored;
        }

        // The default source's Fill is the GenerateBlockData call the constructor used to make
        var chunk = new Chunk(_gl, pos, generateBlockData: false) { WriteHook = CellWrites };
        WorldSource.Fill(chunk);
        return chunk;
    }

    /// <summary>
    /// Pops one chunk that finished generating since the last call, oldest first; null for one that
    /// was unloaded before its turn. False once the queue is empty.
    /// </summary>
    public bool TryDequeueLoaded(out Chunk? chunk)
    {
        chunk = null;
        if (!_loadedChunks.TryDequeue(out var key)) return false;
        if (Chunks.TryGetPacked(key, out var live) && live.IsBlockDataReady) chunk = live;
        return true;
    }

    /// <summary>
    /// A network snapshot of the loaded chunk at a position, for a server streaming it to a client, with the
    /// player-placed cells a client needs (<see cref="IsPlacedSiteLocked"/>).
    /// False when that chunk is not loaded (it is never generated here, so a client request cannot
    /// force extra generation). Main thread only, like every chunk-table read.
    /// </summary>
    public bool TryCaptureChunk(int cx, int cy, int cz, [MaybeNullWhen(false)] out ChunkSnapshot snapshot)
    {
        snapshot = null;
        if (!Chunks.TryGetValue(cx, cy, cz, out var chunk) || !chunk.IsBlockDataReady)
            return false;
        var placed = _placedIndex.PlacedIndicesOf(chunk, ChunkKey.Pack(cx, cy, cz));
        if (placed != null) placed = Array.FindAll(placed, i => BlockType.IsSiteLocked(chunk.Storage.Get(i)));
        snapshot = chunk.CaptureForNetwork(placed);
        return true;
    }

    /// <summary>
    /// Registers a chunk streamed from the server, restored with no worldgen (see
    /// <see cref="Chunk.RestoreFrom(ChunkSnapshot, bool)"/>), and schedules it and its neighbors
    /// for meshing. Main thread only. An already-present chunk is left alone: a client-side edit
    /// must not be overwritten by a snapshot that merely arrived late.
    /// </summary>
    public void ApplyStreamedChunk(Vector3 pos, ChunkSnapshot snapshot)
    {
        var key = ChunkKey.Pack(pos);
        if (Chunks.ContainsPacked(key))
            return;

        var chunk = new Chunk(_gl, pos, generateBlockData: false) { WriteHook = CellWrites };
        chunk.RestoreFrom(snapshot, streamedColumns: true);
        Chunks.SetPacked(key, chunk);
        Interlocked.Increment(ref _loadedChunkCount);
        // Adopted at once: a cell change that follows in the same frame must find the marks it clears
        if (chunk.RestoredPlayerPlaced != null)
        {
            _placedIndex.EnqueueRestored(chunk);
            _placedIndex.AdoptRestoredPlacements();
        }
        // Not queued on _loadedChunks: that queue feeds the worldgen water wake
        // (FluidManager.WakeLoadedChunks), which a client never runs, so every streamed chunk
        // would sit in it for the rest of the session.
        _meshScheduler.MarkDirtyKey(key);
        MarkNeighborsDirtyOnArrival(chunk);
    }

    /// <inheritdoc cref="ChunkMeshScheduler.DrainMeshWork"/>
    public bool DrainMeshWork(TimeSpan timeout) => _meshScheduler.DrainMeshWork(timeout);

    /// <inheritdoc cref="ChunkMeshScheduler.MarkDirty"/>
    public void MarkDirty(Vector3 pos) => _meshScheduler.MarkDirty(pos);

    /// <summary>Re-dirties every loaded chunk that may hold canopy leaves, and with <paramref name="turf"/> any that
    /// may hold turf (<see cref="GrassSkirt"/>) and the chunks around it, which it spreads onto (<see cref="TopSpread"/>), after <see cref="LeafStyle.Current"/> changed; the rest keep their meshes. A build already in flight keeps its entry, so it meshes again.
    /// Returns how many chunks were marked.</summary>
    public int RemeshFoliage(bool turf)
    {
        var marked = new HashSet<long>();
        foreach (var (key, chunk) in Chunks.Packed)
        {
            if (LeafStyle.MayHoldFoliage(chunk.Storage.IdSpan, turf: false)) marked.Add(key);
            if (!turf || !LeafStyle.MayHoldFoliage(chunk.Storage.IdSpan, turf: true)) continue;
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++)
            {
                var beside = ChunkKey.Pack(chunk.Position + new Vector3(dx, 0, dz));
                if (Chunks.ContainsPacked(beside)) marked.Add(beside);
            }
        }
        foreach (var key in marked) _meshScheduler.MarkDirtyKey(key);
        return marked.Count;
    }

    /// <inheritdoc cref="ChunkMeshScheduler.MarkEditDirty"/>
    public void MarkEditDirty(Vector3 cell, ushort previous, ushort id, Vector3 own) =>
        _meshScheduler.MarkEditDirty(cell, previous, id, own);

    /// <inheritdoc cref="ChunkMeshScheduler.MarkLightDirty"/>
    public void MarkLightDirty(Vector3 min, Vector3 max) => _meshScheduler.MarkLightDirty(min, max);

    /// <inheritdoc cref="ChunkMeshScheduler.ImmediateRemesh"/>
    public void ImmediateRemesh(Vector3 pos) => _meshScheduler.ImmediateRemesh(pos);

    /// <summary>
    /// Opens a batch of block edits that closes when the returned scope is disposed: the immediate remeshes they ask
    /// for are held back and each chunk is meshed once at the end (<see cref="ChunkMeshScheduler.BeginBatch"/>). For
    /// one action that edits many cells at once, which would otherwise rebuild the same chunk for every cell.
    /// </summary>
    public RemeshBatch BatchRemesh()
    {
        _meshScheduler.BeginBatch();
        return new RemeshBatch(_meshScheduler);
    }

    /// <summary>An open batch of block edits (<see cref="BatchRemesh"/>); disposing it meshes what they touched.</summary>
    public readonly struct RemeshBatch : IDisposable
    {
        private readonly ChunkMeshScheduler _scheduler;

        internal RemeshBatch(ChunkMeshScheduler scheduler) => _scheduler = scheduler;

        /// <inheritdoc />
        public void Dispose() => _scheduler.EndBatch();
    }

    /// <summary>
    /// Opens a batch of block edits none of which may cost this frame a mesh: until the returned scope is disposed every
    /// remesh they ask for, immediate ones included, is noted, and then each touched chunk goes to the mesh workers once
    /// (<see cref="ChunkMeshScheduler.BeginDefer"/>). For a simulation that writes many cells through the ordinary edit
    /// path (a gravel collapse): the picture follows a few frames later, so what moves has to cover for the cells until
    /// <see cref="Chunk.ShownEdits"/> says the mesh holds them.
    /// </summary>
    public RemeshDeferral DeferRemesh()
    {
        _meshScheduler.BeginDefer();
        return new RemeshDeferral(_meshScheduler);
    }

    /// <summary>An open deferred batch of block edits (<see cref="DeferRemesh"/>); disposing it queues what they
    /// touched.</summary>
    public readonly struct RemeshDeferral : IDisposable
    {
        private readonly ChunkMeshScheduler _scheduler;

        internal RemeshDeferral(ChunkMeshScheduler scheduler) => _scheduler = scheduler;

        /// <inheritdoc />
        public void Dispose() => _scheduler.EndDefer();
    }

    /// <inheritdoc cref="ChunkMeshScheduler.HoldRemesh"/>
    public void HoldRemesh(Vector3 pos) => _meshScheduler.HoldRemesh(pos);

    /// <inheritdoc cref="ChunkMeshScheduler.ReleaseRemesh"/>
    public void ReleaseRemesh(Vector3 pos) => _meshScheduler.ReleaseRemesh(pos);

    /// <inheritdoc cref="ChunkMeshScheduler.RemeshHeld"/>
    public void RemeshHeld(Vector3 pos) => _meshScheduler.RemeshHeld(pos);

    /// <inheritdoc cref="ChunkMeshScheduler.IsHeldMeshBuilt"/>
    public bool IsHeldMeshBuilt(Vector3 pos) => _meshScheduler.IsHeldMeshBuilt(pos);

    /// <inheritdoc cref="ChunkMeshScheduler.ShowHeldMesh"/>
    public void ShowHeldMesh(Vector3 pos) => _meshScheduler.ShowHeldMesh(pos);

    /// <inheritdoc cref="ChunkMeshScheduler.ImmediateRemeshWithBorders"/>
    public void ImmediateRemeshWithBorders(Vector3 chunkPos, Vector3 cell) => _meshScheduler.ImmediateRemeshWithBorders(chunkPos, cell);

    /// <summary>
    /// Reads a block at world coordinates. Unloaded chunks read as air.
    /// </summary>
    public ushort GetBlockGlobal(int x, int y, int z)
    {
        return Chunks.TryGetValue(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift,
            out var chunk)
            ? chunk.GetLocalBlock(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask)
            : BlockType.Air;
    }

    /// <summary>
    /// The loaded chunk owning a world cell, or null when it is not loaded. A chunk present in
    /// <see cref="Chunks"/> always has ready block data (<see cref="QueueChunk"/> generates
    /// before inserting), but the flag is checked anyway so the contract holds if that changes.
    /// </summary>
    public Chunk? ChunkAt(int x, int y, int z)
    {
        return Chunks.TryGetValue(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift,
            out var chunk) && chunk.IsBlockDataReady ? chunk : null;
    }

    /// <summary>
    /// Reads a world cell's block id and state byte, returning false when its chunk is not
    /// loaded. The fluid simulation must use this rather than <see cref="GetBlockGlobal"/>:
    /// "unloaded" reads as air there, which would make water pour into unloaded space.
    /// </summary>
    public bool TryGetCell(int x, int y, int z, out ushort id, out byte state)
    {
        var chunk = ChunkAt(x, y, z);
        if (chunk == null)
        {
            id = 0;
            state = 0;
            return false;
        }

        var lx = x & Chunk.SizeMask;
        var ly = y & Chunk.SizeMask;
        var lz = z & Chunk.SizeMask;
        id = chunk.GetLocalBlock(lx, ly, lz);
        state = chunk.GetLocalState(lx, ly, lz);
        return true;
    }

    /// <summary>Reads a world cell's state byte; 0 when its chunk is not loaded (which is also
    /// what a source reads as, so pair it with a loaded check when that matters).</summary>
    public byte GetStateGlobal(int x, int y, int z)
    {
        var chunk = ChunkAt(x, y, z);
        return chunk?.GetLocalState(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask) ?? 0;
    }

    /// <inheritdoc cref="ChunkFluidQueries.GetFluidSurfaceGlobal"/>
    public float GetFluidSurfaceGlobal(int x, int y, int z) => ChunkFluidQueries.GetFluidSurfaceGlobal(this, x, y, z);

    /// <inheritdoc cref="ChunkFluidQueries.GetFluidColumnTopGlobal"/>
    public float GetFluidColumnTopGlobal(int x, int y, int z) => ChunkFluidQueries.GetFluidColumnTopGlobal(this, x, y, z);

    /// <inheritdoc cref="ChunkFluidQueries.GetFluidFlowGlobal"/>
    public Vector3 GetFluidFlowGlobal(int x, int y, int z) => ChunkFluidQueries.GetFluidFlowGlobal(this, x, y, z);

    /// <inheritdoc cref="ChunkFluidQueries.IsHotWaterGlobal"/>
    public bool IsHotWater(int x, int y, int z) => ChunkFluidQueries.IsHotWaterGlobal(this, x, y, z);

    /// <inheritdoc cref="ChunkFluidQueries.GetFluidFlowRawGlobal"/>
    internal Vector3 GetFluidFlowRawGlobal(int x, int y, int z) => ChunkFluidQueries.GetFluidFlowRawGlobal(this, x, y, z);

    /// <summary>
    /// Checks if a chunk needs to be created at the given position.
    /// </summary>
    public bool NeedsChunk(Vector3 pos)
    {
        // One pack for both probes. The && still short-circuits, so a position already loaded
        // costs exactly one probe, as it did before.
        var key = ChunkKey.Pack(pos);
        return !Chunks.ContainsPacked(key) && !_queuedChunkPositions.ContainsKey(key);
    }

    /// <summary>
    /// The terrain height of the column at (<paramref name="x"/>, <paramref name="z"/>) from the
    /// world's source (<see cref="WorldSource"/>: worldgen by default): the top solid
    /// cell before player edits, the same lookup the mob spawn ring uses. A source answers every
    /// column, so it is always available.
    /// </summary>
    public bool TryGroundHeight(int x, int z, out int height)
    {
        var column = WorldSource.GetColumn(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z));
        height = column.Heights[VoxelCoords.ColumnIndex(VoxelCoords.WorldToLocal(x), VoxelCoords.WorldToLocal(z))];
        return true;
    }
}
