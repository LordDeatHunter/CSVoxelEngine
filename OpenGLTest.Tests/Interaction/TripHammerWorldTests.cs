using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation.Power;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The trip hammer (plans/TODO.md P-21) in a live world: standing on an anvil with blooms stacked on it and a recipe
/// picked, it lands the hits at its network's pace while the network turns and drops the forged result, and still it
/// lands none.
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

    [Fact]
    public void ItForgesWhatIsPickedOnTheAnvilUnderItOnlyWhileItsNetworkTurns()
    {
        var y = _world.Top + 1;
        _world.Load(8, y + 2, 6);
        var anvilCell = new Vector3(2, y, 2);
        _world.Set(2, y, 2, ContentRegistry.RequireBlock("anvil").Id);
        var world = _world.World;
        Assert.True(world.Interactions.TryTrackWorkStationAt(anvilCell, out _));
        var bloom = ContentRegistry.RequireItem("bloom").Id;
        for (var i = 0; i < 4; i++) Assert.True(world.Smithing.WorkStations.TryStack(anvilCell, bloom));
        var station = world.Smithing.WorkStations.StateAt(2, y, 2)!;
        var recipe = station.OfferedHere.First(r => r.CollectWithId == 0);
        Assert.True(world.Smithing.WorkStations.TrySelect(anvilCell, recipe.ResultId));

        // The hammer on the anvil, a shaft and a water wheel to the east, still until the water comes
        const byte alongX = 2;
        _world.Set(2, y + 1, 2, ContentRegistry.RequireBlock("trip_hammer").Id, alongX);
        _world.Set(3, y + 1, 2, ContentRegistry.RequireBlock("shaft").Id, alongX);
        _world.Set(4, y + 1, 2, ContentRegistry.RequireBlock("water_wheel").Id, alongX);
        var seconds = ContentRegistry.RequireBlock("trip_hammer").Power!.Seconds;
        void Run(float total)
        {
            for (var t = 0f; t < total; t += 0.1f)
            {
                world.Power.Update(0.1f, _world.Manager, authoritative: true);
                world.Smithing.WorkStations.Update(0.1f, _world.Manager, world.DropSpawner);
                world.Machines.Update(0.1f, _world.Manager, world.Power, world.DropSpawner, world.Chests, world.Pipes,
                    (_, _) => false);
            }
        }
        Run(seconds * (recipe.Hits + 2));
        Assert.Equal(0, station.Hits);

        _world.Set(4, y, 2, ContentRegistry.RequireBlock("water").Id, VoxelEngine.Simulation.Fluids.FluidState.Source);
        Run(seconds * (recipe.Hits + 4));
        Assert.Contains(world.Drops, d => d.BlockId == recipe.ResultId);
    }
}
