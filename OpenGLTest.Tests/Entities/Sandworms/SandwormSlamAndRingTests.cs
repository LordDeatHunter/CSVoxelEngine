using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.Sandworms;
using Xunit;

namespace VoxelEngine.Tests.Entities.Sandworms;

/// <summary>
/// The rest of the worm's moves (plans/COMBAT.md CB-13): a target by the body as a dash ends draws a telegraphed tail
/// slam that lands once on where it stood, and an enraged worm circles its target and closes a ring of eruptions on it
/// that always leaves the same gap open.
/// </summary>
public sealed class SandwormSlamAndRingTests
{
    private const float Dt = 1f / 60f;
    private const float Ground = 64f;

    // Drives a brain as the manager does, with the tail trailing a fixed distance behind the head
    private sealed class Sim
    {
        public Vector3 Head = new(0f, Ground - SandwormConfig.BurrowDepthBlocks, 0f);
        public Vector3? Target;
        public Vector3 Tail;
        public bool OnSand = true;
        public readonly SandwormBrain Brain;

        public Sim(float roll) => Brain = new SandwormBrain(0f, () => roll);

        public void Step()
        {
            Brain.Update(Dt, new SandwormSenses(Head, Target, Ground, OnSand, default, Tail));
            Head += Brain.Velocity * Dt;
        }

        public bool RunUntil(Func<bool> done, float maxSeconds)
        {
            for (var t = 0f; t < maxSeconds; t += Dt)
            {
                if (done()) return true;
                Step();
            }
            return done();
        }
    }

