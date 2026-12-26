using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.Sandworms.Moves;
using VoxelEngine.Particles.Telegraphs;
using Xunit;

namespace VoxelEngine.Tests.Entities.Sandworms;

/// <summary>
/// The worm's later set pieces: the leap comes down where it marked and arches over what stands between, the coil lays a
/// wall with a gap round its target and strikes whoever stayed inside, the call brings its scarabs once and only when they
/// may come, the globs go to the marked spots, and a worm driven into its rage in the middle of a hunt roars once.
/// </summary>
public sealed class SandwormSetPiecesTests
{
    public SandwormSetPiecesTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private const float Ground = 64f;

    private static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);

    private static Sandworm Digging(bool enraged = false)
    {
        var worm = new Sandworm(EntityRegistry.Require(Sandworm.EntityName),
            new Vector3(0f, Ground - SandwormConfig.BurrowDepthBlocks, 0f), 0f, () => 1f);
        worm.Brain.Enraged = enraged;
        worm.Brain.SkipThump();
        return worm;
    }

    // Steps the worm against a target until the condition holds; false when it never did
    private static bool Run(Sandworm worm, Func<Vector3?> target, float seconds, Func<bool> done)
    {
        for (var t = 0f; t < seconds; t += Dt)
        {
            worm.Update(Dt, target(), (_, _) => (Ground, true));
            if (done()) return true;
        }
        return false;
    }

    private static Sandworm Started(SandwormPhase move, Vector3 target, bool enraged = false, bool scarabs = false)
    {
        var worm = Digging(enraged);
        worm.Brain.CanCall = scarabs;
        worm.Brain.Order(move);
        Assert.True(Run(worm, () => target, 5f, () => worm.Phase == move), $"{move} never began");
        return worm;
    }

    [Fact]
    public void ALeapGoesOverWhatStandsBetweenAndComesDownWhereItMarked()
    {
        var target = new Vector3(0f, Ground, 16f);
        var worm = Started(SandwormPhase.Leap, target);
        var marked = Vector3.Zero;
        var top = float.MinValue;
        var landed = Vector3.Zero;
        Assert.True(Run(worm, () => target, 6f, () =>
        {
            if (worm.Phase == SandwormPhase.Leap)
            {
                marked = worm.SurfacePoint;
                // Half way there the arch is over a standing player's head
                if (MathF.Abs(worm.Position.Z - marked.Z * 0.5f) < 1f) top = MathF.Max(top, worm.Position.Y);
            }
            return worm.Brain.TakeDiveImpact(out landed);
        }), "it never came down");
        Assert.True(top > Ground + 2f + SandwormConfig.HeadRadiusBlocks, $"it crossed at only {top - Ground} blocks");
        Assert.True(Flat(landed - marked).Length() < SandwormConfig.DiveShockRadius * 0.5f, $"it came down at {landed}, not {marked}");
        Assert.True(landed.Y == Ground && worm.Phase == SandwormPhase.Dig);
    }

    [Fact]
    public void ALeapHurtsOnlyInTheAir()
    {
        var worm = Started(SandwormPhase.Leap, new Vector3(0f, Ground, 16f));
        Assert.Equal(SandwormContact.None, worm.Brain.Contact);
        Assert.True(Run(worm, () => new Vector3(0f, Ground, 16f), 3f,
            () => worm.Phase == SandwormPhase.Leap && worm.Brain.Contact == SandwormContact.Chomp));
        Assert.True(worm.PhaseSeconds >= SandwormConfig.LeapWindupSeconds);
    }

    [Fact]
    public void ACoilWallsItsTargetInWithAGapAndThenStrikesFromBelow()
    {
        var target = new Vector3(0f, Ground, 9f);
        var worm = Started(SandwormPhase.Coil, target, enraged: true);
        var narrowest = float.MaxValue;
        Assert.True(Run(worm, () => target, SandwormConfig.CoilSeconds + 1f, () =>
        {
            if (worm.Phase != SandwormPhase.Coil) return true;
            if (worm.PhaseSeconds < SandwormConfig.CoilSeconds * 0.8f) return false;
            for (var i = 0; i < worm.Chain.Count; i++)
            {
                Assert.True(worm.IsExposed(i), $"segment {i} of the wall is under the sand");
                Assert.True(Flat(worm.Chain[i] - target).Length() > SandwormConfig.CoilEndRadiusBlocks - 2f,
                    $"segment {i} lies on the target");
            }
            narrowest = MathF.Min(narrowest, Flat(worm.Chain[0] - worm.Chain[^1]).Length());
            return false;
        }), "the coil never ended");
        // The way out: the head never closes on the tail
        Assert.True(narrowest > SandwormConfig.HeadRadiusBlocks * 2f, $"the gap was {narrowest} blocks");
        Assert.True(worm.Brain.HasLockedPoint, "whoever stayed inside is struck at");
    }

    [Fact]
    public void ACoilWhoseTargetGotAwayIsBrokenOff()
    {
        var target = new Vector3(0f, Ground, 9f);
        var worm = Started(SandwormPhase.Coil, target, enraged: true);
        target = new Vector3(0f, Ground, 9f + SandwormConfig.CoilEscapeBlocks * 2f);
        Assert.True(Run(worm, () => target, 1f, () => worm.Phase == SandwormPhase.Dig));
        Assert.False(worm.Brain.HasLockedPoint);
    }

    [Fact]
    public void ACallBringsItsScarabsOnceAfterItsWarningAndNoneWhenTheyMayNotCome()
    {
        foreach (var may in new[] { true, false })
        {
            var target = new Vector3(0f, Ground, 10f);
            var worm = Started(SandwormPhase.Call, target, scarabs: may);
            var calls = 0;
            var marks = new List<GroundMark>();
            var warned = false;
            Run(worm, () => target, SandwormConfig.CallSeconds + 1f, () =>
            {
                if (calls == 0 && worm.Phase == SandwormPhase.Call)
                {
                    marks.Clear();
                    SandwormGroundMarks.Collect(worm, marks);
                    warned |= marks.Count > 0;
                }
                if (worm.Brain.TakeCall()) calls++;
                return worm.Phase == SandwormPhase.Dig;
            });
            Assert.Equal(may ? 1 : 0, calls);
            Assert.Equal(may, warned);
        }
    }

    [Fact]
    public void AWormRearsItsHeadOverItsBodyToCall()
    {
        var target = new Vector3(0f, Ground, 10f);
        var worm = Started(SandwormPhase.Call, target);
        Assert.True(Run(worm, () => target, SandwormConfig.CallSeconds, () => worm.PhaseSeconds > SandwormConfig.CallSeconds * 0.8f));
        for (var i = 1; i < 4; i++) Assert.True(worm.Chain[i].Y < worm.Chain[i - 1].Y, $"segment {i} is not under the one ahead");
        for (var i = 6; i < worm.Chain.Count; i++)
            Assert.True(worm.Chain[i].Y <= SandwormPosture.RestOn(Ground, i) + 1f, $"segment {i} hangs in the air");
    }

    [Fact]
    public void TheGlobsGoToTheMarkedSpotsMoreOfThemEnraged()
    {
        var thrown = new List<int>();
        foreach (var enraged in new[] { false, true })
        {
            var target = new Vector3(0f, Ground, 12f);
            var worm = Started(SandwormPhase.Quicksand, target, enraged);
            var point = worm.SurfacePoint;
            var yaw = worm.SurfaceYaw;
            var spots = new List<Vector3>();
            Run(worm, () => target, 4f, () =>
            {
                worm.Brain.TakeGlobs(spots);
                return worm.Phase == SandwormPhase.Dig;
            });
            for (var i = 0; i < spots.Count; i++) Assert.Equal(QuicksandMove.SpotOf(point, yaw, i), spots[i]);
            thrown.Add(spots.Count);
        }
        Assert.True(thrown[0] > 0 && thrown[1] > thrown[0]);
    }

    [Fact]
    public void TheTailRisesOverTheMarkedPointAndComesDownOnIt()
    {
        var worm = Digging();
        worm.Brain.Order(SandwormPhase.TailSlam);
        Vector3 Beside() => worm.Chain[^1] with { Y = Ground } + new Vector3(2f, 0f, 1f);
        var target = Beside();
        Assert.True(Run(worm, () => target = worm.Phase == SandwormPhase.TailSlam ? target : Beside(), 5f,
            () => worm.Phase == SandwormPhase.TailSlam));
        var highest = float.MinValue;
        var landed = false;
        Run(worm, () => target, 2f, () =>
        {
            highest = MathF.Max(highest, worm.Chain[^1].Y);
            landed = worm.Brain.TakeTailSlam(out _);
            return landed;
        });
        Assert.True(landed);
        Assert.True(highest > Ground + 3f, $"the tail rose only to {highest - Ground}");
        Assert.True(Vector3.Distance(worm.Chain[^1], worm.SurfacePoint) < SandwormConfig.TailSlamRadius + 1f,
            $"the tail came down at {worm.Chain[^1]}, not {worm.SurfacePoint}");
    }

    [Fact]
    public void ARageThatStartsInTheHuntIsRoaredAtOnceAndOneItCameWithIsNot()
    {
        foreach (var before in new[] { true, false })
        {
            var worm = Digging(enraged: before);
            // Far off, where no other move but the spit is wanted
            var target = new Vector3(0f, Ground, 200f);
            Run(worm, () => target, 1f, () => false);
            worm.Brain.Enraged = true;
            var roars = 0;
            var last = worm.Phase;
            Run(worm, () => target, 8f, () =>
            {
                if (worm.Phase == SandwormPhase.Call && last != SandwormPhase.Call) roars++;
                last = worm.Phase;
                return false;
            });
            Assert.Equal(before ? 0 : 1, roars);
        }
    }
}
