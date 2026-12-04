using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation.Fishing;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fishing;

/// <summary>
/// The cast lure's rules: it falls and rests on dry ground, floats at the top of water, burns in lava, and once one fish
/// has it no other can take it until it is freed.
/// </summary>
public sealed class FishingLureTests
{
    public FishingLureTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static void Run(FishingLure lure, ChunkManager chunks, float seconds)
    {
        for (var t = 0f; t < seconds; t += Dt) lure.Update(Dt, chunks);
    }

    private static Fish Cod(Vector3 at) =>
        (Fish)WildlifeSpecies.Create(EntityRegistry.Require(Fish.CodName), at, spawnIn: false);

    [Fact]
    public void ALureCastOverDryGroundFallsAndRestsOnIt()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var lure = new FishingLure(1, new Vector3(4.5f, 6f, 8.5f), new Vector3(3f, 2f, 0f), 0);

        Run(lure, chunks, 4f);

        Assert.False(lure.InWater);
        Assert.True(lure.Position.X > 4.5f, "the throw carried it nowhere");
        Assert.InRange(lure.Position.Y, 1f, 1.5f);
    }

    [Fact]
    public void ALureCastOntoWaterFloatsAtTheSurface()
    {
        const int waterCells = 4;
        var chunks = MobTestWorld.Pool(waterCells);
        var surface = waterCells + 1f;
        var lure = new FishingLure(1, new Vector3(8.5f, surface + 4f, 8.5f), Vector3.Zero, 0);

        Run(lure, chunks, 6f);

        Assert.True(lure.InWater);
        Assert.InRange(lure.Position.Y, surface - 0.5f, surface + 0.1f);
        Assert.True(lure.FloatSeconds > 0f);
    }

    [Fact]
    public void ALurePlungingIntoWaterBobsBackUpAtOnce()
    {
        const int waterCells = 6;
        var chunks = MobTestWorld.Pool(waterCells);
        var surface = waterCells + 1f;
        var lure = new FishingLure(1, new Vector3(8.5f, surface + 0.5f, 8.5f), new Vector3(0f, -10f, 0f), 0);

        Run(lure, chunks, 1f);

        Assert.True(lure.InWater);
        Assert.InRange(lure.Position.Y, surface - 0.5f, surface + 0.1f);
    }

    [Fact]
    public void ABittenLureRefusesASecondFishUntilItIsFreed()
    {
        var chunks = MobTestWorld.Pool(4);
        var lure = new FishingLure(1, new Vector3(8.5f, 5f, 8.5f), Vector3.Zero, 0);
        Run(lure, chunks, 2f);
        var first = Cod(new Vector3(8.5f, 3f, 8.5f));
        var second = Cod(new Vector3(9.5f, 3f, 8.5f));

        Assert.True(lure.TryBite(first));
        Assert.False(lure.TryBite(second));
        Assert.False(lure.TryBite(first));
        Assert.Same(first, lure.Biter);

        lure.ClearBite();
        Assert.True(lure.TryBite(second));
    }

    [Fact]
    public void ALureOutOfTheWaterTakesNoBite()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var lure = new FishingLure(1, new Vector3(8.5f, 1.2f, 8.5f), Vector3.Zero, 0);
        Run(lure, chunks, 0.5f);

        Assert.False(lure.TryBite(Cod(new Vector3(8.5f, 1.5f, 8.5f))));
        Assert.False(lure.IsBitten);
    }
}
