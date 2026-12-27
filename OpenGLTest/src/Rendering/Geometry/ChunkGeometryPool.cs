using System;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;

namespace VoxelEngine.Rendering.Geometry;

/// <summary>
/// A range of a <see cref="ChunkGeometryPool"/>'s vertex buffer. The pool's index buffer is the same quad pattern for
/// every slice (<see cref="QuadIndices"/>), so a draw takes its first index relative to the slice and adds
/// <c>baseVertex = VertexOffset</c>.
/// </summary>
/// <param name="UnitOffset">Start of the allocation in the pool's unit space.</param>
/// <param name="UnitCount">Length of the allocation in units (what <see cref="ChunkGeometryPool.Free"/> returns).</param>
/// <param name="VertexCount">Vertices actually written; the tail of the last unit is padding.</param>
public readonly record struct GeometrySlice(int UnitOffset, int UnitCount, int VertexCount)
{
    /// <summary>First vertex of the slice, i.e. the draw's <c>baseVertex</c>.</summary>
    public int VertexOffset => UnitOffset * ChunkGeometryPool.VerticesPerUnit;

    /// <summary>The indices that draw the whole slice.</summary>
    public int IndexCount => QuadIndices.CountFor(VertexCount);
}

/// <summary>
/// One shared vertex buffer (and the single VAO that points at it, and at one buffer of quad indices)
/// for every chunk mesh of one kind — the render manager owns an opaque pool and a translucent
/// one. Chunks no longer own a <see cref="Mesh"/>: they upload into a pool and keep a
/// <see cref="GeometrySlice"/>, which is what lets a whole pass become a single
/// <c>glMultiDrawElementsIndirect</c> with no buffer or VAO rebinds between chunks.
///
/// Space is handed out by a <see cref="GeometryAllocator"/> in fixed units of
/// <see cref="VerticesPerUnit"/> vertices, which bounds fragmentation, since every hole is a whole number of
/// units and coalesces with its neighbors. Every mesh is quads in order (<see cref="QuadIndices"/>), so no indices are
/// uploaded: one index buffer as long as the largest mesh serves every slice.
///
/// Where the driver has <c>GL_ARB_sparse_buffer</c> (<see cref="SparseBufferPages"/>) the vertex buffer reserves
/// <see cref="SparseReserveFactor"/> times the starting size up front and backs only the used front with memory, so a
/// grow commits the next <see cref="SparseStepUnits"/> in place: nothing is copied, no second buffer
/// coexists with the first, and the VAO keeps its buffer (PERF.md F30). Without it, or past the reservation, the
/// buffer is an immutable-size <c>glBufferStorage</c> allocation, so growing means allocating
/// a bigger one and copying the old contents across on the GPU with <c>glCopyBufferSubData</c>.
/// Either way every live slice keeps its unit offset, so no chunk has to be remeshed or re-uploaded and the
/// slices chunks already hold stay valid. A copy grow doubles, so it happens a handful of times during
/// the first stream-in and then never again.
///
/// Main thread only: uploads come from <c>Chunk.UpdateMesh</c> via <c>ChunkMeshScheduler.ApplyMesh</c>
/// and frees from <c>Chunk.Dispose</c> via <c>ChunkManager.UnloadDistantChunks</c>, both of which
/// run on the render thread.
/// </summary>
public sealed unsafe class ChunkGeometryPool : IDisposable
{
    /// <summary>Vertices per unit: 16 quads, 2048 B.</summary>
    public const int VerticesPerUnit = 64;

    /// <summary>Quads the index buffer starts with (0.75 MB), more than a chunk of plain blocks can hold; a larger mesh
    /// doubles it.</summary>
    private const int InitialIndexedQuads = 32768;

    /// <summary>Opaque pool start: 524288 units, i.e. 1024 MB of vertices. Item 21 sized it at 262144 from a steady state of 244801/262144 units (93 %),
    /// but on today's world that is not where it settles: on <c>perf-fly.json</c>
    /// (2026-11-01, Quadro T1000 Max-Q 4 GB, driver 597.06, Release, 1280x720, six runs) the
    /// 262144-unit pool doubled to 524288 in every run, 7-10 s into the first land leg, and
    /// that frame cost 332-534 ms: the doubling itself was only 4-18 ms of CPU, the rest the
    /// driver stalling on the next GL call into the new buffers while the old 560 MB and the
    /// new 1120 MB pair briefly coexisted (PERF_TODO F10). Starting at the size every run
    /// reached anyway removes that hitch and the transient, and changes nothing at steady
    /// state: with the grown pool the game held 3305-3384 of 4096 MiB, 17-19 % under the
    /// card's total. Growth still doubles from here if a view ever needs more.</summary>
    public const int OpaqueInitialUnits = 524288;

