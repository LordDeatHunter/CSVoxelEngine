using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Player.Posing;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The bandage's winding (<see cref="WrapPose"/>): it leaves rest and comes back to it without a jump, the strip only
/// grows while the use runs, the use taking effect is the one cue for the fade and the heal aura, and a use let go anywhere
/// unwinds to nothing with no cue.
/// </summary>
public sealed class WrapPoseTests
{
    private const float Dt = 1f / 60f;
    private const float Yaw = -90f;
    private static readonly Vector3 Eye = new(0f, 1.62f, 0f);

    // The farthest a fist may move in one frame and still read as motion, not as a jump: a third of a forearm
    private const float MaxStep = PlayerRig.ForearmLength / 3f;

    public WrapPoseTests() => TestContent.EnsureLoaded();

    private static Item Bandage => ContentRegistry.RequireItem("bandage");

    private static PlayerModel NewPlayer(bool offhand)
    {
        var player = new PlayerModel { HoldingItem = !offhand, HoldingOffhand = offhand };
        player.SetLook(Yaw, 0f);
        for (var i = 0; i < 120; i++) player.Update(Dt, 0f);
        return player;
    }

    // The wrists, each on its own side of the body whichever arm is acting
    private static (Vector3 Right, Vector3 Left) Fists(PlayerModel player)
    {
        var wrist = new Vector3(0f, -PlayerRig.ForearmLength, 0f);
        return (Vector3.Transform(wrist, player.GetPartMatrix("ForearmR", Eye, Yaw, 0f)),
            Vector3.Transform(wrist, player.GetPartMatrix("ForearmL", Eye, Yaw, 0f)));
    }

    private static int Pieces(PlayerModel player)
    {
        Span<WrapStrip.Plate> pieces = stackalloc WrapStrip.Plate[WrapStrip.MaxPieces];
        return WrapStrip.Pieces(player, armored: false, Eye, Yaw, 0f, 0f, pieces);
    }

    // Plays the use frame by frame up to a share of its length, as the game's clock does: from its start, or on from
    // the share an earlier call stopped at
    private static void Wind(PlayerModel player, bool offhand, float share, Action? eachFrame = null, float? from = null)
    {
        var item = Bandage;
        if (from == null) player.StartUseCharge(item.UsePose, offhand, item.Id);
        for (var t = item.UseSeconds * (from ?? 0f); t < item.UseSeconds * share; t += Dt)
        {
            player.UpdateUseCharge(t / item.UseSeconds);
            player.Update(Dt, 0f);
            eachFrame?.Invoke();
        }
    }

    private static void Rest(PlayerModel player, float seconds, Action? eachFrame = null)
    {
        for (var t = 0f; t < seconds; t += Dt)
        {
            player.Update(Dt, 0f);
            eachFrame?.Invoke();
        }
    }

