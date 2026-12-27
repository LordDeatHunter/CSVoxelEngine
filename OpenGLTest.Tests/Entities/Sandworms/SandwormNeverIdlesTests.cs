using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Sandworms;
using Xunit;

namespace VoxelEngine.Tests.Entities.Sandworms;

/// <summary>
/// A worm that has somebody to hunt never seems stuck: over every kind of ground and against every way of running it is
/// always going somewhere, or in the middle of a move whose length is bounded, and nothing of it is left hanging in the air.
/// Only its stand is exempt, which is meant to keep it in place (<see cref="SandwormStandTests"/>).
/// </summary>
public sealed class SandwormNeverIdlesTests
{
    public SandwormNeverIdlesTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 30f;
    private const float FightSeconds = 180f;

    // The longest any stretch may last in which the head stays about where it is: the longest standing move and a margin
    private const float IdleLimitSeconds = 3.5f;

    public static TheoryData<string, string> Fights()
    {
        var fights = new TheoryData<string, string>();
        foreach (var ground in (string[])["flat", "dunes", "cliffs", "water", "stone"])
        foreach (var target in (string[])["stands", "runs", "circles", "flees and returns", "airborne", "on a pillar", "blinks"])
            fights.Add(ground, target);
        return fights;
    }

    // The surface under a column and whether the worm may slide there
    private static (float SurfaceY, bool OnSand) GroundAt(string ground, float x, float z) => ground switch
    {
        "dunes" => (64f + MathF.Round(3f * MathF.Sin(x * 0.15f) * MathF.Cos(z * 0.13f)), true),
        "cliffs" => (((int)MathF.Floor(x / 9f) & 1) == 0 ? 64f : 82f, true),
        "water" => (60f, ((int)MathF.Floor((x + z) / 12f) & 1) == 0),
        "stone" => (64f, false),
        _ => (64f, true),
    };

    // Where the target is at a time, null while the worm has lost it
    private static Vector3? TargetAt(string behavior, float time, Func<float, float, float> surface)
    {
        var x = 20f;
        var z = 0f;
        var lift = 0f;
        switch (behavior)
        {
            case "runs": x += time * 5.5f % 160f; break;
            case "circles": x = MathF.Cos(time * 0.6f) * 9f; z = MathF.Sin(time * 0.6f) * 9f; break;
            case "flees and returns": x = 8f + 50f * MathF.Abs(MathF.Sin(time * 0.1f)); break;
            case "airborne": lift = 14f; break;
            case "on a pillar": lift = 9f; break;
            case "blinks" when time % 9f > 5f: return null;
        }
        return new Vector3(x, surface(x, z) + 1f + lift, z);
    }

    [Theory]
    [MemberData(nameof(Fights))]
    public void AWormWithATargetIsNeverStillForLong(string ground, string behavior)
    {
        foreach (var health in (float[])[1f, 0.3f])
        {
            var random = new Random(7);
            var worm = new Sandworm(EntityRegistry.Require(Sandworm.EntityName), new Vector3(0f, 59f, 0f), 0f, random.NextSingle);
            worm.Brain.SkipThump();
            worm.Brain.Aggression = 1f - health;
            worm.Brain.CanCall = true;
            worm.Brain.Enraged = health <= SandwormConfig.EnrageShare;
            var anchor = worm.Position;
            var still = 0f;
            for (var time = 0f; time < FightSeconds; time += Dt)
            {
                var target = TargetAt(behavior, time, (x, z) => GroundAt(ground, x, z).SurfaceY);
                worm.Update(Dt, target, (x, z) => GroundAt(ground, x, z));
                if (SandwormColumn.Holds(worm.Phase)) (still, anchor) = (0f, worm.Position);
                still = Vector3.Distance(worm.Position, anchor) > 1.5f ? 0f : still + Dt;
                if (still <= 0f) anchor = worm.Position;
                Assert.True(still < IdleLimitSeconds,
                    $"{ground}, {behavior}: still for {still:0.0} s in {worm.Phase} at {time:0.0} s");
                Assert.False(worm.Brain.IsFinished, $"{ground}, {behavior}: gave up at {time:0.0} s");
            }
        }
    }

