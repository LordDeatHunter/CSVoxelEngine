using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Farming;
using VoxelEngine.Tests.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Farming;

/// <summary>
/// Farming through the authoritative world's own right-click and scythe paths (<see cref="TillItem"/>,
/// <see cref="PlantCropItem"/>, <see cref="CropHarvest"/>, <see cref="Interaction.Players.PlayerActions.ReapFor"/>), acted by a server player as a
/// replayed intent would be: a hoe tills only a block whose top is open, clearing the tall grass on it; seeds plant only
/// on farmland; a right-click on a ripe crop yields its harvest and resets it, leaving the block, and leaves an unripe one
/// alone; a scythe picks the ripe crops in its sweep without breaking any; a crop pops when its farmland goes; picking a
/// cotton plant leaves it in its picked stage; planted cotton grows, is picked and grows back on the same plant.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class FarmingTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private const int X = 8, Z = 8;
    private readonly int _ground;

    public FarmingTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _ground = _world.Top;
        _world.Load(X, _ground, Z);
    }

    public void Dispose()
    {
        _world.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;
    private static ushort Item(string name) => ContentRegistry.RequireItem(name).Id;

    private static ushort Farmland => Block("farmland");
    private static ushort Wheat => Block("wheat_crop");
    private static byte Ripe => BlockType.ById[Wheat]!.Harvest!.Ripe;

    private void Hold(ushort id, int count = 1)
    {
        Assert.True(_world.Player.Inventory.Add(id, count));
        Assert.True(_world.Player.Inventory.PickBlock(id));
    }

    // Right-clicks for the player, aimed at the top of the cell (x, y, z)
    private bool RightClickAt(int x, int y, int z)
    {
        var player = _world.Player;
        var target = new Vector3(x + 0.5f, y + 0.6f, z + 0.5f);
        player.Aim(player.Context.Eye, Vector3.Normalize(target - player.Context.Eye));
        return _world.World.RightClick.TryUseSelected(World.InteractionReach, player.Context, out _);
    }

    private int DropsOf(ushort id) => _world.World.Drops.CountOf(id);

    [Fact]
    public void AHoeTillsDirtWithAnOpenTopAndNotACoveredOne()
    {
        _world.Set(X, _ground, Z, Block("dirt"));
        _world.Set(X + 1, _ground, Z, Block("grass"));
        _world.Set(X + 1, _ground + 1, Z, Block("stone"));
        Hold(Item("primitive_hoe"));

        Assert.True(RightClickAt(X, _ground, Z));
        Assert.Equal(Farmland, _world.IdAt(X, _ground, Z));

        Assert.False(RightClickAt(X + 1, _ground, Z));
        Assert.Equal(Block("grass"), _world.IdAt(X + 1, _ground, Z));
    }

    [Fact]
    public void AHoeClearsTheTallGrassOnTheGrassItTills()
    {
        _world.Set(X, _ground, Z, Block("grass"));
        _world.Set(X, _ground + 1, Z, Block("tall_grass"));
        Hold(Item("iron_hoe"));

        // Aimed at the plant itself: the hoe works the turf under it
        Assert.True(RightClickAt(X, _ground + 1, Z));

        Assert.Equal(Farmland, _world.IdAt(X, _ground, Z));
        Assert.Equal(0, _world.IdAt(X, _ground + 1, Z));
    }

    [Fact]
    public void SeedsPlantOnlyOnFarmland()
    {
        var seeds = Item("wheat_seeds");
        _world.Set(X, _ground, Z, Block("dirt"));
        _world.Set(X + 1, _ground, Z, Farmland);
        Hold(seeds, 2);

        Assert.False(RightClickAt(X, _ground, Z));
        Assert.Equal(0, _world.IdAt(X, _ground + 1, Z));
        Assert.Equal(2, _world.Player.Inventory.CountFor(seeds));

        Assert.True(RightClickAt(X + 1, _ground, Z));
        Assert.Equal(Wheat, _world.IdAt(X + 1, _ground + 1, Z));
        Assert.Equal(BlockType.ById[Wheat]!.Harvest!.Reset, _world.StateAt(X + 1, _ground + 1, Z));
        Assert.Equal(1, _world.Player.Inventory.CountFor(seeds));
    }

    [Fact]
    public void AshGrowsAnUnripeCropTowardRipeNeverPastItAndSpendsOnePerUse()
    {
        _world.Set(X, _ground, Z, Farmland);
        _world.Set(X, _ground + 1, Z, Wheat, BlockType.ById[Wheat]!.Harvest!.Reset);
        var ash = Item("ash");
        Hold(ash, 20);
        var ripe = Ripe;

        byte last = _world.StateAt(X, _ground + 1, Z);
        var uses = 0;
        while (last != ripe)
        {
            Assert.True(RightClickAt(X, _ground + 1, Z), "ash was refused on an unripe crop");
            uses++;
            var now = _world.StateAt(X, _ground + 1, Z);
            Assert.True(now > last && now <= ripe);
            last = now;
            Assert.Equal(20 - uses, _world.Player.Inventory.CountFor(ash));
            Assert.True(uses < 20);
        }

        // Ripe, the click harvests instead (the harvest comes first in the chain) and the stack keeps its ash
        Assert.True(RightClickAt(X, _ground + 1, Z));
        Assert.Equal(BlockType.ById[Wheat]!.Harvest!.Reset, _world.StateAt(X, _ground + 1, Z));
        Assert.Equal(20 - uses, _world.Player.Inventory.CountFor(ash));
    }

    [Fact]
    public void AshAimedAtTheSoilUnderAnUnripeCropGrowsTheCrop()
    {
        _world.Set(X, _ground, Z, Farmland);
        var reset = BlockType.ById[Wheat]!.Harvest!.Reset;
        _world.Set(X, _ground + 1, Z, Wheat, reset);
        Hold(Item("ash"));

        Assert.True(RightClickAt(X, _ground, Z));
        Assert.True(_world.StateAt(X, _ground + 1, Z) > reset);
    }

    [Fact]
    public void AshOnAPickedCottonPlantRipensItAgain()
    {
        var cotton = ContentRegistry.RequireBlock("cotton_plant");
        _world.Set(X, _ground, Z, Block("dirt"));
        _world.Set(X, _ground + 1, Z, cotton.Id, cotton.Harvest!.Reset);
        Hold(Item("ash"));

        Assert.True(RightClickAt(X, _ground + 1, Z));
        Assert.True(cotton.Harvest.IsRipe(_world.StateAt(X, _ground + 1, Z)));
    }
    [Fact]
    public void ARightClickHarvestsARipeCropAndResetsItButLeavesAnUnripeOne()
    {
        _world.Set(X, _ground, Z, Farmland);
        _world.Set(X, _ground + 1, Z, Wheat, Ripe);
        _world.Set(X + 1, _ground, Z, Farmland);
        _world.Set(X + 1, _ground + 1, Z, Wheat, (byte)(Ripe - 1));

        Assert.True(RightClickAt(X, _ground + 1, Z));
        Assert.Equal(Wheat, _world.IdAt(X, _ground + 1, Z));
        Assert.Equal(BlockType.ById[Wheat]!.Harvest!.Reset, _world.StateAt(X, _ground + 1, Z));
        Assert.True(DropsOf(Item("wheat")) > 0);

        var before = _world.World.Drops.Count;
        Assert.False(RightClickAt(X + 1, _ground + 1, Z));
        Assert.Equal((byte)(Ripe - 1), _world.StateAt(X + 1, _ground + 1, Z));
        Assert.Equal(before, _world.World.Drops.Count);
    }

    [Fact]
    public void AScythePicksTheRipeCropsInItsSweepWithoutBreakingAny()
    {
        for (var dx = -1; dx <= 1; dx++)
        {
            _world.Set(X + dx, _ground, Z, Farmland);
            _world.Set(X + dx, _ground + 1, Z, Wheat, dx == 1 ? (byte)1 : Ripe);
        }
        Hold(Item("copper_scythe"));

        Assert.Equal(2, _world.World.Actions.ReapFor(_world.Player.Context, new Vector3(X, _ground + 1, Z)));
        for (var dx = -1; dx <= 1; dx++)
            Assert.Equal(Wheat, _world.IdAt(X + dx, _ground + 1, Z));
        Assert.Equal(BlockType.ById[Wheat]!.Harvest!.Reset, _world.StateAt(X, _ground + 1, Z));
        Assert.Equal((byte)1, _world.StateAt(X + 1, _ground + 1, Z));
        Assert.True(DropsOf(Item("wheat")) >= 2);
    }

    [Fact]
    public void ACropPopsWhenItsFarmlandGoes()
    {
        _world.Set(X, _ground, Z, Farmland);
        _world.Set(X, _ground + 1, Z, Wheat, 1);
        Assert.True(_world.Break(X, _ground, Z));
        Assert.Equal(0, _world.IdAt(X, _ground + 1, Z));
        Assert.True(DropsOf(Item("wheat_seeds")) > 0);
    }

    [Fact]
    public void BreakingARipeCropYieldsItsHarvestToo()
    {
        _world.Set(X, _ground, Z, Farmland);
        _world.Set(X, _ground + 1, Z, Wheat, Ripe);
        Assert.True(_world.Break(X, _ground + 1, Z));
        Assert.True(DropsOf(Item("wheat")) > 0);
        Assert.True(DropsOf(Item("wheat_seeds")) > 0);
    }

    [Fact]
    public void PickingACottonPlantLeavesItPicked()
    {
        var cotton = ContentRegistry.RequireBlock("cotton_plant");
        _world.Set(X, _ground, Z, Block("grass"));
        _world.Set(X, _ground + 1, Z, cotton.Id, cotton.Harvest!.Ripe);

        Assert.True(RightClickAt(X, _ground + 1, Z));
        Assert.Equal(cotton.Id, _world.IdAt(X, _ground + 1, Z));
        Assert.Equal(cotton.Harvest.Reset, _world.StateAt(X, _ground + 1, Z));
        Assert.True(DropsOf(Item("cotton")) > 0);
        // A picked plant has nothing more to give until it grows back
        Assert.False(RightClickAt(X, _ground + 1, Z));
    }

    [Fact]
    public void PlantedCottonGrowsIsPickedAndGrowsBackAndNeverCostsItsSeed()
    {
        var crop = ContentRegistry.RequireBlock("cotton_crop");
        ushort cotton = Item("cotton"), seeds = Item("cotton_seeds");
        _world.Set(X + 1, _ground, Z, Farmland);
        _world.Set(X + 2, _ground, Z, Block("water"));
        Hold(seeds);
        Assert.True(RightClickAt(X + 1, _ground, Z));
        Assert.Equal(0, _world.Player.Inventory.CountFor(seeds));

        for (var harvest = 0; harvest < 2; harvest++)
        {
            Assert.Equal(crop.Id, _world.IdAt(X + 1, _ground + 1, Z));
            Assert.False(crop.Harvest!.IsRipe(_world.StateAt(X + 1, _ground + 1, Z)));
            for (var tick = 0; tick < crop.StageCount; tick++)
                _world.World.RandomTicks.ForceTick(_world.Manager, X + 1, _ground, Z);
            Assert.True(crop.Harvest.IsRipe(_world.StateAt(X + 1, _ground + 1, Z)));

            var had = DropsOf(cotton);
            Assert.True(RightClickAt(X + 1, _ground + 1, Z));
            Assert.True(DropsOf(cotton) > had);
        }

        // Picked bare, the plant still gives its seed back and no more cotton
        int cottonBefore = DropsOf(cotton), seedsBefore = DropsOf(seeds);
        Assert.True(_world.Break(X + 1, _ground + 1, Z));
        Assert.Equal(cottonBefore, DropsOf(cotton));
        Assert.True(DropsOf(seeds) > seedsBefore);
    }
}
