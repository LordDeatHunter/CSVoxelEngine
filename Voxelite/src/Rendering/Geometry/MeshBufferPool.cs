using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Chunks;
using VoxelEngine.Data;
using VoxelEngine.Lod;

namespace VoxelEngine.Rendering.Geometry;

/// <summary>
/// Recycles the vertex and index lists a mesh build fills. Each build otherwise
/// allocates a ~128 KB <c>List&lt;Vertex&gt;(4096)</c> on the large object heap, which is what
/// turns a streaming burst into gen2 collections. Builds rent on the mesh workers and the
/// main thread (<see cref="ChunkManager.ImmediateRemesh"/>); lists come back only on the main
/// thread once <see cref="Chunk.UpdateMesh"/> has copied them to the GPU, or when a finished
/// build is dropped as stale — never on the worker, because a completed
/// <see cref="ChunkMeshData"/> can wait in the upload queue across frames.
/// The translucent lists are pooled separately at a smaller rent: most chunks hold no visible
/// fluid or glass, so their builders never rent from that pool and ocean chunks rent at a capacity
/// that already fits a full 16x16 water top.
/// <para>
/// The capacities are instance state because <see cref="LodManager"/> owns a second,
/// LOD-sized pool for the four output lists of a region build (<c>LodRegion.BuildMeshData</c>):
/// a region build is an order of magnitude larger than a chunk build, so one shared pool would
/// either regrow on every LOD rent or drift the chunk rents upward. That pool follows the same
/// contract — rented on the <see cref="StreamingConfig.MaxConcurrentLodGenerations"/>
/// LodGen threads, returned on the main thread after the upload or on the out-of-range drop,
/// never on a worker. Several concurrent renters are safe for the same reason the mesh workers
/// are: each thread rents and returns through its own stacks over locked shared ones
/// (<see cref="ListShelf{T}"/>), and its retention ceilings are sized from the LOD in-flight
/// bound (see <c>LodManager.MeshBuffers</c>), which caps a class's idle lists on all threads together.
/// </para>
/// <para>
/// <c>retainEmptyTranslucent</c> exists for that LOD pool. A chunk mesher rents translucent
/// lists only when it emits fluid or glass, so dropping empty placeholders costs nothing;
/// a region build rents its water lists on every build and an inland region fills
/// none, so dropping those would drain the pool instead of recycling it.
/// </para>
/// </summary>
public sealed class MeshBufferPool
{
    public const int VertexCapacity = 4096;
    public const int IndexCapacity = 6144;

    /// <summary>
    /// A full 16x16 water top is 256 quads (1024 vertices / 1536 indices), so an ocean
    /// chunk rents once and never regrows; smaller glass patches just keep the slack.
    /// </summary>
    public const int TranslucentVertexCapacity = 1024;
    public const int TranslucentIndexCapacity = 1536;

    // Bounds what an idle pool keeps alive at the rent capacity. Up to MaxDirtyChunksPerFrame builds start in one
    // frame and at most MaxMeshUploadsPerFrame lists come back per frame, so a burst has about a hundred lists in
    // flight; a cap of 16 missed a third of all rents. 128 vertex lists at the rent capacity are ~16 MB; each size
    // class above keeps half as many lists of twice the size, so every class retains at most the same ~16 MB.
    private const int MaxPooled = 128;

    /// <summary>The chunk pool's opaque size classes: lists of 4096 up to 65536 vertices (1, 2, 4, 8 and 16 times the
    /// rent capacity), the most one chunk build can fill with 16-bit indices.</summary>
    public const int ChunkSizeClasses = 5;

    // Fewer translucent lists are ever in flight (only water/glass chunks rent), and each
    // one is a quarter of the opaque rent, so the cap is lower.
    private const int MaxPooledTranslucent = 32;

    private readonly int _vertexCapacity;
    private readonly int _indexCapacity;
    private readonly bool _retainEmptyTranslucent;

    // The opaque lists by size class: class k holds lists of at least the rent capacity << k (and under twice that),
    // at most maxPooled >> k of them. A chunk build fills a scratch pair (RentBuildScratch) and takes an exact class
    // at the end (TakeBuilt), so its lists never grow once rented: before, ~8% of builds (dense canopy, cliffs) grew a
    // pooled 4096 list to 32768 and more and allocated 93% of all mesh bytes, every array on the large object heap
    // (PERF.md "Mesh lists by size class"). Each shelf keeps per-thread stacks over a shared one (ListShelf).
    private readonly ListShelf<Vertex> _vertices;
    private readonly ListShelf<uint> _indices;

    // One class each: a translucent list that outgrew its rent capacity keeps the larger array, so the next water chunk
    // it serves does not regrow it, up to four times the rent; past that it is left to the GC.
    private readonly ListShelf<Vertex> _translucentVertices;
    private readonly ListShelf<uint> _translucentIndices;

    // The build scratch pair of each thread that builds: it grows once to the largest mesh that thread has served.
    // A build rents and returns it on its own thread, so the pair never needs the shelves' lock.
    private readonly ThreadLocal<ScratchSlot> _scratch = new(() => new ScratchSlot());

    private sealed class ScratchSlot
    {
        public List<Vertex>? Vertices;
        public List<uint>? Indices;
    }

