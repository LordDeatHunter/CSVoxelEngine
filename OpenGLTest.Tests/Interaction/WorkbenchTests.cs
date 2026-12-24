using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The workbench (plans/TODO.md P-2): a block two cells wide whose side half goes to the placing player's right, or
/// shifts the main half left when only that is free; breaking either half takes both and drops one; and a recipe that
/// names it as its station crafts only within reach of either half.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WorkbenchTests : IDisposable
{
    private SupportTestWorld? _world;

    public WorkbenchTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        _world?.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static BlockType Bench => ContentRegistry.RequireBlock("workbench");

    // Places the workbench on the floor at (x, z) looking along the given facing's normal; returns the aimed cell
    private (int X, int Y, int Z) PlaceLooking(int x, int z, int facing, out bool placed)
    {
        _world!.Player.Context.ViewDirection = Chunk.CubeFaces[facing].normal;
        placed = _world.Place(Bench.Id, new Vector3(x, _world.Top, z), Vector3.UnitY);
        return (x, _world.Top + 1, z);
    }

    private static Vector3 RightOf(Vector3 look) => new(-look.Z, 0f, look.X);

    [Fact]
    public void ItsSideHalfGoesToThePlacersRightWhateverWayTheyLook()
    {
        _world = new SupportTestWorld();
        _world.Load(8, _world.Top, 8);
        for (var facing = 0; facing < 4; facing++)
        {
            var (x, y, z) = PlaceLooking(2 + 4 * facing, 8, facing, out var placed);
            Assert.True(placed);
            var right = RightOf(Chunk.CubeFaces[facing].normal);
            var side = new Vector3(x, y, z) + right;
            Assert.Equal(Bench.Id, _world.IdAt(x, y, z));
            Assert.Equal(Bench.SideHalfId, _world.IdAt((int)side.X, y, (int)side.Z));
            Assert.Equal(_world.StateAt(x, y, z), _world.StateAt((int)side.X, y, (int)side.Z));
            Assert.Equal(Bench.Id, WholeBlock.IdAt(_world.Manager, (int)side.X, y, (int)side.Z, out _));
        }
    }

    [Fact]
    public void WithOnlyTheLeftFreeTheMainHalfMovesLeftAndWithNeitherNothingIsPlacedOrSpent()
    {
        _world = new SupportTestWorld();
        _world.Load(6, _world.Top, 6);
        // Looking north, the right is east (+X)
        _world.Set(5, _world.Top + 1, 6, _world.Stone);
        var (x, y, z) = PlaceLooking(4, 6, 0, out var placed);
        Assert.True(placed);
        Assert.Equal(Bench.SideHalfId, _world.IdAt(x, y, z));
        Assert.Equal(Bench.Id, _world.IdAt(x - 1, y, z));

        _world.Set(1, _world.Top + 1, 6, _world.Stone);
        _world.Set(3, _world.Top + 1, 6, _world.Stone);
        var held = _world.Player.Inventory.CountFor(Bench.Id);
        PlaceLooking(2, 6, 0, out placed);
        Assert.False(placed);
        Assert.Equal(BlockType.Air, _world.IdAt(2, _world.Top + 1, 6));
        Assert.Equal(held + 1, _world.Player.Inventory.CountFor(Bench.Id));
    }

    [Fact]
    public void BreakingEitherHalfTakesBothDownAndDropsOneWorkbench()
    {
        _world = new SupportTestWorld();
        _world.Load(6, _world.Top, 6);
        foreach (var sideFirst in new[] { true, false })
        {
            var (x, y, z) = PlaceLooking(sideFirst ? 2 : 6, 6, 0, out var placed);
            Assert.True(placed);
            var drops = _world.World.Drops.Count(d => d.BlockId == Bench.Id);
            var all = _world.World.Drops.Count;
            Assert.True(_world.Break(sideFirst ? x + 1 : x, y, z));
            Assert.Equal((BlockType.Air, BlockType.Air), (_world.IdAt(x, y, z), _world.IdAt(x + 1, y, z)));
            Assert.Equal(drops + 1, _world.World.Drops.Count(d => d.BlockId == Bench.Id));
            Assert.Equal(all + 1, _world.World.Drops.Count);
        }
    }

    [Fact]
    public void AStationRecipeCraftsOnlyWithinReachOfEitherHalf()
    {
        _world = new SupportTestWorld();
        _world.Load(6, _world.Top, 6);
        var (x, y, z) = PlaceLooking(4, 6, 0, out _);

        // Beside the side half it is in reach; far off it is not
        var near = _world.Player.Inventory.NearStations;
        CraftingStations.Refresh(near, _world.Manager, new Vector3(x + 1.5f, y + 1.6f, z + 2.5f));
        Assert.Contains((int)Bench.Id, near);
        CraftingStations.Refresh(near, _world.Manager,
            new Vector3(x + 0.5f + PlayerConfig.CraftingStationReachBlocks + 3f, y + 1.6f, z + 0.5f));
        Assert.DoesNotContain((int)Bench.Id, near);
        // From as far as a click opens the bench it crafts too
        CraftingStations.Refresh(near, _world.Manager, new Vector3(x + 0.5f, y + 0.5f, z + 1f + World.InteractionReach));
        Assert.Contains((int)Bench.Id, near);
        near.Clear();

        // A station recipe with every ingredient on hand: refused away from the bench, crafted beside it
        var recipe = ContentRegistry.CraftingRecipes.First(r => r.StationId == Bench.Id && !r.NeedsUpgrade
            && r.Ingredients.All(i => !i.IsTag));
        var inventory = _world.Player.Inventory;
        foreach (var ingredient in recipe.Ingredients)
            inventory.Add(ingredient.Id, ingredient.Count);
        Assert.False(inventory.CanCraft(recipe));
        Assert.False(inventory.TryCraft(recipe));
        CraftingStations.Refresh(near, _world.Manager, new Vector3(x + 0.5f, y + 1.6f, z + 2.5f));
        Assert.True(inventory.TryCraft(recipe));
    }
}
