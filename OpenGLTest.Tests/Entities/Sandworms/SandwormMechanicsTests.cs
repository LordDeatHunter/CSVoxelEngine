using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Sandworms;
using Xunit;

namespace VoxelEngine.Tests.Entities.Sandworms;

/// <summary>
/// The sandworm's mechanics of plans/PROGRESSION.md PR-10: its plated body turns most of a blow aside while the head
/// and the tail take it whole, a dig at range surfaces to spit its blasts and digs on, a dive reports where it went
/// under for the shockwave, and an enraged dive locks straight back onto the target.
/// </summary>
public sealed class SandwormMechanicsTests
{
    public SandwormMechanicsTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private const float Ground = 10f;

    private static Sandworm WormInOpenAir()
    {
        var worm = new Sandworm(EntityRegistry.Require(Sandworm.EntityName), new Vector3(0.5f, 200f, 0.5f));
        worm.Update(Dt, null, (_, _) => (Ground, true));
        return worm;
    }

    [Fact]
    public void ThePlatedBodyDeflectsMostOfABlowWhileTheHeadAndTheTailTakeItWhole()
    {
        var worm = WormInOpenAir();
        var last = worm.Chain.Count - 1;
        Assert.Equal(100, worm.ScaleDamage(100, worm.Chain[0] + new Vector3(0f, 0.1f, 0f)));
        Assert.Equal(100, worm.ScaleDamage(100, worm.Chain[last] + new Vector3(0f, 0.1f, 0f)));
        var body = worm.ScaleDamage(100, worm.Chain[last / 2] + new Vector3(0f, 0.1f, 0f));
        Assert.InRange(body, 1, 99);
        Assert.NotNull(worm.LastDeflect);
    }

    [Fact]
    public void ADigAtRangeSurfacesToSpitItsBlastsThenDigsOn()
    {
        var brain = new SandwormBrain(0f, () => 1f);
        brain.SkipThump();
        var head = new Vector3(0f, Ground - SandwormConfig.BurrowDepthBlocks, 0f);
        var far = new Vector3(0f, Ground, SandwormConfig.SpitMinRange + 10f);
        var spat = 0;
        var spitSeen = false;
        for (var t = 0f; t < SandwormConfig.SpitCooldownSeconds + 6f; t += Dt)
        {
            brain.Update(Dt, new SandwormSenses(head, far, Ground, true));
            spat += brain.TakeSpit();
            spitSeen |= brain.Phase == SandwormPhase.Spit;
            // Keep the head where the worm wants it, far off the target, so it never closes in
            head += new Vector3(0f, brain.Velocity.Y * Dt, 0f);
        }
        Assert.True(spitSeen);
        Assert.True(spat >= SandwormConfig.SpitBlasts);
        Assert.Equal(0, spat % SandwormConfig.SpitBlasts);
    }

    [Fact]
    public void ADiveReportsWhereItWentUnderAndAnEnragedDiveLocksBackOnTheTarget()
    {
        foreach (var enraged in new[] { false, true })
        {
            var brain = new SandwormBrain(0f, () => 1f) { Enraged = enraged };
            brain.SkipThump();
            var target = new Vector3(3f, Ground, 3f);
            var head = new Vector3(0f, Ground - SandwormConfig.BurrowDepthBlocks, 0f);
            var dived = false;
            for (var t = 0f; t < 20f && !dived; t += Dt)
            {
                brain.Update(Dt, new SandwormSenses(head, target, Ground, true));
                head += brain.Velocity * Dt;
                if (!brain.TakeDiveImpact(out var point)) continue;
                dived = true;
                Assert.Equal(Ground, point.Y);
                Assert.Equal(SandwormPhase.Dig, brain.Phase);
                Assert.Equal(enraged, brain.HasLockedPoint);
            }
            Assert.True(dived, "the worm never dived");
        }
    }
}