    /// <summary>Translucent pool start: 32768 units, i.e. 64 MB of vertices. The water-heavy fly settles at 65536, so one doubling remains instead of
    /// three; 128 MB permanently for water that may not be on screen is wasteful.</summary>
    public const int TranslucentInitialUnits = 32768;

    /// <summary>LOD pool start: 163840 units, i.e. 320 MB of vertices.
    /// Measured, the way <see cref="OpaqueInitialUnits"/> records 244801/262144: on
    /// <c>perf-fly.json</c> the pool peaked at <b>118004 of 131072</b> units (90 %) at 660
    /// resident regions and never grew across four runs — but 90 % is not headroom. Occupancy
    /// runs at a steady <b>176-181 units per resident region</b> (shell plus sheet), so the 759
    /// regions the rings could then hold projected to <b>~137400 units</b>, which 131072 did not cover.
    /// 163840 covered that projection with 19 % spare. Regions meshed from real blocks are heavier:
    /// flying with every ring filled, the pool grows to 344064 units at 2048 blocks and 425984 at
    /// 4096 (2026-12-27), a step at a time in place where the driver can, so it starts at what a new
    /// world needs first. LodGeometryPoolTests holds it above every resident region at its floor, the
    /// outermost ring's left out: that one is an option.
    /// No size makes growth impossible — every region at its level's peak shell plus a full sheet
    /// would be ~331 units each, i.e. ~251000 — so this is sized for the measured world, not the
    /// arithmetic worst case.
    ///
    /// One pool holds both the LOD region shells and their sea sheets: a region's two meshes are
    /// born from one <c>LodMeshData</c> and freed together in one <c>Dispose</c>, so their
    /// lifetimes never diverge and the chunk pools' size-driven opaque/translucent split (1024 MB
    /// vs 64 MB) does not transfer.
    ///
    /// Sizing runs off the resident ceiling, not the settled count: generation scans at
    /// <c>RegionRadius</c> (LodRegionClaims.BuildSortedOffsets) while retention and the out-of-range
    /// upload drop test use <c>RegionRadius + 1</c>, and that hysteresis band is occupied exactly
    /// while the camera is moving, which is when the pool is under pressure.
    ///
    /// A shell floors at 1024 top quads (every level is 32x32 cells and each cell emits at least a
    /// top quad) = 4096 vertices = 64 units, and a full sea sheet is the same 64
    /// units, so the degenerate sea-heavy floor is 128 units per resident region; a single
    /// pathological region can reach 1024 units (AddQuad refuses past ~65532 vertices).</summary>
    public const int LodInitialUnits = 163840;

    /// <summary>Dedicated GPU memory, in MB, from which the chunk pools start doubled (an "8 GB" card reports a little
    /// under 8192).</summary>
    public const int LargePoolMinVramMb = 7168;

    /// <summary>
    /// The opaque and translucent pools' starting units for a GPU with <paramref name="vramMb"/> of memory (null: the
    /// driver does not say). The streamed ring of 2026-12 needs about 1 GB of opaque vertices, so the
    /// <see cref="OpaqueInitialUnits"/> pool filled to 99.7 % and doubled in every long flight (RTX 3070, 2026-12-01),
    /// and that doubling froze the game for 0.7-1.5 s while the driver placed the new pair beside the old one
    /// (PERF.md F15). A card with room starts at the doubled size, which the flight reaches anyway, so it never
    /// grows in play; a smaller or unknown card keeps the smaller start and the growth. The translucent pool starts at
    /// four times its base there: the cave and hell flights doubled it twice, to 256 MB, and the second doubling still
    /// cost a 73 ms frame.
    /// </summary>
    public static (int Opaque, int Translucent) InitialUnitsFor(int? vramMb) =>
        vramMb >= LargePoolMinVramMb
            ? (OpaqueInitialUnits * 2, TranslucentInitialUnits * 4)
            : (OpaqueInitialUnits, TranslucentInitialUnits);

