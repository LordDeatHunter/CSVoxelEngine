using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Simulation.WorkStations;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The trip hammer (plans/TODO.md P-21) in a live world: standing on an anvil with blooms stacked on it and a recipe
/// picked, it lands the hits at its network's pace while the network turns and drops the forged result, and still it
/// lands none. A stack with one work (an ingot only a plate is hammered from) needs no pick at all, and a metal with
/// several keeps making the plate picked once, one stack after the other.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TripHammerWorldTests : IDisposable
{
    private readonly SupportTestWorld _world;

    public TripHammerWorldTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
    }

    public void Dispose() => _world.Dispose();

    private static readonly Vector3 AnvilCell = new(2, 0, 2);

    private int Y => _world.Top + 1;

    private Vector3 Anvil => AnvilCell + Y * Vector3.UnitY;

    private static float Seconds => ContentRegistry.RequireBlock("trip_hammer").Power!.Seconds;

    private static IEnumerable<WorkRecipe> Forge =>
        ContentRegistry.WorkRecipes.Where(r => r.Station == ContentRegistry.RequireBlock("anvil").WorkStation!.Recipes);

    private static bool IsPlate(WorkRecipe recipe) => ContentRegistry.IsInTag("metal_plates", recipe.ResultId) && recipe.ExtraId == 0;

    // An anvil holding `count` of `input`, the hammer on it, a shaft and a water wheel to the east: still until Flood
    private WorkStationManager.State Build(ushort input, int count)
    {
        var y = Y;
        _world.Load(8, y + 2, 6);
        _world.Set(2, y, 2, ContentRegistry.RequireBlock("anvil").Id);
        Assert.True(_world.World.Interactions.TryTrackWorkStationAt(Anvil, out _));
        Stack(input, count);
        const byte alongX = 2;
        _world.Set(2, y + 1, 2, ContentRegistry.RequireBlock("trip_hammer").Id, alongX);
        _world.Set(3, y + 1, 2, ContentRegistry.RequireBlock("shaft").Id, alongX);
        _world.Set(4, y + 1, 2, ContentRegistry.RequireBlock("water_wheel").Id, alongX);
        return _world.World.Smithing.WorkStations.StateAt(2, y, 2)!;
    }

    private void Stack(ushort input, int count)
    {
        for (var i = 0; i < count; i++) Assert.True(_world.World.Smithing.WorkStations.TryStack(Anvil, input));
    }

    private void Flood() =>
        _world.Set(4, Y, 2, ContentRegistry.RequireBlock("water").Id, VoxelEngine.Simulation.Fluids.FluidState.Source);

    private void Run(float total)
    {
        var world = _world.World;
        for (var t = 0f; t < total; t += 0.1f)
        {
            world.Power.Update(0.1f, _world.Manager, authoritative: true);
            world.Smithing.WorkStations.Update(0.1f, _world.Manager, world.DropSpawner);
            world.Machines.Update(0.1f, _world.Manager, world.Power, world.DropSpawner, world.Chests, world.Pipes,
                (_, _) => false);
        }
    }

    private int Dropped(ushort id) => _world.World.Drops.Where(d => d.BlockId == id).Sum(d => d.Count);

    [Fact]
    public void ItForgesWhatIsPickedOnTheAnvilUnderItOnlyWhileItsNetworkTurns()
    {
        var station = Build(ContentRegistry.RequireItem("bloom").Id, 4);
        var recipe = station.OfferedHere.First(r => r.CollectWithId == 0);
        Assert.True(_world.World.Smithing.WorkStations.TrySelect(Anvil, recipe.ResultId));

        Run(Seconds * (recipe.Hits + 2));
        Assert.Equal(0, station.Hits);

        Flood();
        Run(Seconds * (recipe.Hits + 4));
        Assert.Contains(_world.World.Drops, d => d.BlockId == recipe.ResultId);
    }

    [Fact]
    public void AStackOnlyAPlateIsHammeredFromBecomesPlatesWithNothingPicked()
    {
        // A metal whose one work on the anvil is its plate
        var recipe = Forge.First(r => IsPlate(r) && Forge.Count(o => o.InputId == r.InputId) == 1);
        var station = Build(recipe.InputId, recipe.InputCount);
        Flood();
        Run(Seconds * (recipe.Hits + 2));
        Assert.Equal(0, station.InputCount);
        Assert.Equal(recipe.ResultCount, Dropped(recipe.ResultId));
    }

    [Fact]
    public void APlatePickedOnceIsMadeAgainFromTheNextStackOfAMetalWithOtherWork()
    {
        var recipe = Forge.First(r => IsPlate(r) && r.ByproductId == 0 && Forge.Any(o => o.InputId == r.InputId && o.ResultId != r.ResultId));
        var station = Build(recipe.InputId, recipe.InputCount);
        Assert.True(_world.World.Smithing.WorkStations.TrySelect(Anvil, recipe.ResultId));
        Flood();
        Run(Seconds * (recipe.Hits + 2));
        Assert.Equal(0, station.InputCount);

        // What a pipe or a hand stacks next is worked into the same plate, never the metal's other work
        Stack(recipe.InputId, recipe.InputCount);
        Run(Seconds * (recipe.Hits + 2));
        Assert.Equal(0, station.InputCount);
        Assert.Equal(recipe.ResultCount * 2, Dropped(recipe.ResultId));
    }
}