    private static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);

    // A worm that breached, slid and has just run out of sand, with the target standing where given
    private static Sim EndOfDash(Vector3 target, Vector3 tail)
    {
        // Roll 0: a slide at the apex (no spit or ridge with the target this close)
        var sim = new Sim(0f) { Target = new Vector3(3f, Ground + 1.6f, 0f) };
        sim.Brain.SkipThump();
        Assert.True(sim.RunUntil(() => sim.Brain.Phase == SandwormPhase.Dash, 30f), "the worm never slid");
        sim.Target = target;
        sim.Tail = tail;
        sim.OnSand = false;
        sim.Step();
        Assert.Equal(SandwormPhase.Dig, sim.Brain.Phase);
        return sim;
    }

    [Fact]
    public void ATargetByTheBodyAsADashEndsDrawsATailSlamThatLandsOnceWhereItStood()
    {
        var tail = new Vector3(-10f, Ground, 0f);
        var target = tail + new Vector3(2f, 1.6f, 1f);
        var sim = EndOfDash(target, tail);
        sim.Step();
        Assert.Equal(SandwormPhase.TailSlam, sim.Brain.Phase);
        var point = sim.Brain.SurfacePoint;
        Assert.Equal(Flat(target), Flat(point));

        // The warning grows before the blow, and the blow lands once, where the target stood when it began
        sim.Target = target + new Vector3(5f, 0f, 0f);
        var lastTelegraph = 0f;
        var landings = new List<Vector3>();
        Assert.True(sim.RunUntil(() =>
        {
            if (sim.Brain.TakeTailSlam(out var at)) landings.Add(at);
            if (landings.Count == 0)
            {
                Assert.True(sim.Brain.Telegraph >= lastTelegraph, "the slam's warning fell before it landed");
                lastTelegraph = sim.Brain.Telegraph;
            }
            return sim.Brain.Phase != SandwormPhase.TailSlam;
        }, SandwormConfig.TailSlamWindupSeconds + SandwormConfig.TailSlamRecoverSeconds + 1f));
        Assert.Equal(point, Assert.Single(landings));
        Assert.Equal(SandwormPhase.Dig, sim.Brain.Phase);
    }

    [Fact]
    public void ATargetFarFromTheTailDrawsNoSlam()
    {
        var tail = new Vector3(-10f, Ground, 0f);
        var sim = EndOfDash(tail + new Vector3(SandwormConfig.TailSlamReachBlocks + 3f, 1.6f, 0f), tail);
        sim.Step();
        Assert.NotEqual(SandwormPhase.TailSlam, sim.Brain.Phase);
    }

    [Fact]
    public void OnlyAnEnragedWormCirclesItsTarget()
    {
        var calm = new Sim(1f) { Target = new Vector3(10f, Ground + 1.6f, 0f) };
        calm.Brain.SkipThump();
        calm.Step();
        Assert.NotEqual(SandwormPhase.Circle, calm.Brain.Phase);

        var enraged = new Sim(1f) { Target = new Vector3(10f, Ground + 1.6f, 0f) };
        enraged.Brain.Enraged = true;
        enraged.Brain.SkipThump();
        enraged.Step();
        Assert.Equal(SandwormPhase.Circle, enraged.Brain.Phase);
    }

    [Fact]
    public void AnEnragedWormCirclesThenClosesARingWhoseGapFacesItsHeading()
    {
        var target = new Vector3(10f, Ground + 1.6f, 0f);
        var sim = new Sim(0.3f) { Target = target };
        sim.Brain.Enraged = true;
        sim.Brain.SkipThump();
        sim.Step();
        Assert.Equal(SandwormPhase.Circle, sim.Brain.Phase);

        // It goes round the target, not toward it
        sim.RunUntil(() => sim.Brain.PhaseSeconds >= SandwormConfig.CircleSeconds * 0.5f, SandwormConfig.CircleSeconds);
        var reach = Flat(sim.Head - target).Length();
        Assert.True(MathF.Abs(reach - SandwormConfig.CircleRadiusBlocks) < 2f, $"circling {reach} blocks out");

        Assert.True(sim.RunUntil(() => sim.Brain.Phase == SandwormPhase.Ring, SandwormConfig.CircleSeconds + 1f));
        var ring = Assert.IsType<SandRing>(sim.Brain.Ring);
        Assert.Equal(sim.Brain.Heading, ring.GapYaw);
        Assert.Equal(Flat(target), Flat(ring.Center));

        // Every eruption leaves the gap open, and the ring's end hands the worm back to its dig
        var bursts = new List<Vector3>();
        Assert.True(sim.RunUntil(() =>
        {
            bursts.AddRange(sim.Brain.SandBursts);
            return sim.Brain.Phase != SandwormPhase.Ring;
        }, 20f));
        Assert.NotEmpty(bursts);
        foreach (var burst in bursts)
        {
            var away = burst - ring.Center;
            Assert.False(SandRing.InGap(MathF.Atan2(away.X, away.Z), ring.GapYaw), "a ring point erupted in its gap");
        }
        Assert.Equal(SandwormPhase.Dig, sim.Brain.Phase);
    }

    [Fact]
    public void ARingClosesInMarkingEachRingBeforeItEruptsAndEruptsEveryPointOnce()
    {
        var ring = new SandRing(Vector3.Zero, 1.2f);
        var lastRadius = float.MaxValue;
        for (var step = 0; step < ring.Steps; step++)
        {
            var radius = Flat(ring.RingAt(step)[0]).Length();
            Assert.True(radius < lastRadius, "a later ring is not tighter");
            lastRadius = radius;
            Assert.All(ring.RingAt(step), p => Assert.False(SandRing.InGap(MathF.Atan2(p.X, p.Z), ring.GapYaw)));
        }

        var markedAt = new Dictionary<Vector3, float>();
        var erupted = new HashSet<Vector3>();
        var marks = new List<Vector3>();
        var bursts = new List<Vector3>();
        for (var t = 0f; !ring.Done && t < 30f; t += Dt)
        {
            marks.Clear();
            bursts.Clear();
            ring.Tick(Dt, marks, bursts);
            foreach (var mark in marks) markedAt.TryAdd(mark, t);
            foreach (var burst in bursts)
            {
                Assert.True(markedAt.TryGetValue(burst, out var at), "a point erupted unmarked");
                Assert.True(t - at >= SandwormConfig.RingDelaySeconds - 2 * Dt, "a point erupted with no warning");
                Assert.True(erupted.Add(burst), "a point erupted twice");
            }
        }

        Assert.True(ring.Done);
        var total = 0;
        for (var step = 0; step < ring.Steps; step++) total += ring.RingAt(step).Count;
        Assert.Equal(total, erupted.Count);
    }
}
