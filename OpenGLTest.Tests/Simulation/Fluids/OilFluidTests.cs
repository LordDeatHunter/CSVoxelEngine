using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fire;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fluids;

/// <summary>
/// Oil as a world fluid beside the others: next to water both settle where they meet and stop ticking, neither turning
/// the other into anything; touching lava the oil cooks into a crust and the lava is left as it was; and oil is no
/// water to anything that asks for water.
/// </summary>
public sealed class OilFluidTests
{
    private static ushort Oil => ContentRegistry.RequireBlock("oil").Id;
    private static ushort Water => ContentRegistry.RequireBlock("water").Id;
    private static ushort Lava => ContentRegistry.RequireBlock("lava").Id;

    // A one-chunk world with a stone floor at y 0
    private static ChunkManager FloorBasin()
    {
        TestContent.EnsureLoaded();
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        manager.Chunks[Vector3.Zero] = chunk;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        return manager;
    }

    // Update() runs at most a few ticks per call, so a long run pumps one tick at a time
    private static void Pump(FluidManager fluids, int ticks, ChunkManager manager, DropManager drops)
    {
        for (var i = 0; i < ticks; i++)
            fluids.Update(SimulationConfig.FluidTickSeconds, manager, drops);
    }

    private static (int Oil, int Water, int Other) Census(ChunkManager manager)
    {
        var (oil, water, other) = (0, 0, 0);
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var id = manager.GetBlockGlobal(x, 1, z);
            if (id == Oil) oil++;
            else if (id == Water) water++;
            else if (id != BlockType.Air) other++;
        }
        return (oil, water, other);
    }

    [Fact]
    public void OilAndWaterSettleWhereTheyMeetAndStopTicking()
    {
        var manager = FloorBasin();
        var fluids = new FluidManager();
        var drops = new DropManager();
        var chunk = manager.Chunks[Vector3.Zero];
        chunk.SetBlockRaw(6, 1, 8, Oil, FluidState.Source);
        chunk.SetBlockRaw(10, 1, 8, Water, FluidState.Source);
        fluids.ScheduleAround(6, 1, 8);
        fluids.ScheduleAround(10, 1, 8);

        Pump(fluids, 400, manager, drops);
        Assert.Equal(0, fluids.PendingCells);
        var settled = Census(manager);
        // They met (the oil's reach and the water's overlap), and nothing turned into a third block
        Assert.True(settled.Oil > 1 && settled.Water > 1);
        Assert.Equal(0, settled.Other);
        Assert.Equal(Oil, manager.GetBlockGlobal(6, 1, 8));
        Assert.Equal(Water, manager.GetBlockGlobal(10, 1, 8));

        // Waking the boundary again changes nothing and settles at once
        for (var x = 6; x <= 10; x++) fluids.ScheduleAround(x, 1, 8);
        Pump(fluids, 100, manager, drops);
        Assert.Equal(0, fluids.PendingCells);
        Assert.Equal(settled, Census(manager));
    }

    [Fact]
    public void OilTouchingLavaCooksIntoACrustAndTheLavaStays()
    {
        var manager = FloorBasin();
        var fluids = new FluidManager();
        var drops = new DropManager();
        var chunk = manager.Chunks[Vector3.Zero];
        chunk.SetBlockRaw(8, 1, 8, Oil, FluidState.Source);
        chunk.SetBlockRaw(9, 1, 8, Lava, FluidState.Source);
        fluids.ScheduleAround(8, 1, 8);
        fluids.ScheduleAround(9, 1, 8);

        fluids.Update(1f, manager, drops);

        var crust = manager.GetBlockGlobal(8, 1, 8);
        Assert.Equal(BlockType.HardensToById[Oil], crust);
        Assert.False(BlockType.IsFluid(crust));
        Assert.Equal(Lava, manager.GetBlockGlobal(9, 1, 8));
    }

    [Fact]
    public void OilIsNoWater()
    {
        TestContent.EnsureLoaded();
        Assert.True(BlockType.IsWater(Water));
        Assert.False(BlockType.IsWater(Oil));
        Assert.False(BlockType.IsWater(Lava));
        // It puts no fire out, and like lava it is thick to move through, unlike water
        Assert.True(FireRules.Douses(Water));
        Assert.False(FireRules.Douses(Oil));
        Assert.True(BlockType.SwimSpeedOf(Oil) < BlockType.SwimSpeedOf(Water));
        // An eye under it sees its own murk, as under lava, never water's
        Assert.NotNull(BlockType.ById[Oil]!.EyeFog);
        Assert.Null(BlockType.ById[Water]!.EyeFog);
    }
}
