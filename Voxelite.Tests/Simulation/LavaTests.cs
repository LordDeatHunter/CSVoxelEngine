using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

public sealed class LavaTests
{
    public LavaTests() => TestContent.EnsureLoaded();

    private static ChunkManager FloorBasin()
    {
        TestContent.EnsureLoaded();
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        chunk.IsBlockDataReady = true;
        manager.Chunks[Vector3.Zero] = chunk;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        return manager;
    }

    // Update() runs at most MaxFluidTicksPerFrame ticks per call and drops the rest, so
    // multi-tick scenarios pump one tick at a time instead of passing a large delta.
    private static void Pump(FluidManager fluids, int ticks, ChunkManager manager, DropManager drops)
    {
        for (var i = 0; i < ticks; i++)
            fluids.Update(SimulationConfig.FluidTickSeconds, manager, drops);
    }

    [Fact]
    public void LavaStopsThreeBlocksFromItsSource()
    {
        var manager = FloorBasin();
        var lava = ContentRegistry.RequireBlock("lava").Id;
        var fluids = new FluidManager();
        var drops = new DropManager();
        manager.Chunks[Vector3.Zero].SetBlockRaw(8, 1, 8, lava, FluidState.Source);
        fluids.ScheduleAround(8, 1, 8);

        Pump(fluids, 16, manager, drops);

        Assert.True(manager.TryGetCell(11, 1, 8, out var edge, out var edgeState));
        Assert.Equal(lava, edge);
        Assert.Equal(3, FluidState.Level(edgeState));
        Assert.True(manager.TryGetCell(12, 1, 8, out var beyond, out _));
        Assert.NotEqual(lava, beyond);
    }

    [Fact]
    public void AdjacentLavaHardensWhileWaterSurvives()
    {
        var manager = FloorBasin();
        var lava = ContentRegistry.RequireBlock("lava").Id;
        var water = ContentRegistry.RequireBlock("water").Id;
        var cobble = ContentRegistry.RequireBlock("cobblestone").Id;
        var fluids = new FluidManager();
        var drops = new DropManager();
        manager.Chunks[Vector3.Zero].SetBlockRaw(8, 1, 8, lava, FluidState.Source);
        manager.Chunks[Vector3.Zero].SetBlockRaw(9, 1, 8, water, FluidState.Source);
        fluids.ScheduleAround(8, 1, 8);
        fluids.ScheduleAround(9, 1, 8);

        fluids.Update(1f, manager, drops);

        Assert.True(manager.TryGetCell(8, 1, 8, out var hardened, out _));
        Assert.Equal(cobble, hardened);
        Assert.True(manager.TryGetCell(9, 1, 8, out var survived, out var survivedState));
        Assert.Equal(water, survived);
        Assert.True(FluidState.IsSource(survivedState));
    }
}
