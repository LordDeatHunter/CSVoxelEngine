using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fluids;

/// <summary>
/// Water in a water wheel's cells (<see cref="FloodedBlocks"/>): it settles in, runs through and drains out of them exactly
/// as it would with no wheel there, other fluids stop at them, and the chunk draws the water in them as open water.
/// </summary>
public sealed class FloodedWheelTests
{
    private static ushort Water => ContentRegistry.RequireBlock("water").Id;

    // The disc stands across x at 8, its lowest rim cells on the floor
    private static readonly (int X, int Y, int Z) Hub = (8, 3, 8);
    private const byte AlongX = 2;

    // A stone floor at y 1 with a channel along x: walls either side of the disc
    private static (ChunkManager Manager, Chunk Chunk) Channel(bool withWheel)
    {
        TestContent.EnsureLoaded();
        var (manager, chunk) = MeshTestWorld.WalledArea();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        for (var y = 0; y < 6; y++)
            if (y <= 1 || z is <= 6 or >= 10 || x is 0 or Chunk.Size - 1)
                chunk.SetBlockRaw(x, y, z, stone, 0);
        if (withWheel) TestWheels.Raise(chunk, Hub, AlongX, inWater: false);
        return (manager, chunk);
    }

    private static void Pump(FluidManager fluids, ChunkManager manager, int ticks = 300)
    {
        var drops = new DropManager();
        for (var i = 0; i < ticks; i++) fluids.Update(SimulationConfig.FluidTickSeconds, manager, drops);
        Assert.Equal(0, fluids.PendingCells);
    }

    // Every cell of the chunk as a fluid sees it
    private static List<(ushort Id, byte State)> Fluids(ChunkManager manager)
    {
        var cells = new List<(ushort, byte)>();
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var (id, state) = (manager.GetBlockGlobal(x, y, z), manager.GetStateGlobal(x, y, z));
            FloodedBlocks.See(ref id, ref state);
            cells.Add((id, state));
        }
        return cells;
    }

    [Theory]
    [InlineData(4, 2)]
    [InlineData(8, 5)]
    public void WaterRunsThroughAWheelAsIfItWereNotThereAndDrainsAgain(int sourceX, int sourceY)
    {
        List<(ushort, byte)> Run(bool withWheel, bool drained)
        {
            var (manager, chunk) = Channel(withWheel);
            var fluids = new FluidManager();
            chunk.SetBlockRaw(sourceX, sourceY, 8, Water, FluidState.Source);
            fluids.ScheduleAround(sourceX, sourceY, 8);
            Pump(fluids, manager);
            if (withWheel)
                Assert.Contains(WheelShape.RimOf(Hub, 0), c => FloodedBlocks.IsFlooded(manager.GetBlockGlobal(c.Cell.X, c.Cell.Y, c.Cell.Z)));
            if (drained)
            {
                chunk.SetBlockRaw(sourceX, sourceY, 8, BlockType.Air, 0);
                fluids.ScheduleAround(sourceX, sourceY, 8);
                Pump(fluids, manager);
            }
            if (withWheel)
                Assert.All(WheelShape.RimOf(Hub, 0), c => Assert.True(WheelShape.IsWheelCell(manager.GetBlockGlobal(c.Cell.X, c.Cell.Y, c.Cell.Z))));
            return Fluids(manager);
        }

        Assert.Equal(Run(withWheel: false, drained: false), Run(withWheel: true, drained: false));
        Assert.Equal(Run(withWheel: false, drained: true), Run(withWheel: true, drained: true));
    }

    [Theory]
    [InlineData("lava")]
    [InlineData("oil")]
    public void AnotherFluidStopsAtTheWheelAndLeavesItWhole(string name)
    {
        var (manager, chunk) = Channel(withWheel: true);
        var fluids = new FluidManager();
        chunk.SetBlockRaw(7, 2, 8, ContentRegistry.RequireBlock(name).Id, FluidState.Source);
        fluids.ScheduleAround(7, 2, 8);
        Pump(fluids, manager, 900);
        foreach (var (cell, own) in WheelShape.RimOf(Hub, 0))
        {
            Assert.Equal(ContentRegistry.RequireBlock("water_wheel").WheelRimId, manager.GetBlockGlobal(cell.X, cell.Y, cell.Z));
            Assert.Equal(own, manager.GetStateGlobal(cell.X, cell.Y, cell.Z));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheWaterInAWheelsCellsIsMeshedAsOpenWater(bool greedy)
    {
        List<Vector3> Drawn(bool withWheel)
        {
            var (manager, chunk) = Channel(withWheel: false);
            for (var x = 1; x < Chunk.Size - 1; x++)
            for (var z = 7; z < 10; z++)
            for (var y = 2; y < 4; y++)
                chunk.SetBlockRaw(x, y, z, Water, FluidState.Source);
            if (withWheel)
            {
                TestWheels.Raise(chunk, Hub, AlongX, inWater: false);
                foreach (var (cell, own) in WheelShape.RimOf(Hub, 0).Where(c => c.Cell.Y < 4))
                    TestWheels.Fill(chunk, cell, own, FluidState.Source);
                var (hubId, hubState) = (ContentRegistry.RequireBlock("water_wheel").Id, AlongX);
                Assert.True(FloodedBlocks.TryFill(ref hubId, ref hubState, Water, FluidState.Source));
                chunk.SetBlockRaw(Hub.X, Hub.Y, Hub.Z, hubId, hubState);
            }
            var mesh = chunk.GenerateMeshData(manager, greedy)!;
            return mesh.TranslucentVertices.Select(v => v.Position).OrderBy(p => p.X).ThenBy(p => p.Y).ThenBy(p => p.Z).ToList();
        }

        var open = Drawn(withWheel: false);
        Assert.NotEmpty(open);
        Assert.Equal(open, Drawn(withWheel: true));
    }
}
