using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Particles;
using Xunit;

namespace VoxelEngine.Tests.Particles;

/// <summary>
/// The heal aura (<see cref="HealAura"/>): pluses in a ring round the whole body that only ever rise and fade out as
/// they climb, and that leave the middle of the view empty for a viewer standing inside it.
/// </summary>
public sealed class HealAuraTests
{
    private const float Dt = 1f / 60f;
    private const float Height = 1.8f;
    private static readonly Vector3 Feet = new(10f, 64f, -4f);

    private static FireParticle[] Pluses(FireParticleSystem fire) =>
        [.. fire.Particles.Where(p => p.Kind == FireParticleKind.Heal)];

    [Fact]
    public void ThePlusesStandRoundTheWholeBodyAtDifferentHeights()
    {
        var fire = new FireParticleSystem();
        HealAura.Emit(fire, Feet, Height, random: new Random(1));
        var pluses = Pluses(fire);
        Assert.True(pluses.Length > 3);

        // Off the body's axis, all of them, and within its height
        Assert.All(pluses, p =>
        {
            var out2 = new Vector2(p.Position.X - Feet.X, p.Position.Z - Feet.Z);
            Assert.True(out2.Length() > 0.25f);
            Assert.InRange(p.Position.Y, Feet.Y, Feet.Y + Height);
        });
        // Every quarter of the ring holds one, and they do not start in one row
        var quarters = pluses.Select(p => (p.Position.X > Feet.X, p.Position.Z > Feet.Z)).Distinct().Count();
        Assert.Equal(4, quarters);
        Assert.True(pluses.Max(p => p.Position.Y) - pluses.Min(p => p.Position.Y) > Height * 0.25f);
    }

    [Fact]
    public void APlusOnlyRisesAndFadesOutAsItClimbs()
    {
        var fire = new FireParticleSystem();
        HealAura.Emit(fire, Feet, Height, random: new Random(2));
        var plus = Pluses(fire)[0];
        var start = plus.Position;
        var height = start.Y;
        var peak = 0f;
        var fading = false;
        while (plus.Update(Dt))
        {
            Assert.True(plus.Position.Y >= height, "a plus fell");
            height = plus.Position.Y;
            // Once it has begun to fade it never brightens again
            if (plus.Alpha < peak) fading = true;
            if (fading) Assert.True(plus.Alpha <= peak + 1e-4f);
            peak = fading ? plus.Alpha : MathF.Max(peak, plus.Alpha);
        }
        Assert.True(fading);
        Assert.True(peak < 0.1f, "a plus went out while still clearly visible");
        Assert.True(height > start.Y);
        // A slight sway at most: it climbs where it stood
        var drift = new Vector2(plus.Position.X - start.X, plus.Position.Z - start.Z).Length();
        Assert.True(drift < height - start.Y);
    }

    [Fact]
    public void AViewerInsideTheAuraKeepsTheMiddleOfTheViewClear()
    {
        var look = Vector3.Normalize(new Vector3(0.6f, -0.2f, -0.8f));
        var flat = Vector3.Normalize(new Vector3(look.X, 0f, look.Z));
        for (var seed = 0; seed < 20; seed++)
        {
            var fire = new FireParticleSystem();
            HealAura.Emit(fire, Feet, Height, look, new Random(seed));
            // No glow over the eye, and no plus within the arc before the look
            Assert.All(fire.Particles, p => Assert.Equal(FireParticleKind.Heal, p.Kind));
            var pluses = Pluses(fire);
            Assert.All(pluses, p =>
            {
                var to = Vector3.Normalize(new Vector3(p.Position.X - Feet.X, 0f, p.Position.Z - Feet.Z));
                Assert.True(Vector3.Dot(to, flat) < MathUtils.CosDeg(ParticleConfig.HealAuraClearDegrees) + 1e-3f);
            });
            // Still some on either side of the look, to rise through the view's edges
            var side = new Vector3(-flat.Z, 0f, flat.X);
            Assert.Contains(pluses, p => Vector3.Dot(p.Position - Feet, side) > 0f && Vector3.Dot(p.Position - Feet, flat) > 0f);
            Assert.Contains(pluses, p => Vector3.Dot(p.Position - Feet, side) < 0f && Vector3.Dot(p.Position - Feet, flat) > 0f);
        }
    }

    [Fact]
    public void SeenFromOutsideTheAuraHasItsGlowAndAFullRing()
    {
        var fire = new FireParticleSystem();
        HealAura.Emit(fire, Feet, Height, random: new Random(3));
        var glow = Assert.Single(fire.Particles, p => p.Kind == FireParticleKind.HealGlow);
        // Round the body's middle, never brighter than faint, and gone with the moment
        Assert.InRange(glow.Position.Y, Feet.Y, Feet.Y + Height);
        var brightest = 0f;
        var seconds = 0f;
        while (glow.Update(Dt))
        {
            brightest = MathF.Max(brightest, glow.Alpha);
            seconds += Dt;
        }
        Assert.True(brightest < 0.5f);
        Assert.True(seconds < Pluses(fire).Length * 1f);
    }
}
