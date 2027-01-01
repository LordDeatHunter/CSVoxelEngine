using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using VoxelEngine.Tests.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// The spinning wheel and the loom (<see cref="QuernManager"/>) neither lose nor double an item, however they are worked:
/// by a player's right-clicks, by a shaft and through item pipes; what is in them survives a save and a break.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SpinningAndWeavingTests : IDisposable
{
    private const int West = 2;
    private const int East = 3;

    private readonly SupportTestWorld _world;
    private readonly int _y;

    public SpinningAndWeavingTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _y = _world.Top + 1;
        _world.Load(8, _y + 2, 6);
    }

    public void Dispose() => _world.Dispose();

    private World World => _world.World;
    private QuernManager Stations => World.Stations.Querns;

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;
    private static CrushRecipe RecipeOf(string station) =>
        ContentRegistry.HandStationRecipes(ContentRegistry.RequireBlock(station).HandStation!.Value).First();

    private void Turn() => Stations.Update(QuernManager.FullRotationSeconds, _world.Manager, World.DropSpawner, World.Stations.Power);

    [Theory]
    [InlineData("spinning_wheel")]
    [InlineData("loom")]
    public void ClicksPutInOneUnitAndGiveItsProductAndABreakOrASaveKeepsWhatIsInIt(string station)
    {
        var recipe = RecipeOf(station);
        var needed = recipe.Ingredients[0].Count;
        var player = _world.Player;
        _world.Set(8, _y, 6, Block(station));
        player.Inventory.Add(recipe.InputId, needed * 2 + 1);
        Assert.True(player.Inventory.PickBlock(recipe.InputId));
        void Click()
        {
            player.Aim(player.Context.Eye, Vector3.Normalize(new Vector3(8.5f, _y + 0.05f, 6.5f) - player.Context.Eye));
            Assert.True(World.RightClick.TryUseSelected(World.InteractionReach, player.Context, out _));
        }

        // One click loads the unit and no more; every further one turns it, the last turn giving the product once
        Click();
        Assert.Equal(needed + 1, player.Inventory.CountFor(recipe.InputId));
        for (var turn = 0; turn < recipe.Turns; turn++)
        {
            Assert.Empty(World.Drops);
            Click();
            Turn();
        }
        Assert.Equal(recipe.ResultCount, World.Drops.CountOf(recipe.ResultId));
        Assert.False(Stations.StateAt(8, _y, 6)!.HasInput);

        // Half worked, saved and loaded, then broken: all of the material comes back
        Click();
        Click();
        Turn();
        var loaded = new QuernManager();
        Assert.Equal(0, loaded.Restore(Stations.Capture()));
        var (before, after) = (Stations.StateAt(8, _y, 6)!, loaded.StateAt(8, _y, 6)!);
        Assert.Equal((before.Kind, before.InputId, before.Count, before.Turns), (after.Kind, after.InputId, after.Count, after.Turns));
        Assert.True(_world.Break(8, _y, 6));
        Assert.Equal(needed, World.Drops.CountOf(recipe.InputId));
        Assert.Equal(1, player.Inventory.CountFor(recipe.InputId));
    }

    [Fact]
    public void AShaftWorksALoomByItselfAndALoomShortOfYarnKeepsWhatItHas()
    {
        var recipe = RecipeOf("loom");
        _world.Set(2, _y, 2, Block("loom"));
        const byte alongX = 2;
        _world.Set(3, _y, 2, Block("hand_crank"), alongX);
        Stations.Ensure(2, _y, 2, HandStationKind.Weave);
        void Drive(int turns)
        {
            for (var i = 0; i < turns; i++)
            {
                World.Stations.Power.Crank(_world.Manager, (3, _y, 2));
                World.Stations.Power.Update(0.05f, _world.Manager, authoritative: true);
                Turn();
            }
        }
        World.Stations.Power.Update(PowerConfig.SweepSeconds, _world.Manager, authoritative: true);

        for (var i = 1; i < recipe.Ingredients[0].Count; i++) Assert.True(Stations.TryInsert(2, _y, 2, recipe.InputId));
        Drive(recipe.Turns * 2);
        Assert.Empty(World.Drops);
        Assert.Equal(recipe.Ingredients[0].Count - 1, Stations.StateAt(2, _y, 2)!.Count);

        Assert.True(Stations.TryInsert(2, _y, 2, recipe.InputId));
        Assert.False(Stations.TryInsert(2, _y, 2, recipe.InputId));
        Drive(recipe.Turns * 4);
        Assert.Equal(recipe.ResultCount, World.Drops.CountOf(recipe.ResultId));
        Assert.Single(World.Drops);
    }

    [Theory]
    [InlineData("spinning_wheel")]
    [InlineData("loom")]
    public void PipesFeedAStationNobodyTouchedAndCarryItsProductAway(string station)
    {
        const int units = 2;
        var recipe = RecipeOf(station);
        ushort pipe = Block("item_pipe"), chest = Block("wooden_chest");
        // A chest whose side pulls feeds the station from the east, and a pipe takes the product to a chest in the west
        _world.Set(3, _y, 2, Block(station));
        _world.Set(4, _y, 2, pipe);
        _world.Set(5, _y, 2, chest);
        _world.Set(2, _y, 2, pipe);
        _world.Set(1, _y, 2, chest);
        World.Stations.Pipes.Ports.Set((4, _y, 2), East, SideRole.Input);
        ChestState ChestAt(int x) => World.Stations.Chests.Open(_world.Manager, x, _y, 2)!;
        var given = recipe.Ingredients[0].Count * units + 1;
        Assert.Equal(given, ChestTransfer.Place(ChestAt(5), recipe.InputId, given));

        for (var i = 0; i < 200; i++)
        {
            World.Stations.Pipes.Update(1f, _world.Manager, World.Stations.Chests, World.Stations.Machines, World.DropSpawner);
            Stations.StartSpin(3, _y, 2);
            Turn();
        }

        Assert.Equal(recipe.ResultCount * units, ChestAt(1).CountOf(recipe.ResultId) + ChestAt(5).CountOf(recipe.ResultId));
        Assert.Equal(1, ChestAt(5).CountOf(recipe.InputId) + Stations.StateAt(3, _y, 2)!.Count);
        Assert.Empty(World.Drops);
    }

    [Fact]
    public void AChestAWheelALoomAndAChestOnPipesAndShaftsMakeClothByThemselvesAndLoseNoYarn()
    {
        // The loom takes no yarn while it weaves, so what the wheel spins meanwhile has to wait for it
        const int cloth = 3;
        const byte alongZ = 0;
        var weave = RecipeOf("loom");
        var spin = ContentRegistry.HandStationRecipes(HandStationKind.Spin).First(r => r.ResultId == weave.InputId);
        ushort pipe = Block("item_pipe"), chest = Block("wooden_chest"), crank = Block("hand_crank");
        ushort[] line = [chest, pipe, Block("spinning_wheel"), pipe, Block("loom"), pipe, chest];
        for (var i = 0; i < line.Length; i++) _world.Set(1 + i, _y, 2, line[i]);
        _world.Set(3, _y, 3, crank, alongZ);
        _world.Set(5, _y, 3, crank, alongZ);
        World.Stations.Pipes.Ports.Set((2, _y, 2), West, SideRole.Input);
        ChestState ChestAt(int x) => World.Stations.Chests.Open(_world.Manager, x, _y, 2)!;
        var fiber = cloth * weave.Ingredients[0].Count * spin.Ingredients[0].Count / spin.ResultCount;
        Assert.Equal(fiber, ChestTransfer.Place(ChestAt(1), spin.InputId, fiber));
        World.Stations.Power.Update(PowerConfig.SweepSeconds, _world.Manager, authoritative: true);

        for (var i = 0; i < 100; i++)
        {
            World.Stations.Pipes.Update(PipeConfig.TransferSeconds, _world.Manager, World.Stations.Chests, World.Stations.Machines, World.DropSpawner);
            World.Stations.Power.Crank(_world.Manager, (3, _y, 3));
            World.Stations.Power.Crank(_world.Manager, (5, _y, 3));
            World.Stations.Power.Update(0.05f, _world.Manager, authoritative: true);
            Turn();
        }

        Assert.Empty(World.Drops);
        Assert.Equal(cloth * weave.ResultCount, ChestAt(7).CountOf(weave.ResultId));
        Assert.Equal(0, ChestAt(1).CountOf(spin.InputId));
    }
}
