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
