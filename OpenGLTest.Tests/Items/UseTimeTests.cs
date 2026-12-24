using System;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;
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
        Assert.Equal(40, world.Health);
        Assert.True(world.RightClick.IsUseCharging);

        // Completing the hold runs the use: healed, one bandage spent
        for (var t = 0f; t < 0.4f; t += Dt)
            world.RightClick.UpdateUseCharge(Dt);
        Assert.False(world.RightClick.IsUseCharging);
        Assert.Equal(40 + PlayerConfig.BandageHealAmount, world.Health);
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
        Assert.Equal(40, world.Health);
        Assert.Equal(1, world.Inventory.CountFor(bandage.Id));
    }

    [Fact]
    public void AMainHandItemWithARightClickActionNeverPassesTheClickToTheOffhand()
    {
        var world = NewClientWorld(out var bandage);
        var firestarter = ContentRegistry.RequireItem("firestarter");
        Assert.True(world.Inventory.Add(firestarter.Id));
        world.Inventory.Select(1);
        Assert.Equal(firestarter.Id, world.Inventory.SelectedBlockId);
        world.Inventory.EquipStackable(Inventory.OffhandIndex, bandage.Id);

        // Nothing in reach to light: the firestarter finds no use, and the hurt player's offhand bandage must stay unused
        var claimed = world.RightClick.TryUseSelected(World.InteractionReach);
        Assert.False(claimed);
        Assert.False(world.RightClick.LastUseOffhand);
        Assert.False(world.RightClick.IsUseCharging);
        Assert.Equal(40, world.Health);
    }

    [Fact]
    public void AnItemWithoutAUseTimeIsNotCharged()
    {
        var world = NewClientWorld(out var bandage);
        var cotton = ContentRegistry.RequireItem("cotton");
        Assert.True(world.Inventory.Add(cotton.Id));
        // The bandage took slot 0; the cotton went to the next free slot
        world.Inventory.Select(1);
        Assert.Equal(cotton.Id, world.Inventory.SelectedBlockId);
        Assert.False(cotton.UseSeconds > 0f);
        Assert.False(world.RightClick.TryBeginUseCharge());
        Assert.False(world.RightClick.IsUseCharging);
        _ = bandage;
    }

    [Fact]
    public void ADrawnBowHoldsAtFullDrawAndNeverRunsItsUseByItself()
    {
        var world = NewClientWorld(out _);
        var bow = ContentRegistry.RequireItem("bow");
        Assert.Equal(VoxelEngine.Content.Blocks.UsePose.Bow, bow.UsePose);
        Assert.True(world.Inventory.Add(bow.Id));
        // Add equips a fresh find into the first free slot: find the one holding the bow
        for (var slot = 0; slot < Inventory.SlotCount && world.Inventory.SelectedBlockId != bow.Id; slot++)
            world.Inventory.Select(slot);
        Assert.Equal(bow.Id, world.Inventory.SelectedBlockId);

        // No arrow, no draw
        Assert.False(world.RightClick.TryBeginUseCharge());
        Assert.True(world.Inventory.Add(bow.Bow!.AmmoId, 2));
        Assert.True(world.RightClick.TryBeginUseCharge());
        // Far past the seconds a plain use would have completed after
        for (var t = 0f; t < bow.UseSeconds * 3f; t += Dt)
            world.RightClick.UpdateUseCharge(Dt);

        Assert.True(world.RightClick.IsUseCharging);
        Assert.Equal(1f, world.Player.UseCharge!.Value, 3);
        Assert.Equal(1, world.Inventory.CountFor(bow.Id));

        // Letting go plays the release from the full draw and looses one arrow
        world.RightClick.ReleaseUseCharge();
        Assert.False(world.RightClick.IsUseCharging);
        Assert.True(world.Player.BowReleaseProgress < 1f);
        Assert.Equal(1f, world.Player.BowReleaseCharge, 3);
        Assert.Equal(1, world.Inventory.CountFor(bow.Bow.AmmoId));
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
    [InlineData(0.25f)]
    [InlineData(0.5f)]
    [InlineData(0.75f)]
    [InlineData(0.95f)]
    public void LettingGoBeforeTheEndHealsNothingSpendsNothingAndLeavesNoStrip(float share)
    {
        var world = NewClientWorld(out var bandage);
        Assert.True(world.RightClick.TryBeginUseCharge());
        Hold(world, bandage, share);
        Assert.True(world.Player.Wrap.Weight > 0f);

        world.RightClick.ReleaseUseCharge();
        Assert.False(world.RightClick.IsUseCharging);
        for (var t = 0f; t < 1f; t += Dt) world.Player.Update(Dt, 0f);
        Assert.Equal(40, world.Health);
        Assert.Equal(1, world.Inventory.CountFor(bandage.Id));
        Assert.False(world.Player.Wrap.Healed);
        Assert.False(world.Player.Wrap.TakeHealCue());
        Assert.Equal(0f, world.Player.Wrap.Wound);
        Assert.Equal(0f, world.Player.Wrap.Weight);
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

        var healed = world.Health > 40;
        var spent = world.Inventory.CountFor(bandage.Id) == 0;
        Assert.Equal(!letGoFirst, healed);
        Assert.Equal(healed, spent);
        // The cue is the heal's and only the heal's
        Assert.Equal(healed, world.Player.Wrap.Healed);
        Assert.Equal(healed, world.Player.Wrap.TakeHealCue());
    }

    [Fact]
    public void APressRightAfterLettingGoStartsTheWholeUseAgain()
    {
        var world = NewClientWorld(out var bandage);
        // Tapped a few times, then let go late and pressed again at once
        for (var tap = 0; tap < 4; tap++)
        {
            Assert.True(world.RightClick.TryBeginUseCharge());
            Hold(world, bandage, 0.1f);
            world.RightClick.ReleaseUseCharge();
        }
        Assert.True(world.RightClick.TryBeginUseCharge());
        Hold(world, bandage, 0.8f);
        world.RightClick.ReleaseUseCharge();
        Assert.True(world.RightClick.TryBeginUseCharge());
        Assert.Equal(0f, world.Player.UseCharge!.Value);

        // No share of the earlier holds counts: it takes the item's whole time again
        Hold(world, bandage, 0.9f);
        Assert.True(world.RightClick.IsUseCharging);
        Assert.Equal(40, world.Health);
        Assert.Equal(1, world.Inventory.CountFor(bandage.Id));
        Hold(world, bandage, 0.2f);
        Assert.False(world.RightClick.IsUseCharging);
        Assert.True(world.Health > 40);
        Assert.Equal(0, world.Inventory.CountFor(bandage.Id));
    }

    [Fact]
    public void SwitchingTheSlotOrLosingTheBandageStopsTheWinding()
    {
        var world = NewClientWorld(out var bandage);
        Assert.True(world.RightClick.TryBeginUseCharge());
        Hold(world, bandage, 0.5f);
        world.Inventory.Select(1);
        world.RightClick.UpdateUseCharge(Dt);
        Assert.False(world.RightClick.IsUseCharging);
        Assert.Null(world.Player.UseCharge);

        // Back on the bandage and winding again, the stack is taken out of the hand
        world.Inventory.Select(0);
        Assert.True(world.RightClick.TryBeginUseCharge());
        Hold(world, bandage, 0.5f);
        Assert.True(world.Inventory.RemoveAll(bandage.Id));
        world.RightClick.UpdateUseCharge(Dt);
        Assert.False(world.RightClick.IsUseCharging);
        for (var t = 0f; t < 1f; t += Dt) world.Player.Update(Dt, 0f);
        Assert.Equal(40, world.Health);
        Assert.False(world.Player.Wrap.Healed);
        Assert.Equal(0f, world.Player.Wrap.Wound);
    }

    [Fact]
    public void ABandageIsNotWoundOnAtFullHealth()
    {
        var world = NewClientWorld(out var bandage);
        world.ClientMirror.ApplyNetworkHealth(PlayerHealth.MaxHealth);
        Assert.False(world.RightClick.TryBeginUseCharge());
        Assert.False(world.RightClick.IsUseCharging);
        Assert.Null(world.Player.UseCharge);
        Assert.Equal(0f, world.Player.Wrap.Weight);
        Assert.Equal(1, world.Inventory.CountFor(bandage.Id));
    }

    [Fact]
    public void AClientTellsItsServerWhenAHeldUseEndsEarlyAndNotWhenItRanItsLength()
    {
        var world = NewClientWorld(out var bandage);
        var lowered = 0;
        world.IntentRaised = intent =>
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
