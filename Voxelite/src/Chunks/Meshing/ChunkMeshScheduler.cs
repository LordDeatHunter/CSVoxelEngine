using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Chunks.Streaming;
using VoxelEngine.Lod;
using VoxelEngine.Rendering.Geometry;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The chunk mesh pipeline: the dirty set, the per-frame dirty scan that starts builds, the
/// thread-pool runners that build them, the completed queue and the budgeted main-thread upload,
/// plus the synchronous remesh paths edits use. Owned by <see cref="ChunkManager"/>, which
/// forwards the public members and drives <see cref="ApplyCompletedMeshes"/> and
/// <see cref="ProcessDirtyChunks"/> from its Update. Builds run on pool threads; everything
/// else here is main thread only except <see cref="MarkDirtyKey"/> (generation workers too).
/// </summary>
internal sealed class ChunkMeshScheduler(ChunkManager manager, ChunkRenderLists renderLists,
    ChunkGeometryPool? opaqueGeometry, ChunkGeometryPool? translucentGeometry)
{
    /// <summary>Dirty-set size, for tests asserting the scan cap paces the drain.</summary>
    internal int DirtyCount
    {
        get
        {
            DrainDirtyInbox();
            return _dirtyChunks.Count;
        }
    }

    internal bool IsDirty(long key)
    {
        DrainDirtyInbox();
        return _dirtyChunks.Contains(key) || _picker.Pacer.IsWaiting(key);
    }

    /// <summary>Mesh-dispatcher state, for MeshSchedulingTests.</summary>
    internal int PendingMeshWorkCount => _pendingMeshWork.Count;

    internal int ActiveMeshRunnerCount => Volatile.Read(ref _activeMeshRunners);

    internal int GeneratingMeshCount => _generatingMeshes.Count;

    /// <summary>Completed output count for deterministic scheduler tests.</summary>
    internal int CompletedMeshCount => _completedMeshQueue.Count;

    /// <summary>Observes result payloads before the main-thread apply path in headless tests.</summary>
    internal Action<Chunk, ChunkMeshData>? MeshBeforeApplyForTests { get; set; }

    /// <summary>Pauses after a worker has produced its snapshot result but before publication.</summary>
    internal Action<Chunk, ChunkMeshData>? MeshGeneratedForTests { get; set; }

    // Deterministic worker barriers for the unload/reload regression tests.
    internal Action<Chunk>? BeforeBuildForTests { get; set; }
    internal Action<Chunk>? BuildAcceptedForTests { get; set; }
    internal Action<Chunk>? BuildFinishedForTests { get; set; }

    /// <summary>
    /// Finished meshes <see cref="ApplyCompletedMeshes"/> uploads per frame at most, in
    /// <see cref="StreamingConfig.MeshUploadMillisecondsPerMesh"/> each (the rest wait for the next). Defaults to <see cref="StreamingConfig.MaxMeshUploadsPerFrame"/>; World raises it
    /// while a world is loading and restores it when the world starts playing. Main thread only.
    /// </summary>
    public int MeshUploadBudget { get; set; } = StreamingConfig.MaxMeshUploadsPerFrame;

    /// <summary>
    /// Mesh builds <see cref="ProcessDirtyChunks"/> starts per frame. Defaults to
    /// <see cref="StreamingConfig.MaxDirtyChunksPerFrame"/>; raised by World while loading and
    /// restored at the flip to playing, like <see cref="MeshUploadBudget"/>. Main thread only.
    /// </summary>
    public int DirtyStartBudget { get; set; } = StreamingConfig.MaxDirtyChunksPerFrame;

    // The sequence number stamps each result with the order it finished in. ApplyCompletedMeshes
    // sorts by distance, and two results for the same chunk (an older one re-queued by the
    // upload budget, plus a newer rebuild) tie there, so without it the unstable sort could
    // apply them newest-first and leave the stale mesh on screen.
    private readonly ConcurrentQueue<(Vector3 pos, Chunk chunk, ChunkMeshData meshData, long revision, long seq)> _completedMeshQueue = new();
    private long _meshSequence;
    // Keyed on ChunkKey.Pack rather than the Vector3 chunk position: every probe here sits on a
    // hot path (the dirty scan, QueueChunk's six-neighbor fan-out) and a packed long hashes once
    // where a Vector3 hashes three floats (PERF_TODO D1). CellKey's block-cell keys share the
    // same 21-bit bit math at block scale.
    // Main thread only. Every other thread, and every caller outside this class, posts to
    // _dirtyInbox instead, which DrainDirtyInbox folds in before any read. It used to be one shared
    // ConcurrentDictionary, and the dirty scan's per-entry TryRemove then spent most of its time in
    // Monitor.Enter_Slowpath on the stripe locks the BelowNormal generation workers held while
    // adding (PERF.md "Dirty set off the workers' locks").
    private readonly HashSet<long> _dirtyChunks = new();

    // Marks from any thread, lock-free. Duplicates are fine: the set dedupes on drain. A mark drained
    // after the scan that would have seen it is simply scanned next frame, and a mark is enqueued only
    // after what it announces is published (QueueChunk's SetPacked), so a scan that runs after the
    // drain that took it sees that state.
    private readonly ConcurrentQueue<long> _dirtyInbox = new();

    // The value owns the claim. An unloaded chunk's old worker must not remove a replacement's
    // claim for the same packed position when it eventually leaves its finally block.
    private readonly ConcurrentDictionary<long, Chunk> _generatingMeshes = new();

    // Chooses which dirty chunks start building each frame; shares the dirty set and the in-flight claims
    private readonly DirtyChunkPicker _picker = new(manager);

    // Which chunks go without a mesh while the GPU has no memory for all of them
    private readonly MeshShortage _shortage = new(renderLists);

    // Which chunks are near enough to mesh their crystals and ore rocks
    private readonly ClusterReach _clusters = new();

    // Mesh builds are dispatched as plain thread-pool work items rather than one
    // Task.Run(async ...) per chunk: at up to MaxDirtyChunksPerFrame starts a frame, the closure +
    // delegate + Task + state machine per start fed the streaming gen0 rate (PERF_TODO C4).
    // Scheduling now only enqueues a (pos, chunk) pair; at most MaxConcurrentMeshGenerations
    // runners are in flight and each drains the queue, so the old semaphore's cap survives with
    // nothing ever blocking on a wait. Main thread enqueues (ProcessDirtyChunks), pool threads
    // dequeue.
    private readonly ConcurrentQueue<(Vector3 pos, Chunk chunk)> _pendingMeshWork = new();
    private int _activeMeshRunners;

    /// <summary>
    /// One drain pass over <see cref="_pendingMeshWork"/>, queued straight to the thread pool
    /// instead of wrapped in a Task. It carries nothing but its scheduler, so scheduling a chunk
    /// costs no closure, delegate, state machine or Task - the chunk travels in the queue. One
    /// instance is allocated per dispatch, not per chunk: a runner keeps draining until the queue
    /// is empty, so dispatches are far rarer than builds under load and at most
    /// <see cref="StreamingConfig.MaxConcurrentMeshGenerations"/> exist at once. A fresh
    /// instance per dispatch also means no work item is ever queued twice.
    /// </summary>
    private sealed class MeshRunner(ChunkMeshScheduler owner) : IThreadPoolWorkItem
    {
        public void Execute() => owner.RunMeshWork();
    }

    internal void ApplyCompletedMeshes(Vector3[] foci)
    {
        var now = Environment.TickCount64;
        if (_shortage.IsRetryDue(now))
            _shortage.Retry(foci, now,
                () => opaqueGeometry?.TryMakeRoom(StreamingConfig.ShortageRetryRoomVertices) ?? true, MarkDirtyKey);

        // Drain into the reusable scratch to sort by distance to the nearest focus. Distances
        // are computed once on drain: the old per-compare DistanceSquared plus the sort lambda's
        // closure allocated every frame the queue was non-empty.
        while (_completedMeshQueue.TryDequeue(out var item))
        {
            _applyScratch.Add((item.pos, item.chunk, item.meshData, item.revision, item.seq,
                StreamingFocus.MinDistanceSquared(foci, item.pos)));
        }

        if (_applyScratch.Count == 0) return;

        var consumed = 0;
        try
        {
            // Sort closest first, then oldest first. List.Sort is unstable, so the sequence
            // tiebreak is what guarantees a newer mesh for a chunk is applied after an older one
            // rather than being overwritten by it.
            _applyScratch.Sort((a, b) =>
            {
                var byDistance = a.distSq.CompareTo(b.distSq);
                return byDistance != 0 ? byDistance : a.seq.CompareTo(b.seq);
            });

            var appliedCount = 0;
            var started = Stopwatch.GetTimestamp();
            var timeBudget = MeshUploadBudget * StreamingConfig.MeshUploadMillisecondsPerMesh;

            while (consumed < _applyScratch.Count)
            {
                // This item now belongs to Return, ApplyMesh, or the budget requeue below.
                // ApplyMesh returns its payload even if upload or bookkeeping throws.
                var (pos, chunk, meshData, revision, seq, distSq) = _applyScratch[consumed++];
                // Skip chunks that moved out of range of every focus, were unloaded, or were
                // replaced by a freshly generated chunk at the same position while this build ran:
                // uploading into the dead one would leave a mesh in Renderable that no unload ever
                // removes
                if (distSq > StreamingConfig.ChunkRadiusSq ||
                    !manager.Chunks.TryGetValue(pos, out var live) || !ReferenceEquals(live, chunk))
                {
                    manager.MeshBuffers.Return(meshData);
                    continue;
                }

                // A synchronous remesh request superseded this worker snapshot. Return the old
                // payload instead of replacing the edit's mesh (or a later dirty retry).
                if (revision != chunk.MeshRevision)
                {
                    manager.MeshBuffers.Return(meshData);
                    continue;
                }

                // Built behind the mesh a held chunk shows: its holder says when
                if (_held.TryKeep(ChunkKey.Pack(pos), meshData)) continue;

                if (appliedCount < MeshUploadBudget
                    && (appliedCount < StreamingConfig.MinMeshUploadsPerFrame
                        || Stopwatch.GetElapsedTime(started).TotalMilliseconds < timeBudget))
                {
                    if (!TryMakeRoom(meshData))
                    {
                        // No GPU memory: the far LOD makes room first, and this one is tried again next frame
                        if (!_shortage.Miss(now))
                        {
                            _completedMeshQueue.Enqueue((pos, chunk, meshData, revision, seq));
                            break;
                        }

                        if (!TryTakeRoom(foci, distSq, meshData))
                        {
                            manager.MeshBuffers.Return(meshData);
                            _shortage.Wait(chunk);
                            continue;
                        }
                    }
                    ApplyMesh(chunk, meshData);
                    appliedCount++;
                }
                else
                {
                    // Re-queue for next frame, keeping the original sequence so a rebuild that
                    // finishes in the meantime still sorts after it
                    _completedMeshQueue.Enqueue((pos, chunk, meshData, revision, seq));
                }
            }
        }
        finally
        {
            // An interrupted apply must not discard the untouched tail. Preserve its sequence
            // and revision; next frame still checks range, live ownership, and synchronous edits.
            for (; consumed < _applyScratch.Count; consumed++)
            {
                var (pos, chunk, meshData, revision, seq, _) = _applyScratch[consumed];
                _completedMeshQueue.Enqueue((pos, chunk, meshData, revision, seq));
            }
            // Don't keep the chunk references alive between frames
            _applyScratch.Clear();
        }
    }

    // Takes the room for a mesh from chunks farther out
    private bool TryTakeRoom(Vector3[] foci, float distSq, ChunkMeshData meshData)
    {
        for (var i = 0; i < StreamingConfig.ShortageMaxTakenPerMesh && _shortage.TakeFromFarther(foci, distSq); i++)
            if (TryMakeRoom(meshData))
                return true;
        return false;
    }

    // Reused across frames: finished mesh builds waiting for upload, with the distance the
    // upload budget sorts on. Cleared after every pass so it holds no chunk references at rest.
    private readonly List<(Vector3 pos, Chunk chunk, ChunkMeshData meshData, long revision, long seq, float distSq)> _applyScratch = new(64);

    internal void ProcessDirtyChunks(Vector3[] foci)
    {
        _clusters.Follow(foci, _dirtyInbox);
        // Before the backpressure return too, so the inbox never grows while the backlog is full
        DrainDirtyInbox();
        StartHeldBuilds();
        if (_dirtyChunks.Count == 0) return;

        // Backpressure (StreamingConfig.MeshBacklogFrames): builds queued, running (at most one per runner) and
        // finished but not uploaded. Uploads, not the workers, bound mesh throughput, so starting past this only
        // grows the backlog; the held-back chunks stay dirty and are ranked again next frame.
        var backlog = _pendingMeshWork.Count + Volatile.Read(ref _activeMeshRunners) + _completedMeshQueue.Count;
        var startBudget = Math.Min(DirtyStartBudget, MeshUploadBudget * StreamingConfig.MeshBacklogFrames - backlog);
        if (startBudget <= 0) return;

        foreach (var (key, pos, chunk) in _picker.Pick(foci, startBudget, _dirtyChunks, _generatingMeshes))
            StartMeshGeneration(key, pos, chunk);
        // Don't keep the chunk references alive between frames
        _picker.Clear();
    }

    /// <summary>Whether a mesh found no GPU memory since the last <see cref="TakeOutOfMemory"/>.</summary>
    private bool _outOfMemory;

    /// <summary>Whether a finished mesh had to wait for GPU memory since this was last asked.</summary>
    internal bool TakeOutOfMemory()
    {
        var was = _outOfMemory;
        _outOfMemory = false;
        return was;
    }

    // Whether both pools hold the mesh, growing them when they must
    private bool TryMakeRoom(ChunkMeshData meshData)
    {
        if (manager.Headless || ((opaqueGeometry?.TryMakeRoom(meshData.Vertices.Count) ?? true)
                                 && (translucentGeometry?.TryMakeRoom(meshData.TranslucentVertices.Count) ?? true)))
            return true;
        _outOfMemory = true;
        return false;
    }

    /// <summary>
    /// Uploads a finished mesh to the chunk and keeps <see cref="ChunkRenderLists.Renderable"/> in step with it.
    /// Main thread only, like every GL call.
    /// </summary>
    private void ApplyMesh(Chunk chunk, ChunkMeshData meshData)
    {
        var poolReturnAttempted = false;
        try
        {
            MeshBeforeApplyForTests?.Invoke(chunk, meshData);
            var wasMeshed = chunk.IsMeshed;
            var oldVisibility = chunk.Visibility;
            var oldSky = chunk.HasSkyLight;
            if (manager.Headless)
                chunk.MarkMeshedHeadless(meshData);
            else
                chunk.UpdateMesh(meshData, opaqueGeometry, translucentGeometry);
            // BufferSubData copies synchronously, so the lists can be recycled at once.
            poolReturnAttempted = true;
            manager.MeshBuffers.Return(meshData);
            renderLists.SyncRenderable(chunk);
            var key = ChunkKey.Pack(chunk.Position);
            if (_clusters.NoteShown(key, chunk.Position, meshData.LeftOutClusters)) MarkDirtyKey(key);
            // The first mesh gives the cave cull the chunk's visibility set even when it is empty (all air, or
            // enclosed) and the chunk therefore never enters Renderable
            if (!wasMeshed) renderLists.MeshVersion++;
            // Only a remesh: a first mesh already moved MeshVersion, which the cave cull re-walks on at its slower
            // streaming pace, while a set changed by an edit (a tunnel dug through) re-walks at once
            else if (chunk.Visibility != oldVisibility || chunk.HasSkyLight != oldSky) renderLists.VisibilityVersion++;
        }
        catch
        {
            // Upload may have partially changed GPU state. Discard this snapshot and let the
            // ordinary dirty path rebuild, rather than retry a payload whose lists may be pooled.
            if (manager.Chunks.TryGetValue(chunk.Position, out var live) && ReferenceEquals(live, chunk))
                MarkDirtyKey(ChunkKey.Pack(chunk.Position));
            if (!poolReturnAttempted) manager.MeshBuffers.Return(meshData);
            throw;
        }
        manager.ChunkMeshed?.Invoke(chunk);
    }

    /// <summary>
    /// Claims the dedupe slot and queues the build. Takes the packed key alongside the position
    /// because both callers (ProcessDirtyChunks' two budget branches) already hold it.
    /// </summary>
    private void StartMeshGeneration(long key, Vector3 pos, Chunk chunk)
    {
        if (!_generatingMeshes.TryAdd(key, chunk))
            return;

        _picker.Pacer.NoteStart(key, chunk);
        chunk.GrowsClusters = _clusters.Covers(pos);

        _pendingMeshWork.Enqueue((pos, chunk));
        TryStartMeshRunner();
    }

    /// <summary>
    /// Queues one more runner if the concurrency cap allows. Callers must have made their work
    /// visible - enqueued it, or decremented the runner count - BEFORE calling: the interlocked
    /// read below is what orders against that store, and doing it the other way round would let
    /// the last runner exit with work still queued. The cap cannot be exceeded because the count
    /// is claimed by CAS before the item is queued, and every queued runner decrements exactly
    /// once in its finally.
    /// </summary>
    private void TryStartMeshRunner()
    {
        while (true)
        {
            // Interlocked rather than a plain or volatile read: neither orders against the
            // preceding store, and a stale "cap is full" here strands the work.
            var active = Interlocked.CompareExchange(ref _activeMeshRunners, 0, 0);
            if (active >= StreamingConfig.MaxConcurrentMeshGenerations)
                return;
            if (Interlocked.CompareExchange(ref _activeMeshRunners, active + 1, active) != active)
                continue;
            // preferLocal: false - a thread's local queue is LIFO and drained only by that thread,
            // so a runner queued from inside another runner could sit behind its own work.
            ThreadPool.UnsafeQueueUserWorkItem(new MeshRunner(this), preferLocal: false);
            return;
        }
    }

    private void RunMeshWork()
    {
        // Below the main thread and, above all, the GL driver's own: with more workers than cores a builder at their
        // priority kept the driver off its core for a time slice or two, and the frame that waited for it took 30 to 90 ms
        var thread = Thread.CurrentThread;
        thread.Priority = ThreadPriority.BelowNormal;
        try
        {
            while (_pendingMeshWork.TryDequeue(out var work))
                BuildMeshFor(work.pos, work.chunk);
        }
        finally
        {
            thread.Priority = ThreadPriority.Normal;
            Interlocked.Decrement(ref _activeMeshRunners);
        }

        // Work enqueued after the last TryDequeue but before the decrement would have found the cap
        // full and queued nothing; this second look is what keeps it from being stranded.
        if (!_pendingMeshWork.IsEmpty)
            TryStartMeshRunner();
    }

    /// <summary>
    /// Waits, for at most <paramref name="timeout"/>, until every queued mesh build has run and
    /// every pool runner has exited; returns whether that happened. Main thread only: only
    /// <see cref="ProcessDirtyChunks"/> (reached through <see cref="ChunkManager.Update(Vector3[])"/>) starts runners, so
    /// none can start while this waits, and a runner's own second look in <c>RunMeshWork</c>
    /// only fires on work that is still queued, which this waits out too. Finished results stay
    /// in the completed queue; nothing is applied here.
    /// <para>
    /// A mesh build reads worldgen state - the nine chunk columns around it through
    /// <see cref="ChunkManager.ColumnSource"/> (<see cref="WorldgenColumnSource"/> outside a client, resolved up
    /// front), plus the seed-keyed position hashes and the snow-depth noise the pebble, branch-pile
    /// and snow-layer emitters read for untouched cells - so a world-seed swap must wait for this
    /// as well as for the worker joins. <c>World.SaveAndDispose</c> calls <see cref="ChunkGenerationWorker.Stop"/>,
    /// then <see cref="LodManager.Stop"/>, then this, and only when all three return true does it
    /// free the chunks through <see cref="ChunkManager.ReleaseAll"/> and call <see cref="WorldSeed.EndWorld"/>
    /// (after which <see cref="WorldSeed.Apply"/> is legal again).
    /// </para>
    /// </summary>
    public bool DrainMeshWork(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            if (_pendingMeshWork.IsEmpty && Volatile.Read(ref _activeMeshRunners) == 0)
                return true;
            if (DateTime.UtcNow >= deadline)
                return false;
            Thread.Sleep(1);
        }
    }

    /// <summary>
    /// One mesh build, on a thread-pool thread - the old Task body unchanged, plus a catch:
    /// Task.Run turned a throw into an unobserved task exception, while one escaping a raw work
    /// item tears the process down, so it is logged and the runner carries on exactly as
    /// <see cref="ChunkGenerationWorker"/> does. The finally sits outside the catch so a failed
    /// build still releases its dedupe slot.
    /// </summary>
    private void BuildMeshFor(Vector3 pos, Chunk chunk)
    {
        // One pack for the whole call: the re-dirty on a vanished neighbor and the finally's
        // dedupe release both take it. The work queue carries the position, not the key.
        var key = ChunkKey.Pack(pos);

        try
        {
            BeforeBuildForTests?.Invoke(chunk);
            if (!manager.Chunks.TryGetPacked(key, out var live) || !ReferenceEquals(live, chunk))
                return;

            BuildAcceptedForTests?.Invoke(chunk);

            var revision = chunk.MeshRevision;
            var meshData = chunk.GenerateMeshData(manager, greedy: true, shadowCasters: true);
            if (meshData == null)
            {
                // A face neighbor was unloaded between the scheduling check and this
                // snapshot, or one of the nine streamed columns is missing; meshing across
                // that hole would bake border artifacts (or dark light and no water), so the
                // build is dropped and the chunk retried once the world settles
                if (manager.Chunks.TryGetPacked(key, out live) && ReferenceEquals(live, chunk))
                    _dirtyInbox.Enqueue(key);
                return;
            }

            MeshGeneratedForTests?.Invoke(chunk, meshData);

            _completedMeshQueue.Enqueue((pos, chunk, meshData, revision, Interlocked.Increment(ref _meshSequence)));
        }
        catch (Exception ex)
        {
            Log.WriteLine($"Error meshing chunk {pos}: {ex}");
        }
        finally
        {
            ((ICollection<KeyValuePair<long, Chunk>>)_generatingMeshes)
                .Remove(new KeyValuePair<long, Chunk>(key, chunk));
            BuildFinishedForTests?.Invoke(chunk);
        }
    }

    /// <summary>
    /// Marks a chunk as dirty (needs remeshing).
    /// </summary>
    public void MarkDirty(Vector3 pos) => _dirtyInbox.Enqueue(ChunkKey.Pack(pos));

    /// <summary>
    /// Marks every loaded chunk whose light volume holds a cell of the world box [<paramref name="min"/>,
    /// <paramref name="max"/>] (both corners inclusive) dirty: the chunks whose mesh a light or shadow change there
    /// (<see cref="ChunkCellCache.ChangesLightOrShadow"/>) can alter, and no others. A build floods light over its own
    /// cells plus <see cref="LightingConfig.LightPropagationRadius"/> on every side and reads nothing beyond, so a
    /// chunk is in reach exactly when the box comes within that radius of it on every axis. Async and budgeted like
    /// any other dirty chunk; <paramref name="skip"/> is the edited chunk a caller already remeshed synchronously.
    /// </summary>
    public void MarkLightDirty(Vector3 min, Vector3 max, Vector3? skip = null)
    {
        const int radius = LightingConfig.LightPropagationRadius;
        var low = VoxelCoords.ChunkPosOf(min - new Vector3(radius));
        var high = VoxelCoords.ChunkPosOf(max + new Vector3(radius));
        var x0 = (int)low.X;
        var y0 = (int)low.Y;
        var z0 = (int)low.Z;
        var x1 = (int)high.X;
        var y1 = (int)high.Y;
        var z1 = (int)high.Z;

        for (var x = x0; x <= x1; x++)
        for (var y = y0; y <= y1; y++)
        for (var z = z0; z <= z1; z++)
        {
            var pos = new Vector3(x, y, z);
            if (skip.HasValue && pos == skip.Value) continue;
            if (manager.Chunks.ContainsKey(x, y, z))
                _dirtyInbox.Enqueue(ChunkKey.Pack(x, y, z));
        }
    }

    // The chunks one cell edit touches, for MarkEditDirty. Main thread only, like every edit
    private readonly HashSet<long> _touchedScratch = [];

    /// <summary>
    /// Queues the async rebuilds a one-cell edit from <paramref name="previous"/> to <paramref name="id"/> needs,
    /// apart from chunk <paramref name="own"/>, which the caller remeshed synchronously: every loaded chunk in light
    /// radius when the swap changes light or shadow (<see cref="ChunkCellCache.ChangesLightOrShadow"/>), otherwise
    /// only the chunks the cell touches (<see cref="ChunkCellCache.AddTouchedChunks"/>), since nothing farther can
    /// mesh differently. Breaking a flower or growing a rock pile then rebuilds up to three chunks instead of the
    /// ~26 of the light radius. A <c>heatsWater</c> block placed or removed also rebuilds the chunks its reach climbs
    /// into, whose water tops it starts or stops steaming.
    /// </summary>
    public void MarkEditDirty(Vector3 cell, ushort previous, ushort id, Vector3 own)
    {
        if (_deferDepth > 0)
        {
            _deferred.Add((int)cell.X, (int)cell.Y, (int)cell.Z, previous, id);
            return;
        }

        _touchedScratch.Clear();
        ChunkCellCache.AddHeatedChunks((int)cell.X, (int)cell.Y, (int)cell.Z, previous, id, _touchedScratch);
        if (ChunkCellCache.ChangesLightOrShadow(previous, id))
        {
            QueueTouched(ChunkKey.Pack(own));
            MarkLightDirty(cell, cell, skip: own);
            return;
        }

        ChunkCellCache.AddTouchedChunks((int)cell.X, (int)cell.Y, (int)cell.Z, _touchedScratch);
        QueueTouched(ChunkKey.Pack(own));
    }

    // Queues every loaded chunk of _touchedScratch but the caller's own for an async rebuild
    private void QueueTouched(long ownKey)
    {
        foreach (var key in _touchedScratch)
            if (key != ownKey && manager.Chunks.ContainsPacked(key))
                _dirtyInbox.Enqueue(key);
    }

    // While a batch of edits is open (BeginBatch .. EndBatch) the chunks they ask an immediate remesh of, each kept
    // once and meshed when the batch closes. Main thread only, like every immediate remesh
    private int _batchDepth;
    private readonly List<Vector3> _batched = [];

    /// <summary>Opens a batch of edits: until the matching <see cref="EndBatch"/> an <see cref="ImmediateRemesh"/>
    /// only notes its chunk, so a burst of edits to one chunk (a scythe's harvest) builds its mesh once, not once per
    /// cell. Batches nest.</summary>
    public void BeginBatch() => _batchDepth++;

    /// <summary>Closes a batch: the outermost close meshes every chunk the batch touched, once each, the builds side by
    /// side.</summary>
    public void EndBatch()
    {
        if (--_batchDepth > 0) return;
        _batchDepth = 0;
        foreach (var pos in _batched)
            QueueImmediate(pos);
        _batched.Clear();
        RemeshQueued();
    }

    // While edits are deferred (BeginDefer .. EndDefer) what they would remesh. Main thread only
    private int _deferDepth;
    private readonly EditedCells _deferred = new();

    /// <summary>Opens a deferred batch: until the matching <see cref="EndDefer"/> no edit meshes anything on this
    /// thread; an <see cref="ImmediateRemesh"/> and a <see cref="MarkEditDirty"/> only note what they touch. Nests, in
    /// itself and in a <see cref="BeginBatch"/>.</summary>
    public void BeginDefer() => _deferDepth++;

    /// <summary>Closes a deferred batch: the outermost close queues every chunk it touched for the mesh workers, once
    /// each, with the light reach of the batch.</summary>
    public void EndDefer()
    {
        if (--_deferDepth > 0) return;
        _deferDepth = 0;
        _deferred.Flush(manager);
    }

    /// <summary>
    /// Immediately regenerates the mesh for a chunk (used for block breaking). Inside a batch
    /// (<see cref="BeginBatch"/>) the chunk is only noted, and meshed once when the batch closes; inside a deferred one
    /// (<see cref="BeginDefer"/>) it is left to the mesh workers.
    /// </summary>
    public void ImmediateRemesh(Vector3 pos)
    {
        if (_deferDepth > 0)
        {
            _deferred.AddChunk(ChunkKey.Pack(pos));
            return;
        }

        if (_batchDepth > 0)
        {
            if (!_batched.Contains(pos)) _batched.Add(pos);
            return;
        }

        QueueImmediate(pos);
        RemeshQueued();
    }

    // The chunks RemeshQueued builds now, and the mesh of each. Main thread only, but for the build itself, which
    // writes its own slot
    private readonly List<(long Key, Chunk Chunk)> _immediate = [];
    private ChunkMeshData?[] _immediateMeshes = new ChunkMeshData?[4];
    private Action<int>? _buildImmediate;

    // Puts a chunk on the list of builds to run now, when it can be meshed; otherwise leaves it as dirty as it must be
    private void QueueImmediate(Vector3 pos)
    {
        // One pack for the whole call: the lookup, the _generatingMeshes probe and both dirty
        // re-adds below all take it, where the Vector3 spelling packed once for the lookup and
        // again below.
        var key = ChunkKey.Pack(pos);
        // A held chunk keeps the mesh it shows; the remesh waits for the release
        if (_held.TryNoteDirty(key)) return;

        if (!manager.Chunks.TryGetPacked(key, out var chunk)) return;
        if (!chunk.IsBlockDataReady) return;
        chunk.AdvanceMeshRevision();
        if (!_picker.HasAllNeighbors(pos)) return;

        // A streamed column is missing: mesh once it arrives instead of baking dark light and
        // no water now. The entry is re-added once per edit, never per frame, and the next
        // ProcessDirtyChunks drops it until ApplyColumn wakes it, so nothing spins.
        if (!_picker.HasColumnNeighborhood(chunk, (int)pos.X, (int)pos.Z))
        {
            _dirtyInbox.Enqueue(key);
            return;
        }

        chunk.GrowsClusters = _clusters.Covers(pos);
        _immediate.Add((key, chunk));
    }

    // Builds the queued chunks and uploads them. One runs here; several (an edit on a chunk border) are shared with the
    // thread pool, and Parallel.For runs whatever the pool has not picked up on this thread, so a busy pool never delays them
    private void RemeshQueued()
    {
        var count = _immediate.Count;
        if (count == 0) return;
        if (_immediateMeshes.Length < count) _immediateMeshes = new ChunkMeshData?[count];
        try
        {
            if (count == 1) BuildImmediate(0);
            else Parallel.For(0, count, _buildImmediate ??= BuildImmediate);

            for (var i = 0; i < count; i++)
            {
                var (key, chunk) = _immediate[i];
                // Lost a face neighbor to an unload mid-call: retry rather than bake a hole in
                if (_immediateMeshes[i] is not { } meshData)
                {
                    _dirtyInbox.Enqueue(key);
                    continue;
                }

                _immediateMeshes[i] = null;
                if (!TryMakeRoom(meshData))
                {
                    manager.MeshBuffers.Return(meshData);
                    _dirtyInbox.Enqueue(key);
                    continue;
                }
                ApplyMesh(chunk, meshData);

                // A build that started before this edit can still finish afterwards with its pre-edit
                // snapshot and overwrite this fresh mesh; leaving a dirty entry guarantees the
                // post-edit rebuild wins in the end.
                if (_generatingMeshes.ContainsKey(key))
                    _dirtyInbox.Enqueue(key);
            }
        }
        finally
        {
            _immediate.Clear();
            Array.Clear(_immediateMeshes);
        }
    }

    private void BuildImmediate(int i) =>
        _immediateMeshes[i] = _immediate[i].Chunk.GenerateMeshData(manager, greedy: true, shadowCasters: true);

    /// <summary>
    /// Synchronously remeshes the edited chunk plus every face neighbor sharing the edited
    /// cell, so a block broken or placed on a chunk border never leaves a one-frame hole in
    /// the neighbor's mesh while the async dirty budget catches up (the neighbor's border
    /// face was culled against the old block and only a rebuild brings it back). The up to four builds run side by
    /// side, as one batch. Chunks in light radius still rebuild async through <see cref="MarkLightDirty"/>.
    /// </summary>
    public void ImmediateRemeshWithBorders(Vector3 chunkPos, Vector3 cell)
    {
        BeginBatch();
        ImmediateRemesh(chunkPos);

        var localX = (int)(cell.X - chunkPos.X * Chunk.Size);
        var localY = (int)(cell.Y - chunkPos.Y * Chunk.Size);
        var localZ = (int)(cell.Z - chunkPos.Z * Chunk.Size);

        if (localX == 0) ImmediateRemesh(chunkPos + new Vector3(-1, 0, 0));
        else if (localX == Chunk.Size - 1) ImmediateRemesh(chunkPos + new Vector3(1, 0, 0));
        if (localY == 0) ImmediateRemesh(chunkPos + new Vector3(0, -1, 0));
        else if (localY == Chunk.Size - 1) ImmediateRemesh(chunkPos + new Vector3(0, 1, 0));
        if (localZ == 0) ImmediateRemesh(chunkPos + new Vector3(0, 0, -1));
        else if (localZ == Chunk.Size - 1) ImmediateRemesh(chunkPos + new Vector3(0, 0, 1));
        EndBatch();
    }

    /// <summary>Marks the chunk with this packed key dirty; thread-safe, called by QueueChunk on the generation workers and by ApplyStreamedChunk.</summary>
    internal void MarkDirtyKey(long key) => _dirtyInbox.Enqueue(key);

    /// <summary>Folds every mark posted since the last call into the main-thread set. Main thread only;
    /// <see cref="ChunkManager"/> calls it every frame, even one with no focus, so the inbox stays bounded.</summary>
    internal void DrainDirtyInbox()
    {
        while (_picker.Pacer.TakeDue(out var due))
            _dirtyInbox.Enqueue(due);
        while (_dirtyInbox.TryDequeue(out var key))
        {
            if (!_held.TryNoteDirty(key)) _dirtyChunks.Add(key);
        }
    }

    // The chunks kept on the mesh they show, and the meshes built for them meanwhile
    private readonly HeldMeshes _held = new(manager.MeshBuffers);

    /// <summary>
    /// Holds the chunk at <paramref name="pos"/> on the mesh it shows now until every holder has called
    /// <see cref="ReleaseRemesh"/>: its dirty marks and immediate remeshes wait (it stays dirty, never built), and a
    /// build already running is discarded when it finishes. For an edit whose look changes elsewhere at a moment of
    /// its own (a felled tree's cells, drawn from the old mesh until the falling copy can be drawn), which has the new
    /// mesh built behind the old one (<see cref="RemeshHeld"/>) and shows it at that moment
    /// (<see cref="ShowHeldMesh"/>). Holds count, so two holders of one chunk each release it once. Main thread only.
    /// </summary>
    public void HoldRemesh(Vector3 pos)
    {
        var key = ChunkKey.Pack(pos);
        if (!_held.Add(key)) return;

        DrainDirtyInbox();
        if (_dirtyChunks.Remove(key)) _held.TryNoteDirty(key);
        // A build that started before the hold carries a newer state than the screen should show yet
        if (manager.Chunks.TryGetPacked(key, out var chunk))
            chunk.AdvanceMeshRevision();
    }

    /// <summary>Drops one hold of <see cref="HoldRemesh"/>; the last one lets the chunk mesh again, dirty again if
    /// anything asked for a remesh while it was held. Main thread only.</summary>
    public void ReleaseRemesh(Vector3 pos)
    {
        var key = ChunkKey.Pack(pos);
        if (_held.Remove(key)) _dirtyInbox.Enqueue(key);
    }

    /// <summary>Has a worker mesh a held chunk's cells as they are now, ahead of the dirty chunks and without showing
    /// the result (<see cref="IsHeldMeshBuilt"/>, <see cref="ShowHeldMesh"/>). Asking again drops the earlier build.
    /// Main thread only.</summary>
    public void RemeshHeld(Vector3 pos)
    {
        var key = ChunkKey.Pack(pos);
        // The marks posted so far belong to the state this build reads
        DrainDirtyInbox();
        if (manager.Chunks.TryGetPacked(key, out var chunk))
            chunk.AdvanceMeshRevision();
        _held.Want(key);
        TryStartHeld(key);
    }

    /// <summary>Whether the chunk's <see cref="RemeshHeld"/> build is done, or there is nothing to wait for: a chunk that
    /// is not held (any more, after an unload) or shows no mesh yet.</summary>
    public bool IsHeldMeshBuilt(Vector3 pos)
    {
        var key = ChunkKey.Pack(pos);
        return !_held.Contains(key) || _held.IsBuilt(key)
            || !manager.Chunks.TryGetPacked(key, out var chunk) || !chunk.IsMeshed;
    }

    /// <summary>Uploads the held chunk's finished build, if there is one, so this frame draws it. The upload budget does
    /// not apply: chunks that must change together are shown together. Main thread only.</summary>
    public void ShowHeldMesh(Vector3 pos)
    {
        var key = ChunkKey.Pack(pos);
        if (!_held.TryTake(key, out var mesh)) return;
        if (!manager.Chunks.TryGetPacked(key, out var chunk) || !TryMakeRoom(mesh))
        {
            manager.MeshBuffers.Return(mesh);
            _held.TryNoteDirty(key);
            return;
        }
        ApplyMesh(chunk, mesh);
    }

    private void StartHeldBuilds()
    {
        // Removing the current entry while enumerating is safe for a HashSet
        foreach (var key in _held.Wanted)
            TryStartHeld(key);
    }

    // Waits for a build of the chunk under way (discarded when it finishes) and for its neighbors, like a dirty chunk
    private void TryStartHeld(long key)
    {
        if (_generatingMeshes.ContainsKey(key) || !manager.Chunks.TryGetPacked(key, out var chunk)
            || !chunk.IsBlockDataReady || !_picker.HasAllNeighbors(chunk.Position)
            || !_picker.HasColumnNeighborhood(chunk, (int)chunk.Position.X, (int)chunk.Position.Z))
            return;
        _held.Wanted.Remove(key);
        StartMeshGeneration(key, chunk.Position, chunk);
    }

    /// <summary>Forgets an unloading chunk's in-flight and dirty entries, in that order (the unload's own order).
    /// Main thread only. Drains the inbox first, so a mark posted before the unload is forgotten with it.</summary>
    internal void ForgetChunk(long key)
    {
        _generatingMeshes.TryRemove(key, out _);
        DrainDirtyInbox();
        _picker.Pacer.Forget(key);
        _clusters.Forget(key);
        _shortage.Forget(key);
        _dirtyChunks.Remove(key);
        // A chunk reloaded here later starts unheld: its first mesh must not wait on a hold made for this one
        _held.Forget(key);
    }

    /// <summary>Empties every table of the pipeline for <see cref="ChunkManager.ReleaseAll"/>, under its precondition (no worker, no runner).</summary>
    internal void Release()
    {
        // Finished builds nobody will apply: their lists go back to the buffer pool
        while (_completedMeshQueue.TryDequeue(out var item))
            manager.MeshBuffers.Return(item.meshData);

        // Empty by the precondition, drained anyway so no chunk reference outlives the world
        while (_pendingMeshWork.TryDequeue(out _)) { }

        _dirtyInbox.Clear();
        _dirtyChunks.Clear();
        _shortage.Clear();
        _held.Clear();
        _generatingMeshes.Clear();
        _applyScratch.Clear();
        _picker.Clear();
        _picker.Pacer.Clear();
        _clusters.Clear();
    }
}
