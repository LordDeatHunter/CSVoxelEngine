using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Particles.Sandworms;
using Xunit;

namespace VoxelEngine.Tests.Entities.Sandworms;

/// <summary>
/// The life in the worm's body (<see cref="SandwormPulse"/>) and its death: the petals shut before a blow out of the mouth
/// and open with it, a blow's ripple runs out from where it landed, a spit's lump climbs to the mouth, a dying worm comes
/// to lie on the sand wherever it was struck down and falls in from the tail on, and the mound over it tells how deep it is.
/// </summary>
public sealed class SandwormShowTests
{
    public SandwormShowTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private const float Ground = 64f;

    private static Sandworm WormAt(float height, float pitch = 0f)
    {
        var worm = new Sandworm(EntityRegistry.Require(Sandworm.EntityName), new Vector3(0f, Ground + height, 0f), 0f, () => 1f);
        for (var i = 1; i < worm.Chain.Count; i++)
            worm.Chain.Set(i, worm.Chain[i - 1] + new Vector3(0f, -MathF.Sin(pitch), -MathF.Cos(pitch)) * SandwormChain.LinkLength(i));
        return worm;
    }

    private static void Play(Sandworm worm, float seconds)
    {
        for (var t = 0f; t < seconds; t += Dt) worm.Update(Dt, null, (_, _) => (Ground, true));
    }

    private static SandwormStance In(SandwormPhase phase, float seconds) => new(phase, seconds, 0f, Vector3.Zero);

    // How far the petals stand open once they have had time to follow the stance
    private static float Petals(SandwormPhase phase, float seconds)
    {
        var pulse = new SandwormPulse();
        for (var i = 0; i < 120; i++) pulse.Step(In(phase, seconds), 0f, 0f, Dt);
        return pulse.Petals;
    }

    [Theory]
    [InlineData(SandwormPhase.Call, SandwormConfig.CallRoarSeconds)]
    [InlineData(SandwormPhase.Leap, SandwormConfig.LeapWindupSeconds)]
    [InlineData(SandwormPhase.Spit, SandwormConfig.SpitWindupSeconds)]
    [InlineData(SandwormPhase.Quicksand, SandwormConfig.QuicksandWindupSeconds)]
    public void TheMouthShutsWhileItWindsUpAndOpensWithTheBlow(SandwormPhase phase, float moment)
    {
        var resting = Petals(SandwormPhase.Dig, 1f);
        Assert.True(Petals(phase, moment * 0.5f) < resting, "it did not shut");
        Assert.True(Petals(phase, moment + 0.1f) > resting + 0.3f, "it did not open");
    }

    [Fact]
    public void ABlowsRippleRunsOutFromWhereItLanded()
    {
        var pulse = new SandwormPulse();
        const int struck = 6;
        float Swell(int index, float since) => pulse.Girth(index, struck, since) - pulse.Girth(index, struck, SandwormConfig.FlinchSeconds);

        var later = 3f / SandwormConfig.FlinchSpeed;
        Assert.True(Swell(struck, 0f) > Swell(struck + 3, 0f));
        Assert.True(Swell(struck + 3, later) > Swell(struck, later));
        Assert.Equal(Swell(struck + 3, later), Swell(struck - 3, later), 4);
    }

    [Fact]
    public void ASpitsLumpClimbsToTheMouthAndTheBodyNeverTearsOrBalloons()
    {
        int Thickest(float share)
        {
            var pulse = new SandwormPulse();
            pulse.Step(In(SandwormPhase.Quicksand, SandwormConfig.QuicksandWindupSeconds * share), 0f, 0f, Dt);
            return Enumerable.Range(0, SandwormConfig.SegmentCount).MaxBy(i => pulse.Girth(i, 0, float.MaxValue));
        }

        Assert.True(Thickest(0.05f) > Thickest(0.5f));
        Assert.True(Thickest(0.5f) > Thickest(0.95f));

        foreach (var phase in Enum.GetValues<SandwormPhase>())
        {
            var pulse = new SandwormPulse();
            for (var t = 0f; t < 3f; t += 0.05f)
            {
                pulse.Step(In(phase, t), SandwormConfig.DashSpeedMax, 0f, 0.05f);
                for (var i = 0; i < SandwormConfig.SegmentCount; i++) Assert.InRange(pulse.Girth(i, 3, t), 0.6f, 1.6f);
            }
        }
    }

