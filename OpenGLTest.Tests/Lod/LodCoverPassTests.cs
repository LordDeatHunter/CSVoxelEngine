using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Lod;
using Xunit;

namespace VoxelEngine.Tests.Lod;

/// <summary>
/// Which chunk-sized groups of a far-LOD region draw (<see cref="LodCoverPass"/>, plans/LOD.md): exactly one of the
/// real chunks and the LOD levels shows per chunk volume, so nothing of the LOD draws next to the camera however
/// little has loaded, a chunk that shows in full hides the group in its place, and a finer region hides the coarse
/// quadrant under it once it has faded in.
/// </summary>
public sealed class LodCoverPassTests
{
    private const int QuadIndices = 6;

    // A region whose every column has one group of one quad at chunk y 0, in the mesher's Z order
    private static LodRegion Region(int level, int x, int z)
    {
        var span = LodRegion.Levels[level].RegionBlocks / Chunk.Size;
        var groups = new List<LodGroup>();
        for (var m = 0; m < span * span; m++)
        {
            var (ci, cj) = LodVoxelMesher.ColumnOfZOrder(m);
            groups.Add(new LodGroup((byte)ci, (byte)cj, 0, m * QuadIndices, QuadIndices, 0, 0));
        }

        return new LodRegion(null, new LodMeshData(level, x, z, [], [], [], [], 0f, 16f, groups.ToArray()));
    }

    // The groups (ci, cj) whose indices the region's opaque runs cover
    private static HashSet<(int, int)> Drawn(LodRegion region)
    {
        var drawn = new HashSet<(int, int)>();
        foreach (var g in region.Groups)
            for (var r = 0; r < region.OpaqueRuns.Count; r++)
                if (g.OpaqueFirst >= region.OpaqueRuns.First(r) &&
                    g.OpaqueFirst < region.OpaqueRuns.First(r) + region.OpaqueRuns.Length(r))
                    drawn.Add((g.Ci, g.Cj));
        return drawn;
    }

    private static (LodRegionSet Set, LodCoverPass Pass) Pass()
    {
        var set = new LodRegionSet(new ConcurrentDictionary<(int, int, int), LodRegion>(), []);
        return (set, new LodCoverPass(set));
    }

    private static void Add(LodRegionSet set, LodRegion region) =>
        set.AddRegion((region.Level, region.X, region.Z), region);

    private static Vector3 Column(int cx, int cz) => new(cx, 4, cz);

    [Fact]
    public void NothingOfTheLodDrawsNextToTheCameraEvenWithNoChunkLoaded()
    {
        var (set, pass) = Pass();
        var region = Region(0, 0, 0);
        Add(set, region);
        var chunks = new ChunkManager(null!);

        pass.UpdateCoverFlags(chunks, Column(1, 1), 0);
        Assert.Empty(Drawn(region));

        // Far away, every group draws, and as one run
        pass.UpdateCoverFlags(chunks, Column(1000, 1000), 0);
        Assert.Equal(region.Groups.Length, Drawn(region).Count);
        Assert.Equal(1, region.OpaqueRuns.Count);
    }

    [Fact]
    public void AChunkThatShowsInFullHidesTheGroupInItsPlace()
    {
        var (set, pass) = Pass();
        var region = Region(0, 0, 0);
        Add(set, region);
        var chunks = new ChunkManager(null!);
        // Beyond the near rule, within the chunks' reach
        var camera = Column(LodConfig.NearHideChunks + 4, 0);

        pass.UpdateCoverFlags(chunks, camera, 0);
        Assert.Contains((0, 0), Drawn(region));

        var chunk = new Chunk(null!, Vector3.Zero, false) { IsBlockDataReady = true };
        chunks.Chunks[Vector3.Zero] = chunk;
        pass.UpdateCoverFlags(chunks, camera, 0);
        Assert.Contains((0, 0), Drawn(region)); // loaded but not meshed: the LOD still stands in

        chunk.UpdateMesh(new ChunkMeshData([], [], [], [], false), null, null);
        pass.UpdateCoverFlags(chunks, camera, 0);
        Assert.DoesNotContain((0, 0), Drawn(region));
        Assert.Contains((1, 0), Drawn(region));
    }

    [Fact]
    public void AFinerRegionHidesTheCoarseQuadrantUnderItOnceItHasFadedIn()
    {
        var (set, pass) = Pass();
        var coarse = Region(1, 0, 0);
        Add(set, coarse);
        var chunks = new ChunkManager(null!);
        var camera = Column(5000, 5000);

        var finer = Region(0, 0, 0); // the coarse region's first quadrant
        Add(set, finer);
        pass.UpdateCoverFlags(chunks, camera, 0);
        Assert.Equal(coarse.Groups.Length, Drawn(coarse).Count); // still fading in: no hole under it

        finer.Lifetime = LodRegion.MAX_LIFETIME;
        pass.UpdateCoverFlags(chunks, camera, 0);
        var finerSpan = LodRegion.Levels[0].RegionBlocks / Chunk.Size;
        var drawn = Drawn(coarse);
        Assert.All(coarse.Groups, g =>
            Assert.Equal(g.Ci >= finerSpan || g.Cj >= finerSpan, drawn.Contains((g.Ci, g.Cj))));
    }

    [Fact]
    public void AdjacentRangesMergeIntoOneRun()
    {
        var runs = new LodDrawRuns();
        runs.Append(0, 6);
        runs.Append(6, 12);
        runs.Append(30, 6);
        runs.Append(36, 0);
        Assert.Equal(2, runs.Count);
        Assert.Equal((0, 18), (runs.First(0), runs.Length(0)));
        Assert.Equal((30, 6), (runs.First(1), runs.Length(1)));
    }
}