    /// <summary>The largest single <c>glNamedBufferSubData</c> an upload issues; a bigger mesh is written in pieces.
    /// On the Quadro T1000 (driver 597.06, 2026-12-05) writes this size or smaller ran at 6-7 GB/s, while the opaque
    /// pool's usual 100 KB chunk writes ran at 0.4 GB/s and the LOD's 375 KB ones at 0.17 GB/s: the driver waited on
    /// the GPU for the big ones (PERF.md F32), 14-16 s of a 2.5-minute surface flight's main thread.</summary>
    public const int UploadPieceBytes = 64 * 1024;

    /// <summary>A sparse pool reserves this many times its starting units of address space (no memory until
    /// committed): 4 GB of opaque vertices on a 4 GB card, so the pool can fill the card without ever copying.</summary>
    public const int SparseReserveFactor = 4;

    /// <summary>A sparse pool commits this many units per grow, 32 MB: with no copy to
    /// amortize, a small step keeps memory the view does not need off the card, and the driver zeroes the new pages in
    /// the frame that commits them, so a 512 MB step cost one long frame (PERF.md F70).</summary>
    public const int SparseStepUnits = 16384;

    private readonly GL _gl;
    private readonly GeometryAllocator _allocator;
    private readonly string _name;
    private uint _vbo;
    private uint _quadIndices;
    private int _indexedQuads;
    private int _drawSetChanges;

    // Null for plain storage (no driver support, a refused reservation, or a pool grown past its reservation)
    private SparseBufferPages? _sparse;
    private readonly int _reserveUnits;
    private long _committedBytes;

    /// <param name="gl">The render thread's GL context.</param>
    /// <param name="initialUnits">Starting capacity in units; the pool grows from here on demand.</param>
    /// <param name="name">Short label ("opaque", "translucent") used by the growth log line.</param>
    public ChunkGeometryPool(GL gl, int initialUnits, string name)
    {
        _gl = gl;
        _name = name;
        _allocator = new GeometryAllocator(initialUnits);
        _reserveUnits = initialUnits * SparseReserveFactor;

        // Created, not generated: CreateQuadIndices attaches to it by name before anything binds it
        Vao = gl.CreateVertexArray();
        _sparse = SparseBufferPages.TryCreate(gl);
        if (_sparse == null || !TryReserveSparse(initialUnits))
        {
            _sparse = null;
            _vbo = CreateBuffer(initialUnits);
        }

        CreateQuadIndices(InitialIndexedQuads);

        RebindVao();
    }

    /// <summary>Whether the pool grows by committing pages in place rather than by copying (diagnostics).</summary>
    public bool IsSparse => _sparse != null;

    /// <summary>
    /// The capacity a sparse pool at <paramref name="capacity"/> units grows to so that <paramref name="units"/> more fit
    /// at its tail: one <paramref name="step"/> (or the request, when larger), clamped to the
    /// <paramref name="reserve"/>; null when the request does not fit in what is left of the reservation, and the pool
    /// must grow by copying instead.
    /// </summary>
    public static int? SparseGrowTarget(int capacity, int units, int step, int reserve)
    {
        if (units > reserve - capacity) return null;
        return Math.Min(reserve, capacity + Math.Max(step, units));
    }

    /// <summary>The pool's vertex array; bound once per pass, never per chunk.</summary>
    public uint Vao { get; }

    /// <summary>Units the backing buffers currently hold (diagnostics).</summary>
    public int CapacityUnits => _allocator.Capacity;

    /// <summary>Units currently handed out to chunks (diagnostics).</summary>
    public int UsedUnits => _allocator.UsedUnits;

    /// <summary>Free blocks in the allocator's list right now (diagnostics; see
    /// <see cref="GeometryAllocator.FreeBlockCount"/>).</summary>
    public int FreeBlockCount => _allocator.FreeBlockCount;

    /// <summary>Lifetime high-water free-block count (diagnostics; see
    /// <see cref="GeometryAllocator.PeakFreeBlockCount"/>).</summary>
    public int PeakFreeBlockCount => _allocator.PeakFreeBlockCount;

    /// <summary>Free-list entries the allocator's scans have examined since construction
    /// (diagnostics; see <see cref="GeometryAllocator.ScanSteps"/>).</summary>
    public long ScanSteps => _allocator.ScanSteps;

    /// <summary>Allocate plus free calls since construction (diagnostics; see
    /// <see cref="GeometryAllocator.AllocatorCalls"/>).</summary>
    public long AllocatorCalls => _allocator.AllocatorCalls;

