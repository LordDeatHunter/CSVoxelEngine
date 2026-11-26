using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Tower;
using Xunit;

namespace VoxelEngine.Tests.Entities.TowerMobs;

/// <summary>
/// The Skeleton King's mechanics of plans/PROGRESSION.md PR-9: the eruption from phase 2 and the rain in phase 3, an
/// eruption's points crack before they burst and all burst in order along its line, a rain marks the same spots for
/// the same seed and falls once after its delay, a warded king takes a share of a blow, and the slam's shockwave spares
/// a target in the air at the impact.
/// </summary>
public sealed class SkeletonKingMechanicsTests
{
    public SkeletonKingMechanicsTests() => TestContent.EnsureLoaded();

    private const float Phase1 = 1f;
    private const float Phase2 = 0.5f;
    private const float Phase3 = 0.2f;
    private const float Dt = 1f / 60f;

    private static float InEruptionBand =>
        (MobConfig.SkeletonKingEruptionMinRange + MobConfig.SkeletonKingEruptionMaxRange) * 0.5f;

    private static void Rest(SkeletonKingBrain brain) => brain.Tick(60f);

    [Fact]
    public void TheBlockRiseComesInEveryPhaseFromTheGroundAndTheRainInPhaseThree()
    {
        for (var phase = 1; phase <= 3; phase++)
            Assert.True(SkeletonKingBrain.Eligible(SkeletonKingAttack.Eruption, phase, InEruptionBand, false, false, true));
        Assert.False(SkeletonKingBrain.Eligible(SkeletonKingAttack.Eruption, 1, InEruptionBand, false, false, false));
        Assert.False(SkeletonKingBrain.Eligible(SkeletonKingAttack.Rain, 2, InEruptionBand, false, false, true));
        Assert.True(SkeletonKingBrain.Eligible(SkeletonKingAttack.Rain, 3, InEruptionBand, false, false, true));

        // A picked eruption waits for its cooldown
        var brain = new SkeletonKingBrain(() => 0f);
        brain.Observe(Phase2);
        Rest(brain);
        var picked = new System.Collections.Generic.List<SkeletonKingAttack>();
        for (var i = 0; i < 6; i++) picked.Add(brain.Choose(InEruptionBand, false, false, true));
        Assert.True(picked.FindAll(a => a == SkeletonKingAttack.Eruption).Count <= 1);
    }

    [Fact]
    public void AnEruptionsPointsCrackBeforeTheyBurstAndAllBurstInOrder()
    {
        var eruption = new BoneEruption(Vector3.Zero, Vector3.UnitX);
        var cracks = new List<Vector3>();
        var bursts = new List<Vector3>();
        var firstCrack = -1f;
        var firstBurst = -1f;
        for (var t = 0f; !eruption.Done && t < 30f; t += Dt)
        {
            eruption.Tick(Dt, cracks, bursts);
            if (firstCrack < 0f && cracks.Count > 0) firstCrack = t;
            if (firstBurst < 0f && bursts.Count > 0) firstBurst = t;
            Assert.True(bursts.Count <= cracks.Count);
        }
        Assert.True(eruption.Done);
        Assert.Equal(BoneEruption.PointCount, bursts.Count);
        Assert.Equal(cracks, bursts);
        Assert.True(firstBurst - firstCrack >= MobConfig.SkeletonKingEruptionTelegraphSeconds - 2 * Dt);
        // Along its line, nearest first
        for (var i = 1; i < bursts.Count; i++)
            Assert.True(bursts[i].X > bursts[i - 1].X);
    }

    [Fact]
    public void ABlockRiseRunsOneLinePerPhaseOneStraightAheadWithOpenGroundBetween()
    {
        var forward = Vector3.UnitX;
        for (var phase = 1; phase <= 3; phase++)
        {
            for (var seed = 0; seed < 2; seed++)
            {
                var lines = BoneEruption.LineDirections(forward, phase, seed);
                Assert.Equal(phase, lines.Length);
                Assert.Contains(lines, d => Vector3.Distance(d, forward) < 1e-4f);
                // At the far end every two lines stand apart by more than a burst's reach on each side: a gap to stand in
                var rise = new BoneEruption(Vector3.Zero, lines);
                var last = BoneEruption.PointCount - 1;
                for (var a = 0; a < lines.Length; a++)
                for (var b = a + 1; b < lines.Length; b++)
                    Assert.True(Vector3.Distance(rise.PointAt(a, last), rise.PointAt(b, last))
                                > 2f * MobConfig.SkeletonKingEruptionRadius);
            }
        }
        // The same seed picks the same side (a client's mirror agrees)
        Assert.Equal(BoneEruption.LineDirections(forward, 2, 5), BoneEruption.LineDirections(forward, 2, 5));
    }

