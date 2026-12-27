using System;
using System.Numerics;
using VoxelEngine.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// A full bucket pours its fluid where it is aimed and turns back into the empty bucket, except in creative mode, where it
/// stays full, through the same right-click chain a server replays.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BucketPourTests : IDisposable
{
    private readonly SupportTestWorld _world;

    public BucketPourTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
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

    [Theory]
    [InlineData("water_bucket", false)]
    [InlineData("water_bucket", true)]
    [InlineData("lava_bucket", false)]
    [InlineData("lava_bucket", true)]
    [InlineData("oil_bucket", false)]
    [InlineData("oil_bucket", true)]
    [InlineData("wooden_water_bucket", false)]
    public void ABucketPoursAndEmptiesExceptInCreative(string bucketName, bool creative)
    {
        var bucket = ContentRegistry.RequireItem(bucketName);
        _world.Load(6, _world.Top, 8);
        var player = _world.Player;
        player.Creative = creative;
        Assert.True(player.Inventory.Add(bucket.Id));
        Assert.True(player.Inventory.PickBlock(bucket.Id));
        var floor = new Vector3(6.5f, _world.Top + 0.99f, 8.5f);
        player.Aim(player.Context.Eye, Vector3.Normalize(floor - player.Context.Eye));

        Assert.True(_world.World.TryUseSelected(World.InteractionReach, player.Context, out var outcome));
        Assert.Equal(RightClickOutcome.ItemUse, outcome);
        Assert.Equal(bucket.UseFluidId, _world.IdAt(6, _world.Top + 1, 8));
        var held = player.Inventory.SelectedBlockId;
        Assert.Equal(creative ? bucket.Id : bucket.UseResultId, held);
    }

    private bool ClickFloor(ushort held, bool sneaking, out RightClickOutcome outcome)
    {
        var player = _world.Player;
        Assert.True(player.Inventory.Add(held));
        Assert.True(player.Inventory.PickBlock(held));
        var floor = new Vector3(6.5f, _world.Top + 0.99f, 8.5f);
        player.Aim(player.Context.Eye, Vector3.Normalize(floor - player.Context.Eye));
        player.Context.RemoteSneaking = sneaking;
        return _world.World.TryUseSelected(World.InteractionReach, player.Context, out outcome);
    }

    [Theory]
    [InlineData("iron_bucket", false)]
    [InlineData("wooden_bucket", false)]
    [InlineData("water_bucket", true)]
    [InlineData("lava_bucket", true)]
    [InlineData("oil_bucket", true)]
    [InlineData("wooden_water_bucket", true)]
    public void ABucketIsSetDownAndLiftedAgainAndAFullOneOnlyWhileCrouched(string bucketName, bool sneaking)
    {
        var bucket = ContentRegistry.RequireItem(bucketName);
        _world.Load(6, _world.Top, 8);
        var inventory = _world.Player.Inventory;

        Assert.True(ClickFloor(bucket.Id, sneaking, out var outcome));
        Assert.Equal(RightClickOutcome.Station, outcome);
        Assert.Equal(bucket.StandsAsId, _world.IdAt(6, _world.Top + 1, 8));
        Assert.NotEqual(bucket.Id, inventory.SelectedBlockId);

        _world.Player.Context.RemoteSneaking = false;
        Assert.True(_world.World.TryUseSelected(World.InteractionReach, _world.Player.Context, out _));
        Assert.Equal(0, _world.IdAt(6, _world.Top + 1, 8));
        Assert.Equal(bucket.Id, inventory.SelectedBlockId);
    }

    [Fact]
    public void ABrokenStandingBucketDropsWithItsWater()
    {
        var bucket = ContentRegistry.RequireItem("water_bucket");
        _world.Load(6, _world.Top, 8);
        Assert.True(ClickFloor(bucket.Id, sneaking: true, out _));

        Assert.True(_world.Break(6, _world.Top + 1, 8));

        Assert.Equal(0, _world.IdAt(6, _world.Top + 1, 8));
        Assert.Equal(bucket.Id, Assert.Single(_world.World.Drops).BlockId);
    }

    [Theory]
    [InlineData("water", true)]
    [InlineData("lava", false)]
    [InlineData("oil", false)]
    public void AWoodenBucketScoopsWaterAlone(string fluidName, bool scoops)
    {
        var bucket = ContentRegistry.RequireItem("wooden_bucket");
        var fluid = ContentRegistry.RequireBlock(fluidName).Id;
        _world.Load(6, _world.Top, 8);
        _world.Set(6, _world.Top + 1, 8, fluid);
        var player = _world.Player;
        Assert.True(player.Inventory.Add(bucket.Id));
        Assert.True(player.Inventory.PickBlock(bucket.Id));
        var surface = new Vector3(6.5f, _world.Top + 1.5f, 8.5f);
        player.Aim(player.Context.Eye, Vector3.Normalize(surface - player.Context.Eye));

        _world.World.TryUseSelected(World.InteractionReach, player.Context, out _);

        Assert.Equal(scoops ? bucket.UseResultId : bucket.Id, player.Inventory.SelectedBlockId);
        Assert.Equal(scoops, _world.IdAt(6, _world.Top + 1, 8) != fluid);
    }

    [Fact]
    public void ScoopingThePouredOilBackFillsTheSameBucketAndLeavesNoOil()
    {
        var oilBucket = ContentRegistry.RequireItem("oil_bucket");
        _world.Load(6, _world.Top, 8);
        var player = _world.Player;
        Assert.True(player.Inventory.Add(oilBucket.Id));
        Assert.True(player.Inventory.PickBlock(oilBucket.Id));
        var floor = new Vector3(6.5f, _world.Top + 0.99f, 8.5f);
        player.Aim(player.Context.Eye, Vector3.Normalize(floor - player.Context.Eye));
        Assert.True(_world.World.TryUseSelected(World.InteractionReach, player.Context, out _));
        Assert.Equal(oilBucket.UseFluidId, _world.IdAt(6, _world.Top + 1, 8));
        Assert.Equal(oilBucket.UseResultId, player.Inventory.SelectedBlockId);

        // The empty bucket scoops the same source back: one bucket of oil out, one in
        var surface = new Vector3(6.5f, _world.Top + 1.5f, 8.5f);
        player.Aim(player.Context.Eye, Vector3.Normalize(surface - player.Context.Eye));
        Assert.True(_world.World.TryUseSelected(World.InteractionReach, player.Context, out _));
        Assert.Equal(oilBucket.Id, player.Inventory.SelectedBlockId);
        Assert.NotEqual(oilBucket.UseFluidId, _world.IdAt(6, _world.Top + 1, 8));
    }
}