    /// <summary>
    /// Moves whenever the set of geometry this pool's passes draw may have changed: every slice
    /// handed out or returned (<see cref="GeometryAllocator.ContentVersion"/>) plus every
    /// <see cref="NoteDrawSetChange"/>. Compared for equality only. Main thread only, like
    /// <see cref="Upload"/> and <see cref="Free"/>. A grow does not move it, because slice offsets
    /// survive the copy.
    /// </summary>
    public int ContentVersion => unchecked(_allocator.ContentVersion + _drawSetChanges);

    /// <summary>
    /// Records that a slice owner started or stopped being drawn without an upload or a free (a
    /// LOD region's burial flip), so <see cref="ContentVersion"/> moves.
    /// </summary>
    public void NoteDrawSetChange() => _drawSetChanges = unchecked(_drawSetChanges + 1);

    /// <summary>Units a mesh of <paramref name="vertexCount"/> vertices occupies.</summary>
    public static int UnitsFor(int vertexCount) => (vertexCount + VerticesPerUnit - 1) / VerticesPerUnit;

    /// <summary>
    /// Copies one mesh of quads (<see cref="QuadIndices.Match"/>) into the pool and returns the slice it landed in. The
    /// copy is synchronous, so the caller may recycle its lists as soon as this returns (which is what
    /// <c>ChunkMeshScheduler.ApplyMesh</c> does with the <see cref="MeshBufferPool"/> lists).
    /// </summary>
    /// <exception cref="ArgumentException">The span is empty; callers must skip empty meshes.</exception>
    public GeometrySlice Upload(ReadOnlySpan<Vertex> vertices)
    {
        var units = UnitsFor(vertices.Length);
        if (units <= 0)
            throw new ArgumentException("Refusing to allocate a pool slice for an empty mesh.", nameof(vertices));

        if (!_allocator.TryAllocate(units, out var unit))
        {
            // A grow adds at least `units` contiguous units at the tail, so the retry cannot fail.
            Grow(units);
            if (!_allocator.TryAllocate(units, out unit))
                throw new InvalidOperationException(
                    $"Chunk geometry pool '{_name}' could not fit {units} units after growing.");
        }

        var quads = vertices.Length / QuadIndices.VerticesPerQuad;
        if (quads > _indexedQuads) CreateQuadIndices(Math.Max(_indexedQuads * 2, quads));

        Write((nint)VertexBytes(unit), MemoryMarshal.AsBytes(vertices));

        return new GeometrySlice(unit, units, vertices.Length);
    }

