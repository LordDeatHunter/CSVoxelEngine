using System;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Items;

/// <summary>
/// The timed use (use.seconds): holding the button charges a use pose and the use runs only when
/// the hold completes; letting go early cancels it and spends nothing.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class UseTimeTests : IDisposable
{
    private const float Dt = 1f / 60f;

    private World? _world;

    public UseTimeTests() => TestContent.EnsureLoaded();

    public void Dispose()
    {
        _world?.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    // A client-mode world: its own inventory and health mirror are the local ones, and
    // ApplyNetworkHealth is the seam that hurts it without a server
    private World NewClientWorld(out Item bandage)
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        _world.ClientMirror.ApplyNetworkHealth(40);

        bandage = ContentRegistry.RequireItem("bandage");
        Assert.True(_world.Inventory.Add(bandage.Id));
        // Add equips a fresh find into the first free slot; put that slot in hand
        _world.Inventory.Select(0);
        Assert.Equal(bandage.Id, _world.Inventory.SelectedBlockId);
        return _world;
    }

    [Fact]
    public void ACompletedHoldRunsTheUseAndSpendsOne()
    {
        var world = NewClientWorld(out var bandage);
        Assert.True(bandage.UseSeconds > 0f, "the bandage declares no use.seconds");

        Assert.True(world.RightClick.TryBeginUseCharge());
        Assert.True(world.RightClick.IsUseCharging);

        // Holding for less than the item's seconds does nothing yet
        for (var t = 0f; t < bandage.UseSeconds - 0.15f; t += Dt)
            world.RightClick.UpdateUseCharge(Dt);
        Assert.Equal(40, world.LocalPlayer.Health);
        Assert.True(world.RightClick.IsUseCharging);

        // Completing the hold runs the use: healed, one bandage spent
        for (var t = 0f; t < 0.4f; t += Dt)
            world.RightClick.UpdateUseCharge(Dt);
        Assert.False(world.RightClick.IsUseCharging);
        Assert.Equal(40 + PlayerConfig.BandageHealAmount, world.LocalPlayer.Health);
        Assert.Equal(0, world.Inventory.CountFor(bandage.Id));
    }

    [Fact]
    public void ReleasingEarlyCancelsAndSpendsNothing()
    {
        var world = NewClientWorld(out var bandage);
        Assert.True(world.RightClick.TryBeginUseCharge());
        world.RightClick.UpdateUseCharge(Dt * 5);
        world.RightClick.CancelUseCharge();

        Assert.False(world.RightClick.IsUseCharging);
        Assert.Equal(40, world.LocalPlayer.Health);
        Assert.Equal(1, world.Inventory.CountFor(bandage.Id));
    }

    // Holds the use for a share of the bandage's time, the model's clock running with it as in the game
    private static void Hold(World world, Item item, float share)
    {
        for (var t = 0f; t < item.UseSeconds * share; t += Dt)
        {
            world.RightClick.UpdateUseCharge(Dt);
            world.Player.Update(Dt, 0f);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LettingGoInTheSameFrameAsTheHealIsAHealOrALetGoNeverHalfOfEach(bool letGoFirst)
    {
        var world = NewClientWorld(out var bandage);
        Assert.True(world.RightClick.TryBeginUseCharge());
        // Up to the last frame before the use runs
        while (world.RightClick.IsUseCharging && world.Player.UseCharge < 1f - 1.5f * Dt / bandage.UseSeconds)
            world.RightClick.UpdateUseCharge(Dt);
        Assert.True(world.RightClick.IsUseCharging);

        if (letGoFirst) world.RightClick.ReleaseUseCharge();
        for (var i = 0; i < 3; i++) world.RightClick.UpdateUseCharge(Dt);
        if (!letGoFirst) world.RightClick.ReleaseUseCharge();

        var healed = world.LocalPlayer.Health > 40;
        var spent = world.Inventory.CountFor(bandage.Id) == 0;
        Assert.Equal(!letGoFirst, healed);
        Assert.Equal(healed, spent);
        // The cue is the heal's and only the heal's
        Assert.Equal(healed, world.Player.Wrap.Healed);
        Assert.Equal(healed, world.Player.Wrap.TakeHealCue());
    }

    [Fact]
    public void AClientTellsItsServerWhenAHeldUseEndsEarlyAndNotWhenItRanItsLength()
    {
        var world = NewClientWorld(out var bandage);
        var lowered = 0;
        world.Intents.IntentRaised = intent =>
        {
            if (intent.Kind == VoxelEngine.Networking.NetIntentKind.Shoot && intent.Charge <= 0f) lowered++;
        };
        Assert.True(world.RightClick.TryBeginUseCharge());
        Hold(world, bandage, 0.5f);
        world.RightClick.ReleaseUseCharge();
        Assert.Equal(1, lowered);

        // Nothing is charging any more: a second let-go says nothing, and neither does a use that completes
        world.RightClick.ReleaseUseCharge();
        Assert.True(world.RightClick.TryBeginUseCharge());
        Hold(world, bandage, 1.1f);
        Assert.False(world.RightClick.IsUseCharging);
        Assert.Equal(1, lowered);
    }
}
