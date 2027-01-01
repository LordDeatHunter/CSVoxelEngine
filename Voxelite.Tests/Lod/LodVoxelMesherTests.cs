using System;
using System.Linq;
using System.Threading.Tasks;
using VoxelEngine.Lod;
using VoxelEngine.Lod.Cells;
using Xunit;
using static VoxelEngine.Tests.Support.LodTestRegions;

namespace VoxelEngine.Tests.Lod;

/// <summary>The far LOD's region mesher (<see cref="LodVoxelMesher"/>, plans/LOD.md).</summary>
public sealed class LodVoxelMesherTests
{
    private const int Level = 0;
    private static readonly int Span = LodRegion.Levels[Level].RegionBlocks / Chunk.Size;

    public LodVoxelMesherTests() => TestContent.EnsureLoaded();

    private static LodCellStore RegionStore(Func<int, int, int, ushort> block, int cyMax = 1) =>
        LodTestRegions.RegionStore(Level, block, cyMax);

    private static LodMeshData Build(LodCellStore store) =>
        LodVoxelMesher.Build(Level, 0, 0, store, Source()) ?? throw new InvalidOperationException("region incomplete");

    [Fact]
    public void ARegionWaitsUntilEveryColumnItCoversIsRecorded()
    {
        var stone = Id("stone");
        Func<int, int, int, ushort> floor = (_, y, _) => y < 8 ? stone : (ushort)0;
        var store = new LodCellStore();
        for (var cx = 0; cx < Span; cx++)
        for (var cz = 0; cz < Span; cz++)
            if (cx != Span - 1 || cz != Span - 1)
                Record(store, cx, cz, 0, 0, floor);

        Assert.Null(LodVoxelMesher.Build(Level, 0, 0, store, Source()));
        Record(store, Span - 1, Span - 1, 0, 0, floor);
        Assert.NotNull(LodVoxelMesher.Build(Level, 0, 0, store, Source()));
    }

    [Fact]
    public void ConcurrentBuildsOfOneRegionAreIdentical()
    {
        // The mesher's grids are per thread, so builds on several LodGen workers at once never see each other's cells
        ushort stone = Id("stone"), water = Id("water");
        var store = RegionStore((x, y, z) => y < 6 + (x * 5 + z * 11) % 13 ? stone : y < 12 ? water : (ushort)0);
        var reference = Build(store);

        var builds = new LodMeshData[8];
        Parallel.For(0, builds.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => builds[i] = Build(store));

        Assert.All(builds, b =>
        {
            Assert.True(reference.Vertices.SequenceEqual(b.Vertices));
            Assert.True(reference.Indices.SequenceEqual(b.Indices));
            Assert.True(reference.WaterVertices.SequenceEqual(b.WaterVertices));
            Assert.Equal(reference.Groups, b.Groups);
        });
    }
}