    // Fails when either fist moves farther in one frame than MaxStep
    private static Action NoJump(PlayerModel player)
    {
        var last = Fists(player);
        return () =>
        {
            var now = Fists(player);
            var wrap = player.Wrap;
            var at = $"weight {wrap.Weight:0.00}, wound {wrap.Wound:0.00}, tug {wrap.Tug:0.00}";
            Assert.True(Vector3.Distance(now.Right, last.Right) <= MaxStep,
                $"the right fist jumped {Vector3.Distance(now.Right, last.Right):0.000} at {at}");
            Assert.True(Vector3.Distance(now.Left, last.Left) <= MaxStep,
                $"the left fist jumped {Vector3.Distance(now.Left, last.Left):0.000} at {at}");
            last = now;
        };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheWrapLeavesRestAndComesBackToItWithoutAJump(bool offhand)
    {
        var player = NewPlayer(offhand);
        // A second body that only stands there, frame for frame: what rest looks like at any moment
        var idle = NewPlayer(offhand);
        var rest = Fists(player);
        var jumped = NoJump(player);
        var noJump = () =>
        {
            idle.Update(Dt, 0f);
            jumped();
        };

        Wind(player, offhand, 0.5f, noJump);
        var winding = Fists(player);
        // Both arms are in it: each fist is off its resting place, and the two have come together
        Assert.True(Vector3.Distance(winding.Right, rest.Right) > PlayerRig.ForearmLength * 0.3f);
        Assert.True(Vector3.Distance(winding.Left, rest.Left) > PlayerRig.ForearmLength * 0.3f);
        Assert.True(Vector3.Distance(winding.Right, winding.Left) < Vector3.Distance(rest.Right, rest.Left));

        Wind(player, offhand, 1f, noJump, from: 0.5f);
        player.CompleteUseCharge();
        Rest(player, 1.5f, noJump);
        var after = Fists(player);
        rest = Fists(idle);
        Assert.True(Vector3.Distance(after.Right, rest.Right) < 1e-3f);
        Assert.True(Vector3.Distance(after.Left, rest.Left) < 1e-3f);
        Assert.Equal(0f, player.Wrap.Weight);
        Assert.False(player.ArmsSwapped);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheWindingHandGoesRoundTheOtherForearm(bool offhand)
    {
        var player = NewPlayer(offhand);
        var item = Bandage;
        player.StartUseCharge(item.UsePose, offhand, item.Id);
        var total = 0f;
        float? last = null;
        var half = player.ForearmHalfWidth();
        for (var t = 0f; t < item.UseSeconds; t += Dt)
        {
            player.UpdateUseCharge(t / item.UseSeconds);
            player.Update(Dt, 0f);
            // Only while a turn is being laid: before the first the hand is still coming up, after the last it tugs
            if (player.Wrap.Wound is <= 0f or >= WrapPose.Turns) continue;
            var forearm = player.GetPartMatrix(offhand ? "ForearmR" : "ForearmL", Eye, Yaw, 0f);
            Assert.True(Matrix4x4.Invert(forearm, out var toForearm));
            var fists = Fists(player);
            var hand = Vector3.Transform(offhand ? fists.Left : fists.Right, toForearm);
            // Outside the arm it winds, never through it
            Assert.True(MathF.Sqrt(hand.X * hand.X + hand.Z * hand.Z) > half);
            var angle = MathF.Atan2(hand.Z, hand.X);
            if (last is { } before)
                total += MathF.IEEERemainder(angle - before, MathF.Tau);
            last = angle;
        }
        // Once round per turn, give or take the first and last frames
        Assert.InRange(MathF.Abs(total), (WrapPose.Turns - 0.25f) * MathF.Tau, (WrapPose.Turns + 0.05f) * MathF.Tau);
    }

    [Fact]
    public void TheStripGrowsWithTheHandAndNeverShrinksWhileTheUseRuns()
    {
        var player = NewPlayer(offhand: false);
        Assert.Equal(0, Pieces(player));
        var wound = 0f;
        var pieces = 0;
        Wind(player, offhand: false, 1f, () =>
        {
            Assert.True(player.Wrap.Wound >= wound, "the strip came off while the use ran");
            Assert.True(Pieces(player) >= pieces, "a plate of the strip vanished while the use ran");
            wound = player.Wrap.Wound;
            pieces = Pieces(player);
        });
        // Every turn is on before the use ends: the last stretch is the tug
        Assert.Equal(WrapPose.Turns, wound);
        Assert.True(pieces > 0);

        var before = 0f;
        for (var progress = 0f; progress <= 1f; progress += 0.001f)
        {
            Assert.True(WrapPose.WoundAt(progress) >= before);
            before = WrapPose.WoundAt(progress);
        }
        Assert.Equal(0f, WrapPose.WoundAt(0f));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheFadeAndTheBurstStartWithTheHealCueAndNotBefore(bool offhand)
    {
        var player = NewPlayer(offhand);
        var fire = new FireParticleSystem();
        var sounds = new WorldSounds(null, serverMode: true);
        void Emit() => player.Wrap.Emit(player, Eye, Yaw, 0f, 0f, fire, sounds, local: false);

        Wind(player, offhand, 1f, () =>
        {
            Emit();
            Assert.Equal(1f, player.Wrap.Opacity);
            Assert.False(player.Wrap.Healed);
            Assert.Empty(fire.Particles);
        });
        // Wound to its end and held: still nothing until the use takes effect
        Rest(player, 0.2f, Emit);
        Assert.Equal(1f, player.Wrap.Opacity);
        Assert.Empty(fire.Particles);
        // One soft sound per winding, and none of them is the cue
        Assert.Equal(WrapPose.Turns, sounds.Pending.Count);

        player.CompleteUseCharge();
        Assert.True(player.Wrap.Healed);
        Assert.Equal(offhand, player.Wrap.OnRightArm);
        Emit();
        Assert.NotEmpty(fire.Particles);
        var burst = fire.Particles.Count;
        // The aura stands round the healed body, not somewhere else
        Assert.All(fire.Particles, plus => Assert.True(Vector3.Distance(plus.Position, Eye) < PlayerRig.TotalHeight));

        var opacity = player.Wrap.Opacity;
        Assert.Equal(1f, opacity);
        player.Update(Dt, 0f);
        Assert.True(player.Wrap.Opacity < opacity, "the fade did not start with the cue");
        Rest(player, 2f, () =>
        {
            Emit();
            Assert.True(player.Wrap.Opacity <= opacity);
            opacity = player.Wrap.Opacity;
        });
        Assert.Equal(burst, fire.Particles.Count);
        Assert.Equal(0, Pieces(player));
        Assert.Equal(WrapPose.Turns, sounds.Pending.Count);
    }

    [Theory]
    [InlineData(0.25f)]
    [InlineData(0.5f)]
    [InlineData(0.75f)]
    [InlineData(0.95f)]
    public void LettingGoAnywhereUnwindsSmoothlyToRestWithNoCue(float share)
    {
        var player = NewPlayer(offhand: false);
        var idle = NewPlayer(offhand: false);
        var fire = new FireParticleSystem();
        var sounds = new WorldSounds(null, serverMode: true);
        var jumped = NoJump(player);
        var noJump = () =>
        {
            idle.Update(Dt, 0f);
            jumped();
        };
        Wind(player, offhand: false, share, noJump);
        var wound = player.Wrap.Wound;
        var heard = sounds.Pending.Count;

        player.CancelUseCharge();
        Rest(player, 1f, () =>
        {
            noJump();
            player.Wrap.Emit(player, Eye, Yaw, 0f, 0f, fire, sounds, local: false);
            Assert.True(player.Wrap.Wound <= wound, "the strip grew after the hold was let go");
            wound = player.Wrap.Wound;
            Assert.Equal(1f, player.Wrap.Opacity);
        });
        Assert.False(player.Wrap.Healed);
        Assert.False(player.Wrap.TakeHealCue());
        Assert.Empty(fire.Particles);
        Assert.Equal(heard, sounds.Pending.Count);
        Assert.Equal(0f, player.Wrap.Wound);
        Assert.Equal(0, Pieces(player));
        var after = Fists(player);
        var rest = Fists(idle);
        Assert.True(Vector3.Distance(after.Right, rest.Right) < 1e-3f);
        Assert.True(Vector3.Distance(after.Left, rest.Left) < 1e-3f);
    }

    [Fact]
    public void ASecondPressStartsFromNothingWoundWithoutAPop()
    {
        var player = NewPlayer(offhand: false);
        var noJump = NoJump(player);
        Wind(player, offhand: false, 0.6f, noJump);
        Assert.True(player.Wrap.Wound > 1f);
        player.CancelUseCharge();
        Rest(player, 2f * Dt, noJump);
        var left = player.Wrap.Wound;
        Assert.True(left > 0f);

        // Pressed again at once: what was left keeps coming off under the new use, which has wound nothing of its own
        var item = Bandage;
        player.StartUseCharge(item.UsePose, false, item.Id);
        var grew = false;
        var cleared = false;
        Wind(player, offhand: false, 1f, () =>
        {
            noJump();
            cleared |= player.Wrap.Wound == 0f;
            // Nothing is wound again before the old strip is off
            if (!cleared) Assert.True(player.Wrap.Wound <= left);
            else grew |= player.Wrap.Wound > 0f;
            left = MathF.Min(left, player.Wrap.Wound);
            Assert.False(player.Wrap.Healed);
        }, from: 0f);
        Assert.True(cleared, "the old strip never came off");
        Assert.True(grew);
        Assert.Equal(WrapPose.Turns, player.Wrap.Wound);
    }

    [Fact]
    public void ATimedHealThatIsNotEatenIsWoundOnAndNothingElseIs()
    {
        var wound = new List<string>();
        foreach (var item in ItemRegistry.All)
        {
            var timedHeal = item is HealItem && item.UseSeconds > 0f;
            if (item.UsePose == UsePose.Wrap) wound.Add(item.Name);
            if (timedHeal) Assert.True(item.UsePose is UsePose.Wrap or UsePose.Eat, $"{item.Name} heals over time with no pose of its own");
            else Assert.NotEqual(UsePose.Wrap, item.UsePose);
        }
        Assert.NotEmpty(wound);
    }

    [Fact]
    public void TheStripTakesTheLightestColorsOfTheItemItIsWoundFrom()
    {
        // A sprite of four grays and a transparent texel: the three lightest, lightest first, and never a blend
        byte[] pixels = [40, 40, 40, 255, 200, 200, 200, 255, 120, 120, 120, 255, 250, 250, 250, 255, 255, 0, 0, 0];
        var shades = WrapPalette.Lightest(pixels);
        Assert.Equal(WrapStrip.Shades, shades.Length);
        Assert.Equal(250, shades[0].R);
        Assert.Equal(200, shades[1].R);
        Assert.Equal(120, shades[2].R);
    }
}
