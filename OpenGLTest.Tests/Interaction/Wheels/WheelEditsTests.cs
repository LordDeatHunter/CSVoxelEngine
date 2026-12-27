using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Interaction.Wheels;

/// <summary>
/// The big water wheel through the real edit paths: it is placed whole or refused whole, in water it takes none and gives
/// back what stood in every cell, breaking any of its cells takes all of it for one item, and a lone hub from an old world
/// grows its rim where there is room and drops where there is none, once.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WheelEditsTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private readonly (int X, int Y, int Z) _hub;

    public WheelEditsTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        // Lying out of a wall to the west: a disc across x, clear of the ground
        _hub = (4, _world.Top + 3, 4);
        _world.Load(_hub.X, _hub.Y, _hub.Z);
        _world.Set(_hub.X - 1, _hub.Y, _hub.Z, _world.Stone);
    }

    public void Dispose() => _world.Dispose();

    private static BlockType Wheel => ContentRegistry.RequireBlock("water_wheel");
    private static ushort Water => ContentRegistry.RequireBlock("water").Id;

    private IEnumerable<(int X, int Y, int Z)> Disc =>
        WheelShape.RimOf(_hub, 0).Select(c => c.Cell).Prepend(_hub);

    private bool Place() => _world.Place(Wheel.Id, new Vector3(_hub.X - 1, _hub.Y, _hub.Z), Vector3.UnitX);

    private (ushort Id, byte State) At((int X, int Y, int Z) c) => (_world.IdAt(c.X, c.Y, c.Z), _world.StateAt(c.X, c.Y, c.Z));

    // What the cell is to a fluid: the water in it, or air
    private (ushort Id, byte State) FluidAt((int X, int Y, int Z) c)
    {
        var (id, state) = At(c);
        FloodedBlocks.See(ref id, ref state);
        return (id, state);
    }

    private int WheelCellsStanding => Disc.Count(c => WheelShape.IsWheelCell(At(c).Id));

    private void Sweep() => _world.World.Wheels.Update(PowerConfig.SweepSeconds);

    [Fact]
    public void PlacingFillsTheWholeDiscAndSpendsOne()
    {
        Assert.True(Place());
        Assert.Equal(1 + WheelShape.RimCells, WheelCellsStanding);
        Assert.All(Disc, c => Assert.False(FloodedBlocks.IsFlooded(At(c).Id)));
        Assert.Equal(0, _world.Player.Inventory.CountFor(Wheel.Id));
        // Whole already: a sweep leaves it be
        var before = Disc.Select(At).ToList();
        Sweep();
        Assert.Equal(before, Disc.Select(At));
        Assert.Empty(_world.World.Drops);
    }

    [Theory]
    [InlineData("stone")]
    [InlineData("lava")]
    [InlineData("oil")]
    public void AnythingButAirWaterOrAPlantInOneCellRefusesTheWholeWheel(string inTheWay)
    {
        foreach (var blocked in Disc.Skip(1))
        {
            _world.Set(blocked.X, blocked.Y, blocked.Z, ContentRegistry.RequireBlock(inTheWay).Id);
            Assert.False(Place());
            Assert.Equal(0, WheelCellsStanding);
            Assert.Equal(ContentRegistry.RequireBlock(inTheWay).Id, At(blocked).Id);
            Assert.True(_world.Player.Inventory.CountFor(Wheel.Id) > 0);
            _world.Set(blocked.X, blocked.Y, blocked.Z, BlockType.Air);
        }
        var plant = Disc.First(c => c.Y == _hub.Y - 1);
        _world.Set(plant.X, plant.Y, plant.Z, ContentRegistry.RequireBlock("tall_grass").Id);
        Assert.True(Place());
    }

    [Fact]
    public void PlacingAndBreakingFromAnyCellLeavesTheWaterAsItStoodAndDropsOne()
    {
        // A different level in each cell, one of them dry
        byte level = 0;
        foreach (var c in Disc.Skip(1)) _world.Set(c.X, c.Y, c.Z, Water, level++);
        _world.Set(_hub.X, _hub.Y, _hub.Z, Water, FluidState.Falling);
        var last = Disc.Last();
        _world.Set(last.X, last.Y, last.Z, BlockType.Air);
        var water = Disc.Select(At).ToList();

        var drops = 0;
        foreach (var broken in Disc)
        {
            Assert.True(Place());
            Assert.Equal(1 + WheelShape.RimCells, WheelCellsStanding);
            Assert.Equal(water, Disc.Select(FluidAt));

            Assert.True(_world.Break(broken.X, broken.Y, broken.Z));
            Assert.Equal(water, Disc.Select(At));
            Assert.Equal(++drops, _world.World.Drops.CountOf(Wheel.Id));
        }
    }

    [Fact]
    public void EveryCellIsTheOneWheelToTheEyeAndThePick()
    {
        Assert.True(Place());
        foreach (var c in Disc)
        {
            Assert.Equal(Wheel.Id, WholeBlock.IdAt(_world.Manager, c.X, c.Y, c.Z, out _));
            var boxes = WholeBlock.BoxesAt(_world.Manager, At(c).Id, c.X, c.Y, c.Z);
            foreach (var other in Disc)
                Assert.Contains(boxes, b => Vector3Utils.Floor(b.Center) == new Vector3(other.X - c.X, other.Y - c.Y, other.Z - c.Z));
        }
    }

    [Fact]
    public void AnOldHubWithRoomGrowsIntoTheWaterRoundItAndTurns()
    {
        _world.Set(_hub.X, _hub.Y, _hub.Z, Wheel.Id, 2);
        _world.Set(_hub.X, _hub.Y - 1, _hub.Z, Water, FluidState.Source);
        Sweep();
        Assert.Equal(1 + WheelShape.RimCells, WheelCellsStanding);
        Assert.Equal((Water, FluidState.Source), FluidAt((_hub.X, _hub.Y - 1, _hub.Z)));
        Assert.Empty(_world.World.Drops);
        _world.World.Power.Update(PowerConfig.SweepSeconds, _world.Manager, authoritative: true);
        Assert.True(_world.World.Power.SpeedAt(_hub) > 0f);
    }

    [Fact]
    public void AnOldHubWithoutRoomDropsAsOneItemOnce()
    {
        _world.Set(_hub.X, _hub.Y, _hub.Z, Wheel.Id, 2);
        _world.Set(_hub.X, _hub.Y + 1, _hub.Z + 1, _world.Stone);
        for (var i = 0; i < 3; i++) Sweep();
        Assert.Equal(0, WheelCellsStanding);
        Assert.Equal(_world.Stone, _world.IdAt(_hub.X, _hub.Y + 1, _hub.Z + 1));
        Assert.Equal(1, _world.World.Drops.CountOf(Wheel.Id));
    }

    [Fact]
    public void AWheelARawWriterTookACellOfComesDownForOneAndARimWithoutAHubForNone()
    {
        Assert.True(Place());
        var rim = Disc.Last();
        _world.Set(rim.X, rim.Y, rim.Z, BlockType.Air);
        Sweep();
        Assert.Equal(0, WheelCellsStanding);
        Assert.Equal(1, _world.World.Drops.CountOf(Wheel.Id));

        Assert.True(Place());
        _world.Set(_hub.X, _hub.Y, _hub.Z, BlockType.Air);
        Sweep();
        Assert.Equal(0, WheelCellsStanding);
        Assert.Equal(1, _world.World.Drops.CountOf(Wheel.Id));
    }

    [Fact]
    public void ABlastThatReachesOneCellTakesTheWholeWheelForOne()
    {
        Assert.True(Place());
        var tnt = new TntManager(new Random(1));
        var drops = new DropManager();
        var id = ContentRegistry.RequireBlock("tnt").Id;
        // Beside the disc's near edge, so its far one is out of the blast's reach
        tnt.Spawn(new Vector3(_hub.X, _hub.Y, _hub.Z + TntManager.BlastRadius), id, 0f);
        tnt.Update(1e-4f, _world.Manager, drops, new FluidManager(), new FallingBlockManager());
        Assert.Equal(0, WheelCellsStanding);
        Assert.True(drops.Drops.CountOf(Wheel.Id) <= 1);
        Sweep();
        Assert.Empty(_world.World.Drops);
    }
}
