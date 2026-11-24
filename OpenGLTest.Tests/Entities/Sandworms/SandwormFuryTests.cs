using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Entities.Sandworms;

/// <summary>
/// The reworked worm (plans/COMBAT.md CB-9): it grows more dangerous the less health it has, outruns a sprint even calm,
/// digs toward and breaches ahead of a running target rather than where it stood, and its sand ridge marks each point
/// before that point erupts, every point once.
/// </summary>
public sealed class SandwormFuryTests
{
    private const float Dt = 1f / 60f;

    [Fact]
    public void ItsFuryMovesEveryNumberFromCalmTowardFurious()
    {
        var brain = new SandwormBrain(0f, () => 1f);
        var calm = brain.Furious(SandwormConfig.DigSpeed, SandwormConfig.DigSpeedMax);
        brain.Aggression = 0.5f;
        var half = brain.Furious(SandwormConfig.DigSpeed, SandwormConfig.DigSpeedMax);
        brain.Aggression = 1f;
        var furious = brain.Furious(SandwormConfig.DigSpeed, SandwormConfig.DigSpeedMax);
        Assert.True(calm < half && half < furious);
        Assert.True(brain.Furious(SandwormConfig.SpitCooldownSeconds, SandwormConfig.SpitCooldownMinSeconds)
                    < SandwormConfig.SpitCooldownSeconds);
    }

    [Fact]
    public void EvenCalmItOutrunsASprint()
    {
        var sprint = PlayerPhysics.BaseSpeed * PlayerPhysics.SprintMultiplier;
        Assert.True(SandwormConfig.DigSpeed > sprint);
        Assert.True(SandwormConfig.AirSpeed > sprint);
        Assert.True(SandwormConfig.DashSpeed > sprint);
    }

    [Fact]
    public void ItBreachesAheadOfARunningTarget()
    {
        // Roll 1: no spit, no ridge; the target runs +X past the worm's nose
        var brain = new SandwormBrain(0f, () => 1f);
        brain.SkipThump();
        var head = new Vector3(0f, -5f, 0f);
        var target = new Vector3(3f, 1.6f, 0f);
        var running = new Vector3(8f, 0f, 0f);
        brain.Update(Dt, new SandwormSenses(head, target, 0f, true, running));
        Assert.True(brain.HasLockedPoint, "a target this close is locked");
        Assert.True(brain.LockedPoint.X > target.X, "the breach point is not ahead of the running target");

        var standing = new SandwormBrain(0f, () => 1f);
        standing.SkipThump();
        standing.Update(Dt, new SandwormSenses(head, target, 0f, true));
        Assert.Equal(target.X, standing.LockedPoint.X, 3);
    }

    [Fact]
    public void ARidgeMarksEachPointBeforeItEruptsAndEruptsEveryPointOnce()
    {
        var ridge = new SandRidge(Vector3.Zero, Vector3.UnitX);
        var marked = new List<Vector3>();
        var bursts = new List<Vector3>();
        var markedAt = new Dictionary<Vector3, float>();
        var erupted = 0;
        for (var t = 0f; !ridge.Done && t < 30f; t += Dt)
        {
            marked.Clear();
            bursts.Clear();
            ridge.Tick(Dt, marked, bursts);
            foreach (var point in marked) markedAt[point] = t;
            foreach (var point in bursts)
            {
                Assert.True(markedAt.TryGetValue(point, out var at), "a point erupted before it was marked");
                Assert.True(t - at >= SandwormConfig.RidgeDelaySeconds - 2 * Dt, "a point erupted with no warning");
                Assert.True(markedAt.Remove(point), "a point erupted twice");
                erupted++;
            }
        }
        Assert.True(ridge.Done);
        Assert.Empty(markedAt);
        Assert.NotEmpty(ridge.Points);
        Assert.Equal(ridge.Points.Count, erupted);
    }
}