    /// <summary>Returns a slice to the free list. The GPU bytes are left as they are; nothing reads them.</summary>
    public void Free(in GeometrySlice slice) => _allocator.Free(slice.UnitOffset, slice.UnitCount);

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_quadIndices);
        _gl.DeleteVertexArray(Vao);

        GC.SuppressFinalize(this);
    }

    // The pattern every slice draws through, for meshes of up to `quads` quads. The VAO takes it by name (DSA), so
    // nothing binds ElementArrayBuffer, which would land in whichever VAO is current
    private void CreateQuadIndices(int quads)
    {
        var indices = new uint[quads * QuadIndices.IndicesPerQuad];
        QuadIndices.Fill(indices);
        if (_quadIndices != 0) _gl.DeleteBuffer(_quadIndices);
        _quadIndices = _gl.CreateBuffer();
        _gl.NamedBufferStorage<uint>(_quadIndices, indices, BufferStorageMask.None);
        _gl.VertexArrayElementBuffer(Vao, _quadIndices);
        _indexedQuads = quads;
    }

    // Writes in pieces of at most UploadPieceBytes, in order, to the same bytes one call would
    private void Write(nint offset, ReadOnlySpan<byte> bytes)
    {
        for (var at = 0; at < bytes.Length; at += UploadPieceBytes)
            _gl.NamedBufferSubData(_vbo, offset + at, bytes.Slice(at, Math.Min(UploadPieceBytes, bytes.Length - at)));
    }

    // Byte arithmetic runs in long (Vertex.Size is a uint), so a doubling past 131072 units
    // cannot silently overflow an int before it reaches the GL call.
    private static nuint VertexBytes(long units) => (nuint)(units * VerticesPerUnit * Vertex.Size);

    /// <summary>
    /// Reserves the sparse buffer at <see cref="SparseReserveFactor"/> times <paramref name="units"/> and commits the
    /// first <paramref name="units"/>; false (nothing left behind) when the driver refuses the reservation.
    /// </summary>
    private bool TryReserveSparse(int units)
    {
        var sparse = _sparse!;
        var vbo = sparse.Reserve(sparse.RoundUp((long)VertexBytes(_reserveUnits)));
        if (vbo == 0) return false;

        _vbo = vbo;
        CommitThrough(units);
        return true;
    }

    // Backs the sparse buffer's first `units` with memory; the range already committed stays as it is
    private void CommitThrough(int units)
    {
        var sparse = _sparse!;
        var end = Math.Min(sparse.RoundUp((long)VertexBytes(units)), sparse.RoundUp((long)VertexBytes(_reserveUnits)));
        sparse.Commit(_vbo, _committedBytes, end);
        _committedBytes = Math.Max(_committedBytes, end);
    }

    /// <summary>
    /// Allocates an immutable-size vertex buffer for <paramref name="units"/> units.
    /// <c>DynamicStorageBit</c> is the only flag needed: it is exactly what permits the
    /// <c>glNamedBufferSubData</c> writes <see cref="Upload"/> does, and the pool is never mapped.
    /// </summary>
    private uint CreateBuffer(int units)
    {
        var vbo = _gl.GenBuffer();
        _gl.BindBuffer(BufferTargetARB.CopyWriteBuffer, vbo);
        _gl.BufferStorage(BufferStorageTarget.CopyWriteBuffer, VertexBytes(units), null,
            BufferStorageMask.DynamicStorageBit);

        _gl.BindBuffer(BufferTargetARB.CopyWriteBuffer, 0);
        return vbo;
    }

    /// <summary>
    /// Points the pool's VAO at the current vertex buffer. Re-run after a copying growth, since the buffer changes.
    /// </summary>
    private void RebindVao()
    {
        _gl.BindVertexArray(Vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        Mesh.ConfigureVertexAttribs(_gl);
        _gl.BindVertexArray(0);
    }

    /// <summary>
    /// Makes room for <paramref name="units"/> more contiguous units at the tail: a sparse pool commits its next
    /// pages in place (<see cref="SparseGrowTarget"/>), anything else copies into a buffer twice the size
    /// (<see cref="CopyGrow"/>). Every live <see cref="GeometrySlice"/> keeps its offsets either way.
    /// </summary>
    private void Grow(int units)
    {
        var oldUnits = _allocator.Capacity;
        using var zone = TraceRecorder.Zone("pool.grow");
        if (_sparse != null && SparseGrowTarget(oldUnits, units, SparseStepUnits, _reserveUnits) is { } target)
        {
            CommitThrough(target);
            _allocator.Grow(target);
            LogGrowth(target, "committed in place");
            return;
        }

        CopyGrow(Math.Max(oldUnits * 2, oldUnits + units));
    }

    private void LogGrowth(int newUnits, string how)
    {
        var megabytes = VertexBytes(newUnits) / (1024 * 1024);
        // Free-list shape on the growth line is what item D5 literally asks for. It fires only on a
        // grow, so this is NOT the capture instrument; the per-second `geo` token on FrameProfiler's console line is.
        Log.WriteLine($"Chunk geometry pool '{_name}' grew to {newUnits} units ({megabytes} MB vertices, {how}), " +
                      $"free blocks {_allocator.FreeBlockCount}, largest {_allocator.LargestFreeBlock}");
    }

    /// <summary>
    /// Reallocates the buffer larger as plain storage and copies the old contents across on the GPU, so every
    /// live <see cref="GeometrySlice"/> keeps its offsets and stays valid. Costs one full-buffer
    /// copy with the old and the new buffer alive together, which can hitch a frame (6.5 s on a 4 GB card, F30); the
    /// log line makes that visible in a perf capture. A sparse pool lands here only past its reservation, and stays
    /// plain from then on.
    /// </summary>
    private void CopyGrow(int newUnits)
    {
        var oldUnits = _allocator.Capacity;
        var vbo = CreateBuffer(newUnits);

        _gl.BindBuffer(BufferTargetARB.CopyReadBuffer, _vbo);
        _gl.BindBuffer(BufferTargetARB.CopyWriteBuffer, vbo);
        _gl.CopyBufferSubData(CopyBufferSubDataTarget.CopyReadBuffer, CopyBufferSubDataTarget.CopyWriteBuffer,
            0, 0, VertexBytes(oldUnits));

        _gl.BindBuffer(BufferTargetARB.CopyReadBuffer, 0);
        _gl.BindBuffer(BufferTargetARB.CopyWriteBuffer, 0);

        _gl.DeleteBuffer(_vbo);
        _vbo = vbo;
        _sparse = null;

        RebindVao();
        _allocator.Grow(newUnits);
        LogGrowth(newUnits, "copied");
    }
}