    [Fact]
    public void AMultiLineRiseBurstsEveryLineAtEachStep()
    {
        var lines = BoneEruption.LineDirections(Vector3.UnitZ, 3, 0);
        var rise = new BoneEruption(Vector3.Zero, lines);
        var cracks = new List<Vector3>();
        var bursts = new List<Vector3>();
        for (var t = 0f; !rise.Done && t < 30f; t += Dt) rise.Tick(Dt, cracks, bursts);
        Assert.Equal(lines.Length * BoneEruption.PointCount, bursts.Count);
        for (var l = 0; l < lines.Length; l++)
            Assert.Contains(rise.PointAt(l, BoneEruption.PointCount - 1), bursts);
    }

    [Fact]
    public void ARainMarksTheSameSpotsForTheSameSeedAndFallsOnceAfterItsDelay()
    {
        var home = new Vector3(10f, 5f, 10f);
        var rain = new BoneRain(home, 7);
        Assert.Equal(new BoneRain(home, 7).Points, rain.Points);
        Assert.NotEqual(new BoneRain(home, 8).Points, rain.Points);
        Assert.All(rain.Points, p => Assert.True(Vector3.Distance(p, home) <= MobConfig.SkeletonKingRainRadius + 1e-3f));

        Assert.False(rain.Tick(MobConfig.SkeletonKingRainDelaySeconds * 0.5f));
        Assert.True(rain.Tick(MobConfig.SkeletonKingRainDelaySeconds));
        Assert.True(rain.Done);
        Assert.False(rain.Tick(1f));
    }

    [Fact]
    public void AWardedKingTakesAShareOfABlow()
    {
        var feet = new Vector3(8.5f, 1f, 8.5f);
        var king = new SkeletonKing(EntityRegistry.Require(SkeletonKing.EntityName),
            feet + new Vector3(0f, MobConfig.SkeletonKingHeight * 0.5f, 0f), SkeletonKingHome.Unbound(feet), spawnIn: false);
        Assert.Equal(100, king.ScaleDamage(100, Vector3.Zero));
        king.Warded = true;
        Assert.True(king.ScaleDamage(100, Vector3.Zero) < 100);
        Assert.True(king.ScaleDamage(1, Vector3.Zero) >= 1);
    }

    [Fact]
    public void TheSlamsShockwaveSparesATargetInTheAirAtTheImpact()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var manager = new SkeletonKingManager(EntityRegistry.Require(SkeletonKing.EntityName));
        var drops = new DropManager();
        var feet = new Vector3(8.5f, 1f, 8.5f);
        manager.Spawn(feet + new Vector3(0f, MobConfig.SkeletonKingHeight * 0.5f, 0f),
            new SkeletonKingHome((3, -2), feet, 20f), spawnIn: false);
        var reach = MobConfig.SkeletonKingSlamTriggerReach * 0.5f;
        var grounded = new StubTarget(StubTarget.EyeAt(feet + new Vector3(reach, 0f, 0f)));
        var jumping = new StubTarget(StubTarget.EyeAt(feet + new Vector3(-reach, 0f, 0f))) { IsGrounded = false };
        IMobTarget[] targets = [grounded, jumping];

        for (var i = 0; i < (int)(4f / Dt) && grounded.DamageTaken < MobConfig.SkeletonKingSlamDamage; i++)
            manager.Update(Dt, chunks, drops, targets);

        Assert.True(grounded.DamageTaken >= MobConfig.SkeletonKingSlamDamage, "the slam never landed");
        // Only stray shrapnel can reach the jumper, never the shockwave
        Assert.True(jumping.DamageTaken < MobConfig.SkeletonKingSlamDamage);
    }
}
