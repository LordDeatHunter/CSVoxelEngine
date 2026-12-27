using System;
using System.Numerics;
using VoxelEngine.Simulation.Leatherwork;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>The leather works in a live world.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class LeatherWorksWorldTests : IDisposable
{
    private SupportTestWorld? _world;

    public LeatherWorksWorldTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose() => _world?.Dispose();

    [Theory]
    [InlineData("water_bucket")]
    [InlineData("wooden_water_bucket")]
    public void AVatFilledFromABucketTansItsHidesAndAnEmptyHandCollectsTheLeather(string bucketName)
    {
        _world = new SupportTestWorld();
        var vat = ContentRegistry.RequireBlock("tanning_vat");
        var profile = vat.Tanning!;
        var (x, y, z) = (8, _world.Top + 1, 6);
        _world.Load(x, y, z);
        _world.Set(x, y, z, vat.Id);
        var cell = new Vector3(x, y, z);

        var player = _world.Player;
        var inventory = player.Inventory;
        var bucket = ContentRegistry.RequireItem(bucketName);
        Assert.True(inventory.Add(bucket.Id));
        Assert.True(inventory.Add(profile.TanninId, 2));
        Assert.True(inventory.Add(profile.First.InputId, 2));
        var eye = player.Context.Eye;
        player.Aim(eye, Vector3.Normalize(cell + new Vector3(0.5f, 0.6f, 0.5f) - eye));
        bool Click() => _world.World.Interactions.TryVatInteract(World.InteractionReach, player.Context);
        bool Hold(ushort id) => inventory.PickBlock(id) && inventory.HeldItem?.Id == id;

        // The water goes in and the emptied bucket comes back to the hand
        Assert.True(Hold(bucket.Id));
        Assert.True(Click());
        Assert.Equal(0, inventory.CountFor(bucket.Id));
        Assert.Equal(1, inventory.CountFor(bucket.UseResultId));

        Assert.True(Hold(profile.TanninId));
        Assert.True(Click());
        Assert.True(Click());
        Assert.True(Hold(profile.First.InputId));
        Assert.True(Click());
        Assert.True(Click());
        var state = _world.World.Smithing.Vats.StateAt(x, y, z)!;
        Assert.True(TanningRules.CanTan(state));

        // The world's own frame tans it
        for (var t = 0f; t <= profile.First.Seconds + 1f; t += 0.5f)
            _world.World.Smithing.Update(0.5f, _world.World.GetChunkManager(), _world.World.DropSpawner);
        Assert.Equal(2 * profile.First.ResultPerInput, state.Leather);

        var coal = ContentRegistry.RequireItem("coal").Id;
        Assert.True(inventory.Add(coal));
        Assert.True(Hold(coal));
        Assert.True(Click());
        Assert.Equal(2 * profile.First.ResultPerInput, inventory.CountFor(profile.First.ResultId));
        Assert.True(state.IsEmpty);
    }
}
