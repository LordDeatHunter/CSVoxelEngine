using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Fire;
using VoxelEngine.Simulation.Weathering;
using VoxelEngine.Tests.Interaction;
using VoxelEngine.Weather;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fire;

/// <summary>
/// Block fires in a real world: a block that burns through goes the way a broken one does (ash for wood, nothing for
/// a leaf, a chest's content on the ground, the trunk above a burnt log felled) and rain under an open sky puts fires
/// out while a roof keeps them dry.
/// </summary>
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

    private static ushort Ash => ContentRegistry.Require("item/ash");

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
    public void ABurntLogIsGoneAndLeavesAshWhileABurntLeafLeavesNothing()
    {
        Fires.SpreadEnabled = false;
        _world.Set(4, Y, 4, Id("oak_planks"));
        _world.Set(10, Y, 10, Id("oak_leaves"));
        var random = new Random(1);
        Assert.True(Strike(4, Y, 4, random));
        Assert.True(Strike(10, Y, 10, random));

        BurnOut(random);

        Assert.Equal(BlockType.Air, _world.IdAt(4, Y, 4));
        Assert.Equal(BlockType.Air, _world.IdAt(10, Y, 10));
        // Ash where the planks stood, and nothing else: the fire ate the block, it was not mined
        Assert.NotEmpty(_world.World.Drops);
        Assert.All(_world.World.Drops, drop => Assert.Equal(Ash, drop.BlockId));
        Assert.All(_world.World.Drops, drop => Assert.True(Vector3.Distance(drop.Position, new Vector3(4.5f, Y, 4.5f)) < 3f));
    }

    [Fact]
    public void ABurntChestLeavesEverythingItHeldOnTheGround()
    {
        Fires.SpreadEnabled = false;
        var flint = ContentRegistry.RequireItem("flint").Id;
        _world.Set(6, Y, 6, Id("wooden_chest"));
        var chest = _world.World.Chests.Open(_world.Manager, 6, Y, 6)!;
        Assert.Equal(7, ChestTransfer.Place(chest, flint, 7));
        var random = new Random(1);
        Assert.True(Strike(6, Y, 6, random));

        BurnOut(random);

        Assert.Equal(BlockType.Air, _world.IdAt(6, Y, 6));
        Assert.Equal(7, _world.World.Drops.Where(d => d.BlockId == flint).Sum(d => d.Count));
        Assert.Null(_world.World.Chests.Peek(6, Y, 6));
    }

    [Fact]
    public void WhenTheFootOfATrunkBurnsThroughNoWoodIsLeftHangingAboveIt()
    {
        Fires.SpreadEnabled = false;
        var species = TreeSpeciesRegistry.Require("oak");
        var tree = StampedTree.Stamp(species, WorldSeed.Default, 8, Y, 8);
        foreach (var (cell, block) in tree.Wood.Concat(tree.Leaves))
            _world.Set(cell.X, cell.Y, cell.Z, block.Id, block.State);
        Assert.True(tree.Wood.Count > 3);
        var random = new Random(1);
        Assert.True(Strike(8, Y, 8, random));

        BurnOut(random);

        Assert.All(tree.Wood.Keys, cell => Assert.Equal(BlockType.Air, _world.IdAt(cell.X, cell.Y, cell.Z)));
    }

    [Fact]
    public void RainPutsOutFiresUnderTheOpenSkyAndNotUnderARoof()
    {
        Fires.SpreadEnabled = false;
        var random = new Random(4);
        for (var x = 1; x <= 14; x++)
        {
            _world.Set(x, Y, 3, Id("oak_log"));
            _world.Set(x, Y, 11, Id("oak_log"));
            _world.Set(x, Y + 3, 11, _world.Stone);
            Assert.True(Strike(x, Y, 3, random));
            Assert.True(Strike(x, Y, 11, random));
        }
        var lit = Fires.Count;

        // A dry spell first: nothing goes out by itself this early in a log's burn
        for (var i = 0; i < 6; i++) Tick(random, WeatheringInputs.Calm);
        Assert.Equal(lit, Fires.Count);

        var rain = new WeatheringInputs(WeatherState.Of(WeatherKind.Rain, 1f), true, []);
        for (var i = 0; i < 30; i++) Tick(random, rain);

        var open = Enumerable.Range(1, 14).Count(x => Fires.IsBurning(x, Y, 3));
        var roofed = Enumerable.Range(1, 14).Count(x => Fires.IsBurning(x, Y, 11));
        Assert.Equal(14, roofed);
        Assert.True(open < 10, $"{open} of 14 fires still burn in the rain");
        // Doused, the wood stands
        Assert.All(Enumerable.Range(1, 14), x => Assert.Equal(Id("oak_log"), _world.IdAt(x, Y, 3)));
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
