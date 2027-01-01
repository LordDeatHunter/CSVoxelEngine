using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Tests.Interaction;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Logistics;

/// <summary>Stations that throw their product out as they finish (plans/TODO.md P-20).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class StationOutputTests : IDisposable
{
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
    private ChestState ChestAt(int x, int z) => World.Stations.Chests.Open(_world.Manager, x, _y, z)!;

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
        World.Stations.Querns.Ensure(2, _y, 2);
        for (var turn = 0; turn < 200 && World.Stations.Querns.StateAt(2, _y, 2) is not { HasInput: true }; turn++)
            World.Stations.Pipes.Update(1f, _world.Manager, World.Stations.Chests, World.Stations.Machines, World.DropSpawner);
        Assert.True(World.Stations.Querns.StateAt(2, _y, 2)!.HasInput, "the quern never got its crushable");
        for (var turn = 0; turn < 200 && World.Stations.Querns.StateAt(2, _y, 2)!.HasInput; turn++)
        {
            World.Stations.Querns.StartSpin(2, _y, 2);
            World.Stations.Querns.Update(QuernManager.FullRotationSeconds, _world.Manager, World.DropSpawner, World.Stations.Power);
        }
        Assert.False(World.Stations.Querns.StateAt(2, _y, 2)!.HasInput, "the quern never crushed");
    }

    private void InsertCrushable() => Assert.True(World.Stations.Querns.TryInsert(2, _y, 2, Crush.InputId));

    [Fact]
    public void AQuernsCrushGoesThroughAPipeIntoTheChestAndNothingDrops()
    {
        StationPipeChest("quern");
        // The wrench offers the quern's output, and pulling there is what takes it
        Assert.Contains(StationPort.Product, StationPortCatalog.PortsOf(ContentRegistry.RequireBlock("quern").Id));
        World.Stations.Querns.Ensure(2, _y, 2);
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
        World.Stations.Querns.Ensure(2, _y, 2);
        InsertCrushable();
        GrindOnce();

        Assert.Equal(0, chest.CountOf(Crush.ResultId));
        Assert.Equal(Crush.ResultCount, World.Drops.CountOf(Crush.ResultId));
    }

    [Fact]
    public void AFreshToolOrGearPieceTakesAChestSlotOfItsOwnAsAnInstanceAndTheRestDrops()
    {
        StationPipeChest("anvil");
        var chest = ChestAt(4, 2);
        var tool = ItemRegistry.All.First(i => Inventory.IsInstanceKind(i.Id)).Id;
        World.Stations.StationOutput.ThrowOut((2, _y, 2), tool, chest.SlotCount + 1,
            (id, n) => World.DropSpawner.Spawn(id, new Vector3(2, _y + 1, 2), n));

        // A slot without an instance would hold a stack of tools, which a save refuses
        for (var i = 0; i < chest.SlotCount; i++)
        {
            Assert.Equal((tool, 1), (chest[i].Id, chest[i].Count));
            Assert.NotNull(chest[i].Instance);
        }
        Assert.Equal(1, World.Drops.CountOf(tool));
    }
}
