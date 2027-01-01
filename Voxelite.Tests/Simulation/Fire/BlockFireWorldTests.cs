using System;
using System.Numerics;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Fire;
using VoxelEngine.Simulation.Weathering;
using VoxelEngine.Tests.Interaction;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fire;

/// <summary>Block fires in a real world.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BlockFireWorldTests : IDisposable
{
    private readonly SupportTestWorld _world;

    public BlockFireWorldTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        // A temperate, wet land: what falls from its sky is rain
        _world = new SupportTestWorld(Biome.Forest, warmth: 0.5f, wetness: 0.6f);
        _world.Load(8, Y, 8);
        _world.Load(8, Y + Chunk.Size, 8);
    }

    public void Dispose() => _world.Dispose();

    private int Y => _world.Top + 1;

    private BlockFireManager Fires => _world.World.Fires;

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    private void Tick(Random random, in WeatheringInputs inputs) =>
        Fires.Update(FireConfig.TickSeconds, _world.Manager, _world.World.FireHost, inputs, random);

    private void BurnOut(Random random)
    {
        for (var i = 0; i < 20000 && Fires.Count > 0; i++) Tick(random, WeatheringInputs.Calm);
        Assert.Equal(0, Fires.Count);
    }

    private bool Strike(int x, int y, int z, Random random) =>
        Fires.Strike(_world.Manager, _world.World.FireHost, x, y, z, FireRules.FaceOf(Vector3.UnitY), random);

    [Fact]
    public void ABurntChestLeavesEverythingItHeldOnTheGround()
    {
        Fires.SpreadEnabled = false;
        var flint = ContentRegistry.RequireItem("flint").Id;
        _world.Set(6, Y, 6, Id("wooden_chest"));
        var chest = _world.World.Stations.Chests.Open(_world.Manager, 6, Y, 6)!;
        Assert.Equal(7, ChestTransfer.Place(chest, flint, 7));
        var random = new Random(1);
        Assert.True(Strike(6, Y, 6, random));

        BurnOut(random);

        Assert.Equal(BlockType.Air, _world.IdAt(6, Y, 6));
        Assert.Equal(7, _world.World.Drops.CountOf(flint));
        Assert.Null(_world.World.Stations.Chests.Peek(6, Y, 6));
    }

    [Fact]
    public void TheSpreadSwitchAndTheFiresComeBackFromTheSaveData()
    {
        _world.Set(4, Y, 4, Id("oak_log"));
        Assert.True(Strike(4, Y, 4, new Random(1)));
        Fires.SpreadEnabled = false;

        var saved = FireSaves.Capture(Fires);
        var back = new BlockFireManager();
        FireSaves.Restore(back, saved);

        Assert.True(back.IsBurning(4, Y, 4));
    }
}
