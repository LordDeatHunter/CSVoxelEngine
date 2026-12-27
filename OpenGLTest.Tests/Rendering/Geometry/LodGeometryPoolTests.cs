using VoxelEngine.Lod;
using VoxelEngine.Rendering.Geometry;
using Xunit;

namespace VoxelEngine.Tests.Rendering.Geometry;

/// <summary>
/// The GL-free arithmetic behind the LOD geometry pool: how a mesh's vertex count turns
/// into pool units, and whether <see cref="ChunkGeometryPool.LodInitialUnits"/> is actually large
/// enough for the regions LOD can hold resident. Nothing here touches a GL context or a
/// <c>LodRegion</c> instance — only constants, statics and the <c>LodRegion.Levels</c> table — so
/// the sizing argument is asserted against the level table instead of eyeballed in the renderer.
/// </summary>
public sealed class LodGeometryPoolTests
{
    /// <summary>Integer (dx, dz) offsets inside a circle of the given region radius — the same
    /// <c>dx * dx + dz * dz &lt;= radius * radius</c> test LodManager uses both to generate
    /// regions (at RegionRadius) and to retain them (at RegionRadius + 1).</summary>
    private static int OffsetsWithin(int radius)
    {
        var count = 0;
        for (var dx = -radius; dx <= radius; dx++)
        for (var dz = -radius; dz <= radius; dz++)
            if (dx * dx + dz * dz <= radius * radius)
                count++;

        return count;
    }

    [Fact]
    public void AnUnknownGpuStartsLikeASmallOneAndALargeOneStartsBigger()
    {
        var small = ChunkGeometryPool.InitialUnitsFor(ChunkGeometryPool.LargePoolMinVramMb - 1);
        Assert.Equal(small, ChunkGeometryPool.InitialUnitsFor(null));
        var large = ChunkGeometryPool.InitialUnitsFor(ChunkGeometryPool.LargePoolMinVramMb);
        Assert.True(large.Opaque > small.Opaque);
        Assert.True(large.Translucent > small.Translucent);
    }

    [Theory]
    [InlineData(1000, 1, 250, 4000)]
    [InlineData(1000, 600, 250, 4000)]
    [InlineData(3900, 50, 250, 4000)]
    [InlineData(3900, 100, 250, 4000)]
    public void ASparseGrowFitsTheRequestWithinTheReservation(int capacity, int units, int step, int reserve)
    {
        var target = ChunkGeometryPool.SparseGrowTarget(capacity, units, step, reserve);

        Assert.NotNull(target);
        Assert.True(target - capacity >= units);
        Assert.True(target <= reserve);
        // A small request still commits a whole step where the reservation has room, so growth stays rare
        if (capacity + step <= reserve) Assert.True(target - capacity >= step);
    }

    [Fact]
    public void ASparseGrowPastTheReservationFallsBackToCopying() =>
        Assert.Null(ChunkGeometryPool.SparseGrowTarget(3900, 101, 250, 4000));

    [Fact]
    public void AFullWaterSheetIsExactlySixtyFourUnits()
    {
        Assert.Equal(64, ChunkGeometryPool.UnitsFor(LodRegion.WaterVertexCapacity));
    }

    [Fact]
    public void AFlatRegionShellFloorsAtSixtyFourUnits()
    {
        // Every level is 32x32 = 1024 cells and each cell emits at least a top quad, so no region
        // shell is ever smaller than this — which is what the pool's degenerate floor rests on.
        Assert.Equal(64, ChunkGeometryPool.UnitsFor(1024 * 4));
    }

    [Fact]
    public void TheLodPoolHoldsEveryResidentRegionAtTheShellAndSheetFloor()
    {
        // Generation scans at RegionRadius; retention and the out-of-range upload drop both test RegionRadius + 1, so
        // that wider ring is what can be resident at once (while the camera moves). One pool holds shells AND sheets,
        // and each floors at a full 32x32 sheet of quads. The outermost ring is an option: the pool grows for it.
        var resident = 0;
        for (var level = 0; level < LodRegion.DistantLevel; level++)
            resident += OffsetsWithin(LodRegion.Levels[level].RegionRadius + 1);

        var floor = ChunkGeometryPool.UnitsFor(1024 * 4) +
                    ChunkGeometryPool.UnitsFor(LodRegion.WaterVertexCapacity);
        Assert.True(ChunkGeometryPool.LodInitialUnits >= resident * floor,
            $"LodInitialUnits {ChunkGeometryPool.LodInitialUnits} is below {resident} resident regions at {floor} units.");
    }

    [Fact]
    public void TheLodPoolFitsThePathologicalSingleRegion()
    {
        // AddQuad refuses past ~65532 vertices, so 1024 units is the largest slice one region can
        // ever need; the pool must never have to grow to satisfy a single arrival.
        Assert.Equal(1024, ChunkGeometryPool.UnitsFor(65532));
        Assert.True(ChunkGeometryPool.LodInitialUnits > ChunkGeometryPool.UnitsFor(65532));
    }
}
