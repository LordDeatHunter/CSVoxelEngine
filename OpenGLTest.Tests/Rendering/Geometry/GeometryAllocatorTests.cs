using System;
using VoxelEngine.Rendering.Geometry;
using Xunit;

namespace VoxelEngine.Tests.Rendering.Geometry;

/// <summary>
/// <c>GeometryAllocator</c> is the first-fit free list behind the shared chunk geometry buffers.
/// It is deliberately GL-free, so every allocation policy decision — first fit, coalescing,
/// growth — is asserted here against exact offsets rather than eyeballed in the renderer.
/// </summary>
public sealed class GeometryAllocatorTests
{
    [Fact]
    public void AdjacentFreesCoalesce()
    {
        var allocator = new GeometryAllocator(4);
        allocator.TryAllocate(1, out _);
        allocator.TryAllocate(1, out _);
        allocator.TryAllocate(1, out _);
        allocator.TryAllocate(1, out _);

        // Freed out of order: middle, forward-adjacent, backward-adjacent, then the tail.
        allocator.Free(1, 1);
        allocator.Free(2, 1);
        allocator.Free(0, 1);
        allocator.Free(3, 1);

        Assert.Equal(1, allocator.FreeBlockCount);
        Assert.Equal(allocator.Capacity, allocator.LargestFreeBlock);
        Assert.Equal(0, allocator.UsedUnits);

        Assert.True(allocator.TryAllocate(4, out var whole));
        Assert.Equal(0, whole);
    }

    [Fact]
    public void ShrinkTakesOnlyTheFreeEndAndTheRestStaysUsable()
    {
        var allocator = new GeometryAllocator(16);
        allocator.TryAllocate(4, out var hole);
        allocator.TryAllocate(4, out var kept);
        allocator.Free(hole, 4);

        Assert.Throws<ArgumentOutOfRangeException>(() => allocator.Shrink(kept + 3));
        allocator.Shrink(10);
        Assert.False(allocator.TryAllocate(5, out _));
        allocator.Shrink(8);
        Assert.Equal(0, allocator.FreeTail);
        Assert.True(allocator.TryAllocate(4, out var again));
        Assert.Equal(hole, again);

        allocator.Grow(12);
        Assert.True(allocator.TryAllocate(4, out var tail));
        Assert.Equal(8, tail);
    }

    [Fact]
    public void TryAllocateFailsWhenNothingFits()
    {
        var allocator = new GeometryAllocator(4);
        Assert.True(allocator.TryAllocate(3, out _));

        Assert.False(allocator.TryAllocate(2, out var offset));
        Assert.Equal(0, offset);

        // A failed allocation must leave the free list exactly as it was.
        Assert.Equal(3, allocator.UsedUnits);
        Assert.Equal(1, allocator.FreeBlockCount);
        Assert.True(allocator.TryAllocate(1, out var last));
        Assert.Equal(3, last);
    }

    [Fact]
    public void DoubleFreeThrows()
    {
        var allocator = new GeometryAllocator(8);
        Assert.True(allocator.TryAllocate(2, out var offset));

        allocator.Free(offset, 2);
        Assert.Throws<InvalidOperationException>(() => allocator.Free(offset, 2));

        Assert.Throws<ArgumentOutOfRangeException>(() => allocator.Free(-1, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => allocator.Free(7, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => allocator.Free(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GeometryAllocator(0));
    }

    // A full resident LOD set: LodManager generates regions inside RegionRadius but only drops
    // them past RegionRadius + 1. 759 was that ceiling when every ring had radius 8, more than
    // the rings hold now, so it still stands for the worst a teleport frees. Each one holds two
    // slices, a terrain shell and a sea sheet, and both floor at 64 units.
    private const int ResidentRegions = 759;
    private const int SliceUnits = 64;

    private static GeometryAllocator FullResidentSet()
    {
        var allocator = new GeometryAllocator(ResidentRegions * SliceUnits * 2);
        for (var i = 0; i < ResidentRegions; i++)
        {
            Assert.True(allocator.TryAllocate(SliceUnits, out var shell));
            Assert.True(allocator.TryAllocate(SliceUnits, out var sheet));
            Assert.Equal(i * SliceUnits * 2, shell);
            Assert.Equal(i * SliceUnits * 2 + SliceUnits, sheet);
        }

        Assert.Equal(0, allocator.FreeBlockCount);
        Assert.Equal(allocator.Capacity, allocator.UsedUnits);
        return allocator;
    }

    /// <summary>A far teleport unloads the whole resident LOD set — <c>LodManager.Update</c>'s
    /// unload loop is unbounded per frame — and the departures arrive in region-list order, not
    /// allocation order. Coalescing has to survive that: whatever order the 1518 slices come back
    /// in, the pool must end as one whole free block, or the next stream-in fragments forever.
    /// The order here is the fixed permutation i * 617 mod 1518 (617 is coprime with 1518), so
    /// the fact is a shuffle without depending on any Random implementation.</summary>
    [Fact]
    public void AFullStreamInAndOutCycleCoalescesBackToOneBlock()
    {
        var allocator = FullResidentSet();
        var slices = ResidentRegions * 2;

        for (var i = 0; i < slices; i++)
            allocator.Free(i * 617 % slices * SliceUnits, SliceUnits);

        Assert.Equal(1, allocator.FreeBlockCount);
        Assert.Equal(allocator.Capacity, allocator.LargestFreeBlock);
        Assert.Equal(0, allocator.UsedUnits);

        // And the reclaimed space is genuinely one run, not one run by arithmetic only.
        Assert.True(allocator.TryAllocate(allocator.Capacity, out var whole));
        Assert.Equal(0, whole);
    }
}
