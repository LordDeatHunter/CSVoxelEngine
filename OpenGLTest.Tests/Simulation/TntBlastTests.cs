using System;
using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>TNT as a mining tool.</summary>
public sealed class TntBlastTests
{
    public TntBlastTests() => TestContent.EnsureLoaded();

    private static ushort Tnt => ContentRegistry.RequireBlock("tnt").Id;

    [Fact]
    public void ABlastPrimesTheTntItReachesAndThatOneGoesOffToo()
    {
        var (manager, center) = MeshTestWorld.WalledArea();
        center.SetBlockRaw(10, 8, 8, Tnt, 0);
        var tnt = new TntManager(new Random(1));
        var drops = new DropManager();
        tnt.Spawn(new Vector3(8, 8, 8), Tnt, 0f);

        tnt.Update(1e-4f, manager, drops, new FluidManager(), new FallingBlockManager());
        Assert.Single(tnt.Blasts);
        Assert.Equal(BlockType.Air, manager.GetBlockGlobal(10, 8, 8));
        Assert.Single(tnt.Primed);
        // A chained cube is never dropped as an item: it burns
        Assert.DoesNotContain(drops.Drops, d => d.BlockId == Tnt);

        var blasts = 0;
        for (var t = 0f; t < TntManager.ChainFuseSeconds * 2f; t += 0.05f)
        {
            tnt.Update(0.05f, manager, drops, new FluidManager(), new FallingBlockManager());
            blasts += tnt.Blasts.Count;
        }
        Assert.Equal(1, blasts);
        Assert.Empty(tnt.Primed);
    }
}
