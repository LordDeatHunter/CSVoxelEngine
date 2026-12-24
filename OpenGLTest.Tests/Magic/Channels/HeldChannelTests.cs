using System.Numerics;
using VoxelEngine.Content.Spells;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Channels;
using Xunit;

namespace VoxelEngine.Tests.Magic.Channels;

/// <summary>
/// A caster's held channel (<see cref="HeldChannel"/>): held while deliveries renew it, and ended by a let-go, by a
/// lapse with no delivery, by the caster's death, and by the staff or its selected slot changing; and what a staff
/// shows (<see cref="StaffLook"/>, <see cref="ChannelLook"/>) follows the spell in its selected slot.
/// </summary>
public sealed class HeldChannelTests
{
    private static readonly ChannelLook Beam = new(ChannelForm.Beam, new Vector3(1f, 0.4f, 0.1f), 1f, 24f);

    public HeldChannelTests() => TestContent.EnsureLoaded();

    private static SpellPart Part(string key) => SpellPartRegistry.TryGetByKey(key)!;

    [Fact]
    public void AChannelIsHeldWhileDeliveriesRenewItAndLapsesWithoutThem()
    {
        var inventory = StaffFixture.Holding("wooden_staff", out _, out _);
        var channel = new HeldChannel();
        Assert.False(channel.IsHeld);

        var now = 5.0;
        for (var tick = 0; tick < 20; tick++)
        {
            channel.Hold(Beam, inventory.SelectedToolInstance, 0, now);
            now += SpellConfig.ChannelTickSeconds;
            channel.Tick(inventory, dead: false, now);
            Assert.True(channel.IsHeld, "a renewed channel ended");
            Assert.Equal(Beam, channel.Look);
        }

        channel.Tick(inventory, dead: false, now + SpellConfig.ChannelLapseSeconds + 0.01);
        Assert.False(channel.IsHeld);
    }

    [Fact]
    public void LettingGoDeathAndAnotherSlotOrStaffEndIt()
    {
        var inventory = StaffFixture.Holding("crystal_staff", out _, out _);
        var channel = new HeldChannel();

        channel.Hold(Beam, inventory.SelectedToolInstance, 0, 1.0);
        channel.Stop();
        Assert.False(channel.IsHeld);

        channel.Hold(Beam, inventory.SelectedToolInstance, 0, 1.0);
        channel.Tick(inventory, dead: true, 1.0);
        Assert.False(channel.IsHeld);

        channel.Hold(Beam, inventory.SelectedToolInstance, 0, 1.0);
        Assert.True(HeldStaff.TrySelect(inventory, 1));
        channel.Tick(inventory, dead: false, 1.0);
        Assert.False(channel.IsHeld);

        // A channel cast with some other staff is not this hand's
        channel.Hold(Beam, inventory.SelectedToolInstance + 1, 1, 1.0);
        channel.Tick(inventory, dead: false, 1.0);
        Assert.False(channel.IsHeld);
    }

    [Fact]
    public void AStaffShowsTheColorOfTheSpellInItsSelectedSlot()
    {
        var inventory = StaffFixture.Holding("crystal_staff", out var staff, out var stack);
        Assert.Null(StaffLook.ReadyColor(inventory));

        StaffFixture.Bind(staff, stack, 0, [Part("element/fire"), Part("shape/beam")]);
        StaffFixture.Bind(staff, stack, 1, [Part("element/frost"), Part("shape/projectile")]);
        var fire = Assert.NotNull(StaffLook.ReadyColor(inventory));
        Assert.Equal(SpellSparks.ColorOf(Part("element/fire")), fire);

        Assert.True(HeldStaff.TrySelect(inventory, 1));
        Assert.Equal(SpellSparks.ColorOf(Part("element/frost")), StaffLook.ReadyColor(inventory));

        var look = StaffLook.Of(inventory, new HeldChannel(), default);
        Assert.False(look.Channel.IsHeld);
        Assert.NotNull(look.ReadyColorSrgb);
    }
}
