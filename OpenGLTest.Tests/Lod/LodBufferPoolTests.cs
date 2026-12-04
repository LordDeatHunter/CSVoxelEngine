using System.Linq;
using VoxelEngine.Lod;
using VoxelEngine.Lod.Cells;
using VoxelEngine.Rendering.Geometry;
using Xunit;
using static VoxelEngine.Tests.Support.LodTestRegions;

namespace VoxelEngine.Tests.Lod;

/// <summary>
/// A region build's four output lists are rented from a LOD-sized <see cref="MeshBufferPool"/> owned by
/// <see cref="LodManager"/> instead of being newed on the LodGen worker, and come back on the main thread, after the
/// GPU upload or on the out-of-range drop: the rent sizes, the LOD-only <c>retainEmptyTranslucent</c> fork, that a
/// build really does recycle, that a recycled list carries no stale content, and that both
/// <see cref="LodManager.ApplyCompletedMeshes"/> exits return exactly once.
/// </summary>
public sealed class LodBufferPoolTests
{
    public LodBufferPoolTests() => TestContent.EnsureLoaded();

    // A region that fills all four lists: a rolling stone floor under a water level
    private static LodCellStore Store()
    {
        ushort stone = Id("stone"), water = Id("water");
        return RegionStore(0, (x, y, z) => y < 6 + (x * 7 + z * 3) % 9 ? stone : y < 12 ? water : (ushort)0);
    }

    private static LodMeshData Build(LodCellStore store, MeshBufferPool? pool = null) =>
        LodRegion.BuildMeshData(0, 0, 0, store, Source(), pool)!;

    // A completed build whose lists are rented from the pool and left empty, so the region's constructor builds no
    // mesh and the apply pass runs with no GL
    private static LodMeshData RentedEmptyMesh(MeshBufferPool pool, int level, int x, int z) =>
        new(level, x, z, pool.RentVertices(), pool.RentIndices(), pool.RentTranslucentVertices(),
            pool.RentTranslucentIndices(), 0f, 0f, []);

    [Fact]
    public void LodPoolRentsAtRegionCapacity()
    {
        var pool = new LodManager().MeshBuffers;

        Assert.True(pool.RentVertices().Capacity >= LodRegion.MeshVertexCapacity);
        Assert.True(pool.RentIndices().Capacity >= LodRegion.MeshIndexCapacity);
        Assert.True(pool.RentTranslucentVertices().Capacity >= LodRegion.WaterVertexCapacity);
        Assert.True(pool.RentTranslucentIndices().Capacity >= LodRegion.WaterIndexCapacity);
    }

    [Fact]
    public void EmptyLodWaterListsComeBackButChunkOnesDoNot()
    {
        // A region build rents its water lists on every build and an inland region fills none,
        // so the LOD pool must take empty ones back or it drains inland...
        var lod = new LodManager().MeshBuffers;
        lod.Return(lod.RentVertices(), lod.RentIndices(),
            lod.RentTranslucentVertices(), lod.RentTranslucentIndices());
        Assert.Equal(1, lod.PooledTranslucentVertexLists);

        // ...while a chunk mesher only fills them for fluid or glass, so the chunk pool's
        // behavior is unchanged: an untouched translucent list is left to the GC.
        var chunk = new MeshBufferPool();
        chunk.Return(chunk.RentVertices(), chunk.RentIndices(),
            chunk.RentTranslucentVertices(), chunk.RentTranslucentIndices());
        Assert.Equal(0, chunk.PooledTranslucentVertexLists);
    }

    [Fact]
    public void BuildMeshDataRentsAndRecyclesItsLists()
    {
        var pool = new LodManager().MeshBuffers;
        var store = Store();

        var first = Build(store, pool);
        Assert.Equal(0, pool.PooledVertexLists);

        pool.Return(first.Vertices, first.Indices, first.WaterVertices, first.WaterIndices);
        Assert.Equal(1, pool.PooledVertexLists);
        Assert.Equal(1, pool.PooledTranslucentVertexLists);

        var second = Build(store, pool);
        Assert.Same(first.Vertices, second.Vertices);
        Assert.Same(first.Indices, second.Indices);
        Assert.Same(first.WaterVertices, second.WaterVertices);
        Assert.Equal(0, pool.PooledVertexLists);
    }

    [Fact]
    public void PooledBuildMatchesUnpooledBuild()
    {
        // A recycled list is cleared, not reset, so a build on one must produce exactly what a freshly allocated one
        // does: no stale tail, no leftover count
        var pool = new LodManager().MeshBuffers;
        var store = Store();
        var warmup = Build(store, pool);
        pool.Return(warmup.Vertices, warmup.Indices, warmup.WaterVertices, warmup.WaterIndices);

        var reused = Build(store, pool);
        var fresh = Build(store);

        Assert.NotEmpty(fresh.WaterVertices);
        // SequenceEqual, not Assert.Equal(IEnumerable, IEnumerable): Vertex is a struct of float-bearing fields, so
        // xUnit's comparer would fall back to reflective ValueType.Equals per element
        Assert.True(fresh.Vertices.SequenceEqual(reused.Vertices));
        Assert.True(fresh.Indices.SequenceEqual(reused.Indices));
        Assert.True(fresh.WaterVertices.SequenceEqual(reused.WaterVertices));
        Assert.True(fresh.WaterIndices.SequenceEqual(reused.WaterIndices));
        Assert.Equal(fresh.Groups, reused.Groups);
    }

    [Fact]
    public void CompletedMeshesReturnTheirBuffers()
    {
        // One camera region per LOD level; ApplyCompletedMeshes indexes it by data.Level.
        var camRegions = new[] { (0, 0), (0, 0), (0, 0) };

        // Upload path: the region is in range, goes to the GPU (no Mesh is built, the lists are
        // empty) and its buffers recycle on the same line.
        var uploads = new LodManager();
        var uploaded = RentedEmptyMesh(uploads.MeshBuffers, 0, 0, 0);
        uploads.EnqueueCompletedMesh(uploaded);
        uploads.ApplyCompletedMeshes(camRegions);

        Assert.True(uploads.Regions.ContainsKey((0, 0, 0)));
        Assert.Equal(1, uploads.MeshBuffers.PooledVertexLists);
        Assert.Same(uploaded.Vertices, uploads.MeshBuffers.RentVertices());

        // Drop path: the region left the camera's range while it waited, so nothing is built
        // from it — and its buffers must come back all the same.
        var drops = new LodManager();
        var dropped = RentedEmptyMesh(drops.MeshBuffers, 0, 1000, 1000);
        drops.EnqueueCompletedMesh(dropped);
        drops.ApplyCompletedMeshes(camRegions);

        Assert.True(drops.Regions.IsEmpty);
        Assert.Equal(1, drops.MeshBuffers.PooledVertexLists);
        Assert.Same(dropped.Vertices, drops.MeshBuffers.RentVertices());
    }
}
