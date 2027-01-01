using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Simulation.WorkStations;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>The potter's table in a live world.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PotteryWorldTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private readonly Vector3 _cell;

    public PotteryWorldTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        var (x, y, z) = (8, _world.Top + 1, 6);
        _world.Load(x, y, z + 3);
        _world.Set(x, y, z, Table.Id);
        _cell = new Vector3(x, y, z);
    }

    public void Dispose() => _world.Dispose();

    private static BlockType Table => BlockType.Types.Values.First(b => b.WorkStation is { Pool: true, BareHanded: true });

    private static WorkRecipe[] Recipes =>
        ContentRegistry.WorkRecipes.Where(r => r.Station == Table.WorkStation!.Recipes).ToArray();

    private WorkStationManager.State Pool =>
        _world.World.Stations.Smithing.WorkStations.StateAt((int)_cell.X, (int)_cell.Y, (int)_cell.Z)!;

    private static void EmptyHand(Inventory inventory)
    {
        for (var i = 0; i < Inventory.SlotCount; i++)
        {
            if (inventory.IdAt(i) != 0) continue;
            inventory.Select(i);
            Assert.Null(inventory.HeldItem);
            return;
        }
        Assert.Fail("no empty hotbar slot");
    }

    [Fact]
    public void RightClicksLoadThePoolReturnAPieceOpenTheListAndACrouchedEmptyHandTakesItBack()
    {
        var player = _world.Player;
        var inventory = player.Inventory;
        var recipe = Recipes.First();
        var material = recipe.InputId;
        var coal = ContentRegistry.RequireItem("coal").Id;
        Assert.True(inventory.Add(material, 2));
        Assert.True(inventory.Add(recipe.ResultId));
        Assert.True(inventory.Add(coal));
        var eye = player.Context.Eye;
        player.Aim(eye, Vector3.Normalize(_cell + new Vector3(0.5f, 0.85f, 0.5f) - eye));
        var interactions = _world.World.Interactions;
        bool Click() => interactions.TryWorkStationInteract(World.InteractionReach, player.Context);
        bool Hold(ushort id) => inventory.PickBlock(id) && inventory.HeldItem?.Id == id;

        // An empty hand opens the list on the bare table: it lists every piece whatever the pool holds
        EmptyHand(inventory);
        Assert.False(Click());
        Assert.True(interactions.TryOpenWorkList(World.InteractionReach, player.Context, out var listed));
        Assert.Equal(_cell, listed);

        // Each click with the material adds one to the pool
        Assert.True(Hold(material));
        Assert.True(Click());
        Assert.True(Click());
        Assert.Equal((material, 2), (Pool.InputId, Pool.InputCount));

        // A piece it makes goes back in at its cost and leaves the hand
        Assert.True(Hold(recipe.ResultId));
        Assert.True(Click());
        Assert.Equal(2 + recipe.InputCount, Pool.InputCount);
        Assert.Equal(0, inventory.CountFor(recipe.ResultId));

        // Anything else in hand is not the table's click
        Assert.True(Hold(coal));
        Assert.False(Click());
        Assert.Equal(2 + recipe.InputCount, Pool.InputCount);

        // A crouched empty hand takes the whole pool back, and opens no list
        EmptyHand(inventory);
        player.Context.RemoteSneaking = true;
        Assert.False(interactions.TryOpenWorkList(World.InteractionReach, player.Context, out _));
        Assert.True(_world.World.RightClick.TryUseSelected(World.InteractionReach, player.Context, out _));
        Assert.Equal(0, Pool.InputCount);
        Assert.Equal(2 + recipe.InputCount, inventory.CountFor(material));
    }
}
