using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>
/// The shape rules of the frozen biome's ice spikes: a cluster stays within its stated reach, its main spike is wide at
/// the foot and narrows to a point, it stands on the ground it was rooted on, and it is the same cluster every time.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class IceSpikeTests
{
    public IceSpikeTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    private static List<(int X, int Z, IceSpikeGenerator.Cluster Cluster)> Clusters(int want)
    {
        var found = new List<(int, int, IceSpikeGenerator.Cluster)>();
        for (var x = -2048; x < 2048 && found.Count < want; x++)
        for (var z = -2048; z < 2048 && found.Count < want; z++)
            if (IceSpikeGenerator.TryGetSpike(x, z, out var cluster)) found.Add((x, z, cluster));
        Assert.True(found.Count >= want, "too few ice spikes near the origin");
        return found;
    }

    private static int CellsInLayer(in VoxelEngine.WorldGen.Spires.SweptForm form, int y)
    {
        var (minX, minZ, maxX, maxZ) = form.Box;
        var count = 0;
        for (var x = minX; x <= maxX; x++)
        for (var z = minZ; z <= maxZ; z++)
            if (form.Contains(x, y, z)) count++;
        return count;
    }

    [Fact]
    public void ACluster_StaysWithinItsReachOfItsRootColumn()
    {
        const int reach = WorldGenerationConfig.IceSpikeReachBlocks;
        foreach (var (x, z, cluster) in Clusters(6))
        foreach (var form in cluster.Forms)
        {
            var (minX, minZ, maxX, maxZ) = form.Box;
            Assert.InRange(minX, x - reach, x + reach);
            Assert.InRange(maxX, x - reach, x + reach);
            Assert.InRange(minZ, z - reach, z + reach);
            Assert.InRange(maxZ, z - reach, z + reach);
        }
    }

    [Fact]
    public void TheMainSpike_IsWiderAtTheFootThanNearThePoint()
    {
        foreach (var (_, _, cluster) in Clusters(6))
        {
            var main = cluster.Forms[0];
            var foot = CellsInLayer(main, cluster.Ground + 1);
            // The point may sit between cells right at the top, so the highest filled layer is what counts
            var point = main.Top;
            while (point > cluster.Ground && CellsInLayer(main, point) == 0) point--;
            Assert.True(foot > 1, "the foot is a single column");
            Assert.True(point >= main.Top - 3, "the spike ends well before its point");
            Assert.True(foot > CellsInLayer(main, point), "the spike does not narrow toward its point");
        }
    }

    [Fact]
    public void ASpike_GrowsFromTheGroundItWasRootedOn()
    {
        foreach (var (x, z, cluster) in Clusters(6))
            Assert.True(cluster.Forms[0].Contains(x, cluster.Ground + 1, z), "the cell on the ground at the root is not ice");
    }

    [Fact]
    public void TheSatellites_AreShorterThanTheMainSpike()
    {
        foreach (var (_, _, cluster) in Clusters(10))
            foreach (var satellite in cluster.Forms.Skip(1))
                Assert.True(satellite.Top < cluster.Forms[0].Top, "a satellite outgrows the main spike");
    }

    [Fact]
    public void ACluster_IsTheSameEveryTimeItIsAsked()
    {
        foreach (var (x, z, cluster) in Clusters(3))
        {
            Assert.True(IceSpikeGenerator.TryGetSpike(x, z, out var again));
            Assert.Equal(cluster.Ground, again.Ground);
            Assert.Equal(cluster.Forms, again.Forms);
        }
    }

    [Fact]
    public void AGeneratedChunk_HoldsTheIceOfTheSpikeRootedInIt()
    {
        var (x, z, cluster) = Clusters(1)[0];
        var y = cluster.Ground + 1;
        var chunk = new Chunk(null!, new Vector3(VoxelCoords.WorldToChunk(x), y >> Chunk.SizeShift, VoxelCoords.WorldToChunk(z)),
            generateBlockData: true);
        Assert.Equal(TerrainGenerator.IceBlock,
            chunk.GetLocalBlock(VoxelCoords.WorldToLocal(x), y & Chunk.SizeMask, VoxelCoords.WorldToLocal(z)));
    }
}
