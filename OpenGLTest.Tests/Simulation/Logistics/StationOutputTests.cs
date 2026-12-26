using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using VoxelEngine.Simulation.WorkStations;
using VoxelEngine.Tests.Interaction;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Logistics;

/// <summary>
/// Stations that throw their product out as they finish (plans/TODO.md P-20): a quern's crush and an anvil's finished
/// work, by hand or under a trip hammer, go into an item pipe against the station and on into a chest, with nothing left
/// on the ground; what no pipe takes (a full chest, a pipe that only feeds the station, a cut or disabled side) drops as before; and a side that pulls from the station is served before any other.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class StationOutputTests : IDisposable
{
    private const int West = 2;
    private const int East = 3;

    private readonly SupportTestWorld _world;
    private readonly int _y;

    public StationOutputTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _y = _world.Top + 1;
        _world.Load(8, _y + 2, 6);
    }

    public void Dispose() => _world.Dispose();

    private static ushort Pipe => ContentRegistry.RequireBlock("item_pipe").Id;
    private static ushort Chest => ContentRegistry.RequireBlock("wooden_chest").Id;
    private World World => _world.World;
    private ChestState ChestAt(int x, int z) => World.Chests.Open(_world.Manager, x, _y, z)!;

    // The station at x 2, a pipe at x 3 and a chest at x 4, all at z 2
    private void StationPipeChest(string station)
    {
        _world.Set(2, _y, 2, ContentRegistry.RequireBlock(station).Id);
        _world.Set(3, _y, 2, Pipe);
        _world.Set(4, _y, 2, Chest);
    }

    private static CrushRecipe Crush => ContentRegistry.CrushRecipes.First(r => r.ResultCount > 0);

    // Turns the quern at x 2 until its crushable is gone (each rotation rolls), feeding it through the pipes first
    private void GrindOnce()
    {
        World.Querns.Ensure(2, _y, 2);
        for (var turn = 0; turn < 200 && World.Querns.StateAt(2, _y, 2) is not { HasInput: true }; turn++)
            World.Pipes.Update(1f, _world.Manager, World.Chests, World.Machines, World.DropSpawner);
        Assert.True(World.Querns.StateAt(2, _y, 2)!.HasInput, "the quern never got its crushable");
        for (var turn = 0; turn < 200 && World.Querns.StateAt(2, _y, 2)!.HasInput; turn++)
        {
            World.Querns.StartSpin(2, _y, 2);
            World.Querns.Update(QuernManager.FullRotationSeconds, _world.Manager, World.DropSpawner, World.Power);
        }
        Assert.False(World.Querns.StateAt(2, _y, 2)!.HasInput, "the quern never crushed");
    }

    private void InsertCrushable() => Assert.True(World.Querns.TryInsert(2, _y, 2, Crush.InputId));

    [Fact]
    public void AQuernsCrushGoesThroughAPipeIntoTheChestAndNothingDrops()
    {
        StationPipeChest("quern");
        // The wrench offers the quern's output, and pulling there is what takes it
        Assert.Contains(StationPort.Product, StationPortCatalog.PortsOf(ContentRegistry.RequireBlock("quern").Id));
        World.Querns.Ensure(2, _y, 2);
        InsertCrushable();
        GrindOnce();

        foreach (var (id, count) in Crush.Outputs)
            Assert.Equal(count, ChestAt(4, 2).CountOf(id));
        Assert.Empty(World.Drops);
    }

    [Fact]
    public void AFullChestLeavesTheCrushToDropOnTheQuern()
    {
        StationPipeChest("quern");
        var chest = ChestAt(4, 2);
        var filler = _world.Stone;
        while (ChestTransfer.Place(chest, filler, 999) > 0) { }
        World.Querns.Ensure(2, _y, 2);
        InsertCrushable();
        GrindOnce();

        Assert.Equal(0, chest.CountOf(Crush.ResultId));
        Assert.Equal(Crush.ResultCount, World.Drops.CountOf(Crush.ResultId));
    }

    [Fact]
    public void APipeThatOnlyFeedsTheQuernLeavesTheCrushToDropAndOutOfTheFeedingChest()
    {
        StationPipeChest("quern");
        // The chest's side pulls (it feeds the quern); the quern's side delivers, as an unconfigured one does
        World.Pipes.Ports.Set((3, _y, 2), East, SideRole.Input);
        Assert.Equal(1, ChestTransfer.Place(ChestAt(4, 2), Crush.InputId, 1));
        GrindOnce();

        Assert.Equal(0, ChestAt(4, 2).CountOf(Crush.ResultId));
        Assert.Equal(Crush.ResultCount, World.Drops.CountOf(Crush.ResultId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACutOrDisabledSideLeavesTheCrushToDrop(bool cut)
    {
        StationPipeChest("quern");
        if (cut) _world.Set(3, _y, 2, Pipe, PipeShape.WithOff(0, West, true));
        else World.Pipes.Ports.Set((3, _y, 2), West, SideRole.Disabled);
        World.Querns.Ensure(2, _y, 2);
        InsertCrushable();
        GrindOnce();

        Assert.Equal(0, ChestAt(4, 2).CountOf(Crush.ResultId));
        Assert.Equal(Crush.ResultCount, World.Drops.CountOf(Crush.ResultId));
    }

    [Fact]
    public void APipeThatPullsFromTheQuernIsServedBeforeAnyOther()
    {
        // West of the quern a plain pipe into a chest; east of it a pipe whose quern side pulls, into another chest
        _world.Set(3, _y, 2, ContentRegistry.RequireBlock("quern").Id);
        _world.Set(2, _y, 2, Pipe);
        _world.Set(1, _y, 2, Chest);
        _world.Set(4, _y, 2, Pipe);
        _world.Set(5, _y, 2, Chest);
        var quern = ContentRegistry.RequireBlock("quern").Id;
        var product = StationPortCatalog.PortsOf(quern).ToList().IndexOf(StationPort.Product);
        World.Pipes.Ports.Set((4, _y, 2), West, SideRole.Input, product);

        World.StationOutput.ThrowOut((3, _y, 2), Crush.ResultId, 3, (id, n) => World.DropSpawner.Spawn(id, Vector3.Zero, n));

        Assert.Equal(3, ChestAt(5, 2).CountOf(Crush.ResultId));
        Assert.Equal(0, ChestAt(1, 2).CountOf(Crush.ResultId));
        Assert.Empty(World.Drops);
    }

    [Fact]
    public void AFreshToolOrGearPieceTakesAChestSlotOfItsOwnAsAnInstanceAndTheRestDrops()
    {
        StationPipeChest("anvil");
        var chest = ChestAt(4, 2);
        var tool = ItemRegistry.All.First(i => Inventory.IsInstanceKind(i.Id)).Id;
        World.StationOutput.ThrowOut((2, _y, 2), tool, chest.SlotCount + 1,
            (id, n) => World.DropSpawner.Spawn(id, new Vector3(2, _y + 1, 2), n));

        // A slot without an instance would hold a stack of tools, which a save refuses
        for (var i = 0; i < chest.SlotCount; i++)
        {
            Assert.Equal((tool, 1), (chest[i].Id, chest[i].Count));
            Assert.NotNull(chest[i].Instance);
        }
        Assert.Equal(1, World.Drops.CountOf(tool));
    }

    // A forge recipe with a byproduct that drops when done (no collect item), for a piece of gear or something that
    // stacks, its input stacked on the anvil at x 2 and picked
    private WorkRecipe StackAnvil(bool gear = false)
    {
        var anvil = ContentRegistry.RequireBlock("anvil");
        var cell = new Vector3(2, _y, 2);
        Assert.True(World.Interactions.TryTrackWorkStationAt(cell, out _));
        var recipe = ContentRegistry.WorkRecipes.First(r => r.Station == anvil.WorkStation!.Recipes && r.ByproductId != 0
                                                            && r.CollectWithId == 0 && r.ExtraId == 0
                                                            && Inventory.IsInstanceKind(r.ResultId) == gear);
        for (var i = 0; i < recipe.InputCount; i++)
            Assert.True(World.Smithing.WorkStations.TryStack(cell, recipe.InputId));
        Assert.True(World.Smithing.Select(cell, recipe.ResultId));
        return recipe;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAnvilsFinishedWorkByHandGoesThroughAPipeIntoTheChestAndNothingDrops(bool gear)
    {
        StationPipeChest("anvil");
        var recipe = StackAnvil(gear);
        var cell = new Vector3(2, _y, 2);
        for (var hit = 1; hit < recipe.Hits; hit++)
            Assert.Equal(WorkHitKind.Struck, World.WorkStationHitFor(cell, 0f, 0f).Kind);
        Assert.Equal(WorkHitKind.Finished, World.WorkStationHitFor(cell, 0f, 0f).Kind);

        var chest = ChestAt(4, 2);
        // A piece of gear lies there as an instance, which CountOf (stackables only) passes over
        Assert.Equal(recipe.ResultCount, Enumerable.Range(0, chest.SlotCount).Where(s => chest[s].Id == recipe.ResultId)
            .Sum(s => chest[s].Count));
        Assert.Equal(recipe.ByproductCount, chest.CountOf(recipe.ByproductId));
        Assert.Empty(World.Drops);
    }

    [Fact]
    public void ATripHammersFinishedWorkGoesThroughAPipeIntoTheChestAndNothingDrops()
    {
        // The anvil at x 2 with its pipe south (z 3) into a chest (z 4); the hammer on it, a shaft and a water wheel east
        _world.Set(2, _y, 2, ContentRegistry.RequireBlock("anvil").Id);
        _world.Set(2, _y, 3, Pipe);
        _world.Set(2, _y, 4, Chest);
        var recipe = StackAnvil();
        const byte alongX = 2;
        _world.Set(2, _y + 1, 2, ContentRegistry.RequireBlock("trip_hammer").Id, alongX);
        _world.Set(3, _y + 1, 2, ContentRegistry.RequireBlock("shaft").Id, alongX);
        _world.Set(4, _y + 1, 2, ContentRegistry.RequireBlock("water_wheel").Id, alongX);
        _world.Set(4, _y, 2, ContentRegistry.RequireBlock("water").Id, VoxelEngine.Simulation.Fluids.FluidState.Source);

        var station = World.Smithing.WorkStations.StateAt(2, _y, 2)!;
        var seconds = ContentRegistry.RequireBlock("trip_hammer").Power!.Seconds;
        var chest = ChestAt(2, 4);
        for (var t = 0f; t < seconds * (recipe.Hits + 4) && chest.CountOf(recipe.ByproductId) == 0; t += 0.1f)
        {
            World.Power.Update(0.1f, _world.Manager, authoritative: true);
            World.Smithing.WorkStations.Update(0.1f, _world.Manager, World.DropSpawner);
            World.Machines.Update(0.1f, _world.Manager, World.Power, World.DropSpawner, World.Chests, World.Pipes,
                (_, _) => false);
        }

        Assert.Equal(recipe.ByproductCount, chest.CountOf(recipe.ByproductId));
        Assert.Equal(recipe.ResultCount, chest.CountOf(recipe.ResultId));
        Assert.Empty(World.Drops);
        Assert.Equal(0, station.InputCount);
    }
}