    [Fact]
    public void TwoMovesThatHoldTheHeadInPlaceNeverFollowEachOther()
    {
        var random = new Random(3);
        var worm = new Sandworm(EntityRegistry.Require(Sandworm.EntityName), new Vector3(0f, 59f, 0f), 0f, random.NextSingle);
        worm.Brain.SkipThump();
        worm.Brain.Aggression = 0.6f;
        var stood = float.MinValue;
        for (var time = 0f; time < FightSeconds; time += Dt)
        {
            var before = worm.Brain.StandsStill;
            worm.Update(Dt, TargetAt("circles", time, (_, _) => 64f), (_, _) => (64f, true));
            if (before) stood = time;
            if (!worm.Brain.StandsStill || before) continue;
            Assert.True(time - stood >= SandwormConfig.RoamBetweenStandsSeconds - 2f * Dt,
                $"{worm.Phase} started {time - stood:0.00} s after the last standing move");
        }
    }

    [Fact]
    public void ABodyLeftInTheAirByAHeadThatStoppedComesDownToTheSand()
    {
        const float ground = 64f;
        var chain = new SandwormChain(new Vector3(0f, 60f, 0f), Vector3.UnitZ);
        for (var i = 1; i < chain.Count; i++) chain.Set(i, new Vector3(0f, ground + 6f, -2.5f * i));
        var heights = new float[chain.Count];
        Array.Fill(heights, ground);
        for (var time = 0f; time < 2f; time += Dt) SandwormPosture.Shape(chain,
            new SandwormStance(SandwormPhase.Dig, time, 0f, Vector3.Zero), heights, Dt);
        for (var i = 1; i < chain.Count; i++)
            Assert.True(chain[i].Y <= SandwormPosture.RestOn(ground, i) + 1f, $"segment {i} hangs at {chain[i].Y}");
    }

    [Fact]
    public void ABreachFromDeepUnderARiseStillClearsIt()
    {
        var brain = new SandwormBrain(0f, () => 1f);
        brain.SkipThump();
        var head = new Vector3(0f, 64f - SandwormConfig.BurrowDepthBlocks, 0f);
        // It dug in from low ground and comes up under a rise 16 blocks high
        const float rise = 80f;
        var top = head.Y;
        for (var time = 0f; time < 8f && brain.Phase != SandwormPhase.Air; time += Dt)
        {
            brain.Update(Dt, new SandwormSenses(head, new Vector3(1f, rise + 1f, 0f), rise, true));
            head += brain.Velocity * Dt;
        }
        for (var time = 0f; time < 3f && brain.Phase == SandwormPhase.Air; time += Dt)
        {
            top = MathF.Max(top, head.Y);
            brain.Update(Dt, new SandwormSenses(head, new Vector3(1f, rise + 1f, 0f), rise, true));
            head += brain.Velocity * Dt;
        }
        Assert.True(top > rise + SandwormConfig.BreachClearBlocks, $"it only reached {top}");
    }

    [Fact]
    public void AWormWithNobodyLeftProwlsInsteadOfStandingStill()
    {
        var brain = new SandwormBrain(0f, () => 1f);
        brain.SkipThump();
        var head = new Vector3(0f, 59f, 0f);
        var traveled = 0f;
        for (var time = 0f; time < SandwormConfig.RetreatAfterSeconds * 0.8f; time += Dt)
        {
            brain.Update(Dt, new SandwormSenses(head, null, 64f, true));
            traveled += brain.Velocity.Length() * Dt;
            head += brain.Velocity * Dt;
        }
        Assert.Equal(SandwormPhase.Dig, brain.Phase);
        Assert.True(traveled > SandwormConfig.ProwlRadiusBlocks, $"it went {traveled} blocks");
    }
}
