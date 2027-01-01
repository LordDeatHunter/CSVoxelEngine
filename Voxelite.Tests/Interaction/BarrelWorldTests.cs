using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Barrels;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>A barrel in a live world: what clicks put in and take out, and its contents carried along when it moves.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BarrelWorldTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private readonly (int X, int Y, int Z) _cell;

    public BarrelWorldTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _cell = (8, _world.Top + 1, 6);
        _world.Load(_cell.X, _cell.Y, _cell.Z);
    }

    public void Dispose() => _world.Dispose();

    private static BlockType Barrel => ContentRegistry.RequireBlock("barrel");

    private BarrelManager.BarrelState State => _world.World.Stations.Smithing.Barrels.StateAt(_cell.X, _cell.Y, _cell.Z)!;

    private bool Click(ushort held)
    {
        var player = _world.Player;
        if (held != 0) Assert.True(player.Inventory.PickBlock(held) && player.Inventory.HeldItem?.Id == held);
        var eye = player.Context.Eye;
        player.Aim(eye, Vector3.Normalize(new Vector3(_cell.X + 0.5f, _cell.Y + 0.6f, _cell.Z + 0.5f) - eye));
        return _world.World.Interactions.Barrels.TryUse(World.InteractionReach, player.Context);
    }

    [Theory]
    [InlineData("water_bucket", "tannin_bucket")]
    [InlineData("wooden_water_bucket", "wooden_tannin_bucket")]
    public void ABucketOfWaterSteepedWithBarkIsScoopedBackOutAsTanninOnce(string water, string tannin)
    {
        _world.Set(_cell.X, _cell.Y, _cell.Z, Barrel.Id);
        var inventory = _world.Player.Inventory;
        var bucket = ContentRegistry.RequireItem(water);
        var steep = ContentRegistry.BarrelRecipes.First(r => r.ResultId == 0);
        var units = Barrel.Barrel!.CapacityMl / steep.LiquidMl;
        Assert.True(inventory.Add(bucket.Id));
        Assert.True(inventory.Add(steep.InputId, units + 1));

        Assert.True(Click(bucket.Id));
        Assert.Equal((0, 1), (inventory.CountFor(bucket.Id), inventory.CountFor(bucket.UseResultId)));
        // One more than there is water for stays in the hand, and water that soaks something is not scooped
        for (var i = 0; i <= units; i++) Assert.True(Click(steep.InputId));
        Assert.Equal(1, inventory.CountFor(steep.InputId));
        Assert.True(Click(bucket.UseResultId));
        Assert.Equal(0, inventory.CountFor(bucket.Id));

        for (var t = 0f; t <= steep.Seconds + 1f; t += 0.5f)
            _world.World.Stations.Smithing.Update(0.5f, _world.Manager, _world.World.DropSpawner);
        Assert.Equal(units * steep.ResultMl, State.Contents.MlOf(steep.ResultLiquid));

        Assert.True(Click(bucket.UseResultId));
        Assert.True(State.Contents.IsEmpty);
        Assert.Equal(1, inventory.CountFor(ContentRegistry.RequireItem(tannin).Id));
        Assert.Equal(0, inventory.CountFor(bucket.UseResultId));
    }

    private static BarrelContents Powder(int count, int ropes) => new([],
        ropes > 0 ? [new BarrelStack(Barrel.Barrel!.Powder!.ItemId, count), new BarrelStack(Barrel.Barrel!.Fuse!.ItemId, ropes)]
            : [new BarrelStack(Barrel.Barrel!.Powder!.ItemId, count)], 0f);

    [Fact]
    public void ABlastSetsOffAPowderBarrelOnTheShortFuseWhateverItsRope()
    {
        var barrels = _world.World.Stations.Smithing.Barrels;
        var profile = Barrel.Barrel!;
        var first = new Vector3(_cell.X, _cell.Y, _cell.Z);
        var second = first + new Vector3(2f, 0f, 0f);
        var full = Powder(profile.Powder!.Cap, profile.Fuse!.Cap);
        foreach (var (at, contents) in new[] { (first, Powder(profile.Powder.Cap / 2, 0)), (second, full) })
        {
            _world.Set((int)at.X, (int)at.Y, (int)at.Z, Barrel.Id);
            barrels.Ensure(at, Barrel.Id).Contents = contents;
        }
        var explosions = _world.World.Explosions;
        Assert.True(_world.World.ItemUse.Prime(first));

        // Without rope it goes off at once, and the other one is lit by it, with all of its powder
        _world.World.Update(1e-3, null);
        Assert.Single(explosions.Blasts);
        var lit = Assert.Single(explosions.Primed);
        Assert.Equal(BarrelRules.ChargeOf(full, profile)!.Radius, lit.Charge.Radius);
        Assert.True(lit.FuseRemaining <= ExplosionConfig.ChainFuseMaxSeconds);

        var blasts = 0;
        for (var i = 0; i < 60; i++)
        {
            _world.World.Update(1d / 60, null);
            blasts += explosions.Blasts.Count;
        }
        Assert.Equal(1, blasts);
        // Neither barrel is left behind with its powder
        Assert.DoesNotContain(_world.World.Drops, d => d.BlockId == profile.FilledId || d.BlockId == profile.Powder.ItemId);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ABrokenBarrelCarriesItsContentsToWhereItIsSetDown(bool creative, bool powder)
    {
        var inventory = _world.Player.Inventory;
        var steep = ContentRegistry.BarrelRecipes.First(r => r.ResultId == 0);
        var contents = powder ? Powder(3, 2)
            : new BarrelContents([new BarrelFill(steep.Liquid, 2 * steep.LiquidMl), new BarrelFill(steep.ResultLiquid, steep.ResultMl)],
                [new BarrelStack(steep.InputId, 1)], 0.4f);
        _world.Set(_cell.X, _cell.Y, _cell.Z, Barrel.Id);
        _world.World.Stations.Smithing.Barrels.Ensure(new Vector3(_cell.X, _cell.Y, _cell.Z), Barrel.Id).Contents = contents;

        _world.Player.Creative = creative;
        Assert.True(_world.Break(_cell.X, _cell.Y, _cell.Z));
        Assert.Empty(_world.World.Explosions.Primed);
        _world.Player.Creative = false;
        var filled = Barrel.Barrel!.FilledId;
        var drop = Assert.Single(_world.World.Drops, d => d.BlockId == filled || d.BlockId == Barrel.Id);
        Assert.Equal(filled, drop.BlockId);
        var stood = _world.Player.Position;
        _world.Player.Position = drop.Position + new Vector3(0f, 1f, 0f);
        for (var i = 0; i < 240 && _world.World.Drops.Count > 0; i++) _world.World.Pickup.Update(1d / 60);
        Assert.Empty(_world.World.Drops);
        _world.Player.Position = stood;

        // Through the pack's own save, too
        inventory.Import(JsonSerializer.Deserialize<PlayerSaveData.InventoryData>(JsonSerializer.Serialize(inventory.Export()))!);
        Assert.True(inventory.PickBlock(filled));
        Assert.True(_world.World.Actions.TryPlaceSelectedBlockAt(_world.Player.Context, new Vector3(_cell.X, _cell.Y - 1, _cell.Z), Vector3.UnitY));
        Assert.Equal(Barrel.Id, _world.IdAt(_cell.X, _cell.Y, _cell.Z));
        Assert.Equal(contents, State.Contents);
        Assert.Equal(0, inventory.CountFor(filled));
    }

    [Fact]
    public void OnlyTheCrouchedEmptyHandTakesItemsOutAndNeverFromARun()
    {
        _world.Set(_cell.X, _cell.Y, _cell.Z, Barrel.Id);
        var barrels = _world.World.Stations.Smithing.Barrels;
        var at = new Vector3(_cell.X, _cell.Y, _cell.Z);
        var tan = ContentRegistry.BarrelRecipes.First(r => r.ResultId != 0);
        barrels.Ensure(at, Barrel.Id).Contents = new BarrelContents([new BarrelFill(tan.Liquid, tan.LiquidMl)], [new BarrelStack(tan.InputId, 1)], 0.1f);
        var output = new List<ushort>();
        barrels.TakeItems(at, output);
        Assert.Empty(output);

        State.Contents = BarrelRules.Step(State.Contents, tan.Seconds);
        Assert.False(Click(0));
        barrels.TakeItems(at, output);
        Assert.Equal(Enumerable.Repeat(tan.ResultId, tan.ResultCount), output);
        Assert.True(State.Contents.IsEmpty);
    }
}