    [Theory]
    // Swimming, lying on the sand, and hanging high in the middle of a breach
    [InlineData(-SandwormConfig.BurrowDepthBlocks, 0f)]
    [InlineData(0.5f, 0f)]
    [InlineData(10f, 1.4f)]
    public void ADyingWormRearsUpAndThenLiesOnTheSandWhereverItWasStruckDown(float height, float pitch)
    {
        var worm = WormAt(height, pitch);
        worm.BeginDying();
        Play(worm, SandwormConfig.DeathSeconds * SandwormConfig.DeathFallStart);
        Assert.True(worm.Position.Y > Ground + SandwormConfig.HeadRadiusBlocks * 2f, $"its head is only {worm.Position.Y - Ground} up");

        Play(worm, SandwormConfig.DeathSeconds * (SandwormConfig.DeathFallShare + 0.2f));
        for (var i = 0; i < worm.Chain.Count; i++)
        {
            Assert.True(worm.IsVisible(i), $"segment {i} died out of sight");
            Assert.True(worm.Chain[i].Y < Ground + SandwormConfig.HeadRadiusBlocks * 1.5f, $"segment {i} hangs {worm.Chain[i].Y - Ground} up");
            if (i > 0) Assert.Equal(SandwormChain.LinkLength(i), Vector3.Distance(worm.Chain[i], worm.Chain[i - 1]), 2);
        }
    }

    [Fact]
    public void ADeadBodyFallsInFromTheTailToTheHead()
    {
        for (var i = 0; i < SandwormConfig.SegmentCount; i++)
        {
            // Not before the head is down, and all of it by the end
            Assert.Equal(0f, SandwormPulse.Collapse(i, SandwormConfig.DeathFallStart));
            Assert.Equal(1f, SandwormPulse.Collapse(i, 1f), 3);
        }
        for (var progress = 0f; progress <= 1f; progress += 0.05f)
            for (var i = 1; i < SandwormConfig.SegmentCount; i++)
                Assert.True(SandwormPulse.Collapse(i, progress) >= SandwormPulse.Collapse(i - 1, progress));
    }

    [Fact]
    public void AFoldedPetalUncoversTheMouth()
    {
        var model = EntityRegistry.Require(Sandworm.EntityName).Model;
        var petals = model.Parts.Where(part => part.Key.StartsWith("Petal", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(petals);
        foreach (var (_, petal) in petals)
        {
            // Its tip lies over the middle of the mouth, ahead of its hinge
            var hinge = new Vector2(petal.Pivot.X, petal.Pivot.Y).Length();
            var tip = new Vector3(-petal.Pivot.X, -petal.Pivot.Y, petal.Cubes.Min(cube => cube.Min.Z));
            Vector3 At(float open) => Vector3.Transform(tip, SandwormPose.Petal(Matrix4x4.Identity, petal.Pivot, open));
            float Off(float open) => new Vector2(At(open).X, At(open).Y).Length();

            Assert.True(Off(0f) < hinge * 0.2f, "shut, it leaves the mouth open");
            Assert.True(Off(0.5f) > Off(0f));
            Assert.True(Off(1f) > hinge * 1.5f, "open, it still covers the mouth");
        }
    }

    [Fact]
    public void APlateSoundsOtherThanFlesh()
    {
        var worm = WormAt(1f);
        Play(worm, Dt);
        string? Struck(int index)
        {
            worm.ScaleBlow(10, worm.Chain[index] + Vector3.UnitX * 3f, worm.Chain[index]);
            return worm.HitSoundGroup;
        }

        Assert.NotNull(Struck(0));
        Assert.Equal(Struck(0), Struck(worm.Chain.Count - 1));
        Assert.NotEqual(Struck(0), Struck(5));
    }

    [Fact]
    public void TheMoundStandsHigherTheNearerTheWormSwimsToTheSurface()
    {
        Assert.Equal(0f, SandwormEffectRules.MoundHeight(-0.5f));
        Assert.True(SandwormEffectRules.MoundHeight(0.5f) > SandwormEffectRules.MoundHeight(3f));
        Assert.True(SandwormEffectRules.MoundHeight(SandwormConfig.BurrowDepthBlocks) > 0f);
    }
}
