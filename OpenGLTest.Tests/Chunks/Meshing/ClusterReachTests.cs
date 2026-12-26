using System;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Chunks.Meshing;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// Crystals and ore rocks are meshed only near a focus (<c>ClusterReach</c>): a chunk built out of reach goes without, it
/// is built again with them once a focus comes within reach, and it keeps them when the focus leaves.
/// </summary>
public sealed class ClusterReachTests
{
    private static readonly Vector3 Center = MeshTestWorld.HighAbove;
    private static readonly Vector3[] Near = [Center];
    private static readonly Vector3[] Far = [Center + new Vector3(StreamingConfig.ClusterRadius + 1, 0, 0)];

    private readonly ChunkManager _manager;
    private readonly Chunk _chunk;
    private readonly BlockType _type;
    private int _builds;
    private bool _shown;

    public ClusterReachTests()
    {
        TestContent.EnsureLoaded();
        _type = BlockType.Types.Values.First(t => t.HasCluster);
        (_manager, _chunk) = MeshTestWorld.WalledArea(Center);
        _manager.Headless = true;
        _chunk.SetBlockRaw(8, 8, 8, _type.Id, 0);
        _manager.MeshSchedulerForTests.MeshBeforeApplyForTests = (chunk, mesh) =>
        {
            if (chunk != _chunk) return;
            _builds++;
            _shown = mesh.Vertices.Any(v => v.Layer == _type.ClusterTile);
        };
    }

    // Runs frames with these foci until nothing is dirty, building or waiting for its upload
    private void Settle(Vector3[] foci)
    {
        var scheduler = _manager.MeshSchedulerForTests;
        var clock = Stopwatch.StartNew();
        do
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), "the mesh queue never settled");
            _manager.Update(foci);
            Thread.Sleep(1);
        } while (_manager.IsChunkDirty(ChunkKey.Pack(Center)) || _manager.GeneratingMeshCount > 0 || scheduler.CompletedMeshCount > 0);
    }

    [Fact]
    public void AFarChunkGrowsItsClustersWhenAFocusComesNearAndKeepsThemWhenItLeaves()
    {
        _manager.MarkDirty(Center);
        Settle(Far);
        Assert.Equal((1, false), (_builds, _shown));

        Settle(Near);
        Assert.Equal((2, true), (_builds, _shown));

        // Back and forth over the edge costs nothing more
        Settle([.. Far]);
        Settle([.. Near]);
        Assert.Equal((2, true), (_builds, _shown));
    }

    [Fact]
    public void AFocusThatArrivesWhileTheBareBuildRunsStillGetsTheClusters()
    {
        _manager.MeshSchedulerForTests.MeshGeneratedForTests = (chunk, _) =>
        {
            // The first build is done but not shown yet when the focus arrives
            if (chunk == _chunk) SpinWait.SpinUntil(() => _arrived, TimeSpan.FromSeconds(10));
        };
        _manager.MarkDirty(Center);
        _manager.Update(Far);
        _manager.Update(Near);
        _arrived = true;
        Settle(Near);
        Assert.True(_shown);
    }

    private volatile bool _arrived;

    [Fact]
    public void AChunkWithNothingToGrowIsNotBuiltAgain()
    {
        _chunk.SetBlockRaw(8, 8, 8, ContentRegistry.RequireBlock("stone").Id, 0);
        _manager.MarkDirty(Center);
        Settle(Far);
        Settle(Near);
        Assert.Equal(1, _builds);
    }
}