    /// <summary>
    /// Every parameter defaults to the chunk-sized pool, so <c>new MeshBufferPool()</c> is
    /// exactly the pool <see cref="ChunkManager"/> has always used. <see cref="LodManager"/>
    /// passes the region-build sizes instead, and 3 size classes (lists up to four times its rent).
    /// </summary>
    public MeshBufferPool(
        int vertexCapacity = VertexCapacity,
        int indexCapacity = IndexCapacity,
        int translucentVertexCapacity = TranslucentVertexCapacity,
        int translucentIndexCapacity = TranslucentIndexCapacity,
        int maxPooled = MaxPooled,
        int maxPooledTranslucent = MaxPooledTranslucent,
        bool retainEmptyTranslucent = false,
        int sizeClasses = ChunkSizeClasses)
    {
        _vertexCapacity = vertexCapacity;
        _indexCapacity = indexCapacity;
        _retainEmptyTranslucent = retainEmptyTranslucent;
        _vertices = new ListShelf<Vertex>(vertexCapacity, sizeClasses, k => Math.Max(1, maxPooled >> k),
            ((long)vertexCapacity << sizeClasses) - 1);
        _indices = new ListShelf<uint>(indexCapacity, sizeClasses, k => Math.Max(1, maxPooled >> k),
            ((long)indexCapacity << sizeClasses) - 1);
        _translucentVertices = new ListShelf<Vertex>(translucentVertexCapacity, 1, _ => maxPooledTranslucent,
            translucentVertexCapacity * 4L);
        _translucentIndices = new ListShelf<uint>(translucentIndexCapacity, 1, _ => maxPooledTranslucent,
            translucentIndexCapacity * 4L);
    }

    /// <summary>A vertex list at the rent capacity or above: an idle one, else a new one.</summary>
    public List<Vertex> RentVertices() => _vertices.Rent(0);

    /// <summary>An index list at the rent capacity or above: an idle one, else a new one.</summary>
    public List<uint> RentIndices() => _indices.Rent(0);

    /// <summary>
    /// A scratch pair for one chunk build to fill, empty; hand it to <see cref="TakeBuilt"/> when the build is done,
    /// on the same thread. A build that throws simply loses its pair to the GC. Any thread.
    /// </summary>
    public (List<Vertex> Vertices, List<uint> Indices) RentBuildScratch()
    {
        var slot = _scratch.Value!;
        if (slot.Vertices is { } vertices && slot.Indices is { } indices)
        {
            slot.Vertices = null;
            slot.Indices = null;
            return (vertices, indices);
        }

        return (new List<Vertex>(_vertexCapacity), new List<uint>(_indexCapacity));
    }

    /// <summary>
    /// Copies a filled scratch pair (<see cref="RentBuildScratch"/>) into pooled lists of the smallest size class
    /// that holds it, takes the pair back for the next build and returns the copies, which are the build's output.
    /// Any thread.
    /// </summary>
    public (List<Vertex> Vertices, List<uint> Indices) TakeBuilt(List<Vertex> vertices, List<uint> indices)
    {
        var (outVertices, outIndices) = RentBuilt(vertices.Count, indices.Count);
        outVertices.AddRange(CollectionsMarshal.AsSpan(vertices));
        outIndices.AddRange(CollectionsMarshal.AsSpan(indices));
        ReturnBuildScratch(vertices, indices);
        return (outVertices, outIndices);
    }

    /// <summary>
    /// Empty pooled output lists of the smallest size classes that hold <paramref name="vertexCount"/> vertices and
    /// <paramref name="indexCount"/> indices, for a build that lays its output out itself (the shadow caster
    /// layout, <c>ShadowCasterMesh.Compose</c>). Any thread.
    /// </summary>
    public (List<Vertex> Vertices, List<uint> Indices) RentBuilt(int vertexCount, int indexCount) =>
        (_vertices.Rent(_vertices.ClassFor(vertexCount)), _indices.Rent(_indices.ClassFor(indexCount)));

    /// <summary>
    /// Takes back a build scratch pair (<see cref="RentBuildScratch"/>) once its contents are copied out, as this
    /// thread's pair; a thread that already holds one (two builds at once on one thread) leaves the second to the GC.
    /// </summary>
    public void ReturnBuildScratch(List<Vertex> vertices, List<uint> indices)
    {
        vertices.Clear();
        indices.Clear();
        var slot = _scratch.Value!;
        if (slot.Vertices != null) return;
        slot.Vertices = vertices;
        slot.Indices = indices;
    }

    public List<Vertex> RentTranslucentVertices() => _translucentVertices.Rent(0);

    public List<uint> RentTranslucentIndices() => _translucentIndices.Rent(0);

    /// <summary>
    /// Takes the lists of a chunk build that is finished with (uploaded or discarded).
    /// </summary>
    public void Return(ChunkMeshData data) =>
        Return(data.Vertices, data.Indices, data.TranslucentVertices, data.TranslucentIndices);

    /// <summary>
    /// Takes the four lists of a build that is finished with (uploaded or discarded). Lists
    /// below the rent capacity — the empty-mesh placeholders — and lists past the largest size class (or past four
    /// times the rent, translucent) are left to the GC. Translucent lists only come back when they actually drew
    /// something, unless the pool was built with <c>retainEmptyTranslucent</c>: most chunks
    /// have no fluid or glass, but a region build rents its water lists every time.
    /// </summary>
    public void Return(List<Vertex> vertices, List<uint> indices,
                       List<Vertex> translucentVertices, List<uint> translucentIndices)
    {
        _vertices.Return(vertices);
        _indices.Return(indices);
        if (_retainEmptyTranslucent || translucentVertices.Count > 0) _translucentVertices.Return(translucentVertices);
        if (_retainEmptyTranslucent || translucentIndices.Count > 0) _translucentIndices.Return(translucentIndices);
    }

    /// <summary>Vertex lists currently idle in the pool, on every thread (tests).</summary>
    public int PooledVertexLists => _vertices.Idle;

    /// <summary>Translucent vertex lists currently idle in the pool, on every thread (tests).</summary>
    public int PooledTranslucentVertexLists => _translucentVertices.Idle;
}
