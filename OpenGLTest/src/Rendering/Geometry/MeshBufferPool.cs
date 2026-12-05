using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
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
/// are: every Rent and Return takes the instance lock, and its retention ceilings are sized
/// from the LOD in-flight bound (see <c>LodManager.MeshBuffers</c>).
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
    private readonly int _translucentVertexCapacity;
    private readonly int _translucentIndexCapacity;
    private readonly int _maxPooledTranslucent;
    private readonly bool _retainEmptyTranslucent;

    // A translucent list that outgrew its rent capacity keeps the larger array, so the next water chunk it serves does
    // not regrow it, up to four times the rent; past that it is left to the GC.
    private readonly int _maxRetainedTranslucentVertexCapacity;
    private readonly int _maxRetainedTranslucentIndexCapacity;

    // The opaque lists by size class: class k holds lists of at least the rent capacity << k (and under twice that),
    // at most maxPooled >> k of them. A chunk build fills a scratch pair (RentBuildScratch) and takes an exact class
    // at the end (TakeBuilt), so its lists never grow once rented: before, ~8% of builds (dense canopy, cliffs) grew a
    // pooled 4096 list to 32768 and more and allocated 93% of all mesh bytes, every array on the large object heap
    // (PERF.md "Mesh lists by size class").
    private readonly Stack<List<Vertex>>[] _vertices;
    private readonly Stack<List<ushort>>[] _indices;
    private readonly int[] _classCaps;
    private readonly Stack<List<Vertex>> _translucentVertices = new();
    private readonly Stack<List<ushort>> _translucentIndices = new();

    // Build scratch pairs, one per concurrent chunk builder: each grows once to the largest mesh it has served
    private readonly Stack<(List<Vertex> Vertices, List<ushort> Indices)> _scratch = new();
    private readonly object _lock = new();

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
        _translucentVertexCapacity = translucentVertexCapacity;
        _translucentIndexCapacity = translucentIndexCapacity;
        _maxPooledTranslucent = maxPooledTranslucent;
        _retainEmptyTranslucent = retainEmptyTranslucent;
        _maxRetainedTranslucentVertexCapacity = translucentVertexCapacity * 4;
        _maxRetainedTranslucentIndexCapacity = translucentIndexCapacity * 4;
        _vertices = new Stack<List<Vertex>>[sizeClasses];
        _indices = new Stack<List<ushort>>[sizeClasses];
        _classCaps = new int[sizeClasses];
        for (var k = 0; k < sizeClasses; k++)
        {
            _vertices[k] = new Stack<List<Vertex>>();
            _indices[k] = new Stack<List<ushort>>();
            _classCaps[k] = Math.Max(1, maxPooled >> k);
        }
    }

    /// <summary>A vertex list at the rent capacity or above: the smallest one idle, else a new one.</summary>
    public List<Vertex> RentVertices() => RentFrom(_vertices, _vertexCapacity, 0);

    /// <summary>An index list at the rent capacity or above: the smallest one idle, else a new one.</summary>
    public List<ushort> RentIndices() => RentFrom(_indices, _indexCapacity, 0);

    /// <summary>
    /// A scratch pair for one chunk build to fill, empty; hand it to <see cref="TakeBuilt"/> when the build is done.
    /// A build that throws simply loses its pair to the GC. Any thread.
    /// </summary>
    public (List<Vertex> Vertices, List<ushort> Indices) RentBuildScratch()
    {
        lock (_lock)
        {
            if (_scratch.Count > 0) return _scratch.Pop();
        }

        return (new List<Vertex>(_vertexCapacity), new List<ushort>(_indexCapacity));
    }

    /// <summary>
    /// Copies a filled scratch pair (<see cref="RentBuildScratch"/>) into pooled lists of the smallest size class
    /// that holds it, takes the pair back for the next build and returns the copies, which are the build's output.
    /// Any thread.
    /// </summary>
    public (List<Vertex> Vertices, List<ushort> Indices) TakeBuilt(List<Vertex> vertices, List<ushort> indices)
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
    public (List<Vertex> Vertices, List<ushort> Indices) RentBuilt(int vertexCount, int indexCount) =>
        (RentFrom(_vertices, _vertexCapacity, ClassFor(vertexCount, _vertexCapacity)),
            RentFrom(_indices, _indexCapacity, ClassFor(indexCount, _indexCapacity)));

    /// <summary>Takes back a build scratch pair (<see cref="RentBuildScratch"/>) once its contents are copied out. Any thread.</summary>
    public void ReturnBuildScratch(List<Vertex> vertices, List<ushort> indices)
    {
        vertices.Clear();
        indices.Clear();
        lock (_lock) _scratch.Push((vertices, indices));
    }

    // The smallest class whose lists hold count items (the class count when none does)
    private int ClassFor(int count, int capacity)
    {
        var k = 0;
        while (k < _vertices.Length && capacity << k < count) k++;
        return k;
    }

    // A list of class `from` or above (the smallest idle one), else a new list of exactly that class's size
    private List<T> RentFrom<T>(Stack<List<T>>[] classes, int capacity, int from)
    {
        lock (_lock)
        {
            for (var k = from; k < classes.Length; k++)
                if (classes[k].Count > 0) return classes[k].Pop();
        }

        return new List<T>(capacity << Math.Min(from, 30));
    }

    // Pools a returned opaque list by its capacity's class; one under the rent capacity (an empty-mesh placeholder),
    // past the largest class or over its class's cap is left to the GC
    private void Pool<T>(Stack<List<T>>[] classes, int capacity, List<T> list)
    {
        if (list.Capacity < capacity) return;
        var k = 0;
        while (k + 1 < classes.Length && capacity << (k + 1) <= list.Capacity) k++;
        if (list.Capacity >= capacity << (k + 1) || classes[k].Count >= _classCaps[k]) return;
        list.Clear();
        classes[k].Push(list);
    }

    public List<Vertex> RentTranslucentVertices()
    {
        lock (_lock)
        {
            if (_translucentVertices.Count > 0) return _translucentVertices.Pop();
        }
        return new List<Vertex>(_translucentVertexCapacity);
    }

    public List<ushort> RentTranslucentIndices()
    {
        lock (_lock)
        {
            if (_translucentIndices.Count > 0) return _translucentIndices.Pop();
        }
        return new List<ushort>(_translucentIndexCapacity);
    }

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
    public void Return(List<Vertex> vertices, List<ushort> indices,
                       List<Vertex> translucentVertices, List<ushort> translucentIndices)
    {
        lock (_lock)
        {
            Pool(_vertices, _vertexCapacity, vertices);
            Pool(_indices, _indexCapacity, indices);
            if ((_retainEmptyTranslucent || translucentVertices.Count > 0)
                && translucentVertices.Capacity >= _translucentVertexCapacity
                && translucentVertices.Capacity <= _maxRetainedTranslucentVertexCapacity
                && _translucentVertices.Count < _maxPooledTranslucent)
            {
                translucentVertices.Clear();
                _translucentVertices.Push(translucentVertices);
            }
            if ((_retainEmptyTranslucent || translucentIndices.Count > 0)
                && translucentIndices.Capacity >= _translucentIndexCapacity
                && translucentIndices.Capacity <= _maxRetainedTranslucentIndexCapacity
                && _translucentIndices.Count < _maxPooledTranslucent)
            {
                translucentIndices.Clear();
                _translucentIndices.Push(translucentIndices);
            }
        }
    }

    /// <summary>Vertex lists currently idle in the pool (tests).</summary>
    public int PooledVertexLists
    {
        get
        {
            lock (_lock)
            {
                var count = 0;
                foreach (var stack in _vertices) count += stack.Count;
                return count;
            }
        }
    }

    /// <summary>Translucent vertex lists currently idle in the pool (tests).</summary>
    public int PooledTranslucentVertexLists
    {
        get { lock (_lock) return _translucentVertices.Count; }
    }
}
