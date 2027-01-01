using System;
using System.Numerics;
using VoxelEngine.Entities.Sandworms;
using Xunit;

namespace VoxelEngine.Tests.Entities.Sandworms;

public class SandwormBrainTests
{
    private const float Dt = 1f / 60f;

    // Drives a brain the way the manager will: senses in, velocity out, the head moved by it.
    private sealed class Sim
    {
        public Vector3 Head = new(0, 64 - SandwormConfig.BurrowDepthBlocks, 0);
        public float Ground = 64f;
        public bool OnSand = true;
        public readonly SandwormBrain Brain;

        public Sim(float roll = 0.5f) => Brain = new SandwormBrain(0f, () => roll);

        public void Step()
        {
            Brain.Update(Dt, new SandwormSenses(Head, null, Ground, OnSand));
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

        public bool RunUntilPhase(SandwormPhase phase, float maxSeconds = 30f) =>
            RunUntil(() => Brain.Phase == phase, maxSeconds);
    }

    [Fact]
    public void WithNoTargetItEventuallyRetreatsAndFinishes()
    {
        var sim = new Sim();
        sim.RunUntilPhase(SandwormPhase.Dig);
        Assert.True(sim.RunUntilPhase(SandwormPhase.Retreat, SandwormConfig.RetreatAfterSeconds + 2f));
        Assert.False(sim.Brain.IsFinished);
        Assert.True(sim.RunUntil(() => sim.Brain.IsFinished, 10f));
    }
}
