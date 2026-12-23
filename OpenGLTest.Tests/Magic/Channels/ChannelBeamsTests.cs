using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Spells;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Beams;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Magic.Tip;
using VoxelEngine.Networking.Client;
using Xunit;

namespace VoxelEngine.Tests.Magic.Channels;

/// <summary>
/// A held channel drawn on a client (<see cref="ChannelBeams"/>): one beam per caster, which leaves the caster's drawn
/// staff tip and follows its interpolated look on every frame, not on the channel's ticks; it thins out and goes when
/// the server stops listing the channel or the caster; the local player's own held channel is one beam too, with no
/// flashed beam per delivery beside it; and a staff with a spell ready shows its glow at the tip.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ChannelBeamsTests : IDisposable
{
    private const float Frame = 1f / 60f;
    private static readonly Vector3 Fire = new(1f, 0.4f, 0.1f);
    private static readonly ChannelLook Beam = new(ChannelForm.Beam, Fire, 1f, 20f);
    private readonly World _world;
    private readonly SpellFeedback _feedback;
    private readonly Vector3 _eye;

    public ChannelBeamsTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _feedback = _world.Feedback!;
        _eye = _world.Camera.Position + new Vector3(6f, 0f, 3f);
    }

    public void Dispose()
    {
        _world.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    // One broadcast of the player list: the mage with a crystal staff in hand, looking along yaw
    private RemotePlayer List(float yaw, StaffLook staff)
    {
        var held = ContentRegistry.RequireItem("crystal_staff").Id;
        _world.ClientMirror.SyncRemotePlayers(
            [new RemotePlayerSnapshot(7, "Mage", _eye, yaw, 0f, HeldId: held, Staff: staff)], selfId: 1);
        return _world.RemotePlayers.Single();
    }

    private void Frames(int count, Action? each = null)
    {
        for (var i = 0; i < count; i++)
        {
            foreach (var remote in _world.RemotePlayers)
                remote.Update(Frame);
            _feedback.Update(Frame);
            each?.Invoke();
        }
    }

    [Fact]
    public void AListedChannelIsOneBeamFromTheDrawnTipThatFollowsTheLookEveryFrame()
    {
        var mage = List(0f, new StaffLook(Fire, Beam));
        Frames(30);

        var beam = Assert.Single(_feedback.Channels.Active);
        Assert.True(beam.Held);
        Assert.Equal(Fire, beam.ColorSrgb);
        Assert.Equal(1f, beam.Strength, 3);
        // It leaves the staff as the body is posed for the frame being drawn
        Assert.Same(beam, Assert.Single(_feedback.Channels.Anchored()));
        Assert.True(Vector3.Distance(StaffTips.Of(mage)!.Value, beam.From) < 1e-4f);
        Assert.True(Vector3.Distance(_eye + Vector3.UnitX * Beam.Range, beam.To) < 2f, $"beam ends at {beam.To}");

        // One later broadcast turns the look a quarter; no further word comes, yet the beam moves on every frame
        List(90f, new StaffLook(Fire, Beam));
        var previous = beam.To;
        var moved = 0;
        Frames(20, () =>
        {
            Assert.Same(beam, Assert.Single(_feedback.Channels.Active));
            if (Vector3.Distance(previous, beam.To) > 1e-3f) moved++;
            previous = beam.To;
        });
        Assert.True(moved >= 18, $"the beam moved on {moved} of 20 frames");
        Frames(90);
        Assert.True(Vector3.Distance(_eye + Vector3.UnitZ * Beam.Range, beam.To) < 2f, $"beam ends at {beam.To}");
    }

    [Fact]
    public void AChannelNoLongerListedThinsOutAndGoes()
    {
        List(0f, new StaffLook(Fire, Beam));
        Frames(30);
        var beam = Assert.Single(_feedback.Channels.Active);

        List(0f, new StaffLook(Fire, default));
        var previous = beam.Strength;
        var tailFrames = 0;
        for (var i = 0; i < 600 && _feedback.Channels.Active.Count > 0; i++)
        {
            Frames(1);
            Assert.True(beam.Strength < previous, "an ended beam did not thin");
            previous = beam.Strength;
            tailFrames++;
        }
        Assert.Empty(_feedback.Channels.Active);
        // A tail, not a cut and not a linger
        Assert.InRange(tailFrames * Frame, Frame * 2f, 1f);
    }

    [Fact]
    public void ACasterWhoLeavesTakesItsBeamAlong()
    {
        List(0f, new StaffLook(Fire, Beam));
        Frames(30);
        Assert.Single(_feedback.Channels.Active);

        _world.ClientMirror.SyncRemotePlayers([], selfId: 1);
        Frames(120);

        Assert.Empty(_feedback.Channels.Active);
    }

    [Fact]
    public void TheLocalPlayersHeldChannelIsOneBeamAndNoFlashPerDelivery()
    {
        StaffFixture.Hold(_world.Inventory, "crystal_staff", out var staff, out var stack);
        StaffFixture.Bind(staff, stack, 0,
            [SpellPartRegistry.TryGetByKey("element/fire")!, SpellPartRegistry.TryGetByKey("shape/beam")!]);
        var local = _world.LocalPlayer.LocalContext();
        var pacing = new CastPacing();

        // Three deliveries of a held beam, a channel tick apart, with frames between them
        for (var tick = 0; tick < 3; tick++)
        {
            Assert.Equal(CastVerdict.Cast,
                _world.CastFor(local, 0, pacing, _world.Now + tick * SpellConfig.ChannelTickSeconds, 0));
            Assert.True(local.Channel.IsHeld);
            Frames(12);
            Assert.Single(_feedback.Channels.Active);
            Assert.Empty(_feedback.Beams.Active);
            Assert.True(_world.Player.Channeling);
        }
        var beam = _feedback.Channels.Active[0];
        _feedback.Channels.Anchor();
        Assert.True(Vector3.Distance(_world.StaffTips.Local()!.Value, beam.From) < 1e-4f);

        // Let go: the channel ends at once, the beam after its tail
        _world.RightClick.SetUseHeld(true);
        _world.RightClick.SetUseHeld(false);
        Assert.False(local.Channel.IsHeld);
        Frames(60);
        Assert.Empty(_feedback.Channels.Active);
        Assert.False(_world.Player.Channeling);
    }

    [Fact]
    public void AStaffWithASpellReadyGlowsAtItsTipAndAHeldChannelFlaresThere()
    {
        var mage = List(0f, new StaffLook(Fire, default));
        Frames(5);
        var glow = Assert.Single(_feedback.Flares());
        Assert.Equal(SpellFlareKind.Tip, glow.Kind);
        Assert.Equal(Fire, glow.ColorSrgb);
        Assert.True(Vector3.Distance(StaffTips.Of(mage)!.Value, glow.At) < 1e-4f);

        // Nothing ready, nothing shown
        List(0f, default);
        Frames(1);
        Assert.Empty(_feedback.Flares());

        // A held channel: one flare at the tip, larger than the ready glow (its end is in the air, so none there)
        List(0f, new StaffLook(Fire, Beam));
        Frames(30);
        _feedback.Channels.Anchor();
        var flare = Assert.Single(_feedback.Flares());
        Assert.True(flare.Radius > glow.Radius);
        Assert.True(Vector3.Distance(StaffTips.Of(mage)!.Value, flare.At) < 1e-4f);
    }

    [Fact]
    public void TheFarEndClosesOnTheAimAtTheSameRateWhateverTheFrameRate()
    {
        var one = ChannelBeams.FollowShare(1f / 30f);
        var two = 1f - (1f - ChannelBeams.FollowShare(1f / 60f)) * (1f - ChannelBeams.FollowShare(1f / 60f));
        Assert.Equal(one, two, 4);
        Assert.Equal(0f, ChannelBeams.FollowShare(0f));
        Assert.InRange(ChannelBeams.FollowShare(1f / 60f), 0.05f, 0.95f);
    }
}
